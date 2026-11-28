using System;
using UnityEngine;

/// <summary>
/// The magnetic activity of a zoomed star (StarActivity.hlsl), worked out once per frame instead of
/// once per pixel. Which active regions are lit, where each loop, surge, hedgerow and ejection
/// stands and how far through its life it is depend only on the star and the clock, so the shaders
/// used to repeat ~60 hashes and dozens of sines for every pixel of a corona shell that fills most
/// of the headset's view. Here they become a short list of resolved primitives, each with the
/// bound the shader tests before tracing it; the per-pixel tracing (threads, knots, fibres, glow)
/// is unchanged.
///
/// Every formula mirrors the HLSL it replaced, operation by operation, so the star looks the same.
/// The disk and its corona read one state, so filaments in front of the disk and arches above the
/// limb still agree.
/// </summary>
public sealed class StarActivityState
{
    public const int RegionCount = 4;
    public const int MaxSites = 24;
    public const int MaxLoops = RegionCount * 3 + MaxSites * 2;
    public const int MaxColumns = RegionCount + MaxSites;
    public const int MaxSheets = MaxSites;
    public const int MaxEjections = RegionCount + MaxSites;
    public const int LoopStride = 6;
    public const int ColumnStride = 4;
    public const int SheetStride = 4;
    public const int EjectionStride = 2;
    public const int RegionStride = 4;

    private const float Pi = 3.14159265f;
    // Primitives this faint are skipped by the shader's own early returns anyway.
    private const float MinimumWeight = 0.001f;

    private static readonly int TimeSeedId = Shader.PropertyToID("_TimeSeed");
    private static readonly int ActivityId = Shader.PropertyToID("_Activity");
    private static readonly int EruptionRateId = Shader.PropertyToID("_EruptionRate");
    private static readonly int SiteCountId = Shader.PropertyToID("_ProminenceSiteCount");
    private static readonly int SizeId = Shader.PropertyToID("_ProminenceSize");
    private static readonly int ThicknessId = Shader.PropertyToID("_StrandThickness");
    private static readonly int SurfaceMotionId = Shader.PropertyToID("_SurfaceMotion");
    private static readonly int ActivitySpeedId = Shader.PropertyToID("_ActivitySpeed");
    private static readonly int CountsId = Shader.PropertyToID("_ActivityCounts");
    private static readonly int BoundId = Shader.PropertyToID("_ActivityBound");
    private static readonly int LoopsId = Shader.PropertyToID("_ActivityLoops");
    private static readonly int ColumnsId = Shader.PropertyToID("_ActivityColumns");
    private static readonly int SheetsId = Shader.PropertyToID("_ActivitySheets");
    private static readonly int EjectionsId = Shader.PropertyToID("_ActivityEjections");
    private static readonly int RegionsId = Shader.PropertyToID("_ActivityRegions");

    private readonly Vector4[] loops = new Vector4[MaxLoops * LoopStride];
    private readonly Vector4[] columns = new Vector4[MaxColumns * ColumnStride];
    private readonly Vector4[] sheets = new Vector4[MaxSheets * SheetStride];
    private readonly Vector4[] ejections = new Vector4[MaxEjections * EjectionStride];
    private readonly Vector4[] regions = new Vector4[RegionCount * RegionStride];
    private int loopCount;
    private int columnCount;
    private int sheetCount;
    private int ejectionCount;
    private float size = 1f;
    private float thickness = 1f;
    // Radius around the star's centre that holds every loop, surge and hedgerow bound (before the
    // shaders add their pixel-wide margin): a ray passing farther out cannot touch any of them.
    private float bound;

    public int LoopCount => loopCount;
    public int ColumnCount => columnCount;
    public int SheetCount => sheetCount;
    public int EjectionCount => ejectionCount;

    /// <summary>
    /// The clock the shaders read as <c>_Time.y</c>: URP sets it from <see cref="Time.time"/> in
    /// Play mode and from the real-time clock in the Editor.
    /// </summary>
    public static float ShaderTime => Application.isPlaying ? Time.time : Time.realtimeSinceStartup;

    /// <summary>Evaluates the state for the star drawn with <paramref name="source"/> (its disk material).</summary>
    public void Evaluate(Material source, float timeSeconds)
    {
        if (source == null)
        {
            Clear();
            return;
        }

        // Same order of operations as the shaders: (_Time.y * _SurfaceMotion) * _ActivitySpeed.
        float time = timeSeconds * Get(source, SurfaceMotionId, 1f) * Get(source, ActivitySpeedId, 1f);
        Evaluate(
            time,
            Get(source, TimeSeedId, 0f),
            Get(source, ActivityId, 0.5f),
            Get(source, EruptionRateId, 0.45f),
            Get(source, SiteCountId, 12f),
            Get(source, SizeId, 1f),
            Get(source, ThicknessId, 1f));
    }

    /// <param name="time">Activity clock in seconds (shader time × surface motion × activity speed).</param>
    public void Evaluate(float time, float timeSeed, float activity, float eruptionRate, float siteCount, float prominenceSize, float strandThickness)
    {
        Clear();
        size = prominenceSize;
        thickness = strandThickness;

        for (int regionIndex = 0; regionIndex < RegionCount; regionIndex++)
        {
            ActiveRegion region = GetActiveRegion(regionIndex, timeSeed, activity);
            RegionCycle cycle = GetRegionCycle(regionIndex, time, timeSeed, eruptionRate);
            int slot = regionIndex * RegionStride;
            regions[slot] = new Vector4(region.Center.x, region.Center.y, region.Center.z, region.SpotRadius);
            regions[slot + 1] = new Vector4(region.East.x, region.East.y, region.East.z, region.Active);
            regions[slot + 2] = new Vector4(region.North.x, region.North.y, region.North.z, region.Random.z);
            regions[slot + 3] = new Vector4(cycle.Phase, cycle.Flare, 0f, 0f);
            if (region.Active <= 0.001f)
            {
                continue;
            }

            // Active regions: a loop joining each pair of spots, a second one fanning out from it,
            // and surges shot up beside the spots.
            float reach = region.SpotRadius * 1.6f;
            float restingHalfWidth = reach * Lerp(1.6f, 3.0f, cycle.Shape.y);
            float restingHeight = reach * Lerp(1.6f, 3.4f, cycle.Shape.z);
            float loopThickness = Lerp(0.016f, 0.03f, cycle.Shape.x);
            AddEruptiveLoop(cycle, region.Center, region.East, restingHalfWidth, restingHeight, loopThickness, region.Active);

            float swing = Lerp(0.7f, 1.4f, cycle.Shape.z) * (cycle.Shape.x < 0.5f ? -1.0f : 1.0f);
            Vector3 fanAlong = region.East * MathF.Cos(swing) + region.North * MathF.Sin(swing);
            float eruption = cycle.Eruption;
            float remaining = Saturate(1.0f - eruption);
            AddLoop(
                region.Center, fanAlong, region.Center,
                restingHalfWidth * size * 0.8f * (1.0f + eruption * 2.4f),
                restingHeight * size * 0.75f * Lerp(0.35f, 1.0f, cycle.Rise) * (1.0f + eruption * 3.0f + eruption * eruption * 3.0f),
                loopThickness * thickness * 0.85f * (1.0f + eruption * 4.0f),
                Lerp(3.0f, 6.0f, cycle.Fate.y) * (1.0f + eruption), remaining, Saturate(eruption * 2.0f - 1.0f),
                region.Active * 0.8f * cycle.Rise * cycle.QuietFade * remaining * MathF.Sqrt(remaining), cycle, 2f,
                cycle.Flare * 2.0f, cycle.Flare, 1.0f);

            Vector3 surgeTiming = Hash33(regionIndex * 3.1f + 7.7f, timeSeed * 13.0f, 2.9f);
            float surgeClock = time / Lerp(14.0f, 24.0f, surgeTiming.x) + surgeTiming.y;
            float surgeCycle = MathF.Floor(surgeClock);
            float surgePhase = surgeClock - surgeCycle;
            Vector3 surgeFate = Hash33(surgeCycle * 3.3f + regionIndex * 5.1f, timeSeed * 7.0f, 8.3f);
            Vector3 surgeRoot = Normalize(region.Center + region.North * (region.SpotRadius * (surgeFate.z * 4.0f - 2.0f)));
            AddColumn(
                surgeRoot, region.East * ((surgeFate.y - 0.5f) * 1.2f),
                Lerp(0.1f, 0.3f, surgeFate.y) * MathF.Sin(Pi * Saturate(surgePhase / 0.8f)), Lerp(0.02f, 0.035f, surgeFate.z),
                region.Active * Step(surgeFate.x, 0.55f) * SmoothStep(0.0f, 0.05f, surgePhase) * (1.0f - SmoothStep(0.7f, 0.8f, surgePhase)),
                new Vector3(1f, surgeCycle, regionIndex));
        }

        // The Sun near maximum shows them all; quieter stars far fewer.
        float siteWeight = Saturate((activity - 0.3f) * 2.0f);
        if (siteWeight <= 0.001f)
        {
            return;
        }

        float sites = MathF.Min(siteCount, MaxSites);
        for (int siteIndex = 0; siteIndex < MaxSites; siteIndex++)
        {
            if (siteIndex >= sites)
            {
                break;
            }

            AddProminenceSite(siteIndex, time, timeSeed, eruptionRate, sites, siteWeight);
        }
    }

    public void ApplyTo(Material material)
    {
        if (material == null)
        {
            return;
        }

        material.SetVector(CountsId, new Vector4(loopCount, columnCount, sheetCount, ejectionCount));
        material.SetVector(BoundId, new Vector4(bound, 0f, 0f, 0f));
        material.SetVectorArray(LoopsId, loops);
        material.SetVectorArray(ColumnsId, columns);
        material.SetVectorArray(SheetsId, sheets);
        material.SetVectorArray(EjectionsId, ejections);
        material.SetVectorArray(RegionsId, regions);
    }

    private void Clear()
    {
        bound = 0f;
        loopCount = 0;
        columnCount = 0;
        sheetCount = 0;
        ejectionCount = 0;
        Array.Clear(regions, 0, regions.Length);
    }

    // ─────────────────────────── Prominences (AccumulateProminenceSite) ───────────────────────────

    private void AddProminenceSite(int index, float time, float timeSeed, float eruptionRate, float siteCount, float weight)
    {
        RegionCycle cycle = GetRegionCycle(index + 16, time, timeSeed, eruptionRate);
        float y = 1.0f - 2.0f * (index + 0.5f) / MathF.Max(siteCount, 1.0f);
        float ring = MathF.Sqrt(Saturate(1.0f - y * y));
        float longitude = index * 2.39996323f + timeSeed * 6.2831853f;
        Vector3 anchor = Normalize(new Vector3(MathF.Cos(longitude) * ring, y, MathF.Sin(longitude) * ring)
                                   + (cycle.Shape - new Vector3(0.5f, 0.5f, 0.5f)) * 0.35f);
        SurfaceFrame(anchor, out Vector3 east, out Vector3 north);
        float heading = cycle.Shape.x * Pi;
        Vector3 along = east * MathF.Cos(heading) + north * MathF.Sin(heading);

        if (cycle.Fate.z < 0.35f)
        {
            float fade = weight * cycle.Rise * (1.0f - SmoothStep(0.75f, 1.0f, cycle.Phase));
            AddSheet(anchor, along, Lerp(0.06f, 0.16f, cycle.Shape.y), Lerp(0.1f, 0.3f, cycle.Shape.z), fade, cycle);
        }
        else if (cycle.Fate.z < 0.55f)
        {
            // Up and back down within the first 80 % of the cycle.
            float head = Lerp(0.13f, 0.38f, cycle.Shape.z) * MathF.Sin(Pi * Saturate(cycle.Phase / 0.8f));
            float life = weight * SmoothStep(0.0f, 0.05f, cycle.Phase) * (1.0f - SmoothStep(0.7f, 0.8f, cycle.Phase));
            AddColumn(anchor, along * ((cycle.Fate.y - 0.5f) * 1.2f), head, Lerp(0.02f, 0.04f, cycle.Shape.y), life, new Vector3(0f, cycle.CycleIndex, cycle.Index));
        }
        else
        {
            AddEruptiveLoop(
                cycle, anchor, along,
                Lerp(0.07f, 0.2f, cycle.Shape.y), Lerp(0.08f, 0.24f, cycle.Shape.z), Lerp(0.014f, 0.028f, cycle.Shape.x),
                weight);
        }
    }

    // A loop living through a RegionCycle (AccumulateEruptiveLoop): it swells and lifts off when the
    // cycle ends in an eruption, leaves a post-flare arcade and launches an ejection.
    private void AddEruptiveLoop(
        RegionCycle cycle,
        Vector3 anchor,
        Vector3 along,
        float restingHalfWidth,
        float restingHeight,
        float restingThickness,
        float weight)
    {
        restingHalfWidth *= size;
        restingHeight *= size;
        restingThickness *= thickness;
        float eruption = cycle.Eruption;
        float halfWidth = restingHalfWidth * (1.0f + eruption * 2.4f);
        float height = restingHeight * Lerp(0.35f, 1.0f, cycle.Rise) * (1.0f + eruption * 3.0f + eruption * eruption * 3.0f);
        float tilt = (cycle.Fate.y - 0.5f) * 0.8f;
        Vector3 up = Normalize(anchor * MathF.Cos(tilt) + Vector3.Cross(anchor, along) * MathF.Sin(tilt));
        float loopThickness = restingThickness * (1.0f + eruption * 4.0f);
        float remaining = Saturate(1.0f - eruption);
        float life = weight * cycle.Rise * cycle.QuietFade * remaining * MathF.Sqrt(remaining);

        AddLoop(
            anchor, along, up, halfWidth, height, loopThickness,
            Lerp(3.0f, 6.0f, cycle.Fate.z) * (1.0f + eruption), remaining, Saturate(eruption * 2.0f - 1.0f),
            life, cycle, 0f,
            cycle.Flare * 2.0f, cycle.Flare, 1.0f);

        if (cycle.Erupts > 0.5f && cycle.Phase > 0.6f)
        {
            float arcade = weight * SmoothStep(0.62f, 0.7f, cycle.Phase) * (1.0f - SmoothStep(0.85f, 1.0f, cycle.Phase));
            // Post-flare arcade: it only adds white-hot flare light, never H-alpha plasma.
            AddLoop(
                anchor, along, anchor,
                restingHalfWidth * 0.55f, restingHeight * 0.45f, restingThickness * 0.8f,
                2.0f, 1.0f, 0.0f, arcade, cycle, 1f,
                0.5f, 0.2f, 0.0f);

            float launch = weight * SmoothStep(0.6f, 0.7f, cycle.Phase) * SmoothStep(0.05f, 0.25f, eruption);
            AddEjection(anchor, eruption, launch, cycle);
        }
    }

    // ─────────────────────────── Primitive lists ───────────────────────────

    /// <param name="strandFactor">Multiplies each shader's own strand contrast (the disk draws smooth tubes).</param>
    /// <param name="flareCore">Flare light per unit of the loop's core.</param>
    /// <param name="flarePlasma">Flare light per unit of the loop's plasma.</param>
    /// <param name="plasmaWeight">1 when the loop adds H-alpha plasma; 0 for post-flare arcades.</param>
    /// <param name="fateComponent">The seed is this component (0 x, 1 y, 2 z) of the cycle's fate, × 3.</param>
    private void AddLoop(
        Vector3 basePoint, Vector3 along, Vector3 up,
        float halfWidth, float height, float loopThickness,
        float twist, float strandFactor, float release, float weight,
        RegionCycle cycle, float fateComponent,
        float flareCore, float flarePlasma, float plasmaWeight)
    {
        if (weight <= MinimumWeight || loopCount >= MaxLoops)
        {
            return;
        }

        Include(basePoint + up * (height * 0.5f), MathF.Sqrt(halfWidth * halfWidth + height * height * 0.25f) + loopThickness * 4.0f);
        int slot = loopCount * LoopStride;
        loops[slot] = new Vector4(basePoint.x, basePoint.y, basePoint.z, halfWidth);
        loops[slot + 1] = new Vector4(along.x, along.y, along.z, height);
        loops[slot + 2] = new Vector4(up.x, up.y, up.z, loopThickness);
        loops[slot + 3] = new Vector4(twist, strandFactor, release, weight);
        loops[slot + 4] = new Vector4(cycle.CycleIndex, cycle.Index, fateComponent, 0f);
        loops[slot + 5] = new Vector4(flareCore, flarePlasma, plasmaWeight, 0f);
        loopCount++;
    }

    // A surge (AccumulateColumn), with its scaled head and width and its two bends resolved.
    /// <param name="seedSource">0 for a prominence site (fate.x of its cycle) or 1 for a surge, then the cycle and site or region numbers.</param>
    private void AddColumn(Vector3 root, Vector3 lean, float head, float halfWidth, float life, Vector3 seedSource)
    {
        head *= size;
        halfWidth *= thickness;
        if (life <= 0.001f || head <= 0.002f || columnCount >= MaxColumns)
        {
            return;
        }

        Vector3 middle = root * (1.0f + head * 0.5f) + lean * (head * 0.25f);
        Vector3 top = root * (1.0f + head) + lean * head;
        Include(middle, head * 0.6f + halfWidth * 6.0f);
        int slot = columnCount * ColumnStride;
        columns[slot] = new Vector4(root.x, root.y, root.z, head);
        columns[slot + 1] = new Vector4(middle.x, middle.y, middle.z, halfWidth);
        columns[slot + 2] = new Vector4(top.x, top.y, top.z, life);
        columns[slot + 3] = new Vector4(seedSource.x, seedSource.y, seedSource.z, 0f);
        columnCount++;
    }

    // A hedgerow (AccumulateSheet). Its bound: every point it can light lies within this distance of
    // the anchor (at most 1.6 crest heights up and 1.1 half lengths along the great circle).
    private void AddSheet(Vector3 anchor, Vector3 runs, float halfLength, float crestHeight, float fade, RegionCycle cycle)
    {
        halfLength *= size;
        crestHeight *= size;
        if (fade <= 0.001f || sheetCount >= MaxSheets)
        {
            return;
        }

        Vector3 normal = Normalize(Vector3.Cross(anchor, runs));
        float sheetBound = (crestHeight * 1.6f + halfLength * 1.1f) * 1.02f + 1e-3f;
        Include(anchor, sheetBound);
        int slot = sheetCount * SheetStride;
        sheets[slot] = new Vector4(anchor.x, anchor.y, anchor.z, halfLength);
        sheets[slot + 1] = new Vector4(runs.x, runs.y, runs.z, crestHeight);
        sheets[slot + 2] = new Vector4(normal.x, normal.y, normal.z, fade);
        sheets[slot + 3] = new Vector4(cycle.CycleIndex, cycle.Index, sheetBound, 0f);
        sheetCount++;
    }

    // Grows the overall bound to hold a primitive's own (centre, radius), with a little slack for the
    // rounding between this and the shader's arithmetic.
    private void Include(Vector3 centre, float radius)
    {
        bound = MathF.Max(bound, (centre.magnitude + radius) * 1.001f + 1e-4f);
    }

    private void AddEjection(Vector3 axis, float progress, float launch, RegionCycle cycle)
    {
        if (launch <= 0.001f || ejectionCount >= MaxEjections)
        {
            return;
        }

        int slot = ejectionCount * EjectionStride;
        ejections[slot] = new Vector4(axis.x, axis.y, axis.z, progress);
        ejections[slot + 1] = new Vector4(launch, cycle.CycleIndex, cycle.Index, 0f);
        ejectionCount++;
    }

    // ─────────────────────────── StarActivity.hlsl, ported ───────────────────────────

    private struct ActiveRegion
    {
        public Vector3 Center;
        public Vector3 East;
        public Vector3 North;
        public float SpotRadius;
        public float Active;
        public Vector3 Random;
    }

    private struct RegionCycle
    {
        public float Phase;
        public float Rise;
        public float QuietFade;
        public float Erupts;
        public float Eruption;
        public float Flare;
        public Vector3 Shape;
        public Vector3 Fate;
        public float CycleSeed;
        // Passed to the shaders, which rebuild the detail seeds from them (see CycleFate in HLSL).
        public float CycleIndex;
        public float Index;
    }

    // Active regions: pairs of spots in the low and mid latitude belts where magnetic flux emerges.
    private static ActiveRegion GetActiveRegion(int index, float timeSeed, float activity)
    {
        ActiveRegion region;
        region.Random = Hash33(timeSeed * 17.0f + index * 13.17f, index * 7.71f + 2.41f, index * 19.37f + 5.93f);
        region.Active = Saturate((activity - (0.12f + region.Random.y * 0.48f)) * 2.5f);
        float latitude = Lerp(0.12f, 0.42f, region.Random.y) * (region.Random.z < 0.5f ? -1.0f : 1.0f);
        float longitudeX = region.Random.x * 2.0f - 1.0f + 0.013f;
        float longitudeY = region.Random.y * 2.0f - 1.0f + 0.021f;
        float inverseLength = 1.0f / MathF.Sqrt(longitudeX * longitudeX + longitudeY * longitudeY);
        longitudeX *= inverseLength;
        longitudeY *= inverseLength;
        float equatorialRadius = MathF.Sqrt(Saturate(1.0f - latitude * latitude));
        region.Center = new Vector3(longitudeX * equatorialRadius, latitude, longitudeY * equatorialRadius);
        region.East = Normalize(new Vector3(-region.Center.z, 0.0f, region.Center.x));
        region.North = Vector3.Cross(region.Center, region.East);
        region.SpotRadius = Lerp(0.025f, 0.055f, region.Random.x);
        return region;
    }

    // The life of a loop in cycles that each re-roll its shape: it rises, holds, then fades or
    // erupts. Every eruption starts with a flare, and some loops flare without erupting.
    private static RegionCycle GetRegionCycle(int index, float time, float timeSeed, float eruptionRate)
    {
        RegionCycle cycle;
        Vector3 timing = Hash33(index * 7.13f + 1.1f, timeSeed * 97.0f, 3.7f);
        float clock = time / Lerp(26.0f, 46.0f, timing.x) + timing.y;
        float cycleIndex = MathF.Floor(clock);
        cycle.Phase = clock - cycleIndex;
        cycle.Shape = Hash33(cycleIndex * 1.37f + index * 17.1f, timeSeed * 31.0f, 5.3f);
        cycle.Fate = Hash33(cycleIndex * 2.11f + index * 9.7f, timeSeed * 17.0f, 11.9f);
        cycle.CycleSeed = timeSeed * 97.0f + index * 5.3f + cycleIndex * 2.7f;
        cycle.CycleIndex = cycleIndex;
        cycle.Index = index;
        cycle.Rise = SmoothStep(0.0f, 0.18f, cycle.Phase);
        cycle.Erupts = Step(cycle.Fate.x, eruptionRate);
        cycle.Eruption = cycle.Erupts * SmoothStep(0.62f, 1.0f, cycle.Phase);
        cycle.QuietFade = 1.0f - (1.0f - cycle.Erupts) * SmoothStep(0.72f, 1.0f, cycle.Phase);
        float flares = MathF.Max(cycle.Erupts, Step(cycle.Fate.y, 0.35f));
        cycle.Flare = flares * SmoothStep(0.6f, 0.615f, cycle.Phase) * MathF.Exp(-MathF.Max(cycle.Phase - 0.615f, 0.0f) * 14.0f);
        return cycle;
    }

    // East and north on the surface at `anchor`, safe at the poles.
    private static void SurfaceFrame(Vector3 anchor, out Vector3 east, out Vector3 north)
    {
        east = new Vector3(-anchor.z, 0.0f, anchor.x);
        float length2 = Vector3.Dot(east, east);
        east = length2 > 1e-6f ? east * (1.0f / MathF.Sqrt(length2)) : new Vector3(1.0f, 0.0f, 0.0f);
        north = Vector3.Cross(anchor, east);
    }

    /// <summary>ActivityHash33 of StarActivity.hlsl.</summary>
    public static Vector3 Hash33(float x, float y, float z)
    {
        x = Frac(x * 0.1031f);
        y = Frac(y * 0.1031f);
        z = Frac(z * 0.1031f);
        float dot = x * (y + 33.33f) + y * (z + 33.33f) + z * (x + 33.33f);
        x += dot;
        y += dot;
        z += dot;
        // frac((p.xxy + p.yzz) * p.zyx)
        return new Vector3(Frac((x + y) * z), Frac((x + z) * y), Frac((y + z) * x));
    }

    private static float Frac(float value)
    {
        return value - MathF.Floor(value);
    }

    private static float Saturate(float value)
    {
        return value < 0f ? 0f : value > 1f ? 1f : value;
    }

    private static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    // HLSL step(edge, x): 1 when x >= edge.
    private static float Step(float edge, float x)
    {
        return x >= edge ? 1f : 0f;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Saturate((x - edge0) / (edge1 - edge0));
        return t * t * (3.0f - 2.0f * t);
    }

    private static Vector3 Normalize(Vector3 value)
    {
        float length2 = Vector3.Dot(value, value);
        return length2 > 0f ? value * (1.0f / MathF.Sqrt(length2)) : value;
    }

    private static float Get(Material material, int id, float fallback)
    {
        return material.HasProperty(id) ? material.GetFloat(id) : fallback;
    }
}
