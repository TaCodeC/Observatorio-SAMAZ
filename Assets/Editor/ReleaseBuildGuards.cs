using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// What must never reach a published APK, kept out by the build itself rather than by memory:
///
/// <list type="bullet">
/// <item>The synthetic placeholder voices (macOS voices, not distributable) live in
/// <c>Resources/Narration/Placeholder</c>, and everything under Resources ships. A final build
/// parks the folder outside Assets/Resources for the duration of the build and puts it back
/// afterwards; if the Editor stops mid-build, it is put back the next time scripts load.</item>
/// <item>The Meta XR Core SDK writes this computer's LAN address and an access token for its
/// DevAgent debugging bridge into <c>Resources/DevAgentSettings.asset</c> before every build
/// (<c>DevAgentBuildProcessor</c>). <see cref="DevAgentSecretsBuildProcessor"/> runs after it and
/// clears both, always in final builds and in development builds unless DevAgent is enabled.</item>
/// </list>
/// </summary>
[InitializeOnLoad]
public static class ReleaseBuildGuards
{
    public const string NarrationFolder = "Assets/Resources/Narration";
    public const string PlaceholderFolder = NarrationFolder + "/Placeholder";
    public const string ParkingFolderParent = "Assets/NarrationFueraDelApk";
    public const string ParkedPlaceholderFolder = ParkingFolderParent + "/Placeholder";
    public const string DevAgentSettingsPath = "Assets/Resources/DevAgentSettings.asset";

    private static readonly string[] RecordingExtensions = { ".wav", ".ogg", ".mp3", ".aif", ".aiff" };
    private static readonly string[] DevAgentSecretFields = { "serverAddress", "accessToken", "witClientAccessToken" };

    static ReleaseBuildGuards()
    {
        // A build interrupted between parking and restoring leaves the voices outside Resources.
        EditorApplication.delayCall += () =>
        {
            if (!BuildPipeline.isBuildingPlayer)
            {
                RestorePlaceholders();
            }
        };
    }

    /// <summary>
    /// Moves the placeholder voices out of Resources. <paramref name="silentClips"/> counts the
    /// placeholders that have no real recording, which the final build will play as silence.
    /// False when there is nothing to move.
    /// </summary>
    public static bool ParkPlaceholders(out int silentClips, out int totalClips)
    {
        silentClips = 0;
        totalClips = 0;
        if (!AssetDatabase.IsValidFolder(PlaceholderFolder))
        {
            return false;
        }

        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { PlaceholderFolder }))
        {
            string clipId = Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid));
            totalClips++;
            if (!HasRecording(clipId))
            {
                silentClips++;
            }
        }

        if (AssetDatabase.IsValidFolder(ParkedPlaceholderFolder))
        {
            throw new BuildFailedException($"Ya existe {ParkedPlaceholderFolder}. Regrésalo a {PlaceholderFolder} o bórralo antes de compilar.");
        }

        if (!AssetDatabase.IsValidFolder(ParkingFolderParent))
        {
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(ParkingFolderParent));
        }

        string error = AssetDatabase.MoveAsset(PlaceholderFolder, ParkedPlaceholderFolder);
        if (!string.IsNullOrEmpty(error))
        {
            throw new BuildFailedException("No se pudieron sacar las voces de prueba del APK: " + error);
        }

        return true;
    }

    /// <summary>Puts parked placeholder voices back where the Editor's narrator finds them.</summary>
    public static void RestorePlaceholders()
    {
        if (!AssetDatabase.IsValidFolder(ParkedPlaceholderFolder))
        {
            return;
        }

        if (AssetDatabase.IsValidFolder(PlaceholderFolder))
        {
            Debug.LogWarning($"Hay voces de prueba en {PlaceholderFolder} y en {ParkedPlaceholderFolder}; revisa cuál conservar.");
            return;
        }

        string error = AssetDatabase.MoveAsset(ParkedPlaceholderFolder, PlaceholderFolder);
        if (!string.IsNullOrEmpty(error))
        {
            Debug.LogError("No se pudieron regresar las voces de prueba: " + error);
            return;
        }

        if (AssetDatabase.FindAssets(string.Empty, new[] { ParkingFolderParent }).Length == 0)
        {
            AssetDatabase.DeleteAsset(ParkingFolderParent);
        }
    }

    /// <summary>True when a real recording named <paramref name="clipId"/> exists in Resources/Narration.</summary>
    public static bool HasRecording(string clipId)
    {
        foreach (string extension in RecordingExtensions)
        {
            if (File.Exists(Path.Combine(NarrationFolder, clipId + extension)))
            {
                return true;
            }
        }

        return false;
    }

    public static bool DevAgentEnabled()
    {
        UnityEngine.Object settings = AssetDatabase.LoadMainAssetAtPath(DevAgentSettingsPath);
        if (settings == null)
        {
            return false;
        }

        SerializedProperty enabled = new SerializedObject(settings).FindProperty("enabled");
        return enabled != null && enabled.propertyType == SerializedPropertyType.Boolean && enabled.boolValue;
    }

    /// <summary>
    /// Empties the DevAgent bridge's address and tokens on the loaded settings asset, the object
    /// the build writes into the APK. Returns how many fields held something.
    /// </summary>
    public static int ClearDevAgentSecrets()
    {
        UnityEngine.Object settings = AssetDatabase.LoadMainAssetAtPath(DevAgentSettingsPath);
        if (settings == null)
        {
            return 0;
        }

        SerializedObject serialized = new SerializedObject(settings);
        int cleared = 0;
        foreach (string field in DevAgentSecretFields)
        {
            SerializedProperty property = serialized.FindProperty(field);
            if (property != null && property.propertyType == SerializedPropertyType.String && !string.IsNullOrEmpty(property.stringValue))
            {
                property.stringValue = string.Empty;
                cleared++;
            }
        }

        if (cleared > 0)
        {
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        return cleared;
    }
}

/// <summary>Runs after Meta's DevAgentBuildProcessor (order 1) and removes what it injected.</summary>
internal sealed class DevAgentSecretsBuildProcessor : IPreprocessBuildWithReport
{
    public int callbackOrder => 100;

    public void OnPreprocessBuild(BuildReport report)
    {
        bool development = (report.summary.options & BuildOptions.Development) != 0;
        if (development && ReleaseBuildGuards.DevAgentEnabled())
        {
            return;
        }

        int cleared = ReleaseBuildGuards.ClearDevAgentSecrets();
        if (cleared > 0)
        {
            Debug.Log($"APK sin la dirección de red ni el token de DevAgent de Meta ({cleared} campos vaciados).");
        }
    }
}
