Shader "Observatorio/ConstellationFigureLineURP"
{
    Properties
    {
        _LineColor ("Line Color", Color) = (0.35, 0.6, 1, 0.8)
        _EmissionStrength ("Emission Strength", Float) = 1.45
        _Opacity ("Opacity", Range(0, 1)) = 1
        _CoreFraction ("Core Fraction", Range(0.01, 1)) = 0.16
        _GlowStrength ("Glow Strength", Range(0, 2)) = 0.35
        _EndFadeDegrees ("End Fade Degrees", Float) = 0.25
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
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ConstellationFigureLine"
            Tags { "LightMode" = "UniversalForward" }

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

            #include "SkyAtInfinity.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _LineColor;
                float _EmissionStrength;
                float _Opacity;
                float _CoreFraction;
                float _GlowStrength;
                float _EndFadeDegrees;
                float4 _SkyCenter;
                float _HorizonClipEnabled;
                float _HorizonClipHeight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                // x: side of the ribbon (-1/+1); y/z: degrees from the trimmed start / to the trimmed end.
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                float horizonDistance : TEXCOORD1;
                half4 color : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // The ribbon is built around the observer's sky center, matching the star dome.
                float3 worldPosition = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(SamazSkyAtInfinity(worldPosition));
                output.uv = input.uv;
                output.color = input.color;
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

                float across = abs(input.uv.x);
                float pixel = max(fwidth(across), 1e-5);

                // Coverage-based anti-aliasing: the core edge is resolved over one screen pixel.
                // When the core is thinner than a pixel it is kept one pixel wide and dimmed by
                // its real coverage instead, so distant lines fade rather than shimmer in VR.
                float coverage = saturate(_CoreFraction / pixel);
                float coreEdge = max(_CoreFraction, pixel);
                float core = (1.0 - smoothstep(coreEdge - pixel, coreEdge + pixel, across)) * coverage;

                // The halo reaches zero exactly at the geometric edge of the ribbon, so the
                // polygon silhouette never shows.
                float halo = saturate(1.0 - across);
                float glow = halo * halo * _GlowStrength;

                float endFade = smoothstep(0.0, max(_EndFadeDegrees, 1e-4), min(input.uv.y, input.uv.z));
                float intensity = (core + glow) * endFade * input.color.a * _Opacity;

                // Additive blending expects premultiplied intensity.
                half3 rgb = _LineColor.rgb * input.color.rgb * (_LineColor.a * _EmissionStrength * intensity);
                return half4(SamazTonemap(rgb), 0.0);
            }
            ENDHLSL
        }
    }
}
