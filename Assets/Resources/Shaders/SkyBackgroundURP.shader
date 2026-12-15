Shader "Observatorio/SkyBackgroundURP"
{
    Properties
    {
        _MilkyWayTex ("Milky Way (asinh-encoded, J2000 plate carrée)", 2D) = "black" {}
        _MilkyWayKnee ("Milky Way Encoding Knee", Float) = 0.004
        _MilkyWayDecodeScale ("Milky Way Decode Scale (asinh(vmax/knee))", Float) = 6.6201
        _MilkyWayToSkyUnits ("Milky Way To Zenith Airglow Units", Float) = 54.2
        _MilkyWayStrength ("Milky Way Strength", Float) = 1
        _MilkyWaySaturation ("Milky Way Saturation", Range(0, 1)) = 0.35
        _MilkyWayLodBias ("Milky Way Mip Bias (headset)", Float) = 0
        _HeadsetBlackPoint ("Black Point (headset, fraction of the zenith airglow)", Float) = 0
        _AirglowStrength ("Airglow Strength", Float) = 1
        _AirglowColor ("Airglow Colour", Color) = (0.8, 0.9, 1.2, 1)
        _ScatteredSkyFactor ("Scattered Sky Factor", Float) = 2
        _GroundAlbedo ("Ground Albedo", Float) = 0.12
        _GroundColor ("Ground Colour", Color) = (0.55, 0.6, 0.7, 1)
        _SkyExposure ("Sky Exposure", Float) = 0.0025
        _SkyCenter ("Sky Center", Vector) = (0, 0, 0, 0)
        _HorizonEnabled ("Horizon Enabled", Float) = 0
        _HorizonSin ("Horizon Sine", Float) = 0
        _OceanWaveTex ("Ocean Slopes (RG)", 2D) = "gray" {}
        _OceanWaveTexSize ("Ocean Slope Texture Size", Float) = 256
        _OceanEyeHeight ("Ocean Eye Height (m)", Float) = 3
        _OceanLayer0 ("Ocean Swell Layer (1/tile, scroll xy, slope scale)", Vector) = (0.027, 0.02, 0.02, 0.2)
        _OceanLayer1 ("Ocean Wind-Wave Layer (1/tile, scroll xy, slope scale)", Vector) = (0.11, -0.05, 0.05, 0.2)
        _OceanLayer2 ("Ocean Ripple Layer (1/tile, scroll xy, slope scale)", Vector) = (0.45, 0.05, -0.1, 0.2)
        _OceanLayerRotations ("Ocean Layer 1 and 2 Rotations (cos1, sin1, cos2, sin2)", Vector) = (0.8, 0.6, 0.33, -0.95)
        _OceanLayerVariance ("Ocean Slope Variance Per Layer", Float) = 0.0037
        _OceanUnresolvedSlope ("Ocean Unresolved RMS Slope", Float) = 0.086
        _OceanWaterColor ("Ocean Upwelling Colour", Color) = (0.02, 0.035, 0.05, 1)
        _OceanHorizontalExtinction ("Ocean Horizontal Extinction (mag/km RGB)", Vector) = (0.07, 0.093, 0.14, 0)
        _OceanLanternPosition ("Lantern Position (xyz, w = on)", Vector) = (0, 1, 0, 0)
        _OceanLanternColor ("Lantern Intensity (rgb, sky units·m²) and Range (w)", Vector) = (4000, 3000, 2000, 12)
        _OceanLanternSpot ("Lantern Spot Direction (xyz) and Outer Cosine (w)", Vector) = (0, -1, 0, -2)
        _OceanLanternSpotInner ("Lantern Spot Inner Cosine", Float) = -1
        _OceanLanternScatter ("Water Body Reflectance (RGB)", Color) = (0.015, 0.04, 0.05, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Background"
            "Queue" = "Background"
            "IgnoreProjector" = "True"
            "PreviewType" = "Skybox"
        }

        Pass
        {
            Name "SkyBackground"
            Tags { "LightMode" = "UniversalForward" }

            // Added on top of the camera's clear colour, behind every star and overlay.
            Blend One One
            ZWrite Off
            ZTest LEqual
            // Seen from its centre, every view ray meets the sphere once.
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            // Open sea below the horizon instead of dark land. A keyword, so the land variant
            // pays nothing for it.
            #pragma multi_compile_local _ _SKY_GROUND_OCEAN

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SamazTonemap.hlsl"

            #include "SkyAtInfinity.hlsl"

            // The Moon's disc as drawn (LunarBodyRenderer): xyz its direction from the sky's
            // centre, w one minus the cosine of its radius (0: no Moon). The Milky Way behind it is
            // hidden; the airglow, which lies in front of the Moon, is not.
            float4 _SamazMoonDisc;
            #include "SkyAtmosphere.hlsl"

            #define OCEAN_MAX_GLINT_STARS 8

            TEXTURE2D(_MilkyWayTex);
            SAMPLER(sampler_MilkyWayTex);
            TEXTURE2D(_OceanWaveTex);
            SAMPLER(sampler_OceanWaveTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MilkyWayTex_ST;
                float4 _MilkyWayTex_TexelSize;
                float _MilkyWayLodBias;
                float _HeadsetBlackPoint;
                float _MilkyWayKnee;
                float _MilkyWayDecodeScale;
                float _MilkyWayToSkyUnits;
                float _MilkyWayStrength;
                float _MilkyWaySaturation;
                float _AirglowStrength;
                float4 _AirglowColor;
                float _ScatteredSkyFactor;
                float _GroundAlbedo;
                float4 _GroundColor;
                float _SkyExposure;
                float4 _SkyCenter;
                float _HorizonEnabled;
                float _HorizonSin;
                float4 _OceanWaveTex_ST;
                float _OceanWaveTexSize;
                float _OceanEyeHeight;
                float4 _OceanLayer0;
                float4 _OceanLayer1;
                float4 _OceanLayer2;
                float4 _OceanLayerRotations;
                float _OceanLayerVariance;
                float _OceanUnresolvedSlope;
                float4 _OceanWaterColor;
                float4 _OceanHorizontalExtinction;
                float4 _OceanLanternPosition;
                float4 _OceanLanternColor;
                float4 _OceanLanternSpot;
                float _OceanLanternSpotInner;
                float4 _OceanLanternScatter;
            CBUFFER_END

            // Rows of the inverse of StellarVaultRenderer.RaDecToWorld (a pure rotation).
            float4 _WorldToRaDecRow0;
            float4 _WorldToRaDecRow1;
            float4 _WorldToRaDecRow2;

            // Brightest stars above the horizon, for their reflections on the water: xyz = world
            // direction; rgb = colour × flux × atmospheric transmission in zenith-airglow units·sr.
            float4 _OceanStarDirections[OCEAN_MAX_GLINT_STARS];
            float4 _OceanStarColors[OCEAN_MAX_GLINT_STARS];
            float _OceanStarCount;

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

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(SamazSkyAtInfinity(output.positionWS));
                return output;
            }

            // van Rhijn: a thin emitting layer 90 km up looks brighter towards the horizon.
            float VanRhijn(float sinAltitude)
            {
                const float ratioSquared = 0.97234; // (6371 / 6461)^2
                float cosSquared = 1.0 - saturate(sinAltitude * sinAltitude);
                return rsqrt(max(1.0 - ratioSquared * cosSquared, 1e-4));
            }

            // Same convention as CelestialSphereMath.EquirectangularUv (NASA SVS maps).
            float2 MilkyWayUv(float3 worldDirection)
            {
                float3 e = float3(
                    dot(_WorldToRaDecRow0.xyz, worldDirection),
                    dot(_WorldToRaDecRow1.xyz, worldDirection),
                    dot(_WorldToRaDecRow2.xyz, worldDirection)
                );
                float rightAscension = atan2(e.x, e.z);
                float declination = asin(clamp(e.y, -1.0, 1.0));
                return float2(frac(0.5 - rightAscension * (0.5 * INV_PI)), 0.5 + declination * INV_PI);
            }

            float3 DecodeMilkyWay(float3 encoded)
            {
                // Inverse of Tools/build_milky_way_background.py: v = knee * sinh(e * asinh(vmax / knee)).
                float3 surfaceBrightness = _MilkyWayKnee * sinh(encoded * _MilkyWayDecodeScale);
                float3 sky = surfaceBrightness * _MilkyWayToSkyUnits;

                // Faint extended light is seen with rod vision, which is nearly colourless.
                float luminance = dot(sky, float3(0.2126, 0.7152, 0.0722));
                return lerp(luminance.xxx, sky, _MilkyWaySaturation) * _MilkyWayStrength;
            }

            // Natural sky glow in zenith-airglow units: the airglow layer seen through the air,
            // plus the light the air scatters back into the line of sight. In a scattering
            // atmosphere lit by the whole sky, what extinction removes is largely replaced, so the
            // horizon ends up about a magnitude brighter than the zenith, as measured at dark sites.
            float3 Airglow(float sinAltitude, float3 transmission)
            {
                if (_SamazAtmosphereEnabled < 0.5)
                {
                    return float3(0.0, 0.0, 0.0);
                }

                float3 direct = VanRhijn(sinAltitude) * transmission;
                float3 scattered = _ScatteredSkyFactor * (1.0 - transmission);
                return (direct + scattered) * _AirglowColor.rgb * _AirglowStrength;
            }

            float InterleavedGradientNoise(float2 pixel)
            {
                return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
            }

#if defined(_SKY_GROUND_OCEAN)
            // Mirrors Samaz.Observatory.Astronomy.SeaSurfaceOptics.SchlickFresnel.
            float WaterFresnel(float cosIncidence)
            {
                float m = 1.0 - saturate(cosIncidence);
                float m2 = m * m;
                return 0.0211 + 0.9789 * m2 * m2 * m;
            }

            // Smith masking for a Beckmann surface, Schlick's fit (k = m √(2/π)).
            float SmithMasking(float cosine, float k)
            {
                return cosine / (cosine * (1.0 - k) + k);
            }

            struct OceanLayer
            {
                float2 uv;
                float2 uvDx;
                float2 uvDy;
                float keep;
            };

            struct OceanSurface
            {
                float distance;
                float3 position;
                OceanLayer swell;
                OceanLayer windWaves;
                OceanLayer ripples;
                float unresolvedVariance;
            };

            float2 RotateUv(float2 position, float2 cosineSine)
            {
                return float2(cosineSine.x * position.x - cosineSine.y * position.y,
                              cosineSine.y * position.x + cosineSine.x * position.y);
            }

            // Waves that shrink below a few texels per pixel fade out of the normal and their slope
            // variance moves into the microfacet roughness: the total stays the Cox-Munk value for
            // the wind at every distance, and the tile never repeats visibly on the far sea.
            OceanLayer PrepareLayer(float2 position, float4 layer)
            {
                OceanLayer result;
                result.uv = position * layer.x + layer.yz * _Time.y;
                result.uvDx = ddx(result.uv);
                result.uvDy = ddy(result.uv);
                float texels = max(max(dot(result.uvDx, result.uvDx), dot(result.uvDy, result.uvDy)), 1e-12)
                    * _OceanWaveTexSize * _OceanWaveTexSize;
                float mipLevel = 0.5 * log2(texels);
                result.keep = 1.0 - saturate((mipLevel - 0.5) / 3.5);
                return result;
            }

            // Everything that needs screen derivatives is computed here, before the horizon
            // branch, because derivatives are undefined inside divergent control flow.
            OceanSurface PrepareOcean(float3 cameraPosition, float3 ray)
            {
                OceanSurface surface;
                float height = max(cameraPosition.y - (_SkyCenter.y - _OceanEyeHeight), 0.01);
                // A flat sea; the distance is capped beyond the 6 km horizon of a 3 m deck.
                surface.distance = min(height / max(-ray.y, 1e-4), 20000.0);
                float2 position = cameraPosition.xz + ray.xz * surface.distance;
                surface.position = float3(position.x, _SkyCenter.y - _OceanEyeHeight, position.y);
                surface.swell = PrepareLayer(position, _OceanLayer0);
                surface.windWaves = PrepareLayer(RotateUv(position, _OceanLayerRotations.xy), _OceanLayer1);
                surface.ripples = PrepareLayer(RotateUv(position, _OceanLayerRotations.zw), _OceanLayer2);
                float3 keep = float3(surface.swell.keep, surface.windWaves.keep, surface.ripples.keep);
                surface.unresolvedVariance = _OceanUnresolvedSlope * _OceanUnresolvedSlope
                    + _OceanLayerVariance * dot(1.0 - keep * keep, float3(1.0, 1.0, 1.0));
                return surface;
            }

            float2 LayerSlope(OceanLayer layer, float scale)
            {
                float2 encoded = SAMPLE_TEXTURE2D_GRAD(_OceanWaveTex, sampler_OceanWaveTex, layer.uv, layer.uvDx, layer.uvDy).rg;
                return (encoded * 2.0 - 1.0) * (scale * layer.keep);
            }

            // Cook-Torrance specular term of a Beckmann surface, without the incoming light:
            // F D G / (4 n·v), the n·l of the BRDF cancelling against that of the irradiance.
            float WaterSpecular(float3 normal, float3 view, float3 toLight, float normalDotView, float variance, float maskingK, float maskingView)
            {
                float3 halfVector = normalize(toLight + view);
                float normalDotHalf = dot(normal, halfVector);
                float normalDotLight = dot(normal, toLight);
                if (normalDotHalf <= 0.0 || normalDotLight <= 0.0)
                {
                    return 0.0;
                }

                float cos2 = normalDotHalf * normalDotHalf;
                float distribution = exp((cos2 - 1.0) / (cos2 * variance)) / (PI * variance * cos2 * cos2);
                float masking = maskingView * SmithMasking(normalDotLight, maskingK);
                return WaterFresnel(dot(view, halfVector)) * distribution * masking / (4.0 * normalDotView);
            }

            // Radiance of the sea in zenith-airglow units: the sky mirrored by the waves (Fresnel),
            // the glints of the brightest stars (Cook-Torrance with a Beckmann distribution), the
            // faint light coming up from the water, and the airlight in front of distant water.
            float3 OceanRadiance(OceanSurface surface, float3 ray, float3 horizonSky)
            {
                float2 slope = LayerSlope(surface.swell, _OceanLayer0.w)
                    + LayerSlope(surface.windWaves, _OceanLayer1.w)
                    + LayerSlope(surface.ripples, _OceanLayer2.w);
                float3 normal = normalize(float3(-slope.x, 1.0, -slope.y));
                float3 view = -ray;
                float roughness = sqrt(surface.unresolvedVariance);
                float normalDotView = max(dot(normal, view), 1e-3);

                // At grazing angles the unresolved facets lean towards the viewer, so the averaged
                // reflectance stays below 1 and the sea horizon reads darker than the sky above it.
                float fresnel = WaterFresnel(max(normalDotView, roughness));

                float3 reflected = reflect(ray, normal);
                reflected.y = max(reflected.y, 0.02);
                reflected = normalize(reflected);
                float3 reflectedTransmission = SamazTransmission(SamazAirMass(reflected.y));
                // The reflection is blurred over about 2·roughness radians of sky.
                float blurTexels = 2.0 * roughness * _MilkyWayTex_TexelSize.z / (2.0 * PI);
                float3 encoded = SAMPLE_TEXTURE2D_LOD(_MilkyWayTex, sampler_MilkyWayTex, MilkyWayUv(reflected), log2(max(blurTexels, 1.0))).rgb;
                float3 skyReflection = DecodeMilkyWay(encoded) * reflectedTransmission + Airglow(reflected.y, reflectedTransmission);
                float3 radiance = fresnel * skyReflection;

                float variance = surface.unresolvedVariance;
                float maskingK = roughness * 0.7978846;
                float maskingView = SmithMasking(normalDotView, maskingK);
                int starCount = (int)_OceanStarCount;
                [loop]
                for (int index = 0; index < starCount; index++)
                {
                    radiance += WaterSpecular(normal, view, _OceanStarDirections[index].xyz, normalDotView, variance, maskingK, maskingView)
                        * _OceanStarColors[index].rgb;
                }

                // The lantern next to the observer: inverse-square light, windowed to zero at its
                // range like URP's punctual lights and limited to its cone when it is a spot. It
                // glints on the waves and lights the water body, which sends back blue-green light.
                if (_OceanLanternPosition.w > 0.5)
                {
                    float3 toLantern = _OceanLanternPosition.xyz - surface.position;
                    float distanceSquared = max(dot(toLantern, toLantern), 0.01);
                    float3 lanternDirection = toLantern * rsqrt(distanceSquared);
                    float rangeRatio = distanceSquared / (_OceanLanternColor.w * _OceanLanternColor.w);
                    float window = saturate(1.0 - rangeRatio * rangeRatio);
                    float cone = saturate((dot(-lanternDirection, _OceanLanternSpot.xyz) - _OceanLanternSpot.w)
                        / max(_OceanLanternSpotInner - _OceanLanternSpot.w, 1e-4));
                    float3 irradiance = _OceanLanternColor.rgb * (window * window * cone / distanceSquared);
                    float lanternIncidence = saturate(dot(normal, lanternDirection));
                    radiance += WaterSpecular(normal, view, lanternDirection, normalDotView, variance, maskingK, maskingView) * irradiance;
                    radiance += (1.0 - WaterFresnel(lanternIncidence)) * (1.0 - fresnel) * INV_PI * lanternIncidence
                        * _OceanLanternScatter.rgb * irradiance;
                }

                // Sunlight never reaches a night sea, so the water body only re-emits a trace of
                // the sky light that entered it.
                radiance += (1.0 - fresnel) * _OceanWaterColor.rgb * _ScatteredSkyFactor * _AirglowStrength;

                float3 pathTransmission = exp2(-0.4 * 3.32192809 * _OceanHorizontalExtinction.rgb * (surface.distance * 0.001));
                return radiance * pathTransmission + horizonSky * (1.0 - pathTransmission);
            }
#endif

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 direction = normalize(input.positionWS - _SkyCenter.xyz);

                // Derivatives first, outside any branch (see PrepareOcean).
                float2 milkyWayUv = MilkyWayUv(direction);
                float2 milkyWayDx = ddx(milkyWayUv);
                float2 milkyWayDy = ddy(milkyWayUv);
                // The u coordinate jumps from 1 to 0 at α = 0h; unwrap its derivatives so the GPU
                // does not pick the smallest mip level along that line.
                milkyWayDx.x -= round(milkyWayDx.x);
                milkyWayDy.x -= round(milkyWayDy.x);
                // Near the celestial poles a row of the plate carrée map shrinks to a point: a pixel
                // there spans many texels in right ascension, but only cos δ as much sky. Measured
                // in texels the GPU would pick a coarse mip and smear the pole into radial streaks
                // that converge on it; scaled by cos δ the mip follows the pixel's real size on the
                // sky (the map's light is smoothed in angle, so no detail aliases there).
                float cosDeclination = sin(milkyWayUv.y * PI);
                milkyWayDx.x *= cosDeclination;
                milkyWayDy.x *= cosDeclination;
                // In the headset a coarser mip (SkyBackgroundRenderer.headsetMilkyWayLodBias): the
                // headset shows the map about one texel per pixel, the PC's Game view reduced, where
                // the mipmaps average it; the bias gives the headset the PC's softer Milky Way.
                float milkyWayLodScale = exp2(_MilkyWayLodBias);
                milkyWayDx *= milkyWayLodScale;
                milkyWayDy *= milkyWayLodScale;
#if defined(_SKY_GROUND_OCEAN)
                // Traced from each eye, so nearby waves get real stereo depth in the headset.
                float3 cameraPosition = GetCameraPositionWS();
                float3 ray = normalize(input.positionWS - SamazSkyRayOrigin(input.positionWS));
                OceanSurface ocean = PrepareOcean(cameraPosition, ray);
#endif

                // Behind the Moon (derivatives outside the horizon branch, like the others).
                float fromMoonCentre = 1.0 - dot(direction, _SamazMoonDisc.xyz);
                float moonEdge = max(fwidth(fromMoonCentre), 1e-7);
                float behindMoon = _SamazMoonDisc.w > 0.0
                    ? 1.0 - smoothstep(_SamazMoonDisc.w - moonEdge, _SamazMoonDisc.w + moonEdge, fromMoonCentre)
                    : 0.0;

                float3 sky;
                if (_HorizonEnabled > 0.5 && direction.y < _HorizonSin)
                {
                    float3 horizonSky = Airglow(max(_HorizonSin, 0.0), SamazTransmission(SamazAirMass(max(_HorizonSin, 0.0))));
#if defined(_SKY_GROUND_OCEAN)
                    sky = OceanRadiance(ocean, ray, horizonSky);
#else
                    // Dark ground lit only by the night sky. Towards the horizon line the air in
                    // front of distant ground glows like the sky just above it.
                    float3 ground = _GroundAlbedo * _ScatteredSkyFactor * _AirglowColor.rgb * _AirglowStrength * _GroundColor.rgb;
                    float depressionDegrees = degrees(asin(saturate(_HorizonSin - direction.y)));
                    sky = lerp(ground, horizonSky, exp(-depressionDegrees / 1.5));
#endif
                }
                else
                {
                    float airMass = SamazAirMassForDirection(direction);
                    float3 transmission = SamazTransmission(airMass);
                    float3 encoded = SAMPLE_TEXTURE2D_GRAD(_MilkyWayTex, sampler_MilkyWayTex, milkyWayUv, milkyWayDx, milkyWayDy).rgb;
                    sky = DecodeMilkyWay(encoded) * transmission * (1.0 - behindMoon) + Airglow(direction.y, transmission);
                }

                float3 color = sky * _SkyExposure;
                // The headset's black point (SkyBackgroundRenderer.headsetBlackPoint): the sky's
                // light minus a share of the zenith airglow, as levels are set on an astrophoto.
                // The Quest's LCD shows the airglow as a grey veil over everything, so the darkest
                // sky goes near black while the Milky Way and the glow towards the horizon (the
                // atmosphere) keep their light above it. Luminance only, so colours do not shift.
                if (_HeadsetBlackPoint > 0.0)
                {
                    float3 zenithAirglow = Airglow(1.0, SamazTransmission(SamazAirMassForDirection(float3(0.0, 1.0, 0.0)))) * _SkyExposure;
                    float black = _HeadsetBlackPoint * dot(zenithAirglow, float3(0.2126, 0.7152, 0.0722));
                    float lightLevel = dot(color, float3(0.2126, 0.7152, 0.0722));
                    color *= max(lightLevel - black, 0.0) / max(lightLevel, 1e-7);
                }
                // Break up 8-bit banding in the very dark gradients.
                float luminance = dot(color, float3(0.2126, 0.7152, 0.0722));
                color += (InterleavedGradientNoise(input.positionHCS.xy) - 0.5) * (0.0006 + 0.05 * luminance);
                return half4(SamazTonemap(max(color, 0.0)), 1.0);
            }
            ENDHLSL
        }
    }
}
