using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// Missions to find a figure are a guided drawing (GuidedTracePath): the pen follows every line
    /// of the figure and lifts only between separate parts. While the missions run, the sky's lines
    /// never show every constellation at once.
    /// </summary>
    public sealed class GuidedMissionTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static Type PathType => Type.GetType("GuidedTracePath, Assembly-CSharp");
        private static Type StepType => Type.GetType("GuidedTraceStep, Assembly-CSharp");

        private static List<(int from, int to, int ring)> Build(List<int[]> polylines, int rings, Func<int, float> magnitude, Func<int, Vector3> direction = null)
        {
            IList steps = (IList)PathType.GetMethod("Build").Invoke(null, new object[] { polylines, rings, magnitude, direction });
            List<(int, int, int)> result = new List<(int, int, int)>();
            foreach (object step in steps)
            {
                result.Add(((int)StepType.GetField("FromHipId").GetValue(step),
                            (int)StepType.GetField("ToHipId").GetValue(step),
                            (int)StepType.GetField("RingIndex").GetValue(step)));
            }

            return result;
        }

        private static IEnumerable<SkyCultureContentTests.LineFigure> AllFigures()
        {
            foreach (string resource in new[]
                     {
                         "Constellations/ModernConstellationLines",
                         "Constellations/Cultures/MexicaConstellationLines",
                         "Constellations/Cultures/MayaConstellationLines"
                     })
            {
                foreach (SkyCultureContentTests.LineFigure figure in JsonUtility.FromJson<SkyCultureContentTests.LineDocument>(Resources.Load<TextAsset>(resource).text).figures)
                {
                    yield return figure;
                }
            }
        }

        [Test]
        public void ThePenDrawsEveryLineOfEveryFigure()
        {
            int figures = 0;
            foreach (SkyCultureContentTests.LineFigure figure in AllFigures())
            {
                List<int[]> lines = (figure.polylines ?? Array.Empty<SkyCultureContentTests.LinePath>()).Select(path => path.hipIds).ToList();
                int rings = figure.rings?.Length ?? 0;
                List<(int from, int to, int ring)> steps = Build(lines, rings, hip => hip % 97, Direction);
                figures++;
                Assert.That(steps.Count(step => step.ring < 0 && step.from == 0), Is.LessThanOrEqualTo(MinimumStrokes(lines)),
                    $"{figure.code}: el lápiz se levanta más veces de las necesarias");

                HashSet<(int, int)> drawn = new HashSet<(int, int)>();
                int previous = 0;
                for (int index = 0; index < steps.Count; index++)
                {
                    (int from, int to, int ring) = steps[index];
                    if (ring >= 0)
                    {
                        continue;
                    }

                    if (from > 0)
                    {
                        // A line always starts where the pen is.
                        Assert.That(from, Is.EqualTo(previous), $"{figure.code}: paso {index}");
                        drawn.Add((Math.Min(from, to), Math.Max(from, to)));
                    }
                    else
                    {
                        Assert.That(to, Is.Not.EqualTo(previous), $"{figure.code}: el lápiz se levanta para ir a otra estrella");
                    }

                    previous = to;
                }

                foreach (int[] line in lines)
                {
                    for (int index = 1; index < line.Length; index++)
                    {
                        if (line[index] != line[index - 1])
                        {
                            Assert.That(drawn.Contains((Math.Min(line[index], line[index - 1]), Math.Max(line[index], line[index - 1]))),
                                Is.True, $"{figure.code}: falta la línea {line[index - 1]}–{line[index]}");
                        }
                    }
                }

                Assert.That(steps.Count(step => step.ring >= 0), Is.EqualTo(rings), figure.code);
                Assert.That(steps.Count, Is.GreaterThan(0), figure.code);
            }

            Assert.That(figures, Is.GreaterThanOrEqualTo(98));
        }

        private static Dictionary<int, Vector3> directions;

        /// <summary>Real J2000 directions from the HYG binary, in the vault's convention.</summary>
        private static Vector3 Direction(int hipId)
        {
            if (directions == null)
            {
                directions = new Dictionary<int, Vector3>();
                byte[] data = System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.streamingAssetsPath, "Data/hyg_stars.bytes"));
                int count = BitConverter.ToInt32(data, 8);
                for (int index = 0; index < count; index++)
                {
                    int offset = 16 + index * 48;
                    float ra = BitConverter.ToSingle(data, offset + 4);
                    float dec = BitConverter.ToSingle(data, offset + 8);
                    directions[BitConverter.ToInt32(data, offset)] = new Vector3(Mathf.Cos(dec) * Mathf.Sin(ra), Mathf.Sin(dec), Mathf.Cos(dec) * Mathf.Cos(ra));
                }
            }

            return directions.TryGetValue(hipId, out Vector3 direction) ? direction : Vector3.zero;
        }

        /// <summary>
        /// The fewest strokes that can draw the figure: per connected part, half its stars with an
        /// odd number of lines (an Euler path needs none or two), and at least one.
        /// </summary>
        private static int MinimumStrokes(List<int[]> lines)
        {
            Dictionary<int, HashSet<int>> adjacency = new Dictionary<int, HashSet<int>>();
            foreach (int[] line in lines)
            {
                for (int index = 1; index < line.Length; index++)
                {
                    if (line[index] == line[index - 1])
                    {
                        continue;
                    }

                    if (!adjacency.ContainsKey(line[index])) adjacency[line[index]] = new HashSet<int>();
                    if (!adjacency.ContainsKey(line[index - 1])) adjacency[line[index - 1]] = new HashSet<int>();
                    adjacency[line[index]].Add(line[index - 1]);
                    adjacency[line[index - 1]].Add(line[index]);
                }
            }

            HashSet<int> seen = new HashSet<int>();
            int strokes = 0;
            foreach (int start in adjacency.Keys)
            {
                if (!seen.Add(start))
                {
                    continue;
                }

                int odd = 0;
                Stack<int> pending = new Stack<int>();
                pending.Push(start);
                while (pending.Count > 0)
                {
                    int star = pending.Pop();
                    if (adjacency[star].Count % 2 == 1)
                    {
                        odd++;
                    }

                    foreach (int neighbour in adjacency[star])
                    {
                        if (seen.Add(neighbour))
                        {
                            pending.Push(neighbour);
                        }
                    }
                }

                strokes += Math.Max(1, odd / 2);
            }

            return strokes;
        }

        [Test]
        public void TheDrawingStartsAtTheBrightestEndOfALine()
        {
            // Two lines: 1-2-3 and 3-4; star 4 is the brightest end, so the pen starts there and
            // runs 4-3, then 3-2-1 without lifting.
            List<int[]> lines = new List<int[]> { new[] { 1, 2, 3 }, new[] { 3, 4 } };
            Dictionary<int, float> magnitudes = new Dictionary<int, float> { { 1, 3f }, { 2, 0.5f }, { 3, 2f }, { 4, 1f } };
            List<(int from, int to, int ring)> steps = Build(lines, 0, hip => magnitudes[hip]);
            Assert.That(steps, Is.EqualTo(new List<(int, int, int)> { (0, 4, -1), (4, 3, -1), (3, 2, -1), (2, 1, -1) }));
        }

        [Test]
        public void ThePenGoesOnAsStraightAsItCan()
        {
            // A cross: 1-2-3 across and 4-2-5 down. Coming from 1 into 2, the pen goes on to 3
            // (straight), not down to 4 or 5.
            Dictionary<int, Vector3> points = new Dictionary<int, Vector3>
            {
                { 1, new Vector3(-0.1f, 0f, 1f).normalized }, { 2, new Vector3(0f, 0f, 1f) }, { 3, new Vector3(0.1f, 0f, 1f).normalized },
                { 4, new Vector3(0f, 0.1f, 1f).normalized }, { 5, new Vector3(0f, -0.1f, 1f).normalized }
            };
            List<int[]> lines = new List<int[]> { new[] { 1, 2, 3 }, new[] { 4, 2, 5 } };
            List<(int from, int to, int ring)> steps = Build(lines, 0, hip => hip == 1 ? 0f : 3f, hip => points[hip]);
            Assert.That(steps[0], Is.EqualTo((0, 1, -1)));
            Assert.That(steps[1], Is.EqualTo((1, 2, -1)));
            Assert.That(steps[2], Is.EqualTo((2, 3, -1)), "sigue derecho");
        }

        [Test]
        public void MissionsNeverShowEveryConstellation()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/test.unity");
            Type missionType = Type.GetType("CelestialMissionController, Assembly-CSharp");
            Type overlayType = Type.GetType("ConstellationOverlayRenderer, Assembly-CSharp");
            Type modeType = Type.GetType("ConstellationOverlayMode, Assembly-CSharp");
            Component missions = (Component)UnityEngine.Object.FindAnyObjectByType(missionType);
            Component overlay = (Component)UnityEngine.Object.FindAnyObjectByType(overlayType);
            Assert.That(missions, Is.Not.Null);
            Assert.That(overlay, Is.Not.Null);
            FieldInfo modeField = overlayType.GetField("mode", Any);
            object authoredMode = modeField.GetValue(overlay);
            FieldInfo missionField = overlayType.GetField("missionController", Any);
            object authoredMission = missionField.GetValue(overlay);
            MethodInfo setMissionMode = missionType.GetMethod("SetMissionMode");
            MethodInfo setMode = overlayType.GetMethod("SetVisibilityMode");
            MethodInfo cycle = overlayType.GetMethod("CycleVisibilityMode");
            object all = Enum.Parse(modeType, "All");
            try
            {
                missionField.SetValue(overlay, missions);
                setMissionMode.Invoke(missions, new object[] { true });
                setMode.Invoke(overlay, new[] { all });
                Assert.That(modeField.GetValue(overlay).ToString(), Is.EqualTo("Mission"));
                for (int press = 0; press < 4; press++)
                {
                    cycle.Invoke(overlay, null);
                    Assert.That(modeField.GetValue(overlay).ToString(), Is.Not.EqualTo("All"), "en modo misión «Líneas» no llega a «todas»");
                }

                setMissionMode.Invoke(missions, new object[] { false });
                setMode.Invoke(overlay, new[] { all });
                Assert.That(modeField.GetValue(overlay).ToString(), Is.EqualTo("All"), "explorando sí se ven todas");
            }
            finally
            {
                setMissionMode.Invoke(missions, new object[] { true });
                modeField.SetValue(overlay, authoredMode);
                missionField.SetValue(overlay, authoredMission);
            }
        }
    }
}
