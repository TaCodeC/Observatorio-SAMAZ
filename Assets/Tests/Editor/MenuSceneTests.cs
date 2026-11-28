using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The title screen (Menu.unity) opens the build, stands under the observatory's own sky and
    /// loads the observatory; it carries no second Meta rig, which would overlap the observatory's
    /// during the asynchronous scene swap.
    /// </summary>
    public sealed class MenuSceneTests
    {
        private const string MenuPath = "Assets/Scenes/Menu.unity";

        [Test]
        public void MenuOpensTheBuildAndLoadsTheObservatory()
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            Assert.That(scenes.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(scenes[0].path, Is.EqualTo(MenuPath));
            Assert.That(scenes[0].enabled, Is.True);

            Scene menu = EditorSceneManager.OpenScene(MenuPath);
            Type controllerType = Type.GetType("MainMenuController, Assembly-CSharp");
            Component controller = UnityEngine.Object.FindAnyObjectByType(controllerType) as Component;
            Assert.That(controller, Is.Not.Null);
            string target = (string)controllerType.GetProperty("ObservatoryScene").GetValue(controller);
            Assert.That(scenes.Any(scene => scene.enabled && System.IO.Path.GetFileNameWithoutExtension(scene.path) == target), Is.True,
                $"La escena '{target}' no está activa en Build Settings.");

            Assert.That(Camera.main, Is.Not.Null);
            Assert.That(Camera.main.GetComponent<AudioListener>(), Is.Not.Null);
            Assert.That(UnityEngine.Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>(), Is.Not.Null);
            Assert.That(UnityEngine.Object.FindAnyObjectByType(Type.GetType("OVRCameraRig, Oculus.VR")), Is.Null);
            Assert.That(UnityEngine.Object.FindAnyObjectByType(Type.GetType("OVRManager, Oculus.VR")), Is.Null);

            GameObject sky = menu.GetRootGameObjects().FirstOrDefault(root => root.name == "Celestial Vault Prototype");
            Assert.That(sky, Is.Not.Null);
            string[] kept = sky.GetComponents<Component>().Select(component => component.GetType().Name).OrderBy(name => name).ToArray();
            Assert.That(kept, Is.EqualTo(new[] { "LocalSkyController", "SkyBackgroundRenderer", "StellarVaultRenderer", "Transform" }));
        }

        [Test]
        public void TheFadeShaderWorksInBothEyes()
        {
            Shader shader = Resources.Load<Shader>("Shaders/ScreenFadeURP");
            Assert.That(shader, Is.Not.Null);
            Assert.That(shader.isSupported, Is.True);
            string source = System.IO.File.ReadAllText("Assets/Resources/Shaders/ScreenFadeURP.shader");
            StringAssert.Contains("UNITY_VERTEX_OUTPUT_STEREO", source);
            StringAssert.Contains("UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO", source);
        }
    }
}
