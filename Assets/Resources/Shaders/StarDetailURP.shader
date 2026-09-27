Shader "Observatorio/StarDetailURP"
{
    Properties
    {
        _BaseColor ("Photosphere Color", Color) = (1, 0.78, 0.42, 1)
        _CellColor ("Intergranular Lane Color", Color) = (0.82, 0.32, 0.08, 1)
        _RimColor ("Chromosphere Color", Color) = (1, 0.12, 0.03, 1)
        _EmissionStrength ("Emission Strength", Float) = 4
        _GranulationScale ("Granulation Scale", Float) = 3.7
        _GranulationSpeed ("Granulation Speed", Float) = 0.075
        _SurfaceMotion ("Surface Motion", Range(0, 2)) = 1
        _SolarStyle ("Solar Surface Profile", Range(0, 1)) = 0
        _Activity ("Activity", Range(0, 1)) = 0.7
        _ConvectionContrast ("Convection Contrast", Range(0, 1)) = 0.72
        _SpotStrength ("Sunspot Strength", Range(0, 1)) = 0.18
        _FaculaStrength ("Facula Strength", Range(0, 1)) = 0.12
        _LimbDarkening ("Limb Darkening", Range(0, 1)) = 0.95
        _ChromosphereStrength ("Chromosphere Strength", Range(0, 1)) = 0.07
        _TimeSeed ("Time Seed", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "StarDetail"
            Tags { "LightMode" = "UniversalForward" }

            Blend One Zero
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Visual approach inspired by "Sun" by Johannes Jendersie (CC BY 3.0):
            // https://www.shadertoy.com/view/4ldSWN
            // Reimplemented for URP/mobile VR. The original's ray-marched storm pass is
            // intentionally not ported; this shader has a bounded per-pixel cost instead.

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _CellColor;
                half4 _RimColor;
                float _EmissionStrength;
                float _GranulationScale;
                float _GranulationSpeed;
                float _SurfaceMotion;
                float _SolarStyle;
                float _Activity;
                float _ConvectionContrast;
                float _SpotStrength;
                float _FaculaStrength;
                float _LimbDarkening;
                float _ChromosphereStrength;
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
                float3 positionOS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash(float3 samplePoint)
            {
                samplePoint = frac(samplePoint * 0.3183099 + 0.1);
                samplePoint *= 17.0;
                return frac(samplePoint.x * samplePoint.y * samplePoint.z * (samplePoint.x + samplePoint.y + samplePoint.z));
            }

            float ValueNoise(float3 samplePoint)
            {
                float3 cell = floor(samplePoint);
                float3 fractionalPosition = frac(samplePoint);
                fractionalPosition = fractionalPosition * fractionalPosition * (3.0 - 2.0 * fractionalPosition);

                float n000 = Hash(cell + float3(0, 0, 0));
                float n100 = Hash(cell + float3(1, 0, 0));
                float n010 = Hash(cell + float3(0, 1, 0));
                float n110 = Hash(cell + float3(1, 1, 0));
                float n001 = Hash(cell + float3(0, 0, 1));
                float n101 = Hash(cell + float3(1, 0, 1));
                float n011 = Hash(cell + float3(0, 1, 1));
                float n111 = Hash(cell + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, fractionalPosition.x);
                float nx10 = lerp(n010, n110, fractionalPosition.x);
                float nx01 = lerp(n001, n101, fractionalPosition.x);
                float nx11 = lerp(n011, n111, fractionalPosition.x);
                float nxy0 = lerp(nx00, nx10, fractionalPosition.y);
                float nxy1 = lerp(nx01, nx11, fractionalPosition.y);
                return lerp(nxy0, nxy1, fractionalPosition.z);
            }

            float3 Hash33(float3 samplePoint)
            {
                samplePoint = frac(samplePoint * 0.1031);
                samplePoint += dot(samplePoint, samplePoint.yzx + 33.33);
                return frac((samplePoint.xxy + samplePoint.yzz) * samplePoint.zyx);
            }

            // Three samples replace the previous eight-value-noise path. Their advection is
            // intentionally pronounced enough to read as a living, boiling photosphere when
            // the inspected star fills the view, rather than as a frozen procedural texture.
            float SolarGranulation(
                float3 solarDirection,
                float phase,
                out float darkLane,
                out float hotFilament,
                out float turbulentCell)
            {
                float motion = 0.35 + _SurfaceMotion * 0.65;
                float3 flow = float3(
                    phase * (0.070 + _SurfaceMotion * 0.055),
                    sin(phase * 0.61 + solarDirection.z * 4.0) * (0.16 + _SurfaceMotion * 0.12),
                    phase * (0.048 + _SurfaceMotion * 0.043)
                ) * motion;
                float coarse = ValueNoise(solarDirection * (_GranulationScale * 1.15) + flow);
                float warp = coarse * 2.0 - 1.0;
                float medium = ValueNoise(
                    solarDirection * (_GranulationScale * 4.3)
                    + flow * 4.0
                    + float3(warp * 1.10, -warp * 0.70, warp * 0.85)
                );
                float micro = ValueNoise(
                    solarDirection * (_GranulationScale * 11.5)
                    - flow * 10.0
                    + float3(medium * 0.38, -medium * 0.24, medium * 0.31)
                );

                float brightCell = smoothstep(0.36, 0.70, medium);
                float ridge = 1.0 - abs(medium * 2.0 - 1.0);
                darkLane = saturate(
                    smoothstep(0.52, 0.88, ridge) * (0.72 + 0.28 * (1.0 - micro))
                );
                // A lightweight sphere-space equivalent of the supplied fBm reference's
                // turbulence: broad warped cells roll beneath the smaller hot filaments.
                float turbulence = 1.0 - abs(coarse * 2.0 - 1.0);
                turbulence *= turbulence;
                float rollingWave = sin(
                    dot(solarDirection, float3(7.3, -4.1, 5.7))
                    + phase * (0.48 + _SurfaceMotion * 0.36)
                ) * 0.5 + 0.5;
                turbulentCell = saturate(turbulence * (0.58 + rollingWave * 0.42)
                    + (medium - 0.5) * 0.30);
                float filamentPhase = medium * 8.0 + micro * 5.0
                    + dot(solarDirection, float3(3.7, -2.1, 4.9))
                    + phase * (0.72 + _SurfaceMotion * 0.46);
                hotFilament = pow(saturate(sin(filamentPhase) * 0.5 + 0.5), 5.0)
                    * (1.0 - darkLane) * smoothstep(0.32, 0.84, medium);
                return saturate(brightCell - darkLane * (0.38 + _ConvectionContrast * 0.42));
            }

            // Stable paired spots look more like magnetic active regions than thresholded
            // noise. Their centres stay inside observed low/mid-latitude activity belts.
            void SolarActiveRegions(
                float3 solarDirection,
                out float penumbra,
                out float umbra,
                out float facularArea)
            {
                penumbra = 0.0;
                umbra = 0.0;
                facularArea = 0.0;

                [unroll]
                for (int regionIndex = 0; regionIndex < 4; regionIndex++)
                {
                    float3 random = Hash33(float3(
                        _TimeSeed * 17.0 + regionIndex * 13.17,
                        regionIndex * 7.71 + 2.41,
                        regionIndex * 19.37 + 5.93
                    ));
                    float latitude = lerp(0.12, 0.42, random.y) * (random.z < 0.5 ? -1.0 : 1.0);
                    float2 longitude = normalize(random.xy * 2.0 - 1.0 + float2(0.013, 0.021));
                    float equatorialRadius = sqrt(saturate(1.0 - latitude * latitude));
                    float3 regionCenter = float3(
                        longitude.x * equatorialRadius,
                        latitude,
                        longitude.y * equatorialRadius
                    );
                    float3 east = normalize(float3(-regionCenter.z, 0.0, regionCenter.x));
                    float regionRadius = lerp(0.018, 0.050, random.x) * (0.75 + _Activity * 0.35);
                    float pairOffset = regionRadius * 1.05;
                    float3 firstSpot = normalize(regionCenter + east * pairOffset);
                    float3 secondSpot = normalize(regionCenter - east * pairOffset);
                    float firstDistance = sqrt(saturate(0.5 * (1.0 - dot(solarDirection, firstSpot))));
                    float secondDistance = sqrt(saturate(0.5 * (1.0 - dot(solarDirection, secondSpot))));
                    float spotDistance = min(firstDistance, secondDistance);
                    float active = saturate((_Activity - (0.12 + random.y * 0.48)) * 2.5);
                    float regionPenumbra = 1.0 - smoothstep(
                        regionRadius * 0.82,
                        regionRadius * 1.65,
                        spotDistance
                    );
                    float regionUmbra = 1.0 - smoothstep(
                        regionRadius * 0.20,
                        regionRadius * 0.70,
                        spotDistance
                    );
                    float surroundingFacula = 1.0 - smoothstep(
                        regionRadius * 1.15,
                        regionRadius * 2.75,
                        spotDistance
                    );

                    penumbra = max(penumbra, regionPenumbra * active);
                    umbra = max(umbra, regionUmbra * active);
                    facularArea = max(facularArea, (surroundingFacula - regionPenumbra) * active);
                }

                penumbra = saturate(penumbra);
                umbra = saturate(umbra);
                facularArea = saturate(facularArea);
            }

            float3 RotateAroundY(float3 direction, float angle)
            {
                float sine;
                float cosine;
                sincos(angle, sine, cosine);
                return float3(
                    direction.x * cosine - direction.z * sine,
                    direction.y,
                    direction.x * sine + direction.z * cosine
                );
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.positionOS = input.positionOS.xyz;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 surfaceDirection = normalize(input.positionOS);
                // The detail view is intentionally a short time-lapse: ordinary solar rotation
                // is too slow to read in an inspection session. Convection remains faster than
                // the active-region drift, preserving the layered movement of the reference.
                float granulationPhase = _Time.y * (0.36 + _GranulationSpeed * 5.2)
                    + _TimeSeed * 6.2831853;
                float latitudeSquared = surfaceDirection.y * surfaceDirection.y;
                float differentialRotation = _Time.y * (0.035 + _GranulationSpeed * 0.42)
                    * (1.0 - latitudeSquared * 0.30) * (0.45 + _SurfaceMotion * 0.55)
                    + _TimeSeed * 1.71;
                float3 solarDirection = RotateAroundY(surfaceDirection, differentialRotation);
                float darkLane;
                float hotFilament;
                float turbulentCell;
                float granulation = SolarGranulation(
                    solarDirection,
                    granulationPhase,
                    darkLane,
                    hotFilament,
                    turbulentCell
                );
                float penumbra;
                float umbra;
                float facularArea;
                SolarActiveRegions(solarDirection, penumbra, umbra, facularArea);

                // Intergranular lanes are only moderately cooler than the photosphere. Keeping
                // this range subtle prevents the red "lava" appearance of the earlier version.
                // Detail view deliberately uses a time-lapse contrast, closer to the reference
                // than a scientific continuum image. Bloom then turns the hottest features into
                // the animated plasma impression without another post-process.
                float convectiveContrast = 0.18 + _ConvectionContrast * 0.25;
                half3 laneColor = lerp(_BaseColor.rgb * 0.64, _CellColor.rgb, 0.42);
                half3 photosphere = _BaseColor.rgb * lerp(
                    1.0 - convectiveContrast,
                    1.0 + convectiveContrast * 0.55,
                    granulation
                );
                photosphere = lerp(photosphere, laneColor, darkLane * 0.70);
                // The solar profile borrows the warm/dark turbulent contrast of the supplied
                // fBm reference, evaluated from the 3D sphere direction so it stays continuous
                // as the globe rotates instead of behaving like a screen-space quad.
                half3 solarLane = half3(0.16, 0.008, 0.001);
                half3 solarFire = half3(1.0, 0.46, 0.045);
                photosphere = lerp(photosphere, solarLane, darkLane * _SolarStyle * 0.34);
                photosphere = lerp(
                    photosphere,
                    solarFire,
                    saturate(hotFilament * 0.60 + turbulentCell * 0.30) * _SolarStyle * 0.58
                );
                // Fast, small hot filaments make the flow perceptible without the full-screen
                // raymarch used by the visual reference.
                photosphere += _BaseColor.rgb * hotFilament
                    * (0.075 + _Activity * 0.095) * _SurfaceMotion;
                float penumbraOpacity = penumbra * (0.42 + _SpotStrength * 0.58);
                float umbraOpacity = umbra * (0.65 + _SpotStrength * 0.35);
                photosphere = lerp(photosphere, photosphere * 0.48, penumbraOpacity);
                photosphere = lerp(photosphere, _BaseColor.rgb * 0.11, umbraOpacity);
                float3 viewDirection = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                float mu = saturate(dot(normalize(input.normalWS), viewDirection));
                float oneMinusMu = 1.0 - mu;
                // Quadratic limb law for the HMI visible-continuum band. The observed solar
                // coefficients are u=0.836 and v=-0.204; the property lets other star types
                // soften the effect while keeping the Sun near the measured curve.
                float limbU = 0.836 * _LimbDarkening;
                float limbV = -0.204 * _LimbDarkening;
                float limb = max(0.24, 1.0 - limbU - limbV + limbU * mu + limbV * mu * mu);
                // Faculae brighten most clearly off-centre, rather than forming a uniform rim.
                float faculaVisibility = smoothstep(0.20, 0.55, oneMinusMu)
                    * (1.0 - smoothstep(0.78, 0.98, oneMinusMu));
                float faculae = facularArea * _FaculaStrength * faculaVisibility;
                float chromosphere = pow(oneMinusMu, 14.0) * _ChromosphereStrength
                    * (0.55 + _Activity * 0.45);

                half3 emittedColor = photosphere * limb;
                half3 plasmaColor = lerp(_BaseColor.rgb, half3(1.0, 0.18, 0.025), 0.62);
                plasmaColor = lerp(plasmaColor, half3(1.0, 0.26, 0.012), _SolarStyle);
                emittedColor += plasmaColor * hotFilament
                    * (0.18 + _Activity * 0.34) * limb * _SurfaceMotion
                    * (1.0 + _SolarStyle * 0.72);
                emittedColor += _BaseColor.rgb * (faculae * limb * 0.18);
                emittedColor += _RimColor.rgb * chromosphere;
                return half4(emittedColor * _EmissionStrength, 1.0);
            }
            ENDHLSL
        }
    }
}
