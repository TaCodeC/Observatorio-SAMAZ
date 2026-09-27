Shader "Observatorio/StarCoronaURP"
{
    Properties
    {
        _CoronaColor ("Corona Color", Color) = (1, 0.94, 0.84, 1)
        _CoronaIntensity ("Corona Intensity", Range(0, 1)) = 0.06
        _Activity ("Activity", Range(0, 1)) = 0.7
        _EruptionStrength ("Prominence Strength", Range(0, 1)) = 0.82
        _EruptionSpeed ("Prominence Speed", Range(0, 3)) = 0.82
        _TimeSeed ("Time Seed", Float) = 0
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
            Name "StarCorona"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Front

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoronaColor;
                float _CoronaIntensity;
                float _Activity;
                float _EruptionStrength;
                float _EruptionSpeed;
                float _TimeSeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float prominence : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // A small number of moving, tapered radial lobes produces silhouettes that read
                // as prominences at the solar limb.  It runs once per corona-mesh vertex (not
                // per screen pixel), so it is markedly cheaper than the reference's ray-marched
                // solar-storm volume and remains suitable for stereo mobile VR.
                float3 localDirection = normalize(input.positionOS.xyz);
                float longitude = atan2(localDirection.z, localDirection.x);
                float phase = _Time.y * _EruptionSpeed + _TimeSeed * 6.2831853;
                float broadLobe = 0.5 + 0.5 * sin(longitude * 5.0 + localDirection.y * 3.7 - phase * 0.78);
                float fineLobe = 0.5 + 0.5 * sin(longitude * 11.0 - localDirection.y * 6.1 + phase * 1.43 + 1.7);
                float travellingLobe = 0.5 + 0.5 * sin(longitude * 3.0 + localDirection.y * 7.0 - phase * 0.41 + 4.2);
                float lobeMask = max(pow(broadLobe, 5.0), pow(fineLobe * travellingLobe, 3.0));
                float latitudeFade = 0.62 + 0.38 * (1.0 - smoothstep(0.70, 0.98, abs(localDirection.y)));
                float pulse = 0.76 + 0.24 * sin(phase * 2.8 + longitude * 4.0);
                output.prominence = saturate(lobeMask * latitudeFade * pulse) * _Activity;

                // The shell already begins 28% above the photosphere.  The added radial span
                // keeps individual eruptions visible outside the limb even when the opaque disk
                // correctly occludes the back half of the corona.
                float radialExtension = 0.012 + output.prominence * (0.075 + _EruptionStrength * 0.205);
                float3 deformedPositionOS = input.positionOS.xyz + localDirection * radialExtension;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(deformedPositionOS);
                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 normalDirection = normalize(input.normalWS);
                float3 viewDirection = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                float edge = 1.0 - saturate(abs(dot(normalDirection, viewDirection)));
                float longitude = atan2(normalDirection.z, normalDirection.x);
                float lowFrequency = sin(longitude * 3.0 + _Time.y * 0.035 + _TimeSeed * 11.0);
                float fineFrequency = sin(longitude * 9.0 - normalDirection.y * 4.0 + _TimeSeed * 29.0);
                float streamer = saturate(0.66 + lowFrequency * 0.18 + fineFrequency * 0.12);
                float latitudeFade = 1.0 - smoothstep(0.72, 0.98, abs(normalDirection.y));
                float halo = pow(saturate(edge), 2.75) * lerp(0.72, 1.32, streamer) * (0.86 + latitudeFade * 0.14);
                // Red-orange plasma is intentionally concentrated in displaced lobes.  This
                // makes the activity legible as actual moving eruptions rather than a uniform
                // coloured glow, while the low-opacity white halo remains around the full limb.
                float prominenceGlow = pow(saturate(edge), 1.45) * input.prominence;
                float alpha = halo * _CoronaIntensity * (0.52 + _Activity * 0.48);
                alpha += prominenceGlow * (0.13 + _EruptionStrength * 0.26);
                half3 prominenceColor = lerp(_CoronaColor.rgb, half3(1.0, 0.16, 0.025), 0.72);
                half3 coronaColor = _CoronaColor.rgb * (0.76 + streamer * 0.32);
                coronaColor = lerp(coronaColor, prominenceColor * (1.05 + streamer * 0.34), prominenceGlow);
                return half4(coronaColor, alpha);
            }
            ENDHLSL
        }
    }
}
