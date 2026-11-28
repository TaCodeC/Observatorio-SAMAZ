using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>Whose figures are drawn over the real stars.</summary>
public enum SkyCulture
{
    Moderna,
    Mexica,
    Maya
}

/// <summary>
/// "Cultural lenses": the same catalogue stars redrawn as the figures of another culture.
/// Switching only swaps the HIP topology given to <see cref="ConstellationOverlayRenderer"/>,
/// so every figure still lands exactly on HYG positions. It also writes the figure names on the
/// sky in Spanish (modern) or in Nahuatl and Mayan languages.
/// </summary>
[DisallowMultipleComponent]
public sealed class SkyCultureController : MonoBehaviour
{
    private const string MexicaResourcePath = "Constellations/Cultures/MexicaConstellationLines";
    private const string MayaResourcePath = "Constellations/Cultures/MayaConstellationLines";

    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private ConstellationOverlayRenderer overlayRenderer;
    [SerializeField] private ConstellationArtRenderer artRenderer;

    [Header("Cultura")]
    [SerializeField] private SkyCulture culture = SkyCulture.Moderna;
    [SerializeField] private bool enableRuntimeToggleKey = true;
    [Tooltip("Turquesa, la piedra preciosa (xihuitl) de los mexicas.")]
    [SerializeField] private Color mexicaLineColor = new Color(0.25f, 0.9f, 0.8f, 0.85f);
    [Tooltip("Verde jade, la piedra más preciada por los mayas.")]
    [SerializeField] private Color mayaLineColor = new Color(0.45f, 0.95f, 0.45f, 0.85f);
    [Tooltip("Hueco junto a las estrellas en las figuras mesoamericanas, respecto al de las modernas.")]
    [SerializeField, Range(0f, 1f)] private float cultureStarGapScale = 0.35f;

    [Header("Nombres en el cielo")]
    [SerializeField] private bool showLabels = true;
    [Tooltip("Altura de las letras, en grados.")]
    [SerializeField, Range(0.3f, 3f)] private float labelHeightDegrees = 0.9f;
    [Tooltip("Separación entre la figura y su nombre, hacia el horizonte, en grados.")]
    [SerializeField, Range(0f, 8f)] private float labelOffsetDegrees = 2.2f;
    [SerializeField] private Color modernLabelColor = new Color(0.62f, 0.76f, 1f, 0.8f);

    private const int LabelFontSize = 48;

    private readonly List<Text> labelPool = new List<Text>();
    private ConstellationInfoCatalog infoCatalog;
    private GameObject labelCanvasObject;
    private ConstellationOverlayMode overlayModeBeforeCulture = ConstellationOverlayMode.Mission;
    private bool artEnabledBeforeCulture;
    private bool cultureApplied;
    private SkyCulture appliedCulture = SkyCulture.Moderna;
    private int observedFrameRevision = int.MinValue;
    private ConstellationOverlayMode observedOverlayMode;
    private string observedActiveCode;
    private bool labelsDirty = true;

    public SkyCulture Culture => culture;

    public string CultureDisplayName
    {
        get
        {
            switch (culture)
            {
                case SkyCulture.Mexica:
                    return "mexica";
                case SkyCulture.Maya:
                    return "maya";
                default:
                    return "moderno";
            }
        }
    }

    /// <summary>Panel tab that belongs to the active lens; the general tab for the modern sky.</summary>
    public string CultureTab
    {
        get
        {
            switch (culture)
            {
                case SkyCulture.Mexica:
                    return ConstellationInfoTabs.Mexica;
                case SkyCulture.Maya:
                    return ConstellationInfoTabs.Maya;
                default:
                    return ConstellationInfoTabs.WhatIs;
            }
        }
    }

    /// <summary>
    /// The culture a figure code belongs to: Mex-… figures are Mexica, Maya-… figures Maya, and
    /// IAU codes modern.
    /// </summary>
    public static SkyCulture CultureOfFigure(string figureCode)
    {
        string code = figureCode ?? string.Empty;
        if (code.StartsWith("Mex-", System.StringComparison.OrdinalIgnoreCase))
        {
            return SkyCulture.Mexica;
        }

        return code.StartsWith("Maya-", System.StringComparison.OrdinalIgnoreCase) ? SkyCulture.Maya : SkyCulture.Moderna;
    }

    /// <summary>Resources path of the line catalog that holds <paramref name="figureCode"/>.</summary>
    public static string LineCatalogPathFor(string figureCode)
    {
        switch (CultureOfFigure(figureCode))
        {
            case SkyCulture.Mexica:
                return MexicaResourcePath;
            case SkyCulture.Maya:
                return MayaResourcePath;
            default:
                return ConstellationLineCatalogLoader.ResourcePath;
        }
    }

    public static string CultureDisplayNameOf(SkyCulture value)
    {
        switch (value)
        {
            case SkyCulture.Mexica:
                return "mexica";
            case SkyCulture.Maya:
                return "maya";
            default:
                return "moderno";
        }
    }

    public void CycleCulture()
    {
        SetCulture((SkyCulture)(((int)culture + 1) % 3));
    }

    public void SetCulture(SkyCulture value)
    {
        culture = value;
        ApplyCulture();
    }

    private void Start()
    {
        EnsureReferences();
        ApplyCulture();
    }

    private void OnDestroy()
    {
        if (labelCanvasObject != null)
        {
            Destroy(labelCanvasObject);
        }
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        HandleRuntimeToggleKey();
        if (culture != appliedCulture || !cultureApplied)
        {
            ApplyCulture();
        }

        UpdateLabels();
    }

    private void ApplyCulture()
    {
        EnsureReferences();
        if (overlayRenderer == null)
        {
            return;
        }

        bool wasModern = !cultureApplied || appliedCulture == SkyCulture.Moderna;
        if (culture == SkyCulture.Moderna)
        {
            overlayRenderer.SetLineCatalog(null);
            overlayRenderer.ClearLineColorOverride();
            overlayRenderer.SetStarGapScale(1f);
            if (!wasModern)
            {
                overlayRenderer.SetVisibilityMode(overlayModeBeforeCulture);
                if (artRenderer != null)
                {
                    artRenderer.SetArtEnabled(artEnabledBeforeCulture);
                }
            }
        }
        else
        {
            if (wasModern)
            {
                overlayModeBeforeCulture = overlayRenderer.Mode;
                artEnabledBeforeCulture = artRenderer != null && artRenderer.ArtEnabled;
            }

            string resourcePath = culture == SkyCulture.Mexica ? MexicaResourcePath : MayaResourcePath;
            if (!ConstellationLineCatalogLoader.TryLoad(resourcePath, out ConstellationLineCatalog lineCatalog, out string error))
            {
                Debug.LogError($"No se pudieron cargar las figuras {CultureDisplayName}: {error}", this);
                return;
            }

            overlayRenderer.SetLineCatalog(lineCatalog);
            overlayRenderer.SetLineColorOverride(culture == SkyCulture.Mexica ? mexicaLineColor : mayaLineColor);
            overlayRenderer.SetStarGapScale(cultureStarGapScale);
            // These cultures have only a few figures, so all of them are shown. The Stellarium
            // illustrations belong to the modern figures and step aside.
            overlayRenderer.SetVisibilityMode(ConstellationOverlayMode.All);
            if (artRenderer != null)
            {
                artRenderer.SetArtEnabled(false);
            }
        }

        appliedCulture = culture;
        cultureApplied = true;
        labelsDirty = true;
    }

    private void UpdateLabels()
    {
        if (vaultRenderer == null || overlayRenderer == null || !vaultRenderer.IsCatalogReady)
        {
            return;
        }

        ConstellationOverlayMode mode = overlayRenderer.Mode;
        string activeCode = overlayRenderer.ActiveConstellationCode;
        if (!labelsDirty
            && observedFrameRevision == vaultRenderer.CelestialFrameRevision
            && observedOverlayMode == mode
            && observedActiveCode == activeCode)
        {
            FollowSkyCenter();
            return;
        }

        labelsDirty = false;
        observedFrameRevision = vaultRenderer.CelestialFrameRevision;
        observedOverlayMode = mode;
        observedActiveCode = activeCode;

        int used = 0;
        ConstellationLineCatalog lineCatalog = overlayRenderer.Catalog;
        if (showLabels && lineCatalog != null && mode != ConstellationOverlayMode.Hidden)
        {
            EnsureLabelCanvas();
            if (infoCatalog == null)
            {
                ConstellationInfoCatalogLoader.TryLoad(out infoCatalog, out _);
            }

            Color color = culture == SkyCulture.Mexica ? mexicaLineColor
                : culture == SkyCulture.Maya ? mayaLineColor
                : modernLabelColor;
            foreach (ConstellationLineFigure figure in lineCatalog.Figures)
            {
                if (mode == ConstellationOverlayMode.Mission
                    && !string.Equals(figure.Code, activeCode, System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!TryGetLabelDirection(figure, out Vector3 direction))
                {
                    continue;
                }

                string labelText = infoCatalog != null ? infoCatalog.DisplayNameFor(figure.Code) : figure.DisplayName;
                PlaceLabel(GetLabel(used++), labelText, direction, color);
            }
        }

        for (int index = used; index < labelPool.Count; index++)
        {
            labelPool[index].gameObject.SetActive(false);
        }

        FollowSkyCenter();
    }

    /// <summary>
    /// Mean direction of the figure's stars, nudged towards the horizon so the name sits under
    /// the figure. Hidden when that point is below the horizon.
    /// </summary>
    private bool TryGetLabelDirection(ConstellationLineFigure figure, out Vector3 direction)
    {
        Vector3 sum = Vector3.zero;
        foreach (ConstellationLinePath path in figure.Polylines)
        {
            AddStarDirections(path.HipIds, ref sum);
        }

        foreach (ConstellationLineRing ring in figure.Rings)
        {
            AddStarDirections(ring.HipIds, ref sum);
        }

        direction = Vector3.zero;
        if (sum.sqrMagnitude < 1e-8f)
        {
            return false;
        }

        Vector3 centre = sum.normalized;
        Vector3 down = Vector3.ProjectOnPlane(Vector3.down, centre);
        if (down.sqrMagnitude < 1e-6f)
        {
            down = Vector3.ProjectOnPlane(Vector3.forward, centre);
        }

        direction = Quaternion.AngleAxis(labelOffsetDegrees, Vector3.Cross(centre, down.normalized)) * centre;
        float horizonY = Mathf.Sin(vaultRenderer.HorizonAltitudeDegrees * Mathf.Deg2Rad);
        return !vaultRenderer.HorizonClippingEnabled || direction.y > horizonY;
    }

    private void AddStarDirections(IReadOnlyList<int> hipIds, ref Vector3 sum)
    {
        foreach (int hipId in hipIds)
        {
            if (vaultRenderer.TryGetStarDirectionByHipId(hipId, out Vector3 starDirection, out _))
            {
                sum += starDirection;
            }
        }
    }

    private void PlaceLabel(Text label, string text, Vector3 direction, Color color)
    {
        float distance = Mathf.Max(1f, vaultRenderer.VaultRadius - 0.6f);
        float worldHeight = 2f * distance * Mathf.Tan(labelHeightDegrees * 0.5f * Mathf.Deg2Rad);
        RectTransform rect = label.rectTransform;
        rect.localPosition = direction * distance;
        // Upright for the observer: the text's up follows the local vertical projected on the sky.
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, direction);
        if (up.sqrMagnitude < 1e-6f)
        {
            up = Vector3.ProjectOnPlane(Vector3.forward, direction);
        }

        rect.localRotation = Quaternion.LookRotation(direction, up.normalized);
        rect.localScale = Vector3.one * (worldHeight / LabelFontSize);
        label.text = text;
        label.color = color;
        label.gameObject.SetActive(true);
    }

    private Text GetLabel(int index)
    {
        while (labelPool.Count <= index)
        {
            GameObject labelObject = new GameObject("Sky Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            labelObject.transform.SetParent(labelCanvasObject.transform, false);
            Text text = labelObject.GetComponent<Text>();
            text.font = LoadBuiltinFont();
            text.fontSize = LabelFontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.rectTransform.sizeDelta = new Vector2(LabelFontSize * 12f, LabelFontSize * 1.4f);
            labelPool.Add(text);
        }

        return labelPool[index];
    }

    private void EnsureLabelCanvas()
    {
        if (labelCanvasObject != null)
        {
            return;
        }

        // One world-space canvas; each label is a child placed directly on the celestial dome.
        labelCanvasObject = new GameObject("Sky Culture Labels", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = labelCanvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 10;
        labelCanvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        RectTransform rect = labelCanvasObject.GetComponent<RectTransform>();
        rect.sizeDelta = Vector2.one;
        rect.localScale = Vector3.one;
    }

    private void FollowSkyCenter()
    {
        if (labelCanvasObject != null && vaultRenderer != null)
        {
            labelCanvasObject.transform.SetPositionAndRotation(vaultRenderer.SkyCenterWorldPosition, Quaternion.identity);
        }
    }

    private void EnsureReferences()
    {
        if (vaultRenderer == null)
        {
            vaultRenderer = GetComponent<StellarVaultRenderer>();
        }

        if (vaultRenderer == null)
        {
            vaultRenderer = FindAnyObjectByType<StellarVaultRenderer>();
        }

        if (overlayRenderer == null)
        {
            overlayRenderer = FindAnyObjectByType<ConstellationOverlayRenderer>();
        }

        if (artRenderer == null)
        {
            artRenderer = FindAnyObjectByType<ConstellationArtRenderer>();
        }
    }

    private void HandleRuntimeToggleKey()
    {
        if (!enableRuntimeToggleKey)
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
            if (keyboard.vKey.wasPressedThisFrame)
            {
                CycleCulture();
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!readInputSystem && Input.GetKeyDown(KeyCode.V))
        {
            CycleCulture();
        }
#endif
    }

    private static Font LoadBuiltinFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return font != null ? font : Resources.GetBuiltinResource<Font>("Arial.ttf");
    }
}
