Shader "Observatorio/ConstellationTargetHintURP"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.42, 0.9, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.36
        _Pulse ("Pulse", Range(0, 1)) = 0.5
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
            Name "ConstellationTargetHint"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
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
                float _Pulse;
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(SamazSkyAtInfinity(positionInputs.positionWS));
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 centeredUv = input.uv * 2.0 - 1.0;
                float radius = length(centeredUv);
                float outerFade = 1.0 - smoothstep(0.78, 1.0, radius);
                float softCore = exp(-radius * radius * 3.6) * 0.34;
                float ringRadius = 0.66 + (_Pulse - 0.5) * 0.06;
                float ring = 1.0 - smoothstep(0.035, 0.075, abs(radius - ringRadius));
                float intensity = (softCore + ring * 0.78) * outerFade;
                float alpha = intensity * _Opacity;
                return half4(SamazTonemap(_Tint.rgb * (0.55 + ring * 0.7)), alpha);
            }
            ENDHLSL
        }
    }
}
