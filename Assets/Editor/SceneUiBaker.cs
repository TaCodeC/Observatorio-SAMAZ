using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// SAMAZ ▸ Escenas ▸ Generar paneles editables: builds the panels the scripts used to create at
/// runtime (the floating menu, the star and constellation cards, the mission's success card, the
/// title screen) into the scene, under "Paneles editables", in their headset form. Their buttons
/// call their actions through persistent On Click entries, so texts, colours, sizes, positions and
/// what each button does can be edited in the Inspector. At runtime every component uses the panel
/// it finds in the scene and only builds one when there is none. Panels already in the scene are
/// left alone: delete one and run the command again to get a fresh copy.
///
/// The rounded shapes, icons and the starry material the panels use are saved first as assets in
/// Assets/Resources/UI/Generado, because objects drawn in memory are not saved with a scene.
/// </summary>
public static class SceneUiBaker
{
    public const string GroupName = "Paneles editables";
    private const string AssetFolder = "Assets/Resources/UI/Generado";
    private const string GalaxyShaderPath = "Shaders/UiGalaxyPanel";
    private const string PaperShaderPath = "Shaders/UiPaper";

    [MenuItem("SAMAZ/Escenas/Generar paneles editables (Menú y TEST)", false, 30)]
    public static void BakeMenuAndTest()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        string previous = SceneManager.GetActiveScene().path;
        int panels = 0;
        foreach (string path in new[] { "Assets/Scenes/Menu.unity", "Assets/Scenes/test.unity" })
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            panels += Bake(scene);
            EditorSceneManager.SaveScene(scene);
        }

        if (!string.IsNullOrEmpty(previous))
        {
            EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        Debug.Log($"Paneles editables: {panels} generados en Menu y TEST, dentro de «{GroupName}».");
    }

    [MenuItem("SAMAZ/Escenas/Generar paneles editables en la escena abierta", false, 31)]
    public static void BakeOpenScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        int panels = Bake(scene);
        Debug.Log(panels > 0
            ? $"Paneles editables: {panels} generados dentro de «{GroupName}». Guarda la escena para conservarlos."
            : "No había paneles nuevos que generar (los que ya están en la escena se respetan).");
    }

    /// <summary>Generates the missing panels of <paramref name="scene"/>; returns how many.</summary>
    public static int Bake(Scene scene)
    {
        EnsureAssets();
        int panels = 0;
        VrRuntime.BakingPanels = true;
        UiBinding.Persistent = true;
        try
        {
            Transform group = FindOrCreateGroup(scene);
            foreach (MainMenuController menu in Components<MainMenuController>(scene))
            {
                panels += Record(menu, menu.BakeIntoScene(group));
            }

            foreach (LocalSkyTestHud hud in Components<LocalSkyTestHud>(scene))
            {
                panels += Record(hud, hud.BakeIntoScene(group));
            }

            foreach (StarGazeInfoPanel card in Components<StarGazeInfoPanel>(scene))
            {
                panels += Record(card, card.BakeIntoScene(group));
            }

            foreach (ConstellationInfoPanel card in Components<ConstellationInfoPanel>(scene))
            {
                panels += Record(card, card.BakeIntoScene(group));
            }

            foreach (CelestialMissionController missions in Components<CelestialMissionController>(scene))
            {
                MissionCompletionCard card = missions.GetComponent<MissionCompletionCard>();
                if (card == null)
                {
                    card = Undo.AddComponent<MissionCompletionCard>(missions.gameObject);
                }

                panels += Record(card, card.BakeIntoScene(group));
            }

            if (group.childCount == 0)
            {
                Object.DestroyImmediate(group.gameObject);
            }
        }
        finally
        {
            VrRuntime.BakingPanels = false;
            UiBinding.Persistent = false;
        }

        if (panels > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
        }

        return panels;
    }

    private static int Record(Component owner, GameObject panel)
    {
        if (panel == null)
        {
            return 0;
        }

        Undo.RegisterCreatedObjectUndo(panel, "Generar paneles editables");
        EditorUtility.SetDirty(owner);
        return 1;
    }

    private static List<T> Components<T>(Scene scene) where T : Component
    {
        List<T> found = new List<T>();
        foreach (T component in Object.FindObjectsByType<T>(FindObjectsInactive.Include))
        {
            if (component.gameObject.scene == scene)
            {
                found.Add(component);
            }
        }

        return found;
    }

    private static Transform FindOrCreateGroup(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == GroupName)
            {
                return root.transform;
            }
        }

        GameObject group = new GameObject(GroupName);
        SceneManager.MoveGameObjectToScene(group, scene);
        Undo.RegisterCreatedObjectUndo(group, "Generar paneles editables");
        return group.transform;
    }

    // ───────────────────────────── Shared assets ─────────────────────────────

    /// <summary>Saves the panels' shapes, icons and starry material as assets, once.</summary>
    [MenuItem("SAMAZ/Escenas/Guardar formas e íconos de los paneles", false, 32)]
    public static void EnsureAssets()
    {
        Directory.CreateDirectory(AssetFolder);
        bool created = false;
        foreach ((string name, Texture2D texture, Vector4 border) in UiTheme.DrawAllShapes())
        {
            string path = $"{AssetFolder}/{name}.png";
            if (File.Exists(path))
            {
                continue;
            }

            File.WriteAllBytes(path, texture.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100f;
            importer.spriteBorder = border;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.sRGBTexture = true;
            importer.SaveAndReimport();
            created = true;
        }

        foreach ((string materialName, string shaderPath) in new[] { ("UiGalaxyPanel", GalaxyShaderPath), ("UiPaper", PaperShaderPath) })
        {
            string materialPath = $"{AssetFolder}/{materialName}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(materialPath) == null)
            {
                Shader shader = Resources.Load<Shader>(shaderPath);
                if (shader != null)
                {
                    AssetDatabase.CreateAsset(new Material(shader) { name = materialName }, materialPath);
                    created = true;
                }
            }
        }

        if (created)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        // From now on the panels use the saved assets, also the ones built at runtime.
        UiTheme.ResetCaches();
    }
}
