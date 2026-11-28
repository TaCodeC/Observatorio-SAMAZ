using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Puts the Meta XR Core SDK rig into a scene without breaking the desktop prototype:
///
///   OVRCameraRig (+ OVRManager)       ← where the desktop eyes were
///     TrackingSpace
///       CenterEyeAnchor               ← the existing Main Camera, with all its components
///       LeftHandAnchor/LeftControllerAnchor/OVRControllerPrefab   (Touch Plus model on Quest 3/3S)
///       RightHandAnchor/RightControllerAnchor/OVRControllerPrefab
///
/// OVRCameraRig resets its anchors when it wakes, so its root carries the desktop camera's
/// position; in the headset <see cref="VrRigController"/> lowers it to the floor. On a desktop
/// OVRManager never initialises (there is no Meta runtime), the rig leaves the camera alone and
/// the fly camera works as before. Running it again changes nothing.
/// </summary>
public static class MetaQuestSceneSetup
{
    public const string TestScenePath = "Assets/Scenes/test.unity";
    public const string RigName = "OVRCameraRig";
    // OVRControllerPrefab.prefab of com.meta.xr.sdk.core: picks the Quest 2, Pro or Touch Plus model at runtime.
    private const string ControllerPrefabGuid = "d9809c5e8418bb047bf2c8ba1d1a2cec";

    [MenuItem("SAMAZ/Quest/Colocar rig de Meta en la escena abierta")]
    public static void SetupActiveSceneFromMenu()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (SetupScene(scene))
        {
            EditorSceneManager.MarkSceneDirty(scene);
            ConfigureProjectConfig();
            Debug.Log($"Rig de Meta listo en {scene.path}. Guarda la escena para conservarlo.");
        }
    }

    /// <summary>
    /// Command-line entry point: sets up the TEST scene and saves it.
    /// <c>Unity -batchmode -projectPath . -executeMethod MetaQuestSceneSetup.SetupTestScene -quit</c>
    /// </summary>
    public static void SetupTestScene()
    {
        bool succeeded = false;
        try
        {
            Scene scene = EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Single);
            succeeded = SetupScene(scene) && EditorSceneManager.SaveScene(scene);
            ConfigureProjectConfig();
            AssetDatabase.SaveAssets();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }

        if (Application.isBatchMode)
        {
            EditorApplication.Exit(succeeded ? 0 : 1);
        }
    }

    public static bool SetupScene(Scene scene)
    {
        Camera camera = FindMainCamera(scene);
        if (camera == null)
        {
            Debug.LogError($"No hay una cámara con la etiqueta MainCamera en {scene.path}.");
            return false;
        }

        OVRCameraRig rig = camera.GetComponentInParent<OVRCameraRig>(true);
        if (rig == null)
        {
            rig = WrapCameraInRig(scene, camera);
        }

        rig.EnsureGameObjectIntegrity();
        EnsureControllerModel(rig.leftControllerAnchor, OVRInput.Controller.LTouch, "Mando izquierdo");
        EnsureControllerModel(rig.rightControllerAnchor, OVRInput.Controller.RTouch, "Mando derecho");
        ConfigureManager(rig);
        return true;
    }

    /// <summary>
    /// Quest 3S and Quest 3 in the manifest's device list, controllers only: hand tracking would
    /// add a permission and a second input path the observatory does not use yet.
    /// </summary>
    public static void ConfigureProjectConfig()
    {
        OVRProjectConfig config = OVRProjectConfig.CachedProjectConfig;
        if (config == null)
        {
            return;
        }

        bool changed = false;
        foreach (OVRProjectConfig.DeviceType device in new[] { OVRProjectConfig.DeviceType.Quest3, OVRProjectConfig.DeviceType.Quest3S })
        {
            if (!config.targetDeviceTypes.Contains(device))
            {
                config.targetDeviceTypes.Add(device);
                changed = true;
            }
        }

        if (config.handTrackingSupport != OVRProjectConfig.HandTrackingSupport.ControllersOnly)
        {
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersOnly;
            changed = true;
        }

        if (changed)
        {
            OVRProjectConfig.CommitProjectConfig(config);
        }
    }

    private static Camera FindMainCamera(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Camera camera in root.GetComponentsInChildren<Camera>(true))
            {
                // The rig's per-eye cameras carry the tag too, but they are disabled and have no
                // observatory components; the real camera is the one the prototype is built on.
                if (camera.CompareTag("MainCamera") && camera.enabled && camera.GetComponent<AudioListener>() != null)
                {
                    return camera;
                }
            }
        }

        return null;
    }

    private static OVRCameraRig WrapCameraInRig(Scene scene, Camera camera)
    {
        Transform cameraTransform = camera.transform;
        Vector3 eyes = cameraTransform.position;
        Quaternion level = Quaternion.Euler(0f, cameraTransform.eulerAngles.y, 0f);

        GameObject rigObject = new GameObject(RigName);
        Undo.RegisterCreatedObjectUndo(rigObject, "Rig de Meta");
        SceneManager.MoveGameObjectToScene(rigObject, scene);
        rigObject.transform.SetPositionAndRotation(eyes, level);
        rigObject.transform.SetSiblingIndex(cameraTransform.GetSiblingIndex());

        GameObject trackingSpace = new GameObject("TrackingSpace");
        Undo.RegisterCreatedObjectUndo(trackingSpace, "Rig de Meta");
        trackingSpace.transform.SetParent(rigObject.transform, false);

        Undo.SetTransformParent(cameraTransform, trackingSpace.transform, "Rig de Meta");
        Undo.RecordObject(cameraTransform.gameObject, "Rig de Meta");
        // OVRCameraRig finds its centre eye by this name; any other name makes it build a second camera.
        cameraTransform.gameObject.name = "CenterEyeAnchor";
        cameraTransform.localPosition = Vector3.zero;
        cameraTransform.localRotation = Quaternion.Inverse(level) * cameraTransform.rotation;

        if (UnityEngine.Object.FindAnyObjectByType<OVRManager>(FindObjectsInactive.Include) == null)
        {
            Undo.AddComponent<OVRManager>(rigObject);
        }

        return Undo.AddComponent<OVRCameraRig>(rigObject);
    }

    private static void EnsureControllerModel(Transform anchor, OVRInput.Controller controller, string displayName)
    {
        if (anchor == null || anchor.GetComponentInChildren<OVRControllerHelper>(true) != null)
        {
            return;
        }

        string path = AssetDatabase.GUIDToAssetPath(ControllerPrefabGuid);
        GameObject prefab = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogWarning("No se encontró OVRControllerPrefab del Meta XR Core SDK; los mandos no se dibujarán.");
            return;
        }

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, anchor);
        Undo.RegisterCreatedObjectUndo(instance, "Modelo de mando");
        instance.name = $"{displayName} ({prefab.name})";
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        OVRControllerHelper helper = instance.GetComponent<OVRControllerHelper>();
        if (helper != null)
        {
            helper.m_controller = controller;
            PrefabUtility.RecordPrefabInstancePropertyModifications(helper);
        }
    }

    private static void ConfigureManager(OVRCameraRig rig)
    {
        OVRManager manager = UnityEngine.Object.FindAnyObjectByType<OVRManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            manager = Undo.AddComponent<OVRManager>(rig.gameObject);
        }

        SerializedObject serialized = new SerializedObject(manager);
        // Floor level: the tracked head brings the player's real eye height, and the virtual
        // floor matches the room's (VrRigController lowers the rig to it).
        SerializedProperty origin = serialized.FindProperty("_trackingOriginType");
        if (origin != null)
        {
            origin.intValue = (int)OVRManager.TrackingOrigin.FloorLevel;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
