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
/// The Editor's 2D preview of the headset (<see cref="VrRuntime.DesktopPreview"/>). The panels are
/// built exactly as in the headset; this component, last in every frame, lays each one flat in
/// its own region of the Game view, parallel to the screen one metre in front of the camera, so
/// they read like a 2D layout and the mouse presses their buttons. The sky stays behind them and
/// the desktop camera controls keep working. F2 (or SAMAZ ▸ Vista VR en 2D) switches the preview
/// and reloads the scene, because every panel picks its form when it is built.
/// </summary>
[DefaultExecutionOrder(10000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class VrDesktopPreview : MonoBehaviour
{
    private const float PanelDistanceMeters = 1f;
    private const string BannerText = "Vista VR en 2D: así se ven los menús en el visor (los textos hablan de los mandos).  F2: volver a la vista de escritorio  ·  M: menú";

    private struct Entry
    {
        public RectTransform Root;
        public RectTransform Content;
        public VrPanelSlot Slot;
    }

    private static readonly List<Entry> Panels = new List<Entry>();

    private Camera viewCamera;
    private VrHandStatusLabel handStatus;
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
            ? "Vista VR en 2D: los paneles del visor se muestran planos en la ventana Game."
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
        handStatus.Pin();
        Register((RectTransform)handStatus.transform, handStatus.Card, VrPanelSlot.HandStatus);
        banner = BuildBanner();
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
        if (TogglePressed())
        {
            Toggle();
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

    private static GameObject BuildBanner()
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
        text.text = BannerText;
        return canvasObject;
    }

    private static bool TogglePressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            return keyboard.f2Key.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.F2);
#else
        return false;
#endif
    }
}
