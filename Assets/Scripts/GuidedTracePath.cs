using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One step of a guided trace: the star (or ring) to reach next, and the star the pen comes from.
/// <see cref="FromHipId"/> is 0 when the pen lifts (the first star, or a jump to a separate part
/// of the figure); <see cref="RingIndex"/> is the figure's ring for a cluster such as the Pleiades.
/// </summary>
public readonly struct GuidedTraceStep
{
    public readonly int FromHipId;
    public readonly int ToHipId;
    public readonly int RingIndex;

    public GuidedTraceStep(int fromHipId, int toHipId, int ringIndex = -1)
    {
        FromHipId = fromHipId;
        ToHipId = toHipId;
        RingIndex = ringIndex;
    }

    public bool IsRing => RingIndex >= 0;
    public bool DrawsLine => FromHipId > 0 && ToHipId > 0 && FromHipId != ToHipId;
}

/// <summary>
/// The order in which a figure is drawn when the app guides a child through it, star after star,
/// planned so the shape is easy to follow:
///
/// <list type="bullet">
/// <item>Every line of the figure is drawn exactly once (shared and repeated segments of the
/// source polylines are merged).</item>
/// <item>The pen starts at the brightest star at an end of a line (a star with an odd number of
/// lines), the easiest place to begin, and lifts as few times as the figure allows: a line that
/// would leave part of the figure cut off is drawn last (Fleury's rule).</item>
/// <item>Among the lines it may take, the pen goes on as straight as possible, so arms, legs and
/// belts are drawn in one stroke instead of zig-zagging.</item>
/// <item>When it must lift, it goes to the nearest star where lines are still missing,
/// preferring the end of a line.</item>
/// </list>
/// Rings (star clusters) come last.
/// </summary>
public static class GuidedTracePath
{
    /// <param name="direction">Unit direction of a star on the sky (any frame), or zero if unknown.</param>
    public static List<GuidedTraceStep> Build(
        IReadOnlyList<int[]> polylines,
        int ringCount,
        Func<int, float> magnitude,
        Func<int, Vector3> direction = null)
    {
        Dictionary<int, List<int>> adjacency = new Dictionary<int, List<int>>();
        HashSet<long> edges = new HashSet<long>();
        if (polylines != null)
        {
            foreach (int[] line in polylines)
            {
                if (line == null)
                {
                    continue;
                }

                for (int index = 1; index < line.Length; index++)
                {
                    int a = line[index - 1];
                    int b = line[index];
                    if (a == b || a <= 0 || b <= 0 || !edges.Add(Key(a, b)))
                    {
                        continue;
                    }

                    Neighbours(adjacency, a).Add(b);
                    Neighbours(adjacency, b).Add(a);
                }
            }
        }

        List<GuidedTraceStep> steps = new List<GuidedTraceStep>();
        HashSet<long> remaining = new HashSet<long>(edges);
        int current = 0;
        int previous = 0;
        while (remaining.Count > 0)
        {
            if (current == 0 || RemainingDegree(adjacency, remaining, current) == 0)
            {
                // Lift the pen: the first star, or the nearest star with lines still to draw.
                int start = PickStart(adjacency, remaining, current, magnitude, direction);
                steps.Add(new GuidedTraceStep(0, start));
                previous = 0;
                current = start;
            }

            int next = PickNext(adjacency, remaining, previous, current, magnitude, direction);
            remaining.Remove(Key(current, next));
            steps.Add(new GuidedTraceStep(current, next));
            previous = current;
            current = next;
        }

        for (int ring = 0; ring < ringCount; ring++)
        {
            steps.Add(new GuidedTraceStep(0, 0, ring));
        }

        return steps;
    }

    private static int PickStart(
        Dictionary<int, List<int>> adjacency,
        HashSet<long> remaining,
        int from,
        Func<int, float> magnitude,
        Func<int, Vector3> direction)
    {
        int best = 0;
        float bestScore = float.MaxValue;
        Vector3 here = from > 0 ? Direction(direction, from) : Vector3.zero;
        foreach (KeyValuePair<int, List<int>> star in adjacency)
        {
            int degree = RemainingDegree(adjacency, remaining, star.Key);
            if (degree == 0)
            {
                continue;
            }

            // Ends of lines first (an odd number of lines still to draw), then: at the very start
            // the brightest, later the nearest to where the pen lifted.
            float score = degree % 2 == 1 ? 0f : 1000f;
            if (from == 0 || here == Vector3.zero)
            {
                score += Magnitude(magnitude, star.Key);
            }
            else
            {
                Vector3 there = Direction(direction, star.Key);
                score += there == Vector3.zero ? 500f : Vector3.Angle(here, there);
            }

            if (score < bestScore || score == bestScore && star.Key < best)
            {
                bestScore = score;
                best = star.Key;
            }
        }

        return best;
    }

    private static int PickNext(
        Dictionary<int, List<int>> adjacency,
        HashSet<long> remaining,
        int previous,
        int current,
        Func<int, float> magnitude,
        Func<int, Vector3> direction)
    {
        List<int> options = new List<int>();
        foreach (int neighbour in adjacency[current])
        {
            if (remaining.Contains(Key(current, neighbour)))
            {
                options.Add(neighbour);
            }
        }

        // Fleury: never cross a bridge to a part of the figure you could not come back from,
        // unless it is the only line left here.
        List<int> safe = options.Count == 1
            ? options
            : options.FindAll(option => !IsBridge(adjacency, remaining, current, option));
        if (safe.Count == 0)
        {
            safe = options;
        }

        Vector3 here = Direction(direction, current);
        Vector3 incoming = previous > 0 && here != Vector3.zero && Direction(direction, previous) != Vector3.zero
            ? (here - Direction(direction, previous)).normalized
            : Vector3.zero;
        int best = safe[0];
        float bestScore = float.MaxValue;
        foreach (int option in safe)
        {
            Vector3 there = Direction(direction, option);
            float score;
            if (incoming != Vector3.zero && there != Vector3.zero)
            {
                // The smaller the turn, the easier the stroke is to follow.
                score = Vector3.Angle(incoming, (there - here).normalized);
            }
            else
            {
                // First stroke: towards the brighter star.
                score = 90f + Magnitude(magnitude, option);
            }

            if (score < bestScore || score == bestScore && option < best)
            {
                bestScore = score;
                best = option;
            }
        }

        return best;
    }

    /// <summary>True when drawing current–next would leave current's other lines unreachable.</summary>
    private static bool IsBridge(Dictionary<int, List<int>> adjacency, HashSet<long> remaining, int current, int next)
    {
        long key = Key(current, next);
        remaining.Remove(key);
        bool reachable = Reachable(adjacency, remaining, next, current);
        remaining.Add(key);
        return !reachable;
    }

    private static bool Reachable(Dictionary<int, List<int>> adjacency, HashSet<long> remaining, int from, int to)
    {
        Stack<int> pending = new Stack<int>();
        HashSet<int> seen = new HashSet<int> { from };
        pending.Push(from);
        while (pending.Count > 0)
        {
            int star = pending.Pop();
            if (star == to)
            {
                return true;
            }

            foreach (int neighbour in adjacency[star])
            {
                if (remaining.Contains(Key(star, neighbour)) && seen.Add(neighbour))
                {
                    pending.Push(neighbour);
                }
            }
        }

        return false;
    }

    private static int RemainingDegree(Dictionary<int, List<int>> adjacency, HashSet<long> remaining, int star)
    {
        int degree = 0;
        if (adjacency.TryGetValue(star, out List<int> neighbours))
        {
            foreach (int neighbour in neighbours)
            {
                if (remaining.Contains(Key(star, neighbour)))
                {
                    degree++;
                }
            }
        }

        return degree;
    }

    private static List<int> Neighbours(Dictionary<int, List<int>> adjacency, int star)
    {
        if (!adjacency.TryGetValue(star, out List<int> list))
        {
            list = new List<int>();
            adjacency[star] = list;
        }

        return list;
    }

    private static long Key(int a, int b)
    {
        return a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
    }

    private static float Magnitude(Func<int, float> magnitude, int hipId)
    {
        float value = magnitude != null ? magnitude(hipId) : 0f;
        return float.IsNaN(value) || float.IsInfinity(value) ? 99f : value;
    }

    private static Vector3 Direction(Func<int, Vector3> direction, int hipId)
    {
        return direction != null ? direction(hipId) : Vector3.zero;
    }
}
