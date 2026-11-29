using System.Collections.Generic;
using System.Globalization;
using Samaz.Observatory.Astronomy;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using UnityEngine.UI;

/// <summary>How <see cref="LocalSkyTestHud"/> shows its controls.</summary>
public enum TestHudPresentation
{
    /// <summary>Floating menu in the headset (and in the Editor's 2D preview), corner panels on a desktop screen.</summary>
    Automatica,
    /// <summary>Corner panels of a screen overlay.</summary>
    Pantalla,
    /// <summary>The headset's floating menu, also on a desktop so it can be checked without a headset.</summary>
    MenuFlotante
}

/// <summary>
/// Controls reserved for the TEST scene: observer heading and location, curated city presets,
/// sky toggles and the first gaze-mission loop. On a desktop they are two corner panels of a
/// screen overlay. In the headset the same controls form one floating menu
/// (<see cref="VrFloatingMenu"/>) that the Touch controller's beam presses. Both layouts have
/// a close button; the left controller's menu button, or M on a keyboard, opens them again.
/// </summary>
[DisallowMultipleComponent]
public sealed partial class LocalSkyTestHud : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private LocalSkyController localSkyController;
    [SerializeField] private CelestialMissionController missionController;
    [SerializeField] private ConstellationOverlayRenderer constellationOverlayRenderer;
    [SerializeField] private ConstellationArtRenderer constellationArtRenderer;
    [SerializeField] private StarDetailController starDetailController;
    [SerializeField] private ConstellationDrawingController constellationDrawingController;
    [SerializeField] private SkyCultureController skyCultureController;
    [SerializeField] private SkyBackgroundRenderer skyBackgroundRenderer;
    [SerializeField] private Camera targetCamera;

    [Header("Presentación")]
    [Tooltip("Automática: menú flotante en el visor y paneles en pantalla en el escritorio. 'Menú flotante' lo muestra también en el escritorio, para revisarlo sin visor.")]
    [SerializeField] private TestHudPresentation presentation = TestHudPresentation.Automatica;
    [Tooltip("Ancho del menú flotante. A 0.8 m de los ojos, 0.62 m ocupan unos 42° de la vista.")]
    [SerializeField, Range(0.3f, 1.2f)] private float menuWidthMeters = 0.62f;
    [Tooltip("La tecla M muestra u oculta el menú.")]
    [SerializeField] private bool enableToggleKey = true;

    [Header("Actualización")]
    [SerializeField, Min(0.02f)] private float refreshIntervalSeconds = 0.1f;

    [Header("Menú generado en la escena")]
    [Tooltip("El menú flotante guardado en la escena (SAMAZ ▸ Escenas ▸ Generar paneles editables). Si existe se usa tal cual, con los cambios hechos en el Editor; si no, se construye al ejecutar.")]
    [SerializeField] private GameObject canvasObject;

    // References into the menu. They are saved with the scene when the menu is generated there,
    // so a generated menu works without being rebuilt.
    [SerializeField, HideInInspector] private List<LocationButton> locationButtons = new List<LocationButton>();
    [SerializeField, HideInInspector] private Text headingText;
    [SerializeField, HideInInspector] private Text locationText;
    [SerializeField, HideInInspector] private Text missionTitleText;
    [SerializeField, HideInInspector] private Text missionInstructionText;
    [SerializeField, HideInInspector] private Text missionStatusText;
    [SerializeField, HideInInspector] private Text constellationDrawingStatusText;
    [SerializeField, HideInInspector] private Image missionProgressFill;
    [SerializeField, HideInInspector] private Text missionNextLabel;
    [SerializeField, HideInInspector] private ControlButton starZoomControl;
    [SerializeField, HideInInspector] private ControlButton linesControl;
    [SerializeField, HideInInspector] private ControlButton artControl;
    [SerializeField, HideInInspector] private ControlButton drawingControl;
    [SerializeField, HideInInspector] private ControlButton hintControl;
    [SerializeField, HideInInspector] private ControlButton cultureControl;
    [SerializeField, HideInInspector] private ControlButton atmosphereControl;
    [SerializeField, HideInInspector] private ControlButton groundControl;
    [SerializeField, HideInInspector] private bool canvasIsFloating;
    private HudStyle style = HudStyle.Screen;
    private bool adopted;
    private float nextRefreshTime;
    private float nextReferenceSearchTime;

    // Last values written to the labels. Text only changes, and the canvas only rebuilds, when
    // the state behind it changes; formatted strings are not rebuilt ten times a second.
    private int shownHeadingUnits = int.MinValue;
    private int shownAltitudeUnits = int.MinValue;
    private bool shownHasLocation;
    private GeoCoordinate shownLocation;
    private string shownLinesMode = Unset;
    private string shownLinesSuffix = Unset;
    private string shownCultureName = Unset;
    private string shownDrawingName = Unset;
    private float shownProgress = -1f;

    // Plain grey on purpose: this is a developer overlay, not the final XR interface.
    private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.6f);
    private static readonly Color FloatingPanelColor = new Color(0.02f, 0.03f, 0.05f, 0.88f);
    private static readonly Color SubPanelColor = new Color(1f, 1f, 1f, 0.05f);
    private static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.12f);
    // Properties, not fields: the palette may change before the HUD is built.
    private static Color TextColor => UiTheme.TextColor;
    private static Color MutedTextColor => UiTheme.MutedColor;
    private static Color ProgressColor => UiTheme.Accent;

    private const float ReferenceSearchSeconds = 1f;
    // Never a real label, so the first refresh always writes one.
    private const string Unset = "\u0000";

    /// <summary>False while the player has closed the menu.</summary>
    public bool HudVisible => canvasObject != null && canvasObject.activeSelf;

    private void Awake()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EnsureReferences();
        BuildHud();
    }

    private void OnEnable()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EnsureReferences();
        BuildHud();
        RefreshHud();
    }

    private void OnDestroy()
    {
        if (canvasObject != null)
        {
            Destroy(canvasObject);
        }
    }

    private void OnValidate()
    {
        refreshIntervalSeconds = Mathf.Max(0.02f, refreshIntervalSeconds);
    }

    public void SetHudVisible(bool value)
    {
        if (canvasObject == null || canvasObject.activeSelf == value)
        {
            return;
        }

        canvasObject.SetActive(value);
        if (value)
        {
            // Nothing is refreshed while hidden, so the labels catch up before the first frame.
            EnsureReferences();
            RefreshHud();
        }
    }

    public void ToggleHud()
    {
        SetHudVisible(!HudVisible);
    }

    /// <summary>The menu's close button.</summary>
    public void CloseHud()
    {
        SetHudVisible(false);
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        HandleToggleKey();
        if (!HudVisible || Time.unscaledTime < nextRefreshTime)
        {
            return;
        }

        nextRefreshTime = Time.unscaledTime + refreshIntervalSeconds;
        EnsureReferences();
        RefreshHud();
    }

    private bool UsesFloatingMenu()
    {
        return presentation == TestHudPresentation.MenuFlotante
               || presentation == TestHudPresentation.Automatica && VrRuntime.UsesHeadsetUi;
    }

    private void BuildHud()
    {
        if (canvasObject != null)
        {
            // A menu saved in the scene (or built earlier) is used as it is.
            if (!adopted)
            {
                AdoptExistingMenu();
            }

            return;
        }

        bool floating = UsesFloatingMenu();
        style = floating ? HudStyle.Floating : HudStyle.Screen;
        canvasIsFloating = floating;
        locationButtons.Clear();
        pages.Clear();
        pageTabs.Clear();
        missionStepButtons.Clear();
        canvasObject = new GameObject("Local Sky Test HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        if (floating)
        {
            BuildFloatingMenu();
        }
        else
        {
            BuildScreenPanels();
        }

        adopted = true;
    }

    /// <summary>
    /// Takes the menu generated into the scene: what is not saved with it (the camera it faces,
    /// the dial's event, the 2D preview) is set up again; texts and buttons stay as edited.
    /// </summary>
    private void AdoptExistingMenu()
    {
        adopted = true;
        style = canvasIsFloating ? HudStyle.Floating : HudStyle.Screen;
        WireClock();
        if (canvasIsFloating)
        {
            canvasObject.GetComponent<Canvas>().worldCamera = targetCamera;
            VrFloatingMenu menu = canvasObject.GetComponent<VrFloatingMenu>();
            if (menu == null)
            {
                menu = canvasObject.AddComponent<VrFloatingMenu>();
            }

            menu.Initialize(targetCamera, menuWidthMeters);
            Transform panel = canvasObject.transform.Find("Floating Menu Panel");
            VrDesktopPreview.Register((RectTransform)canvasObject.transform, panel != null ? (RectTransform)panel : null, VrPanelSlot.Menu);
            ShowPage(0);
        }
        else
        {
            VrRuntime.AdoptHud(canvasObject, targetCamera);
        }
    }

    /// <summary>
    /// Builds the floating menu into the scene (SceneUiBaker) and returns it, or null when the
    /// scene already has one. The caller saves the scene.
    /// </summary>
    public GameObject BakeIntoScene(Transform parent)
    {
        if (canvasObject != null)
        {
            return null;
        }

        EnsureReferences();
        BuildHud();
        canvasObject.transform.SetParent(parent, true);
        return canvasObject;
    }

    // ───────────────────────────── Screen layout (desktop) ─────────────────────────────

    private void BuildScreenPanels()
    {
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildOrientationPanel(canvasObject.transform);
        BuildScreenControlsPanel(canvasObject.transform);
        // Only reached in the headset when the screen layout was chosen explicitly.
        VrRuntime.AdoptHud(canvasObject, targetCamera);
    }

    private void BuildOrientationPanel(Transform canvasTransform)
    {
        const float Width = 260f;
        float padding = style.Padding;
        RectTransform panel = CreatePanel(
            "Observer Reference Panel",
            canvasTransform,
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(-16f, -16f),
            new Vector2(Width + padding * 2f, 108f),
            PanelColor
        );
        UiTheme.StylePanel(panel.GetComponent<Image>(), style.PanelRadius);

        Text title = CreateText("Title", panel, style.TitleSize, FontStyle.Bold, TextAnchor.UpperLeft, UiTheme.TitleColor);
        SetTopRect(title.rectTransform, padding, 10f, Width, 22f);
        title.text = "Cámara";

        // The heading changes with every head movement; on its own canvas it does not make the
        // rest of the HUD rebuild.
        headingText = CreateText("Heading", CreateDynamicLayer(panel), style.TextSize, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
        SetTopRect(headingText.rectTransform, padding, 34f, Width, 34f);

        locationText = CreateText("Location", panel, style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(locationText.rectTransform, padding, 70f, Width, 32f);
    }

    private void BuildScreenControlsPanel(Transform canvasTransform)
    {
        const float MissionHeight = 236f;
        float padding = style.Padding;
        float width = style.ColumnWidth;
        IReadOnlyList<BuiltInSkyLocationDefinition> locations = BuiltInSkyLocations.All;
        float locationsTop = 40f;
        float controlsTop = locationsTop + locations.Count * style.RowStep + 8f;
        float clockTop = controlsTop + SkyControlCount(true) * style.RowStep + 4f;
        float statusTop = clockTop + 22f + style.RowStep;
        float missionTop = statusTop + 38f;

        RectTransform panel = CreatePanel(
            "Local Sky Test Controls",
            canvasTransform,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(16f, -16f),
            new Vector2(width + padding * 2f, missionTop + MissionHeight + padding),
            PanelColor
        );
        UiTheme.StylePanel(panel.GetComponent<Image>(), style.PanelRadius);

        Text title = CreateText("Title", panel, style.TitleSize, FontStyle.Bold, TextAnchor.UpperLeft, UiTheme.TitleColor);
        SetTopRect(title.rectTransform, padding, 10f, width - 40f, 22f);
        title.text = "UbicacionesTest";

        const float CloseSize = 26f;
        CreateCloseButton("×", panel, padding + width - CloseSize, 8f, CloseSize, CloseSize);

        BuildLocationButtons(panel, padding, locationsTop, width);
        BuildSkyControls(panel, padding, controlsTop, width, true);
        BuildScreenClock(panel, padding, clockTop, width);

        RectTransform dynamicLayer = CreateDynamicLayer(panel);
        constellationDrawingStatusText = CreateText("Constellation Drawing Status", dynamicLayer, style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(constellationDrawingStatusText.rectTransform, padding, statusTop, width, 32f);

        RectTransform missionPanel = CreateTopPanel("Mission Panel", panel, padding, missionTop, width, MissionHeight, SubPanelColor);
        UiTheme.StyleInset(missionPanel.GetComponent<Image>(), style.InsetRadius);
        BuildMissionSection(
            missionPanel,
            width,
            "C líneas, B dibujos, J zoom, H ayuda, V cielo, M menú\nClic en una estrella: unir · Retroceso: deshacer\nPanel: T pestaña, G fijar, N escuchar");
    }

    // ───────────────────────────── Floating menu (headset) ─────────────────────────────

    private static readonly string[] PageNames = { "Misión", "Cielo", "Lugar", "Hora", "Controles" };
    private static readonly UiIcon[] PageIcons = { UiIcon.Star, UiIcon.Constellation, UiIcon.Pin, UiIcon.Clock, UiIcon.Gamepad };
    [SerializeField, HideInInspector] private Image missionKindIcon;
    [SerializeField, HideInInspector] private ConstellationThumbnail missionPicture;
    [SerializeField, HideInInspector] private GameObject missionPictureFrame;
    private int shownPictureMission = -1;
    private StellarVaultRenderer vaultRenderer;
    [SerializeField, HideInInspector] private List<GameObject> pages = new List<GameObject>();
    [SerializeField, HideInInspector] private List<Button> pageTabs = new List<Button>();
    [SerializeField, HideInInspector] private Text missionChapterText;

    /// <summary>
    /// One card, one thing at a time: a title with a big close button, five tabs (the mission,
    /// the sky switches, the place, the hour, the controls) and the page of the chosen tab, with letters
    /// large enough to read at arm's length in the headset.
    /// </summary>
    private void BuildFloatingMenu()
    {
        const float Width = 1240f;
        const float HeaderHeight = 84f;
        const float TabsHeight = 78f;
        const float PageHeight = 470f;
        float padding = style.Padding;
        float tabsTop = padding + HeaderHeight + 14f;
        float pageTop = tabsTop + TabsHeight + 26f;
        float height = pageTop + PageHeight + padding;
        float pageWidth = Width - padding * 2f;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 90;
        RectTransform root = (RectTransform)canvasObject.transform;
        root.sizeDelta = new Vector2(Width, height);

        RectTransform panel = CreatePanel(
            "Floating Menu Panel",
            root,
            Vector2.zero,
            Vector2.one,
            new Vector2(0.5f, 0.5f),
            Vector2.zero,
            Vector2.zero,
            FloatingPanelColor
        );
        UiTheme.StylePanel(panel.GetComponent<Image>(), style.PanelRadius);
        // The whole panel stops the beam: a trigger press between two buttons must not select
        // the star hidden behind the menu.
        panel.GetComponent<Image>().raycastTarget = true;

        // Three dots on top say "this can be moved" (grip on the menu with the controller).
        Image grip = UiTheme.CreateIcon(panel, UiIcon.Grip, 48f, new Color(1f, 1f, 1f, 0.3f));
        SetTopRect(grip.rectTransform, (Width - 48f) * 0.5f, 6f, 48f, 30f);
        Image titleIcon = UiTheme.CreateIcon(panel, UiIcon.Star, 58f, UiTheme.Accent);
        SetTopRect(titleIcon.rectTransform, padding + 8f, padding + (HeaderHeight - 58f) * 0.5f, 58f, 58f);
        Text title = CreateText("Title", panel, style.TitleSize, FontStyle.Bold, TextAnchor.MiddleLeft, UiTheme.TitleColor);
        SetTopRect(title.rectTransform, padding + 82f, padding, 800f, HeaderHeight);
        title.text = "Observatorio";

        CreateCloseButton("×", panel, Width - padding - HeaderHeight, padding, HeaderHeight, HeaderHeight);

        const float TabGap = 16f;
        float tabWidth = (pageWidth - TabGap * (PageNames.Length - 1)) / PageNames.Length;
        for (int index = 0; index < PageNames.Length; index++)
        {
            int page = index;
            Button tab = CreateButton(PageNames[index], panel, padding + index * (tabWidth + TabGap), tabsTop, tabWidth, TabsHeight, TextAnchor.MiddleCenter);
            tab.gameObject.name = $"Tab {PageNames[index]}";
            UiBinding.OnClick(tab, ShowPage, page);
            UiTheme.AddIconToButton(tab, PageIcons[index], 34f, 10f);
            pageTabs.Add(tab);
        }

        BuildFloatingMissionPage(CreatePage("Page Misión", panel, padding, pageTop, pageWidth, PageHeight), pageWidth, PageHeight);
        BuildFloatingSkyPage(CreatePage("Page Cielo", panel, padding, pageTop, pageWidth, PageHeight), pageWidth, PageHeight);
        BuildFloatingPlacePage(CreatePage("Page Lugar", panel, padding, pageTop, pageWidth, PageHeight), pageWidth);
        BuildFloatingTimePage(CreatePage("Page Hora", panel, padding, pageTop, pageWidth, PageHeight), pageWidth, PageHeight);
        BuildFloatingControlsPage(CreatePage("Page Controles", panel, padding, pageTop, pageWidth, PageHeight), pageWidth);
        ShowPage(0);

        VrFloatingMenu menu = canvasObject.AddComponent<VrFloatingMenu>();
        menu.Initialize(targetCamera, menuWidthMeters);
        VrDesktopPreview.Register(root, panel, VrPanelSlot.Menu);
    }

    private RectTransform CreatePage(string name, RectTransform parent, float left, float top, float width, float height)
    {
        GameObject pageObject = new GameObject(name, typeof(RectTransform));
        pageObject.transform.SetParent(parent, false);
        RectTransform rect = pageObject.GetComponent<RectTransform>();
        SetTopRect(rect, left, top, width, height);
        pages.Add(pageObject);
        return rect;
    }

    public void ShowPage(int page)
    {
        // A tab always opens its page as it starts: the mission, not the list of acts.
        HideActs();
        for (int index = 0; index < pages.Count; index++)
        {
            pages[index].SetActive(index == page);
        }

        for (int index = 0; index < pageTabs.Count; index++)
        {
            SetButtonLook(pageTabs[index], index == page);
        }
    }

    private void BuildFloatingMissionPage(RectTransform page, float width, float height)
    {
        RectTransform missionPanel = CreateTopPanel("Mission Panel", page, 0f, 0f, width, height, SubPanelColor);
        UiTheme.StyleInset(missionPanel.GetComponent<Image>(), style.InsetRadius);
        RectTransform missionView = CreateStretchedLayer("Mission View", missionPanel);
        missionMainView = missionView.gameObject;
        const float Inset = 34f;
        float inner = width - Inset * 2f;

        const float ModeWidth = 330f;
        const float IconSize = 52f;
        const float PictureSize = 200f;
        missionChapterText = CreateText("Mission Chapter", missionView, style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(missionChapterText.rectTransform, Inset, 24f, inner - ModeWidth - 20f, 38f);
        // What kind of mission it is, at a glance: a star, a constellation, a culture's sun…
        missionKindIcon = UiTheme.CreateIcon(missionView, UiIcon.Star, IconSize, UiTheme.Accent);
        SetTopRect(missionKindIcon.rectTransform, Inset, 64f, IconSize, IconSize);
        missionTitleText = CreateText("Mission Title", missionView, style.TitleSize - 4, FontStyle.Bold, TextAnchor.UpperLeft, UiTheme.Accent);
        SetTopRect(missionTitleText.rectTransform, Inset + IconSize + 14f, 62f, inner - ModeWidth - 34f - IconSize, 56f);
        // The figure to find, in a box, as it looks on the sky right now.
        missionPicture = ConstellationThumbnail.CreateFramed(missionView, PictureSize);
        missionPictureFrame = missionPicture.transform.parent.parent.gameObject;
        SetTopRect((RectTransform)missionPictureFrame.transform, Inset + inner - PictureSize, 100f, PictureSize, PictureSize);
        missionPictureFrame.SetActive(false);
        // Missions or free exploration: in the missions every figure stays hidden until it is found.
        Button modeButton = CreateButton(ExploreLabel, missionView, Inset + inner - ModeWidth, 20f, ModeWidth, 64f, TextAnchor.MiddleCenter);
        modeButton.gameObject.name = "Mode Button";
        UiBinding.OnClick(modeButton, ToggleMissionMode);
        missionModeControl = new ControlButton(modeButton, modeButton.GetComponentInChildren<Text>(true));
        missionInstructionText = CreateText("Mission Instruction", missionView, style.TextSize, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
        SetTopRect(missionInstructionText.rectTransform, Inset, 124f, inner - PictureSize - 24f, 128f);

        // Status and progress change while the player holds a star in view.
        RectTransform dynamicLayer = CreateDynamicLayer(missionView);
        missionStatusText = CreateText("Mission Status", dynamicLayer, style.SmallSize, FontStyle.Italic, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(missionStatusText.rectTransform, Inset, 256f, inner - PictureSize - 24f, 72f);
        RectTransform progressBackground = CreateTopPanel("Mission Progress Background", dynamicLayer, Inset, 334f, inner, 14f, UiTheme.ProgressTrack);
        UiTheme.MakeRounded(progressBackground.GetComponent<Image>(), 7f);
        progressBackground.GetComponent<Image>().color = UiTheme.ButtonIdle;
        missionProgressFill = CreatePanel(
            "Mission Progress Fill",
            progressBackground,
            new Vector2(0f, 0f),
            new Vector2(0f, 1f),
            new Vector2(0f, 0.5f),
            Vector2.zero,
            Vector2.zero,
            ProgressColor
        ).GetComponent<Image>();
        UiTheme.MakeRounded(missionProgressFill, 7f);

        const float ButtonGap = 20f;
        float thirdWidth = (inner - ButtonGap * 2f) / 3f;
        float buttonsTop = height - Inset - style.RowHeight;
        Button previousButton = CreateButton("Anterior", missionView, Inset, buttonsTop, thirdWidth, style.RowHeight, TextAnchor.MiddleCenter);
        UiBinding.OnClick(previousButton, SelectPreviousMission);
        Button nextButton = CreateButton("Siguiente", missionView, Inset + thirdWidth + ButtonGap, buttonsTop, thirdWidth, style.RowHeight, TextAnchor.MiddleCenter);
        UiBinding.OnClick(nextButton, SelectNextMission);
        missionNextLabel = nextButton.GetComponentInChildren<Text>(true);
        missionStepButtons.Add(previousButton);
        missionStepButtons.Add(nextButton);
        // The acts: the general and Greek ones and the Mexican ones, chosen from their own view.
        Button actsButton = CreateButton("Actos", missionView, Inset + (thirdWidth + ButtonGap) * 2f, buttonsTop, thirdWidth, style.RowHeight, TextAnchor.MiddleCenter);
        actsButton.gameObject.name = "Acts Button";
        UiBinding.OnClick(actsButton, ShowActs);
        UiTheme.AddIconToButton(actsButton, UiIcon.Constellation, 34f, 10f);

        RectTransform actsView = CreateStretchedLayer("Mission Acts", missionPanel);
        missionActsView = actsView.gameObject;
        BuildActsView(actsView, width, height, Inset);
        missionActsView.SetActive(false);
    }

    /// <summary>
    /// The list of acts: a title with "Empezar de nuevo" and "Volver", then one button per act,
    /// the general and Greek ones on the left and the Mexican ones on the right, each with its
    /// number, its title and how many of its missions are done.
    /// </summary>
    private void BuildActsView(RectTransform view, float width, float height, float inset)
    {
        actButtons.Clear();
        actTitleTexts.Clear();
        actNumberTexts.Clear();
        actCountTexts.Clear();
        float inner = width - inset * 2f;
        const float HeaderTop = 20f;
        const float HeaderHeight = 64f;
        const float BackWidth = 220f;
        const float RestartWidth = 390f;
        Text title = CreateText("Acts Title", view, style.TitleSize - 4, FontStyle.Bold, TextAnchor.MiddleLeft, UiTheme.Accent);
        SetTopRect(title.rectTransform, inset, HeaderTop, inner - BackWidth - RestartWidth - 40f, HeaderHeight);
        title.text = "Elige un acto";
        Button restartButton = CreateButton(RestartLabel, view, inset + inner - BackWidth - RestartWidth - 20f, HeaderTop, RestartWidth, HeaderHeight, TextAnchor.MiddleCenter);
        restartButton.gameObject.name = "Restart Button";
        UiBinding.OnClick(restartButton, RequestRestartMissions);
        missionRestartControl = new ControlButton(restartButton, restartButton.GetComponentInChildren<Text>(true));
        Button backButton = CreateButton("Volver", view, inset + inner - BackWidth, HeaderTop, BackWidth, HeaderHeight, TextAnchor.MiddleCenter);
        backButton.gameObject.name = "Back Button";
        UiBinding.OnClick(backButton, HideActs);

        int count = missionController != null ? missionController.ActCount : 0;
        List<int> general = new List<int>();
        List<int> mexican = new List<int>();
        for (int act = 0; act < count; act++)
        {
            (missionController.ActIsMexican(act) ? mexican : general).Add(act);
        }

        // Two rows; the general acts take as many columns as they need, the Mexican ones the rest.
        const float Gap = 12f;
        const float GroupGap = 34f;
        int generalColumns = Mathf.Max(1, Mathf.CeilToInt(general.Count / 2f));
        int mexicanColumns = mexican.Count > 0 ? Mathf.CeilToInt(mexican.Count / 2f) : 0;
        int columns = generalColumns + mexicanColumns;
        float usable = inner - Gap * (columns - 1) - (mexicanColumns > 0 ? GroupGap - Gap : 0f);
        float cellWidth = usable / Mathf.Max(1, columns);
        float labelTop = HeaderTop + HeaderHeight + 10f;
        float labelHeight = style.SmallSize + 10f;
        float gridTop = labelTop + labelHeight + 6f;
        float cellHeight = (height - inset - gridTop - Gap) * 0.5f;

        Text generalLabel = CreateText("General Acts Label", view, style.SmallSize, FontStyle.Normal, TextAnchor.MiddleLeft, MutedTextColor);
        SetTopRect(generalLabel.rectTransform, inset, labelTop, generalColumns * (cellWidth + Gap), labelHeight);
        generalLabel.text = "El cielo de todos y los mitos griegos";
        float mexicanLeft = inset + generalColumns * (cellWidth + Gap) - Gap + GroupGap;
        if (mexicanColumns > 0)
        {
            Text mexicanLabel = CreateText("Mexican Acts Label", view, style.SmallSize, FontStyle.Normal, TextAnchor.MiddleLeft, MutedTextColor);
            SetTopRect(mexicanLabel.rectTransform, mexicanLeft, labelTop, mexicanColumns * (cellWidth + Gap), labelHeight);
            mexicanLabel.text = "El cielo de México";
        }

        for (int act = 0; act < count; act++)
        {
            bool isMexican = missionController.ActIsMexican(act);
            List<int> group = isMexican ? mexican : general;
            int place = group.IndexOf(act);
            int column = place / 2;
            int row = place % 2;
            float left = (isMexican ? mexicanLeft : inset) + column * (cellWidth + Gap);
            float top = gridTop + row * (cellHeight + Gap);
            BuildActButton(view, act, isMexican, left, top, cellWidth, cellHeight);
        }
    }

    private void BuildActButton(RectTransform parent, int act, bool isMexican, float left, float top, float width, float height)
    {
        Button button = CreateButton(string.Empty, parent, left, top, width, height, TextAnchor.UpperLeft);
        button.gameObject.name = $"Act {act + 1}";
        UiBinding.OnClick(button, ChooseAct, act);
        const float Pad = 14f;
        Text number = button.GetComponentInChildren<Text>(true);
        number.gameObject.name = "Number";
        number.fontSize = style.SmallSize;
        number.fontStyle = FontStyle.Bold;
        number.alignment = TextAnchor.UpperLeft;
        number.rectTransform.anchorMin = new Vector2(0f, 1f);
        number.rectTransform.anchorMax = new Vector2(1f, 1f);
        number.rectTransform.pivot = new Vector2(0.5f, 1f);
        number.rectTransform.offsetMin = new Vector2(Pad, -style.SmallSize - 14f);
        number.rectTransform.offsetMax = new Vector2(-Pad - 40f, -8f);
        Image icon = UiTheme.CreateIcon(button.transform, isMexican ? UiIcon.Sun : UiIcon.Constellation, 34f, TextColor);
        icon.gameObject.name = "Icon Act";
        SetTopRect(icon.rectTransform, width - Pad - 34f, 10f, 34f, 34f);

        Text actTitle = CreateText("Title", button.transform, style.SmallSize - 3, FontStyle.Bold, TextAnchor.MiddleLeft, TextColor);
        SetTopRect(actTitle.rectTransform, Pad, style.SmallSize + 14f, width - Pad * 2f, height - (style.SmallSize + 14f) - style.SmallSize - 12f);
        actTitle.resizeTextForBestFit = true;
        actTitle.resizeTextMinSize = Mathf.Max(10, style.SmallSize - 10);
        actTitle.resizeTextMaxSize = style.SmallSize - 3;
        Text countText = CreateText("Count", button.transform, style.SmallSize - 5, FontStyle.Normal, TextAnchor.LowerLeft, MutedTextColor);
        SetTopRect(countText.rectTransform, Pad, height - style.SmallSize - 10f, width - Pad * 2f, style.SmallSize);
        actButtons.Add(button);
        actNumberTexts.Add(number);
        actTitleTexts.Add(actTitle);
        actCountTexts.Add(countText);
        shownActsSignature = null;
    }

    [SerializeField, HideInInspector] private GameObject missionMainView;
    [SerializeField, HideInInspector] private GameObject missionActsView;
    [SerializeField, HideInInspector] private List<Button> actButtons = new List<Button>();
    [SerializeField, HideInInspector] private List<Text> actNumberTexts = new List<Text>();
    [SerializeField, HideInInspector] private List<Text> actTitleTexts = new List<Text>();
    [SerializeField, HideInInspector] private List<Text> actCountTexts = new List<Text>();
    private string shownActsSignature;

    /// <summary>The "Actos" button: the list of acts takes the mission's place on the page.</summary>
    public void ShowActs()
    {
        if (missionActsView == null)
        {
            return;
        }

        ShowPage(0);
        missionActsView.SetActive(true);
        if (missionMainView != null)
        {
            missionMainView.SetActive(false);
        }

        shownActsSignature = null;
        RefreshActs();
    }

    /// <summary>The acts view's "Volver": back to the active mission.</summary>
    public void HideActs()
    {
        if (missionActsView != null)
        {
            missionActsView.SetActive(false);
        }

        if (missionMainView != null)
        {
            missionMainView.SetActive(true);
        }
    }

    /// <summary>An act's button: <paramref name="act"/> counted from 0, as in the mission file.</summary>
    public void ChooseAct(int act)
    {
        missionController?.SelectAct(act);
        HideActs();
        RefreshHud();
    }

    /// <summary>Numbers, titles, done counts and the open act on the act buttons, when they change.</summary>
    private void RefreshActs()
    {
        if (missionController == null || missionActsView == null || !missionActsView.activeInHierarchy || !missionController.HasMission)
        {
            return;
        }

        System.Text.StringBuilder signature = new System.Text.StringBuilder();
        signature.Append(missionController.ActiveActIndex).Append('|');
        for (int act = 0; act < missionController.ActCount; act++)
        {
            signature.Append(missionController.ActCompletedCount(act)).Append(',');
        }

        string current = signature.ToString();
        if (current == shownActsSignature)
        {
            return;
        }

        shownActsSignature = current;
        for (int index = 0; index < actButtons.Count; index++)
        {
            bool exists = index < missionController.ActCount;
            actButtons[index].gameObject.SetActive(exists);
            if (!exists)
            {
                continue;
            }

            bool open = index == missionController.ActiveActIndex;
            int done = missionController.ActCompletedCount(index);
            int total = missionController.ActMissionCount(index);
            Text title = index < actTitleTexts.Count ? actTitleTexts[index] : null;
            Text number = index < actNumberTexts.Count ? actNumberTexts[index] : null;
            Text countText = index < actCountTexts.Count ? actCountTexts[index] : null;
            UiTheme.SetButtonState(actButtons[index], open, title);
            Color words = open ? UiTheme.TextOnGold : TextColor;
            if (number != null)
            {
                number.text = CelestialMissionController.ActLabel(index);
                number.color = words;
            }

            if (title != null)
            {
                title.text = missionController.ActTitle(index);
            }

            if (countText != null)
            {
                // Short: the cells are narrow and the letters stay big.
                countText.text = done >= total ? "¡Completo!" : $"{done} de {total}";
                countText.color = open ? UiTheme.TextOnGold : MutedTextColor;
            }
        }
    }

    private static RectTransform CreateStretchedLayer(string name, RectTransform parent)
    {
        GameObject layer = new GameObject(name, typeof(RectTransform));
        layer.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)layer.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    private const string RestartLabel = "Empezar de nuevo";
    private const string RestartConfirmLabel = "Sí, borrar todo";
    private const float RestartConfirmSeconds = 4f;
    [SerializeField, HideInInspector] private ControlButton missionRestartControl;
    private float restartConfirmUntil = -1f;

    /// <summary>
    /// Erases the mission progress for the next child. The first press only asks (the button
    /// turns to the accent and says "Sí, borrar todo" for a few seconds); the second one erases.
    /// </summary>
    public void RequestRestartMissions()
    {
        if (Time.unscaledTime > restartConfirmUntil)
        {
            restartConfirmUntil = Time.unscaledTime + RestartConfirmSeconds;
            RefreshRestartButton();
            return;
        }

        restartConfirmUntil = -1f;
        missionController?.ResetProgress();
        RefreshHud();
    }

    private const string ExploreLabel = "Explorar libre";
    private const string BackToMissionsLabel = "Volver a misiones";
    [SerializeField, HideInInspector] private List<Button> missionStepButtons = new List<Button>();
    [SerializeField, HideInInspector] private ControlButton missionModeControl;

    /// <summary>The kind icon and, for missions about a figure, the figure in its box.</summary>
    private void RefreshMissionPicture(CelestialMissionDefinition mission)
    {
        if (missionKindIcon == null || shownPictureMission == missionController.ActiveMissionIndex)
        {
            return;
        }

        shownPictureMission = missionController.ActiveMissionIndex;
        switch (mission.targetKind)
        {
            case CelestialMissionTargetKind.Star:
            case CelestialMissionTargetKind.Zoom:
                missionKindIcon.sprite = UiTheme.Icon(UiIcon.Star);
                break;
            case CelestialMissionTargetKind.Culture:
                missionKindIcon.sprite = UiTheme.Icon(UiIcon.Sun);
                break;
            case CelestialMissionTargetKind.Learn:
                missionKindIcon.sprite = UiTheme.Icon(UiIcon.Sparkle);
                break;
            case CelestialMissionTargetKind.Time:
                missionKindIcon.sprite = UiTheme.Icon(UiIcon.Clock);
                break;
            default:
                missionKindIcon.sprite = UiTheme.Icon(UiIcon.Constellation);
                break;
        }

        string code = mission.constellationCode?.Trim() ?? string.Empty;
        int highlight = 0;
        if ((mission.targetKind == CelestialMissionTargetKind.Star || mission.targetKind == CelestialMissionTargetKind.Zoom)
            && mission.hipId > 0 && vaultRenderer != null && vaultRenderer.TryGetStarByHipId(mission.hipId, out StellarVaultRenderer.StarInfo star))
        {
            code = star.Constellation?.Trim() ?? string.Empty;
            highlight = mission.hipId;
        }

        bool shown = code.Length > 0 && code != "*" && missionPicture.Show(code, vaultRenderer, highlight);
        missionPictureFrame.SetActive(shown);
    }

    public void ToggleMissionMode()
    {
        if (missionController != null)
        {
            missionController.SetMissionMode(!missionController.MissionModeActive);
        }

        RefreshHud();
    }

    private void RefreshRestartButton()
    {
        bool asking = Time.unscaledTime <= restartConfirmUntil;
        SetControl(missionRestartControl, asking ? RestartConfirmLabel : RestartLabel, asking);
    }

    /// <summary>The sky switches, two per row; the tracing game reports under them.</summary>
    private void BuildFloatingSkyPage(RectTransform page, float width, float height)
    {
        const float Gap = 24f;
        float column = (width - Gap) * 0.5f;
        float right = column + Gap;
        float step = style.RowStep;
        linesControl = CreateControl("Líneas", page, 0f, 0f, column, CycleConstellationMode);
        artControl = CreateControl("Dibujos", page, right, 0f, column, ToggleConstellationArt);
        cultureControl = CreateControl("Cielo", page, 0f, step, column, CycleSkyCulture);
        drawingControl = CreateControl("Dibujar", page, right, step, column, ToggleConstellationDrawing);
        hintControl = CreateControl("Ayuda", page, 0f, step * 2f, column, ToggleConstellationHardMode);
        starZoomControl = CreateControl("Zoom estrella", page, right, step * 2f, column, ToggleStarZoom);
        atmosphereControl = CreateControl("Aire", page, 0f, step * 3f, column, ToggleAtmosphere);
        groundControl = CreateControl("Suelo", page, right, step * 3f, column, ToggleGround);

        float statusTop = step * 4f + 10f;
        constellationDrawingStatusText = CreateText("Constellation Drawing Status", CreateDynamicLayer(page), style.SmallSize, FontStyle.Italic, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(constellationDrawingStatusText.rectTransform, 8f, statusTop, width - 16f, height - statusTop);
    }

    /// <summary>Where the sky is seen from, and the places to choose, two per row.</summary>
    private void BuildFloatingPlacePage(RectTransform page, float width)
    {
        locationText = CreateText("Location", page, style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(locationText.rectTransform, 8f, 0f, width - 16f, 40f);
        const float Gap = 24f;
        float column = (width - Gap) * 0.5f;
        IReadOnlyList<BuiltInSkyLocationDefinition> locations = BuiltInSkyLocations.All;
        for (int index = 0; index < locations.Count; index++)
        {
            BuiltInSkyLocationDefinition definition = locations[index];
            float left = index % 2 == 0 ? 0f : column + Gap;
            float top = 50f + index / 2 * style.RowStep;
            Button button = CreateButton(definition.DisplayName, page, left, top, column, style.RowHeight, TextAnchor.MiddleCenter);
            UiBinding.OnClick(button, SelectLocationIndex, index);
            locationButtons.Add(new LocationButton(index, button));
        }
    }

    /// <summary>Each controller's buttons, one per line.</summary>
    private void BuildFloatingControlsPage(RectTransform page, float width)
    {
        const float Gap = 40f;
        float column = (width - Gap) * 0.5f;
        CreateControlsColumn(page, VrRuntime.LeftControllerName, VrRuntime.LeftControllerLegend, 0f, column);
        CreateControlsColumn(page, VrRuntime.RightControllerName, VrRuntime.RightControllerLegend, column + Gap, column);
    }

    private void CreateControlsColumn(RectTransform page, string controller, string[] legend, float left, float width)
    {
        Text header = CreateText(controller, page, style.TextSize, FontStyle.Bold, TextAnchor.UpperLeft, UiTheme.Accent);
        SetTopRect(header.rectTransform, left + 8f, 0f, width, 46f);
        header.text = controller;

        System.Text.StringBuilder lines = new System.Text.StringBuilder();
        foreach (string line in legend)
        {
            foreach (string item in line.Split('·'))
            {
                if (lines.Length > 0)
                {
                    lines.Append('\n');
                }

                lines.Append(item.Trim());
            }
        }

        Text body = CreateText(controller + " Buttons", page, style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
        SetTopRect(body.rectTransform, left + 8f, 58f, width - 16f, 400f);
        body.lineSpacing = 1.25f;
        body.text = lines.ToString();
    }

    // ───────────────────────────── Shared sections ─────────────────────────────

    private void BuildLocationButtons(RectTransform parent, float left, float top, float width)
    {
        IReadOnlyList<BuiltInSkyLocationDefinition> locations = BuiltInSkyLocations.All;
        for (int index = 0; index < locations.Count; index++)
        {
            BuiltInSkyLocationDefinition definition = locations[index];
            Button button = CreateButton(definition.DisplayName, parent, left, top + index * style.RowStep, width, style.RowHeight, TextAnchor.MiddleLeft);

            UiBinding.OnClick(button, SelectLocationIndex, index);
            locationButtons.Add(new LocationButton(index, button));
        }
    }

    private static int SkyControlCount(bool pairShortControls)
    {
        return pairShortControls ? 6 : 8;
    }

    /// <summary>
    /// The sky toggles. On the screen the short ones share a row (Líneas | Dibujos, Cielo | Aire);
    /// in the headset every control gets a full row, which is easier to hit with the beam.
    /// </summary>
    private void BuildSkyControls(RectTransform parent, float left, float top, float width, bool pairShortControls)
    {
        const float PairedWidth = 96f;
        float step = style.RowStep;
        float height = style.RowHeight;
        float wide = pairShortControls ? width - PairedWidth - 4f : width;
        float pairedLeft = left + width - PairedWidth;

        if (pairShortControls)
        {
            starZoomControl = CreateControl("Zoom estrella", parent, left, top, width, ToggleStarZoom);
            top += step;
        }

        linesControl = CreateControl("Líneas", parent, left, top, wide, CycleConstellationMode);
        if (pairShortControls)
        {
            artControl = CreateControl("Dibujos", parent, pairedLeft, top, PairedWidth, ToggleConstellationArt);
        }
        else
        {
            top += step;
            artControl = CreateControl("Dibujos", parent, left, top, width, ToggleConstellationArt);
        }

        top += step;
        if (pairShortControls)
        {
            drawingControl = CreateControl("Dibujar", parent, left, top, width, ToggleConstellationDrawing);
            top += step;
            hintControl = CreateControl("Ayuda", parent, left, top, width, ToggleConstellationHardMode);
            top += step;
        }

        cultureControl = CreateControl("Cielo", parent, left, top, wide, CycleSkyCulture);
        if (pairShortControls)
        {
            atmosphereControl = CreateControl("Aire", parent, pairedLeft, top, PairedWidth, ToggleAtmosphere);
        }
        else
        {
            top += step;
            atmosphereControl = CreateControl("Aire", parent, left, top, width, ToggleAtmosphere);
        }

        top += step;
        groundControl = CreateControl("Suelo", parent, left, top, width, ToggleGround);

        if (!pairShortControls)
        {
            top += step;
            starZoomControl = CreateControl("Zoom estrella", parent, left, top, width, ToggleStarZoom);
            top += step;
            drawingControl = CreateControl("Dibujar", parent, left, top, width, ToggleConstellationDrawing);
            top += step;
            hintControl = CreateControl("Ayuda", parent, left, top, width, ToggleConstellationHardMode);
        }
    }

    /// <param name="controlsHint">Keyboard help at the bottom of the panel; null leaves room for the drawing status instead.</param>
    private void BuildMissionSection(RectTransform missionPanel, float panelWidth, string controlsHint)
    {
        bool screen = controlsHint != null;
        float inset = screen ? 8f : 18f;
        float innerWidth = panelWidth - inset * 2f;
        float scale = style.RowHeight / HudStyle.Screen.RowHeight;
        float top = inset;

        if (screen)
        {
            // In the headset the column's own "Misión" title stands above the panel instead.
            Text missionHeader = CreateText("Mission Header", missionPanel, style.TextSize, FontStyle.Bold, TextAnchor.UpperLeft, MutedTextColor);
            SetTopRect(missionHeader.rectTransform, inset, top, innerWidth, 18f);
            missionHeader.text = "Misión";
            top += 20f;
        }

        missionTitleText = CreateText("Mission Title", missionPanel, style.TextSize + 1, FontStyle.Bold, TextAnchor.UpperLeft, TextColor);
        SetTopRect(missionTitleText.rectTransform, inset, top, innerWidth, 20f * scale);
        top += 22f * scale;

        missionInstructionText = CreateText("Mission Instruction", missionPanel, style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        // A line for the chapter and the count, then the instruction.
        float instructionHeight = screen ? 60f : 150f;
        SetTopRect(missionInstructionText.rectTransform, inset, top, innerWidth, instructionHeight);
        top += instructionHeight + 2f;

        // Status and progress change while the player holds a star in view.
        RectTransform dynamicLayer = CreateDynamicLayer(missionPanel);
        missionStatusText = CreateText("Mission Status", dynamicLayer, style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
        float statusHeight = screen ? 32f : 64f;
        SetTopRect(missionStatusText.rectTransform, inset, top, innerWidth, statusHeight);
        top += statusHeight + 4f;

        float barHeight = screen ? 5f : 12f;
        RectTransform progressBackground = CreateTopPanel("Mission Progress Background", dynamicLayer, inset, top, innerWidth, barHeight, UiTheme.ProgressTrack);
        UiTheme.MakeRounded(progressBackground.GetComponent<Image>(), barHeight * 0.5f);
        missionProgressFill = CreatePanel(
            "Mission Progress Fill",
            progressBackground,
            new Vector2(0f, 0f),
            new Vector2(0f, 1f),
            new Vector2(0f, 0.5f),
            Vector2.zero,
            Vector2.zero,
            ProgressColor
        ).GetComponent<Image>();
        UiTheme.MakeRounded(missionProgressFill, barHeight * 0.5f);
        top += barHeight + (screen ? 6f : 16f);

        float thirdWidth = (innerWidth - 16f) / 3f;
        Button previousButton = CreateButton("Anterior", missionPanel, inset, top, thirdWidth, style.RowHeight, TextAnchor.MiddleCenter);
        UiBinding.OnClick(previousButton, SelectPreviousMission);
        Button nextButton = CreateButton("Siguiente", missionPanel, inset + thirdWidth + 8f, top, thirdWidth, style.RowHeight, TextAnchor.MiddleCenter);
        UiBinding.OnClick(nextButton, SelectNextMission);
        missionNextLabel = nextButton.GetComponentInChildren<Text>(true);
        missionStepButtons.Add(previousButton);
        missionStepButtons.Add(nextButton);
        Button modeButton = CreateButton("Explorar", missionPanel, inset + (thirdWidth + 8f) * 2f, top, thirdWidth, style.RowHeight, TextAnchor.MiddleCenter);
        modeButton.gameObject.name = "Mode Button";
        UiBinding.OnClick(modeButton, ToggleMissionMode);
        missionModeControl = new ControlButton(modeButton, modeButton.GetComponentInChildren<Text>(true));
        top += style.RowHeight + (screen ? 6f : 22f);

        if (screen)
        {
            Text hint = CreateText("Controls Hint", missionPanel, style.HintSize, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
            SetTopRect(hint.rectTransform, inset, top, innerWidth, 42f);
            hint.text = controlsHint;
            return;
        }

        // In the headset the tracing game reports here, under the mission it belongs to.
        constellationDrawingStatusText = CreateText("Constellation Drawing Status", dynamicLayer, style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(constellationDrawingStatusText.rectTransform, inset, top, innerWidth, Mathf.Max(40f, missionPanel.sizeDelta.y - top - inset));
    }

    // ───────────────────────────── Refresh ─────────────────────────────

    private void RefreshHud()
    {
        if (locationText == null)
        {
            return;
        }

        RefreshOrientation();
        RefreshLocationButtons();
        RefreshStarZoomMode();
        RefreshConstellationOverlay();
        RefreshConstellationArt();
        RefreshConstellationDrawing();
        RefreshConstellationHintMode();
        RefreshSkyCulture();
        RefreshAtmosphere();
        RefreshGround();
        RefreshMission();
        RefreshActs();
        RefreshRestartButton();
        RefreshClock();
    }

    private void RefreshGround()
    {
        string label = skyBackgroundRenderer == null
            ? "Suelo: -"
            : skyBackgroundRenderer.GroundStyle == SkyGroundStyle.Oceano ? "Suelo: mar abierto" : "Suelo: tierra";
        SetControl(groundControl, label, false);
    }

    private void RefreshSkyCulture()
    {
        if (!IsBuilt(cultureControl))
        {
            return;
        }

        string cultureName = skyCultureController != null ? skyCultureController.CultureDisplayName : null;
        if (cultureName != shownCultureName)
        {
            shownCultureName = cultureName;
            cultureControl.Label.text = cultureName != null ? $"Cielo: {cultureName}" : "Cielo: -";
        }
    }

    private void RefreshAtmosphere()
    {
        bool enabled = skyBackgroundRenderer != null && skyBackgroundRenderer.AtmosphereEnabled;
        SetControl(atmosphereControl, skyBackgroundRenderer == null ? "Aire: -" : enabled ? "Aire: sí" : "Aire: no", enabled);
    }

    private void RefreshOrientation()
    {
        if (targetCamera == null)
        {
            if (headingText != null)
            {
                headingText.text = "Sin cámara";
            }

            locationText.text = string.Empty;
            shownHeadingUnits = int.MinValue;
            shownHasLocation = false;
            return;
        }

        Vector3 forward = targetCamera.transform.forward;
        float altitudeDegrees = Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        forward.y = 0f;
        float virtualHeadingDegrees = forward.sqrMagnitude <= 0.0001f
            ? 0f
            : Mathf.Repeat(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg + 360f, 360f);
        float geographicHeadingDegrees = Mathf.Repeat(
            virtualHeadingDegrees - (localSkyController != null ? localSkyController.NorthYawDegrees : 0f),
            360f
        );

        int headingUnits = Mathf.RoundToInt(geographicHeadingDegrees * style.HeadingUnitsPerDegree);
        int altitudeUnits = Mathf.RoundToInt(altitudeDegrees * style.HeadingUnitsPerDegree);
        if (headingText != null && (headingUnits != shownHeadingUnits || altitudeUnits != shownAltitudeUnits))
        {
            shownHeadingUnits = headingUnits;
            shownAltitudeUnits = altitudeUnits;
            headingText.text = string.Format(
                CultureInfo.InvariantCulture,
                style.HeadingFormat,
                geographicHeadingDegrees,
                CompassPoint(geographicHeadingDegrees),
                altitudeDegrees
            );
        }

        if (localSkyController == null || !localSkyController.HasActiveLocation)
        {
            locationText.text = "Sin ubicación";
            shownHasLocation = false;
            return;
        }

        GeoCoordinate location = localSkyController.ActiveLocation;
        if (shownHasLocation && location == shownLocation)
        {
            return;
        }

        shownHasLocation = true;
        shownLocation = location;
        string displayName = BuiltInSkyLocations.TryFindDefinition(location, out BuiltInSkyLocationDefinition definition)
            ? definition.DisplayName
            : "Manual";
        locationText.text = string.Format(
            CultureInfo.InvariantCulture,
            style.LocationFormat,
            displayName,
            FormatLatitude(location.LatitudeDegrees),
            FormatLongitude(location.LongitudeDegrees),
            location.ElevationMeters
        );
    }

    private void RefreshLocationButtons()
    {
        if (localSkyController == null || !localSkyController.HasActiveLocation)
        {
            return;
        }

        GeoCoordinate activeLocation = localSkyController.ActiveLocation;
        for (int index = 0; index < locationButtons.Count; index++)
        {
            LocationButton locationButton = locationButtons[index];
            SetButtonLook(locationButton.Button, locationButton.Definition.Coordinate == activeLocation);
        }
    }

    private void RefreshMission()
    {
        if (missionTitleText == null || missionInstructionText == null || missionStatusText == null || missionProgressFill == null)
        {
            return;
        }

        if (missionController == null || !missionController.HasMission)
        {
            missionTitleText.text = "Sin misiones";
            missionInstructionText.text = string.Empty;
            missionStatusText.text = string.Empty;
            SetProgress(0f, ProgressColor);
            return;
        }

        bool exploring = !missionController.MissionModeActive;
        bool screen = missionChapterText == null;
        SetControl(missionModeControl, exploring ? (screen ? "Misiones" : BackToMissionsLabel) : (screen ? "Explorar" : ExploreLabel), exploring);
        foreach (Button stepButton in missionStepButtons)
        {
            stepButton.interactable = !exploring;
        }

        if (exploring)
        {
            missionTitleText.text = "Explorar libre";
            const string ExploreText = "Mira el cielo a tu gusto. En «Cielo» puedes ver todas las constelaciones y sus dibujos. Tus misiones te esperan donde las dejaste.";
            if (missionChapterText != null)
            {
                missionChapterText.text = "Sin misiones activas";
                missionInstructionText.text = ExploreText;
            }
            else
            {
                missionInstructionText.text = ExploreText;
            }

            missionStatusText.text = string.Empty;
            SetProgress(0f, ProgressColor);
            if (missionNextLabel != null)
            {
                missionNextLabel.text = "Siguiente";
            }

            return;
        }

        CelestialMissionDefinition mission = missionController.ActiveMission;
        RefreshMissionPicture(mission);
        // Plain words: the built-in font has no check-mark glyph.
        string done = missionController.IsActiveMissionCompleted ? " (lograda)" : string.Empty;
        missionTitleText.text = mission.title + done;
        string chapter = string.Format(
            CultureInfo.InvariantCulture,
            "{0} · {1}  ·  {2} de {3}",
            CelestialMissionController.ActLabel(missionController.ActiveActIndex),
            missionController.ActiveChapterTitle,
            missionController.ActiveMissionNumberInAct,
            missionController.ActiveActMissionCount);
        if (missionChapterText != null)
        {
            missionChapterText.text = chapter;
            missionInstructionText.text = mission.instruction;
        }
        else
        {
            missionInstructionText.text = chapter + "\n" + mission.instruction;
        }
        missionStatusText.text = missionController.StatusMessage;
        SetProgress(missionController.Progress01, missionController.IsCompleted ? TextColor : ProgressColor);
        if (missionNextLabel != null)
        {
            // Missions open one after another; one whose target is below the horizon can be skipped.
            missionNextLabel.text = missionController.NextPassesOver
                ? "Saltar"
                : missionController.CanSelectNext ? "Siguiente" : "Bloqueada";
        }
    }

    private void RefreshConstellationOverlay()
    {
        if (!IsBuilt(linesControl))
        {
            return;
        }

        string mode = constellationOverlayRenderer != null ? constellationOverlayRenderer.ModeDisplayName : null;
        string suffix = constellationOverlayRenderer != null && constellationOverlayRenderer.Mode == ConstellationOverlayMode.Mission
            ? constellationOverlayRenderer.ActiveConstellationDisplayName
            : string.Empty;
        if (mode == shownLinesMode && suffix == shownLinesSuffix)
        {
            return;
        }

        shownLinesMode = mode;
        shownLinesSuffix = suffix;
        linesControl.Label.text = constellationOverlayRenderer == null
            ? "Líneas: -"
            : string.IsNullOrWhiteSpace(suffix) ? $"Líneas: {mode}" : $"Líneas: {mode} ({suffix})";
    }

    private void RefreshConstellationArt()
    {
        if (constellationArtRenderer == null)
        {
            SetControl(artControl, "Dibujos: -", false);
            return;
        }

        bool artEnabled = constellationArtRenderer.ArtEnabled;
        SetControl(artControl, artEnabled ? "Dibujos: sí" : "Dibujos: no", artEnabled);
    }

    private void RefreshStarZoomMode()
    {
        bool zoomEnabled = starDetailController != null && starDetailController.ZoomEnabled;
        SetControl(starZoomControl, zoomEnabled ? "Zoom estrella: sí" : "Zoom estrella: no", zoomEnabled);
    }

    private void RefreshConstellationDrawing()
    {
        if (!IsBuilt(drawingControl) || constellationDrawingStatusText == null)
        {
            return;
        }

        if (constellationDrawingController == null)
        {
            SetControl(drawingControl, "Dibujar: -", false);
            shownDrawingName = Unset;
            constellationDrawingStatusText.text = string.Empty;
            return;
        }

        if (constellationDrawingController.IsDrawingEnabled)
        {
            string drawingName = constellationDrawingController.ActiveConstellationDisplayName;
            SetControl(drawingControl, drawingName != shownDrawingName ? $"Dibujar: {drawingName}" : null, true);
            shownDrawingName = drawingName;
        }
        else
        {
            SetControl(drawingControl, "Dibujar: no", false);
            shownDrawingName = Unset;
        }

        constellationDrawingStatusText.text = constellationDrawingController.StatusMessage;
        // Failures and completions only get brighter text, no hue.
        constellationDrawingStatusText.color = constellationDrawingController.IsShowingFailure
                                               || constellationDrawingController.IsCompleted
            ? TextColor
            : MutedTextColor;
    }

    private void RefreshConstellationHintMode()
    {
        bool hardMode = constellationDrawingController != null && constellationDrawingController.HardMode;
        SetControl(hintControl, hardMode ? "Ayuda: no" : "Ayuda: sí", !hardMode);
    }

    /// <summary>Saved with a scene, an unused control is an empty object rather than null.</summary>
    private static bool IsBuilt(ControlButton control)
    {
        return control != null && control.Button != null;
    }

    private void SetControl(ControlButton control, string label, bool active)
    {
        if (!IsBuilt(control))
        {
            return;
        }

        if (label != null)
        {
            // Text ignores an identical string, so an unchanged label does not dirty the canvas.
            control.Label.text = label;
        }

        SetButtonLook(control.Button, active);
    }

    /// <summary>
    /// The button's image stays white and the colour block carries the state: idle, active,
    /// hovered by the mouse or the beam, and pressed. Unchanged colours are a no-op.
    /// </summary>
    private void SetButtonLook(Button button, bool active)
    {
        // Glass when off, gold with dark letters when on (UiTheme); a pressed button stays
        // "selected" in the EventSystem and keeps its state colour.
        UiTheme.SetButtonState(button, active, button.GetComponentInChildren<Text>(true));
    }

    private static void StyleDivider(RectTransform divider)
    {
        Image line = divider.GetComponent<Image>();
        line.sprite = UiTheme.DividerSprite;
        line.color = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.5f);
        line.raycastTarget = false;
    }

    // ───────────────────────────── Actions ─────────────────────────────

    /// <summary>A place button: <paramref name="index"/> into BuiltInSkyLocations.All.</summary>
    public void SelectLocationIndex(int index)
    {
        IReadOnlyList<BuiltInSkyLocationDefinition> locations = BuiltInSkyLocations.All;
        if (index >= 0 && index < locations.Count)
        {
            SelectLocation(locations[index].Id);
        }
    }

    private void SelectLocation(BuiltInSkyLocation location)
    {
        if (localSkyController == null)
        {
            return;
        }

        ChangeLocationKeepingClock(location);
        missionController?.ResetActiveMission();
        RefreshHud();
    }

    public void SelectNextMission()
    {
        missionController?.SelectNextMission();
        RefreshHud();
    }

    public void SelectPreviousMission()
    {
        missionController?.SelectPreviousMission();
        RefreshHud();
    }

    public void CycleConstellationMode()
    {
        constellationOverlayRenderer?.CycleVisibilityMode();
        RefreshHud();
    }

    public void ToggleConstellationArt()
    {
        constellationArtRenderer?.ToggleArt();
        RefreshHud();
    }

    public void ToggleStarZoom()
    {
        if (starDetailController != null)
        {
            starDetailController.SetZoomEnabled(!starDetailController.ZoomEnabled);
        }

        RefreshHud();
    }

    public void ToggleConstellationDrawing()
    {
        constellationDrawingController?.ToggleDrawing();
        RefreshHud();
    }

    public void CycleSkyCulture()
    {
        skyCultureController?.CycleCulture();
        RefreshHud();
    }

    public void ToggleGround()
    {
        if (skyBackgroundRenderer != null)
        {
            skyBackgroundRenderer.SetGroundStyle(skyBackgroundRenderer.GroundStyle == SkyGroundStyle.Oceano
                ? SkyGroundStyle.Tierra
                : SkyGroundStyle.Oceano);
        }

        RefreshHud();
    }

    public void ToggleAtmosphere()
    {
        if (skyBackgroundRenderer != null)
        {
            skyBackgroundRenderer.SetAtmosphereEnabled(!skyBackgroundRenderer.AtmosphereEnabled);
        }

        RefreshHud();
    }

    public void ToggleConstellationHardMode()
    {
        if (constellationDrawingController != null)
        {
            constellationDrawingController.SetHardMode(!constellationDrawingController.HardMode);
        }

        RefreshHud();
    }

    private void HandleToggleKey()
    {
        if (!enableToggleKey)
        {
            return;
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        bool readInputSystem = false;
#endif
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            readInputSystem = true;
#endif
            if (keyboard.mKey.wasPressedThisFrame)
            {
                ToggleHud();
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!readInputSystem && Input.GetKeyDown(KeyCode.M))
        {
            ToggleHud();
        }
#endif
    }

    private void SetProgress(float progress, Color color)
    {
        progress = Mathf.Clamp01(progress);
        missionProgressFill.color = color;
        if (Mathf.Abs(progress - shownProgress) < 0.002f)
        {
            return;
        }

        shownProgress = progress;
        missionProgressFill.rectTransform.anchorMax = new Vector2(progress, 1f);
    }

    private void EnsureReferences()
    {
        if (targetCamera == null)
        {
            targetCamera = GetComponent<Camera>();
        }

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (missionController == null)
        {
            missionController = GetComponent<CelestialMissionController>();
        }

        if (starDetailController == null)
        {
            starDetailController = GetComponent<StarDetailController>();
        }

        if (constellationDrawingController == null)
        {
            constellationDrawingController = GetComponent<ConstellationDrawingController>();
        }

        // Scene-wide searches walk every object; a missing component is looked for once a
        // second instead of on every refresh.
        if (Application.isPlaying && Time.unscaledTime < nextReferenceSearchTime)
        {
            return;
        }

        nextReferenceSearchTime = Time.unscaledTime + ReferenceSearchSeconds;

        if (localSkyController == null)
        {
            localSkyController = FindFirstObjectByType<LocalSkyController>();
        }

        if (constellationOverlayRenderer == null)
        {
            constellationOverlayRenderer = FindFirstObjectByType<ConstellationOverlayRenderer>();
        }

        if (constellationArtRenderer == null)
        {
            constellationArtRenderer = FindFirstObjectByType<ConstellationArtRenderer>();
        }

        if (skyCultureController == null)
        {
            skyCultureController = FindAnyObjectByType<SkyCultureController>();
        }

        if (skyBackgroundRenderer == null)
        {
            skyBackgroundRenderer = FindAnyObjectByType<SkyBackgroundRenderer>();
        }

        if (vaultRenderer == null)
        {
            vaultRenderer = FindAnyObjectByType<StellarVaultRenderer>();
        }
    }

    // ───────────────────────────── Builders ─────────────────────────────

    /// <summary>
    /// A nested canvas covering <paramref name="parent"/>. Text that changes several times a
    /// second goes here, so only this small batch is rebuilt instead of the whole HUD.
    /// </summary>
    private static RectTransform CreateDynamicLayer(RectTransform parent)
    {
        GameObject layerObject = new GameObject("Dynamic Text", typeof(RectTransform), typeof(Canvas));
        layerObject.transform.SetParent(parent, false);
        RectTransform rect = layerObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0f, 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    private void CreateCloseButton(string label, RectTransform parent, float left, float top, float width, float height)
    {
        Button button = CreateButton(label, parent, left, top, width, height, TextAnchor.MiddleCenter);
        button.gameObject.name = "Close Button";
        UiBinding.OnClick(button, CloseHud);

        // Centred without the side insets: in the 26-unit screen button they leave no room
        // for the glyph and the text wraps out of sight.
        Text text = button.GetComponentInChildren<Text>(true);
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        if (width <= height)
        {
            // A square icon button: the lone × reads better a little larger than the labels.
            text.fontSize = style.TitleSize + 3;
        }
    }

    private ControlButton CreateControl(string label, RectTransform parent, float left, float top, float width, UnityEngine.Events.UnityAction action)
    {
        Button button = CreateButton(label, parent, left, top, width, style.RowHeight, TextAnchor.MiddleLeft);
        UiBinding.OnClick(button, action);
        return new ControlButton(button, button.GetComponentInChildren<Text>(true));
    }

    private static RectTransform CreateTopPanel(string name, RectTransform parent, float left, float top, float width, float height, Color color)
    {
        return CreatePanel(
            name,
            parent,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(left, -top),
            new Vector2(width, height),
            color
        );
    }

    private static RectTransform CreatePanel(
        string name,
        Transform parent,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPosition,
        Vector2 size,
        Color color)
    {
        GameObject panelObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panelObject.transform.SetParent(parent, false);

        RectTransform rectTransform = panelObject.GetComponent<RectTransform>();
        rectTransform.anchorMin = anchorMin;
        rectTransform.anchorMax = anchorMax;
        rectTransform.pivot = pivot;
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = size;

        Image image = panelObject.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return rectTransform;
    }

    private Button CreateButton(string label, Transform parent, float left, float top, float width, float height, TextAnchor alignment)
    {
        GameObject buttonObject = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        SetTopRect(buttonObject.GetComponent<RectTransform>(), left, top, width, height);

        // White, so the button's colour block alone decides the colour (see SetButtonLook).
        Image background = buttonObject.GetComponent<Image>();
        background.color = Color.white;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.ColorTint;
        // Neither the beam nor the mouse navigates by direction; this skips the neighbour search.
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        // Rounded glass with a fine edge, drawn before the label.
        UiTheme.StyleButton(button, Mathf.Min(style.ButtonRadius, height * 0.5f));

        Text text = CreateText("Label", buttonObject.transform, style.ButtonSize, FontStyle.Normal, alignment, TextColor);
        text.text = label;
        float inset = style.ButtonTextInset;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(inset, 0f);
        text.rectTransform.offsetMax = new Vector2(-inset, 0f);
        return button;
    }

    private static Text CreateText(
        string name,
        Transform parent,
        int fontSize,
        FontStyle fontStyle,
        TextAnchor alignment,
        Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);

        Text text = textObject.GetComponent<Text>();
        text.font = LoadBuiltinFont();
        text.fontSize = fontSize;
        text.fontStyle = fontStyle;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    private static Font cachedFont;

    private static Font LoadBuiltinFont()
    {
        if (cachedFont == null)
        {
            cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (cachedFont == null)
            {
                cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
        }

        return cachedFont;
    }

    private static void SetTopRect(RectTransform rectTransform, float left, float top, float width, float height)
    {
        rectTransform.anchorMin = new Vector2(0f, 1f);
        rectTransform.anchorMax = new Vector2(0f, 1f);
        rectTransform.pivot = new Vector2(0f, 1f);
        rectTransform.anchoredPosition = new Vector2(left, -top);
        rectTransform.sizeDelta = new Vector2(width, height);
    }

    private static readonly string[] CompassPoints = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };

    private static string CompassPoint(float headingDegrees)
    {
        int index = Mathf.RoundToInt(Mathf.Repeat(headingDegrees, 360f) / 45f) % CompassPoints.Length;
        return CompassPoints[index];
    }

    private static string FormatLatitude(double latitudeDegrees)
    {
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0:0.0000}° {1}",
            System.Math.Abs(latitudeDegrees),
            latitudeDegrees >= 0d ? "N" : "S"
        );
    }

    private static string FormatLongitude(double longitudeDegrees)
    {
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0:0.0000}° {1}",
            System.Math.Abs(longitudeDegrees),
            longitudeDegrees >= 0d ? "E" : "O"
        );
    }

    /// <summary>
    /// Sizes in canvas units. The screen layout keeps the original 1920×1080 metrics; the
    /// floating menu is about half a millimetre per unit, so a 26-unit font is ~13 mm tall at
    /// 0.8 m (≈ 0.9°) and a 52-unit button ≈ 2°, a comfortable target for the beam.
    /// </summary>
    private sealed class HudStyle
    {
        public static readonly HudStyle Screen = new HudStyle
        {
            TitleSize = 15,
            TextSize = 13,
            SmallSize = 12,
            ButtonSize = 13,
            HintSize = 11,
            RowHeight = 26f,
            RowStep = 30f,
            Padding = 12f,
            ColumnWidth = 320f,
            ColumnGap = 0f,
            ButtonTextInset = 10f,
            PanelRadius = 12f,
            InsetRadius = 8f,
            ButtonRadius = 7f,
            HeadingUnitsPerDegree = 10f,
            HeadingFormat = "Rumbo: {0:0.0}° {1}\nAltura: {2:+0.0;-0.0;0.0}°",
            LocationFormat = "{0}\n{1}, {2}, {3:0} m",
            BeamHover = false
        };

        public static readonly HudStyle Floating = new HudStyle
        {
            TitleSize = 48,
            TextSize = 33,
            SmallSize = 29,
            ButtonSize = 33,
            HintSize = 28,
            RowHeight = 74f,
            RowStep = 86f,
            Padding = 40f,
            ColumnWidth = 380f,
            ColumnGap = 24f,
            ButtonTextInset = 26f,
            PanelRadius = 48f,
            InsetRadius = 30f,
            ButtonRadius = 37f,
            HeadingUnitsPerDegree = 1f,
            HeadingFormat = "Rumbo {0:0}° {1}\nAltura {2:+0;-0;0}°",
            LocationFormat = "Estás en {0}",
            BeamHover = true
        };

        public int TitleSize;
        public int TextSize;
        public int SmallSize;
        public int ButtonSize;
        public int HintSize;
        public float RowHeight;
        public float RowStep;
        public float Padding;
        public float ColumnWidth;
        public float ColumnGap;
        public float ButtonTextInset;
        public float PanelRadius;
        public float InsetRadius;
        public float ButtonRadius;
        public float HeadingUnitsPerDegree;
        public string HeadingFormat;
        public string LocationFormat;
        public bool BeamHover;
    }

    [System.Serializable]
    private sealed class ControlButton
    {
        public Button Button;
        public Text Label;

        public ControlButton()
        {
        }

        public ControlButton(Button button, Text label)
        {
            Button = button;
            Label = label;
        }
    }

    [System.Serializable]
    private sealed class LocationButton
    {
        public int LocationIndex;
        public Button Button;

        public LocationButton()
        {
        }

        public LocationButton(int locationIndex, Button button)
        {
            LocationIndex = locationIndex;
            Button = button;
        }

        public BuiltInSkyLocationDefinition Definition => BuiltInSkyLocations.All[LocationIndex];
    }
}
