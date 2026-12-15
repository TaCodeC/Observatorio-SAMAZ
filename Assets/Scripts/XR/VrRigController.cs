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
///   Right grip ........... on a panel: grab and move it (stick: nearer/farther); on the sky: next tab of the constellation card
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
    // Which star the trigger takes is VrSkyCursor's choice (the star in the blue ring).
    [SerializeField, Min(0.1f)] private float pointerLengthMeters = 1.4f;
    [SerializeField, Min(0.0005f)] private float pointerWidthMeters = 0.004f;
    [Tooltip("Diámetro del punto que marca dónde toca el rayo un menú o panel.")]
    [SerializeField, Min(0.001f)] private float cursorDiameterMeters = 0.022f;

    [Header("Mano")]
    [Tooltip("Tarjeta sobre el mando derecho con los avisos del juego de trazar, el progreso de la misión y la confirmación de cada botón.")]
    [SerializeField] private bool showHandStatus = true;

    [Header("Rendimiento")]
    [Tooltip("Renderizado foveado fijo de Quest (0 = apagado, 1 = máximo). Baja la resolución en la periferia, donde la lente ya difumina. 0.25 (bajo): con 0.5 las estrellas de la orilla se veían borrosas, y sin foveado la escala 1.2 (la del cielo) no llegaba a 72 fps en el Quest 3S.")]
    [SerializeField, Range(0f, 1f)] private float foveationLevel = 0.25f;
    [Tooltip("Escala de render mientras una estrella está en zoom. Su granulación es lo más caro de la app: a la escala del cielo (1.2, Mobile_RPAsset) bajaba de 72 fps. Al cerrar el zoom vuelve la escala que había.")]
    [SerializeField, Range(0.7f, 1.5f)] private float zoomRenderScale = 1f;
    [Tooltip("Filtro del compositor de Meta sobre la imagen de cada ojo. Automático: el visor elige su filtro; la imagen a 1.4 es más grande que la pantalla del 3S y, sin filtro, el compositor la reducía con uno bilineal simple. Medido el 2026-12-07: el compositor sigue en 0.81 ms y la app en 72 fps. «Quality» (nitidez forzada) endurecía cada estrella tenue en un píxel suelto a 1.2. El panel de rendimiento compara «Sin filtro del compositor».")]
    [SerializeField] private OVRPlugin.LayerSharpenType eyeBufferSharpening = OVRPlugin.LayerSharpenType.Automatic;
    [Tooltip("En el visor no corre la pasada de posprocesado de URP: cada shader de la escena hace el mapeo de tonos Neutral del perfil (SamazTonemap.hlsl) y se dibuja directo, sin imagen intermedia HDR. Medido en el Quest 3S (dic 2026): esa pasada costaba 2 a 4.4 ms (escala 1.2: 11.4 → 9.5 ms; 1.4: 15.0 → 10.6 ms), y sin ella cabe la escala 1.4. Se pierde el bloom suave (0.25); las estrellas brillantes tienen su propio halo.")]
    [SerializeField] private bool tonemapInShaders = true;
    [Tooltip("La viñeta de posprocesado se dibuja por ojo y no coincide entre ambos; en el visor molesta y cuesta GPU.")]
    [SerializeField] private bool disableVignette = true;
    [Tooltip("Plano de recorte cercano en el visor. Los 0.3 m de la cámara de escritorio cortarían los mandos y la tarjeta de la mano al acercarlos a la cara.")]
    [SerializeField, Range(0.01f, 0.3f)] private float headsetNearClipMeters = 0.05f;

    private static readonly int InShaderTonemapId = Shader.PropertyToID("_SamazInShaderTonemap");
    private Camera viewCamera;
    // The sky's render scale while the zoom has it lowered (-1: not lowered).
    private float skyRenderScale = -1f;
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
    [Tooltip("El contador de FPS y GPU (VrPerformanceHud) se ve desde el inicio; el interruptor «FPS» de la página Cielo, o el clic de la palanca izquierda, lo apagan.")]
    [SerializeField] private bool showPerformanceReadout = true;

    /// <summary>The frame-rate read-out, for the menu's «FPS» switch.</summary>
    public VrPerformanceHud PerformanceHud => performanceHud;
    private CelestialMissionController missions;
    private VrHandStatusLabel handStatus;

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
    private float performanceHoldSeconds;
    private bool performanceHoldUsed;
    private bool hasAimRay;
    private Ray aimRay;
    private float aimUiDistance = -1f;
    private GameObject aimUiObject;
    private VrGrabbable heldPanel;
    private bool heldWithTrigger;
    private static bool grabHintShown;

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

    /// <summary>True while the right controller's beam rests on a menu or panel.</summary>
    public static bool IsAimOnPanel
    {
        get
        {
            VrRigController rig = Current;
            return rig != null && rig.isActiveAndEnabled && rig.hasAimRay && rig.aimUiDistance >= 0f;
        }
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
        gameObject.AddComponent<VrSkyCursor>();
        gameObject.AddComponent<VrTextSharpness>();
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
        if (showPerformanceReadout && performanceHud != null)
        {
            performanceHud.SetVisible(true);
        }

        if (metaTracking && OVRManager.instance != null)
        {
            // After OVRManager's own start, which applies the scene's value (none).
            OVRManager.instance.sharpenType = eyeBufferSharpening;
        }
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
        // The pipeline asset is shared (and saved, in the Editor): leave it as it was.
        RestoreSkyRenderScale();
        Shader.SetGlobalFloat(InShaderTonemapId, 0f);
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
            else if (starDetail != null && VrSkyCursor.TryGetPointedStar(out StellarVaultRenderer.StarInfo star))
            {
                // The star inside the blue ring; when the mission keeps stars closed, the hand
                // card says why instead of the trigger doing nothing.
                if (!starDetail.SelectStar(star))
                {
                    Toast(missions != null && missions.IsGuidedTrace
                        ? "Deja el rayo quieto en la estrella del anillo dorado"
                        : "Aquí el gatillo no abre estrellas");
                }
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

        // Grip while the beam rests on a panel: grab it and move it. Over the sky, the grip turns
        // the constellation card's page, as before.
        // The grip on a panel, or the trigger on a part of it that is not a button, grabs it:
        // children reach for the trigger first, and a beam resting on a card's paper should move
        // it rather than do nothing.
        bool grabbed = false;
        bool gripGrab = nextTab.WasPressedThisFrame();
        bool triggerGrab = select.WasPressedThisFrame() && IsAimOnPanelBackground();
        if ((gripGrab || triggerGrab) && heldPanel == null && hasAimRay && aimUiDistance >= 0f && aimUiObject != null)
        {
            VrGrabbable panel = aimUiObject.GetComponentInParent<VrGrabbable>();
            if (panel != null)
            {
                heldPanel = panel;
                heldWithTrigger = !gripGrab;
                heldPanel.BeginGrab(aimRay, aimUiDistance);
                grabbed = true;
                Toast("Mueve el panel · stick ↑↓: acercar o alejar");
            }
        }

        if (infoPanel != null)
        {
            if (nextTab.WasPressedThisFrame() && !grabbed && heldPanel == null)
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
        if (!grabHintShown && heldPanel == null && IsAimOnPanelBackground()
            && aimUiObject.GetComponentInParent<VrGrabbable>() != null)
        {
            // Once per session, the first time the beam rests on a panel's paper.
            grabHintShown = true;
            Toast("Gatillo aquí y arrastra: mover el panel");
        }
        UpdateHeldPanel();
        UpdatePointerLine();
        UpdateHandStatus();
        UpdateZoomRenderScale();
    }

    /// <summary>
    /// Lowers the render scale to <see cref="zoomRenderScale"/> while a star is zoomed and puts
    /// the sky's back when it closes. Only on those changes, so the performance read-out's own
    /// scale steps (VrPerformanceHud) are left alone otherwise.
    /// </summary>
    private void UpdateZoomRenderScale()
    {
        if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipelineAsset))
        {
            return;
        }

        if (starDetail == null)
        {
            starDetail = GetComponent<StarDetailController>();
        }

        bool zoomed = starDetail != null && starDetail.HasSelectedStar;
        if (zoomed && skyRenderScale < 0f && pipelineAsset.renderScale > zoomRenderScale)
        {
            skyRenderScale = pipelineAsset.renderScale;
            pipelineAsset.renderScale = zoomRenderScale;
        }
        else if (!zoomed && skyRenderScale > 0f)
        {
            RestoreSkyRenderScale();
        }
    }

    private void RestoreSkyRenderScale()
    {
        if (skyRenderScale > 0f && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipelineAsset)
        {
            pipelineAsset.renderScale = skyRenderScale;
        }

        skyRenderScale = -1f;
    }

    /// <summary>The panel in the hand follows the beam; the thumbstick pushes it away or brings it near.</summary>
    private void UpdateHeldPanel()
    {
        if (heldPanel == null)
        {
            return;
        }

        InputAction holding = heldWithTrigger ? select : nextTab;
        if (!heldPanel.isActiveAndEnabled || !holding.IsPressed() || !hasAimRay)
        {
            heldPanel.EndGrab(transform);
            heldPanel = null;
            return;
        }

        heldPanel.UpdateGrab(aimRay, transform, turn.ReadValue<Vector2>().y);
    }

    private void Toast(string message)
    {
        if (handStatus != null)
        {
            handStatus.ShowToast(message);
        }
    }

    /// <summary>The card above the right hand follows it and says what the game needs said.</summary>
    private void UpdateHandStatus()
    {
        if (handStatus == null)
        {
            return;
        }

        handStatus.Follow(aimRay, hasAimRay);
        handStatus.UpdateFromGame(drawing, missions);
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
            foreach (OVRControllerHelper controllerModel in metaRig.GetComponentsInChildren<OVRControllerHelper>(true))
            {
                if (controllerModel.GetComponent<VrControllerLook>() == null)
                {
                    controllerModel.gameObject.AddComponent<VrControllerLook>();
                }
            }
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
    /// A dot where the beam meets a menu: a bright core in a dark ring, so it shows on the dark
    /// menus and on the white paper of the cards alike. The beam fades out along its length, so
    /// without it the player cannot see which point of the panel they are aiming at.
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
        // Drawn after every panel: transparent objects sort by sorting order before render queue,
        // and the panels' canvases sit at 50-200, so at 0 the dot was drawn first and covered
        // wherever a panel is opaque (the white paper of the cards, the menu's folder tabs).
        // Below the scene fade (32000).
        renderer.sortingOrder = 1000;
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

        if (tonemapInShaders && viewCamera != null)
        {
            viewCamera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            viewCamera.allowHDR = false;
            Shader.SetGlobalFloat(InShaderTonemapId, 1f);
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
        hasAimRay = IsAimTracked();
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

    /// <summary>
    /// `isTracked` is the reliable signal, read from the control itself: a Button action skips
    /// the initial state check, so with the controller already awake when the app starts its
    /// value never changes and the action never reported it pressed (no beam, no ring, and the
    /// trigger did nothing on the Quest 3S). A runtime that does not expose `isTracked` still
    /// yields a pose control while the controller is awake.
    /// </summary>
    private bool IsAimTracked()
    {
        if (aimTracked.controls.Count == 0)
        {
            return aimPosition.activeControl != null;
        }

        foreach (InputControl control in aimTracked.controls)
        {
            if (control is UnityEngine.InputSystem.Controls.ButtonControl button && button.isPressed)
            {
                return true;
            }
        }

        return false;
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
    /// True when the beam rests on a panel but not on one of its buttons, tabs, switches or
    /// scrolling lists: there the trigger grabs the panel instead of pressing anything.
    /// </summary>
    private bool IsAimOnPanelBackground()
    {
        if (!hasAimRay || aimUiDistance < 0f || aimUiObject == null)
        {
            return false;
        }

        // Anything that takes the pointer itself is not background: buttons, tabs and switches
        // (pointer down, click), lists (drag, scroll) and the clock dial, which is dragged round
        // and is none of those. Treating the dial as background, the trigger dragged the whole
        // window instead of the hour.
        return ExecuteEvents.GetEventHandler<IPointerDownHandler>(aimUiObject) == null
            && ExecuteEvents.GetEventHandler<IPointerClickHandler>(aimUiObject) == null
            && ExecuteEvents.GetEventHandler<IBeginDragHandler>(aimUiObject) == null
            && ExecuteEvents.GetEventHandler<IDragHandler>(aimUiObject) == null
            && ExecuteEvents.GetEventHandler<IScrollHandler>(aimUiObject) == null;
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
        float distance = -1f;
        aimUiObject = null;
        for (int index = 0; index < uiHits.Count; index++)
        {
            // The first tracked hit in the EventSystem's order: the graphic on top, the one the
            // UI module presses. Picking the nearest instead chose at random between a button and
            // the panel behind it (the same plane, the same distance), and the trigger on the
            // calendar's « also grabbed the menu as if it were background.
            RaycastResult hit = uiHits[index];
            if (hit.module is TrackedDeviceRaycaster)
            {
                distance = hit.distance;
                aimUiObject = hit.gameObject;
                break;
            }
        }

        uiHits.Clear();
        return distance;
    }

    private void HandleSnapTurn()
    {
        // While a panel is held the stick pushes it away or brings it near instead.
        if (snapTurnDegrees <= 0f || heldPanel != null)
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

        // Held for a second and a half: the benchmark (VrPerformanceHud).
        if (togglePerformance.IsPressed())
        {
            performanceHoldSeconds += Time.unscaledDeltaTime;
            if (performanceHoldSeconds >= 1.5f && !performanceHoldUsed && !performanceHud.Benchmarking)
            {
                performanceHoldUsed = true;
                performanceHud.StartBenchmark();
                Toast("Midiendo el rendimiento: mira el cielo y no te muevas");
            }
        }
        else
        {
            performanceHoldSeconds = 0f;
            performanceHoldUsed = false;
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
