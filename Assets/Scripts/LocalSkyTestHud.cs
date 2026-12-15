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
    [SerializeField, HideInInspector] private ControlButton fpsControl;
    [SerializeField, HideInInspector] private Text placeFactsText;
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

    [SerializeField, HideInInspector] private UiPanelShape menuFolder;
    [SerializeField, HideInInspector] private RectTransform menuCharm;
    [SerializeField, HideInInspector] private UiDrawer actsDrawer;

    // The menu's section tabs stand on its top edge like a folder's; the open one is taller and
    // grows out of the menu itself (UiPanelSilhouette.Carpeta).
    private const float MenuWidth = 1240f;
    private const float MenuTabWidth = 204f;
    private const float MenuTabGap = 10f;
    private const float MenuTabHeight = 86f;
    private const float MenuOpenTabHeight = 100f;
    private const float MenuTabOverlap = 10f;
    private const float MenuTabRadius = 30f;
    private const float MenuTabIcon = 36f;

    /// <summary>
    /// One card, one thing at a time: five section tabs on top (the mission, the sky switches,
    /// the place, the hour, the controls) with a big close button at their end, and the page of
    /// the open tab, with letters large enough to read at arm's length in the headset. The list
    /// of acts is a drawer that slides out of the menu's right side.
    /// </summary>
    private void BuildFloatingMenu()
    {
        const float PageHeight = 470f;
        float padding = style.Padding;
        float pageTop = padding;
        float height = pageTop + PageHeight + padding;
        float pageWidth = MenuWidth - padding * 2f;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 90;
        RectTransform root = (RectTransform)canvasObject.transform;
        root.sizeDelta = new Vector2(MenuWidth, height);

        // First, so they are drawn behind the menu and slide out from under it.
        BuildActsDrawer(root, height);
        BuildDateDrawer(root, height);
        BuildEventsDrawer(root, height);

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
        // A starry folder: the open section's tab is part of its outline, and a shooting star
        // runs around its edge.
        menuFolder = UiTheme.StyleFolder(panel.GetComponent<Image>(), style.PanelRadius);
        // The whole panel stops the beam: a trigger press between two buttons must not select
        // the star hidden behind the menu.
        panel.GetComponent<Image>().raycastTarget = true;

        for (int index = 0; index < PageNames.Length; index++)
        {
            int page = index;
            Button tab = CreateButton(PageNames[index], panel, MenuTabLeft(index), -MenuTabHeight, MenuTabWidth, MenuTabHeight, TextAnchor.LowerCenter);
            tab.gameObject.name = $"Tab {PageNames[index]}";
            UiBinding.OnClick(tab, ShowPage, page);
            UiTheme.StyleSectionTab(tab, MenuTabRadius, false, false);
            UiTheme.AddIconAboveLabel(tab, PageIcons[index], MenuTabIcon);
            pageTabs.Add(tab);
        }

        // The close button ends the row of tabs.
        const float CloseSize = 80f;
        CreateCloseButton("×", panel, MenuWidth - padding - CloseSize, -CloseSize - 8f, CloseSize, CloseSize);

        // A little sparkle sits on the open tab and hops to the next one.
        menuCharm = UiTheme.CreateSparkleCluster(panel, UiIcon.Sparkle, 30f);
        menuCharm.gameObject.name = "Tab Charm";
        menuCharm.anchorMin = menuCharm.anchorMax = new Vector2(0f, 1f);
        menuCharm.gameObject.AddComponent<UiGlide>();

        BuildFloatingMissionPage(CreatePage("Page Misión", panel, padding, pageTop, pageWidth, PageHeight), pageWidth, PageHeight);
        BuildFloatingSkyPage(CreatePage("Page Cielo", panel, padding, pageTop, pageWidth, PageHeight), pageWidth, PageHeight);
        BuildFloatingPlacePage(CreatePage("Page Lugar", panel, padding, pageTop, pageWidth, PageHeight), pageWidth);
        BuildFloatingTimePage(CreatePage("Page Hora", panel, padding, pageTop, pageWidth, PageHeight), pageWidth, PageHeight);
        BuildFloatingControlsPage(CreatePage("Page Controles", panel, padding, pageTop, pageWidth, PageHeight), pageWidth, PageHeight);
        ShowPage(0);

        VrFloatingMenu menu = canvasObject.AddComponent<VrFloatingMenu>();
        menu.Initialize(targetCamera, menuWidthMeters);
        VrDesktopPreview.Register(root, panel, VrPanelSlot.Menu);
    }

    private float MenuTabLeft(int index)
    {
        return style.Padding + index * (MenuTabWidth + MenuTabGap);
    }

    private RectTransform CreatePage(string name, RectTransform parent, float left, float top, float width, float height)
    {
        GameObject pageObject = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup), typeof(UiAppear));
        pageObject.transform.SetParent(parent, false);
        RectTransform rect = pageObject.GetComponent<RectTransform>();
        SetTopRect(rect, left, top, width, height);
        // A page that opens rises a little into place and fades in.
        pageObject.GetComponent<UiAppear>().Initialize(0.985f, 18f, pageObject.GetComponent<CanvasGroup>());
        pages.Add(pageObject);
        return rect;
    }

    public void ShowPage(int page)
    {
        // A tab always opens its page as it starts: the mission, not the list of acts; the
        // calendar belongs to the Hora page.
        HideActs();
        HideCalendar();
        HideEvents();
        for (int index = 0; index < pages.Count; index++)
        {
            pages[index].SetActive(index == page);
        }

        for (int index = 0; index < pageTabs.Count; index++)
        {
            Button tab = pageTabs[index];
            bool open = index == page;
            if (!VrRuntime.UsesHeadsetUi || menuFolder == null)
            {
                SetButtonLook(tab, open);
                continue;
            }

            // The open tab is taller and reaches into the menu, where the folder's own outline
            // draws it; the others stand on the edge, a step back.
            float tabHeight = open ? MenuOpenTabHeight + MenuTabOverlap : MenuTabHeight;
            SetTopRect((RectTransform)tab.transform, MenuTabLeft(index), open ? -MenuOpenTabHeight : -MenuTabHeight, MenuTabWidth, tabHeight);
            Text label = tab.GetComponentInChildren<Text>(true);
            UiTheme.PlaceSectionTabContent(tab, open ? MenuTabOverlap : 0f);
            UiTheme.SetSectionTabState(tab, open, label, false);
        }

        if (menuFolder != null && page >= 0 && page < pageTabs.Count)
        {
            float centre = MenuTabLeft(page) + MenuTabWidth * 0.5f - MenuWidth * 0.5f;
            menuFolder.SetFolderTab(centre, MenuTabWidth, MenuOpenTabHeight, MenuTabRadius);
            if (menuCharm != null)
            {
                UiGlide glide = menuCharm.GetComponent<UiGlide>();
                Vector2 place = new Vector2(MenuTabLeft(page) + MenuTabWidth - 30f, MenuOpenTabHeight + 4f);
                if (glide != null)
                {
                    glide.MoveTo(place);
                }
                else
                {
                    menuCharm.anchoredPosition = place;
                }
            }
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

    }

    /// <summary>
    /// The drawer of acts, behind the menu's right side: a starry card that slides out when
    /// «Actos» is pressed, with a title and «Volver», the general and Greek acts, then the
    /// Mexican ones, two to a row, and «Empezar de nuevo» at the bottom. Each act shows its
    /// numeral, its title and how many of its missions are done.
    /// </summary>
    private void BuildActsDrawer(RectTransform root, float menuHeight)
    {
        const float DrawerWidth = 720f;
        const float Inset = 26f;
        const float HeaderHeight = 62f;
        const float LabelHeight = 38f;
        const float RowHeight = 70f;
        const float Gap = 8f;
        const float FooterHeight = 64f;

        actButtons.Clear();
        actTitleTexts.Clear();
        actNumberTexts.Clear();
        actCountTexts.Clear();
        int count = missionController != null ? missionController.ActCount : 0;
        List<int> general = new List<int>();
        List<int> mexican = new List<int>();
        for (int act = 0; act < count; act++)
        {
            (missionController.ActIsMexican(act) ? mexican : general).Add(act);
        }

        int generalRows = Mathf.Max(1, Mathf.CeilToInt(general.Count / 2f));
        int mexicanRows = Mathf.CeilToInt(mexican.Count / 2f);
        float contentHeight = Inset + HeaderHeight + 12f
                              + LabelHeight + generalRows * (RowHeight + Gap)
                              + (mexicanRows > 0 ? LabelHeight + mexicanRows * (RowHeight + Gap) : 0f)
                              + 8f + FooterHeight + Inset;
        // As tall as the menu with its tabs, its top level with theirs.
        float drawerHeight = Mathf.Max(menuHeight + MenuOpenTabHeight, contentHeight);

        GameObject drawerObject = new GameObject("Mission Acts Drawer", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup), typeof(UiDrawer));
        drawerObject.transform.SetParent(root, false);
        RectTransform drawer = (RectTransform)drawerObject.transform;
        drawer.anchorMin = drawer.anchorMax = new Vector2(1f, 1f);
        drawer.pivot = new Vector2(0f, 1f);
        drawer.sizeDelta = new Vector2(DrawerWidth, drawerHeight);
        // A little deeper than the menu, as if it came out from behind it.
        drawer.localPosition = new Vector3(drawer.localPosition.x, drawer.localPosition.y, 12f);
        Image background = drawerObject.GetComponent<Image>();
        UiTheme.StylePanel(background, style.PanelRadius);
        background.raycastTarget = true;

        float inner = DrawerWidth - Inset * 2f;
        const float BackWidth = 190f;
        Text title = CreateText("Acts Title", drawer, style.TitleSize - 4, FontStyle.Bold, TextAnchor.MiddleLeft, UiTheme.Accent);
        SetTopRect(title.rectTransform, Inset, Inset, inner - BackWidth - 16f, HeaderHeight);
        title.text = "Elige un acto";
        Button backButton = CreateButton("Volver", drawer, Inset + inner - BackWidth, Inset, BackWidth, HeaderHeight, TextAnchor.MiddleCenter);
        backButton.gameObject.name = "Back Button";
        UiBinding.OnClick(backButton, HideActs);

        float cellWidth = (inner - Gap) * 0.5f;
        float top = Inset + HeaderHeight + 12f;
        top = BuildActGroup(drawer, "El cielo de todos y los mitos griegos", general, false, Inset, top, cellWidth, RowHeight, Gap, LabelHeight);
        if (mexican.Count > 0)
        {
            top = BuildActGroup(drawer, "El cielo de México", mexican, true, Inset, top, cellWidth, RowHeight, Gap, LabelHeight);
        }

        Button restartButton = CreateButton(RestartLabel, drawer, Inset, drawerHeight - Inset - FooterHeight, inner, FooterHeight, TextAnchor.MiddleCenter);
        restartButton.gameObject.name = "Restart Button";
        UiBinding.OnClick(restartButton, RequestRestartMissions);
        missionRestartControl = new ControlButton(restartButton, restartButton.GetComponentInChildren<Text>(true));

        actsDrawer = drawerObject.GetComponent<UiDrawer>();
        // Open just right of the menu; hidden, tucked behind it.
        actsDrawer.Initialize(new Vector2(18f, MenuOpenTabHeight), new Vector2(-DrawerWidth, MenuOpenTabHeight));
        missionActsView = drawerObject;
        drawerObject.SetActive(false);
    }

    private float BuildActGroup(RectTransform drawer, string heading, List<int> acts, bool isMexican, float inset, float top, float cellWidth, float rowHeight, float gap, float labelHeight)
    {
        Text label = CreateText(isMexican ? "Mexican Acts Label" : "General Acts Label", drawer, style.SmallSize, FontStyle.Normal, TextAnchor.MiddleLeft, MutedTextColor);
        SetTopRect(label.rectTransform, inset, top, cellWidth * 2f + gap, labelHeight);
        label.text = heading;
        top += labelHeight;
        for (int place = 0; place < acts.Count; place++)
        {
            int column = place % 2;
            int row = place / 2;
            BuildActButton(drawer, acts[place], isMexican, inset + column * (cellWidth + gap), top + row * (rowHeight + gap), cellWidth, rowHeight);
        }

        return top + Mathf.CeilToInt(acts.Count / 2f) * (rowHeight + gap);
    }

    private void BuildActButton(RectTransform parent, int act, bool isMexican, float left, float top, float width, float height)
    {
        Button button = CreateButton(string.Empty, parent, left, top, width, height, TextAnchor.MiddleCenter);
        button.gameObject.name = $"Act {act + 1}";
        UiBinding.OnClick(button, ChooseAct, act);
        const float Pad = 14f;
        const float NumeralWidth = 62f;
        // The act's numeral, big, at the left; its title and count beside it.
        Text number = button.GetComponentInChildren<Text>(true);
        number.gameObject.name = "Number";
        number.fontSize = style.TitleSize - 10;
        number.fontStyle = FontStyle.Bold;
        number.alignment = TextAnchor.MiddleCenter;
        number.rectTransform.anchorMin = new Vector2(0f, 0f);
        number.rectTransform.anchorMax = new Vector2(0f, 1f);
        number.rectTransform.pivot = new Vector2(0f, 0.5f);
        number.rectTransform.offsetMin = new Vector2(Pad - 4f, 6f);
        number.rectTransform.offsetMax = new Vector2(Pad - 4f + NumeralWidth, -4f);
        Image icon = UiTheme.CreateIcon(button.transform, isMexican ? UiIcon.Sun : UiIcon.Constellation, 26f, TextColor);
        icon.gameObject.name = "Icon Act";
        SetTopRect(icon.rectTransform, width - Pad - 26f, 10f, 26f, 26f);

        // The title may take two lines; how many missions are done sits under the icon.
        const float CountWidth = 74f;
        float textLeft = Pad + NumeralWidth;
        Text actTitle = CreateText("Title", button.transform, style.SmallSize - 4, FontStyle.Bold, TextAnchor.MiddleLeft, TextColor);
        SetTopRect(actTitle.rectTransform, textLeft, 5f, width - textLeft - CountWidth - 6f, height - 12f);
        actTitle.resizeTextForBestFit = true;
        actTitle.resizeTextMinSize = Mathf.Max(10, style.SmallSize - 10);
        actTitle.resizeTextMaxSize = style.SmallSize - 4;
        actTitle.lineSpacing = 0.9f;
        Text countText = CreateText("Count", button.transform, style.SmallSize - 7, FontStyle.Normal, TextAnchor.LowerRight, MutedTextColor);
        SetTopRect(countText.rectTransform, width - Pad - CountWidth, height * 0.45f, CountWidth, height * 0.55f - 10f);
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

    /// <summary>The "Actos" button: the drawer of acts slides out of the menu's right side (again: it closes).</summary>
    public void ShowActs()
    {
        if (missionActsView == null)
        {
            return;
        }

        if (actsDrawer != null && actsDrawer.IsOpen && Application.isPlaying)
        {
            HideActs();
            return;
        }

        ShowPage(0);
        HideCalendar();
        HideEvents();
        if (actsDrawer != null)
        {
            actsDrawer.Open();
        }
        else
        {
            missionActsView.SetActive(true);
        }

        shownActsSignature = null;
        RefreshActs();
    }

    /// <summary>The drawer's "Volver": it slides back behind the menu.</summary>
    public void HideActs()
    {
        if (actsDrawer != null)
        {
            actsDrawer.Close();
        }
        else if (missionActsView != null)
        {
            missionActsView.SetActive(false);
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
                number.text = CelestialMissionController.ActNumeral(index);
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
    /// <summary>
    /// The sky's switches as six big tiles, two per row: an icon, what the switch is and how it
    /// is set, and a line on what it does. Only what changes the sky for a child is here: the
    /// tracing hints («Ayuda»), the star zoom and the air (an atmosphere switch) left the page
    /// (exploring, stars always open up close; missions switch on what they need).
    /// </summary>
    private void BuildFloatingSkyPage(RectTransform page, float width, float height)
    {
        const float Gap = 24f;
        const float TileHeight = 116f;
        const float TileStep = TileHeight + 16f;
        float column = (width - Gap) * 0.5f;
        float right = column + Gap;
        linesControl = CreateTile("Líneas", UiIcon.Constellation, "Une las estrellas de cada figura", page, 0f, 0f, column, TileHeight, CycleConstellationMode);
        artControl = CreateTile("Dibujos", UiIcon.Sparkle, "Las figuras dibujadas en el cielo", page, right, 0f, column, TileHeight, ToggleConstellationArt);
        cultureControl = CreateTile("Cultura", UiIcon.Pyramid, "Mira el cielo como otro pueblo", page, 0f, TileStep, column, TileHeight, CycleSkyCulture);
        drawingControl = CreateTile("Dibujar", UiIcon.Pencil, "Traza tú las constelaciones", page, right, TileStep, column, TileHeight, ToggleConstellationDrawing);
        groundControl = CreateTile("Mar", UiIcon.Wave, "El mar refleja el cielo", page, 0f, TileStep * 2f, column, TileHeight, ToggleGround);
        // The headset's frame-rate read-out (VrPerformanceHud), on from the start.
        fpsControl = CreateTile("FPS", UiIcon.Gauge, "Cuadros por segundo del visor", page, right, TileStep * 2f, column, TileHeight, TogglePerformanceReadout);

        float statusTop = TileStep * 2f + TileHeight + 14f;
        constellationDrawingStatusText = CreateText("Constellation Drawing Status", CreateDynamicLayer(page), style.SmallSize, FontStyle.Italic, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(constellationDrawingStatusText.rectTransform, 8f, statusTop, width - 16f, height - statusTop);
    }

    /// <summary>
    /// Where the sky is seen from: the place's name, where it is on the globe and what that means
    /// for the sky (how high the Pole Star stands), then the places in two groups, Mexico first
    /// (Mazatlán, SAMAZ's home, leading) and the world from north to south, three per row, each
    /// with a line on what makes its sky different.
    /// </summary>
    private void BuildFloatingPlacePage(RectTransform page, float width)
    {
        locationText = CreateText("Location", page, style.TextSize + 7, FontStyle.Bold, TextAnchor.UpperLeft, UiTheme.TitleColor);
        SetTopRect(locationText.rectTransform, 8f, 0f, width - 16f, 50f);
        placeFactsText = CreateText("Place Facts", page, style.HintSize - 2, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(placeFactsText.rectTransform, 8f, 54f, width - 16f, 72f);

        IReadOnlyList<BuiltInSkyLocationDefinition> locations = BuiltInSkyLocations.All;
        List<int> mexico = new List<int>();
        List<int> world = new List<int>();
        for (int index = 0; index < locations.Count; index++)
        {
            (IsInMexico(locations[index].Id) ? mexico : world).Add(index);
        }

        mexico.Sort((a, b) => MexicoOrder(locations[a].Id).CompareTo(MexicoOrder(locations[b].Id)));
        world.Sort((a, b) => locations[b].Coordinate.LatitudeDegrees.CompareTo(locations[a].Coordinate.LatitudeDegrees));

        const float Gap = 20f;
        const float RowHeight = 74f;
        float column = (width - Gap * 2f) / 3f;
        float top = 134f;
        CreatePageHeader(page, UiIcon.Pin, "México", top, width);
        top = CreatePlaceRows(page, mexico, top + 40f, column, Gap, RowHeight) + 12f;
        CreatePageHeader(page, UiIcon.Globe, "El mundo, de norte a sur", top, width);
        CreatePlaceRows(page, world, top + 40f, column, Gap, RowHeight);
    }

    private float CreatePlaceRows(RectTransform page, List<int> indices, float top, float column, float gap, float rowHeight)
    {
        const float RowGap = 10f;
        for (int slot = 0; slot < indices.Count; slot++)
        {
            int index = indices[slot];
            BuiltInSkyLocationDefinition definition = BuiltInSkyLocations.All[index];
            float left = slot % 3 * (column + gap);
            float rowTop = top + slot / 3 * (rowHeight + RowGap);
            Button button = CreateButton(definition.ShortName, page, left, rowTop, column, rowHeight, TextAnchor.LowerLeft);
            UiBinding.OnClick(button, SelectLocationIndex, index);
            DressAsTile(button, null, PlaceHint(definition.Id), style.ButtonSize - 3, style.HintSize - 6);
            locationButtons.Add(new LocationButton(index, button));
        }

        int rows = (indices.Count + 2) / 3;
        return top + rows * rowHeight + Mathf.Max(0, rows - 1) * RowGap;
    }

    private void CreatePageHeader(RectTransform page, UiIcon icon, string title, float top, float width)
    {
        Image image = UiTheme.CreateIcon(page, icon, 32f, UiTheme.Accent);
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(8f, -top - 1f);
        Text text = CreateText(title + " Header", page, style.HintSize, FontStyle.Bold, TextAnchor.UpperLeft, UiTheme.Accent);
        text.text = title;
        SetTopRect(text.rectTransform, 50f, top, width - 58f, 36f);
    }

    private static bool IsInMexico(BuiltInSkyLocation id)
    {
        return id == BuiltInSkyLocation.MazatlanMexico || id == BuiltInSkyLocation.GuanajuatoMexico || id == BuiltInSkyLocation.MexicoCityMexico;
    }

    private static int MexicoOrder(BuiltInSkyLocation id)
    {
        return id == BuiltInSkyLocation.MazatlanMexico ? 0 : id == BuiltInSkyLocation.GuanajuatoMexico ? 1 : 2;
    }

    /// <summary>What makes each place's sky different, in a child's words.</summary>
    private static string PlaceHint(BuiltInSkyLocation id)
    {
        switch (id)
        {
            case BuiltInSkyLocation.MazatlanMexico: return "Junto al mar, casa de SAMAZ";
            case BuiltInSkyLocation.GuanajuatoMexico: return "Una ciudad entre montañas";
            case BuiltInSkyLocation.MexicoCityMexico: return "La capital, muy en alto";
            case BuiltInSkyLocation.TromsoNorway: return "Cerca del polo norte";
            case BuiltInSkyLocation.GreenwichUnitedKingdom: return "Donde la longitud es 0°";
            case BuiltInSkyLocation.TokyoJapan: return "Al otro lado del Pacífico";
            case BuiltInSkyLocation.QuitoEcuador: return "Justo en el ecuador";
            case BuiltInSkyLocation.SydneyAustralia: return "El cielo del sur";
            case BuiltInSkyLocation.UshuaiaArgentina: return "En la punta de Sudamérica";
            default: return string.Empty;
        }
    }

    /// <summary>
    /// Where the place is on the globe and what that means for its sky: the Pole Star stands as
    /// high as the place's latitude (it is 0.7° from the pole), and south of the equator it never
    /// rises while the sky's south pole stands that high instead.
    /// </summary>
    private static string PlaceFacts(GeoCoordinate location)
    {
        double latitude = location.LatitudeDegrees;
        double longitude = location.LongitudeDegrees;
        string where = string.Format(
            CultureInfo.InvariantCulture,
            "{0:0.0}° {1} · {2:0.0}° {3} · {4:0} m sobre el mar",
            System.Math.Abs(latitude),
            latitude >= 0d ? "N" : "S",
            System.Math.Abs(longitude),
            longitude >= 0d ? "E" : "O",
            location.ElevationMeters);
        string pole = latitude >= 1d
            ? string.Format(CultureInfo.InvariantCulture, "La Estrella Polar está a {0:0}° de altura, hacia el norte.", latitude)
            : latitude > -1d
                ? "La Estrella Polar se asoma justo en el horizonte, hacia el norte."
                : string.Format(CultureInfo.InvariantCulture, "No se ve la Estrella Polar; el polo sur del cielo está a {0:0}° de altura.", -latitude);
        return where + "\n" + pole;
    }

    /// <summary>
    /// Each controller as a card: its name, then one line per button, the button as a keycap
    /// (round for the letters, as on the controller) and what it does beside it.
    /// </summary>
    private void BuildFloatingControlsPage(RectTransform page, float width, float height)
    {
        const float Gap = 28f;
        float column = (width - Gap) * 0.5f;
        // The same line spacing on both cards, so their rows line up.
        int lines = Mathf.Max(VrRuntime.LeftControllerButtons.Length, VrRuntime.RightControllerButtons.Length);
        CreateControllerCard(page, VrRuntime.LeftControllerName, VrRuntime.LeftControllerButtons, lines, 0f, column, height);
        CreateControllerCard(page, VrRuntime.RightControllerName, VrRuntime.RightControllerButtons, lines, column + Gap, column, height);
    }

    private void CreateControllerCard(RectTransform page, string controller, (string Button, string Action)[] rows, int lines, float left, float width, float height)
    {
        RectTransform card = CreateTopPanel(controller + " Card", page, left, 0f, width, height, Color.white);
        UiTheme.StyleInset(card.GetComponent<Image>(), style.InsetRadius);

        const float Inset = 24f;
        Image icon = UiTheme.CreateIcon(card, UiIcon.Gamepad, 46f, UiTheme.Accent);
        RectTransform iconRect = icon.rectTransform;
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 1f);
        iconRect.pivot = new Vector2(0f, 1f);
        iconRect.anchoredPosition = new Vector2(Inset, -20f);
        Text header = CreateText(controller, card, style.TextSize, FontStyle.Bold, TextAnchor.MiddleLeft, UiTheme.Accent);
        header.text = controller;
        SetTopRect(header.rectTransform, Inset + 62f, 16f, width - Inset * 2f - 62f, 54f);

        const float KeyWidth = 150f;
        const float KeyHeight = 52f;
        const float TextGap = 18f;
        float top = 84f;
        float step = (height - top - 14f) / Mathf.Max(1, lines);
        for (int row = 0; row < rows.Length; row++)
        {
            float rowTop = top + row * step;
            bool letter = rows[row].Button.Length == 1;
            float keyWidth = letter ? KeyHeight : KeyWidth;
            RectTransform key = CreateTopPanel(rows[row].Button + " Key", card, Inset + (KeyWidth - keyWidth) * 0.5f, rowTop + (step - KeyHeight) * 0.5f, keyWidth, KeyHeight, Color.white);
            Image keyImage = key.GetComponent<Image>();
            UiTheme.MakeRaised(keyImage, KeyHeight * 0.5f);
            keyImage.color = UiTheme.ButtonIdle;
            keyImage.raycastTarget = false;
            Text keyLabel = CreateText("Label", key, letter ? 28 : 24, FontStyle.Bold, TextAnchor.MiddleCenter, UiTheme.TextColor);
            keyLabel.text = rows[row].Button;
            RectTransform keyLabelRect = keyLabel.rectTransform;
            keyLabelRect.anchorMin = Vector2.zero;
            keyLabelRect.anchorMax = Vector2.one;
            keyLabelRect.offsetMin = new Vector2(0f, 4f);
            keyLabelRect.offsetMax = Vector2.zero;

            Text action = CreateText(rows[row].Action, card, style.HintSize - 2, FontStyle.Normal, TextAnchor.MiddleLeft, UiTheme.TextColor);
            action.text = rows[row].Action;
            action.resizeTextForBestFit = true;
            action.resizeTextMinSize = 20;
            action.resizeTextMaxSize = style.HintSize - 2;
            float textLeft = Inset + KeyWidth + TextGap;
            SetTopRect(action.rectTransform, textLeft, rowTop, width - textLeft - Inset, step);
        }
    }

    /// <summary>A big switch: <see cref="DressAsTile"/> on a button that runs <paramref name="action"/>.</summary>
    private ControlButton CreateTile(string title, UiIcon icon, string description, RectTransform parent, float left, float top, float width, float height, UnityEngine.Events.UnityAction action)
    {
        Button button = CreateButton(title, parent, left, top, width, height, TextAnchor.LowerLeft);
        UiBinding.OnClick(button, action);
        Text label = button.GetComponentInChildren<Text>(true);
        DressAsTile(button, icon, description, style.ButtonSize, style.HintSize - 4);
        return new ControlButton(button, label);
    }

    /// <summary>
    /// Lays a button out as a tile: an optional icon at the left, its label on the upper line and
    /// a short line on what it does under it, in smaller letters (a child named "Description",
    /// coloured with the label by <see cref="SetButtonLook"/>).
    /// </summary>
    private Text DressAsTile(Button button, UiIcon? icon, string description, int titleSize, int descriptionSize)
    {
        const float Inset = 26f;
        const float IconSize = 58f;
        Text label = button.GetComponentInChildren<Text>(true);
        float textLeft = Inset;
        if (icon.HasValue)
        {
            Image image = UiTheme.CreateIcon(button.transform, icon.Value, IconSize, label.color);
            RectTransform iconRect = image.rectTransform;
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(Inset, 3f);
            textLeft += IconSize + 20f;
        }

        label.fontSize = titleSize;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.LowerLeft;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = Mathf.Max(18, titleSize - 10);
        label.resizeTextMaxSize = titleSize;
        RectTransform labelRect = label.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 0.5f);
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(textLeft, 0f);
        labelRect.offsetMax = new Vector2(-Inset, -6f);

        Text line = CreateText("Description", button.transform, descriptionSize, FontStyle.Normal, TextAnchor.UpperLeft, label.color);
        line.text = description;
        line.horizontalOverflow = HorizontalWrapMode.Wrap;
        line.verticalOverflow = VerticalWrapMode.Truncate;
        RectTransform lineRect = line.rectTransform;
        lineRect.anchorMin = Vector2.zero;
        lineRect.anchorMax = new Vector2(1f, 0.5f);
        lineRect.offsetMin = new Vector2(textLeft, 6f);
        lineRect.offsetMax = new Vector2(-Inset, -4f);
        return line;
    }

    /// <summary>Changes the small line under a tile's label (the «Mar» tile says what it shows).</summary>
    private static void SetTileDescription(ControlButton control, string description)
    {
        if (!IsBuilt(control))
        {
            return;
        }

        Transform child = control.Button.transform.Find("Description");
        if (child != null && child.TryGetComponent(out Text line) && line.text != description)
        {
            line.text = description;
        }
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

    /// <summary>The «Mar» switch: the sea under the sky, or dark ground without reflections.</summary>
    private void RefreshGround()
    {
        bool sea = skyBackgroundRenderer != null && skyBackgroundRenderer.GroundStyle == SkyGroundStyle.Oceano;
        SetControl(groundControl, skyBackgroundRenderer == null ? "Mar: -" : sea ? "Mar: sí" : "Mar: no", sea);
        SetTileDescription(groundControl, sea ? "El mar refleja el cielo" : "Suelo oscuro, sin mar");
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
            cultureControl.Label.text = cultureName != null ? $"Cultura: {cultureName}" : "Cultura: -";
        }
    }

    private void RefreshAtmosphere()
    {
        bool enabled = skyBackgroundRenderer != null && skyBackgroundRenderer.AtmosphereEnabled;
        SetControl(atmosphereControl, skyBackgroundRenderer == null ? "Aire: -" : enabled ? "Aire: sí" : "Aire: no", enabled);
        VrPerformanceHud readout = VrRigController.Current != null ? VrRigController.Current.PerformanceHud : null;
        SetControl(fpsControl, readout == null ? "FPS: -" : readout.Visible ? "FPS: sí" : "FPS: no", readout != null && readout.Visible);
    }

    /// <summary>The «FPS» switch: shows or hides the headset's frame-rate read-out.</summary>
    public void TogglePerformanceReadout()
    {
        VrPerformanceHud readout = VrRigController.Current != null ? VrRigController.Current.PerformanceHud : null;
        if (readout != null)
        {
            readout.SetVisible(!readout.Visible);
        }

        RefreshHud();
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
        if (placeFactsText != null)
        {
            placeFactsText.text = PlaceFacts(location);
        }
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
        Text label = button.GetComponentInChildren<Text>(true);
        UiTheme.SetButtonState(button, active, label);
        // A tile's second line takes its label's colour (thinner and smaller already; any lighter
        // and it faded on a lit tile).
        Transform description = button.transform.Find("Description");
        if (description != null && label != null && description.TryGetComponent(out Text line))
        {
            line.color = label.color;
            line.fontStyle = FontStyle.Normal;
        }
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
