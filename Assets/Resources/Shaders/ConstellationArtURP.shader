Shader "Observatorio/ConstellationArtURP"
{
    Properties
    {
        _MainTex ("Illustration (grayscale)", 2D) = "black" {}
        _NoiseTex ("Dream Noise (tileable RGB)", 2D) = "gray" {}
        _ClearanceTex ("Star Clearance (R)", 2D) = "white" {}
        _Tint ("Stroke Tint", Color) = (1, 0.96, 0.9, 1)
        _DreamColorA ("Dream Color A", Color) = (0.56, 0.32, 1, 1)
        _DreamColorB ("Dream Color B", Color) = (0.26, 0.55, 1, 1)
        _DreamColorC ("Dream Color C", Color) = (0.2, 0.85, 0.9, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.3
        _Reveal ("Reveal", Range(0, 1)) = 1
        _Seed ("Seed", Range(0, 1)) = 0
        _LineGain ("Light Line Gain", Range(0, 12)) = 5
        _VeilStrength ("Veil Strength", Range(0, 2)) = 0.25
        _LineBloomStrength ("Line Bloom Strength", Range(0, 4)) = 1.4
        _InnerGlowStrength ("Halo Strength", Range(0, 4)) = 1.6
        _InnerGlowLod ("Halo Mip Level", Range(0, 6)) = 3
        _MistStrength ("Mist Strength", Range(0, 4)) = 1
        _MistLod ("Mist Mip Level", Range(0, 7)) = 4.6
        _MistWarp ("Mist Warp", Range(0, 0.2)) = 0.05
        _MistFloor ("Mist Floor", Range(0, 0.2)) = 0.035
        _BreathSeconds ("Breath Period (s)", Float) = 9
        _IridescenceSpeed ("Iridescence Speed", Float) = 0.012
        _MoteDensity ("Mote Cells per 512 px", Float) = 14
        _MoteAmount ("Mote Amount", Range(0, 1)) = 0.4
        _MoteStrength ("Mote Strength", Range(0, 2)) = 0.6
        _MoteDriftSpeed ("Mote Drift Speed", Float) = 0.05
        _StarClearance ("Star Clearance", Range(0, 1)) = 0.75
        _RevealFrontStrength ("Reveal Front Strength", Range(0, 8)) = 2
        _AnchorUv01 ("Anchor UV 0 (xy) and 1 (zw)", Vector) = (0.5, 0.5, 0.5, 0.5)
        _AnchorUv2 ("Anchor UV 2 (xy)", Vector) = (0.5, 0.5, 0, 0)
        _SkyCenter ("Sky Center", Vector) = (0, 0, 0, 0)
        _HorizonClipEnabled ("Horizon Clip Enabled", Float) = 0
        _HorizonClipHeight ("Horizon Clip Height", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ConstellationArt"
            Tags { "LightMode" = "UniversalForward" }

            // Stellarium's illustrations are light strokes on black, authored for additive
            // blending: black leaves the sky untouched without needing an alpha channel.
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_ClearanceTex);
            SAMPLER(sampler_ClearanceTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                float4 _NoiseTex_TexelSize;
                half4 _Tint;
                half4 _DreamColorA;
                half4 _DreamColorB;
                half4 _DreamColorC;
                float _Opacity;
                float _Reveal;
                float _Seed;
                float _LineGain;
                float _VeilStrength;
                float _LineBloomStrength;
                float _InnerGlowStrength;
                float _InnerGlowLod;
                float _MistStrength;
                float _MistLod;
                float _MistWarp;
                float _MistFloor;
                float _BreathSeconds;
                float _IridescenceSpeed;
                float _MoteDensity;
                float _MoteAmount;
                float _MoteStrength;
                float _MoteDriftSpeed;
                float _StarClearance;
                float _RevealFrontStrength;
                float4 _AnchorUv01;
                float4 _AnchorUv2;
                float4 _SkyCenter;
                float _HorizonClipEnabled;
                float _HorizonClipHeight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float horizonDistance : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Same arithmetic hash as StarDetailURP: no sin(), so it stays stable at mobile precision.
            float3 Hash33(float3 samplePoint)
            {
                samplePoint = frac(samplePoint * 0.1031);
                samplePoint += dot(samplePoint, samplePoint.yzx + 33.33);
                return frac((samplePoint.xxy + samplePoint.yzz) * samplePoint.zyx);
            }

            // Cyclic, eased blend of the three dream colours for t in [0, 1).
            half3 DreamPalette(float t)
            {
                float segment = frac(t) * 3.0;
                float blend = smoothstep(0.0, 1.0, frac(segment));
                half3 startColor = segment < 1.0 ? _DreamColorA.rgb : (segment < 2.0 ? _DreamColorB.rgb : _DreamColorC.rgb);
                half3 endColor = segment < 1.0 ? _DreamColorB.rgb : (segment < 2.0 ? _DreamColorC.rgb : _DreamColorA.rgb);
                return lerp(startColor, endColor, blend);
            }

            // Mip level the hardware would choose. The blurred layers never sample sharper than
            // it, otherwise they would alias when a figure is small on screen.
            float HardwareLod(float2 texelCoordinate)
            {
                float2 alongX = ddx(texelCoordinate);
                float2 alongY = ddy(texelCoordinate);
                return 0.5 * log2(max(max(dot(alongX, alongX), dot(alongY, alongY)), 1e-8));
            }

            // Cubic B-spline reconstruction from four bilinear taps (Sigg & Hadwiger, GPU Gems 2).
            // Very blurred mip levels and the small noise texture are only a few texels across;
            // plain bilinear shows their square grid as stair steps whenever a figure is seen large.
            half4 SampleSmooth(TEXTURE2D_PARAM(textureToSample, samplerState), float2 uv, float lod, float2 textureSize)
            {
                float2 mipSize = max(textureSize * exp2(-max(lod, 0.0)), 1.0);
                float2 coordinate = uv * mipSize - 0.5;
                float2 cell = floor(coordinate);
                float2 f = coordinate - cell;
                float2 f2 = f * f;
                float2 f3 = f2 * f;
                float2 w0 = (1.0 - 3.0 * f + 3.0 * f2 - f3) / 6.0;
                float2 w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
                float2 w2 = (1.0 + 3.0 * f + 3.0 * f2 - 3.0 * f3) / 6.0;
                float2 w3 = f3 / 6.0;
                float2 g0 = w0 + w1;
                float2 g1 = w2 + w3;
                float2 h0 = (cell - 0.5 + w1 / g0) / mipSize;
                float2 h1 = (cell + 1.5 + w3 / g1) / mipSize;
                half4 a = SAMPLE_TEXTURE2D_LOD(textureToSample, samplerState, h0, lod);
                half4 b = SAMPLE_TEXTURE2D_LOD(textureToSample, samplerState, float2(h1.x, h0.y), lod);
                half4 c = SAMPLE_TEXTURE2D_LOD(textureToSample, samplerState, float2(h0.x, h1.y), lod);
                half4 d = SAMPLE_TEXTURE2D_LOD(textureToSample, samplerState, h1, lod);
                return g0.y * (g0.x * a + g1.x * b) + g1.y * (g0.x * c + g1.x * d);
            }

            // Out-of-focus light: pastel discs with a faint rim, several pixels wide, drifting and
            // fading over seconds. Size, softness and motion keep them from ever reading as a star.
            float Motes(float2 moteUv, float cellPixels, out float moteHue)
            {
                float3 random = Hash33(float3(floor(moteUv), 19.0 + _Seed * 31.0));
                moteHue = random.x;
                float present = step(1.0 - _MoteAmount, random.z);
                float radius = lerp(0.2, 0.34, random.y);
                float2 center = 0.5 + (random.xy - 0.5) * (1.0 - 2.0 * radius);
                float distanceToCenter = length(frac(moteUv) - center);
                float disc = 1.0 - smoothstep(radius * 0.35, radius, distanceToCenter);
                float rim = smoothstep(radius * 0.45, radius * 0.8, distanceToCenter) * disc;
                float life = 0.5 + 0.5 * sin(_Time.y * (0.18 + 0.3 * random.y) + random.x * 6.2831853);
                // A disc narrower than about three pixels would start to look like a point: fade it.
                float legible = saturate((radius * cellPixels - 3.0) / 3.0);
                return present * (disc * 0.6 + rim * 0.5) * (life * life) * legible;
            }

            // Reveal order: the dream gathers outwards from the three anchor stars, with grain so
            // the front breaks into wisps instead of an even circle.
            float RevealField(float2 uv, float grain)
            {
                float nearest = min(
                    distance(uv, _AnchorUv01.xy),
                    min(distance(uv, _AnchorUv01.zw), distance(uv, _AnchorUv2.xy))
                );
                return saturate(nearest / 0.8) * 0.72 + grain * 0.28;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // The patch is built around the observer's sky center, matching the star dome.
                float3 worldPosition = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(worldPosition);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.horizonDistance = worldPosition.y - _SkyCenter.y - _HorizonClipHeight;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_HorizonClipEnabled > 0.5)
                {
                    clip(input.horizonDistance);
                }

                float2 uv = input.uv;
                float time = _Time.y;
                // Stellarium draws its figures at roughly one pixel scale, so normalising by 512
                // keeps mist and motes the same apparent size on large and small constellations.
                float skyScale = _MainTex_TexelSize.z / 512.0;
                float breath = 0.5 + 0.5 * sin(time * (6.2831853 / max(_BreathSeconds, 0.5)) + _Seed * 6.2831853);

                // Everything that needs screen-space derivatives is evaluated here, in uniform
                // control flow, before the early exit; later samples use explicit mip levels.
                float hardwareLod = HardwareLod(uv * _MainTex_TexelSize.zw);
                float lineLod = max(1.25, hardwareLod + 0.75);
                float haloLod = max(_InnerGlowLod + (breath - 0.5) * 0.4, hardwareLod + 1.5);
                float mistLod = max(_MistLod + (breath - 0.5) * 0.8, hardwareLod + 2.0);
                float2 noiseUv = uv * (skyScale * 1.3)
                    + float2(_Seed * 7.13, _Seed * 3.71)
                    + frac(float2(time * 0.006, time * 0.004));
                float noiseLod = HardwareLod(noiseUv * _NoiseTex_TexelSize.zw);
                float2 moteUv = uv * (_MoteDensity * skyScale)
                    + float2(sin(time * 0.05 + _Seed * 6.2831853) * 0.3, -time * _MoteDriftSpeed);
                float cellPixels = 1.0 / max(fwidth(moteUv.x), 1e-4);

                // The drawing itself is never displaced: it stays pinned to its stars.
                half painted = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).r;
                half softened = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, lineLod).r;
                half haloSample = SampleSmooth(TEXTURE2D_ARGS(_MainTex, sampler_MainTex), uv, haloLod, _MainTex_TexelSize.zw).r;
                // One level blurrier than the mist itself, so the early exit below never clips the
                // wider B-spline footprint of the mist and leaves a square edge.
                half mistProbe = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, mistLod + 1.0).r;

                // Open sky around the figure stays exactly black: no haze over faint catalogue
                // stars there, and no procedural cost.
                if (painted + softened + haloSample < 0.002 && mistProbe < _MistFloor * 0.25)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                half4 flow = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, noiseUv, noiseLod);
                // Only the mist drifts; its blur is so wide that the shift never misplaces the figure.
                float2 warp = (flow.rg - 0.5) * _MistWarp;
                half mistSample = SampleSmooth(TEXTURE2D_ARGS(_MainTex, sampler_MainTex), uv + warp, mistLod, _MainTex_TexelSize.zw).r;
                float2 wispUv = noiseUv * 2.3 + flow.rg * 0.35 + frac(float2(time * -0.009, time * 0.005));
                half wisps = SampleSmooth(TEXTURE2D_ARGS(_NoiseTex, sampler_NoiseTex), wispUv, noiseLod + 1.2, _NoiseTex_TexelSize.zw).b;
                half clearance = SAMPLE_TEXTURE2D_LOD(_ClearanceTex, sampler_ClearanceTex, uv, 0).r;

                // Stellarium's art is a grey, shaded figure with black ink. Three readings of it:
                // - light lines: where a barely blurred copy is brighter than the sharp one, the
                //   pixel sits on an ink line or just outside the silhouette, so the ink turns to light;
                // - veil: the painted body itself, kept faint and translucent;
                // - halo: light spilling outward from the silhouette only, never over the body.
                // The same difference taken one blur level wider gives the bloom around the lines.
                half body = smoothstep(0.03, 0.14, painted);
                // A small floor keeps texture compression noise from turning into speckled lines.
                half lightLines = saturate((softened - painted - 0.02) * _LineGain);
                half veil = painted * body * _VeilStrength * lerp(0.55, 1.3, wisps);
                half halo = haloSample * (1.0 - body);
                half lineBloom = saturate((haloSample - softened) * 3.0);
                float mist = saturate((mistSample - _MistFloor) / (1.0 - _MistFloor));
                mist *= lerp(0.35, 1.45, wisps) * lerp(1.0, 0.45, body);

                float hue = frac(flow.r * 0.3 + uv.y * skyScale * 0.12 + frac(time * _IridescenceSpeed) + _Seed);
                // Colour falls off like light: white lines, pastel bloom and halo, saturated mist.
                half3 dreamColor = DreamPalette(hue);
                half3 haloColor = lerp(dreamColor, half3(1.0, 1.0, 1.0), 0.25);
                half3 bloomColor = lerp(DreamPalette(hue + 0.15), half3(1.0, 1.0, 1.0), 0.35);
                half3 mistColor = DreamPalette(hue + 0.3);
                half3 lineColor = lerp(_Tint.rgb, dreamColor, 0.1) * (0.9 + 0.2 * flow.b);
                half3 veilColor = lerp(dreamColor, _Tint.rgb, 0.1);
                float auraBreath = lerp(0.8, 1.15, breath);

                float moteHue;
                float motes = Motes(moteUv, cellPixels, moteHue) * smoothstep(0.02, 0.18, halo + mist * 0.5 + veil);
                half3 moteColor = lerp(DreamPalette(hue + 0.55 + moteHue * 0.3), half3(1.0, 1.0, 1.0), 0.5);

                half3 drawing = lineColor * lightLines
                    + bloomColor * (lineBloom * _LineBloomStrength * auraBreath)
                    + veilColor * veil;
                half3 aura = haloColor * (halo * _InnerGlowStrength * auraBreath)
                    + mistColor * (mist * _MistStrength * auraBreath);
                half3 dust = moteColor * (motes * _MoteStrength);

                if (_Reveal < 0.999)
                {
                    // The mist gathers first and the lines condense out of it; hiding runs the
                    // same path backwards, like waking up.
                    const float frontWidth = 0.1;
                    float field = RevealField(uv, flow.g);
                    float auraThreshold = saturate(_Reveal * 1.35) * (1.0 + 2.0 * frontWidth) - frontWidth;
                    float lineThreshold = saturate(_Reveal * 1.35 - 0.35) * (1.0 + 2.0 * frontWidth) - frontWidth;
                    float auraVisible = smoothstep(field - frontWidth, field + frontWidth, auraThreshold);
                    float lineVisible = smoothstep(field - frontWidth, field + frontWidth, lineThreshold);
                    float front = lineVisible * (1.0 - lineVisible) * 4.0;
                    aura *= auraVisible;
                    dust *= auraVisible;
                    drawing = drawing * lineVisible
                        + lerp(_Tint.rgb, dreamColor, 0.6) * (front * (lightLines + painted * 0.25) * _RevealFrontStrength);
                }

                // Real stars keep the stage: wherever a figure star shines, the drawing steps aside
                // so the catalogue star is never covered or confused with the artwork.
                half drawingClearance = lerp(1.0 - _StarClearance, 1.0, clearance);
                half auraClearance = lerp(1.0 - _StarClearance * 0.6, 1.0, clearance);

                // Cloud-like border instead of the rectangle of the patch.
                float2 border = min(uv, 1.0 - uv);
                float edgeDistance = min(border.x, border.y);
                float cloudEdge = smoothstep(0.0, 0.14, max(edgeDistance + (wisps - 0.5) * 0.06, 0.0))
                    * smoothstep(0.0, 0.015, edgeDistance);

                half3 color = (drawing + dust) * drawingClearance + aura * auraClearance;
                return half4(color * (_Opacity * cloudEdge), 0.0);
            }
            ENDHLSL
        }
    }
}
