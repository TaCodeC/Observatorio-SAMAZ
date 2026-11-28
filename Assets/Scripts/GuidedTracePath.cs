using System;
using System.Collections.Generic;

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
/// The order in which a figure is drawn when the app guides a child through it, star after star.
/// It follows the figure's polylines, continuing from the star the pen is on whenever a polyline
/// starts or ends there, so the pen lifts only where the drawing really has separate parts. It
/// starts at the brightest star at the end of a line, the easiest place to begin. Rings come last.
/// Every line of the figure is drawn at least once.
/// </summary>
public static class GuidedTracePath
{
    public static List<GuidedTraceStep> Build(IReadOnlyList<int[]> polylines, int ringCount, Func<int, float> magnitude)
    {
        List<GuidedTraceStep> steps = new List<GuidedTraceStep>();
        List<int[]> remaining = new List<int[]>();
        if (polylines != null)
        {
            foreach (int[] polyline in polylines)
            {
                if (polyline != null && polyline.Length > 0)
                {
                    remaining.Add(polyline);
                }
            }
        }

        int current = 0;
        if (remaining.Count > 0)
        {
            // Begin at the brightest end of any line.
            int bestLine = 0;
            bool bestAtEnd = false;
            float bestMagnitude = float.MaxValue;
            for (int index = 0; index < remaining.Count; index++)
            {
                int[] line = remaining[index];
                Consider(index, false, line[0]);
                Consider(index, true, line[line.Length - 1]);
            }

            void Consider(int index, bool atEnd, int hipId)
            {
                float value = magnitude != null ? magnitude(hipId) : 0f;
                if (float.IsNaN(value))
                {
                    value = float.MaxValue;
                }

                if (value < bestMagnitude)
                {
                    bestMagnitude = value;
                    bestLine = index;
                    bestAtEnd = atEnd;
                }
            }

            int[] first = remaining[bestLine];
            remaining.RemoveAt(bestLine);
            remaining.Insert(0, bestAtEnd ? Reversed(first) : first);
        }

        while (remaining.Count > 0)
        {
            int pick = 0;
            bool reverse = false;
            for (int index = 0; index < remaining.Count; index++)
            {
                int[] line = remaining[index];
                if (line[0] == current)
                {
                    pick = index;
                    reverse = false;
                    break;
                }

                if (line[line.Length - 1] == current)
                {
                    pick = index;
                    reverse = true;
                    break;
                }
            }

            int[] polyline = reverse ? Reversed(remaining[pick]) : remaining[pick];
            remaining.RemoveAt(pick);
            for (int index = 0; index < polyline.Length; index++)
            {
                int hipId = polyline[index];
                if (index == 0)
                {
                    if (hipId != current)
                    {
                        steps.Add(new GuidedTraceStep(0, hipId));
                    }
                }
                else if (hipId != polyline[index - 1])
                {
                    steps.Add(new GuidedTraceStep(polyline[index - 1], hipId));
                }

                current = hipId;
            }
        }

        for (int ring = 0; ring < ringCount; ring++)
        {
            steps.Add(new GuidedTraceStep(0, 0, ring));
        }

        return steps;
    }

    private static int[] Reversed(int[] line)
    {
        int[] copy = (int[])line.Clone();
        Array.Reverse(copy);
        return copy;
    }
}
