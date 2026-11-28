using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The Editor's 2D preview of the headset: each panel lands flat inside its own region of the
    /// view, whatever the camera's field of view or aspect, and the regions never overlap.
    /// </summary>
    public sealed class VrDesktopPreviewTests
    {
        private static Type PreviewType => Type.GetType("VrDesktopPreview, Assembly-CSharp");
        private static Type SlotType => Type.GetType("VrPanelSlot, Assembly-CSharp");

        private static Rect Region(string slot, out Vector2 alignment)
        {
            object[] arguments = { Enum.Parse(SlotType, slot), null };
            Rect region = (Rect)PreviewType.GetMethod("RegionFor").Invoke(null, arguments);
            alignment = (Vector2)arguments[1];
            return region;
        }

        [Test]
        public void ObservatoryRegionsDoNotOverlap()
        {
            string[] slots = { "Menu", "StarCard", "ConstellationCard", "HandStatus" };
            for (int a = 0; a < slots.Length; a++)
            {
                Rect first = Region(slots[a], out _);
                Assert.That(first.xMin >= 0f && first.yMin >= 0f && first.xMax <= 1f && first.yMax <= 1f, Is.True, slots[a]);
                for (int b = a + 1; b < slots.Length; b++)
                {
                    Assert.That(first.Overlaps(Region(slots[b], out _)), Is.False, $"{slots[a]} y {slots[b]}");
                }
            }
        }

        [TestCase("Menu", 60f, 16f / 9f)]
        [TestCase("StarCard", 60f, 16f / 9f)]
        [TestCase("ConstellationCard", 75f, 4f / 3f)]
        [TestCase("HandStatus", 45f, 21f / 9f)]
        public void APanelFillsItsRegionFlatOnTheScreen(string slot, float fieldOfView, float aspect)
        {
            GameObject cameraObject = new GameObject("Preview Camera", typeof(Camera));
            GameObject canvasObject = new GameObject("Panel", typeof(RectTransform), typeof(Canvas));
            try
            {
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.fieldOfView = fieldOfView;
                camera.aspect = aspect;
                cameraObject.transform.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(-20f, 35f, 0f));
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

                // A card off-centre inside a larger canvas, like the star card.
                RectTransform root = (RectTransform)canvasObject.transform;
                root.sizeDelta = new Vector2(640f, 600f);
                RectTransform card = new GameObject("Card", typeof(RectTransform)).GetComponent<RectTransform>();
                card.SetParent(root, false);
                card.sizeDelta = new Vector2(640f, 300f);
                card.anchoredPosition = new Vector2(0f, 90f);

                PreviewType.GetMethod("Place", BindingFlags.Public | BindingFlags.Static, null,
                        new[] { typeof(Camera), typeof(RectTransform), typeof(RectTransform), SlotType }, null)
                    .Invoke(null, new object[] { camera, root, card, Enum.Parse(SlotType, slot) });

                Rect region = Region(slot, out Vector2 alignment);
                Vector3[] corners = new Vector3[4];
                card.GetWorldCorners(corners);
                Vector2 min = Vector2.one * float.MaxValue;
                Vector2 max = Vector2.one * float.MinValue;
                foreach (Vector3 corner in corners)
                {
                    Vector3 viewport = camera.WorldToViewportPoint(corner);
                    Assert.That(viewport.z, Is.EqualTo(1f).Within(1e-3f), "a un metro, paralelo a la pantalla");
                    min = Vector2.Min(min, viewport);
                    max = Vector2.Max(max, viewport);
                }

                const float Tolerance = 1e-3f;
                Assert.That(min.x, Is.GreaterThanOrEqualTo(region.xMin - Tolerance));
                Assert.That(min.y, Is.GreaterThanOrEqualTo(region.yMin - Tolerance));
                Assert.That(max.x, Is.LessThanOrEqualTo(region.xMax + Tolerance));
                Assert.That(max.y, Is.LessThanOrEqualTo(region.yMax + Tolerance));
                // It touches the region's edges on the side it is aligned to and fills one dimension.
                bool fillsWidth = Mathf.Abs(max.x - min.x - region.width) < Tolerance;
                bool fillsHeight = Mathf.Abs(max.y - min.y - region.height) < Tolerance;
                Assert.That(fillsWidth || fillsHeight, Is.True);
                Vector2 cardAnchor = Vector2.Lerp(min, max, 0f) + Vector2.Scale(max - min, alignment);
                Vector2 regionAnchor = region.position + Vector2.Scale(region.size, alignment);
                Assert.That(Vector2.Distance(cardAnchor, regionAnchor), Is.LessThan(Tolerance));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
