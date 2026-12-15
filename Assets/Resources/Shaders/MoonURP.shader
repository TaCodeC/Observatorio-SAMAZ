// The Moon (LunarBodyRenderer): a quad facing the observer on which each pixel finds its point
// of the lunar sphere, with the LRO colour map (NASA SVS 4720, longitude 0 at its centre, east to
// the right, north up). Lit by the real direction of the Sun, so its phase is exact; sunlight
// follows Lommel-Seeliger (the regolith makes the full Moon look flat, not darker at its edge);
// the night side keeps a faint earthshine. The Earth's shadow is worked out per point from the
// real geometry of the day (umbra and penumbra at the Moon's distance), so a lunar eclipse eats
// into the disc as it really does and leaves the copper light refracted by the Earth's air.
// Drawn just before the Sun (Geometry-1) and added to the sky already drawn, whose airglow lies
// in front of the Moon; it writes depth, so the Sun, the stars and the figures behind it are
// hidden (SkyBackgroundURP hides the Milky Way behind it with _SamazMoonDisc). Every shader drawn
// in the headset needs the single-pass stereo macros below, or it reaches one eye only.
Shader "Observatorio/MoonURP"
{
    Properties
    {
        _MoonTex ("Moon (plate carrée, longitude 0 at the centre)", 2D) = "gray" {}
        _Intensity ("Intensity", Float) = 10
        _Earthshine ("Earthshine", Float) = 0.004
        _SunlightDirection ("Sunlight on the Moon (world)", Vector) = (0, 0, 1, 0)
        _ShadowAxis ("Earth's shadow axis (world)", Vector) = (0, 0, -1, 0)
        _MoonCentreKm ("Moon centre from the Earth's (km, world axes)", Vector) = (0, 0, 384400, 0)
        _ShadowRadiiKm ("Umbra, penumbra, Moon radius (km)", Vector) = (4600, 8000, 1737.4, 0)
        _SkyCenter ("Sky Center", Vector) = (0, 0, 0, 0)
        _HorizonClipEnabled ("Horizon Clip Enabled", Float) = 0
        _HorizonClipHeight ("Horizon Clip Height", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry-1"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Moon"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SamazTonemap.hlsl"
            #include "SkyAtInfinity.hlsl"
            #include "SkyAtmosphere.hlsl"

            TEXTURE2D(_MoonTex);
            SAMPLER(sampler_MoonTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MoonTex_ST;
                float4 _MoonTex_TexelSize;
                float _Intensity;
                float _Earthshine;
                float4 _SunlightDirection;
                float4 _ShadowAxis;
                float4 _MoonCentreKm;
                float4 _ShadowRadiiKm;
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
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionWS = positionWS;
                output.positionHCS = TransformWorldToHClip(SamazSkyAtInfinity(positionWS));
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_HorizonClipEnabled > 0.5)
                {
                    clip(input.positionWS.y - _SkyCenter.y - _HorizonClipHeight);
                }

                // The disc: x to the observer's right (the Moon's east), y to its north.
                float2 p = input.uv * 2.0 - 1.0;
                float radius = length(p);
                float edge = max(fwidth(radius), 1e-4);
                clip(1.0 + edge - radius);
                float coverage = 1.0 - smoothstep(1.0 - edge, 1.0 + edge, radius);
                float z = sqrt(saturate(1.0 - radius * radius));

                float3 right = normalize(UNITY_MATRIX_M._m00_m10_m20);
                float3 up = normalize(UNITY_MATRIX_M._m01_m11_m21);
                float3 away = normalize(UNITY_MATRIX_M._m02_m12_m22);
                float3 normal = normalize(right * p.x + up * p.y - away * z);

                // The point's selenographic longitude and latitude: the near side faces the Earth.
                float longitude = atan2(p.x, max(z, 1e-4));
                float latitude = asin(clamp(p.y, -1.0, 1.0));
                float2 uv = float2(0.5 + longitude * (0.5 * INV_PI), 0.5 + latitude * INV_PI);
                // The mip from how many texels of the half map span the disc, not from the
                // derivatives, which blow up at the poles and the far limb.
                float pixelsAcross = 2.0 / max(fwidth(p.x), 1e-5);
                float lod = log2(max(_MoonTex_TexelSize.z * 0.5 / pixelsAcross, 1.0));
                float3 albedo = SAMPLE_TEXTURE2D_LOD(_MoonTex, sampler_MoonTex, uv, lod).rgb;

                // Sunlight, Lommel-Seeliger, 1 at the centre of the full Moon; the terminator is
                // smoothed over a pixel.
                float incidence = dot(normal, _SunlightDirection.xyz);
                float lit = saturate(incidence / max(fwidth(incidence), 1e-4) + 0.5);
                float sunlit = lit * 2.0 * max(incidence, 0.0) / (max(incidence, 0.0) + z + 1e-4);

                // The Earth's shadow at this point: the share of the Sun's disc it still sees, from
                // the edge of the penumbra (all of it) to the edge of the umbra (none); inside the
                // umbra, sunlight bent through the Earth's air, red and brighter near its edge.
                float3 surfacePoint = _MoonCentreKm.xyz + normal * _ShadowRadiiKm.z;
                float along = dot(surfacePoint, _ShadowAxis.xyz);
                float offAxis = length(surfacePoint - along * _ShadowAxis.xyz);
                float umbra = _ShadowRadiiKm.x;
                float penumbra = _ShadowRadiiKm.y;
                float sunShare = along > 0.0 ? saturate((offAxis - umbra) / max(penumbra - umbra, 1.0)) : 1.0;
                float3 refracted = float3(0.32, 0.085, 0.025) * lerp(0.012, 0.06, saturate(offAxis / max(umbra, 1.0)));
                float3 light = sunlit * (sunShare.xxx + (1.0 - sunShare) * refracted);
                // Earthshine: the night side lit faintly by the Earth, which faces it full when the
                // Moon is new (_Earthshine already carries that).
                light += _Earthshine * z;

                float3 direction = normalize(input.positionWS - _SkyCenter.xyz);
                float3 transmission = SamazTransmission(SamazAirMassForDirection(direction));
                float3 colour = albedo * light * transmission * _Intensity;
                return half4(SamazTonemap(colour * coverage), 1.0);
            }
            ENDHLSL
        }
    }
}
