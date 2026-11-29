using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// SAMAZ ▸ Escenas ▸ Generar paneles editables: the panels end up in the scene, their buttons
    /// call their actions through On Click entries that are saved and shown in the Inspector, and
    /// everything they draw with (shapes, icons, the starry material) is a saved asset.
    /// </summary>
    public sealed class SceneUiBakerTests
    {
        private static Type BakerType => Type.GetType("SceneUiBaker, Assembly-CSharp-Editor");

        [Test]
        public void ThePanelsAreGeneratedIntoTheSceneAndCanBeEdited()
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/test.unity");
            Assert.That(BakerType, Is.Not.Null);
            int panels = (int)BakerType.GetMethod("Bake").Invoke(null, new object[] { scene });
            Assert.That(panels, Is.EqualTo(4), "menú, tarjeta de estrella, tarjeta de constelación y tarjeta de logro");

            GameObject group = scene.GetRootGameObjects().Single(root => root.name == "Paneles editables");
            string[] expected = { "Local Sky Test HUD", "Star Gaze HUD", "Constellation Info Panel", "Mission Completion Card" };
            foreach (string name in expected)
            {
                Assert.That(group.transform.Find(name), Is.Not.Null, name);
            }

            Button[] buttons = group.GetComponentsInChildren<Button>(true);
            Assert.That(buttons.Length, Is.GreaterThan(30));
            foreach (Button button in buttons)
            {
                Assert.That(button.onClick.GetPersistentEventCount(), Is.EqualTo(1), $"{button.name}: su acción se ve y se edita en On Click");
                UnityEngine.Object target = button.onClick.GetPersistentTarget(0);
                Assert.That(target, Is.Not.Null, button.name);
                Assert.That(target.GetType().GetMethod(button.onClick.GetPersistentMethodName(0)), Is.Not.Null,
                    $"{button.name}: {button.onClick.GetPersistentMethodName(0)} existe y es público");
            }

            foreach (Image image in group.GetComponentsInChildren<Image>(true))
            {
                if (image.sprite != null)
                {
                    Assert.That(AssetDatabase.Contains(image.sprite), Is.True, $"{image.name}: su forma es un asset guardado");
                }

                if (image.material != null && image.material != image.defaultMaterial)
                {
                    Assert.That(AssetDatabase.Contains(image.material), Is.True, $"{image.name}: su material es un asset guardado");
                }
            }

            // A second run keeps what is already there.
            Assert.That((int)BakerType.GetMethod("Bake").Invoke(null, new object[] { scene }), Is.EqualTo(0));
        }
    }
}
