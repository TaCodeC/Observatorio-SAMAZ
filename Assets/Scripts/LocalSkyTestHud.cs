using System.Collections.Generic;
using System.Globalization;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Screen-space controls reserved for the TEST scene. It exposes the current observer heading
/// and location, provides curated city presets, and presents the first gaze-mission loop.
/// This is intentionally separate from the future diegetic VR UI.
/// </summary>
[DisallowMultipleComponent]
public sealed class LocalSkyTestHud : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private LocalSkyController localSkyController;
    [SerializeField] private CelestialMissionController missionController;
    [SerializeField] private ConstellationOverlayRenderer constellationOverlayRenderer;
    [SerializeField] private ConstellationArtRenderer constellationArtRenderer;
    [SerializeField] private StarDetailController starDetailController;
    [SerializeField] private ConstellationDrawingController constellationDrawingController;
    [SerializeField] private Camera targetCamera;

    [Header("Actualización")]
    [SerializeField, Min(0.02f)] private float refreshIntervalSeconds = 0.1f;

    private readonly List<LocationButton> locationButtons = new List<LocationButton>();

    private GameObject canvasObject;
    private Text headingText;
    private Text locationText;
    private Text missionTitleText;
    private Text missionInstructionText;
    private Text missionStatusText;
    private Text constellationModeText;
    private Text constellationArtModeText;
    private Text starZoomModeText;
    private Text constellationDrawingModeText;
    private Text constellationHintModeText;
    private Text constellationDrawingStatusText;
    private Image starZoomModeBackground;
    private Image constellationArtModeBackground;
    private Image constellationDrawingModeBackground;
    private Image constellationHintModeBackground;
    private Image missionProgressFill;
    private float nextRefreshTime;

    // Plain grey on purpose: this is a throwaway developer overlay, not the final XR interface.
    private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.6f);
    private static readonly Color SubPanelColor = new Color(1f, 1f, 1f, 0.05f);
    private static readonly Color TextColor = new Color(0.92f, 0.92f, 0.92f, 1f);
    private static readonly Color MutedTextColor = new Color(0.66f, 0.66f, 0.66f, 1f);
    private static readonly Color ActiveLocationColor = new Color(0.42f, 0.42f, 0.42f, 0.95f);
    private static readonly Color InactiveLocationColor = new Color(0.2f, 0.2f, 0.2f, 0.9f);
    private static readonly Color ProgressColor = new Color(0.78f, 0.78f, 0.78f, 1f);

    private const float PanelPadding = 12f;
    private const float ControlsWidth = 320f;
    private const float RowHeight = 26f;
    private const float RowStep = 30f;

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

    private void Update()
    {
        if (!Application.isPlaying || Time.unscaledTime < nextRefreshTime)
        {
            return;
        }

        nextRefreshTime = Time.unscaledTime + refreshIntervalSeconds;
        EnsureReferences();
        RefreshHud();
    }

    private void BuildHud()
    {
        if (canvasObject != null)
        {
            return;
        }

        canvasObject = new GameObject("Local Sky Test HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildOrientationPanel(canvasObject.transform);
        BuildLocationAndMissionPanel(canvasObject.transform);
    }

    private void BuildOrientationPanel(Transform canvasTransform)
    {
        const float Width = 260f;
        RectTransform panel = CreatePanel(
            "Observer Reference Panel",
            canvasTransform,
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(-16f, -16f),
            new Vector2(Width + PanelPadding * 2f, 108f),
            PanelColor
        );

        Text title = CreateText("Title", panel, 15, FontStyle.Bold, TextAnchor.UpperLeft, TextColor);
        SetTopRect(title.rectTransform, PanelPadding, 10f, Width, 22f);
        title.text = "Cámara";

        headingText = CreateText("Heading", panel, 13, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
        SetTopRect(headingText.rectTransform, PanelPadding, 34f, Width, 34f);

        locationText = CreateText("Location", panel, 12, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(locationText.rectTransform, PanelPadding, 70f, Width, 32f);
    }

    private void BuildLocationAndMissionPanel(Transform canvasTransform)
    {
        const float MissionHeight = 206f;
        const float ArtButtonWidth = 96f;
        IReadOnlyList<BuiltInSkyLocationDefinition> locations = BuiltInSkyLocations.All;
        float locationsTop = 40f;
        float controlsTop = locationsTop + locations.Count * RowStep + 8f;
        float statusTop = controlsTop + 4f * RowStep;
        float missionTop = statusTop + 38f;

        RectTransform panel = CreatePanel(
            "Local Sky Test Controls",
            canvasTransform,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(16f, -16f),
            new Vector2(ControlsWidth + PanelPadding * 2f, missionTop + MissionHeight + PanelPadding),
            PanelColor
        );

        Text title = CreateText("Title", panel, 15, FontStyle.Bold, TextAnchor.UpperLeft, TextColor);
        SetTopRect(title.rectTransform, PanelPadding, 10f, ControlsWidth, 22f);
        title.text = "UbicacionesTest";

        for (int index = 0; index < locations.Count; index++)
        {
            BuiltInSkyLocationDefinition definition = locations[index];
            Button button = CreateRowButton(definition.DisplayName, panel, locationsTop + index * RowStep, out Image background);

            BuiltInSkyLocation locationId = definition.Id;
            button.onClick.AddListener(() => SelectLocation(locationId));
            locationButtons.Add(new LocationButton(definition, background));
        }

        float top = controlsTop;
        Button zoomButton = CreateRowButton("Zoom estrella", panel, top, out starZoomModeBackground);
        starZoomModeText = zoomButton.GetComponentInChildren<Text>(true);
        zoomButton.onClick.AddListener(ToggleStarZoom);
        top += RowStep;

        Button constellationButton = CreateButton(
            "Líneas",
            panel,
            new Vector2(PanelPadding, -top),
            new Vector2(ControlsWidth - ArtButtonWidth - 4f, RowHeight),
            InactiveLocationColor,
            out _
        );
        constellationModeText = constellationButton.GetComponentInChildren<Text>(true);
        constellationButton.onClick.AddListener(CycleConstellationMode);

        Button constellationArtButton = CreateButton(
            "Dibujos",
            panel,
            new Vector2(PanelPadding + ControlsWidth - ArtButtonWidth, -top),
            new Vector2(ArtButtonWidth, RowHeight),
            InactiveLocationColor,
            out constellationArtModeBackground
        );
        constellationArtModeText = constellationArtButton.GetComponentInChildren<Text>(true);
        constellationArtButton.onClick.AddListener(ToggleConstellationArt);
        top += RowStep;

        Button drawingButton = CreateRowButton("Dibujar", panel, top, out constellationDrawingModeBackground);
        constellationDrawingModeText = drawingButton.GetComponentInChildren<Text>(true);
        drawingButton.onClick.AddListener(ToggleConstellationDrawing);
        top += RowStep;

        Button hintButton = CreateRowButton("Ayuda", panel, top, out constellationHintModeBackground);
        constellationHintModeText = hintButton.GetComponentInChildren<Text>(true);
        hintButton.onClick.AddListener(ToggleConstellationHardMode);

        constellationDrawingStatusText = CreateText(
            "Constellation Drawing Status",
            panel,
            12,
            FontStyle.Normal,
            TextAnchor.UpperLeft,
            MutedTextColor
        );
        SetTopRect(constellationDrawingStatusText.rectTransform, PanelPadding, statusTop, ControlsWidth, 32f);

        RectTransform missionPanel = CreatePanel(
            "Mission Panel",
            panel,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(PanelPadding, -missionTop),
            new Vector2(ControlsWidth, MissionHeight),
            SubPanelColor
        );

        const float Inset = 8f;
        float innerWidth = ControlsWidth - Inset * 2f;

        Text missionHeader = CreateText("Mission Header", missionPanel, 13, FontStyle.Bold, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(missionHeader.rectTransform, Inset, 8f, innerWidth, 18f);
        missionHeader.text = "Misión";

        missionTitleText = CreateText("Mission Title", missionPanel, 14, FontStyle.Bold, TextAnchor.UpperLeft, TextColor);
        SetTopRect(missionTitleText.rectTransform, Inset, 28f, innerWidth, 20f);

        missionInstructionText = CreateText("Mission Instruction", missionPanel, 12, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(missionInstructionText.rectTransform, Inset, 50f, innerWidth, 44f);

        missionStatusText = CreateText("Mission Status", missionPanel, 12, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
        SetTopRect(missionStatusText.rectTransform, Inset, 96f, innerWidth, 32f);

        RectTransform progressBackground = CreatePanel(
            "Mission Progress Background",
            missionPanel,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(Inset, -132f),
            new Vector2(innerWidth, 4f),
            new Color(0f, 0f, 0f, 0.5f)
        );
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

        float halfWidth = (innerWidth - 8f) * 0.5f;
        Button previousButton = CreateButton(
            "Anterior",
            missionPanel,
            new Vector2(Inset, -142f),
            new Vector2(halfWidth, RowHeight),
            InactiveLocationColor,
            out _
        );
        previousButton.onClick.AddListener(SelectPreviousMission);

        Button nextButton = CreateButton(
            "Siguiente",
            missionPanel,
            new Vector2(Inset + halfWidth + 8f, -142f),
            new Vector2(halfWidth, RowHeight),
            InactiveLocationColor,
            out _
        );
        nextButton.onClick.AddListener(SelectNextMission);

        Text controlsHint = CreateText("Controls Hint", missionPanel, 11, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(controlsHint.rectTransform, Inset, 174f, innerWidth, 28f);
        controlsHint.text = "C líneas, B dibujos, J zoom, H ayuda\nEspacio/clic fija punto, Retroceso deshace";
    }

    private static Button CreateRowButton(string label, Transform parent, float top, out Image background)
    {
        return CreateButton(
            label,
            parent,
            new Vector2(PanelPadding, -top),
            new Vector2(ControlsWidth, RowHeight),
            InactiveLocationColor,
            out background
        );
    }

    private void RefreshHud()
    {
        if (headingText == null || locationText == null)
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
        RefreshMission();
    }

    private void RefreshOrientation()
    {
        if (targetCamera == null)
        {
            headingText.text = "Sin cámara";
            locationText.text = string.Empty;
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

        headingText.text = string.Format(
            CultureInfo.InvariantCulture,
            "Rumbo: {0:0.0}° {1}\nAltura: {2:+0.0;-0.0;0.0}°",
            geographicHeadingDegrees,
            CompassPoint(geographicHeadingDegrees),
            altitudeDegrees
        );

        if (localSkyController == null || !localSkyController.HasActiveLocation)
        {
            locationText.text = "Sin ubicación";
            return;
        }

        GeoCoordinate location = localSkyController.ActiveLocation;
        string displayName = BuiltInSkyLocations.TryFindDefinition(location, out BuiltInSkyLocationDefinition definition)
            ? definition.DisplayName
            : "Manual";
        locationText.text = string.Format(
            CultureInfo.InvariantCulture,
            "{0}\n{1}, {2}, {3:0} m",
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
            locationButton.Background.color = locationButton.Definition.Coordinate == activeLocation
                ? ActiveLocationColor
                : InactiveLocationColor;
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

        CelestialMissionDefinition mission = missionController.ActiveMission;
        missionTitleText.text = mission.title;
        missionInstructionText.text = mission.instruction;
        missionStatusText.text = missionController.StatusMessage;
        SetProgress(missionController.FocusProgress01, missionController.IsCompleted ? TextColor : ProgressColor);
    }

    private void RefreshConstellationOverlay()
    {
        if (constellationModeText == null)
        {
            return;
        }

        if (constellationOverlayRenderer == null)
        {
            constellationModeText.text = "Líneas: -";
            return;
        }

        string suffix = constellationOverlayRenderer.Mode == ConstellationOverlayMode.Mission
            ? constellationOverlayRenderer.ActiveConstellationDisplayName
            : string.Empty;
        constellationModeText.text = string.IsNullOrWhiteSpace(suffix)
            ? $"Líneas: {constellationOverlayRenderer.ModeDisplayName}"
            : $"Líneas: {constellationOverlayRenderer.ModeDisplayName} ({suffix})";
    }

    private void RefreshConstellationArt()
    {
        if (constellationArtModeText == null)
        {
            return;
        }

        if (constellationArtRenderer == null)
        {
            constellationArtModeText.text = "Dibujos: -";
            return;
        }

        bool artEnabled = constellationArtRenderer.ArtEnabled;
        constellationArtModeText.text = artEnabled ? "Dibujos: sí" : "Dibujos: no";

        if (constellationArtModeBackground != null)
        {
            constellationArtModeBackground.color = artEnabled ? ActiveLocationColor : InactiveLocationColor;
        }
    }

    private void RefreshStarZoomMode()
    {
        if (starZoomModeText == null)
        {
            return;
        }

        bool zoomEnabled = starDetailController != null && starDetailController.ZoomEnabled;
        starZoomModeText.text = zoomEnabled ? "Zoom estrella: sí" : "Zoom estrella: no";

        if (starZoomModeBackground != null)
        {
            starZoomModeBackground.color = zoomEnabled ? ActiveLocationColor : InactiveLocationColor;
        }
    }

    private void RefreshConstellationDrawing()
    {
        if (constellationDrawingModeText == null || constellationDrawingStatusText == null)
        {
            return;
        }

        if (constellationDrawingController == null)
        {
            constellationDrawingModeText.text = "Dibujar: -";
            constellationDrawingStatusText.text = string.Empty;
            return;
        }

        bool isEnabled = constellationDrawingController.IsDrawingEnabled;
        constellationDrawingModeText.text = isEnabled
            ? $"Dibujar: {constellationDrawingController.ActiveConstellationDisplayName}"
            : "Dibujar: no";
        constellationDrawingStatusText.text = constellationDrawingController.StatusMessage;
        // Failures and completions only get brighter text, no hue.
        constellationDrawingStatusText.color = constellationDrawingController.IsShowingFailure
                                               || constellationDrawingController.IsCompleted
            ? TextColor
            : MutedTextColor;

        if (constellationDrawingModeBackground != null)
        {
            constellationDrawingModeBackground.color = isEnabled ? ActiveLocationColor : InactiveLocationColor;
        }
    }

    private void RefreshConstellationHintMode()
    {
        if (constellationHintModeText == null)
        {
            return;
        }

        bool hardMode = constellationDrawingController != null && constellationDrawingController.HardMode;
        constellationHintModeText.text = hardMode ? "Ayuda: no" : "Ayuda: sí";

        if (constellationHintModeBackground != null)
        {
            constellationHintModeBackground.color = hardMode ? InactiveLocationColor : ActiveLocationColor;
        }
    }

    private void SelectLocation(BuiltInSkyLocation location)
    {
        if (localSkyController == null)
        {
            return;
        }

        localSkyController.SetBuiltInLocation(location);
        missionController?.ResetActiveMission();
        RefreshHud();
    }

    private void SelectNextMission()
    {
        missionController?.SelectNextMission();
        RefreshHud();
    }

    private void SelectPreviousMission()
    {
        missionController?.SelectPreviousMission();
        RefreshHud();
    }

    private void CycleConstellationMode()
    {
        constellationOverlayRenderer?.CycleVisibilityMode();
        RefreshHud();
    }

    private void ToggleConstellationArt()
    {
        constellationArtRenderer?.ToggleArt();
        RefreshHud();
    }

    private void ToggleStarZoom()
    {
        if (starDetailController != null)
        {
            starDetailController.SetZoomEnabled(!starDetailController.ZoomEnabled);
        }

        RefreshHud();
    }

    private void ToggleConstellationDrawing()
    {
        constellationDrawingController?.ToggleDrawing();
        RefreshHud();
    }

    private void ToggleConstellationHardMode()
    {
        if (constellationDrawingController != null)
        {
            constellationDrawingController.SetHardMode(!constellationDrawingController.HardMode);
        }

        RefreshHud();
    }

    private void SetProgress(float progress, Color color)
    {
        RectTransform fillRect = missionProgressFill.rectTransform;
        fillRect.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
        missionProgressFill.color = color;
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

        if (localSkyController == null)
        {
            localSkyController = FindFirstObjectByType<LocalSkyController>();
        }

        if (missionController == null)
        {
            missionController = GetComponent<CelestialMissionController>();
        }

        if (constellationOverlayRenderer == null)
        {
            constellationOverlayRenderer = FindFirstObjectByType<ConstellationOverlayRenderer>();
        }

        if (constellationArtRenderer == null)
        {
            constellationArtRenderer = FindFirstObjectByType<ConstellationArtRenderer>();
        }

        if (starDetailController == null)
        {
            starDetailController = GetComponent<StarDetailController>();
        }

        if (constellationDrawingController == null)
        {
            constellationDrawingController = GetComponent<ConstellationDrawingController>();
        }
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

    private static Button CreateButton(
        string label,
        Transform parent,
        Vector2 anchoredPosition,
        Vector2 size,
        Color backgroundColor,
        out Image background)
    {
        GameObject buttonObject = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rectTransform = buttonObject.GetComponent<RectTransform>();
        rectTransform.anchorMin = new Vector2(0f, 1f);
        rectTransform.anchorMax = new Vector2(0f, 1f);
        rectTransform.pivot = new Vector2(0f, 1f);
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = size;

        background = buttonObject.GetComponent<Image>();
        background.color = backgroundColor;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
        colors.colorMultiplier = 1f;
        button.colors = colors;

        Text text = CreateText("Label", rectTransform, 13, FontStyle.Normal, TextAnchor.MiddleLeft, TextColor);
        text.text = label;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(10f, 0f);
        text.rectTransform.offsetMax = new Vector2(-10f, 0f);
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
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        text.font = font;
        text.fontSize = fontSize;
        text.fontStyle = fontStyle;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    private static void SetTopRect(RectTransform rectTransform, float left, float top, float width, float height)
    {
        rectTransform.anchorMin = new Vector2(0f, 1f);
        rectTransform.anchorMax = new Vector2(0f, 1f);
        rectTransform.pivot = new Vector2(0f, 1f);
        rectTransform.anchoredPosition = new Vector2(left, -top);
        rectTransform.sizeDelta = new Vector2(width, height);
    }

    private static string CompassPoint(float headingDegrees)
    {
        string[] points = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };
        int index = Mathf.RoundToInt(Mathf.Repeat(headingDegrees, 360f) / 45f) % points.Length;
        return points[index];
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

    private sealed class LocationButton
    {
        public BuiltInSkyLocationDefinition Definition { get; }
        public Image Background { get; }

        public LocationButton(BuiltInSkyLocationDefinition definition, Image background)
        {
            Definition = definition;
            Background = background;
        }
    }
}
