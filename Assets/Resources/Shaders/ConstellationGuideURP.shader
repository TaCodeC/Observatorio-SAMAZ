Shader "Observatorio/ConstellationGuideURP"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.55, 0.78, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.3
        _EdgeSoftness ("Edge Softness", Range(0.01, 1)) = 0.7
        _CoreBoost ("Core Boost", Range(0, 2)) = 0.5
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
            Name "ConstellationGuide"
            Tags { "LightMode" = "UniversalForward" }

            // Straight alpha blending, unlike the additive stroke shader: the guide has to read
            // as translucent glass over the sky instead of glowing like a completed trace.
            Blend SrcAlpha OneMinusSrcAlpha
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
                half4 _Tint;
                float _Opacity;
                float _EdgeSoftness;
                float _CoreBoost;
                float4 _SkyCenter;
                float _HorizonClipEnabled;
                float _HorizonClipHeight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD2;
                float horizonDistance : TEXCOORD1;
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

                // uv.x runs across the ribbon width, so the silhouette can fade out softly and
                // the strip never shows the hard polygon edge of a screen-facing quad strip.
                float across = abs(input.uv.x * 2.0 - 1.0);
                float edgeFade = 1.0 - smoothstep(saturate(1.0 - _EdgeSoftness), 1.0, across);
                float core = pow(saturate(1.0 - across), 3.0);

                // Vertex colour carries the per-segment state: already traced segments arrive
                // with a lower alpha so the guide dissolves as the player advances.
                float alpha = _Opacity * input.color.a * edgeFade;
                half3 rgb = _Tint.rgb * input.color.rgb * (1.0 + core * _CoreBoost);
                return half4(SamazTonemap(rgb), alpha);
            }
            ENDHLSL
        }
    }
}
