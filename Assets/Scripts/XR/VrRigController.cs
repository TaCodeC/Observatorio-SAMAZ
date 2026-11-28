using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

/// <summary>
/// Headset rig for the observatory. It is added to the main camera automatically when an XR
/// display is running, so the desktop prototype (mouse, keyboard, fly camera) is untouched.
///
/// When the camera is the CenterEyeAnchor of a Meta <c>OVRCameraRig</c> (the test scene has one,
/// see <c>MetaQuestSceneSetup</c>), the Meta rig tracks the head and the controllers and draws
/// the Touch controller models; this component lowers the rig to the floor and adds the
/// observatory's interaction on top. Without that rig, or when the Meta runtime did not start,
/// it builds its own origin and head tracking with the Input System, as before.
///
/// Touch controller map:
///   Right trigger ........ select the star under the beam (or anchor a stroke while tracing)
///   Right B .............. close the star detail view (or undo a stroke while tracing)
///   Right A .............. cycle constellation lines
///   Right grip ........... next tab of the constellation panel
///   Right stick ←/→ ...... snap turn
///   Left X ............... constellation illustrations on/off
///   Left Y ............... next sky culture (Occidental / Mexica / Maya)
///   Left trigger ......... listen to the panel's narration
///   Left grip ............ pin / unpin the constellation panel (the panel's tabs also take the beam)
///   Left menu ............ open / close the floating menu (see <see cref="VrFloatingMenu"/>)
///   Left stick click ..... performance read-out (see <see cref="VrPerformanceHud"/>)
/// The right trigger also presses menu and panel buttons through the Input System UI module;
/// over a button the beam stops on the panel and shows a cursor dot.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(Camera))]
public sealed class VrRigController : MonoBehaviour
{
    private const string PointerShaderResourcePath = "Shaders/VrPointerURP";

    [Header("Rig")]
    [Tooltip("Altura de los ojos de la cámara de escritorio sobre el piso virtual. Con origen de seguimiento en el piso, el piso real coincide con el virtual.")]
    [SerializeField, Min(0f)] private float desktopEyeHeightMeters = 1.6f;
    [SerializeField, Range(0f, 90f)] private float snapTurnDegrees = 30f;

    [Header("Selección")]
    [SerializeField, Range(0.1f, 5f)] private float pointerSelectionAngleDegrees = 1.2f;
    [SerializeField, Min(0.1f)] private float pointerLengthMeters = 1.4f;
    [SerializeField, Min(0.0005f)] private float pointerWidthMeters = 0.004f;
    [Tooltip("Diámetro del punto que marca dónde toca el rayo un menú o panel.")]
    [SerializeField, Min(0.001f)] private float cursorDiameterMeters = 0.014f;

    [Header("Mano")]
    [Tooltip("Tarjeta sobre el mando derecho con los avisos del juego de trazar, el progreso de la misión y la confirmación de cada botón.")]
    [SerializeField] private bool showHandStatus = true;

    [Header("Rendimiento")]
    [Tooltip("Renderizado foveado fijo de Quest (0 = apagado, 1 = máximo). Baja la resolución en la periferia, donde la lente ya difumina.")]
    [SerializeField, Range(0f, 1f)] private float foveationLevel = 0.5f;
    [Tooltip("La viñeta de posprocesado se dibuja por ojo y no coincide entre ambos; en el visor molesta y cuesta GPU.")]
    [SerializeField] private bool disableVignette = true;
    [Tooltip("Plano de recorte cercano en el visor. Los 0.3 m de la cámara de escritorio cortarían los mandos y la tarjeta de la mano al acercarlos a la cara.")]
    [SerializeField, Range(0.01f, 0.3f)] private float headsetNearClipMeters = 0.05f;

    private Camera viewCamera;
    private Transform origin;
    private Transform turnRoot;
    private OVRCameraRig metaRig;
    private bool metaTracking;
    private InputActionAsset actions;
    private InputAction headPosition;
    private InputAction headRotation;
    private InputAction aimPosition;
    private InputAction aimRotation;
    private InputAction aimTracked;
    private InputAction select;
    private InputAction dismiss;
    private InputAction cycleLines;
    private InputAction nextTab;
    private InputAction turn;
    private InputAction toggleArt;
    private InputAction cycleCulture;
    private InputAction narrate;
    private InputAction pinPanel;
    private InputAction toggleHud;
    private InputAction togglePerformance;
    private InputAction performanceStick;

    private StarDetailController starDetail;
    private ConstellationDrawingController drawing;
    private ConstellationOverlayRenderer overlay;
    private ConstellationArtRenderer art;
    private SkyCultureController culture;
    private ConstellationInfoPanel infoPanel;
    private LocalSkyTestHud testHud;
    private VrPerformanceHud performanceHud;
    private CelestialMissionController missions;
    private VrHandStatusLabel handStatus;
    private bool missionWasCompleted;
    private int shownMissionIndex = -1;

    private LineRenderer pointerLine;
    private Material pointerMaterial;
    private Transform cursor;
    private Material cursorMaterial;
    private Mesh cursorMesh;
    private ExtendedPointerEventData uiProbe;
    private EventSystem uiEventSystem;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private bool turnArmed = true;
    private bool performanceStickArmed = true;
    private bool hasAimRay;
    private Ray aimRay;
    private float aimUiDistance = -1f;

    public Transform Origin => origin;

    /// <summary>The rig driving the headset in this session, or null on desktop.</summary>
    public static VrRigController Current { get; private set; }

    /// <summary>True when the Meta OVRCameraRig tracks the head; false when the Input System does.</summary>
    public bool UsesMetaRig => metaTracking;

    /// <summary>
    /// The right controller's beam when it points at the sky rather than at a menu or panel.
    /// Gaze panels and missions use it so that "pointing at a star" works with the hand.
    /// </summary>
    public static bool TryGetSkyPointer(out Ray ray)
    {
        VrRigController rig = Current;
        if (rig != null && rig.isActiveAndEnabled && rig.hasAimRay && rig.aimUiDistance < 0f)
        {
            ray = rig.aimRay;
            return true;
        }

        ray = default;
        return false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded += (scene, mode) => AttachToMainCamera(scene);
        AttachToMainCamera(SceneManager.GetActiveScene());
    }

    /// <summary>
    /// Adds the rig to the main camera of <paramref name="scene"/>. While an asynchronous load
    /// swaps scenes (the menu → the observatory) both are alive for a moment, and "the" main
    /// camera could still be the one about to be unloaded.
    /// </summary>
    private static void AttachToMainCamera(Scene scene)
    {
        if (!VrRuntime.IsActive)
        {
            return;
        }

        Camera mainCamera = null;
        foreach (Camera camera in Camera.allCameras)
        {
            if (camera.CompareTag("MainCamera") && camera.gameObject.scene == scene)
            {
                mainCamera = camera;
                break;
            }
        }

        if (mainCamera == null && scene == SceneManager.GetActiveScene())
        {
            mainCamera = Camera.main;
        }

        if (mainCamera != null && mainCamera.GetComponent<VrRigController>() == null)
        {
            mainCamera.gameObject.AddComponent<VrRigController>();
        }
    }

    private void Awake()
    {
        viewCamera = GetComponent<Camera>();
        Current = this;
        BuildOrigin();
        BuildActions();
        BuildHeadTracking();
        BuildPointer();
        ConfigureUiModule();
        ConfigureRendering();
        performanceHud = gameObject.AddComponent<VrPerformanceHud>();
        if (showHandStatus)
        {
            handStatus = VrHandStatusLabel.Create(origin, transform);
        }
    }

    private void Start()
    {
        // Other components build their canvases in Awake; anything still drawn in screen space
        // (a canvas placed in the scene by hand, for example) is moved into the headset here.
        AdoptScreenCanvases();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        AdoptScreenCanvases();
    }

    private void AdoptScreenCanvases()
    {
        int adopted = VrRuntime.AdoptRemainingScreenCanvases(viewCamera);
        if (adopted > 0)
        {
            Debug.Log($"VR: {adopted} canvas de pantalla pasaron a paneles flotantes.", this);
        }
    }

    private void OnEnable()
    {
        Current = this;
        actions?.Enable();
    }

    private void OnDisable()
    {
        actions?.Disable();
        if (drawing != null)
        {
            drawing.ClearExternalPointerRay();
        }
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (Current == this)
        {
            Current = null;
        }

        if (pointerMaterial != null)
        {
            Destroy(pointerMaterial);
        }

        if (cursorMaterial != null)
        {
            Destroy(cursorMaterial);
        }

        if (cursorMesh != null)
        {
            Destroy(cursorMesh);
        }

        if (actions != null)
        {
            Destroy(actions);
        }
    }

    private void Update()
    {
        EnsureReferences();
        UpdateAimRay();
        HandleSnapTurn();

        bool tracing = drawing != null && drawing.IsDrawingEnabled;
        if (select.WasPressedThisFrame() && hasAimRay && !IsAimOverUi())
        {
            if (tracing)
            {
                drawing.SubmitPointerSelection();
            }
            else if (starDetail != null && starDetail.TryGetStarAlongRay(aimRay, pointerSelectionAngleDegrees, out StellarVaultRenderer.StarInfo star))
            {
                starDetail.SelectStar(star);
            }
        }

        if (dismiss.WasPressedThisFrame())
        {
            if (tracing)
            {
                drawing.UndoLastStroke();
            }
            else if (starDetail != null)
            {
                starDetail.DismissSelection();
            }
        }

        if (cycleLines.WasPressedThisFrame() && overlay != null)
        {
            overlay.CycleVisibilityMode();
            Toast($"Líneas: {overlay.ModeDisplayName}");
        }

        if (toggleArt.WasPressedThisFrame() && art != null)
        {
            art.ToggleArt();
            Toast(art.ArtEnabled ? "Dibujos: sí" : "Dibujos: no");
        }

        if (cycleCulture.WasPressedThisFrame() && culture != null)
        {
            culture.CycleCulture();
            Toast($"Cielo {culture.CultureDisplayName}");
        }

        if (infoPanel != null)
        {
            if (nextTab.WasPressedThisFrame())
            {
                infoPanel.NextTab();
            }

            if (narrate.WasPressedThisFrame())
            {
                infoPanel.PlayNarration();
            }

            if (pinPanel.WasPressedThisFrame())
            {
                infoPanel.TogglePinned();
                if (infoPanel.IsVisible)
                {
                    Toast(infoPanel.IsPinned ? "Panel fijo" : "Panel suelto");
                }
            }
        }

        if (toggleHud.WasPressedThisFrame() && testHud != null)
        {
            testHud.ToggleHud();
        }

        HandlePerformanceHud();
    }

    private void LateUpdate()
    {
        // After the pose driver's Update pass, so the beam leaves the hand where it is drawn.
        UpdateAimRay();
        aimUiDistance = hasAimRay ? ProbeUiDistance() : -1f;
        UpdatePointerLine();
        UpdateHandStatus();
    }

    private void Toast(string message)
    {
        if (handStatus != null)
        {
            handStatus.ShowToast(message);
        }
    }

    /// <summary>
    /// What the card above the right hand says: the tracing game's hint while tracing, otherwise
    /// a mission's progress while its target is held in view, and a cheer when it is done.
    /// </summary>
    private void UpdateHandStatus()
    {
        if (handStatus == null)
        {
            return;
        }

        handStatus.Follow(aimRay, hasAimRay);
        string status = string.Empty;
        if (drawing != null && drawing.IsDrawingEnabled)
        {
            status = drawing.StatusMessage;
        }
        else if (missions != null && missions.HasMission)
        {
            int missionIndex = missions.ActiveMissionIndex;
            if (missionIndex != shownMissionIndex)
            {
                // A newly chosen mission (or another place) starts without the old cheer, and
                // is announced by the hand: the menu may be closed or behind the player.
                if (shownMissionIndex >= 0)
                {
                    handStatus.ShowToast($"Misión: {missions.ActiveMission.title}", 3.5f);
                }

                shownMissionIndex = missionIndex;
                missionWasCompleted = missions.IsCompleted;
            }

            if (missions.IsCompleted && !missionWasCompleted)
            {
                handStatus.ShowToast($"¡Misión completada! {missions.ActiveMission.title}", 4f);
            }

            missionWasCompleted = missions.IsCompleted;
            float progress = missions.Progress01;
            if (!missions.IsCompleted && progress > 0f)
            {
                status = $"{missions.ActiveMission.title}\n{missions.StatusMessage} {Mathf.RoundToInt(progress * 100f)} %";
            }
        }

        handStatus.SetStatus(status);
    }

    private void BuildOrigin()
    {
        Transform cameraTransform = transform;
        Vector3 startPosition = cameraTransform.position;
        float yaw = cameraTransform.eulerAngles.y;

        bool floorOrigin = false;
        List<XRInputSubsystem> inputSubsystems = new List<XRInputSubsystem>();
        SubsystemManager.GetSubsystems(inputSubsystems);
        foreach (XRInputSubsystem subsystem in inputSubsystems)
        {
            floorOrigin |= subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
        }

        // Head tracking owns the camera pose in the headset.
        StellarFlyCameraController flyCamera = GetComponent<StellarFlyCameraController>();
        if (flyCamera != null)
        {
            flyCamera.enabled = false;
        }

        metaRig = GetComponentInParent<OVRCameraRig>();
        if (metaRig != null && metaRig.isActiveAndEnabled)
        {
            // The Meta rig resets its anchors when it wakes, so its root marks where the desktop
            // eyes were. With a floor origin the tracked head carries the eye height itself, and
            // the root goes down to the virtual floor; it is levelled so the sky is not tilted.
            metaRig.EnsureGameObjectIntegrity();
            Transform rigRoot = metaRig.transform;
            Vector3 eyes = rigRoot.position;
            float rigYaw = rigRoot.eulerAngles.y;
            rigRoot.SetPositionAndRotation(
                floorOrigin ? eyes - Vector3.up * desktopEyeHeightMeters : eyes,
                Quaternion.Euler(0f, rigYaw, 0f));
            origin = metaRig.trackingSpace;
            turnRoot = rigRoot;
            metaTracking = OVRManager.OVRManagerinitialized;
            if (!metaTracking)
            {
                Debug.LogWarning("El OVRCameraRig está en la escena pero el runtime de Meta no arrancó (¿falta la característica 'Meta XR Feature' de OpenXR?). La cabeza se sigue con el Input System.", this);
            }

            return;
        }

        GameObject originObject = new GameObject("XR Origin (Runtime)");
        origin = originObject.transform;
        origin.SetParent(cameraTransform.parent, false);
        origin.SetPositionAndRotation(
            floorOrigin ? startPosition - Vector3.up * desktopEyeHeightMeters : startPosition,
            Quaternion.Euler(0f, yaw, 0f));
        cameraTransform.SetParent(origin, false);
        cameraTransform.localPosition = floorOrigin ? Vector3.up * desktopEyeHeightMeters : Vector3.zero;
        cameraTransform.localRotation = Quaternion.identity;
        turnRoot = origin;
    }

    private void BuildActions()
    {
        actions = ScriptableObject.CreateInstance<InputActionAsset>();
        actions.name = "VR Rig Actions (Runtime)";
        actions.hideFlags = HideFlags.HideAndDontSave;
        InputActionMap map = actions.AddActionMap("VR");

        const string Head = "<XRHMD>";
        const string Right = "<XRController>{RightHand}";
        const string Left = "<XRController>{LeftHand}";

        headPosition = map.AddAction("Head Position", InputActionType.Value, Head + "/centerEyePosition");
        headRotation = map.AddAction("Head Rotation", InputActionType.Value, Head + "/centerEyeRotation");
        // The aim pose points where a finger would; the grip pose follows the handle instead.
        aimPosition = map.AddAction("Aim Position", InputActionType.Value, Right + "/pointerPosition");
        aimRotation = map.AddAction("Aim Rotation", InputActionType.Value, Right + "/pointerRotation");
        aimTracked = map.AddAction("Aim Tracked", InputActionType.Button, Right + "/isTracked");

        select = Button(map, "Select", Right + "/triggerPressed");
        dismiss = Button(map, "Dismiss", Right + "/secondaryButton");
        cycleLines = Button(map, "Cycle Lines", Right + "/primaryButton");
        nextTab = Button(map, "Next Tab", Right + "/gripPressed");
        turn = map.AddAction("Turn", InputActionType.Value, Right + "/thumbstick");
        toggleArt = Button(map, "Toggle Art", Left + "/primaryButton");
        cycleCulture = Button(map, "Cycle Culture", Left + "/secondaryButton");
        narrate = Button(map, "Narrate", Left + "/triggerPressed");
        pinPanel = Button(map, "Pin Panel", Left + "/gripPressed");
        toggleHud = Button(map, "Toggle HUD", Left + "/menu");
        togglePerformance = Button(map, "Toggle Performance", Left + "/thumbstickClicked");
        performanceStick = map.AddAction("Performance Stick", InputActionType.Value, Left + "/thumbstick");
        actions.Enable();
    }

    private static InputAction Button(InputActionMap map, string name, string binding)
    {
        return map.AddAction(name, InputActionType.Button, binding);
    }

    private void BuildHeadTracking()
    {
        if (metaTracking)
        {
            // OVRCameraRig moves the CenterEyeAnchor (this camera); a second driver would fight it.
            return;
        }

        TrackedPoseDriver driver = GetComponent<TrackedPoseDriver>();
        if (driver == null)
        {
            driver = gameObject.AddComponent<TrackedPoseDriver>();
        }

        driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
        // Without a tracking-state action the driver would wait for one before moving.
        driver.ignoreTrackingState = true;
        driver.positionInput = new InputActionProperty(headPosition);
        driver.rotationInput = new InputActionProperty(headRotation);
    }

    private void BuildPointer()
    {
        Shader shader = Resources.Load<Shader>(PointerShaderResourcePath);
        if (shader == null)
        {
            Debug.LogWarning("No se encontró el shader del puntero VR; el rayo del mando no se dibuja.", this);
            return;
        }

        pointerMaterial = new Material(shader)
        {
            name = "VR Pointer (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };

        GameObject pointerObject = new GameObject("VR Pointer", typeof(LineRenderer));
        pointerObject.transform.SetParent(origin, false);
        pointerLine = pointerObject.GetComponent<LineRenderer>();
        pointerLine.sharedMaterial = pointerMaterial;
        pointerLine.useWorldSpace = true;
        pointerLine.positionCount = 2;
        pointerLine.widthMultiplier = pointerWidthMeters;
        pointerLine.textureMode = LineTextureMode.Stretch;
        pointerLine.alignment = LineAlignment.View;
        pointerLine.shadowCastingMode = ShadowCastingMode.Off;
        pointerLine.receiveShadows = false;
        pointerLine.enabled = false;

        BuildCursor(shader);
    }

    /// <summary>
    /// A small glowing dot where the beam meets a menu. The beam fades out along its length,
    /// so without it the player cannot see which point of the panel they are aiming at.
    /// </summary>
    private void BuildCursor(Shader shader)
    {
        cursorMaterial = new Material(shader)
        {
            name = "VR Cursor (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        cursorMaterial.SetFloat("_Shape", 1f);
        cursorMaterial.SetFloat("_Intensity", 0.9f);

        cursorMesh = new Mesh
        {
            name = "VR Cursor Quad",
            hideFlags = HideFlags.HideAndDontSave,
            vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f)
            },
            uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
            triangles = new[] { 0, 2, 1, 2, 3, 1 }
        };
        cursorMesh.RecalculateBounds();

        GameObject cursorObject = new GameObject("VR Cursor", typeof(MeshFilter), typeof(MeshRenderer));
        cursorObject.transform.SetParent(origin, false);
        cursorObject.GetComponent<MeshFilter>().sharedMesh = cursorMesh;
        MeshRenderer renderer = cursorObject.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = cursorMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        cursor = cursorObject.transform;
        cursor.localScale = Vector3.one * cursorDiameterMeters;
        cursorObject.SetActive(false);
    }

    /// <summary>
    /// The event system of this camera's own scene; EventSystem.current can still be the one of
    /// the scene being left while an asynchronous load swaps them.
    /// </summary>
    private EventSystem SceneEventSystem()
    {
        if (uiEventSystem != null && uiEventSystem.isActiveAndEnabled)
        {
            return uiEventSystem;
        }

        foreach (EventSystem candidate in FindObjectsByType<EventSystem>())
        {
            if (candidate.gameObject.scene == gameObject.scene)
            {
                uiEventSystem = candidate;
                return candidate;
            }
        }

        return EventSystem.current;
    }

    private void ConfigureUiModule()
    {
        EventSystem eventSystem = SceneEventSystem();
        if (eventSystem == null)
        {
            return;
        }

        uiProbe = new ExtendedPointerEventData(eventSystem);
        InputSystemUIInputModule module = eventSystem.GetComponent<InputSystemUIInputModule>();
        if (module == null)
        {
            return;
        }

        // Tracked poses arrive in tracking space; the module needs the origin to place the ray.
        module.xrTrackingOrigin = origin;
        module.trackedDevicePosition = InputActionReference.Create(aimPosition);
        module.trackedDeviceOrientation = InputActionReference.Create(aimRotation);
        // The default UI map clicks with any controller's trigger. The left trigger plays the
        // narration and that controller has no pose bound here, so its press would become a
        // second pointer with no ray. Only the right trigger, the hand that aims, clicks.
        module.leftClick = InputActionReference.Create(select);
    }

    private void ConfigureRendering()
    {
        if (viewCamera != null && viewCamera.nearClipPlane > headsetNearClipMeters)
        {
            viewCamera.nearClipPlane = headsetNearClipMeters;
        }

        XRDisplaySubsystem display = VrRuntime.Display;
        if (display != null && foveationLevel > 0f)
        {
            // Ignored by runtimes without the OpenXR foveation feature.
            display.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.None;
            display.foveatedRenderingLevel = foveationLevel;
        }

        if (!disableVignette)
        {
            return;
        }

        foreach (Volume volume in FindObjectsByType<Volume>())
        {
            // `profile` instantiates a private copy, so the shared asset keeps its vignette.
            if (volume.sharedProfile != null && volume.profile.TryGet(out Vignette vignette))
            {
                vignette.active = false;
            }
        }
    }

    private void EnsureReferences()
    {
        if (starDetail == null)
        {
            starDetail = GetComponent<StarDetailController>();
        }

        if (drawing == null)
        {
            drawing = GetComponent<ConstellationDrawingController>();
            if (drawing != null)
            {
                drawing.SetPointerMode(ConstellationPointerMode.ExternalRay);
            }
        }

        if (infoPanel == null)
        {
            infoPanel = GetComponent<ConstellationInfoPanel>();
        }

        if (testHud == null)
        {
            testHud = GetComponent<LocalSkyTestHud>();
        }

        if (missions == null)
        {
            missions = GetComponent<CelestialMissionController>();
        }

        if (overlay == null)
        {
            overlay = FindAnyObjectByType<ConstellationOverlayRenderer>();
            art = FindAnyObjectByType<ConstellationArtRenderer>();
            culture = FindAnyObjectByType<SkyCultureController>();
        }
    }

    private void UpdateAimRay()
    {
        // `isTracked` is the reliable signal; a runtime that does not expose it still yields a
        // pose control while the controller is awake.
        hasAimRay = aimTracked.controls.Count > 0 ? aimTracked.IsPressed() : aimPosition.activeControl != null;
        if (hasAimRay)
        {
            Vector3 position = origin.TransformPoint(aimPosition.ReadValue<Vector3>());
            Quaternion rotation = origin.rotation * aimRotation.ReadValue<Quaternion>();
            aimRay = new Ray(position, rotation * Vector3.forward);
        }

        if (drawing == null)
        {
            return;
        }

        if (hasAimRay)
        {
            drawing.SetExternalPointerRay(aimRay);
        }
        else
        {
            drawing.ClearExternalPointerRay();
        }
    }

    private void UpdatePointerLine()
    {
        if (pointerLine == null)
        {
            return;
        }

        bool overUi = hasAimRay && aimUiDistance >= 0f;
        pointerLine.enabled = hasAimRay;
        if (hasAimRay)
        {
            // Over a menu the beam ends on the panel instead of passing through it.
            float length = overUi ? aimUiDistance : pointerLengthMeters;
            pointerLine.SetPosition(0, aimRay.origin);
            pointerLine.SetPosition(1, aimRay.origin + aimRay.direction * length);
        }

        if (cursor == null)
        {
            return;
        }

        if (cursor.gameObject.activeSelf != overUi)
        {
            cursor.gameObject.SetActive(overUi);
        }

        if (overUi)
        {
            // A hair in front of the panel, facing the eyes.
            Vector3 point = aimRay.origin + aimRay.direction * Mathf.Max(0f, aimUiDistance - 0.002f);
            cursor.SetPositionAndRotation(point, Quaternion.LookRotation(point - transform.position, Vector3.up));
        }
    }

    /// <summary>
    /// True when the beam rests on a menu or panel, so the trigger presses that control instead
    /// of selecting the star behind it.
    /// </summary>
    private bool IsAimOverUi()
    {
        return ProbeUiDistance() >= 0f;
    }

    /// <summary>
    /// Distance along the beam to the nearest panel it touches, or -1. Only the tracked-device
    /// raycasters count: a screen raycaster would test the probe's unused screen position
    /// (the corner pixel) and could report a panel the beam does not touch.
    /// </summary>
    private float ProbeUiDistance()
    {
        EventSystem eventSystem = SceneEventSystem();
        if (eventSystem == null || uiProbe == null)
        {
            return -1f;
        }

        uiProbe.pointerType = UIPointerType.Tracked;
        uiProbe.trackedDevicePosition = aimRay.origin;
        uiProbe.trackedDeviceOrientation = Quaternion.LookRotation(aimRay.direction);
        uiHits.Clear();
        eventSystem.RaycastAll(uiProbe, uiHits);
        float nearest = -1f;
        for (int index = 0; index < uiHits.Count; index++)
        {
            RaycastResult hit = uiHits[index];
            if (hit.module is TrackedDeviceRaycaster && (nearest < 0f || hit.distance < nearest))
            {
                nearest = hit.distance;
            }
        }

        uiHits.Clear();
        return nearest;
    }

    private void HandleSnapTurn()
    {
        if (snapTurnDegrees <= 0f)
        {
            return;
        }

        float x = turn.ReadValue<Vector2>().x;
        if (Mathf.Abs(x) < 0.3f)
        {
            turnArmed = true;
            return;
        }

        if (!turnArmed || Mathf.Abs(x) < 0.7f)
        {
            return;
        }

        turnArmed = false;
        // Around the head, so the player stays where they stand.
        turnRoot.RotateAround(transform.position, Vector3.up, Mathf.Sign(x) * snapTurnDegrees);
    }

    private void HandlePerformanceHud()
    {
        if (performanceHud == null)
        {
            return;
        }

        if (togglePerformance.WasPressedThisFrame())
        {
            performanceHud.SetVisible(!performanceHud.Visible);
        }

        if (!performanceHud.Visible)
        {
            return;
        }

        Vector2 stick = performanceStick.ReadValue<Vector2>();
        if (stick.magnitude < 0.3f)
        {
            performanceStickArmed = true;
            return;
        }

        if (!performanceStickArmed || stick.magnitude < 0.7f)
        {
            return;
        }

        performanceStickArmed = false;
        if (Mathf.Abs(stick.x) > Mathf.Abs(stick.y))
        {
            performanceHud.StepPreset(stick.x > 0f ? 1 : -1);
        }
        else
        {
            performanceHud.StepRenderScale(stick.y > 0f ? 1 : -1);
        }
    }
}
