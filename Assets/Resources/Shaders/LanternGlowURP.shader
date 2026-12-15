Shader "Observatorio/LanternGlowURP"
{
    Properties
    {
        _GlowColor ("Glow Colour (HDR)", Color) = (6, 4.3, 2.7, 1)
        _GlowRadius ("Glow Radius (m)", Float) = 0.12
        _CoreFraction ("Core Fraction", Range(0.02, 1)) = 0.22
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
            Name "LanternGlow"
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

            CBUFFER_START(UnityPerMaterial)
                float4 _GlowColor;
                float _GlowRadius;
                float _CoreFraction;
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
                // A quad that always faces each eye, centred on the object's origin.
                float3 centerVS = TransformWorldToView(TransformObjectToWorld(float3(0.0, 0.0, 0.0)));
                float3 positionVS = centerVS + float3((input.uv * 2.0 - 1.0) * _GlowRadius, 0.0);
                output.positionHCS = TransformWViewToHClip(positionVS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float r = length(input.uv * 2.0 - 1.0);
                // A small bright flame inside a soft halo that fades out before the quad's edge.
                float core = exp(-(r * r) / (_CoreFraction * _CoreFraction));
                float halo = 0.12 * exp(-(r * r) / 0.12) * saturate(1.0 - r);
                return half4(SamazTonemap(_GlowColor.rgb * (core + halo)), 1.0);
            }
            ENDHLSL
        }
    }
}
