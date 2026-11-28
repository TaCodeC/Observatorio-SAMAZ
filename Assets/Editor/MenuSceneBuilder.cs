using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Assets/Scenes/Menu.unity, the title screen, and makes it the first scene of the build:
///
///   Main Camera (+ AudioListener)            at the observatory's eye height
///   Celestial Vault Prototype                the observatory's own sky, copied from the TEST scene
///                                            with only LocalSkyController, StellarVaultRenderer and
///                                            SkyBackgroundRenderer (no lines, art, labels or Sun)
///   Global Volume, EventSystem               copied from the TEST scene
///   Menú principal                           MainMenuController (builds its panel at runtime)
///
/// The camera is a plain one: in the headset VrRigController builds its own origin. A second
/// Meta OVRCameraRig would overlap the observatory's one during the asynchronous scene swap.
/// Running it again rebuilds the scene from the current TEST scene.
/// </summary>
public static class MenuSceneBuilder
{
    public const string MenuScenePath = "Assets/Scenes/Menu.unity";
    private const string SkyObjectName = "Celestial Vault Prototype";

    private static readonly Type[] KeptSkyComponents =
    {
        typeof(Transform),
        typeof(Samaz.Observatory.Astronomy.LocalSkyController),
        typeof(StellarVaultRenderer),
        typeof(SkyBackgroundRenderer)
    };

    [MenuItem("SAMAZ/Escenas/Crear escena Menú")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        if (Build())
        {
            Debug.Log($"Escena {MenuScenePath} lista y primera en Build Settings.");
        }
    }

    /// <summary><c>Unity -batchmode -projectPath . -executeMethod MenuSceneBuilder.BuildBatch -quit</c></summary>
    public static void BuildBatch()
    {
        bool built = false;
        try
        {
            built = Build();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }

        if (Application.isBatchMode)
        {
            EditorApplication.Exit(built ? 0 : 1);
        }
    }

    private static bool Build()
    {
        Scene menu = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Scene observatory = EditorSceneManager.OpenScene(MetaQuestSceneSetup.TestScenePath, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(menu);

        GameObject sky = CopyRoot(observatory, menu, SkyObjectName);
        CopyRoot(observatory, menu, "Global Volume");
        CopyRoot(observatory, menu, "EventSystem");
        if (sky == null)
        {
            Debug.LogError($"La escena TEST no tiene '{SkyObjectName}'.");
            EditorSceneManager.CloseScene(observatory, true);
            return false;
        }

        StripSky(sky);
        foreach (GameObject root in menu.GetRootGameObjects())
        {
            ClearCrossSceneReferences(root, menu);
        }

        EditorSceneManager.CloseScene(observatory, true);

        GameObject cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cameraObject.tag = "MainCamera";
        cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
        Camera camera = cameraObject.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 1000f;
        camera.allowHDR = true;
        UniversalAdditionalCameraData cameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        cameraData.renderPostProcessing = true;

        GameObject menuObject = new GameObject("Menú principal");
        MainMenuController controller = menuObject.AddComponent<MainMenuController>();
        SerializedObject serialized = new SerializedObject(controller);
        serialized.FindProperty("menuCamera").objectReferenceValue = camera;
        serialized.FindProperty("observatoryScene").stringValue = System.IO.Path.GetFileNameWithoutExtension(MetaQuestSceneSetup.TestScenePath);
        serialized.ApplyModifiedPropertiesWithoutUndo();

        if (!EditorSceneManager.SaveScene(menu, MenuScenePath))
        {
            return false;
        }

        PutMenuFirstInBuild();
        AssetDatabase.SaveAssets();
        return true;
    }

    private static GameObject CopyRoot(Scene from, Scene to, string name)
    {
        GameObject original = from.GetRootGameObjects().FirstOrDefault(root => root.name == name);
        if (original == null)
        {
            return null;
        }

        GameObject copy = UnityEngine.Object.Instantiate(original);
        copy.name = original.name;
        SceneManager.MoveGameObjectToScene(copy, to);
        return copy;
    }

    /// <summary>Only the sky itself: no figures, art, culture labels or Sun in the title screen.</summary>
    private static void StripSky(GameObject sky)
    {
        // Several passes, in case one component requires another that goes too.
        for (int pass = 0; pass < 4; pass++)
        {
            foreach (Component component in sky.GetComponents<Component>().Reverse())
            {
                if (component != null && !KeptSkyComponents.Contains(component.GetType()))
                {
                    UnityEngine.Object.DestroyImmediate(component);
                }
            }
        }
    }

    /// <summary>References to objects of the TEST scene cannot be saved in another scene.</summary>
    private static void ClearCrossSceneReferences(GameObject root, Scene scene)
    {
        foreach (Component component in root.GetComponentsInChildren<Component>(true))
        {
            if (component == null)
            {
                continue;
            }

            SerializedObject serialized = new SerializedObject(component);
            SerializedProperty property = serialized.GetIterator();
            bool changed = false;
            while (property.Next(true))
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference || property.objectReferenceValue == null)
                {
                    continue;
                }

                UnityEngine.Object value = property.objectReferenceValue;
                Scene owner = value is GameObject gameObject ? gameObject.scene : value is Component other ? other.gameObject.scene : default;
                if (owner.IsValid() && owner != scene)
                {
                    property.objectReferenceValue = null;
                    changed = true;
                }
            }

            if (changed)
            {
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    private static void PutMenuFirstInBuild()
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes
            .Where(scene => scene.path != MenuScenePath)
            .ToList();
        if (!scenes.Any(scene => scene.path == MetaQuestSceneSetup.TestScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(MetaQuestSceneSetup.TestScenePath, true));
        }

        scenes.Insert(0, new EditorBuildSettingsScene(MenuScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
