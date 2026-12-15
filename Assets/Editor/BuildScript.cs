using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

/// <summary>
/// Meta Quest configuration and builds, from the menu (SAMAZ ▸ Quest) or the command line:
///
///   Unity -batchmode -projectPath . -buildTarget Android -executeMethod BuildScript.Build -quit
///   Unity -batchmode -projectPath . -buildTarget Android -executeMethod BuildScript.Build -development -quit
///
/// The APK is written to Builds/Quest/. Configuration is idempotent, so every build re-applies
/// it and a fresh clone needs no manual Project Settings work. The final (non-development) APK
/// leaves out the placeholder voices and Meta's DevAgent address and token (see ReleaseBuildGuards).
/// </summary>
public static class BuildScript
{
    private const string ApplicationId = "com.samaz.observatorio";
    private const string CompanyName = "SAMAZ";
    private const string OutputFolder = "Builds/Quest";
    private const string OpenXRLoaderTypeName = "UnityEngine.XR.OpenXR.OpenXRLoader";
    private const int MinimumApiLevel = 32; // Android 12L, the base of Quest 2 / Pro / 3 / 3S system software.
    private const int TargetApiLevel = 34;

    private static readonly string[] QuestFeatureIds =
    {
        "com.unity.openxr.feature.metaquest",
        "com.unity.openxr.feature.input.oculustouch",    // Quest 2 Touch
        "com.unity.openxr.feature.input.metaquestplus",  // Quest 3 / 3S Touch Plus
        "com.unity.openxr.feature.input.metaquestpro",
        "com.unity.openxr.feature.foveatedrendering",
        // Meta XR Core SDK: starts OVRPlugin on the OpenXR session, which OVRManager,
        // OVRCameraRig (head and controller anchors) and the controller models need.
        "com.meta.openxr.feature.metaxr"
    };

    // Importing the Meta XR Core SDK turns on its "Meta XR" feature group with defaults. Off here:
    // Meta's variants of features Unity already provides (fixed foveation stays with Unity's
    // feature, since two foveation paths would fight over the swapchain; eye-tracked foveation
    // would add the eye-tracking permission; Unity's Application SpaceWarp is the recommended
    // one) and the hand-tracking data source, which fails OpenXR validation without the XR
    // Hands subsystem and is useless with controllers only (OculusProjectConfig).
    private static readonly string[] DisabledFeatureIds =
    {
        "com.meta.openxr.feature.foveation",
        "com.meta.openxr.feature.eyetrackedfoveation",
        "com.meta.openxr.feature.spacewarp",
        "com.meta.openxr.feature.handtrackingdatasource",
        // Meta's subsampled layout belongs to Meta's foveation, which stays off; it turned on by
        // itself with the controller profiles' loss on 2026-12-01 (see EnsureQuestFeatures).
        "com.meta.openxr.feature.subsampledLayout"
    };

    [MenuItem("SAMAZ/Quest/Configurar proyecto para Meta Quest")]
    public static void ConfigureQuest()
    {
        ConfigurePlayer();
        ConfigureXr();
        QuestRendererGuard.RestoreRegularPostProcessing();
        MetaQuestSceneSetup.ConfigureProjectConfig();
        AssetDatabase.SaveAssets();
        Debug.Log("Proyecto configurado para Meta Quest (Android, Vulkan, ARM64, OpenXR + Meta XR Core SDK).");
    }

    [MenuItem("SAMAZ/Quest/Compilar APK de desarrollo")]
    public static void BuildDevelopmentFromMenu()
    {
        BuildApk(true);
    }

    [MenuItem("SAMAZ/Quest/Compilar APK final")]
    public static void BuildReleaseFromMenu()
    {
        BuildApk(false);
    }

    /// <summary>Command-line entry point (see the class summary).</summary>
    public static void Build()
    {
        bool development = Environment.GetCommandLineArgs().Contains("-development");
        bool succeeded = BuildApk(development);
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(succeeded ? 0 : 1);
        }
    }

    private static bool BuildApk(bool development)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
        {
            Debug.LogError("Falta el módulo Android Build Support de esta versión de Unity (Unity Hub ▸ Installs ▸ Add modules).");
            return false;
        }

        ConfigureQuest();

        // The title screen opens the app whenever it exists (see MenuSceneBuilder).
        if (File.Exists(MenuSceneBuilder.MenuScenePath)
            && (EditorBuildSettings.scenes.Length == 0 || EditorBuildSettings.scenes[0].path != MenuSceneBuilder.MenuScenePath))
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MenuSceneBuilder.MenuScenePath, true) }
                .Concat(EditorBuildSettings.scenes.Where(scene => scene.path != MenuSceneBuilder.MenuScenePath))
                .ToArray();
        }

        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        if (scenes.Length == 0)
        {
            Debug.LogError("No hay escenas activas en Build Settings.");
            return false;
        }

        if (scenes.Contains(MetaQuestSceneSetup.TestScenePath) && !SceneHasMetaRig(MetaQuestSceneSetup.TestScenePath))
        {
            // Without the rig the build still runs (VrRigController tracks the head itself), but
            // without Meta's controller models.
            Debug.LogWarning("La escena TEST no tiene OVRCameraRig. Usa SAMAZ ▸ Quest ▸ Colocar rig de Meta en la escena abierta.");
        }

        Directory.CreateDirectory(OutputFolder);
        string fileName = development ? "ObservatorioSAMAZ-dev.apk" : "ObservatorioSAMAZ.apk";
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Path.Combine(OutputFolder, fileName),
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            // A development build keeps the profiler and readable logcat stack traces.
            options = development ? BuildOptions.Development | BuildOptions.CompressWithLz4 : BuildOptions.CompressWithLz4HC
        };

        // A final APK never carries the synthetic placeholder voices (ReleaseBuildGuards).
        bool parkedPlaceholders = false;
        if (!development)
        {
            parkedPlaceholders = ReleaseBuildGuards.ParkPlaceholders(out int silentClips, out int totalClips);
            if (parkedPlaceholders && silentClips > 0)
            {
                Debug.LogWarning($"APK final sin voces de prueba: {silentClips} de {totalClips} narraciones no tienen grabación real en {ReleaseBuildGuards.NarrationFolder} y quedarán mudas.");
            }
        }

        BuildReport report;
        try
        {
            report = BuildPipeline.BuildPlayer(options);
        }
        finally
        {
            if (parkedPlaceholders)
            {
                ReleaseBuildGuards.RestorePlaceholders();
            }
        }

        BuildSummary summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"La compilación para Quest falló: {summary.result}, {summary.totalErrors} errores.");
            return false;
        }

        Debug.Log($"APK listo: {summary.outputPath} ({summary.totalSize / (1024f * 1024f):0.0} MB). Instalar con: adb install -r \"{summary.outputPath}\"");
        return true;
    }

    private static void ConfigurePlayer()
    {
        NamedBuildTarget android = NamedBuildTarget.Android;

        if (PlayerSettings.companyName == "DefaultCompany")
        {
            PlayerSettings.companyName = CompanyName;
        }

        // The project still carried the URP template's identifier; a custom one is left alone.
        if (PlayerSettings.GetApplicationIdentifier(android).Contains("unity.template"))
        {
            PlayerSettings.SetApplicationIdentifier(android, ApplicationId);
        }

        PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)MinimumApiLevel;
        PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)TargetApiLevel;

        // Quest's GPU driver is Vulkan-first, and foveated rendering needs it.
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        PlayerSettings.colorSpace = ColorSpace.Linear;

        // Feeds the in-headset performance read-out (VrPerformanceHud) with GPU frame times.
        PlayerSettings.enableFrameTimingStats = true;
    }

    private static void ConfigureXr()
    {
        const BuildTargetGroup Group = BuildTargetGroup.Android;

        XRGeneralSettingsPerBuildTarget perTarget = GetOrCreateXrSettings();
        if (!perTarget.HasSettingsForBuildTarget(Group))
        {
            perTarget.CreateDefaultSettingsForBuildTarget(Group);
        }

        if (!perTarget.HasManagerSettingsForBuildTarget(Group))
        {
            perTarget.CreateDefaultManagerSettingsForBuildTarget(Group);
        }

        XRGeneralSettings general = perTarget.SettingsForBuildTarget(Group);
        general.InitManagerOnStart = true;
        XRManagerSettings manager = general.Manager;
        if (!XRPackageMetadataStore.IsLoaderAssigned(OpenXRLoaderTypeName, Group)
            && !XRPackageMetadataStore.AssignLoader(manager, OpenXRLoaderTypeName, Group))
        {
            throw new InvalidOperationException("No se pudo asignar el cargador de OpenXR para Android.");
        }

        EditorUtility.SetDirty(general);
        EditorUtility.SetDirty(manager);
        EditorUtility.SetDirty(perTarget);

        FeatureHelpers.RefreshFeatures(Group);
        OpenXRSettings openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(Group);
        if (openXr == null)
        {
            throw new InvalidOperationException("OpenXR no tiene ajustes para Android.");
        }

        // One set of draw calls for both eyes (multiview on Quest).
        openXr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
        // Nothing in the scene needs depth-based reprojection, and submitting depth costs GPU time.
        openXr.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.None;
        EditorUtility.SetDirty(openXr);
        EnsureQuestFeatures();
    }

    /// <summary>
    /// Turns on the OpenXR features a Quest build needs (<see cref="QuestFeatureIds"/>) and off the
    /// ones that clash (<see cref="DisabledFeatureIds"/>); returns what it changed (+id / -id).
    /// Unity 6's Build Profiles rewrite the Android OpenXR settings when a profile is set up: on
    /// 2026-12-01 the "Meta Quest" profile left Meta Quest Support and the Touch, Touch Plus and
    /// Touch Pro controller profiles off, and builds that skipped ConfigureQuest (the Build
    /// Profiles window) had no controller input at all in the headset. QuestFeatureBuildGuard
    /// runs this before every Android build.
    /// </summary>
    public static List<string> EnsureQuestFeatures()
    {
        const BuildTargetGroup Group = BuildTargetGroup.Android;
        List<string> changed = new List<string>();
        FeatureHelpers.RefreshFeatures(Group);
        foreach (string featureId in QuestFeatureIds)
        {
            OpenXRFeature feature = FeatureHelpers.GetFeatureWithIdForBuildTarget(Group, featureId);
            if (feature == null)
            {
                Debug.LogWarning($"OpenXR no ofrece la característica {featureId} para Android en esta versión.");
                continue;
            }

            if (!feature.enabled)
            {
                feature.enabled = true;
                changed.Add("+" + featureId);
            }

            if (feature is FoveatedRenderingFeature)
            {
                // Fixed foveation only: the eye-tracked variant adds the EYE_TRACKING permission
                // to the manifest, and the app collects no user data.
                SerializedObject serialized = new SerializedObject(feature);
                SerializedProperty eyeTracking = serialized.FindProperty("useEyeTracking");
                if (eyeTracking != null)
                {
                    eyeTracking.boolValue = false;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            EditorUtility.SetDirty(feature);
        }

        foreach (string featureId in DisabledFeatureIds)
        {
            OpenXRFeature feature = FeatureHelpers.GetFeatureWithIdForBuildTarget(Group, featureId);
            if (feature != null && feature.enabled)
            {
                feature.enabled = false;
                EditorUtility.SetDirty(feature);
                changed.Add("-" + featureId);
            }
        }

        return changed;
    }

    private static bool SceneHasMetaRig(string scenePath)
    {
        // Checked in the file, so the open scene and its unsaved changes are left alone.
        string fullPath = Path.Combine(Directory.GetCurrentDirectory(), scenePath);
        MonoScript rigScript = FindMonoScript(typeof(OVRCameraRig));
        if (!File.Exists(fullPath) || rigScript == null)
        {
            return false;
        }

        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(rigScript));
        return File.ReadAllText(fullPath).Contains("guid: " + guid);
    }

    private static MonoScript FindMonoScript(Type type)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:MonoScript " + type.Name))
        {
            MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
            if (script != null && script.GetClass() == type)
            {
                return script;
            }
        }

        return null;
    }

    private static XRGeneralSettingsPerBuildTarget GetOrCreateXrSettings()
    {
        // The asset lives in Assets/XR and is registered as an Editor config object; XR
        // Management only exposes the creator internally.
        MethodInfo getOrCreate = typeof(XRGeneralSettingsPerBuildTarget).GetMethod(
            "GetOrCreate",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        XRGeneralSettingsPerBuildTarget settings = getOrCreate != null
            ? getOrCreate.Invoke(null, null) as XRGeneralSettingsPerBuildTarget
            : null;
        if (settings == null)
        {
            throw new InvalidOperationException("No se pudo crear Assets/XR/XRGeneralSettingsPerBuildTarget.asset.");
        }

        return settings;
    }
}

/// <summary>
/// Before every Android build, from any window or script: the OpenXR features a Quest build
/// needs are on (<see cref="BuildScript.EnsureQuestFeatures"/>). Runs before OpenXR's own build
/// steps read them.
/// </summary>
internal sealed class QuestFeatureBuildGuard : IPreprocessBuildWithReport
{
    public int callbackOrder => -1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.Android)
        {
            return;
        }

        List<string> changed = BuildScript.EnsureQuestFeatures();
        if (changed.Count > 0)
        {
            AssetDatabase.SaveAssets();
            Debug.LogWarning("Características de OpenXR para Quest corregidas antes de compilar (otro proceso, como Build Profiles, las había cambiado): " + string.Join(", ", changed));
        }
    }
}
