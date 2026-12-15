using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The headset's floating menu: it stays where it is while the player looks around and only
    /// comes back in front past 120° of turn; the test HUD builds it with a close button.
    /// </summary>
    public sealed class VrFloatingMenuTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const float StepSeconds = 0.1f;

        private static Type MenuType => Type.GetType("VrFloatingMenu, Assembly-CSharp");

        /// <summary>How many acts the scene's mission route has (one button each in the acts view).</summary>
        private static int ActCount()
        {
            Type controller = Type.GetType("CelestialMissionController, Assembly-CSharp");
            UnityEngine.Object missions = UnityEngine.Object.FindAnyObjectByType(controller);
            return missions == null ? 0 : (int)controller.GetProperty("ActCount").GetValue(missions);
        }

        [Test]
        public void RecentersOnlyPastTheLimitAroundTheVertical()
        {
            Assert.That(ShouldRecenter(0f, 119f, 120f), Is.False);
            Assert.That(ShouldRecenter(0f, -121f, 120f), Is.True);
            // 170° → −60° is 130° the short way round, across the ±180° seam.
            Assert.That(ShouldRecenter(170f, -60f, 120f), Is.True);
            Assert.That(ShouldRecenter(170f, -80f, 120f), Is.False);
        }

        [Test]
        public void HeadYawStaysPutWhenLookingAtTheZenith()
        {
            Assert.That(HeadYaw(Quaternion.Euler(0f, 30f, 0f)), Is.EqualTo(30f).Within(0.01f));
            Assert.That(HeadYaw(Quaternion.Euler(-89.5f, 30f, 0f)), Is.EqualTo(30f).Within(0.01f));
            Assert.That(HeadYaw(Quaternion.Euler(80f, 30f, 0f)), Is.EqualTo(30f).Within(0.01f));
            Assert.That(Mathf.DeltaAngle(HeadYaw(Quaternion.Euler(-60f, 200f, 0f)), 200f), Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void MenuStaysInPlaceUntilTheHeadTurnsMoreThan120Degrees()
        {
            GameObject head = new GameObject("Test Head", typeof(Camera));
            GameObject canvasObject = new GameObject("Test Menu", typeof(Canvas));
            try
            {
                // World space first: a screen-space canvas drives its own size.
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvasObject.transform).sizeDelta = new Vector2(1000f, 600f);
                Component menu = canvasObject.AddComponent(MenuType);
                MenuType.GetMethod("Initialize", new[] { typeof(Camera), typeof(float) }).Invoke(menu, new object[] { head.GetComponent<Camera>(), 0.6f });
                Run(menu, 1f);

                Transform panel = canvasObject.transform;
                Vector3 home = panel.position;
                Assert.That(panel.lossyScale.x * 1000f, Is.EqualTo(0.6f).Within(1e-4f));
                Assert.That(Vector3.Distance(home, head.transform.position), Is.EqualTo(0.8f).Within(1e-3f));
                Assert.That(home.y, Is.LessThan(head.transform.position.y), "below the eyes");
                Assert.That(MenuYaw(panel, head.transform), Is.EqualTo(0f).Within(0.5f));

                // Looking to the side, behind-ish or straight up leaves the menu where it is.
                foreach (Vector3 look in new[] { new Vector3(0f, 100f, 0f), new Vector3(-88f, 10f, 0f), new Vector3(30f, -115f, 0f) })
                {
                    head.transform.rotation = Quaternion.Euler(look);
                    Run(menu, 2f);
                    Assert.That(Vector3.Distance(panel.position, home), Is.LessThan(1e-5f), $"looking at {look}");
                }

                // Past 120° it glides back in front.
                head.transform.rotation = Quaternion.Euler(0f, 130f, 0f);
                Run(menu, 3f);
                Assert.That(Mathf.DeltaAngle(MenuYaw(panel, head.transform), 130f), Is.EqualTo(0f).Within(1.5f));

                // And it stays there again while the player looks back towards the old place.
                Vector3 recentered = panel.position;
                head.transform.rotation = Quaternion.Euler(0f, 20f, 0f);
                Run(menu, 2f);
                Assert.That(Vector3.Distance(panel.position, recentered), Is.LessThan(1e-5f));

                // Reopening (PlaceInFront) puts it straight in front at once.
                MenuType.GetMethod("PlaceInFront").Invoke(menu, null);
                Assert.That(MenuYaw(panel, head.transform), Is.EqualTo(20f).Within(0.5f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(head);
            }
        }

        [Test]
        public void TestHudBuildsAFloatingMenuWithACloseButton()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/test.unity");

            Type hudType = Type.GetType("LocalSkyTestHud, Assembly-CSharp");
            Type presentationType = Type.GetType("TestHudPresentation, Assembly-CSharp");
            Type buttonType = Type.GetType("UnityEngine.UI.Button, UnityEngine.UI");
            Assert.That(hudType, Is.Not.Null);
            Assert.That(presentationType, Is.Not.Null);
            Assert.That(buttonType, Is.Not.Null);

            GameObject cameraObject = Camera.main.gameObject;
            Component hud = cameraObject.GetComponent(hudType);
            FieldInfo presentation = hudType.GetField("presentation", Instance);
            object authored = presentation.GetValue(hud);
            presentation.SetValue(hud, Enum.Parse(presentationType, "MenuFlotante"));

            GameObject canvasObject = null;
            try
            {
                hudType.GetMethod("BuildHud", Instance).Invoke(hud, null);
                canvasObject = GameObject.Find("Local Sky Test HUD");
                Assert.That(canvasObject, Is.Not.Null);
                Assert.That(canvasObject.GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.WorldSpace));
                Assert.That(canvasObject.GetComponent(MenuType), Is.Not.Null);
                // Locations, six sky tiles (FPS among them), four mission buttons (back, next, acts, missions or
                // exploring), the acts view (start over, back and one button per act), the close
                // button, five page tabs, the clock's eight buttons and the calendar's 71 (back,
                // four arrows, the month that opens the years, 42 days, 20 years, today, the next
                // full Moon and the next eclipse), and the events catalogue's 20 (its button on the
                // Hora page, back, three lists, two arrows, 13 rows).
                Assert.That(
                    canvasObject.GetComponentsInChildren(buttonType, true).Length,
                    Is.EqualTo(BuiltInSkyLocations.All.Count + 26 + 71 + 20 + ActCount()));
                Transform timePage = canvasObject.transform.Find("Floating Menu Panel/Page Hora");
                Assert.That(timePage, Is.Not.Null);
                Assert.That(timePage.GetComponentInChildren(Type.GetType("SkyClockDial, Assembly-CSharp"), true), Is.Not.Null);

                // One page at a time: the mission first, another tab swaps it.
                Transform missionPage = canvasObject.transform.Find("Floating Menu Panel/Page Misión");
                Transform placePage = canvasObject.transform.Find("Floating Menu Panel/Page Lugar");
                Assert.That(missionPage.gameObject.activeSelf, Is.True);
                Assert.That(placePage.gameObject.activeSelf, Is.False);
                Component placeTab = canvasObject.transform.Find("Floating Menu Panel/Tab Lugar").GetComponent(buttonType);
                ((UnityEvent)buttonType.GetProperty("onClick").GetValue(placeTab)).Invoke();
                Assert.That(missionPage.gameObject.activeSelf, Is.False);
                Assert.That(placePage.gameObject.activeSelf, Is.True);

                RectTransform rect = (RectTransform)canvasObject.transform;
                Assert.That(rect.sizeDelta.x * rect.lossyScale.x, Is.EqualTo(0.62f).Within(1e-3f));
                Transform eyes = cameraObject.transform;
                Assert.That(Vector3.Distance(rect.position, eyes.position), Is.EqualTo(0.8f).Within(1e-3f));
                Assert.That(Mathf.DeltaAngle(MenuYaw(rect, eyes), HeadYaw(eyes.rotation)), Is.EqualTo(0f).Within(0.5f));

                // One panel: in front of the player it fits within about 45° × 30° of view.
                float horizontal = 2f * Mathf.Atan(rect.sizeDelta.x * rect.lossyScale.x * 0.5f / 0.8f) * Mathf.Rad2Deg;
                float vertical = 2f * Mathf.Atan(rect.sizeDelta.y * rect.lossyScale.y * 0.5f / 0.8f) * Mathf.Rad2Deg;
                Assert.That(horizontal, Is.LessThan(45f));
                Assert.That(vertical, Is.LessThan(30f));

                Transform close = canvasObject.transform.Find("Floating Menu Panel/Close Button");
                Assert.That(close, Is.Not.Null);
                Component closeButton = close.GetComponent(buttonType);
                ((UnityEvent)buttonType.GetProperty("onClick").GetValue(closeButton)).Invoke();
                Assert.That(canvasObject.activeSelf, Is.False);
                Assert.That((bool)hudType.GetProperty("HudVisible").GetValue(hud), Is.False);
            }
            finally
            {
                presentation.SetValue(hud, authored);
                if (canvasObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(canvasObject);
                }
            }
        }

        [Test]
        public void TheCalendarPicksADayAndKeepsTheHour()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/test.unity");
            Type hudType = Type.GetType("LocalSkyTestHud, Assembly-CSharp");
            Type presentationType = Type.GetType("TestHudPresentation, Assembly-CSharp");
            Component hud = Camera.main.gameObject.GetComponent(hudType);
            FieldInfo presentation = hudType.GetField("presentation", Instance);
            object authored = presentation.GetValue(hud);
            presentation.SetValue(hud, Enum.Parse(presentationType, "MenuFlotante"));
            Type skyType = Type.GetType("Samaz.Observatory.Astronomy.LocalSkyController, Assembly-CSharp");
            Type textType = Type.GetType("UnityEngine.UI.Text, UnityEngine.UI");
            UnityEngine.Object sky = UnityEngine.Object.FindAnyObjectByType(skyType);
            Assert.That(sky, Is.Not.Null);
            Func<DateTime> skyTime = () => (DateTime)skyType.GetProperty("CurrentUtcTime").GetValue(sky);
            Func<Transform, string> textOf = t => (string)textType.GetProperty("text").GetValue(t.GetComponent(textType));

            GameObject canvasObject = null;
            try
            {
                skyType.GetMethod("SetBuiltInLocation").Invoke(sky, new object[] { BuiltInSkyLocation.MazatlanMexico });
                // 21:00 on 15 February 2026 in Mazatlán (UTC-7, no summer time).
                skyType.GetMethod("SetFixedUtcTime").Invoke(sky, new object[] { new DateTime(2026, 2, 16, 4, 0, 0, DateTimeKind.Utc) });
                hudType.GetMethod("EnsureReferences", Instance).Invoke(hud, null);
                hudType.GetMethod("BuildHud", Instance).Invoke(hud, null);
                canvasObject = GameObject.Find("Local Sky Test HUD");

                hudType.GetMethod("ToggleCalendar").Invoke(hud, null);
                Transform drawer = canvasObject.transform.Find("Date Drawer");
                Assert.That(drawer, Is.Not.Null);
                Assert.That(drawer.gameObject.activeSelf, Is.True);
                Assert.That(textOf(drawer.Find("Calendar Month/Label")), Is.EqualTo("Febrero de 2026"));
                // 1 February 2026 is a Sunday, so it is the first cell; February has 28 days.
                Assert.That(drawer.Find("Day 0").gameObject.activeSelf, Is.True);
                Assert.That(drawer.Find("Day 27").gameObject.activeSelf, Is.True);
                Assert.That(drawer.Find("Day 28").gameObject.activeSelf, Is.False);

                // The 20th (cell 19): the same 21:00, now on 20 February.
                hudType.GetMethod("ClockPickCalendarDay").Invoke(hud, new object[] { 19 });
                Assert.That(skyTime(), Is.EqualTo(new DateTime(2026, 2, 21, 4, 0, 0, DateTimeKind.Utc)));

                // A month on: March 2026 also starts on a Sunday and has 31 days.
                hudType.GetMethod("CalendarStep").Invoke(hud, new object[] { 1 });
                Assert.That(textOf(drawer.Find("Calendar Month/Label")), Is.EqualTo("Marzo de 2026"));
                Assert.That(drawer.Find("Day 30").gameObject.activeSelf, Is.True);
                Assert.That(drawer.Find("Day 31").gameObject.activeSelf, Is.False);

                // The month's name opens twenty years (2020-2039); two pages back, 1991.
                hudType.GetMethod("ToggleCalendarYears").Invoke(hud, null);
                Assert.That(drawer.Find("Day 0").gameObject.activeSelf, Is.False);
                Assert.That(textOf(drawer.Find("Calendar Month/Label")), Is.EqualTo("2020 – 2039"));
                hudType.GetMethod("CalendarArrow").Invoke(hud, new object[] { -1 });
                hudType.GetMethod("CalendarArrow").Invoke(hud, new object[] { -1 });
                Assert.That(textOf(drawer.Find("Year 11/Label")), Is.EqualTo("1991"));
                hudType.GetMethod("PickCalendarYear").Invoke(hud, new object[] { 11 });
                Assert.That(textOf(drawer.Find("Calendar Month/Label")), Is.EqualTo("Marzo de 1991"));
                // 1 March 1991 was a Friday: the week's first five cells stay empty.
                Assert.That(drawer.Find("Day 4").gameObject.activeSelf, Is.False);
                Assert.That(drawer.Find("Day 5").gameObject.activeSelf, Is.True);

                // Nothing before 1900: the sky is only exact from 1900 to 2100.
                hudType.GetMethod("CalendarStep").Invoke(hud, new object[] { -12 * 300 });
                Assert.That(textOf(drawer.Find("Calendar Month/Label")), Is.EqualTo("Enero de 1900"));
            }
            finally
            {
                presentation.SetValue(hud, authored);
                if (canvasObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(canvasObject);
                }
            }
        }

        private static void Run(Component menu, float seconds)
        {
            MethodInfo step = MenuType.GetMethod("Step");
            for (float elapsed = 0f; elapsed < seconds; elapsed += StepSeconds)
            {
                step.Invoke(menu, new object[] { StepSeconds });
            }
        }

        private static float MenuYaw(Transform menu, Transform head)
        {
            Vector3 offset = menu.position - head.position;
            return Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
        }

        private static bool ShouldRecenter(float menuYaw, float headYaw, float limit)
        {
            return (bool)MenuType.GetMethod("ShouldRecenter").Invoke(null, new object[] { menuYaw, headYaw, limit });
        }

        private static float HeadYaw(Quaternion rotation)
        {
            object[] arguments = { rotation, 0f };
            Assert.That((bool)MenuType.GetMethod("TryGetHeadYaw").Invoke(null, arguments), Is.True);
            return (float)arguments[1];
        }
    }
}
