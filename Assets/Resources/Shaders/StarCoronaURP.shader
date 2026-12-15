Shader "Observatorio/StarCoronaURP"
{
    Properties
    {
        _HaloColor ("Scattered Light Color", Color) = (1, 0.93, 0.85, 1)
        _HaloStrength ("Scattered Light Strength", Float) = 0.5
        _CoronaColor ("Corona Color", Color) = (1, 0.97, 0.93, 1)
        _CoronaIntensity ("Corona Intensity", Float) = 0.25
        _ChromosphereColor ("Chromosphere Color", Color) = (1, 0.32, 0.38, 1)
        _ChromosphereStrength ("Chromosphere Strength", Float) = 0.3
        _EruptionStrength ("Prominence Strength", Range(0, 1)) = 0
        _EnvelopeStrength ("Extended Envelope Strength", Float) = 0
        _Activity ("Activity", Range(0, 1)) = 0.5
        _SurfaceMotion ("Surface Motion", Range(0, 2)) = 1
        _ShellRadius ("Shell Radius (stellar radii)", Float) = 3
        _ProminenceSize ("Prominence Size", Range(0.25, 3)) = 1
        _StrandThickness ("Strand Thickness", Range(0.25, 4)) = 1
        _StrandContrast ("Strand Contrast", Range(0, 1)) = 0.6
        _EruptionRate ("Eruption Rate", Range(0, 1)) = 0.45
        _ProminenceSiteCount ("Prominence Sites", Range(0, 24)) = 12
        _ActivitySpeed ("Activity Speed", Range(0.1, 4)) = 1
        _ProminenceBrightness ("Prominence Brightness", Range(0, 4)) = 1
        _FlareBrightness ("Flare Brightness", Range(0, 4)) = 1
        _EjectionBrightness ("Ejection Brightness", Range(0, 4)) = 1
        _CoronaBrightness ("Corona Brightness", Range(0, 4)) = 1
        _HaloBrightness ("Halo Brightness", Range(0, 4)) = 1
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

            // The far side of the shell is only a canvas: each pixel works out analytically how
            // far its ray passes from the star, so the glow has no facets and fades smoothly. Rays
            // through the disk never get here, because the photosphere in front writes depth; what
            // stands in front of the disk is drawn by StarDetailURP from the same StarActivity code.
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Front

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SamazTonemap.hlsl"

            #include "SkyAtInfinity.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _HaloColor;
                float _HaloStrength;
                half4 _CoronaColor;
                float _CoronaIntensity;
                half4 _ChromosphereColor;
                float _ChromosphereStrength;
                float _EruptionStrength;
                float _EnvelopeStrength;
                float _Activity;
                float _SurfaceMotion;
                float _ShellRadius;
                float _ProminenceSize;
                float _StrandThickness;
                float _StrandContrast;
                float _EruptionRate;
                float _ProminenceSiteCount;
                float _ActivitySpeed;
                float _ProminenceBrightness;
                float _FlareBrightness;
                float _EjectionBrightness;
                float _CoronaBrightness;
                float _HaloBrightness;
                float _TimeSeed;
            CBUFFER_END

            // After the material properties: the activity code reads _TimeSeed.
            #include "StarActivity.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // 3D noise that re-rolls itself every `seconds`, blending smoothly between rolls.
            float EvolvingNoise3(float3 samplePoint, float time, float seconds)
            {
                float clock = time / seconds;
                float roll = floor(clock);
                float blend = smoothstep(0.0, 1.0, clock - roll);
                return lerp(
                    ActivityNoise3(samplePoint + roll * 17.1),
                    ActivityNoise3(samplePoint + (roll + 1.0) * 17.1),
                    blend);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(SamazSkyAtInfinity(positionWS));
                output.positionWS = positionWS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // The shell shares the star's centre; its radius is _ShellRadius stellar radii.
                float4x4 objectToWorld = GetObjectToWorldMatrix();
                float3x3 worldToObject = (float3x3)GetWorldToObjectMatrix();
                float3 center = objectToWorld._m03_m13_m23;
                float starRadius = 0.5 * length(objectToWorld._m00_m10_m20) / max(_ShellRadius, 1.0);
                float3 rayOrigin = SamazSkyRayOrigin(input.positionWS);
                float3 rayDirection = normalize(input.positionWS - rayOrigin);
                float3 toCenter = center - rayOrigin;
                // From the centre to the point where the ray passes closest: the sky-plane offset.
                float3 offset = rayDirection * dot(toCenter, rayDirection) - toCenter;
                float rawImpact = length(offset) / starRadius;
                float impact = max(rawImpact, 1.0);
                float height = impact - 1.0;
                // Stellar radii covered by one pixel. Features thinner than that are widened with
                // their energy kept, and fine texture fades, so a small star (the approach, or the
                // Sun in the sky) never breaks into a dotted rim.
                float pixel = max(fwidth(rawImpact), 1e-4);
                float fineDetail = saturate(1.5 - pixel * 80.0);

                // Position angle around the limb, measured from the star's north pole.
                float3 north = normalize(objectToWorld._m01_m11_m21);
                north = normalize(north - rayDirection * dot(north, rayDirection) + 1e-5);
                float3 east = cross(rayDirection, north);
                float angle = atan2(dot(offset, east), dot(offset, north));
                // Distance from the poles: 0 over a pole, 1 over the equator.
                float equator = abs(sin(angle));

                // Star space turns with the photosphere, so structure above the limb stays anchored
                // to the surface below it as the star rotates or the viewer walks around it.
                float time = _Time.y * _SurfaceMotion;
                float spin = StarSpin(time, _TimeSeed);
                float3 limbDirection = normalize(SpinAroundPole(mul(worldToObject, offset), spin));
                float seed = _TimeSeed * 97.0;

                // Light scattered around a very bright disk: what makes it read as incandescent
                // instead of a flat ball. Kept tight, so the corona's own structure shows beyond it.
                float halo = _HaloStrength * _HaloBrightness * (exp(-height * 22.0) * 0.85 + exp(-height * 6.0) * 0.15);

                // White-light corona, as in eclipse photographs: Baumbach's radial profile of the
                // K-corona, bright beneath broad helmet streamers over the equatorial belt and dark
                // over the coronal holes between them, with the streamers narrowing into long rays
                // as they climb and fine plumes over the poles.
                float r2 = impact * impact;
                float r4 = r2 * r2;
                float r8 = r4 * r4;
                float baumbach = (0.0532 / (r2 * sqrt(impact)) + 1.425 / (r4 * r2 * impact) + 2.565 / (r8 * r8 * impact)) / 4.0432;
                float helmets = ActivityNoise3(limbDirection * 2.6 + seed) * 0.65
                    + ActivityNoise3(limbDirection * 6.5 + seed + 5.0) * 0.35;
                float streamerBody = smoothstep(0.35, 0.75, helmets) * lerp(0.3, 1.0, equator);
                float rays = pow(saturate(helmets), lerp(2.0, 6.0, saturate(height * 0.6))) * lerp(0.3, 1.0, equator);
                float plumes = lerp(0.5, ActivityNoise3(limbDirection * 40.0 + seed + 9.0), fineDetail)
                    * (1.0 - equator) * exp(-height * 2.0);
                float inner = baumbach * (0.18 + 0.9 * streamerBody + plumes * 0.3);
                float outer = 0.07 / (r2 * sqrt(impact)) * (rays * 2.5 + plumes * 0.5);
                float corona = _CoronaIntensity * _CoronaBrightness * (inner + outer);

                // Chromosphere: a thin rim, about 1.5 % of the radius, fringed by spicules that
                // shoot up and fall back within a second or so.
                float chromosphereWidth = max(0.014, pixel);
                // Spicules only ripple the rim by ±30 %; once the rim has faded below 1/10000 of its
                // brightness that ripple is far beneath anything visible, and the noise is skipped.
                float spicules = height < chromosphereWidth * 9.2
                    ? EvolvingNoise3(limbDirection * 160.0 + seed + 13.0, time, 0.8)
                    : 0.5;
                float chromosphere = _ChromosphereStrength * (0.014 / chromosphereWidth)
                    * exp(-height / chromosphereWidth) * (1.0 + (spicules - 0.5) * 0.6 * fineDetail);

                // Prominences, surges, flares and ejections, traced in 3D along the whole ray: it
                // misses the disk, so nothing on it is hidden.
                float plasma = 0.0;
                float core = 0.0;
                float flare = 0.0;
                float ejecta = 0.0;
                if (_EruptionStrength > 0.001)
                {
                    float toStarUnits = 2.0 * _ShellRadius;
                    float3 origin = SpinAroundPole(mul(worldToObject, rayOrigin - center) * toStarUnits, spin);
                    float3 direction = normalize(SpinAroundPole(mul(worldToObject, rayDirection), spin));
                    // Activity keeps its own clock, so its pace can be tuned without changing the rotation.
                    ActivityLook look = MakeActivityLook(_ProminenceSize, _StrandThickness, _StrandContrast, _EruptionRate, _ProminenceSiteCount);
                    AccumulateStarActivity(origin, direction, 1e4, pixel, fineDetail, time * _ActivitySpeed, look,
                        plasma, core, flare, ejecta);
                }

                // The densest threads glow from H-alpha pink towards orange-white.
                half3 prominenceColor = lerp(_ChromosphereColor.rgb, half3(1.0, 0.55, 0.42), saturate(core * 0.15));

                // Red supergiants wrap their photosphere in a cool, clumpy molecular envelope; other
                // stars have none, and skip its noise.
                float envelope = 0.0;
                if (_EnvelopeStrength > 0.0)
                {
                    float clumps = ActivityNoise3(limbDirection * 4.5 + seed + 21.0) * 0.6
                        + ActivityNoise3(limbDirection * 12.0 + seed + 27.0) * 0.4;
                    envelope = _EnvelopeStrength * exp(-height * 4.0) * (0.45 + clumps);
                }
                half3 envelopeColor = _HaloColor.rgb * half3(1.0, 0.5, 0.26);

                half3 color = _HaloColor.rgb * halo
                    + _CoronaColor.rgb * (corona + ejecta * _EruptionStrength * _EjectionBrightness * 0.18)
                    + _ChromosphereColor.rgb * chromosphere
                    + prominenceColor * (plasma * _EruptionStrength * _ProminenceBrightness * 1.5)
                    + half3(1.0, 0.88, 0.8) * (flare * _EruptionStrength * _FlareBrightness * 1.2)
                    + envelopeColor * envelope;
                // Fade before the shell's edge, so the glow never ends in a visible circle.
                color *= 1.0 - smoothstep(0.7, 1.0, impact / max(_ShellRadius, 1.0));
                return half4(SamazTonemap(color), 1.0);
            }
            ENDHLSL
        }
    }
}
