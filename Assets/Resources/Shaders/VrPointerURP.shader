Shader "Observatorio/VrPointerURP"
{
    Properties
    {
        _PointerColor ("Pointer Colour", Color) = (0.55, 0.8, 1, 1)
        _Intensity ("Intensity", Float) = 0.6
        _Shape ("Shape (0 beam, 1 cursor dot)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VrPointer"
            Tags { "LightMode" = "UniversalForward" }

            // A thin additive beam from the controller that fades out along its length, so it
            // shows where the hand aims without drawing a bright bar across the night sky.
            // With _Shape = 1 the same pass draws the cursor dot where the beam meets a menu.
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _PointerColor;
                float _Intensity;
                float _Shape;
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
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (_Shape > 0.5)
                {
                    // Cursor quad: a soft halo with a bright core.
                    float radius = length(input.uv * 2.0 - 1.0);
                    float halo = saturate(1.0 - radius);
                    float dotLight = (halo * halo + smoothstep(0.45, 0.25, radius)) * _Intensity;
                    return half4(_PointerColor.rgb * dotLight, 1.0);
                }

                // LineRenderer: u runs along the beam, v across it.
                float along = saturate(1.0 - input.uv.x);
                float across = saturate(1.0 - abs(input.uv.y * 2.0 - 1.0));
                float light = along * along * across * _Intensity;
                return half4(_PointerColor.rgb * light, 1.0);
            }
            ENDHLSL
        }
    }
}
