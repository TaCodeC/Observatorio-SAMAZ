using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The mission route (Resources/Missions): every target exists in the data the app draws, the
    /// tracing missions have lines to trace, the cards they ask for have that tab, and missions
    /// unlock one after another.
    /// </summary>
    public sealed class MissionRouteTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static Type LoaderType => Type.GetType("MissionCatalogLoader, Assembly-CSharp");
        private static Type ControllerType => Type.GetType("CelestialMissionController, Assembly-CSharp");

        private static List<Dictionary<string, object>> LoadMissions()
        {
            object[] arguments = { null, null };
            bool loaded = (bool)LoaderType.GetMethod("TryLoad").Invoke(null, arguments);
            Assert.That(loaded, Is.True, (string)arguments[1]);
            List<Dictionary<string, object>> missions = new List<Dictionary<string, object>>();
            foreach (object chapter in (IEnumerable)arguments[0].GetType().GetProperty("Chapters").GetValue(arguments[0]))
            {
                foreach (object mission in (IEnumerable)chapter.GetType().GetField("missions").GetValue(chapter))
                {
                    Dictionary<string, object> fields = new Dictionary<string, object>();
                    foreach (FieldInfo field in mission.GetType().GetFields())
                    {
                        fields[field.Name] = field.GetValue(mission);
                    }

                    missions.Add(fields);
                }
            }

            return missions;
        }

        private static string Text(Dictionary<string, object> mission, string field)
        {
            return (mission[field] as string)?.Trim() ?? string.Empty;
        }

        [Test]
        public void EveryMissionPointsAtSomethingTheAppDraws()
        {
            List<Dictionary<string, object>> missions = LoadMissions();
            Assert.That(missions.Count, Is.GreaterThanOrEqualTo(60));

            string names = File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data/star_names.json"));
            Type lineLoader = Type.GetType("ConstellationLineCatalogLoader, Assembly-CSharp");
            Type cultures = Type.GetType("SkyCultureController, Assembly-CSharp");
            Type infoLoader = Type.GetType("ConstellationInfoCatalogLoader, Assembly-CSharp");
            object[] infoArguments = { null, null };
            Assert.That((bool)infoLoader.GetMethod("TryLoad").Invoke(null, infoArguments), Is.True);
            object info = infoArguments[0];

            foreach (Dictionary<string, object> mission in missions)
            {
                string id = Text(mission, "id");
                string kind = Text(mission, "kind");
                string code = Text(mission, "code");
                int hip = (int)mission["hip"];
                Assert.That(Text(mission, "title"), Is.Not.Empty, id);
                Assert.That(Text(mission, "instruction").Length, Is.InRange(10, 140), $"{id}: instrucción para leer en el menú");
                Assert.That(Text(mission, "success"), Is.Not.Empty, id);

                if (kind == "star" || kind == "zoom" && hip != 0)
                {
                    Assert.That(names.Contains($"\"{hip}\""), Is.True, $"{id}: HIP {hip} sin nombre en el catálogo");
                }

                if (kind == "constellation" || kind == "figure" || kind == "trace")
                {
                    string path = (string)cultures.GetMethod("LineCatalogPathFor").Invoke(null, new object[] { code });
                    object[] lineArguments = { path, null, null };
                    MethodInfo tryLoad = Array.Find(lineLoader.GetMethods(), method => method.Name == "TryLoad" && method.GetParameters().Length == 3);
                    Assert.That((bool)tryLoad.Invoke(null, lineArguments), Is.True, $"{id}: {lineArguments[2]}");
                    object[] figureArguments = { code, null };
                    Assert.That((bool)lineArguments[1].GetType().GetMethod("TryGetFigure").Invoke(lineArguments[1], figureArguments), Is.True, $"{id}: la figura {code} no existe");
                }

                if (kind == "trace")
                {
                    MethodInfo traceable = Type.GetType("ConstellationDrawingController, Assembly-CSharp").GetMethod("HasTraceableLines");
                    Assert.That((bool)traceable.Invoke(null, new object[] { code }), Is.True, $"{id}: {code} no tiene líneas para trazar");
                }

                if (kind == "learn" && code != "*")
                {
                    object[] entryArguments = { code, null };
                    Assert.That((bool)info.GetType().GetMethod("TryGetEntry").Invoke(info, entryArguments), Is.True, $"{id}: no hay tarjeta para {code}");
                    object entry = entryArguments[1];
                    string host = (string)entry.GetType().GetField("hostCode").GetValue(entry);
                    if (!string.IsNullOrEmpty(host) && host != code)
                    {
                        entryArguments = new object[] { host, null };
                        Assert.That((bool)info.GetType().GetMethod("TryGetEntry").Invoke(info, entryArguments), Is.True);
                        entry = entryArguments[1];
                    }

                    object[] sectionArguments = { Text(mission, "tab"), null };
                    Assert.That((bool)entry.GetType().GetMethod("TryGetSection").Invoke(entry, sectionArguments), Is.True,
                        $"{id}: la tarjeta de {code} no tiene la pestaña {Text(mission, "tab")}");
                }

                if (kind == "culture")
                {
                    Assert.That(Text(mission, "culture"), Is.EqualTo("mexica").Or.EqualTo("maya").Or.EqualTo("moderna"), id);
                }
            }
        }

        [Test]
        public void MissionsUnlockOneAfterAnother()
        {
            GameObject host = new GameObject("Missions");
            try
            {
                Component controller = host.AddComponent(ControllerType);
                ControllerType.GetField("rememberProgress", Any).SetValue(controller, false);
                Assert.That((bool)ControllerType.GetProperty("HasMission").GetValue(controller), Is.True);
                Assert.That((int)ControllerType.GetProperty("MissionCount").GetValue(controller), Is.GreaterThanOrEqualTo(15));
                Assert.That((int)ControllerType.GetProperty("ActiveMissionIndex").GetValue(controller), Is.EqualTo(0));

                // Locked: the first mission is not done and its target is not known to be hidden.
                ControllerType.GetMethod("SelectNextMission").Invoke(controller, null);
                Assert.That((int)ControllerType.GetProperty("ActiveMissionIndex").GetValue(controller), Is.EqualTo(0));

                // Accomplishing it opens the next one.
                object first = ControllerType.GetProperty("ActiveMission").GetValue(controller);
                ControllerType.GetMethod("Complete", Any).Invoke(controller, new[] { first });
                Assert.That((int)ControllerType.GetProperty("CompletedCount").GetValue(controller), Is.EqualTo(1));
                ControllerType.GetMethod("SelectNextMission").Invoke(controller, null);
                Assert.That((int)ControllerType.GetProperty("ActiveMissionIndex").GetValue(controller), Is.EqualTo(1));

                // Going back is always allowed.
                ControllerType.GetMethod("SelectPreviousMission").Invoke(controller, null);
                Assert.That((int)ControllerType.GetProperty("ActiveMissionIndex").GetValue(controller), Is.EqualTo(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        /// <summary>
        /// The route is told in acts: general ones with the Greek stories and Mexican ones, each on
        /// a night of the year. Any act can be opened; inside it the missions open in order, and
        /// "Siguiente" after an act's last mission goes on to the next act.
        /// </summary>
        [Test]
        public void ActsCanBeChosenInAnyOrderAndOpenInOrderInside()
        {
            GameObject host = new GameObject("Missions");
            try
            {
                Component controller = host.AddComponent(ControllerType);
                ControllerType.GetField("rememberProgress", Any).SetValue(controller, false);
                int acts = (int)ControllerType.GetProperty("ActCount").GetValue(controller);
                Assert.That(acts, Is.GreaterThanOrEqualTo(8));
                int mexican = 0;
                int total = 0;
                for (int act = 0; act < acts; act++)
                {
                    object[] index = { act };
                    Assert.That((string)ControllerType.GetMethod("ActTitle").Invoke(controller, index), Is.Not.Empty);
                    Assert.That((string)ControllerType.GetMethod("ActSummary").Invoke(controller, index), Is.Not.Empty);
                    object sky = ControllerType.GetMethod("ActSky").Invoke(controller, index);
                    Assert.That((bool)sky.GetType().GetProperty("IsSet").GetValue(sky), Is.True, $"el acto {act + 1} necesita su noche");
                    mexican += (bool)ControllerType.GetMethod("ActIsMexican").Invoke(controller, index) ? 1 : 0;
                    total += (int)ControllerType.GetMethod("ActMissionCount").Invoke(controller, index);
                }

                Assert.That(mexican, Is.InRange(3, acts - 4), "actos mexicanos y generales");
                Assert.That(total, Is.EqualTo((int)ControllerType.GetProperty("MissionCount").GetValue(controller)));

                // A later act opens on its first mission, without doing the ones before.
                int last = acts - 1;
                ControllerType.GetMethod("SelectAct").Invoke(controller, new object[] { last });
                Assert.That((int)ControllerType.GetProperty("ActiveActIndex").GetValue(controller), Is.EqualTo(last));
                Assert.That((int)ControllerType.GetProperty("ActiveMissionNumberInAct").GetValue(controller), Is.EqualTo(1));

                // Inside the act, the second mission waits for the first.
                int firstOfLast = (int)ControllerType.GetProperty("ActiveMissionIndex").GetValue(controller);
                ControllerType.GetMethod("SelectNextMission").Invoke(controller, null);
                Assert.That((int)ControllerType.GetProperty("ActiveMissionIndex").GetValue(controller), Is.EqualTo(firstOfLast));

                // Finishing act I and pressing "Siguiente" goes on to act II.
                ControllerType.GetMethod("SelectAct").Invoke(controller, new object[] { 0 });
                int actOne = (int)ControllerType.GetMethod("ActMissionCount").Invoke(controller, new object[] { 0 });
                for (int step = 0; step < actOne; step++)
                {
                    object mission = ControllerType.GetProperty("ActiveMission").GetValue(controller);
                    ControllerType.GetMethod("Complete", Any).Invoke(controller, new[] { mission });
                    ControllerType.GetMethod("SelectNextMission").Invoke(controller, null);
                }

                Assert.That((bool)ControllerType.GetMethod("IsActFinished").Invoke(controller, new object[] { 0 }), Is.True);
                Assert.That((int)ControllerType.GetProperty("ActiveActIndex").GetValue(controller), Is.EqualTo(1));
                Assert.That((int)ControllerType.GetProperty("ActiveMissionNumberInAct").GetValue(controller), Is.EqualTo(1));

                // Choosing a finished act again starts it from its first mission.
                ControllerType.GetMethod("SelectAct").Invoke(controller, new object[] { 0 });
                Assert.That((int)ControllerType.GetProperty("ActiveMissionIndex").GetValue(controller), Is.EqualTo(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void EveryMissionHasItsVoiceWhenPlaceholdersExist()
        {
            string folder = Path.Combine(Application.dataPath, "Resources/Narration/Placeholder");
            if (!Directory.Exists(folder))
            {
                Assert.Ignore("Sin narraciones de prueba (Tools/generate_placeholder_narration.py).");
            }

            foreach (Dictionary<string, object> mission in LoadMissions())
            {
                string id = Text(mission, "id");
                Assert.That(File.Exists(Path.Combine(folder, $"mision_{id}.wav")), Is.True, $"falta la voz de {id}");
                Assert.That(File.Exists(Path.Combine(folder, $"mision_{id}_logro.wav")), Is.True, $"falta la voz de logro de {id}");
            }
        }
    }
}
