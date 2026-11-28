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

        private static List<(int from, int to, int ring)> Build(List<int[]> polylines, int rings, Func<int, float> magnitude)
        {
            IList steps = (IList)PathType.GetMethod("Build").Invoke(null, new object[] { polylines, rings, magnitude });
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
                List<(int from, int to, int ring)> steps = Build(lines, rings, hip => hip % 97);
                figures++;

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
