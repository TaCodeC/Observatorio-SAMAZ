using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The zoomed star's activity, worked out once per frame for its shaders (StarActivityState):
    /// the Sun shows its structures, a quiet star none, and the overall bound the shaders use to
    /// skip far rays really holds every structure.
    /// </summary>
    public sealed class StarActivityStateTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static Type StateType => Type.GetType("StarActivityState, Assembly-CSharp");

        private static object Evaluate(float time, float activity)
        {
            object state = Activator.CreateInstance(StateType);
            StateType.GetMethod("Evaluate", new[] { typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float) })
                .Invoke(state, new object[] { time, 0.23f, activity, 0.45f, 12f, 1.2f, 1.5f });
            return state;
        }

        private static int Count(object state, string property)
        {
            return (int)StateType.GetProperty(property).GetValue(state);
        }

        [Test]
        public void TheSunShowsLoopsSurgesAndProminences()
        {
            Assert.That(StateType, Is.Not.Null);
            int loops = 0;
            int columns = 0;
            int sheets = 0;
            foreach (float time in new[] { 3f, 41f, 130f, 517f })
            {
                object state = Evaluate(time, 0.95f);
                loops += Count(state, "LoopCount");
                columns += Count(state, "ColumnCount");
                sheets += Count(state, "SheetCount");
            }

            Assert.That(loops, Is.GreaterThan(0));
            Assert.That(columns, Is.GreaterThan(0));
            Assert.That(sheets, Is.GreaterThan(0));
        }

        [Test]
        public void AQuietStarHasNoActivity()
        {
            object state = Evaluate(41f, 0f);
            Assert.That(Count(state, "LoopCount") + Count(state, "ColumnCount") + Count(state, "SheetCount") + Count(state, "EjectionCount"), Is.EqualTo(0));
        }

        [Test]
        public void TheOverallBoundHoldsEveryStructure()
        {
            for (float time = 0f; time < 900f; time += 7.3f)
            {
                object state = Evaluate(time, 0.95f);
                float bound = (float)StateType.GetField("bound", Private).GetValue(state);
                Vector4[] loops = (Vector4[])StateType.GetField("loops", Private).GetValue(state);
                for (int index = 0; index < Count(state, "LoopCount"); index++)
                {
                    int slot = index * 6;
                    Vector3 basePoint = loops[slot];
                    Vector3 up = loops[slot + 2];
                    float halfWidth = loops[slot].w;
                    float height = loops[slot + 1].w;
                    float thickness = loops[slot + 2].w;
                    Vector3 centre = basePoint + up * (height * 0.5f);
                    float radius = Mathf.Sqrt(halfWidth * halfWidth + height * height * 0.25f) + thickness * 4f;
                    Assert.That(centre.magnitude + radius, Is.LessThanOrEqualTo(bound), $"loop {index} at t={time}");
                }

                Vector4[] columns = (Vector4[])StateType.GetField("columns", Private).GetValue(state);
                for (int index = 0; index < Count(state, "ColumnCount"); index++)
                {
                    Vector3 middle = columns[index * 4 + 1];
                    float reach = columns[index * 4].w * 0.6f + columns[index * 4 + 1].w * 6f;
                    Assert.That(middle.magnitude + reach, Is.LessThanOrEqualTo(bound), $"surge {index} at t={time}");
                }

                Vector4[] sheets = (Vector4[])StateType.GetField("sheets", Private).GetValue(state);
                for (int index = 0; index < Count(state, "SheetCount"); index++)
                {
                    Vector3 anchor = sheets[index * 4];
                    Assert.That(anchor.magnitude + sheets[index * 4 + 3].z, Is.LessThanOrEqualTo(bound), $"hedgerow {index} at t={time}");
                }
            }
        }
    }
}
