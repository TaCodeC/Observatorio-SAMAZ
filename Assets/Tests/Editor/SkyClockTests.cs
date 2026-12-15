using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The sky clock: local wall-clock time of each place, the Sun's day there, the dial's
    /// geometry, and the scenes' starting hour, which must be a night when every mission of the
    /// route can be done from the Mexican cities.
    /// </summary>
    public sealed class SkyClockTests
    {
        private static readonly GeoCoordinate Mazatlan = BuiltInSkyLocations.Get(BuiltInSkyLocation.MazatlanMexico);
        private static readonly GeoCoordinate Greenwich = BuiltInSkyLocations.Get(BuiltInSkyLocation.GreenwichUnitedKingdom);
        private static readonly GeoCoordinate Sydney = BuiltInSkyLocations.Get(BuiltInSkyLocation.SydneyAustralia);
        private static readonly GeoCoordinate Tromso = BuiltInSkyLocations.Get(BuiltInSkyLocation.TromsoNorway);

        private static DateTime Utc(int year, int month, int day, int hour, int minute = 0)
        {
            return new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc);
        }

        [Test]
        public void MexicoKeepsTheSameHourAllYear()
        {
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(2026, 2, 16, 4)), Is.EqualTo(TimeSpan.FromHours(-7)));
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(2026, 7, 1, 4)), Is.EqualTo(TimeSpan.FromHours(-7)));
            GeoCoordinate guanajuato = BuiltInSkyLocations.Get(BuiltInSkyLocation.GuanajuatoMexico);
            Assert.That(LocalTime.UtcOffset(guanajuato, Utc(2026, 7, 1, 4)), Is.EqualTo(TimeSpan.FromHours(-6)));
        }

        [Test]
        public void MexicoHadSummerTimeFrom1996To2022()
        {
            // The 1991 eclipse: no summer time yet. 2010: summer time from April to October.
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(1991, 7, 11, 19)), Is.EqualTo(TimeSpan.FromHours(-7)));
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(2010, 7, 1, 4)), Is.EqualTo(TimeSpan.FromHours(-6)));
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(2010, 12, 1, 4)), Is.EqualTo(TimeSpan.FromHours(-7)));
            // 2001 ran from 6 May to 30 September.
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(2001, 4, 20, 4)), Is.EqualTo(TimeSpan.FromHours(-7)));
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(2001, 6, 20, 4)), Is.EqualTo(TimeSpan.FromHours(-6)));
            // The last summer, 2022, and none since.
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(2022, 7, 1, 4)), Is.EqualTo(TimeSpan.FromHours(-6)));
            Assert.That(LocalTime.UtcOffset(Mazatlan, Utc(2023, 7, 1, 4)), Is.EqualTo(TimeSpan.FromHours(-7)));
        }

        [Test]
        public void SummerTimeFollowsEachHemisphere()
        {
            // Europe: last Sunday of March 2026 is the 29th, at 01:00 UTC.
            Assert.That(LocalTime.UtcOffset(Greenwich, Utc(2026, 3, 29, 0, 59)), Is.EqualTo(TimeSpan.Zero));
            Assert.That(LocalTime.UtcOffset(Greenwich, Utc(2026, 3, 29, 1)), Is.EqualTo(TimeSpan.FromHours(1)));
            Assert.That(LocalTime.UtcOffset(Greenwich, Utc(2026, 12, 1, 12)), Is.EqualTo(TimeSpan.Zero));
            Assert.That(LocalTime.UtcOffset(Tromso, Utc(2026, 7, 1, 12)), Is.EqualTo(TimeSpan.FromHours(2)));
            // Sydney: summer in January, winter in July.
            Assert.That(LocalTime.UtcOffset(Sydney, Utc(2026, 1, 15, 0)), Is.EqualTo(TimeSpan.FromHours(11)));
            Assert.That(LocalTime.UtcOffset(Sydney, Utc(2026, 7, 15, 0)), Is.EqualTo(TimeSpan.FromHours(10)));
        }

        [Test]
        public void LocalAndUtcRoundTrip()
        {
            DateTime utc = Utc(2026, 2, 16, 4);
            DateTime local = LocalTime.ToLocal(utc, Mazatlan);
            Assert.That(local, Is.EqualTo(new DateTime(2026, 2, 15, 21, 0, 0)));
            Assert.That(LocalTime.ToUtc(local, Mazatlan), Is.EqualTo(utc));
            foreach (GeoCoordinate place in new[] { Greenwich, Sydney, Tromso })
            {
                for (int month = 1; month <= 12; month++)
                {
                    DateTime instant = Utc(2026, month, 10, 15);
                    Assert.That(LocalTime.ToUtc(LocalTime.ToLocal(instant, place), place), Is.EqualTo(instant), $"{place} mes {month}");
                }
            }
        }

        [Test]
        public void TheSunRisesAndSetsAtTheRightHours()
        {
            // Mazatlán, 15 February 2026: sunrise about 06:38 and sunset about 18:02 local (UTC−7).
            DateTime midnightUtc = LocalTime.ToUtc(new DateTime(2026, 2, 15), Mazatlan);
            Assert.That(SolarDay.TryFindRiseOrSet(Mazatlan, midnightUtc, true, 1d, out DateTime riseUtc), Is.True);
            Assert.That(SolarDay.TryFindRiseOrSet(Mazatlan, midnightUtc, false, 1d, out DateTime setUtc), Is.True);
            double rise = LocalTime.ToLocal(riseUtc, Mazatlan).TimeOfDay.TotalHours;
            double set = LocalTime.ToLocal(setUtc, Mazatlan).TimeOfDay.TotalHours;
            Assert.That(rise, Is.InRange(6.4d, 6.9d));
            Assert.That(set, Is.InRange(17.8d, 18.3d));

            float[] day = new float[96];
            SolarDay.SampleDay(Mazatlan, midnightUtc, day);
            Assert.That(day[0], Is.LessThan(-40f), "a medianoche el Sol está muy abajo");
            Assert.That(day[48], Is.GreaterThan(45f), "a mediodía está alto");
            Assert.That(SolarDay.Classify(SolarDay.SunAltitudeDegrees(Mazatlan, Utc(2026, 2, 16, 4))), Is.EqualTo(SkyLight.Night));
        }

        [Test]
        public void PolarDaysHaveNoSunriseOrSunset()
        {
            DateTime june = LocalTime.ToUtc(new DateTime(2026, 6, 21), Tromso);
            Assert.That(SolarDay.TryFindRiseOrSet(Tromso, june, false, 1d, out _), Is.False);
            DateTime december = LocalTime.ToUtc(new DateTime(2026, 12, 21), Tromso);
            Assert.That(SolarDay.TryFindRiseOrSet(Tromso, december, true, 1d, out _), Is.False);
        }

        [Test]
        public void TheDialRunsClockwiseFromMidnightAtTheBottom()
        {
            Type dial = Type.GetType("SkyClockDial, Assembly-CSharp");
            Assert.That(dial, Is.Not.Null);
            MethodInfo toDirection = dial.GetMethod("HourToDirection");
            MethodInfo toHour = dial.GetMethod("DirectionToHour");
            Vector2 Direction(float hour) => (Vector2)toDirection.Invoke(null, new object[] { hour });

            Assert.That(Vector2.Distance(Direction(0f), Vector2.down), Is.LessThan(1e-4f));
            Assert.That(Vector2.Distance(Direction(6f), Vector2.left), Is.LessThan(1e-4f), "el Sol sale por la izquierda");
            Assert.That(Vector2.Distance(Direction(12f), Vector2.up), Is.LessThan(1e-4f));
            Assert.That(Vector2.Distance(Direction(18f), Vector2.right), Is.LessThan(1e-4f));
            for (float hour = 0f; hour < 24f; hour += 0.25f)
            {
                float back = (float)toHour.Invoke(null, new object[] { Direction(hour) });
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(back * 15f, hour * 15f)), Is.LessThan(0.01f), $"hora {hour}");
            }
        }

        [Test]
        public void HoursAreSpokenTheWayChildrenSayThem()
        {
            MethodInfo spoken = Type.GetType("LocalSkyTestHud, Assembly-CSharp").GetMethod("SpokenHour");
            string Say(int hour, int minute) => (string)spoken.Invoke(null, new object[] { new DateTime(2026, 2, 15, hour, minute, 0) });
            Assert.That(Say(21, 0), Is.EqualTo("9:00 de la noche"));
            Assert.That(Say(7, 5), Is.EqualTo("7:05 de la mañana"));
            Assert.That(Say(12, 30), Is.EqualTo("12:30 del mediodía"));
            Assert.That(Say(16, 0), Is.EqualTo("4:00 de la tarde"));
            Assert.That(Say(0, 15), Is.EqualTo("12:15 de la madrugada"));
        }

        // ───────────────────────────── The route at the starting hour ─────────────────────────────

        [Serializable]
        private sealed class Route
        {
            public Chapter[] acts;
        }

        [Serializable]
        private sealed class Chapter
        {
            public string id;
            public Night sky;
            public Mission[] missions;
        }

        [Serializable]
        private sealed class Night
        {
            public int month;
            public int day;
            public int hour;
            public int minute;
        }

        [Serializable]
        private sealed class Mission
        {
            public string id;
            public string kind;
            public string code;
            public int hip;
        }

        /// <summary>
        /// Both scenes open on the same instant: the night of the first act at Mazatlán. Every act
        /// then sets the clock to its own night, and on that night every mission's target is up
        /// from Mazatlán, Guanajuato and Mexico City (each on its own clock): no child meets a
        /// mission they cannot do. A tracing or guided-drawing mission needs its whole figure above
        /// the horizon, as in CelestialMissionController.
        /// </summary>
        [Test]
        public void EveryMissionCanBeDoneOnItsActsNight()
        {
            DateTime start = SceneStartUtc("Assets/Scenes/test.unity");
            Assert.That(SceneStartUtc("Assets/Scenes/Menu.unity"), Is.EqualTo(start), "el menú y el observatorio empiezan a la misma hora");

            Dictionary<int, Vector3> stars = LoadHygDirections();
            Dictionary<string, HashSet<int>> figures = LoadFigures();
            Chapter[] acts = JsonUtility.FromJson<Route>(Resources.Load<TextAsset>("Missions/MisionesObservatorio_es").text).acts;
            Assert.That(acts.Length, Is.GreaterThanOrEqualTo(8));
            Assert.That(acts.Sum(act => act.missions.Length), Is.GreaterThanOrEqualTo(60));

            GeoCoordinate mazatlan = BuiltInSkyLocations.Get(BuiltInSkyLocation.MazatlanMexico);
            Assert.That(ActNight(acts[0].sky, mazatlan, start.Year), Is.EqualTo(start), "las escenas empiezan en la noche del primer acto");

            BuiltInSkyLocation[] places = { BuiltInSkyLocation.MazatlanMexico, BuiltInSkyLocation.GuanajuatoMexico, BuiltInSkyLocation.MexicoCityMexico };
            AstronomyEngineLocalSkyTransform transform = new AstronomyEngineLocalSkyTransform();
            float horizon = Mathf.Sin(1f * Mathf.Deg2Rad);
            foreach (Chapter act in acts)
            {
                foreach (BuiltInSkyLocation place in places)
                {
                    GeoCoordinate location = BuiltInSkyLocations.Get(place);
                    DateTime night = ActNight(act.sky, location, start.Year);
                    Assert.That(SolarDay.Classify(SolarDay.SunAltitudeDegrees(location, night)), Is.EqualTo(SkyLight.Night), $"{place}, acto {act.id}: debe ser de noche");
                    SkyFrame frame = transform.CreateFrame(new ObservationContext(location, night));
                    bool Up(int hipId) => frame.TransformEquatorialJ2000Direction(stars[hipId]).y > horizon;

                    foreach (Mission mission in act.missions)
                    {
                        string where = $"{place}, acto {act.id}, misión {mission.id}";
                        switch (mission.kind)
                        {
                            case "star":
                            case "zoom":
                                if (mission.hip > 0)
                                {
                                    Assert.That(Up(mission.hip), Is.True, where);
                                }

                                break;
                            case "trace":
                            case "constellation":
                                Assert.That(figures[mission.code].All(Up), Is.True, where + ": toda la figura debe estar arriba");
                                break;
                            case "figure":
                                Assert.That(figures[mission.code].Any(Up), Is.True, where);
                                break;
                            case "learn":
                                if (mission.code != "*")
                                {
                                    Assert.That(figures[mission.code].Any(Up), Is.True, where);
                                }

                                break;
                        }
                    }
                }
            }
        }

        /// <summary>An act's night on the place's own clock, as CelestialMissionController sets it.</summary>
        private static DateTime ActNight(Night sky, GeoCoordinate location, int year)
        {
            return LocalTime.ToUtc(new DateTime(year, sky.month, sky.day, sky.hour, sky.minute, 0, DateTimeKind.Unspecified), location);
        }

        private static DateTime SceneStartUtc(string scenePath)
        {
            string text = File.ReadAllText(scenePath);
            Match mode = Regex.Match(text, @"^\s*timeMode: (\d+)", RegexOptions.Multiline);
            Match instant = Regex.Match(text, @"^\s*fixedUtcIso8601: (\S+)", RegexOptions.Multiline);
            Assert.That(mode.Success && instant.Success, Is.True, scenePath);
            // 1 = SkyTimeMode.FixedUtc (LocalSkyController lives outside the assemblies this test sees).
            Assert.That(mode.Groups[1].Value, Is.EqualTo("1"), scenePath + " debe empezar con la hora fija");
            return DateTime.Parse(instant.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        }

        /// <summary>J2000 directions in the vault's convention (x = cos δ sin α, y = sin δ, z = cos δ cos α).</summary>
        private static Dictionary<int, Vector3> LoadHygDirections()
        {
            byte[] data = File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, "Data/hyg_stars.bytes"));
            int count = BitConverter.ToInt32(data, 8);
            Dictionary<int, Vector3> stars = new Dictionary<int, Vector3>(count);
            for (int index = 0; index < count; index++)
            {
                int offset = 16 + index * 48;
                int hip = BitConverter.ToInt32(data, offset);
                float ra = BitConverter.ToSingle(data, offset + 4);
                float dec = BitConverter.ToSingle(data, offset + 8);
                if (hip > 0)
                {
                    stars[hip] = new Vector3(Mathf.Cos(dec) * Mathf.Sin(ra), Mathf.Sin(dec), Mathf.Cos(dec) * Mathf.Cos(ra));
                }
            }

            return stars;
        }

        private static Dictionary<string, HashSet<int>> LoadFigures()
        {
            Dictionary<string, HashSet<int>> figures = new Dictionary<string, HashSet<int>>();
            string[] resources =
            {
                "Constellations/ModernConstellationLines",
                "Constellations/Cultures/MexicaConstellationLines",
                "Constellations/Cultures/MayaConstellationLines"
            };
            foreach (string resource in resources)
            {
                SkyCultureContentTests.LineDocument document = JsonUtility.FromJson<SkyCultureContentTests.LineDocument>(Resources.Load<TextAsset>(resource).text);
                foreach (SkyCultureContentTests.LineFigure figure in document.figures)
                {
                    HashSet<int> hips = new HashSet<int>();
                    foreach (SkyCultureContentTests.LinePath path in figure.polylines ?? Array.Empty<SkyCultureContentTests.LinePath>())
                    {
                        hips.UnionWith(path.hipIds);
                    }

                    foreach (SkyCultureContentTests.LineRing ring in figure.rings ?? Array.Empty<SkyCultureContentTests.LineRing>())
                    {
                        hips.UnionWith(ring.hipIds);
                    }

                    figures[figure.code] = hips;
                }
            }

            return figures;
        }
    }
}
