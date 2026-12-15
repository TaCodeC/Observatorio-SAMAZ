Shader "Observatorio/ConstellationArtURP"
{
    Properties
    {
        _MainTex ("Illustration (grayscale)", 2D) = "black" {}
        _NoiseTex ("Nebula Noise (tileable RGB)", 2D) = "gray" {}
        _ClearanceTex ("Star Clearance (R)", 2D) = "white" {}
        _LineTint ("Line Tint", Color) = (0.88, 0.94, 1, 1)
        _NebulaColorA ("Nebula Color A (blue)", Color) = (0.4, 0.58, 1, 1)
        _NebulaColorB ("Nebula Color B (violet rose)", Color) = (0.78, 0.46, 0.92, 1)
        _NebulaColorC ("Nebula Color C (teal)", Color) = (0.38, 0.88, 0.92, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.3
        _Reveal ("Reveal", Range(0, 1)) = 1
        _Seed ("Seed", Range(0, 1)) = 0
        _LineGain ("Light Line Gain", Range(0, 12)) = 5
        _LineStrength ("Light Line Strength", Range(0, 3)) = 1.1
        _LineGlowStrength ("Line Glow Strength", Range(0, 4)) = 0.55
        _NebulaStrength ("Nebula Body Strength", Range(0, 2)) = 0.5
        _RimStrength ("Rim Strength", Range(0, 2)) = 0.2
        _GlowLod ("Glow Mip Level", Range(0, 6)) = 2.6
        _MistStrength ("Mist Strength", Range(0, 4)) = 1
        _MistLod ("Mist Mip Level", Range(0, 7)) = 4.6
        _MistWarp ("Mist Warp", Range(0, 0.2)) = 0.05
        _MistFloor ("Mist Floor", Range(0, 0.2)) = 0.035
        _NebulaScaleDegrees ("Nebula Scale (degrees per noise tile)", Float) = 18
        _Turbulence ("Turbulence", Range(0, 2)) = 0.9
        _NebulaDriftSpeed ("Nebula Drift Speed (tiles per second)", Float) = 0.002
        _DustStrength ("Dust Lane Strength", Range(0, 1)) = 0.6
        _StarClearance ("Star Clearance", Range(0, 1)) = 0.75
        _RevealFrontStrength ("Reveal Front Strength", Range(0, 8)) = 2
        _SkySpanDegrees ("Sky Span of U (x) and V (y) in degrees", Vector) = (20, 20, 0, 0)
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
            #include "SamazTonemap.hlsl"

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
                half4 _LineTint;
                half4 _NebulaColorA;
                half4 _NebulaColorB;
                half4 _NebulaColorC;
                float _Opacity;
                float _Reveal;
                float _Seed;
                float _LineGain;
                float _LineStrength;
                float _LineGlowStrength;
                float _NebulaStrength;
                float _RimStrength;
                float _GlowLod;
                float _MistStrength;
                float _MistLod;
                float _MistWarp;
                float _MistFloor;
                float _NebulaScaleDegrees;
                float _Turbulence;
                float _NebulaDriftSpeed;
                float _DustStrength;
                float _StarClearance;
                float _RevealFrontStrength;
                float4 _SkySpanDegrees;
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

            // Mip level the hardware would choose. The blurred layers never sample sharper than
            // it, otherwise they would alias when a figure is small on screen.
            float HardwareLod(float2 texelCoordinate)
            {
                float2 alongX = ddx(texelCoordinate);
                float2 alongY = ddy(texelCoordinate);
                return 0.5 * log2(max(max(dot(alongX, alongX), dot(alongY, alongY)), 1e-8));
            }

            // Cubic B-spline reconstruction from four bilinear taps (Sigg & Hadwiger, GPU Gems 2).
            // Very blurred mip levels are only a few texels across; plain bilinear shows their
            // square grid as stair steps whenever a figure is seen large.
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

            // Reveal order: the nebula gathers outwards from the three anchor stars, with grain so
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
#if defined(USING_STEREO_MATRICES)
                // Optical infinity, like the Milky Way: both eyes see each point of the figure along
                // the direction the head center sees it, so the art has no stereo depth of its own
                // and sits just behind the stars instead of on a surface at a measurable distance.
                // Only the eye separation is removed; where the figure falls on the sky is unchanged.
                float3 headCenter = (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
                output.positionHCS = TransformWViewToHClip(mul((float3x3)GetWorldToViewMatrix(), worldPosition - headCenter));
#else
                output.positionHCS = TransformWorldToHClip(worldPosition);
#endif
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

                // Everything that needs screen-space derivatives is evaluated here, in uniform
                // control flow, before the early exit; later samples use explicit mip levels.
                float hardwareLod = HardwareLod(uv * _MainTex_TexelSize.zw);
                // The drawing is never read sharper than half a mip: Stellarium's one-texel ink
                // would otherwise break into beads along diagonals and crawl as the head moves.
                float sharpLod = max(0.5, hardwareLod + 0.5);
                float lineLod = max(1.75, hardwareLod + 1.25);
                float glowLod = max(_GlowLod, hardwareLod + 1.5);
                float mistLod = max(_MistLod, hardwareLod + 2.0);
                // The nebula is measured in degrees of sky rather than texture pixels, so every
                // figure is made of the same gas whether it covers 6 or 60 degrees.
                float2 nebulaUv = uv * (_SkySpanDegrees.xy / max(_NebulaScaleDegrees, 0.1))
                    + float2(_Seed * 7.13, _Seed * 3.71);
                float nebulaLod = HardwareLod(nebulaUv * _NoiseTex_TexelSize.zw);

                // The drawing itself is never displaced: it stays pinned to its stars.
                half painted = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, sharpLod).r;
                half softened = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, lineLod).r;
                half glowSample = SampleSmooth(TEXTURE2D_ARGS(_MainTex, sampler_MainTex), uv, glowLod, _MainTex_TexelSize.zw).r;
                // One level blurrier than the mist itself, so the early exit below never clips the
                // wider B-spline footprint of the mist and leaves a square edge.
                half mistProbe = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, mistLod + 1.0).r;

                // Open sky around the figure stays exactly black: no haze over faint catalogue
                // stars there, and no procedural cost.
                if (painted + softened + glowSample < 0.002 && mistProbe < _MistFloor * 0.25)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                // Two readings of one small noise texture: the large scale stays fixed to the sky and
                // decides where the gas is thick, dusty or tinted; the fine scale is twisted by it
                // into turbulence and evolves over minutes. Anything that visibly drifts or pulses
                // reads as something small and close rather than a distant cloud.
                half4 largeScale = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, nebulaUv, nebulaLod);
                float2 fineUv = nebulaUv * 2.71
                    + (largeScale.rg - 0.5) * _Turbulence
                    + frac(float2(time, time * 0.6) * _NebulaDriftSpeed);
                half4 fineScale = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, fineUv, nebulaLod + 1.44);

                // Only the mist is displaced; its blur is so wide that the shift never misplaces the figure.
                float2 warp = (largeScale.rg - 0.5) * _MistWarp;
                half mistSample = SampleSmooth(TEXTURE2D_ARGS(_MainTex, sampler_MainTex), uv + warp, mistLod, _MainTex_TexelSize.zw).r;
                half clearance = SAMPLE_TEXTURE2D_LOD(_ClearanceTex, sampler_ClearanceTex, uv, 0).r;

                // Stellarium's art is a grey, shaded figure with black ink. Its readings:
                // - light lines: where a blurred copy is brighter than a barely blurred one, the
                //   pixel sits on an ink line or just outside the silhouette, so the ink turns to light;
                // - line glow: the same difference taken one blur level wider;
                // - spill: the body beside the ink and inside the outline, lit by the lines;
                // - rim and mist: gas overflowing the silhouette, near and far.
                half body = smoothstep(0.03, 0.14, painted);
                // A small floor keeps texture noise from turning into speckled lines.
                half lightLines = saturate((softened - painted - 0.015) * _LineGain);
                half lineGlow = saturate((glowSample - softened) * 3.0);
                half spill = saturate((painted - glowSample) * 4.0);
                half rim = glowSample * (1.0 - body);
                half mist = saturate((mistSample - _MistFloor) / (1.0 - _MistFloor)) * lerp(1.0, 0.4, body);

                // Gas density: set by the large scale, textured by the turbulence. Dust lanes are
                // darker veins in front of the gas and the lines alike, which gives the cloud depth.
                half density = saturate(0.5 + (largeScale.b - 0.5) * 1.1 + (fineScale.r - 0.5) * 0.45);
                half dust = smoothstep(0.58, 0.85, largeScale.g * 0.7 + fineScale.b * 0.3);
                half gas = density * (1.0 - dust * _DustStrength);

                // Colour follows emission nebulae: mostly blue, rose-violet regions, and teal where the
                // gas is densest or the painting is lit. The lines keep the colour of starlight.
                half region = smoothstep(0.3, 0.7, largeScale.r);
                half3 gasColor = lerp(_NebulaColorA.rgb, _NebulaColorB.rgb, region * 0.5);
                gasColor = lerp(gasColor, _NebulaColorC.rgb, smoothstep(0.32, 0.5, painted) * 0.5 + smoothstep(0.65, 1.0, gas) * 0.35);
                half3 mistColor = lerp(_NebulaColorA.rgb, _NebulaColorB.rgb, region * 0.9);
                half3 lineColor = lerp(_LineTint.rgb, gasColor, 0.2) * (lerp(0.75, 1.05, density) * (1.0 - dust * 0.45));

                half bodyGlow = body * saturate(painted * 2.2) * gas * (0.45 + spill * 1.2) * _NebulaStrength;
                half rimGlow = rim * saturate(0.5 + (largeScale.b - 0.5) * 1.3) * _RimStrength;
                half mistGlow = mist * smoothstep(0.3, 0.85, density) * _MistStrength;

                half3 drawing = lineColor * (lightLines * _LineStrength)
                    + lerp(lineColor, gasColor, 0.5) * (lineGlow * _LineGlowStrength);
                half3 nebula = gasColor * (bodyGlow + rimGlow) + mistColor * mistGlow;

                if (_Reveal < 0.999)
                {
                    // The gas gathers first and the lines condense out of it behind a bright
                    // ionisation front; hiding runs the same path backwards.
                    const float frontWidth = 0.1;
                    float field = RevealField(uv, fineScale.g);
                    float nebulaThreshold = saturate(_Reveal * 1.35) * (1.0 + 2.0 * frontWidth) - frontWidth;
                    float lineThreshold = saturate(_Reveal * 1.35 - 0.35) * (1.0 + 2.0 * frontWidth) - frontWidth;
                    float nebulaVisible = smoothstep(field - frontWidth, field + frontWidth, nebulaThreshold);
                    float lineVisible = smoothstep(field - frontWidth, field + frontWidth, lineThreshold);
                    float front = lineVisible * (1.0 - lineVisible) * 4.0;
                    nebula *= nebulaVisible;
                    drawing = drawing * lineVisible
                        + lerp(_LineTint.rgb, _NebulaColorC.rgb, 0.5) * (front * (lightLines + painted * 0.15) * _RevealFrontStrength);
                }

                // Real stars keep the stage: wherever a figure star shines, the drawing steps aside
                // so the catalogue star is never covered or confused with the artwork.
                half drawingClearance = lerp(1.0 - _StarClearance, 1.0, clearance);
                half nebulaClearance = lerp(1.0 - _StarClearance * 0.7, 1.0, clearance);

                // Cloud-like border instead of the rectangle of the patch.
                float2 border = min(uv, 1.0 - uv);
                float edgeDistance = min(border.x, border.y);
                float cloudEdge = smoothstep(0.0, 0.14, max(edgeDistance + (fineScale.r - 0.5) * 0.06, 0.0))
                    * smoothstep(0.0, 0.015, edgeDistance);

                half3 color = drawing * drawingClearance + nebula * nebulaClearance;
                return half4(SamazTonemap(color * (_Opacity * cloudEdge)), 0.0);
            }
            ENDHLSL
        }
    }
}
