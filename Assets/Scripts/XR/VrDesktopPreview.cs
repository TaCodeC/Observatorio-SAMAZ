using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Where a headset panel goes in the 2D preview (<see cref="VrDesktopPreview"/>).</summary>
public enum VrPanelSlot
{
    /// <summary>The observatory's floating menu: bottom centre, leaving the view centre to the sky.</summary>
    Menu,
    /// <summary>The title screen's card: in the middle.</summary>
    Title,
    /// <summary>The star card: top right, as in the headset (right of the view).</summary>
    StarCard,
    /// <summary>The constellation card: top left, as in the headset (left of the view).</summary>
    ConstellationCard,
    /// <summary>The card above the right hand: bottom right.</summary>
    HandStatus,
    /// <summary>The card that celebrates a mission: top centre, above the menu.</summary>
    Completion
}

/// <summary>
/// The Editor's VR simulator (<see cref="VrRuntime.DesktopPreview"/>). The panels are built exactly
/// as in the headset and the desktop camera plays the head: the floating menus open in front of
/// it and stay put until it turns past 120°, the star card and the constellation card follow
/// the view on their sides, the card above the hand rides on a simulated right controller low
/// on the right, and the camera's field of view is the Quest's (about 107° across), so what fits
/// in the Game view is what fits in the headset. Drag with the mouse to look around, click to
/// press. F3 switches to the flat layout, which lays each panel in its own region of the Game
/// view instead, parallel to the screen one metre ahead. F2 (or SAMAZ ▸ Simulador VR) switches
/// the simulator; both keys reload the scene, because every panel picks its form when it is built.
/// </summary>
[DefaultExecutionOrder(10000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class VrDesktopPreview : MonoBehaviour
{
    private const float PanelDistanceMeters = 1f;
    private const string BannerText = "Simulador VR: los menús están donde estarían en el visor. Arrastra con el ratón para mirar, clic para apretar.  M: menú  ·  F3: vista plana  ·  F2: salir del simulador";
    private const string FlatBannerText = "Simulador VR, vista plana: cada menú en su rincón de la pantalla.  M: menú  ·  F3: como en el visor  ·  F2: salir del simulador";
    // The Quest 3's view, about 107° across at 16:9: what fits in the Game view fits in the headset.
    private const float SimulatedFieldOfView = 75f;
    // Where a right hand holding the controller rests, from the head, turned with the body only:
    // right, down and forward, in metres. Looking up at the sky leaves it below the view, as in VR.
    private static readonly Vector3 SimulatedHand = new Vector3(0.22f, -0.3f, 0.45f);

    private struct Entry
    {
        public RectTransform Root;
        public RectTransform Content;
        public VrPanelSlot Slot;
    }

    private static readonly List<Entry> Panels = new List<Entry>();

    private Camera viewCamera;
    private VrHandStatusLabel handStatus;
    private Transform rightController;
    private Transform leftController;
    private ConstellationDrawingController drawing;
    private CelestialMissionController missions;
    private GameObject banner;

    /// <summary>
    /// Records a headset panel: <paramref name="root"/> is its world-space canvas and
    /// <paramref name="content"/> the card inside it whose size and position count. Registering
    /// costs nothing in the headset, where nothing reads the list.
    /// </summary>
    public static void Register(RectTransform root, RectTransform content, VrPanelSlot slot)
    {
        if (root == null)
        {
            return;
        }

        Panels.RemoveAll(entry => entry.Root == null || entry.Root == root);
        Panels.Add(new Entry { Root = root, Content = content != null ? content : root, Slot = slot });
    }

    /// <summary>Switches the preview and reloads the scene so every panel is built again.</summary>
    public static void Toggle()
    {
        VrRuntime.SetDesktopPreviewRequested(!VrRuntime.DesktopPreviewRequested);
        Debug.Log(VrRuntime.DesktopPreview
            ? "Simulador VR: los menús del visor, en la ventana Game."
            : "Vista de escritorio.");
        if (Application.isPlaying)
        {
            Scene scene = SceneManager.GetActiveScene();
            SceneManager.LoadScene(scene.path);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (!Application.isEditor)
        {
            return;
        }

        SceneManager.sceneLoaded += (scene, mode) => AttachToMainCamera();
        AttachToMainCamera();
    }

    private static void AttachToMainCamera()
    {
        if (VrRuntime.IsActive)
        {
            return;
        }

        Camera mainCamera = Camera.main;
        if (mainCamera != null && mainCamera.GetComponent<VrDesktopPreview>() == null)
        {
            mainCamera.gameObject.AddComponent<VrDesktopPreview>();
        }
    }

    private void Awake()
    {
        viewCamera = GetComponent<Camera>();
        drawing = GetComponent<ConstellationDrawingController>();
        missions = GetComponent<CelestialMissionController>();
    }

    private void Start()
    {
        if (!VrRuntime.DesktopPreview)
        {
            return;
        }

        handStatus = VrHandStatusLabel.Create(null, transform);
        if (VrRuntime.DesktopPreviewFlat)
        {
            handStatus.Pin();
            Register((RectTransform)handStatus.transform, handStatus.Card, VrPanelSlot.HandStatus);
        }
        else if (viewCamera != null)
        {
            // The Meta rig's controller models stay at the eyes on a desktop; the simulator holds
            // them in the hands instead (they are found by name, so any rig without them is fine).
            rightController = FindChild(viewCamera.transform.root, "RightControllerAnchor");
            leftController = FindChild(viewCamera.transform.root, "LeftControllerAnchor");
            viewCamera.fieldOfView = SimulatedFieldOfView;
            // As in the headset (VrRigController): a panel held close, or the card above the
            // hand, must not be cut by the near plane.
            viewCamera.nearClipPlane = Mathf.Min(viewCamera.nearClipPlane, 0.05f);
        }

        banner = BuildBanner(VrRuntime.DesktopPreviewFlat ? FlatBannerText : BannerText);
    }

    private void OnDestroy()
    {
        if (handStatus != null)
        {
            Destroy(handStatus.gameObject);
        }

        if (banner != null)
        {
            Destroy(banner);
        }
    }

    private void Update()
    {
        if (KeyPressed(false))
        {
            Toggle();
        }
        else if (VrRuntime.DesktopPreview && KeyPressed(true))
        {
            ToggleFlat();
        }
    }

    /// <summary>Switches the simulator between the headset's layout and the flat one, and reloads the scene.</summary>
    public static void ToggleFlat()
    {
        VrRuntime.SetDesktopPreviewFlat(!VrRuntime.DesktopPreviewFlat);
        Debug.Log(VrRuntime.DesktopPreviewFlat
            ? "Simulador VR en vista plana: cada menú en su rincón de la ventana Game."
            : "Simulador VR: los menús donde estarían en el visor.");
        if (Application.isPlaying)
        {
            Scene scene = SceneManager.GetActiveScene();
            SceneManager.LoadScene(scene.path);
        }
    }

    private void LateUpdate()
    {
        if (!VrRuntime.DesktopPreview || viewCamera == null)
        {
            return;
        }

        if (handStatus != null)
        {
            handStatus.UpdateFromGame(drawing, missions);
        }

        if (!VrRuntime.DesktopPreviewFlat)
        {
            // As in the headset: every panel places itself around the head; only the hands are
            // simulated, holding the controllers and the card that rides above the right one.
            Transform head = viewCamera.transform;
            VrFloatingMenu.TryGetHeadYaw(head.rotation, out float yaw);
            Quaternion body = Quaternion.Euler(0f, yaw, 0f);
            Quaternion grip = body * Quaternion.Euler(15f, 0f, 0f);
            Vector3 rightHand = head.position + body * SimulatedHand;
            Vector3 leftHand = head.position + body * new Vector3(-SimulatedHand.x, SimulatedHand.y, SimulatedHand.z);
            if (rightController != null)
            {
                rightController.SetPositionAndRotation(rightHand, grip);
            }

            if (leftController != null)
            {
                leftController.SetPositionAndRotation(leftHand, grip);
            }

            if (handStatus != null)
            {
                handStatus.Follow(new Ray(rightHand, body * Quaternion.Euler(-20f, 0f, 0f) * Vector3.forward), true);
            }

            return;
        }

        for (int index = Panels.Count - 1; index >= 0; index--)
        {
            Entry entry = Panels[index];
            if (entry.Root == null || entry.Content == null)
            {
                Panels.RemoveAt(index);
                continue;
            }

            if (entry.Root.gameObject.activeInHierarchy && entry.Root.gameObject.scene.isLoaded)
            {
                Place(viewCamera, entry);
            }
        }
    }

    /// <summary>
    /// Region of the view for <paramref name="slot"/>, in viewport units (0 to 1 from the bottom
    /// left), and which point of the card sits on the matching point of the region: (0, 1) puts
    /// the card's top-left corner on the region's top-left corner.
    /// </summary>
    public static Rect RegionFor(VrPanelSlot slot, out Vector2 alignment)
    {
        switch (slot)
        {
            case VrPanelSlot.Title:
                alignment = new Vector2(0.5f, 0.5f);
                return new Rect(0.22f, 0.16f, 0.56f, 0.68f);
            case VrPanelSlot.StarCard:
                alignment = new Vector2(1f, 1f);
                return new Rect(0.75f, 0.32f, 0.24f, 0.6f);
            case VrPanelSlot.ConstellationCard:
                alignment = new Vector2(0f, 1f);
                return new Rect(0.01f, 0.08f, 0.25f, 0.84f);
            case VrPanelSlot.HandStatus:
                alignment = new Vector2(1f, 0f);
                return new Rect(0.75f, 0.03f, 0.24f, 0.26f);
            case VrPanelSlot.Completion:
                alignment = new Vector2(0.5f, 1f);
                return new Rect(0.28f, 0.5f, 0.44f, 0.48f);
            default:
                alignment = new Vector2(0.5f, 0f);
                return new Rect(0.27f, 0.02f, 0.46f, 0.46f);
        }
    }

    /// <summary>
    /// Puts the panel parallel to the screen, <see cref="PanelDistanceMeters"/> ahead, scaled so
    /// its card fills the region's width (or height, if that is the tighter fit).
    /// </summary>
    public static void Place(Camera camera, RectTransform root, RectTransform content, VrPanelSlot slot)
    {
        Place(camera, new Entry { Root = root, Content = content, Slot = slot });
    }

    private static void Place(Camera camera, Entry entry)
    {
        Vector2 size = entry.Content.rect.size;
        if (size.x < 1f || size.y < 1f)
        {
            return;
        }

        float viewHeight = 2f * PanelDistanceMeters * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float viewWidth = viewHeight * camera.aspect;
        Rect region = RegionFor(entry.Slot, out Vector2 alignment);
        float metersPerUnit = Mathf.Min(region.width * viewWidth / size.x, region.height * viewHeight / size.y);

        Vector2 anchor = new Vector2(region.x + alignment.x * region.width, region.y + alignment.y * region.height);
        Vector2 centre = anchor + new Vector2(
            (0.5f - alignment.x) * size.x * metersPerUnit / viewWidth,
            (0.5f - alignment.y) * size.y * metersPerUnit / viewHeight);

        Transform eye = camera.transform;
        Vector3 centreWorld = eye.position
                              + eye.forward * PanelDistanceMeters
                              + eye.right * ((centre.x - 0.5f) * viewWidth)
                              + eye.up * ((centre.y - 0.5f) * viewHeight);

        // The card's centre in the canvas's own units, which do not depend on its current scale.
        Vector3 contentCentre = entry.Root.InverseTransformPoint(entry.Content.TransformPoint(entry.Content.rect.center));
        contentCentre.z = 0f;

        Transform parent = entry.Root.parent;
        float parentScale = parent != null ? Mathf.Max(1e-6f, parent.lossyScale.x) : 1f;
        entry.Root.localScale = Vector3.one * (metersPerUnit / parentScale);
        entry.Root.rotation = eye.rotation;
        entry.Root.position = centreWorld - eye.rotation * (contentCentre * metersPerUnit);
    }

    private static GameObject BuildBanner(string message)
    {
        GameObject canvasObject = new GameObject("VR 2D Preview Banner", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Text text = UiTheme.CreateText("Banner", canvasObject.transform, 18, FontStyle.Normal, UiTheme.MutedColor, TextAnchor.UpperCenter);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -6f);
        rect.sizeDelta = new Vector2(-40f, 28f);
        text.text = message;
        return canvasObject;
    }

    private static Transform FindChild(Transform root, string name)
    {
        if (root == null)
        {
            return null;
        }

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
            {
                return child;
            }
        }

        return null;
    }

    /// <summary>F2 (the simulator) or, with <paramref name="flat"/>, F3 (its flat layout) this frame.</summary>
    private static bool KeyPressed(bool flat)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            return flat ? keyboard.f3Key.wasPressedThisFrame : keyboard.f2Key.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(flat ? KeyCode.F3 : KeyCode.F2);
#else
        return false;
#endif
    }
}
