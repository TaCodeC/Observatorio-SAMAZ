Shader "Observatorio/StarDetailURP"
{
    Properties
    {
        _BaseColor ("Photosphere Color", Color) = (1, 0.93, 0.85, 1)
        _EmissionStrength ("Disk Centre Brightness", Float) = 2.2
        _LimbDarkening ("Limb Darkening (green)", Range(0, 1)) = 0.76
        _GranulationScale ("Granulation Cells per Radius", Float) = 34
        _ConvectionContrast ("Granulation Contrast", Range(0, 0.5)) = 0.12
        _GranulationSpeed ("Granulation Evolution Speed", Float) = 0.15
        _SurfaceMotion ("Surface Motion", Range(0, 2)) = 1
        _Activity ("Activity", Range(0, 1)) = 0.5
        _SpotStrength ("Starspot Strength", Range(0, 1)) = 0.5
        _FaculaStrength ("Facula Strength", Range(0, 1)) = 0.3
        _FlareStrength ("Flare Strength", Range(0, 1)) = 0
        _EruptionStrength ("Prominence Strength", Range(0, 1)) = 0
        _ChromosphereColor ("Chromosphere Color", Color) = (1, 0.32, 0.38, 1)
        _ProminenceSize ("Prominence Size", Range(0.25, 3)) = 1
        _StrandThickness ("Strand Thickness", Range(0.25, 4)) = 1
        _StrandContrast ("Strand Contrast", Range(0, 1)) = 0.6
        _EruptionRate ("Eruption Rate", Range(0, 1)) = 0.45
        _ProminenceSiteCount ("Prominence Sites", Range(0, 24)) = 12
        _ActivitySpeed ("Activity Speed", Range(0.1, 4)) = 1
        _ProminenceBrightness ("Prominence Brightness", Range(0, 4)) = 1
        _FlareBrightness ("Flare Brightness", Range(0, 4)) = 1
        _FilamentDarkness ("Filament Darkness", Range(0, 1)) = 0.3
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
            #include "SamazTonemap.hlsl"

            #include "SkyAtInfinity.hlsl"

            // The mesh is only a proxy for the star: it is inflated so its facets enclose the true
            // sphere, and every pixel traces the exact sphere inside it. The limb is then perfectly
            // round at any size, from the approach animation's first pixel to a star filling the view.
            #define MESH_INFLATION 1.04

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _EmissionStrength;
                float _LimbDarkening;
                float _GranulationScale;
                float _ConvectionContrast;
                float _GranulationSpeed;
                float _SurfaceMotion;
                float _Activity;
                float _SpotStrength;
                float _FaculaStrength;
                float _FlareStrength;
                float _EruptionStrength;
                half4 _ChromosphereColor;
                float _ProminenceSize;
                float _StrandThickness;
                float _StrandContrast;
                float _EruptionRate;
                float _ProminenceSiteCount;
                float _ActivitySpeed;
                float _ProminenceBrightness;
                float _FlareBrightness;
                float _FilamentDarkness;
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

            float3 Hash33(float3 samplePoint)
            {
                samplePoint = frac(samplePoint * 0.1031);
                samplePoint += dot(samplePoint, samplePoint.yzx + 33.33);
                return frac((samplePoint.xxy + samplePoint.yzz) * samplePoint.zyx);
            }

            float ValueNoise(float3 samplePoint)
            {
                float3 cell = floor(samplePoint);
                float3 f = frac(samplePoint);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = Hash33(cell).x;
                float n100 = Hash33(cell + float3(1, 0, 0)).x;
                float n010 = Hash33(cell + float3(0, 1, 0)).x;
                float n110 = Hash33(cell + float3(1, 1, 0)).x;
                float n001 = Hash33(cell + float3(0, 0, 1)).x;
                float n101 = Hash33(cell + float3(1, 0, 1)).x;
                float n011 = Hash33(cell + float3(0, 1, 1)).x;
                float n111 = Hash33(cell + float3(1, 1, 1)).x;
                return lerp(
                    lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                    lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y),
                    f.z);
            }

            // Granulation: hot plasma rises in the middle of each convection cell and sinks back in
            // narrow, darker lanes between them, which is exactly the geometry of a Voronoi diagram.
            // Every cell centre wanders inside its own lattice cell, so the 3x3x3 search stays exact
            // while the pattern slowly boils without ever sliding across the surface.
            float2 Granules(float3 samplePoint, float time, out float cellBrightness)
            {
                float3 cell = floor(samplePoint);
                float3 local = samplePoint - cell;
                float nearest = 8.0;
                float second = 8.0;
                cellBrightness = 0.5;

                [unroll]
                for (int z = -1; z <= 1; z++)
                {
                    [unroll]
                    for (int y = -1; y <= 1; y++)
                    {
                        [unroll]
                        for (int x = -1; x <= 1; x++)
                        {
                            float3 offset = float3(x, y, z);
                            float3 random = Hash33(cell + offset);
                            float3 wander = sin(time * (0.6 + random.zxy * 0.8) + random.yzx * 6.2831853) * 0.18;
                            float3 delta = offset + 0.5 + (random - 0.5) * 0.64 + wander - local;
                            float distanceSquared = dot(delta, delta);
                            cellBrightness = distanceSquared < nearest ? random.x : cellBrightness;
                            second = min(second, max(nearest, distanceSquared));
                            nearest = min(nearest, distanceSquared);
                        }
                    }
                }

                return sqrt(float2(nearest, second));
            }

            // Active regions (StarActivityState): each umbra wrapped in a filamentary penumbra, with
            // bright faculae around them. Returns the brightness factor the regions apply to the
            // photosphere, and the light of any flare going off in them. Work whose result is exactly
            // nothing (an inactive region, a flare that is not lit, a pixel beyond a spot's faculae)
            // is skipped.
            float3 ActiveRegions(float3 starDirection, float mu, out float flare)
            {
                float3 factor = 1.0;
                float facula = 0.0;
                flare = 0.0;

                [unroll]
                for (int regionIndex = 0; regionIndex < ACTIVE_REGION_COUNT; regionIndex++)
                {
                    DiskRegion region = LoadDiskRegion(regionIndex);
                    // Only the hemisphere around the region: the antipode projects onto the same
                    // tangent point and would otherwise grow a ghost of every spot.
                    float active = region.active * step(0.0, dot(starDirection, region.center));
                    if (active <= 0.0)
                    {
                        continue;
                    }

                    float spotRadius = region.spotRadius;
                    float3 fromRegion = starDirection - region.center * dot(starDirection, region.center);
                    // Flares: when the loop over the region erupts or flares, two ribbons light up
                    // along the line between its opposite polarities and drift apart as it fades.
                    if (region.flare > 0.0)
                    {
                        float acrossLine = dot(fromRegion, region.east);
                        float alongLine = dot(fromRegion, region.north);
                        float separation = spotRadius * (0.3 + saturate((region.phase - 0.6) / 0.3) * 2.5);
                        float ribbons = exp(-pow((abs(acrossLine) - separation) / (spotRadius * 0.45), 2.0))
                            * exp(-pow(alongLine / (spotRadius * 1.6), 2.0));
                        // The ribbons break into bright kernels along their length, and the whole
                        // region glows while the flare lasts.
                        float kernels = 0.6 + 0.4 * sin(alongLine / spotRadius * 9.0 + regionIndex * 2.3);
                        float regionGlow = exp(-dot(fromRegion, fromRegion) / (spotRadius * spotRadius * 9.0)) * 0.35;
                        flare += (ribbons * kernels + regionGlow) * region.flare * active;
                    }

                    [unroll]
                    for (int spotIndex = 0; spotIndex < 2; spotIndex++)
                    {
                        // The following spot of a pair is smaller than the leading one.
                        float radius = spotRadius * (spotIndex == 0 ? 1.0 : 0.7);
                        float3 spotCenter = SpotCenter(region, spotIndex);
                        float3 tangent = starDirection - spotCenter * dot(starDirection, spotCenter);
                        float distanceToSpot = length(tangent);
                        // Beyond 3.6 radii neither the spot nor its faculae change anything.
                        if (distanceToSpot >= radius * 3.6)
                        {
                            continue;
                        }

                        if (distanceToSpot < radius * 1.25)
                        {
                            float angle = atan2(dot(tangent, region.north), dot(tangent, region.east));
                            // Penumbral filaments radiate from the umbra like the spokes of a wheel.
                            float filaments = 0.5 + 0.5 * sin(angle * 31.0 + sin(angle * 7.0 + region.randomZ * 6.28) * 2.0);
                            float penumbra = (1.0 - smoothstep(radius * 0.95, radius * 1.25, distanceToSpot)) * active;
                            float umbra = (1.0 - smoothstep(radius * 0.38, radius * 0.52, distanceToSpot)) * active;
                            float3 penumbraFactor = lerp(1.0, float3(0.74, 0.66, 0.58) * lerp(0.88, 1.08, filaments), penumbra * _SpotStrength);
                            float3 umbraFactor = lerp(1.0, float3(0.26, 0.17, 0.11), umbra * _SpotStrength);
                            factor *= penumbraFactor * umbraFactor;
                        }

                        facula = max(facula, (1.0 - smoothstep(radius * 1.3, radius * 3.6, distanceToSpot)) * active);
                    }
                }

                // Faculae stand out towards the limb, where they look past the darker photosphere.
                float faculaVisibility = 1.0 - smoothstep(0.2, 0.75, mu);
                return factor * (1.0 + facula * faculaVisibility * _FaculaStrength * 0.6);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz * MESH_INFLATION);
                output.positionHCS = TransformWorldToHClip(SamazSkyAtInfinity(positionWS));
                output.positionWS = positionWS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Exact sphere: the object's origin and its uniform scale (a unit-diameter mesh).
                float4x4 objectToWorld = GetObjectToWorldMatrix();
                float3 center = objectToWorld._m03_m13_m23;
                float radius = 0.5 * length(objectToWorld._m00_m10_m20);
                float3 rayOrigin = SamazSkyRayOrigin(input.positionWS);
                float3 rayDirection = normalize(input.positionWS - rayOrigin);
                float3 toCenter = center - rayOrigin;
                float along = dot(toCenter, rayDirection);
                float3 miss = toCenter - rayDirection * along;
                float inside = radius * radius - dot(miss, miss);
                clip(inside);
                float3 hit = rayOrigin + rayDirection * (along - sqrt(max(inside, 0.0)));
                float3 normalWS = (hit - center) / radius;
                float mu = saturate(-dot(normalWS, rayDirection));
                // Limb darkening averaged over the pixel: on a small disk the edge pixels would
                // otherwise sample only the darkest sliver of the limb and form a dotted ring.
                float impact = length(miss) / radius;
                float innerImpact = max(impact - 0.5 * fwidth(impact), 0.0);
                float pixelMu = sqrt(saturate(1.0 - innerImpact * innerImpact));

                // A short time-lapse: the star turns once every ten minutes or so, and its granules
                // live for seconds instead of the Sun's ten minutes.
                float time = _Time.y * _SurfaceMotion;
                float3 surfaceDirection = normalize(mul((float3x3)GetWorldToObjectMatrix(), normalWS));
                float spin = StarSpin(time, _TimeSeed);
                float3 starDirection = SpinAroundPole(surfaceDirection, spin);

                // Convection. Cells finer than the pixels showing them fade to their average, so the
                // surface never shimmers while the star is small (approach, or the Sun in the sky).
                float3 granulePoint = starDirection * _GranulationScale + _TimeSeed * 37.0;
                float cellsPerPixel = length(fwidth(granulePoint));
                float resolved = 1.0 - smoothstep(0.3, 0.7, cellsPerPixel);
                // A gentle warp bends the lanes and varies the cell sizes, as real convection does;
                // an unwarped Voronoi diagram reads as a tiled, cracked glaze.
                float3 warpedPoint = granulePoint
                    + sin(granulePoint.yzx * 0.9 + time * 0.02) * 0.45
                    + sin(granulePoint.zxy * 2.3 + 1.7) * 0.18;
                // Few, huge cells (red supergiants) have broad, fuzzy lanes; the Sun's are narrow.
                float giantCells = 1.0 - saturate((_GranulationScale - 4.0) / 16.0);
                // Soft lanes and domed cells, as a telescope resolves them. The terms average to
                // zero, so fading unresolved cells keeps the mean brightness; cells too small to
                // show at all (the approach, the Sun in the sky) skip the cell search.
                float convection = 0.0;
                if (resolved > 0.0)
                {
                    float cellBrightness;
                    float2 granule = Granules(warpedPoint, time * _GranulationSpeed * 6.2831853, cellBrightness);
                    float lane = 1.0 - smoothstep(0.0, lerp(0.22, 0.38, giantCells), granule.y - granule.x);
                    float dome = 1.0 - smoothstep(0.0, 0.85, granule.x);
                    convection = dome * 0.9 + (cellBrightness - 0.5) * 0.6 - lane * 0.7 - 0.1;
                }
                // Mesogranulation: a slower, broader brightening that keeps the cells from tiling,
                // and on supergiants the blotchy structure of their few giant cells.
                float mottle = ValueNoise(granulePoint * 0.23 + time * 0.004) - 0.5;
                // Seen edge-on near the limb the cells lose contrast and crowd together.
                float contrast = _ConvectionContrast * lerp(0.35, 1.0, smoothstep(0.05, 0.5, mu));
                float surface = 1.0 + (convection * resolved * lerp(1.0, 0.75, giantCells) + mottle * lerp(0.5, 1.2, giantCells)) * contrast;
                // The facular network: bright magnetic lanes around supergranules, which only stand
                // out towards the limb.
                float network = pow(1.0 - abs(ValueNoise(granulePoint * 0.06 + 7.0) * 2.0 - 1.0), 6.0);
                surface += network * (1.0 - mu) * (1.0 - mu) * _FaculaStrength * 0.25;

                // Temperature fluctuations shift the colour too: rising cells are hotter and bluer,
                // the lanes cooler and redder.
                float3 surfaceColor = pow(max(surface, 0.05), float3(0.85, 1.0, 1.2));
                // Activity keeps its own clock, so its pace can be tuned without changing the rotation.
                float activityTime = time * _ActivitySpeed;
                float flare;
                surfaceColor *= ActiveRegions(starDirection, mu, flare);

                // Limb darkening with a power law (Hestroffer 1997). At the limb the light escapes
                // from higher, cooler layers, so it dims most in blue and the rim turns red-orange.
                float3 limbCoefficient = min(_LimbDarkening * float3(0.86, 1.0, 1.12), 0.97);
                float3 limb = 1.0 - limbCoefficient * (1.0 - pow(pixelMu, 0.6));

                half3 emitted = _BaseColor.rgb * _EmissionStrength * limb * surfaceColor;
                // Flare ribbons are chromospheric plasma far hotter than the photosphere: white light
                // added on top, bright enough to bloom.
                emitted += half3(1.0, 0.93, 0.8) * (flare * _FlareStrength * _FlareBrightness * _EmissionStrength * 2.5);

                // Prominences and loops standing between the viewer and the disk, traced in 3D up
                // to the surface. In white light they would vanish against the photosphere; shown
                // as H-alpha shows them, dark filaments with a faint glow, they can be followed as
                // they rotate from the disk to the limb, where StarCoronaURP lights them up.
                float pixel = max(fwidth(impact), 1e-4);
                if (_EruptionStrength > 0.001)
                {
                    float3x3 worldToObject = (float3x3)GetWorldToObjectMatrix();
                    float3 origin = SpinAroundPole(mul(worldToObject, rayOrigin - center) * 2.0, spin);
                    float3 direction = normalize(SpinAroundPole(mul(worldToObject, rayDirection), spin));
                    float surfaceDistance = (along - sqrt(max(inside, 0.0))) / radius;
                    float plasma = 0.0;
                    float core = 0.0;
                    float loopFlare = 0.0;
                    float ejecta = 0.0;
                    // Against the disk the threads merge into one soft filament; drawn one by one
                    // they read as scratches on the photosphere.
                    ActivityLook look = MakeActivityLook(_ProminenceSize, _StrandThickness, 0.0, _EruptionRate, _ProminenceSiteCount);
                    AccumulateStarActivity(origin, direction, surfaceDistance, pixel, saturate(1.5 - pixel * 80.0),
                        activityTime, look, plasma, core, loopFlare, ejecta);
                    // Flares show on the disk only as the ribbons above: a thin loop flashing in
                    // front of the photosphere reads as a scratch, not as plasma. The absorption
                    // saturates, so the densest filament is never darker than _FilamentDarkness.
                    float filament = 1.0 - exp(-plasma * _EruptionStrength);
                    emitted *= 1.0 - filament * _FilamentDarkness;
                    emitted += _ChromosphereColor.rgb * (filament * _ProminenceBrightness * 0.06);
                }

                return half4(SamazTonemap(emitted), 1.0);
            }
            ENDHLSL
        }
    }
}
