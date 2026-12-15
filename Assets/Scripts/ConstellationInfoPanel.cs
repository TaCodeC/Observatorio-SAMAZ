using System;
using System.Collections.Generic;
using System.Text;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Floating panel that tells children about the constellation, Mesoamerican figure, Milky Way
/// or Sun they are looking at, in tabs: what it is, Mexica, Maya and Mexico today. It is a
/// world-space canvas that lazily follows the head, so the same panel works on desktop and in
/// the headset. Astronomical facts (brightest star, best month, visibility) are computed from
/// the catalogue and the observer's latitude rather than written by hand.
/// </summary>
[DisallowMultipleComponent]
public sealed class ConstellationInfoPanel : MonoBehaviour
{
    private struct Focus
    {
        public string EntryId;
        public string FigureCode;
        public string Title;
        public string Subtitle;
        public string PreferredTab;

        public bool IsValid => !string.IsNullOrEmpty(EntryId);

        public bool SameAs(Focus other)
        {
            return EntryId == other.EntryId && FigureCode == other.FigureCode;
        }
    }

    private sealed class TabButton
    {
        public string Tab;
        public GameObject Root;
        public Image Background;
        public Text Label;
        public Image Icon;
    }

    private static readonly string[] MonthNames =
    {
        "enero", "febrero", "marzo", "abril", "mayo", "junio",
        "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"
    };


    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private ConstellationOverlayRenderer overlayRenderer;
    [SerializeField] private SkyCultureController cultureController;
    [SerializeField] private ConstellationNarrator narrator;
    [SerializeField] private StarDetailController starDetailController;
    [SerializeField] private SolarBodyRenderer solarBodyRenderer;
    [SerializeField] private LocalSkyController localSkyController;

    [Header("Enfoque")]
    [Tooltip("Distancia máxima, en grados, entre el centro de la vista y una línea de la figura.")]
    [SerializeField, Range(0.5f, 10f)] private float figureFocusDegrees = 3f;
    [SerializeField, Range(0.2f, 5f)] private float starFocusDegrees = 1.5f;
    [Tooltip("Latitud galáctica dentro de la cual se habla de la Vía Láctea.")]
    [SerializeField, Range(2f, 25f)] private float milkyWayLatitudeDegrees = 10f;
    [Tooltip("Segundos mirando algo nuevo antes de cambiar el panel.")]
    [SerializeField, Range(0f, 3f)] private float dwellSeconds = 0.6f;
    [Tooltip("Segundos sin mirar nada antes de ocultar el panel.")]
    [SerializeField, Range(0f, 10f)] private float hideDelaySeconds = 1.5f;
    [SerializeField, Min(0.02f)] private float scanIntervalSeconds = 0.1f;

    [Header("Panel")]
    [Tooltip("Legible a 60-80 cm en el visor; 1.1 m deja ver el cielo detrás.")]
    [SerializeField, Range(0.5f, 3f)] private float panelDistanceMeters = 1.1f;
    [SerializeField] private Vector2 panelOffsetMeters = new Vector2(-0.42f, -0.2f);
    [Tooltip("Visor: grados a la izquierda (negativo) de hacia donde mira el cuerpo; la tarjeta de estrella queda a la derecha.")]
    [SerializeField, Range(-90f, 0f)] private float headsetYawDegrees = -32f;
    [Tooltip("Visor: grados por debajo de la línea de los ojos. La tarjeta queda abajo, fija en el cuarto, y el rayo que apunta al cielo no la cruza.")]
    [SerializeField, Range(-60f, 0f)] private float headsetElevationDegrees = -28f;
    [SerializeField, Range(0.0003f, 0.002f)] private float metersPerUnit = 0.0007f;
    [SerializeField, Min(400f)] private float cardWidth = 800f;
    [Tooltip("El panel se queda quieto hasta que la cabeza se aleja este ángulo; luego la alcanza.")]
    [SerializeField, Range(0f, 60f)] private float followAngleDegrees = 22f;
    [SerializeField, Range(0.5f, 12f)] private float followSpeed = 4f;
    [SerializeField, Range(0f, 1f)] private float fadeSeconds = 0.25f;

    [Header("Narración")]
    [SerializeField] private bool autoPlayNarration;
    [SerializeField] private bool enableRuntimeKeys = true;

    // Big letters and few parts: the section tabs on top of the notebook's sheet, then the
    // figure, the title, the voice and the text. Children read it at arm's length.
    private const float Padding = 36f;
    private const float TitleFontSize = 56f;
    private const float TitleHeight = 72f;
    private const float TabFontSize = 28f;
    private const float BodyFontSize = 34f;
    // The section tabs stand on the sheet's top edge; the open one is taller and joins the sheet.
    private const float TabHeight = 82f;
    private const float OpenTabRise = 12f;
    private const float OpenTabOverlap = 8f;
    private const float TabIconSize = 30f;
    private const float TabGap = 8f;
    private const float TabInset = 6f;
    private const float ListenWidth = 220f;
    private const float ListenHeight = 66f;
    private const float ListenTop = Padding + TitleHeight + 10f;
    private const float MaxBodyHeight = 820f;

    // The figure in a box left of the title and the voice button.
    private const float PictureSize = 152f;
    private const float PictureGap = 22f;
    private const float BodyTop = Padding + PictureSize + 26f;
    [SerializeField, HideInInspector] private ConstellationThumbnail picture;
    [SerializeField, HideInInspector] private GameObject pictureFrame;
    private string shownPictureCode;
    private float headerLeft = Padding;
    private VrGrabbable grabbable;
    private VrWorldPanel worldPanel;

    private readonly List<TabButton> tabButtons = new List<TabButton>();
    private readonly List<string> availableTabs = new List<string>();

    private ConstellationInfoCatalog infoCatalog;
    private ConstellationLineCatalog modernCatalog;
    [Header("Tarjeta generada en la escena")]
    [Tooltip("La tarjeta guardada en la escena (SAMAZ ▸ Escenas ▸ Generar paneles editables). Si existe se usa tal cual; si no, se construye al ejecutar. Las pestañas se crean al ejecutar según cada figura.")]
    [SerializeField] private GameObject canvasObject;
    [SerializeField, HideInInspector] private CanvasGroup canvasGroup;
    [SerializeField, HideInInspector] private RectTransform panelRect;
    [SerializeField, HideInInspector] private Text titleText;
    [SerializeField, HideInInspector] private Text bodyText;
    [SerializeField, HideInInspector] private GameObject listenButton;
    [SerializeField, HideInInspector] private Image listenBackground;
    [SerializeField, HideInInspector] private Text listenLabel;
    private Focus currentFocus;
    private Focus candidateFocus;
    private float candidateSeconds;
    private float lostSeconds;
    private float nextScanTime;
    private float lastScanTime;
    private bool pinned;
    private bool following;
    private bool hasPose;
    private string activeTab = ConstellationInfoTabs.WhatIs;
    private bool narrationWasPlaying;
    [SerializeField, HideInInspector] private bool headset;
    private bool adopted;
    private bool loadFailureLogged;

    public bool IsVisible => currentFocus.IsValid;
    public bool IsPinned => pinned;
    public string ActiveTab => activeTab;
    public string FocusedEntryId => currentFocus.EntryId;
    public string FocusedFigureCode => currentFocus.FigureCode;

    public void NextTab()
    {
        StepTab(1);
    }

    public void PreviousTab()
    {
        StepTab(-1);
    }

    public void SelectTab(string tab)
    {
        if (!availableTabs.Contains(tab))
        {
            return;
        }

        activeTab = tab;
        if (narrator != null)
        {
            narrator.Stop();
        }

        RefreshContent();
        if (autoPlayNarration)
        {
            PlayNarration();
        }
    }

    /// <summary>Keeps the current panel while the user looks elsewhere (G).</summary>
    public void TogglePinned()
    {
        pinned = !pinned && currentFocus.IsValid;
        RefreshContent();
    }

    /// <summary>Plays or stops the narration of the visible tab (N).</summary>
    public void PlayNarration()
    {
        if (narrator != null && currentFocus.IsValid)
        {
            narrator.Toggle(ConstellationInfoCatalogLoader.NarrationId(currentFocus.EntryId, activeTab));
            RefreshContent();
        }
    }

    private void Awake()
    {
        EnsureReferences();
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
        if (!Application.isPlaying)
        {
            return;
        }

        HandleRuntimeKeys();
        if (Time.unscaledTime >= nextScanTime)
        {
            EnsureReferences();
            float elapsed = Mathf.Max(0f, Time.unscaledTime - lastScanTime);
            lastScanTime = Time.unscaledTime;
            nextScanTime = Time.unscaledTime + scanIntervalSeconds;
            ScanFocus(elapsed);
        }

        // The footer offers "escuchar" again once a clip ends on its own.
        bool narrationPlaying = narrator != null && narrator.IsPlaying;
        if (narrationPlaying != narrationWasPlaying)
        {
            narrationWasPlaying = narrationPlaying;
            RefreshContent();
        }

        UpdateFadeAndPose();
    }

    private void ScanFocus(float elapsedSeconds)
    {
        if (!EnsureCatalogs())
        {
            return;
        }

        bool detailOpen = starDetailController != null && starDetailController.HasSelectedStar;
        if (pinned && !detailOpen)
        {
            return;
        }

        Focus focus = detailOpen ? default : ResolveFocus();
        if (focus.IsValid && focus.SameAs(currentFocus))
        {
            candidateSeconds = 0f;
            lostSeconds = 0f;
            return;
        }

        if (!focus.IsValid)
        {
            candidateSeconds = 0f;
            lostSeconds += elapsedSeconds;
            if (currentFocus.IsValid && (detailOpen || lostSeconds >= hideDelaySeconds))
            {
                ShowFocus(default);
            }

            return;
        }

        lostSeconds = 0f;
        candidateSeconds = focus.SameAs(candidateFocus) ? candidateSeconds + elapsedSeconds : 0f;
        candidateFocus = focus;
        if (candidateSeconds >= dwellSeconds)
        {
            ShowFocus(focus);
        }
    }

    private Focus ResolveFocus()
    {
        if (vaultRenderer == null || !vaultRenderer.IsCatalogReady || targetCamera == null)
        {
            return default;
        }

        // In the headset only the controller's beam points, as for the star card. With the beam on
        // a panel (this card's tabs and Listen button, for one) the figure stays; with the
        // controller asleep there is none.
        Vector3 origin = targetCamera.transform.position;
        Vector3 forward = targetCamera.transform.forward;
        if (VrRigController.TryGetSkyPointer(out Ray pointer))
        {
            origin = pointer.origin;
            forward = pointer.direction;
        }
        else if (VrRuntime.IsActive)
        {
            return VrRigController.IsAimOnPanel ? currentFocus : default;
        }

        Vector3 viewDirection = DomeDirection(origin, forward);
        float horizonY = Mathf.Sin(vaultRenderer.HorizonAltitudeDegrees * Mathf.Deg2Rad);
        if (vaultRenderer.HorizonClippingEnabled && viewDirection.y < horizonY)
        {
            return default;
        }

        if (solarBodyRenderer != null && solarBodyRenderer.TryFindSunInView(origin, forward, starFocusDegrees, out _))
        {
            return MakeFocus("Sun");
        }

        ConstellationLineCatalog lineCatalog = overlayRenderer != null && overlayRenderer.Catalog != null
            ? overlayRenderer.Catalog
            : modernCatalog;
        string figureCode = FindClosestFigure(lineCatalog, viewDirection, horizonY);
        if (!string.IsNullOrEmpty(figureCode))
        {
            return MakeFocus(figureCode);
        }

        Vector3 raDecDirection = vaultRenderer.RaDecToWorld.inverse.MultiplyVector(viewDirection);
        if (Math.Abs(CelestialSphereMath.GalacticLatitudeDegrees(raDecDirection)) <= milkyWayLatitudeDegrees)
        {
            return MakeFocus("MilkyWay");
        }

        if (vaultRenderer.TryFindStarInView(origin, forward, starFocusDegrees, out StellarVaultRenderer.StarInfo star)
            && !string.IsNullOrWhiteSpace(star.Constellation))
        {
            return MakeFocus(star.Constellation.Trim());
        }

        return default;
    }

    private string FindClosestFigure(ConstellationLineCatalog lineCatalog, Vector3 viewDirection, float horizonY)
    {
        if (lineCatalog == null)
        {
            return null;
        }

        string bestCode = null;
        float bestDegrees = figureFocusDegrees;
        bool clip = vaultRenderer.HorizonClippingEnabled;
        foreach (ConstellationLineFigure figure in lineCatalog.Figures)
        {
            foreach (ConstellationLinePath path in figure.Polylines)
            {
                IReadOnlyList<int> hipIds = path.HipIds;
                for (int index = 0; index < hipIds.Count - 1; index++)
                {
                    if (!vaultRenderer.TryGetStarDirectionByHipId(hipIds[index], out Vector3 first, out _)
                        || !vaultRenderer.TryGetStarDirectionByHipId(hipIds[index + 1], out Vector3 second, out _)
                        || clip && first.y < horizonY && second.y < horizonY)
                    {
                        continue;
                    }

                    float degrees = CelestialSphereMath.AngularDistanceToArcDegrees(viewDirection, first, second);
                    if (degrees < bestDegrees)
                    {
                        bestDegrees = degrees;
                        bestCode = figure.Code;
                    }
                }
            }

            // Looking anywhere inside a ring counts as looking at its figure.
            foreach (ConstellationLineRing ring in figure.Rings)
            {
                Vector3 sum = Vector3.zero;
                foreach (int hipId in ring.HipIds)
                {
                    if (vaultRenderer.TryGetStarDirectionByHipId(hipId, out Vector3 direction, out _))
                    {
                        sum += direction;
                    }
                }

                if (sum.sqrMagnitude < 1e-8f || clip && sum.normalized.y < horizonY)
                {
                    continue;
                }

                float degrees = Mathf.Max(0f, Vector3.Angle(viewDirection, sum) - ring.radiusDegrees);
                if (degrees < bestDegrees)
                {
                    bestDegrees = degrees;
                    bestCode = figure.Code;
                }
            }
        }

        return bestCode;
    }

    private Focus MakeFocus(string id)
    {
        if (!infoCatalog.TryGetEntry(id, out ConstellationInfoEntry entry))
        {
            return default;
        }

        string lensTab = cultureController != null ? cultureController.CultureTab : ConstellationInfoTabs.WhatIs;
        if (entry.IsCulturalFigure && infoCatalog.TryGetEntry(entry.hostCode, out ConstellationInfoEntry host))
        {
            return new Focus
            {
                EntryId = host.id,
                FigureCode = entry.id,
                Title = entry.name,
                Subtitle = entry.subtitle,
                PreferredTab = entry.culture
            };
        }

        string subtitle = entry.subtitle;
        if (entry.IsConstellation && modernCatalog != null && modernCatalog.TryGetFigure(entry.iauCode, out ConstellationLineFigure modern))
        {
            subtitle = $"Constelación · en latín, {modern.DisplayName}";
        }

        return new Focus
        {
            EntryId = entry.id,
            FigureCode = string.Empty,
            Title = entry.name,
            Subtitle = subtitle,
            PreferredTab = lensTab
        };
    }

    private void ShowFocus(Focus focus)
    {
        bool wasVisible = currentFocus.IsValid;
        currentFocus = focus;
        candidateSeconds = 0f;
        if (narrator != null)
        {
            narrator.Stop();
        }

        if (!focus.IsValid)
        {
            pinned = false;
            return;
        }

        BuildPanel();
        infoCatalog.TryGetEntry(focus.EntryId, out ConstellationInfoEntry entry);
        availableTabs.Clear();
        foreach (string tab in ConstellationInfoTabs.Ordered)
        {
            if (tab == ConstellationInfoTabs.WhatIs || entry.TryGetSection(tab, out _))
            {
                availableTabs.Add(tab);
            }
        }

        activeTab = availableTabs.Contains(focus.PreferredTab) ? focus.PreferredTab : ConstellationInfoTabs.WhatIs;
        RefreshContent();
        if (!wasVisible)
        {
            hasPose = false;
        }

        if (autoPlayNarration)
        {
            PlayNarration();
        }
    }

    private void RefreshContent()
    {
        if (!currentFocus.IsValid || panelRect == null
            || !infoCatalog.TryGetEntry(currentFocus.EntryId, out ConstellationInfoEntry entry))
        {
            return;
        }

        titleText.text = currentFocus.Title;
        RefreshPicture();
        titleText.rectTransform.anchoredPosition = new Vector2(headerLeft, -Padding);
        ((RectTransform)listenButton.transform).anchoredPosition = new Vector2(headerLeft, -ListenTop);
        LayoutTabs();
        bodyText.text = BuildBody(entry, activeTab);

        // A button for the voice, so a child who cannot read yet finds it on the card itself.
        string narrationId = ConstellationInfoCatalogLoader.NarrationId(entry.id, activeTab);
        bool hasNarration = narrator != null && narrator.HasClip(narrationId);
        bool narrating = hasNarration && narrator.CurrentClipId == narrationId;
        listenButton.SetActive(hasNarration);
        listenLabel.text = narrating ? "Callar" : "Escuchar";
        UiTheme.SetButtonState(listenButton.GetComponent<Button>(), !narrating, listenLabel);
        float titleWidth = cardWidth - headerLeft - Padding;
        titleText.rectTransform.sizeDelta = new Vector2(titleWidth, TitleHeight);

        RectTransform bodyRect = bodyText.rectTransform;
        bodyRect.anchoredPosition = new Vector2(Padding, -BodyTop);
        float bodyHeight = Mathf.Min(MaxBodyHeight, bodyText.preferredHeight + 6f);
        bodyRect.sizeDelta = new Vector2(cardWidth - Padding * 2f, bodyHeight);
        panelRect.sizeDelta = new Vector2(cardWidth, BodyTop + bodyHeight + Padding);
    }

    private string BuildBody(ConstellationInfoEntry entry, string tab)
    {
        StringBuilder builder = new StringBuilder();
        entry.TryGetSection(tab, out ConstellationInfoSection section);
        if (section != null)
        {
            if (!string.IsNullOrWhiteSpace(section.title))
            {
                builder.Append("<b><color=#").Append(ColorUtility.ToHtmlStringRGB(UiTheme.InkAccent)).Append('>')
                    .Append(section.title).Append("</color></b>\n");
            }

            builder.Append(section.text);
        }
        else if (tab == ConstellationInfoTabs.WhatIs && !string.IsNullOrWhiteSpace(entry.meaning))
        {
            builder.Append(entry.meaning);
        }

        if (tab == ConstellationInfoTabs.WhatIs && entry.IsConstellation)
        {
            AppendComputedFacts(builder, entry.iauCode);
        }

        if (section != null)
        {
            // How sure the experts are, in one quiet line. The sources stay in the catalogue and
            // its documentation: in small letters on the card they were only clutter for a child.
            string certainty = section.CertaintyDisplayText;
            if (!string.IsNullOrEmpty(certainty))
            {
                builder.Append("\n\n<i><color=#").Append(ColorUtility.ToHtmlStringRGB(UiTheme.InkMutedColor)).Append('>')
                    .Append(certainty).Append("</color></i>");
            }
        }

        return builder.ToString();
    }

    /// <summary>Facts derived from the HYG catalogue and the observer, never typed by hand.</summary>
    private void AppendComputedFacts(StringBuilder builder, string code)
    {
        List<string> facts = new List<string>();
        if (vaultRenderer.TryGetBrightestStarInConstellation(code, false, out StellarVaultRenderer.StarInfo brightest)
            && brightest.HasProperName)
        {
            facts.Add($"Su estrella más brillante es {brightest.DisplayName}.");
        }

        if (TryGetFigureCentre(code, out double rightAscensionHours, out double declinationDegrees, out bool aboveHorizon))
        {
            double latitude = localSkyController != null && localSkyController.HasActiveLocation
                ? localSkyController.ActiveLocation.LatitudeDegrees
                : 23.2d;
            double highestAltitude = 90d - Math.Abs(latitude - declinationDegrees);
            if (highestAltitude <= 0d)
            {
                facts.Add("Desde aquí nunca sale sobre el horizonte.");
            }
            else
            {
                facts.Add($"Se ve mejor en las noches de {BestMonth(rightAscensionHours)}.");
                if (highestAltitude < 15d)
                {
                    facts.Add("Desde aquí se ve muy bajita sobre el horizonte.");
                }
            }

            // Only the surprise is worth a line: a figure you are looking at is above the horizon.
            if (vaultRenderer.HorizonClippingEnabled && !aboveHorizon && highestAltitude > 0d)
            {
                facts.Add("Ahora mismo está debajo del horizonte.");
            }
        }

        if (facts.Count == 0)
        {
            return;
        }

        builder.Append("\n");
        foreach (string fact in facts)
        {
            builder.Append("\n• ").Append(fact);
        }
    }

    /// <summary>
    /// Mean J2000 position of the modern figure's stars, recovered from the rendered directions
    /// so it includes any yaw offset applied to the catalogue.
    /// </summary>
    private bool TryGetFigureCentre(string code, out double rightAscensionHours, out double declinationDegrees, out bool aboveHorizon)
    {
        rightAscensionHours = 0d;
        declinationDegrees = 0d;
        aboveHorizon = false;
        if (modernCatalog == null || !modernCatalog.TryGetFigure(code, out ConstellationLineFigure figure))
        {
            return false;
        }

        Vector3 worldSum = Vector3.zero;
        foreach (ConstellationLinePath path in figure.Polylines)
        {
            foreach (int hipId in path.HipIds)
            {
                if (vaultRenderer.TryGetStarDirectionByHipId(hipId, out Vector3 direction, out _))
                {
                    worldSum += direction;
                }
            }
        }

        if (worldSum.sqrMagnitude < 1e-8f)
        {
            return false;
        }

        Vector3 worldCentre = worldSum.normalized;
        aboveHorizon = worldCentre.y >= Mathf.Sin(vaultRenderer.HorizonAltitudeDegrees * Mathf.Deg2Rad);
        Vector3 raDec = vaultRenderer.RaDecToWorld.inverse.MultiplyVector(worldCentre);
        CelestialSphereMath.DirectionToRaDec(raDec, out double ra, out double dec);
        rightAscensionHours = ra * 12d / Math.PI;
        declinationDegrees = dec * 180d / Math.PI;
        return true;
    }

    /// <summary>
    /// Month in which the figure crosses the meridian at about 9 p.m.: at the March equinox local
    /// midnight has sidereal time 12h, and it advances 3.94 minutes a day.
    /// </summary>
    private static string BestMonth(double rightAscensionHours)
    {
        const double MarchEquinoxDayOfYear = 80d;
        const double SiderealHoursPerDay = 24d / 365.2422d;
        double day = MarchEquinoxDayOfYear + (rightAscensionHours - 9d) / SiderealHoursPerDay;
        day = (day % 365.2422d + 365.2422d) % 365.2422d;
        DateTime date = new DateTime(2025, 1, 1).AddDays(day);
        return MonthNames[date.Month - 1];
    }

    private void StepTab(int step)
    {
        if (availableTabs.Count == 0)
        {
            return;
        }

        int index = availableTabs.IndexOf(activeTab);
        index = (index + step + availableTabs.Count) % availableTabs.Count;
        SelectTab(availableTabs[index]);
    }

    private Vector3 DomeDirection(Vector3 origin, Vector3 forward)
    {
        // Where the view ray meets the dome, seen from the sky centre: the observer may sit a
        // little away from the centre the stars are drawn around.
        Vector3 offset = origin - vaultRenderer.SkyCenterWorldPosition;
        float radius = vaultRenderer.VaultRadius;
        float b = Vector3.Dot(offset, forward);
        float c = offset.sqrMagnitude - radius * radius;
        float discriminant = b * b - c;
        if (discriminant < 0f)
        {
            return forward.normalized;
        }

        return (offset + forward * (-b + Mathf.Sqrt(discriminant))).normalized;
    }

    /// <summary>
    /// In the headset the card lives in the room (<see cref="VrWorldPanel"/>): below the line of
    /// sight, left of the floating menu, and movable with the controller.
    /// </summary>
    private void PlaceInRoom()
    {
        if (canvasObject == null || targetCamera == null)
        {
            return;
        }

        grabbable = canvasObject.GetComponent<VrGrabbable>();
        if (grabbable == null)
        {
            grabbable = canvasObject.AddComponent<VrGrabbable>();
        }

        worldPanel = canvasObject.GetComponent<VrWorldPanel>();
        if (worldPanel == null)
        {
            worldPanel = canvasObject.AddComponent<VrWorldPanel>();
        }

        worldPanel.Initialize(targetCamera.transform, headsetYawDegrees, headsetElevationDegrees, panelDistanceMeters);
    }

    private void UpdateFadeAndPose()
    {
        if (canvasObject == null)
        {
            return;
        }

        // Hidden while the player looks at the floating menu (it would show through its glass).
        bool menuInView = targetCamera != null && VrFloatingMenu.IsAnyLookedAt(targetCamera.transform);
        float target = currentFocus.IsValid && !menuInView ? 1f : 0f;
        canvasGroup.alpha = fadeSeconds <= 0f ? target : Mathf.MoveTowards(canvasGroup.alpha, target, Time.unscaledDeltaTime / fadeSeconds);
        canvasGroup.interactable = currentFocus.IsValid;
        canvasGroup.blocksRaycasts = currentFocus.IsValid;
        bool visible = canvasGroup.alpha > 0.001f;
        if (canvasObject.activeSelf != visible)
        {
            canvasObject.SetActive(visible);
        }

        if (!visible || targetCamera == null)
        {
            return;
        }

        Transform head = targetCamera.transform;
        if (grabbable != null && grabbable.IsHeld || worldPanel != null && worldPanel.isActiveAndEnabled)
        {
            // In the headset the card lives in the room (VrWorldPanel places it).
            return;
        }

        // In the headset the offset ignores the head's roll, so tilting the head never swings it.
        Vector3 desired = headset
            ? VrPanelPose.PositionInView(head, panelOffsetMeters, panelDistanceMeters)
            : head.position + head.rotation * new Vector3(panelOffsetMeters.x, panelOffsetMeters.y, panelDistanceMeters);
        Transform panel = canvasObject.transform;
        if (!hasPose)
        {
            panel.position = desired;
            hasPose = true;
            following = false;
        }
        else
        {
            float angle = Vector3.Angle(panel.position - head.position, desired - head.position);
            if (angle > followAngleDegrees)
            {
                following = true;
            }

            if (following)
            {
                panel.position = Vector3.Lerp(panel.position, desired, 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime));
                following = angle > 1.5f;
            }
        }

        // Parallel to the view, like a page held in front of the eyes, so it is never skewed on a
        // flat screen. In the headset it faces the eyes and stays level with the horizon.
        panel.rotation = headset ? VrPanelPose.FacingRotation(panel.position, head) : head.rotation;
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
        canvasObject.SetActive(false);
        return canvasObject;
    }

    private void BuildPanel()
    {
        if (canvasObject != null)
        {
            // A card saved in the scene: only what is not saved with it is set up again.
            if (!adopted && Application.isPlaying)
            {
                adopted = true;
                canvasObject.GetComponent<Canvas>().worldCamera = targetCamera;
                canvasGroup.alpha = 0f;
#if ENABLE_INPUT_SYSTEM
                if (VrRuntime.IsActive)
                {
                    canvasObject.GetComponent<GraphicRaycaster>().enabled = false;
                    if (canvasObject.GetComponent<UnityEngine.InputSystem.UI.TrackedDeviceRaycaster>() == null)
                    {
                        canvasObject.AddComponent<UnityEngine.InputSystem.UI.TrackedDeviceRaycaster>();
                    }
                }
#endif
                VrDesktopPreview.Register(canvasObject.GetComponent<RectTransform>(), panelRect, VrPanelSlot.ConstellationCard);
                if (VrRuntime.UsesHeadsetUi)
                {
                    PlaceInRoom();
                }
            }

            return;
        }

        adopted = true;

        headset = VrRuntime.UsesHeadsetUi;
        canvasObject = new GameObject("Constellation Info Panel", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = targetCamera;
        canvas.sortingOrder = 50;
        canvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        canvasGroup = canvasObject.GetComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
#if ENABLE_INPUT_SYSTEM
        if (VrRuntime.IsActive)
        {
            // Lets the Touch controller's beam press the tabs. There is no mouse in the headset,
            // and the screen raycaster would test the corner pixel of an unused screen position.
            canvasObject.GetComponent<GraphicRaycaster>().enabled = false;
            canvasObject.AddComponent<UnityEngine.InputSystem.UI.TrackedDeviceRaycaster>();
        }
#endif

        RectTransform root = canvasObject.GetComponent<RectTransform>();
        root.sizeDelta = new Vector2(cardWidth, 600f);
        root.localScale = Vector3.one * metersPerUnit;

        GameObject panelObject = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panelObject.transform.SetParent(root, false);
        panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        Image background = panelObject.GetComponent<Image>();
        // An information card: a page of an astronomer's notebook, in ink.
        UiTheme.StyleNotebook(background, 44f);
        // In the headset the whole card stops the beam: a trigger press between two tabs must
        // not zoom the star hidden behind the panel.
        background.raycastTarget = headset;
        if (headset)
        {
            VrDesktopPreview.Register(root, panelRect, VrPanelSlot.ConstellationCard);
            // Lives in the room, low on the left; the trigger or grip on it moves it.
            PlaceInRoom();
            Color ink = UiTheme.InkMutedColor;
            Image grip = UiTheme.CreateIcon(panelRect, UiIcon.Grip, 40f, new Color(ink.r, ink.g, ink.b, 0.45f));
            SetTopRect(grip.rectTransform, cardWidth - 40f - 18f, 4f, 40f, 30f);
        }

        titleText = CreateText("Title", panelRect, TitleFontSize, FontStyle.Bold, UiTheme.InkColor);
        titleText.alignment = TextAnchor.MiddleLeft;
        titleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        SetTopRect(titleText.rectTransform, Padding, Padding, cardWidth - Padding * 2f, TitleHeight);
        bodyText = CreateText("Body", panelRect, BodyFontSize, FontStyle.Normal, UiTheme.InkColor);
        bodyText.supportRichText = true;
        // Written onto the page whenever the figure or the tab changes.
        bodyText.gameObject.AddComponent<UiWriteOn>();
        bodyText.lineSpacing = 1.12f;
        SetTopRect(bodyText.rectTransform, Padding, BodyTop, cardWidth - Padding * 2f, 200f);

        listenButton = new GameObject("Listen Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        listenButton.transform.SetParent(panelRect, false);
        SetTopRect((RectTransform)listenButton.transform, Padding, ListenTop, ListenWidth, ListenHeight);
        listenBackground = listenButton.GetComponent<Image>();
        Button listen = listenButton.GetComponent<Button>();
        listen.targetGraphic = listenBackground;
        listen.navigation = new Navigation { mode = Navigation.Mode.None };
        UiTheme.StyleButton(listen, ListenHeight * 0.5f, true);
        listenLabel = CreateText("Label", listenButton.transform, TabFontSize, FontStyle.Bold, UiTheme.TextOnGold);
        listenLabel.alignment = TextAnchor.MiddleCenter;
        RectTransform listenLabelRect = listenLabel.rectTransform;
        listenLabelRect.anchorMin = Vector2.zero;
        listenLabelRect.anchorMax = Vector2.one;
        listenLabelRect.offsetMin = Vector2.zero;
        listenLabelRect.offsetMax = Vector2.zero;
        UiBinding.OnClick(listenButton.GetComponent<Button>(), PlayNarration);
        listenButton.SetActive(false);
    }

    /// <summary>The focused figure (a constellation or a Mexica or Maya figure) drawn in its box.</summary>
    private void RefreshPicture()
    {
        if (picture == null)
        {
            picture = ConstellationThumbnail.CreateFramed(panelRect, PictureSize);
            pictureFrame = picture.transform.parent.parent.gameObject;
            SetTopRect((RectTransform)pictureFrame.transform, Padding, Padding, PictureSize, PictureSize);
        }

        string code = string.IsNullOrEmpty(currentFocus.FigureCode) ? currentFocus.EntryId : currentFocus.FigureCode;
        if (code != shownPictureCode)
        {
            shownPictureCode = code;
            bool shown = picture.Show(code, vaultRenderer);
            pictureFrame.SetActive(shown);
            headerLeft = shown ? Padding + PictureSize + PictureGap : Padding;
        }
    }

    private void LayoutTabs()
    {
        // Section tabs on the sheet's top edge, like a notebook's dividers: each as wide as its
        // word, left to right from the binder's side. When five do not fit at the usual size
        // their letters shrink together, never wrapping a word onto two lines.
        const float Margin = 22f;
        const float MinimumWidth = 104f;
        int count = Mathf.Max(1, availableTabs.Count);
        float row = cardWidth - TabInset * 2f - TabGap * (count - 1);
        float words = MeasureTabs(Mathf.RoundToInt(TabFontSize));
        if (words + Margin * 2f * count > row && words > 0f)
        {
            int fitting = Mathf.FloorToInt(TabFontSize * (row - Margin * 2f * count) / words);
            MeasureTabs(Mathf.Max(18, fitting));
        }

        float left = TabInset;
        for (int index = 0; index < availableTabs.Count; index++)
        {
            TabButton button = tabButtons[index];
            bool open = button.Tab == activeTab;
            float width = Mathf.Max(MinimumWidth, button.Label.preferredWidth + Margin * 2f);
            float height = open ? TabHeight + OpenTabRise + OpenTabOverlap : TabHeight;
            float top = open ? -(TabHeight + OpenTabRise) : -TabHeight;
            SetTopRect((RectTransform)button.Root.transform, left, top, width, height);
            // The words sit low on the tab, the icon above them; the open tab's overlap with
            // the sheet stays empty.
            RectTransform labelRect = button.Label.rectTransform;
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 0f);
            labelRect.pivot = new Vector2(0.5f, 0f);
            labelRect.sizeDelta = new Vector2(0f, TabFontSize + 8f);
            labelRect.anchoredPosition = new Vector2(0f, (open ? OpenTabOverlap : 0f) + 6f);
            if (button.Icon != null)
            {
                RectTransform iconRect = button.Icon.rectTransform;
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 1f);
                iconRect.pivot = new Vector2(0.5f, 1f);
                iconRect.anchoredPosition = new Vector2(0f, -10f);
            }

            UiTheme.SetSectionTabState(button.Root.GetComponent<Button>(), open, button.Label, true);
            left += width + TabGap;
        }
    }

    /// <summary>Shows the tabs of the current figure at <paramref name="fontSize"/>; returns their words' total width.</summary>
    private float MeasureTabs(int fontSize)
    {
        float words = 0f;
        for (int index = 0; index < ConstellationInfoTabs.Ordered.Length; index++)
        {
            TabButton button = GetTabButton(index);
            bool shown = index < availableTabs.Count;
            button.Root.SetActive(shown);
            if (shown)
            {
                button.Tab = availableTabs[index];
                button.Label.text = ConstellationInfoTabs.DisplayName(button.Tab);
                button.Label.fontStyle = FontStyle.Bold;
                button.Label.fontSize = fontSize;
                button.Label.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (button.Icon != null)
                {
                    button.Icon.sprite = UiTheme.Icon(TabIcon(button.Tab));
                }

                words += button.Label.preferredWidth;
            }
        }

        return words;
    }

    /// <summary>The picture on a section tab: the star, the Greek column, the Mexica sun, the Maya pyramid, the map pin.</summary>
    private static UiIcon TabIcon(string tab)
    {
        switch (tab)
        {
            case ConstellationInfoTabs.Greek:
                return UiIcon.Column;
            case ConstellationInfoTabs.Mexica:
                return UiIcon.Sun;
            case ConstellationInfoTabs.Maya:
                return UiIcon.Pyramid;
            case ConstellationInfoTabs.MexicoToday:
                return UiIcon.Pin;
            default:
                return UiIcon.Star;
        }
    }

    private TabButton GetTabButton(int index)
    {
        while (tabButtons.Count <= index)
        {
            GameObject root = new GameObject("Tab", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            root.transform.SetParent(panelRect, false);
            TabButton tabButton = new TabButton
            {
                Root = root,
                Background = root.GetComponent<Image>(),
                Label = CreateText("Label", root.transform, TabFontSize, FontStyle.Bold, UiTheme.InkColor)
            };
            tabButton.Label.alignment = TextAnchor.MiddleCenter;
            tabButton.Icon = UiTheme.CreateIcon(root.transform, UiIcon.Star, TabIconSize, UiTheme.InkMutedColor);
            Button tab = root.GetComponent<Button>();
            tab.targetGraphic = tabButton.Background;
            tab.navigation = new Navigation { mode = Navigation.Mode.None };
            UiTheme.StyleSectionTab(tab, 24f, false, true);
            tab.onClick.AddListener(() => SelectTab(tabButton.Tab));
            tabButtons.Add(tabButton);
        }

        return tabButtons[index];
    }

    private static Text CreateText(string name, Transform parent, float fontSize, FontStyle style, Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        Text text = textObject.GetComponent<Text>();
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.font = font != null ? font : Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = Mathf.RoundToInt(fontSize);
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    private static void SetTopRect(RectTransform rect, float left, float top, float width, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(left, -top);
        rect.sizeDelta = new Vector2(width, height);
    }

    private bool EnsureCatalogs()
    {
        if (infoCatalog != null && modernCatalog != null)
        {
            return true;
        }

        if (ConstellationInfoCatalogLoader.TryLoad(out infoCatalog, out string error)
            && ConstellationLineCatalogLoader.TryLoad(out modernCatalog, out error))
        {
            return true;
        }

        if (!loadFailureLogged)
        {
            Debug.LogError($"No se pudo preparar el panel de constelaciones: {error}", this);
            loadFailureLogged = true;
        }

        return false;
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

        if (overlayRenderer == null)
        {
            overlayRenderer = FindAnyObjectByType<ConstellationOverlayRenderer>();
        }

        if (cultureController == null)
        {
            cultureController = FindAnyObjectByType<SkyCultureController>();
        }

        if (narrator == null)
        {
            narrator = GetComponent<ConstellationNarrator>();
        }

        if (starDetailController == null)
        {
            starDetailController = GetComponent<StarDetailController>();
        }

        if (solarBodyRenderer == null)
        {
            solarBodyRenderer = FindAnyObjectByType<SolarBodyRenderer>();
        }

        if (localSkyController == null)
        {
            localSkyController = FindAnyObjectByType<LocalSkyController>();
        }
    }

    private void HandleRuntimeKeys()
    {
        if (!enableRuntimeKeys)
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
            if (keyboard.tKey.wasPressedThisFrame)
            {
                StepTab(keyboard.shiftKey.isPressed ? -1 : 1);
            }

            if (keyboard.gKey.wasPressedThisFrame)
            {
                TogglePinned();
            }

            if (keyboard.nKey.wasPressedThisFrame)
            {
                PlayNarration();
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!readInputSystem)
        {
            if (Input.GetKeyDown(KeyCode.T))
            {
                StepTab(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
            }

            if (Input.GetKeyDown(KeyCode.G))
            {
                TogglePinned();
            }

            if (Input.GetKeyDown(KeyCode.N))
            {
                PlayNarration();
            }
        }
#endif
    }
}
