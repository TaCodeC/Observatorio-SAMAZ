using System;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The card that celebrates an accomplished mission and keeps its lesson on screen: a star, the
/// mission, what the voice says (so it can be read as well as heard), what there is to know about
/// the target (the star's card, or the figure's text) and the figure itself in a framed box. The
/// route waits here: "Siguiente misión" moves on when the child is ready, "Escuchar" says it again.
/// It opens in front of the player like the floating menu (world-fixed, recentred past 120°) and
/// sits above it; the 2D preview puts it at the top centre.
/// </summary>
[DisallowMultipleComponent]
public sealed class MissionCompletionCard : MonoBehaviour
{
    private const float Width = 1040f;
    private const float Padding = 44f;
    private const float PictureSize = 300f;
    private const float ButtonHeight = 84f;

    [SerializeField, Range(0.3f, 1f)] private float widthMeters = 0.56f;
    [SerializeField, Range(0.4f, 1.5f)] private float distanceMeters = 0.72f;
    [SerializeField, Range(-20f, 20f)] private float elevationDegrees = 6f;

    [Header("Tarjeta generada en la escena")]
    [Tooltip("La tarjeta guardada en la escena (SAMAZ ▸ Escenas ▸ Generar paneles editables). Si existe se usa tal cual; si no, se construye al ejecutar.")]
    [SerializeField] private GameObject canvasObject;
    [SerializeField, HideInInspector] private RectTransform panel;
    [SerializeField, HideInInspector] private Text titleText;
    [SerializeField, HideInInspector] private Text missionText;
    [SerializeField, HideInInspector] private Text bodyText;
    [SerializeField, HideInInspector] private GameObject pictureFrame;
    [SerializeField, HideInInspector] private ConstellationThumbnail picture;
    [SerializeField, HideInInspector] private Button listenButton;
    [SerializeField, HideInInspector] private Button nextButton;
    [SerializeField, HideInInspector] private Text nextLabel;

    private CelestialMissionController missions;
    private StellarVaultRenderer vault;
    private ConstellationNarrator narrator;
    private Camera viewCamera;
    private bool adopted;
    private int shownMission = -1;
    private string narrationClip = string.Empty;
    private bool dismissed;

    public bool IsShowing => canvasObject != null && canvasObject.activeSelf;

    private void Awake()
    {
        missions = GetComponent<CelestialMissionController>();
        narrator = GetComponent<ConstellationNarrator>();
        viewCamera = GetComponent<Camera>();
        if (canvasObject != null && Application.isPlaying)
        {
            // A card saved in the scene waits hidden for the first accomplished mission.
            Build();
            canvasObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (canvasObject != null)
        {
            Destroy(canvasObject);
        }
    }

    private void Update()
    {
        if (missions == null || !missions.HasMission || !missions.MissionModeActive || !missions.IsCompleted)
        {
            shownMission = -1;
            dismissed = false;
            SetVisible(false);
            return;
        }

        if (shownMission != missions.ActiveMissionIndex)
        {
            shownMission = missions.ActiveMissionIndex;
            dismissed = false;
            Fill(missions.ActiveMission);
        }

        SetVisible(!dismissed);
    }

    private void SetVisible(bool visible)
    {
        if (canvasObject != null && canvasObject.activeSelf != visible)
        {
            canvasObject.SetActive(visible);
        }
    }

    // ───────────────────────────── Content ─────────────────────────────

    private void Fill(CelestialMissionDefinition mission)
    {
        if (vault == null)
        {
            vault = FindAnyObjectByType<StellarVaultRenderer>();
        }

        Build();
        bool last = missions.ActiveMissionIndex >= missions.MissionCount - 1;
        bool lastOfAct = missions.ActiveMissionNumberInAct >= missions.ActiveActMissionCount;
        titleText.text = missions.IsRouteFinished && missions.CompletionMessage == missions.FinalMessage
            ? "¡Completaste todos los actos!"
            : lastOfAct && missions.IsActFinished(missions.ActiveActIndex) ? "¡Acto completo!" : "¡Misión lograda!";
        missionText.text = mission.title;
        Describe(mission, vault, out string info, out string figureCode, out int highlightHipId, out narrationClip);
        string success = missions.CompletionMessage;
        bodyText.text = string.IsNullOrWhiteSpace(info)
            ? $"<b>{success}</b>"
            : $"<b>{success}</b>\n\n{info}";
        bool hasPicture = picture.Show(figureCode, vault, highlightHipId);
        pictureFrame.SetActive(hasPicture);
        nextLabel.text = last ? "Terminar" : lastOfAct ? "Siguiente acto" : "Siguiente misión";
        listenButton.gameObject.SetActive(ConstellationNarrator.FindClip(narrationClip) != null
                                          || ConstellationNarrator.FindClip(MissionCatalogLoader.SuccessClipId(mission.id)) != null);
        Layout(hasPicture);
    }

    /// <summary>
    /// What there is to know once a mission is done: the facts of its star, or the text of its
    /// figure's card (the culture's tab for Mexica and Maya figures), the figure to draw in the
    /// box, the star to mark in it, and the narration that reads that text.
    /// </summary>
    public static void Describe(
        CelestialMissionDefinition mission,
        StellarVaultRenderer vault,
        out string info,
        out string figureCode,
        out int highlightHipId,
        out string narrationClip)
    {
        info = string.Empty;
        figureCode = string.Empty;
        highlightHipId = 0;
        narrationClip = string.Empty;
        ConstellationInfoCatalogLoader.TryLoad(out ConstellationInfoCatalog catalog, out _);
        switch (mission.targetKind)
        {
            case CelestialMissionTargetKind.Star:
            case CelestialMissionTargetKind.Zoom:
                if (mission.hipId > 0 && vault != null && vault.TryGetStarByHipId(mission.hipId, out StellarVaultRenderer.StarInfo star))
                {
                    info = StarFacts(star, catalog);
                    figureCode = star.Constellation?.Trim() ?? string.Empty;
                    highlightHipId = star.HipId;
                }
                else
                {
                    info = "Cada estrella es un sol. Unas son más calientes y azules; otras, más frías y rojas.";
                }

                break;

            case CelestialMissionTargetKind.Culture:
                string culture = SkyCultureController.CultureDisplayNameOf(mission.culture);
                info = $"Ahora ves el cielo {culture}: sus figuras unen las mismas estrellas de siempre, como las veían ellos.";
                break;

            default:
                figureCode = mission.constellationCode?.Trim() ?? string.Empty;
                if (figureCode == "*")
                {
                    figureCode = string.Empty;
                    info = "Cada constelación tiene su tarjeta: busca otras y descubre qué figura son.";
                    break;
                }

                info = FigureText(figureCode, mission, catalog, out narrationClip);
                break;
        }
    }

    private static string StarFacts(StellarVaultRenderer.StarInfo star, ConstellationInfoCatalog catalog)
    {
        StarDetailAppearance appearance = StarDetailAppearanceFactory.Create(star);
        string kind = StarDetailAppearanceFactory.DescribeStarType(star, appearance);
        string text = $"{star.DisplayName} es una {kind}.";
        if (star.DistanceParsecs > 0f && star.DistanceParsecs < 100000f)
        {
            float lightYears = star.DistanceParsecs * 3.26156f;
            text += $" Está a {lightYears.ToString(lightYears < 100f ? "0.#" : "#,0", System.Globalization.CultureInfo.InvariantCulture)} años luz: su luz tarda ese número de años en llegar hasta ti.";
        }

        text += " " + StarGazeInfoPanel.DescribeBrightness(star.Magnitude);
        if (!string.IsNullOrWhiteSpace(star.Constellation) && catalog != null)
        {
            text += $" Está en {catalog.DisplayNameFor(star.Constellation.Trim())}.";
        }

        return text;
    }

    private static string FigureText(string code, CelestialMissionDefinition mission, ConstellationInfoCatalog catalog, out string narrationClip)
    {
        narrationClip = string.Empty;
        if (catalog == null || !catalog.TryGetEntry(code, out ConstellationInfoEntry entry))
        {
            return string.Empty;
        }

        // A Mexica or Maya figure is told in its culture's tab of the constellation it lives in.
        ConstellationInfoEntry textEntry = entry;
        string tab = string.IsNullOrWhiteSpace(mission.tab) ? ConstellationInfoTabs.WhatIs : mission.tab;
        if (entry.IsCulturalFigure && !string.IsNullOrWhiteSpace(entry.hostCode) && catalog.TryGetEntry(entry.hostCode, out ConstellationInfoEntry host))
        {
            textEntry = host;
            if (string.IsNullOrWhiteSpace(mission.tab))
            {
                tab = entry.culture;
            }
        }

        if (textEntry.TryGetSection(tab, out ConstellationInfoSection section) && section.HasContent)
        {
            narrationClip = ConstellationInfoCatalogLoader.NarrationId(textEntry.id, tab);
            return section.text;
        }

        narrationClip = ConstellationInfoCatalogLoader.NarrationId(entry.id, ConstellationInfoTabs.WhatIs);
        return string.IsNullOrWhiteSpace(entry.meaning) ? entry.subtitle : entry.meaning;
    }

    // ───────────────────────────── Actions ─────────────────────────────

    /// <summary>The "Escuchar" button: the card's text read aloud, or the success line.</summary>
    public void Listen()
    {
        if (narrator == null)
        {
            return;
        }

        string clip = ConstellationNarrator.FindClip(narrationClip) != null
            ? narrationClip
            : MissionCatalogLoader.SuccessClipId(missions.ActiveMission.id);
        narrator.Toggle(clip);
    }

    /// <summary>The card's close button: hides it until the next mission is accomplished.</summary>
    public void Close()
    {
        dismissed = true;
    }

    /// <summary>The "Siguiente misión" button.</summary>
    public void Next()
    {
        if (narrator != null)
        {
            narrator.Stop();
        }

        if (missions.ActiveMissionIndex >= missions.MissionCount - 1)
        {
            dismissed = true;
            return;
        }

        missions.SelectNextMission();
    }

    // ───────────────────────────── Layout ─────────────────────────────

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

        viewCamera = GetComponent<Camera>();
        Build();
        canvasObject.transform.SetParent(parent, true);
        return canvasObject;
    }

    private void Build()
    {
        if (canvasObject != null)
        {
            // A card saved in the scene: only what is not saved with it is set up again.
            if (!adopted)
            {
                adopted = true;
                canvasObject.GetComponent<Canvas>().worldCamera = viewCamera;
                VrFloatingMenu saved = canvasObject.GetComponent<VrFloatingMenu>();
                if (saved == null)
                {
                    saved = canvasObject.AddComponent<VrFloatingMenu>();
                }

                saved.Initialize(viewCamera, widthMeters, distanceMeters, elevationDegrees);
                VrDesktopPreview.Register((RectTransform)canvasObject.transform, panel, VrPanelSlot.Completion);
            }

            return;
        }

        adopted = true;

        canvasObject = new GameObject("Mission Completion Card", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = viewCamera;
        canvas.sortingOrder = 95;
        RectTransform root = (RectTransform)canvasObject.transform;
        root.sizeDelta = new Vector2(Width, 700f);

        GameObject panelObject = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panelObject.transform.SetParent(root, false);
        panel = (RectTransform)panelObject.transform;
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        Image background = panelObject.GetComponent<Image>();
        UiTheme.StylePanel(background, 52f);
        // The whole card stops the beam, so a press on it never selects a star behind it.
        background.raycastTarget = true;

        Image grip = UiTheme.CreateIcon(panel, UiIcon.Grip, 44f, new Color(1f, 1f, 1f, 0.35f));
        Place(grip.rectTransform, (Width - 44f) * 0.5f, 6f, 44f, 30f);

        Image star = UiTheme.CreateIcon(panel, UiIcon.Star, 92f, UiTheme.Accent);
        Place(star.rectTransform, Padding, 38f, 92f, 92f);
        titleText = UiTheme.CreateText("Title", panel, 50, FontStyle.Bold, UiTheme.TitleColor, TextAnchor.UpperLeft);
        Place(titleText.rectTransform, Padding + 112f, 34f, Width - Padding * 2f - 112f - 90f, 60f);
        missionText = UiTheme.CreateText("Mission", panel, 34, FontStyle.Bold, UiTheme.Accent, TextAnchor.UpperLeft);
        Place(missionText.rectTransform, Padding + 112f, 94f, Width - Padding * 2f - 112f - 90f, 44f);

        Button close = CreateButton("Close Button", "×", Width - Padding - 72f, 34f, 72f, 72f, false, Close);
        close.GetComponentInChildren<Text>().fontSize = 48;

        picture = ConstellationThumbnail.CreateFramed(panel, PictureSize);
        pictureFrame = picture.transform.parent.parent.gameObject;

        bodyText = UiTheme.CreateText("Body", panel, 29, FontStyle.Normal, UiTheme.TextColor, TextAnchor.UpperLeft);
        bodyText.supportRichText = true;
        bodyText.lineSpacing = 1.1f;

        listenButton = CreateButton("Listen Button", "Escuchar", 0f, 0f, 300f, ButtonHeight, false, Listen);
        nextButton = CreateButton("Next Button", "Siguiente misión", 0f, 0f, 430f, ButtonHeight, true, Next);
        nextLabel = nextButton.GetComponentInChildren<Text>();

        VrFloatingMenu floating = canvasObject.AddComponent<VrFloatingMenu>();
        floating.Initialize(viewCamera, widthMeters, distanceMeters, elevationDegrees);
        VrDesktopPreview.Register(root, panel, VrPanelSlot.Completion);
        canvasObject.SetActive(false);
    }

    private void Layout(bool hasPicture)
    {
        const float Top = 168f;
        float textLeft = hasPicture ? Padding + PictureSize + 36f : Padding;
        float textWidth = Width - textLeft - Padding;
        if (hasPicture)
        {
            Place((RectTransform)pictureFrame.transform, Padding, Top, PictureSize, PictureSize);
        }

        Place(bodyText.rectTransform, textLeft, Top, textWidth, 10f);
        float textHeight = bodyText.preferredHeight + 8f;
        Place(bodyText.rectTransform, textLeft, Top, textWidth, textHeight);
        float buttonsTop = Top + Mathf.Max(textHeight, hasPicture ? PictureSize : 0f) + 32f;
        float listenWidth = listenButton.gameObject.activeSelf ? 300f : 0f;
        float gap = listenButton.gameObject.activeSelf ? 24f : 0f;
        float rowWidth = listenWidth + gap + 430f;
        float rowLeft = (Width - rowWidth) * 0.5f;
        Place((RectTransform)listenButton.transform, rowLeft, buttonsTop, 300f, ButtonHeight);
        Place((RectTransform)nextButton.transform, rowLeft + listenWidth + gap, buttonsTop, 430f, ButtonHeight);
        panel.sizeDelta = new Vector2(Width, buttonsTop + ButtonHeight + Padding);
        ((RectTransform)canvasObject.transform).sizeDelta = new Vector2(Width, panel.sizeDelta.y);
    }

    private Button CreateButton(string name, string label, float left, float top, float width, float height, bool main, UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(panel, false);
        Place((RectTransform)buttonObject.transform, left, top, width, height);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = buttonObject.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        UiTheme.StyleButton(button, height * 0.5f, main);
        UiBinding.OnClick(button, action);
        Text text = UiTheme.CreateText("Label", buttonObject.transform, 36, FontStyle.Bold, main ? UiTheme.TextOnGold : UiTheme.TextColor, TextAnchor.MiddleCenter);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        text.text = label;
        return button;
    }

    private static void Place(RectTransform rect, float left, float top, float width, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(left, -top);
        rect.sizeDelta = new Vector2(width, height);
    }
}
