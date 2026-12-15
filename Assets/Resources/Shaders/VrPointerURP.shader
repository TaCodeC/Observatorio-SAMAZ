Shader "Observatorio/VrPointerURP"
{
    Properties
    {
        _PointerColor ("Pointer Colour", Color) = (0.55, 0.8, 1, 1)
        _Intensity ("Intensity", Float) = 0.6
        _Shape ("Shape (0 beam, 1 cursor dot, 2 sky ring)", Float) = 0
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
            // Premultiplied alpha: the beam and the sky ring return alpha 0 and so still add
            // light; the cursor returns its coverage and covers what is behind it, because added
            // blue light vanished on the white paper of the information cards.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "SkyAtInfinity.hlsl"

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
                output.positionHCS = TransformWorldToHClip(SamazSkyAtInfinity(TransformObjectToWorld(input.positionOS.xyz)));
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (_Shape > 1.5)
                {
                    // Sky ring (VrSkyCursor): a thin circle around the star the beam picks, with
                    // its centre left clear so the star itself stays visible.
                    float ringRadius = length(input.uv * 2.0 - 1.0);
                    float ringLight = (1.0 - smoothstep(0.07, 0.15, abs(ringRadius - 0.72))) * _Intensity;
                    return half4(_PointerColor.rgb * ringLight, 0.0);
                }

                if (_Shape > 0.5)
                {
                    // Cursor quad: a bright core (seen on the dark menus) inside a dark navy ring
                    // (seen on the white paper of the cards), edges smoothed over a pixel.
                    float radius = length(input.uv * 2.0 - 1.0);
                    float edge = max(fwidth(radius), 1e-3);
                    float core = 1.0 - smoothstep(0.42 - edge, 0.42 + edge, radius);
                    float disc = 1.0 - smoothstep(0.9 - edge, 0.9 + edge, radius);
                    half3 coreColour = lerp(_PointerColor.rgb, half3(1.0, 1.0, 1.0), 0.55) * (0.6 + 0.4 * _Intensity);
                    half3 ringColour = half3(0.02, 0.05, 0.16);
                    half alpha = max(core, disc * 0.92);
                    half3 premultiplied = coreColour * core + ringColour * (alpha - core);
                    return half4(premultiplied, alpha);
                }

                // LineRenderer: u runs along the beam, v across it.
                float along = saturate(1.0 - input.uv.x);
                float across = saturate(1.0 - abs(input.uv.y * 2.0 - 1.0));
                float light = along * along * across * _Intensity;
                return half4(_PointerColor.rgb * light, 0.0);
            }
            ENDHLSL
        }
    }
}
