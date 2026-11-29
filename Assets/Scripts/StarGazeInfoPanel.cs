using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Card with the data of the star in front of the player. On a desktop it sits in the screen's
/// top-right corner and follows the view centre. In the headset it is a world-space card to the
/// right of the view, mirrored from the constellation panel, with letters about 1° tall; it shows
/// the star under the controller's beam, or the one straight ahead when the beam is elsewhere.
/// </summary>
[DisallowMultipleComponent]
public sealed class StarGazeInfoPanel : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private StarDetailController starDetailController;

    [Header("Seleccion")]
    [SerializeField, Range(0.1f, 5f)] private float maxSelectionAngleDegrees = 0.75f;
    [SerializeField, Min(0.01f)] private float scanInterval = 0.05f;

    [Header("Panel")]
    [SerializeField, Min(180f)] private float panelWidth = 340f;
    [SerializeField, Min(120f)] private float panelHeight = 280f;
    [SerializeField, Min(8f)] private float panelPadding = 18f;
    [SerializeField] private Vector2 panelOffset = new Vector2(-32f, -32f);

    [Header("Visor")]
    [Tooltip("Tolerancia al apuntar con el rayo del mando, más amplia que la de la mirada porque la mano tiembla.")]
    [SerializeField, Range(0.1f, 5f)] private float pointerSelectionAngleDegrees = 1.2f;
    [Tooltip("Desplazamiento del panel (derecha, arriba) frente a los ojos, en metros; refleja el panel de constelaciones.")]
    [SerializeField] private Vector2 headsetOffsetMeters = new Vector2(0.42f, -0.16f);
    [SerializeField, Range(0.5f, 3f)] private float headsetDistanceMeters = 1.1f;
    [SerializeField, Range(0.0003f, 0.002f)] private float headsetMetersPerUnit = 0.0007f;
    [SerializeField, Min(300f)] private float headsetCardWidth = 640f;

    [Header("Tarjeta generada en la escena")]
    [Tooltip("La tarjeta guardada en la escena (SAMAZ ▸ Escenas ▸ Generar paneles editables). Si existe se usa tal cual; si no, se construye al ejecutar.")]
    [SerializeField] private GameObject canvasObject;
    [SerializeField, HideInInspector] private GameObject panelObject;
    [SerializeField, HideInInspector] private RectTransform panelRect;
    [SerializeField, HideInInspector] private Text titleText;
    [SerializeField, HideInInspector] private Text detailsText;
    [SerializeField, HideInInspector] private Image starIcon;
    private float nextScanTime;
    private int lastHipId = int.MinValue;
    private string lastDisplayName = string.Empty;
    private bool lastWasSelected;
    private StarActivityMode lastActivityMode;
    [SerializeField, HideInInspector] private bool headset;
    private bool adopted;
    private bool lastCanZoomWithTrigger;
    [SerializeField, HideInInspector] private float shownWidth;
    [SerializeField, HideInInspector] private float shownMinimumHeight;
    [SerializeField, HideInInspector] private float shownPadding;

    private void Awake()
    {
        EnsureReferences();
        BuildPanel();
        HidePanel();
    }

    private void OnEnable()
    {
        EnsureReferences();
        BuildPanel();
        HidePanel();
    }

    private void OnDestroy()
    {
        if (canvasObject == null)
        {
            return;
        }

        Destroy(canvasObject);
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        if (Time.unscaledTime < nextScanTime)
        {
            return;
        }

        nextScanTime = Time.unscaledTime + scanInterval;
        EnsureReferences();

        if (starDetailController != null && starDetailController.HasSelectedStar)
        {
            ShowStar(starDetailController.SelectedStar, true, starDetailController.SelectedAppearance);
            return;
        }

        // Hidden while the player looks at the floating menu (it would show through its glass).
        if (targetCamera == null || VrFloatingMenu.IsAnyLookedAt(targetCamera.transform))
        {
            HidePanel();
            return;
        }

        // Reuse the detail controller's query so the HUD recognizes the separately-rendered
        // solar body as well as catalogue stars. In the headset the star under the beam wins.
        StellarVaultRenderer.StarInfo starInfo;
        if (headset && starDetailController != null && VrRigController.TryGetSkyPointer(out Ray pointer)
            && starDetailController.TryGetStarAlongRay(pointer, pointerSelectionAngleDegrees, out starInfo))
        {
            ShowStar(starInfo, false, default, starDetailController.ZoomEnabled);
        }
        else if (starDetailController != null && starDetailController.TryGetStarAtViewCenter(
                maxSelectionAngleDegrees,
                out starInfo))
        {
            ShowStar(starInfo, false, default);
        }
        else if (vaultRenderer != null && vaultRenderer.TryFindStarInView(
                     targetCamera,
                     maxSelectionAngleDegrees,
                     out starInfo))
        {
            ShowStar(starInfo, false, default);
        }
        else
        {
            HidePanel();
        }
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

        if (vaultRenderer == null)
        {
            vaultRenderer = FindAnyObjectByType<StellarVaultRenderer>();
        }

        if (starDetailController == null)
        {
            starDetailController = GetComponent<StarDetailController>();
        }
    }

    /// <summary>
    /// Builds the card into the scene (SceneUiBaker) and returns it, or null when the scene
    /// already has one. The caller saves the scene.
    /// </summary>
    public GameObject BakeIntoScene(Transform parent)
    {
        if (canvasObject != null)
        {
            return null;
        }

        EnsureReferences();
        BuildPanel();
        canvasObject.transform.SetParent(parent, true);
        HidePanel();
        return canvasObject;
    }

    private void BuildPanel()
    {
        if (panelObject != null)
        {
            // A card saved in the scene: only what is not saved with it is set up again.
            if (!adopted && canvasObject != null && Application.isPlaying)
            {
                adopted = true;
                Canvas savedCanvas = canvasObject.GetComponent<Canvas>();
                savedCanvas.worldCamera = targetCamera;
#if ENABLE_INPUT_SYSTEM
                if (VrRuntime.IsActive && canvasObject.GetComponent<TrackedDeviceRaycaster>() == null)
                {
                    canvasObject.AddComponent<TrackedDeviceRaycaster>();
                }
#endif
                VrLazyFollow follow = canvasObject.GetComponent<VrLazyFollow>();
                if (follow != null && targetCamera != null)
                {
                    follow.Initialize(targetCamera.transform, headsetOffsetMeters, headsetDistanceMeters);
                }

                VrDesktopPreview.Register((RectTransform)canvasObject.transform, panelRect, VrPanelSlot.StarCard);
            }

            return;
        }

        adopted = true;
        headset = VrRuntime.UsesHeadsetUi;
        canvasObject = new GameObject("Star Gaze HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.sortingOrder = 100;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        GraphicRaycaster raycaster = canvasObject.GetComponent<GraphicRaycaster>();
        raycaster.enabled = false;

        panelObject = new GameObject("Star Info Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panelObject.transform.SetParent(canvasObject.transform, false);
        panelRect = panelObject.GetComponent<RectTransform>();
        Image panelImage = panelObject.GetComponent<Image>();
        panelImage.color = new Color(0.015f, 0.022f, 0.04f, 0.86f);
        panelImage.raycastTarget = false;

        int titleSize;
        int detailsSize;
        float titleHeight;
        if (headset)
        {
            // A card in the room, not a corner of a screen: a 1920×1080 overlay shrunk into the
            // view left its 16-unit letters at about half a degree, too small to read.
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = targetCamera;
            // Same order as the constellation panel and below the floating menu: panels in the
            // room must overlap by distance, or a farther card would be drawn over a nearer one.
            canvas.sortingOrder = 50;
            scaler.dynamicPixelsPerUnit = 4f;
            RectTransform root = (RectTransform)canvasObject.transform;
            root.sizeDelta = new Vector2(headsetCardWidth, 600f);
            root.localScale = Vector3.one * headsetMetersPerUnit;
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            shownWidth = headsetCardWidth;
            shownMinimumHeight = 220f;
            shownPadding = 34f;
            titleSize = 52;
            detailsSize = 33;
            titleHeight = 66f;
#if ENABLE_INPUT_SYSTEM
            if (VrRuntime.IsActive)
            {
                // The card stops the beam, so a trigger press on it never zooms a star behind it.
                canvasObject.AddComponent<TrackedDeviceRaycaster>();
                panelImage.raycastTarget = true;
            }
#endif
            if (targetCamera != null)
            {
                // Grip on it to move it; it then follows the view from the new place.
                canvasObject.AddComponent<VrGrabbable>();
                canvasObject.AddComponent<VrLazyFollow>().Initialize(targetCamera.transform, headsetOffsetMeters, headsetDistanceMeters);
            }

            VrDesktopPreview.Register(root, panelRect, VrPanelSlot.StarCard);
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            panelRect.anchorMin = new Vector2(1f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(1f, 1f);
            panelRect.anchoredPosition = panelOffset;
            shownWidth = panelWidth;
            // The card hugs its few lines.
            shownMinimumHeight = Mathf.Min(panelHeight, 120f);
            shownPadding = panelPadding;
            titleSize = 28;
            detailsSize = 19;
            titleHeight = 38f;
        }

        panelRect.sizeDelta = new Vector2(shownWidth, shownMinimumHeight);
        UiTheme.StylePanel(panelImage, headset ? 40f : 16f);

        if (headset)
        {
            Image grip = UiTheme.CreateIcon(panelRect, UiIcon.Grip, 40f, new Color(1f, 1f, 1f, 0.3f));
            RectTransform gripRect = grip.rectTransform;
            gripRect.anchorMin = gripRect.anchorMax = new Vector2(0.5f, 1f);
            gripRect.pivot = new Vector2(0.5f, 1f);
            gripRect.anchoredPosition = new Vector2(0f, -4f);
        }

        // A star in the colour of the star: blue, white, yellow, orange or red at a glance.
        float iconSize = titleHeight * 0.9f;
        starIcon = UiTheme.CreateIcon(panelRect, UiIcon.Star, iconSize, Color.white);
        RectTransform iconRect = starIcon.rectTransform;
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 1f);
        iconRect.pivot = new Vector2(0f, 1f);
        iconRect.anchoredPosition = new Vector2(shownPadding, -shownPadding - (titleHeight - iconSize) * 0.5f);

        titleText = CreateText("Star Name", panelRect, titleSize, FontStyle.Bold);
        titleText.color = UiTheme.TitleColor;
        RectTransform titleRect = titleText.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        float titleLeft = shownPadding + iconSize + titleHeight * 0.25f;
        titleRect.anchoredPosition = new Vector2(titleLeft, -shownPadding);
        titleRect.sizeDelta = new Vector2(-titleLeft - shownPadding, titleHeight);

        detailsText = CreateText("Star Details", panelRect, detailsSize, FontStyle.Normal);
        detailsText.supportRichText = true;
        detailsText.lineSpacing = 1.12f;
        // The panel grows to fit the text; rounding in that measurement must never drop its last line.
        detailsText.verticalOverflow = VerticalWrapMode.Overflow;
        RectTransform detailsRect = detailsText.rectTransform;
        detailsRect.anchorMin = Vector2.zero;
        detailsRect.anchorMax = Vector2.one;
        detailsRect.offsetMin = new Vector2(shownPadding, shownPadding);
        detailsRect.offsetMax = new Vector2(-shownPadding, -(shownPadding + titleHeight + 10f));
    }

    private Text CreateText(string name, Transform parent, int fontSize, FontStyle fontStyle)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);

        Text text = textObject.GetComponent<Text>();
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        if (font != null)
        {
            text.font = font;
        }

        text.fontSize = fontSize;
        text.fontStyle = fontStyle;
        text.color = UiTheme.TextColor;
        text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    /// <param name="canZoomWithTrigger">The star is under the beam, so the trigger would open it.</param>
    private void ShowStar(
        StellarVaultRenderer.StarInfo starInfo,
        bool isSelected,
        StarDetailAppearance detailAppearance,
        bool canZoomWithTrigger = false)
    {
        if (panelObject == null)
        {
            BuildPanel();
        }

        string displayName = string.IsNullOrWhiteSpace(starInfo.DisplayName) ? "Estrella" : starInfo.DisplayName;
        StarActivitySettings activitySettings = starDetailController != null ? starDetailController.ActivitySettings : null;
        StarActivityMode activityMode = activitySettings != null ? activitySettings.Mode : StarActivityMode.ByStarType;
        if (panelObject.activeSelf
            && starInfo.HipId == lastHipId
            && displayName == lastDisplayName
            && isSelected == lastWasSelected
            && activityMode == lastActivityMode
            && canZoomWithTrigger == lastCanZoomWithTrigger)
        {
            return;
        }

        lastCanZoomWithTrigger = canZoomWithTrigger;

        lastHipId = starInfo.HipId;
        lastDisplayName = displayName;
        lastWasSelected = isSelected;
        lastActivityMode = activityMode;
        // A star under the gaze has no detail view yet; its appearance is cheap to derive.
        StarDetailAppearance appearance = isSelected ? detailAppearance : StarDetailAppearanceFactory.Create(starInfo);
        titleText.text = displayName;
        if (starIcon != null)
        {
            // The star's own colour, brightened so a deep red still reads on the purple card.
            Color starColour = starInfo.HipId < 0 ? new Color(1f, 0.85f, 0.4f) : StarDetailAppearanceFactory.ColorFromColorIndex(starInfo.ColorIndex);
            starIcon.color = Color.Lerp(starColour, Color.white, 0.15f);
        }

        detailsText.text = BuildDetails(starInfo, isSelected, appearance, activitySettings, headset, canZoomWithTrigger);
        // Grow the panel to its text, so the longer descriptions are never cut off.
        float header = titleText.rectTransform.sizeDelta.y + 10f;
        panelRect.sizeDelta = new Vector2(shownWidth, Mathf.Max(shownMinimumHeight, detailsText.preferredHeight + shownPadding * 2f + header));
        panelObject.SetActive(true);
    }

    private void HidePanel()
    {
        lastHipId = int.MinValue;
        lastDisplayName = string.Empty;
        lastWasSelected = false;

        if (panelObject != null)
        {
            panelObject.SetActive(false);
        }
    }

    /// <summary>
    /// A few short lines a child can read: what kind of star it is, how far, how bright and in
    /// which constellation. The catalogue numbers (HIP, B-V, luminosity) stay in the data.
    /// </summary>
    private static string BuildDetails(
        StellarVaultRenderer.StarInfo starInfo,
        bool isSelected,
        StarDetailAppearance detailAppearance,
        StarActivitySettings activitySettings,
        bool headset,
        bool canZoomWithTrigger)
    {
        StringBuilder builder = new StringBuilder();
        string accent = ColorUtility.ToHtmlStringRGB(UiTheme.Accent);
        bool isSolarBody = starInfo.HipId < 0
            && starInfo.Magnitude < -10f
            && starInfo.DistanceParsecs <= 0.0001f;

        string kind = isSolarBody
            ? "Nuestra estrella"
            : Capitalize(StarDetailAppearanceFactory.DescribeStarType(starInfo, detailAppearance));
        builder.Append("<b><color=#").Append(accent).Append('>').Append(kind).Append("</color></b>");

        if (isSolarBody)
        {
            builder.Append("\nNos da luz y calor. Su luz tarda 8 minutos en llegar.");
        }
        else if (HasUsableFloat(starInfo.DistanceParsecs) && starInfo.DistanceParsecs > 0f)
        {
            float lightYears = starInfo.DistanceParsecs * 3.26156f;
            builder.Append("\nEstá a ").Append(Format(lightYears, lightYears < 100f ? "0.#" : "#,0")).Append(" años luz.");
        }

        if (!isSolarBody && HasUsableFloat(starInfo.Magnitude))
        {
            builder.Append('\n').Append(DescribeBrightness(starInfo.Magnitude));
        }

        if (!isSolarBody && !string.IsNullOrWhiteSpace(starInfo.Constellation))
        {
            string code = starInfo.Constellation.Trim();
            string constellationName = ConstellationInfoCatalogLoader.TryLoad(out ConstellationInfoCatalog infoCatalog, out _)
                ? infoCatalog.DisplayNameFor(code)
                : code;
            builder.Append("\nEstá en ").Append(constellationName).Append('.');
        }

        if (!isSolarBody && !starInfo.HasDatabaseInfo)
        {
            builder.Append("\nDe esta estrella todavía sabemos poco.");
        }

        if (isSelected)
        {
            // The detail view's model, in words: size against the Sun and surface heat.
            float radius = detailAppearance.EstimatedRadiusSolarRadii;
            float celsius = detailAppearance.EstimatedTemperatureKelvin - 273f;
            builder.Append("\n\n");
            if (!isSolarBody && HasUsableFloat(radius) && radius > 0f)
            {
                builder.Append(radius >= 1.5f
                        ? $"Es unas {Format(radius, radius < 10f ? "0.#" : "#,0")} veces más grande que el Sol."
                        : radius <= 0.67f
                            ? "Es más pequeña que el Sol."
                            : "Es más o menos del tamaño del Sol.")
                    .Append('\n');
            }

            if (HasUsableFloat(celsius) && celsius > 0f)
            {
                builder.Append("Su superficie está a unos ").Append(Format(Mathf.Round(celsius / 100f) * 100f, "#,0")).Append(" °C.");
            }

            builder.Append("\n\n<b><color=#").Append(accent).Append('>')
                .Append(headset ? "Botón B: volver al cielo" : "Esc: volver al cielo")
                .Append("</color></b>");
        }
        else if (headset && canZoomWithTrigger)
        {
            builder.Append("\n\n<b><color=#").Append(accent).Append(">Gatillo: verla de cerca</color></b>");
        }

        return builder.ToString();
    }

    /// <summary>How bright a star looks, in a child's words (also used by the mission's success card).</summary>
    public static string DescribeBrightness(float magnitude)
    {
        if (magnitude < 0.5f)
        {
            return "Es de las más brillantes del cielo.";
        }

        if (magnitude < 2f)
        {
            return "Brilla mucho.";
        }

        if (magnitude < 3.5f)
        {
            return "Se ve bien a simple vista.";
        }

        return magnitude < 5f
            ? "Se ve en un cielo sin luces de ciudad."
            : "Es muy tenue: busca un cielo muy oscuro.";
    }

    private static string Capitalize(string text)
    {
        return string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }

    private static string Format(float value, string format)
    {
        return value.ToString(format, CultureInfo.InvariantCulture);
    }

    private static bool HasUsableFloat(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
