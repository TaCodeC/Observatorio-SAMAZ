#ifndef OBSERVATORIO_STAR_ACTIVITY_INCLUDED
#define OBSERVATORIO_STAR_ACTIVITY_INCLUDED

// Magnetic activity of a solar-type star, shared by StarDetailURP (the disk) and StarCoronaURP (above
// the limb). Everything lives in star space: centred on the star, one unit per stellar radius,
// turning with the star. Loops, surges, quiescent prominences and ejections are 3D objects anchored
// to active regions and filament channels, so they rotate with the spots, cross the disk as dark
// filaments and stand out as bright arches only where they rise above the limb.
//
// Where each structure stands and how far through its life it is depends only on the star and the
// clock, so StarActivityState (C#) works it out once per frame and hands the shaders a list of
// resolved primitives (_ActivityLoops, _ActivityColumns, ...). Each pixel only traces them, after a
// cheap test against each one's bound. The disk and the corona read the same lists.

// Sizes and strides match StarActivityState.cs.
#define ACTIVE_REGION_COUNT 4
#define MAX_PROMINENCE_SITES 24
#define MAX_ACTIVITY_LOOPS (ACTIVE_REGION_COUNT * 3 + MAX_PROMINENCE_SITES * 2)
#define MAX_ACTIVITY_COLUMNS (ACTIVE_REGION_COUNT + MAX_PROMINENCE_SITES)
#define MAX_ACTIVITY_SHEETS MAX_PROMINENCE_SITES
#define MAX_ACTIVITY_EJECTIONS (ACTIVE_REGION_COUNT + MAX_PROMINENCE_SITES)
#define LOOP_SEGMENTS 8
#define LOOP_THREADS 5
#define PI_F 3.14159265

// How prominences are drawn. StarActivitySettings (C#) feeds it through material properties that the
// disk and corona shaders share, so what stands in front of the disk and above the limb agrees.
struct ActivityLook
{
    float size;           // scales every prominence
    float thickness;      // scales the tubes of loops and surges
    float strandContrast; // how clearly the strands wind inside a loop (0 = a smooth tube)
    float eruptionRate;   // chance that a loop's cycle ends in an eruption
    float siteCount;      // prominence sites spread over the star, up to MAX_PROMINENCE_SITES
};

ActivityLook MakeActivityLook(float size, float thickness, float strandContrast, float eruptionRate, float siteCount)
{
    ActivityLook look;
    look.size = size;
    look.thickness = thickness;
    look.strandContrast = strandContrast;
    look.eruptionRate = eruptionRate;
    look.siteCount = min(siteCount, MAX_PROMINENCE_SITES);
    return look;
}

float3 ActivityHash33(float3 samplePoint)
{
    samplePoint = frac(samplePoint * 0.1031);
    samplePoint += dot(samplePoint, samplePoint.yzx + 33.33);
    return frac((samplePoint.xxy + samplePoint.yzz) * samplePoint.zyx);
}

float ActivityNoise1(float x, float seed)
{
    float cell = floor(x);
    float blend = x - cell;
    blend = blend * blend * (3.0 - 2.0 * blend);
    return lerp(ActivityHash33(float3(cell, seed, 1.7)).x, ActivityHash33(float3(cell + 1.0, seed, 1.7)).x, blend);
}

// 1D noise that re-rolls itself every `seconds`, blending smoothly between rolls.
float EvolvingActivityNoise1(float x, float seed, float time, float seconds)
{
    float clock = time / seconds;
    float roll = floor(clock);
    float blend = smoothstep(0.0, 1.0, clock - roll);
    return lerp(ActivityNoise1(x, seed + roll * 1.7), ActivityNoise1(x, seed + (roll + 1.0) * 1.7), blend);
}

float ActivityNoise3(float3 samplePoint)
{
    float3 cell = floor(samplePoint);
    float3 f = frac(samplePoint);
    f = f * f * (3.0 - 2.0 * f);
    float n000 = ActivityHash33(cell).x;
    float n100 = ActivityHash33(cell + float3(1, 0, 0)).x;
    float n010 = ActivityHash33(cell + float3(0, 1, 0)).x;
    float n110 = ActivityHash33(cell + float3(1, 1, 0)).x;
    float n001 = ActivityHash33(cell + float3(0, 0, 1)).x;
    float n101 = ActivityHash33(cell + float3(1, 0, 1)).x;
    float n011 = ActivityHash33(cell + float3(0, 1, 1)).x;
    float n111 = ActivityHash33(cell + float3(1, 1, 1)).x;
    return lerp(
        lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
        lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y),
        f.z);
}

float3 SpinAroundPole(float3 direction, float angle)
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

// A short time-lapse: the star turns once in about ten minutes of inspection.
float StarSpin(float time, float timeSeed)
{
    return time * 0.01 + timeSeed * 6.2831853;
}


// The frame's activity, from StarActivityState.cs. Not material properties: arrays cannot be, so the
// two star shaders are drawn outside the SRP Batcher, which costs nothing for two draw calls.
float4 _ActivityCounts; // loops, columns, sheets, ejections
float4 _ActivityBound;  // x: radius around the centre holding every loop, surge and hedgerow
float4 _ActivityLoops[MAX_ACTIVITY_LOOPS * 6];
float4 _ActivityColumns[MAX_ACTIVITY_COLUMNS * 4];
float4 _ActivitySheets[MAX_ACTIVITY_SHEETS * 4];
float4 _ActivityEjections[MAX_ACTIVITY_EJECTIONS * 2];
float4 _ActivityRegions[ACTIVE_REGION_COUNT * 4];

// An active region as the disk draws it: two spots, faculae, and the ribbons of its flares.
struct DiskRegion
{
    float3 center;
    float3 east;
    float3 north;
    float spotRadius;
    float active;
    float randomZ;
    float phase; // of the loop over the region (its RegionCycle)
    float flare;
};

DiskRegion LoadDiskRegion(int index)
{
    float4 a = _ActivityRegions[index * 4];
    float4 b = _ActivityRegions[index * 4 + 1];
    float4 c = _ActivityRegions[index * 4 + 2];
    float4 d = _ActivityRegions[index * 4 + 3];
    DiskRegion region;
    region.center = a.xyz;
    region.spotRadius = a.w;
    region.east = b.xyz;
    region.active = b.w;
    region.north = c.xyz;
    region.randomZ = c.w;
    region.phase = d.x;
    region.flare = d.y;
    return region;
}

// Where the region's two spots sit: the leading one to the east, the smaller follower to the west.
float3 SpotCenter(DiskRegion region, int spotIndex)
{
    float side = spotIndex == 0 ? 1.0 : -1.0;
    return normalize(region.center + region.east * (side * region.spotRadius * 1.6));
}

// The seeds of a structure's fine detail (its threads, fibres and ragged crest) feed further hashes,
// where a rounding difference between the CPU and the GPU would re-draw the whole pattern. They are
// therefore rebuilt here, from the cycle and site numbers StarActivityState passes, with the very
// expressions the per-pixel code used. Only rays that reach the structure pay for it.
float3 CycleFate(float cycleIndex, float index)
{
    return ActivityHash33(float3(cycleIndex * 2.11 + index * 9.7, _TimeSeed * 17.0, 11.9));
}

float CycleSeed(float cycleIndex, float index)
{
    return _TimeSeed * 97.0 + index * 5.3 + cycleIndex * 2.7;
}

float FateComponent(float3 fate, float component)
{
    return component < 0.5 ? fate.x : (component < 1.5 ? fate.y : fate.z);
}

// Closest approach between the ray origin + t * direction (0 <= t <= tMax, unit direction) and the
// segment from a to b. Returns the distance; t is the ray parameter there, along the position on
// the segment (0 at a, 1 at b).
float RaySegmentDistance(float3 origin, float3 direction, float tMax, float3 a, float3 b, out float t, out float along)
{
    float3 edge = b - a;
    float3 fromA = origin - a;
    float edgeAlongRay = dot(direction, edge);
    float edgeLengthSquared = max(dot(edge, edge), 1e-8);
    float rayAlongFromA = dot(direction, fromA);
    along = saturate((dot(edge, fromA) - edgeAlongRay * rayAlongFromA) / max(edgeLengthSquared - edgeAlongRay * edgeAlongRay, 1e-8));
    t = clamp(dot(a + edge * along - origin, direction), 0.0, tMax);
    along = saturate(dot(origin + direction * t - a, edge) / edgeLengthSquared);
    return length(origin + direction * t - (a + edge * along));
}

// True when the ray passes within `radius` of `center` somewhere in 0..tMax.
bool RayNear(float3 origin, float3 direction, float tMax, float3 center, float radius)
{
    float3 toCenter = center - origin;
    float3 miss = toCenter - direction * clamp(dot(toCenter, direction), 0.0, tMax);
    return dot(miss, miss) < radius * radius;
}

// A magnetic loop: a tilted half-ellipse standing on the surface. A coarse polyline finds where the
// ray passes closest, and Newton steps on the exact curve refine it, so the arch stays smooth and its
// tangent continuous however large it grows. The loop is a bundle of fine threads twisted around its
// axis, each glowing by how close the ray passes to it: the plasma is optically thin, so a ray also
// gathers more of it where it runs along the tube. Knots of plasma slide down the legs of each
// thread. `twist` is how far the threads turn around the axis from one foot to the other, in radians;
// `release` detaches the legs of an erupting loop.
void AccumulateLoop(
    float3 origin,
    float3 direction,
    float tMax,
    float pixel,
    float time,
    float3 base,
    float3 along,
    float3 up,
    float halfWidth,
    float height,
    float thickness,
    float twist,
    float strandContrast,
    float release,
    float weight,
    float3 seedSource,
    inout float plasma,
    inout float core)
{
    if (weight <= 0.001 || !RayNear(origin, direction, tMax, base + up * (height * 0.5),
            sqrt(halfWidth * halfWidth + height * height * 0.25) + thickness * 4.0 + pixel * 2.0))
    {
        return;
    }

    // seedSource: cycle number, site number, which component of the cycle's fate (× 3).
    float seed = FateComponent(CycleFate(seedSource.x, seedSource.y), seedSource.z) * 3.0;

    float bestGap = 1e5;
    float s = 0.0;
    float3 previous = base + along * halfWidth;
    [unroll]
    for (int segment = 1; segment <= LOOP_SEGMENTS; segment++)
    {
        float segmentEnd = PI_F * segment / LOOP_SEGMENTS;
        float3 current = base + along * (halfWidth * cos(segmentEnd)) + up * (height * sin(segmentEnd));
        float segmentT;
        float position;
        float gap = RaySegmentDistance(origin, direction, tMax, previous, current, segmentT, position);
        bool closer = gap < bestGap;
        bestGap = closer ? gap : bestGap;
        s = closer ? PI_F * (segment - 1 + position) / LOOP_SEGMENTS : s;
        previous = current;
    }

    // Each step is held within one segment, so it cannot jump to the other side of the loop.
    float span = PI_F / LOOP_SEGMENTS;
    [unroll]
    for (int iteration = 0; iteration < 2; iteration++)
    {
        float stepSine;
        float stepCosine;
        sincos(s, stepSine, stepCosine);
        float3 spoke = along * (halfWidth * stepCosine) + up * (height * stepSine);
        float3 stepTangent = up * (height * stepCosine) - along * (halfWidth * stepSine);
        float stepT = clamp(dot(base + spoke - origin, direction), 0.0, tMax);
        float3 gapVector = base + spoke - origin - direction * stepT;
        float3 tangentAcross = stepT > 0.0 && stepT < tMax
            ? stepTangent - direction * dot(stepTangent, direction)
            : stepTangent;
        float slope = dot(gapVector, stepTangent);
        float curvature = dot(tangentAcross, tangentAcross) - dot(gapVector, spoke);
        float change = curvature > 1e-6 ? slope / curvature : sign(slope) * span * 0.5;
        s = clamp(s - clamp(change, -span, span), 0.0, PI_F);
    }

    float sine;
    float cosine;
    sincos(s, sine, cosine);
    float3 axisPoint = base + along * (halfWidth * cosine) + up * (height * sine);
    float3 tangent = normalize(up * (height * cosine) - along * (halfWidth * sine));
    float t = clamp(dot(axisPoint - origin, direction), 0.0, tMax);
    // From the loop's axis to the ray, where the two pass closest.
    float3 offset = origin + direction * t - axisPoint;
    float offsetSquared = dot(offset, offset);

    // Across the tube as the viewer sees it; it falls back to the loop's plane when the ray runs
    // straight down the tube.
    float3 planeNormal = normalize(cross(along, up));
    float3 inPlane = cross(tangent, planeNormal);
    float3 side = normalize(cross(direction, tangent) + cross(direction, planeNormal) * 0.02);
    float across = dot(offset, side);
    float sideOnNormal = dot(planeNormal, side);
    float sideInPlane = dot(inPlane, side);
    // A ray running along the tube crosses more plasma than one cutting across it.
    float path = 1.0 / max(length(cross(direction, tangent)), 0.5);
    float leg = min(s, PI_F - s) / PI_F;

    // Unresolved threads fill the tube with a faint, even glow.
    float width = max(thickness, pixel);
    float rainKnots = 0.5 + 0.5 * sin((leg * 7.0 + time * 0.35 + seed) * 6.2831853);
    float body = exp(-offsetSquared / (width * width)) * (thickness / width) * (0.45 + 0.55 * rainKnots * rainKnots);

    // The threads, seen in projection: each winds around the axis at its own radius, so across the
    // tube it sits at radius * cos(angle - view). Threads thinner than a pixel are widened with their
    // light kept, which blends them back into the smooth tube on a small star.
    float threads = 0.0;
    [unroll]
    for (int thread = 0; thread < LOOP_THREADS; thread++)
    {
        float3 random = ActivityHash33(float3(seed * 7.3 + thread * 1.93, thread * 3.17 + 0.7, seed + 5.9));
        float threadAngle = random.y * 6.2831853 + twist * s / PI_F + time * 0.15;
        float threadSine;
        float threadCosine;
        sincos(threadAngle, threadSine, threadCosine);
        float projected = thickness * lerp(0.1, 0.8, random.x) * (threadCosine * sideOnNormal + threadSine * sideInPlane);
        float threadWidth = thickness * lerp(0.12, 0.22, random.z);
        float threadBlur = max(threadWidth, pixel);
        float miss = across - projected;
        float knots = 0.5 + 0.5 * sin((leg * 6.0 + time * lerp(0.25, 0.45, random.z) + random.x) * 6.2831853);
        threads += exp(-(miss * miss) / (threadBlur * threadBlur)) * (threadWidth / threadBlur)
            * (0.55 + 0.45 * knots * knots);
    }

    // Threads are placed across the tube in one dimension only; seen end-on that would stretch
    // each into a line through the whole loop, so they are kept inside the tube's own sheath.
    threads *= 1.0 - smoothstep(width * 1.1, width * 1.5, sqrt(offsetSquared));
    // Weighted so that the tube carries about the same light whatever the strand contrast.
    float tube = lerp(body, threads * 1.15, strandContrast);
    // A thin sheath of glow; the inside of the arch stays dark.
    float glowWidth = thickness * 2.2 + pixel;
    float glow = exp(-offsetSquared / (glowWidth * glowWidth)) * 0.12;
    float legWeight = lerp(1.2, 0.75, saturate(leg * 2.0));
    float attached = lerp(1.0, smoothstep(0.05, 0.35, leg), release);
    float scale = legWeight * attached * weight;
    plasma += (tube * path + glow * sqrt(path)) * scale;
    core += tube * path * scale;
}

// A coronal mass ejection: a shell of coronal plasma racing outwards inside a cone around `axis`.
// The column density of a thin spherical shell is worked out analytically from how far the ray
// passes from the star's centre, so the front has no hard edge; seen side-on it is an arc, seen
// face-on a faint halo around the disk.
void AccumulateEjection(
    float3 origin,
    float3 direction,
    float tMax,
    float fineDetail,
    float3 axis,
    float progress,
    float launch,
    float2 seedSource,
    inout float ejecta)
{
    if (launch <= 0.001)
    {
        return;
    }

    float shellRadius = 1.1 + progress * 1.9;
    float shellThickness = 0.06 + 0.2 * progress;
    float spread = 0.18 + 0.3 * progress;
    float along = -dot(origin, direction);
    float3 nearest = origin + direction * along;
    float impact = length(nearest);
    float depth = sqrt(max(shellRadius * shellRadius - impact * impact, 0.0));
    float column = shellThickness * shellRadius / sqrt(depth * depth + shellThickness * shellRadius)
        * exp(-pow(max(impact - shellRadius, 0.0) / shellThickness, 2.0));
    // Far outside the shell the column is vanishingly thin (it would add under a millionth of the
    // corona's brightness); the two noise lookups below are skipped there.
    if (column * launch <= 1e-6)
    {
        return;
    }

    float seed = CycleSeed(seedSource.x, seedSource.y);

    [unroll]
    for (int crossing = 0; crossing < 2; crossing++)
    {
        float t = along + (crossing == 0 ? -depth : depth);
        if (t < 0.0 || t > tMax)
        {
            continue;
        }

        float3 shellDirection = normalize(origin + direction * t);
        float cone = exp(-2.0 * (1.0 - dot(shellDirection, axis)) / (spread * spread));
        float streaks = lerp(0.5, ActivityNoise3(shellDirection * 14.0 + seed), fineDetail);
        ejecta += column * cone * launch * (1.0 - progress) * (0.55 + 0.9 * streaks);
    }
}

// A surge: a jet of cool plasma shot up along a field line from `root`, bending through `middle`
// to its head at `top`, `head` stellar radii up (sizes already scaled by StarActivityState).
void AccumulateColumn(
    float3 origin,
    float3 direction,
    float tMax,
    float pixel,
    float fineDetail,
    float time,
    float3 root,
    float3 middle,
    float3 top,
    float head,
    float halfWidth,
    float life,
    float3 seedSource,
    inout float plasma,
    inout float core)
{
    if (!RayNear(origin, direction, tMax, middle, head * 0.6 + halfWidth * 6.0 + pixel * 2.0))
    {
        return;
    }

    // seedSource: 0 for a prominence site (fate.x of its cycle), 1 for a surge (surgeFate.x),
    // then the cycle and site or region numbers.
    float seed = seedSource.x < 0.5
        ? CycleFate(seedSource.y, seedSource.z).x
        : ActivityHash33(float3(seedSource.y * 3.3 + seedSource.z * 5.1, _TimeSeed * 7.0, 8.3)).x;

    float t;
    float lowerPosition;
    float upperPosition;
    float lower = RaySegmentDistance(origin, direction, tMax, root, middle, t, lowerPosition);
    float upper = RaySegmentDistance(origin, direction, tMax, middle, top, t, upperPosition);
    float gap = min(lower, upper);
    float s = lower < upper ? lowerPosition * 0.5 : 0.5 + upperPosition * 0.5;
    float3 axis = normalize(lower < upper ? middle - root : top - middle);
    float taper = lerp(1.4, 0.55, s);
    float width = max(halfWidth * taper, pixel);
    float columnDensity = exp(-(gap * gap) / (width * width)) * saturate(halfWidth * taper / width);
    float haze = exp(-(gap * gap) / (9.0 * width * width)) * 0.25;
    float cap = exp(-pow((s - 0.95) / 0.08, 2.0)) * columnDensity;
    // Knots of plasma rushing up the column, and fibres along it.
    float knots = 0.6 + 0.4 * sin(s * head * 45.0 - time * 3.0 + seed * 6.28);
    float fibres = lerp(0.5, ActivityNoise1(s * 30.0 + gap * 400.0, seed * 13.0), fineDetail);
    float path = 1.0 / max(length(cross(direction, axis)), 0.35);
    plasma += ((columnDensity * (0.6 + 0.8 * fibres) + haze) * knots + cap * 0.8) * path * life;
    core += (columnDensity * 0.4 + cap) * path * life;
}

// A hedgerow: a vertical sheet of plasma standing on a filament channel that runs along `runs`,
// a fence of fine threads with a ragged, flickering crest. Edge-on above the limb it glows as a
// hedgerow of flames; seen from above it is the thin filament drawn across the disk. The sheet
// follows a great circle, so its plane (normal `normal`) runs through the star's centre; every
// point it can light lies within `bound` of the anchor.
void AccumulateSheet(
    float3 origin,
    float3 direction,
    float tMax,
    float pixel,
    float fineDetail,
    float time,
    float3 anchor,
    float3 runs,
    float3 normal,
    float halfLength,
    float crestHeight,
    float fade,
    float2 seedSource,
    float bound,
    inout float plasma,
    inout float core)
{
    float facing = dot(direction, normal);
    if (abs(facing) < 1e-4 || !RayNear(origin, direction, tMax, anchor, bound))
    {
        return;
    }

    float t = -dot(origin, normal) / facing;
    float3 position = origin + direction * t;
    float height = length(position) - 1.0;
    float angle = atan2(dot(position, runs), dot(position, anchor));
    float across = angle / halfLength;
    if (t < 0.0 || t > tMax || height < 0.0 || height > crestHeight * 1.6 || abs(across) > 1.1)
    {
        return;
    }

    float seed = CycleSeed(seedSource.x, seedSource.y);
    float ragged = EvolvingActivityNoise1(angle * 25.0, seed, time, 5.0);
    float crest = crestHeight * (0.45 + 0.7 * ragged) * saturate(1.0 - across * across * across * across);
    float body = 1.0 - smoothstep(crest * 0.5, crest + pixel, height);
    float thinning = 1.0 - 0.6 * saturate(height / max(crest, 1e-3));
    // Vertical threads, a few pixels wide at inspection distance so the fence never reads as a comb.
    float fibres = lerp(0.5, EvolvingActivityNoise1(angle * 45.0, seed + 3.1, time, 2.5), fineDetail);
    // A thin sheet seen edge-on is crossed along its whole width; seen face-on it still glows,
    // as a fainter curtain.
    float path = 0.35 + min(0.02 / max(abs(facing), 0.01), 1.6);
    float hedge = body * thinning * (0.3 + 1.1 * fibres * fibres) * path * fade;
    plasma += hedge;
    core += hedge * fibres * 0.3;
}

// Everything above the surface that the ray meets between its origin and tMax, in star space.
// `flare` collects the white-hot light of loops caught in a flare and of post-flare arcades.
void AccumulateStarActivity(
    float3 origin,
    float3 direction,
    float tMax,
    float pixel,
    float fineDetail,
    float time,
    ActivityLook look,
    inout float plasma,
    inout float core,
    inout float flare,
    inout float ejecta)
{
    // Ejections spread far beyond the other structures and have their own test.
    int ejectionCount = (int)_ActivityCounts.w;
    [loop]
    for (int ejectionIndex = 0; ejectionIndex < ejectionCount; ejectionIndex++)
    {
        float4 a = _ActivityEjections[ejectionIndex * 2];
        float4 b = _ActivityEjections[ejectionIndex * 2 + 1];
        AccumulateEjection(origin, direction, tMax, fineDetail, a.xyz, a.w, b.x, b.yz, ejecta);
    }

    // Every other structure lies within _ActivityBound.x of the centre (plus the pixel margin each
    // test adds). A ray that passes farther out can touch none of them: most of the corona's pixels.
    float3 nearest = origin + direction * clamp(-dot(origin, direction), 0.0, tMax);
    float reach = _ActivityBound.x + pixel * 2.0;
    if (dot(nearest, nearest) > reach * reach)
    {
        return;
    }

    // Magnetic loops: over active regions, fanned out beside them, at prominence sites, and the
    // post-flare arcades of eruptions (which add flare light only).
    int loopCount = (int)_ActivityCounts.x;
    [loop]
    for (int loopIndex = 0; loopIndex < loopCount; loopIndex++)
    {
        int slot = loopIndex * 6;
        float4 a = _ActivityLoops[slot];     // base, half width
        float4 b = _ActivityLoops[slot + 1]; // along, height
        float4 c = _ActivityLoops[slot + 2]; // up, thickness
        float4 d = _ActivityLoops[slot + 3]; // twist, strand factor, release, weight
        float4 e = _ActivityLoops[slot + 4]; // seed source: cycle, site, fate component
        float4 f = _ActivityLoops[slot + 5]; // flare per core, flare per plasma, plasma weight
        float loopPlasma = 0.0;
        float loopCore = 0.0;
        AccumulateLoop(
            origin, direction, tMax, pixel, time,
            a.xyz, b.xyz, c.xyz, a.w, b.w, c.w,
            d.x, look.strandContrast * d.y, d.z, d.w, e.xyz,
            loopPlasma, loopCore);
        // Post-flare arcades (plasma weight 0) add white-hot flare light only.
        plasma += loopPlasma * f.z;
        core += loopCore * f.z;
        flare += loopCore * f.x + loopPlasma * f.y;
    }

    int columnCount = (int)_ActivityCounts.y;
    [loop]
    for (int columnIndex = 0; columnIndex < columnCount; columnIndex++)
    {
        int slot = columnIndex * 4;
        float4 a = _ActivityColumns[slot];
        float4 b = _ActivityColumns[slot + 1];
        float4 c = _ActivityColumns[slot + 2];
        float4 d = _ActivityColumns[slot + 3];
        AccumulateColumn(origin, direction, tMax, pixel, fineDetail, time,
            a.xyz, b.xyz, c.xyz, a.w, b.w, c.w, d.xyz, plasma, core);
    }

    int sheetCount = (int)_ActivityCounts.z;
    [loop]
    for (int sheetIndex = 0; sheetIndex < sheetCount; sheetIndex++)
    {
        int slot = sheetIndex * 4;
        float4 a = _ActivitySheets[slot];
        float4 b = _ActivitySheets[slot + 1];
        float4 c = _ActivitySheets[slot + 2];
        float4 d = _ActivitySheets[slot + 3];
        AccumulateSheet(origin, direction, tMax, pixel, fineDetail, time,
            a.xyz, b.xyz, c.xyz, a.w, b.w, c.w, d.xy, d.z, plasma, core);
    }
}

#endif
