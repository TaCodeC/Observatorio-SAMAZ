using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The headset's information cards live in the room (VrWorldPanel): low beside the floating
    /// menu, still while the player looks at the sky, back beside the player only past 120° of
    /// turn; and looking at a card beside the menu is not looking at the menu.
    /// </summary>
    public sealed class VrWorldPanelTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const float StepSeconds = 0.1f;

        private static Type PanelType => Type.GetType("VrWorldPanel, Assembly-CSharp");
        private static Type MenuType => Type.GetType("VrFloatingMenu, Assembly-CSharp");

        [Test]
        public void CardStaysLowInTheRoomWhileThePlayerLooksAtTheSky()
        {
            GameObject head = new GameObject("Test Head");
            GameObject card = new GameObject("Test Card");
            try
            {
                head.transform.position = new Vector3(0f, 1.3f, 0f);
                Component panel = card.AddComponent(PanelType);
                PanelType.GetMethod("Initialize").Invoke(panel, new object[] { head.transform, 32f, -28f, 0.95f });
                Run(panel, StepSeconds);

                Vector3 home = card.transform.position;
                Vector3 offset = home - head.transform.position;
                Assert.That(offset.magnitude, Is.EqualTo(0.95f).Within(1e-3f));
                Assert.That(Mathf.Asin(offset.y / offset.magnitude) * Mathf.Rad2Deg, Is.EqualTo(-28f).Within(0.5f), "below the eyes");
                Assert.That(Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, Is.EqualTo(32f).Within(0.5f), "right of the heading");

                // Looking up at the sky, or to the side, leaves it where it is: the beam aimed at
                // the stars never runs into it.
                foreach (Vector3 look in new[] { new Vector3(-80f, 0f, 0f), new Vector3(-30f, 60f, 0f), new Vector3(10f, -100f, 0f) })
                {
                    head.transform.rotation = Quaternion.Euler(look);
                    Run(panel, 2f);
                    Assert.That(Vector3.Distance(card.transform.position, home), Is.LessThan(1e-5f), $"looking at {look}");
                }

                // Past 120° it comes back beside the player, at the same place relative to them.
                head.transform.rotation = Quaternion.Euler(0f, 150f, 0f);
                Run(panel, 3f);
                Vector3 back = card.transform.position - head.transform.position;
                Assert.That(Mathf.DeltaAngle(Mathf.Atan2(back.x, back.z) * Mathf.Rad2Deg, 182f), Is.EqualTo(0f).Within(1.5f));
                Assert.That(back.y, Is.LessThan(0f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(card);
                UnityEngine.Object.DestroyImmediate(head);
            }
        }

        [Test]
        public void LookingAtACardBesideTheMenuIsNotLookingAtTheMenu()
        {
            GameObject head = new GameObject("Test Head", typeof(Camera));
            GameObject canvasObject = new GameObject("Test Menu", typeof(Canvas));
            Component menu = null;
            try
            {
                head.transform.position = new Vector3(0f, 1.3f, 0f);
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvasObject.transform).sizeDelta = new Vector2(1000f, 600f);
                menu = canvasObject.AddComponent(MenuType);
                // The observatory menu's width (LocalSkyTestHud.menuWidthMeters).
                MenuType.GetMethod("Initialize", new[] { typeof(Camera), typeof(float) }).Invoke(menu, new object[] { head.GetComponent<Camera>(), 0.62f });
                MenuType.GetMethod("OnEnable", Instance).Invoke(menu, null);
                MethodInfo step = MenuType.GetMethod("Step");
                for (float elapsed = 0f; elapsed < 1f; elapsed += StepSeconds)
                {
                    step.Invoke(menu, new object[] { StepSeconds });
                }

                // Straight at the menu: looked at.
                head.transform.rotation = Quaternion.LookRotation(canvasObject.transform.position - head.transform.position);
                Assert.That(IsAnyLookedAt(head.transform), Is.True);

                // At either card (32° to the side, 28° below the eyes): not the menu.
                foreach (float yaw in new[] { 32f, -32f })
                {
                    head.transform.rotation = Quaternion.Euler(28f, yaw, 0f);
                    Assert.That(IsAnyLookedAt(head.transform), Is.False, $"card at {yaw}°");
                }

                // Up at the sky: not the menu either.
                head.transform.rotation = Quaternion.Euler(-60f, 0f, 0f);
                Assert.That(IsAnyLookedAt(head.transform), Is.False);
            }
            finally
            {
                if (menu != null)
                {
                    MenuType.GetMethod("OnDisable", Instance).Invoke(menu, null);
                }

                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(head);
            }
        }

        private static bool IsAnyLookedAt(Transform head)
        {
            return (bool)MenuType.GetMethod("IsAnyLookedAt").Invoke(null, new object[] { head, 6f });
        }

        private static void Run(Component panel, float seconds)
        {
            MethodInfo step = PanelType.GetMethod("Step");
            for (float elapsed = 0f; elapsed < seconds; elapsed += StepSeconds)
            {
                step.Invoke(panel, new object[] { StepSeconds });
            }
        }
    }
}
