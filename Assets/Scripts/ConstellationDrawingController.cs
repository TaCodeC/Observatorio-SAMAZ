using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Origen del puntero con el que se traza. La beta de escritorio apunta con el centro de la
/// pantalla; la integración con Meta Quest sólo tendrá que publicar el rayo del mando en
/// <see cref="ConstellationDrawingController.SetExternalPointerRay"/>.
/// </summary>
public enum ConstellationPointerMode
{
    ScreenCenter,
    MousePointer,
    ExternalRay
}

/// <summary>
/// Actividad de trazado de constelaciones. El jugador ancla el puntero en una estrella de la
/// figura y desde ese último punto válido va tendiendo trazos: la línea en curso sigue al
/// puntero y se engancha a la estrella apuntada, y cada confirmación fija el segmento.
/// La figura se modela como un grafo de aristas —las polilíneas de Stellarium comparten
/// estrellas—, de modo que cualquier recorrido que cubra todas las aristas completa el dibujo.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class ConstellationDrawingController : MonoBehaviour
{
    private const string LineShaderResourcePath = "Shaders/ConstellationLineURP";
    private const string GuideShaderResourcePath = "Shaders/ConstellationGuideURP";
    private const string TargetHintShaderResourcePath = "Shaders/ConstellationTargetHintURP";

    private static readonly int LineColorId = Shader.PropertyToID("_LineColor");
    private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
    private static readonly int SkyCenterId = Shader.PropertyToID("_SkyCenter");
    private static readonly int HorizonClipEnabledId = Shader.PropertyToID("_HorizonClipEnabled");
    private static readonly int HorizonClipHeightId = Shader.PropertyToID("_HorizonClipHeight");
    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int HintPulseId = Shader.PropertyToID("_Pulse");
    private static readonly int GuideEdgeSoftnessId = Shader.PropertyToID("_EdgeSoftness");
    private static readonly int GuideCoreBoostId = Shader.PropertyToID("_CoreBoost");

    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private StellarFlyCameraController flyCameraController;
    [SerializeField] private StarDetailController starDetailController;
    [SerializeField] private CelestialMissionController missionController;
    [SerializeField] private ConstellationOverlayRenderer constellationOverlayRenderer;
    [SerializeField] private ConstellationArtRenderer constellationArtRenderer;
    [SerializeField] private Camera targetCamera;

    [Header("Actividad de dibujo")]
    [Tooltip("Se usa si la misión actual no apunta a una constelación.")]
    [SerializeField] private string fallbackConstellationCode = "Ori";
    [SerializeField, Range(0.1f, 5f)] private float clickSelectionAngleDegrees = 0.75f;
    [SerializeField, Min(0.001f)] private float lineRadiusInset = 0.32f;
    [SerializeField, Min(0.005f)] private float lineWidth = 0.07f;
    [SerializeField, Range(0.25f, 12f)] private float maxArcStepDegrees = 2.5f;
    [SerializeField, Min(0.1f)] private float failureDisplaySeconds = 1.5f;
    [SerializeField] private Color successColor = new Color(0.15f, 0.92f, 1f, 0.9f);
    [SerializeField] private Color failureColor = new Color(1f, 0.06f, 0.08f, 1f);
    [SerializeField, Min(0f)] private float emissionStrength = 2.2f;

    [Header("Puntero de trazado")]
    [Tooltip("ScreenCenter apunta con el centro de la pantalla; MousePointer, con el ratón; ExternalRay, con el mando de Meta Quest (lo pone VrRigController).")]
    [SerializeField] private ConstellationPointerMode pointerMode = ConstellationPointerMode.ScreenCenter;
    [Tooltip("En el escritorio el trazo sigue al ratón: clic sobre una estrella para unirla. Desactivado, apunta el centro de la pantalla.")]
    [SerializeField] private bool useMouseOnDesktop = true;
    [Tooltip("Tolerancia angular con la que el puntero se engancha a una estrella de la figura.")]
    [SerializeField, Range(0.2f, 6f)] private float pointerSnapAngleDegrees = 1.8f;
    [SerializeField] private bool showPointerCursor = true;
    [SerializeField, Min(0.01f)] private float pointerCursorDiameter = 0.5f;
    [SerializeField, Min(0.001f)] private float pointerCursorRadiusInset = 0.9f;
    [SerializeField, Range(0.05f, 1f)] private float pointerCursorOpacity = 0.55f;
    [SerializeField] private Color pointerCursorColor = new Color(0.86f, 0.94f, 1f, 1f);
    [Tooltip("Color del trazo en curso mientras el puntero no está sobre una estrella.")]
    [SerializeField] private Color previewColor = new Color(0.62f, 0.78f, 1f, 0.45f);

    [Header("Guía traslúcida")]
    [Tooltip("Las líneas de la figura por trazar, en vidrio (alfa real, no aditiva como los trazos), de un color distinto del trazo del jugador (cian) y muy tenues: una guía, no la respuesta.")]
    [SerializeField] private Color guideLineColor = new Color(1f, 0.84f, 0.55f, 1f);
    [SerializeField, Range(0.02f, 1f)] private float guideLineOpacity = 0.16f;
    [SerializeField, Range(0.01f, 1f)] private float guideEdgeSoftness = 0.7f;
    [SerializeField, Range(0f, 2f)] private float guideCoreBoost = 0.5f;
    [SerializeField, Min(0.005f)] private float guideWidth = 0.22f;
    [SerializeField, Min(0.001f)] private float guideRadiusInset = 0.12f;
    [Tooltip("Opacidad relativa de los tramos de la guía que el jugador ya trazó.")]
    [SerializeField, Range(0f, 1f)] private float guideTracedOpacityScale = 0.22f;

    [Header("Ayuda de objetivo")]
    [Tooltip("H oculta la guía traslúcida y los marcadores de las siguientes estrellas.")]
    [SerializeField] private bool hardMode;
    [SerializeField, Min(0.01f)] private float targetHintDiameter = 0.62f;
    [SerializeField, Min(0.001f)] private float targetHintRadiusInset = 0.62f;
    [SerializeField, Range(0.05f, 1f)] private float targetHintOpacity = 0.38f;
    [SerializeField, Range(0f, 0.4f)] private float targetHintPulseScale = 0.12f;
    [SerializeField] private Color targetHintColor = new Color(0.38f, 0.88f, 1f, 1f);
    [SerializeField, Range(1, 8)] private int maxTargetHints = 3;

    private readonly List<FigureEdge> figureEdges = new List<FigureEdge>(64);
    private readonly List<int> figureHipIds = new List<int>(64);
    private readonly HashSet<int> figureHipSet = new HashSet<int>();
    private readonly Dictionary<int, List<int>> edgeIndicesByHipId = new Dictionary<int, List<int>>(64);
    private readonly List<DrawnSegment> drawnSegments = new List<DrawnSegment>(64);
    private readonly List<LineRenderer> drawnLineRenderers = new List<LineRenderer>(64);
    private readonly List<Vector3> arcPositions = new List<Vector3>(64);
    private readonly List<int> candidateHipIds = new List<int>(8);
    private readonly List<DomeQuad> targetHints = new List<DomeQuad>(4);

    private readonly List<Vector3> guideVertices = new List<Vector3>(4096);
    private readonly List<Vector2> guideUvs = new List<Vector2>(4096);
    private readonly List<Color> guideColors = new List<Color>(4096);
    private readonly List<int> guideTriangles = new List<int>(8192);

    private ConstellationLineCatalog catalog;
    private Material successMaterial;
    private Material failureMaterial;
    private Material previewMaterial;
    private Material guideMaterial;
    private Mesh guideMesh;
    private GameObject runtimeObject;
    private GameObject guideObject;
    private MeshFilter guideMeshFilter;
    private MeshRenderer guideMeshRenderer;
    private DomeQuad pointerCursor;
    private LineRenderer failureLineRenderer;
    private LineRenderer previewLineRenderer;
    private StellarFlyCameraController subscribedFlyCameraController;

    private bool drawingEnabled;
    private bool drawingCompleted;
    private bool zoomWasEnabledBeforeDrawing;
    private ConstellationOverlayMode overlayModeBeforeDrawing = ConstellationOverlayMode.Mission;
    private bool hasFailureSegment;
    private bool targetHintShaderMissingLogged;
    private bool guideShaderMissingLogged;
    private bool guideRebuildRequested;
    private int observedGuideFrameRevision = int.MinValue;
    private int tracedEdgeCount;
    private int anchorHipId;
    private int hoveredHipId;
    private PointerHover hoverKind = PointerHover.None;
    private StellarVaultRenderer.StarInfo hoveredStar;
    private Vector2 pointerScreenPosition;
    private Ray externalPointerRay;
    private bool hasExternalPointerRay;
    private bool hasPointerDirection;
    private Vector3 pointerDomeDirection = Vector3.forward;
    private DrawnSegment failureSegment;
    private float failureExpiresAt;
    private string activeConstellationCode = string.Empty;
    private string statusMessage = "Pulsa Dibujar para empezar.";

    public bool IsDrawingEnabled => drawingEnabled;
    public bool IsCompleted => drawingCompleted;
    public bool IsShowingFailure => Time.unscaledTime < failureExpiresAt;
    public bool HardMode => hardMode;
    public float Progress01 => figureEdges.Count == 0 ? 0f : tracedEdgeCount / (float)figureEdges.Count;
    public string StatusMessage => statusMessage;
    public string ActiveConstellationCode => activeConstellationCode;
    public ConstellationPointerMode PointerMode => pointerMode;
    public int TracedSegmentCount => tracedEdgeCount;
    public int TotalSegmentCount => figureEdges.Count;
    public bool HasAnchor => anchorHipId > 0;
    public int AnchorHipId => anchorHipId;
    public int HoveredHipId => hoveredHipId;

    /// <summary>
    /// The figure's name for children: the Spanish one from the constellation cards (Orión,
    /// Casiopea, Tianquiztli), else the line catalog's Latin one.
    /// </summary>
    public string ActiveConstellationDisplayName => SpanishName(activeConstellationCode);

    private string SpanishName(string code)
    {
        if (ConstellationInfoCatalogLoader.TryLoad(out ConstellationInfoCatalog cards, out _)
            && cards.TryGetEntry(code, out ConstellationInfoEntry entry)
            && !string.IsNullOrWhiteSpace(entry.name))
        {
            return entry.name;
        }

        return catalog != null && catalog.TryGetFigure(code, out ConstellationLineFigure figure)
            ? figure.DisplayName
            : code;
    }

    private void Awake()
    {
        EnsureReferences();
        // Clicking a star with the mouse has to join that star, not the one in the middle of the
        // screen. The headset switches to the controller's beam on its own.
        if (useMouseOnDesktop && !VrRuntime.IsActive && pointerMode == ConstellationPointerMode.ScreenCenter)
        {
            pointerMode = ConstellationPointerMode.MousePointer;
        }
    }

    private void OnEnable()
    {
        EnsureReferences();
        SubscribeToClickEvents();
    }

    private void OnDisable()
    {
        SubscribeToClickEvents(false);
        SetDrawingEnabled(false);
    }

    private void OnDestroy()
    {
        SubscribeToClickEvents(false);
        DestroyRuntimeObjects();
    }

    private void OnValidate()
    {
        clickSelectionAngleDegrees = Mathf.Clamp(clickSelectionAngleDegrees, 0.1f, 5f);
        pointerSnapAngleDegrees = Mathf.Clamp(pointerSnapAngleDegrees, 0.2f, 6f);
        lineRadiusInset = Mathf.Max(0.001f, lineRadiusInset);
        lineWidth = Mathf.Max(0.005f, lineWidth);
        maxArcStepDegrees = Mathf.Clamp(maxArcStepDegrees, 0.25f, 12f);
        failureDisplaySeconds = Mathf.Max(0.1f, failureDisplaySeconds);
        emissionStrength = Mathf.Max(0f, emissionStrength);
        pointerCursorDiameter = Mathf.Max(0.01f, pointerCursorDiameter);
        pointerCursorRadiusInset = Mathf.Max(0.001f, pointerCursorRadiusInset);
        pointerCursorOpacity = Mathf.Clamp(pointerCursorOpacity, 0.05f, 1f);
        guideLineOpacity = Mathf.Clamp(guideLineOpacity, 0.02f, 1f);
        guideEdgeSoftness = Mathf.Clamp(guideEdgeSoftness, 0.01f, 1f);
        guideCoreBoost = Mathf.Clamp(guideCoreBoost, 0f, 2f);
        guideWidth = Mathf.Max(0.005f, guideWidth);
        guideRadiusInset = Mathf.Max(0.001f, guideRadiusInset);
        guideTracedOpacityScale = Mathf.Clamp01(guideTracedOpacityScale);
        targetHintDiameter = Mathf.Max(0.01f, targetHintDiameter);
        targetHintRadiusInset = Mathf.Max(0.001f, targetHintRadiusInset);
        targetHintOpacity = Mathf.Clamp01(targetHintOpacity);
        targetHintPulseScale = Mathf.Clamp(targetHintPulseScale, 0f, 0.4f);
        maxTargetHints = Mathf.Clamp(maxTargetHints, 1, 8);
        guideRebuildRequested = true;
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EnsureReferences();
        SubscribeToClickEvents();

        if (WasHardModeTogglePressed())
        {
            SetHardMode(!hardMode);
        }

        if (!drawingEnabled)
        {
            return;
        }

        // El clic queda reservado para el trazado mientras la actividad está activa.
        // Esto también protege de que se pulse J en mitad de un intento.
        if (starDetailController != null && starDetailController.ZoomEnabled)
        {
            starDetailController.SetZoomEnabled(false);
        }

        string requestedCode = ResolveTargetConstellationCode();
        if (!string.Equals(requestedCode, activeConstellationCode, StringComparison.OrdinalIgnoreCase))
        {
            BeginAttempt(requestedCode);
        }

        if (WasSubmitPressed())
        {
            SubmitPointerSelection();
        }

        if (WasUndoPressed())
        {
            UndoLastStroke();
        }

        if (failureLineRenderer != null && Time.unscaledTime >= failureExpiresAt)
        {
            failureLineRenderer.gameObject.SetActive(false);
            hasFailureSegment = false;
        }
    }

    private void LateUpdate()
    {
        if (!drawingEnabled)
        {
            return;
        }

        RefreshPointerState();
        UpdateVisibleStrokes();
        UpdateGuide();
        UpdatePreviewStroke();
        UpdateTargetHints();
        UpdatePointerCursor();
    }

    /// <summary>Activa o desactiva la actividad de trazado desde el HUD de pruebas.</summary>
    public void ToggleDrawing()
    {
        SetDrawingEnabled(!drawingEnabled);
    }

    /// <summary>Activa o desactiva la ayuda visual. H alterna esto en tiempo de ejecución.</summary>
    public void SetHardMode(bool value)
    {
        if (hardMode == value)
        {
            return;
        }

        hardMode = value;
        if (hardMode)
        {
            HideTargetHints();
            HideGuide();
        }
        else
        {
            guideRebuildRequested = true;
        }
    }

    /// <summary>Cambia el origen del puntero (centro de pantalla, ratón o rayo externo de Meta).</summary>
    public void SetPointerMode(ConstellationPointerMode mode)
    {
        pointerMode = mode;
    }

    /// <summary>
    /// Publica el rayo del mando de Meta Quest. El controlador lo usa como puntero mientras el
    /// modo activo sea <see cref="ConstellationPointerMode.ExternalRay"/>.
    /// </summary>
    public void SetExternalPointerRay(Ray ray)
    {
        externalPointerRay = ray;
        hasExternalPointerRay = ray.direction.sqrMagnitude > 0.0001f;
    }

    /// <summary>Olvida el último rayo externo publicado (mando soltado o seguimiento perdido).</summary>
    public void ClearExternalPointerRay()
    {
        hasExternalPointerRay = false;
    }

    /// <summary>Fija la posición de pantalla usada en modo <see cref="ConstellationPointerMode.MousePointer"/>.</summary>
    public void SetPointerScreenPosition(Vector2 screenPosition)
    {
        pointerScreenPosition = screenPosition;
    }

    /// <summary>Inicia o cancela el intento actual.</summary>
    public void SetDrawingEnabled(bool value)
    {
        if (drawingEnabled == value)
        {
            return;
        }

        drawingEnabled = value;
        if (!drawingEnabled)
        {
            RestoreStarZoom();
            HideAllStrokes();
            ClearFigure();
            drawingCompleted = false;
            activeConstellationCode = string.Empty;
            constellationArtRenderer?.SetRevealedConstellationCode(string.Empty);
            constellationOverlayRenderer?.SetHighlightedConstellationCode(string.Empty);
            constellationOverlayRenderer?.SetVisibilityMode(overlayModeBeforeDrawing);
            statusMessage = "Dibujo de constelaciones desactivado.";
            return;
        }

        zoomWasEnabledBeforeDrawing = starDetailController != null && starDetailController.ZoomEnabled;
        if (constellationOverlayRenderer != null)
        {
            overlayModeBeforeDrawing = constellationOverlayRenderer.Mode;
            // El overlay dibuja la figura de forma aditiva y brillante: durante la actividad la
            // sustituye la guía traslúcida de este controlador, que sí se distingue del trazo propio.
            constellationOverlayRenderer.SetVisibilityMode(ConstellationOverlayMode.Hidden);
        }

        starDetailController?.SetZoomEnabled(false);
        BeginAttempt(ResolveTargetConstellationCode());
    }

    /// <summary>
    /// Confirma el punto apuntado: ancla el trazo, tiende el segmento hasta la estrella
    /// enganchada o marca el fallo. Es el punto de entrada del gatillo del mando de Meta Quest.
    /// </summary>
    public void SubmitPointerSelection()
    {
        if (!drawingEnabled || drawingCompleted || figureEdges.Count == 0)
        {
            return;
        }

        RefreshPointerState();
        if (hoveredHipId > 0 && hoveredHipId == anchorHipId)
        {
            // Confirmar sobre el propio ancla no es un error: sólo recuerda dónde está el trazo.
            statusMessage = "El trazo ya parte de esa estrella: lleva el puntero a la siguiente.";
            return;
        }

        switch (hoverKind)
        {
            case PointerHover.ValidNext:
                TraceEdgeTo(hoveredHipId);
                break;
            case PointerHover.ValidStart:
                anchorHipId = hoveredHipId;
                statusMessage = $"Trazo anclado en {DescribeStar(hoveredStar)}. Lleva el puntero a la siguiente estrella.";
                break;
            case PointerHover.Invalid:
                RegisterFailure(hoveredHipId);
                break;
            default:
                statusMessage = anchorHipId > 0
                    ? "No hay ninguna estrella bajo el puntero: acércalo a la siguiente."
                    : $"Apunta a una estrella de {ActiveConstellationDisplayName} para empezar.";
                break;
        }
    }

    /// <summary>Deshace el último trazo confirmado y devuelve el ancla a su origen.</summary>
    public void UndoLastStroke()
    {
        if (drawnSegments.Count == 0)
        {
            statusMessage = "No hay trazos que deshacer.";
            return;
        }

        DrawnSegment last = drawnSegments[drawnSegments.Count - 1];
        drawnSegments.RemoveAt(drawnSegments.Count - 1);
        if (last.EdgeIndex >= 0 && last.EdgeIndex < figureEdges.Count)
        {
            FigureEdge edge = figureEdges[last.EdgeIndex];
            if (edge.Traced)
            {
                edge.Traced = false;
                figureEdges[last.EdgeIndex] = edge;
                tracedEdgeCount = Mathf.Max(0, tracedEdgeCount - 1);
            }
        }

        if (last.RendererIndex >= 0 && last.RendererIndex < drawnLineRenderers.Count)
        {
            drawnLineRenderers[last.RendererIndex].gameObject.SetActive(false);
        }

        anchorHipId = last.FirstHipId;
        drawingCompleted = false;
        constellationArtRenderer?.SetRevealedConstellationCode(string.Empty);
        guideRebuildRequested = true;
        statusMessage = $"Trazo deshecho ({tracedEdgeCount}/{figureEdges.Count}).";
    }

    /// <summary>Reinicia el intento actual conservando la constelación objetivo.</summary>
    public void RestartAttempt()
    {
        BeginAttempt(activeConstellationCode);
    }

    private void HandleWorldClick(Vector2 screenPosition)
    {
        if (!drawingEnabled)
        {
            return;
        }

        if (pointerMode == ConstellationPointerMode.MousePointer)
        {
            pointerScreenPosition = screenPosition;
        }

        SubmitPointerSelection();
    }

    private void BeginAttempt(string constellationCode)
    {
        HideAllStrokes();
        ClearFigure();
        drawingCompleted = false;
        failureExpiresAt = 0f;
        hasFailureSegment = false;
        activeConstellationCode = constellationCode;
        constellationArtRenderer?.SetRevealedConstellationCode(string.Empty);
        constellationOverlayRenderer?.SetHighlightedConstellationCode(activeConstellationCode);

        if (string.IsNullOrWhiteSpace(constellationCode))
        {
            statusMessage = "No hay una constelación objetivo para dibujar.";
            return;
        }

        // Mexica (Mex-…) and Maya (Maya-…) figures are traced on their own catalog's lines.
        if (!ConstellationLineCatalogLoader.TryLoad(SkyCultureController.LineCatalogPathFor(constellationCode), out catalog, out string error))
        {
            statusMessage = $"No se pudo cargar el catálogo: {error}";
            return;
        }

        if (!catalog.TryGetFigure(constellationCode, out ConstellationLineFigure figure))
        {
            statusMessage = $"No existe topología para {constellationCode}.";
            return;
        }

        BuildFigureGraph(figure);
        statusMessage = figureEdges.Count > 0
            ? $"Dibuja {SpanishName(constellationCode)}: apunta a una estrella y confirma para anclar el trazo."
            : $"{SpanishName(constellationCode)} no tiene trazos utilizables.";
    }

    private void BuildFigureGraph(ConstellationLineFigure figure)
    {
        IReadOnlyList<ConstellationLinePath> paths = figure.Polylines;
        for (int pathIndex = 0; pathIndex < paths.Count; pathIndex++)
        {
            IReadOnlyList<int> hipIds = paths[pathIndex].HipIds;
            for (int hipIndex = 0; hipIndex < hipIds.Count - 1; hipIndex++)
            {
                AddFigureEdge(hipIds[hipIndex], hipIds[hipIndex + 1]);
            }
        }

        guideRebuildRequested = true;
    }

    private void AddFigureEdge(int firstHipId, int secondHipId)
    {
        if (firstHipId <= 0 || secondHipId <= 0 || firstHipId == secondHipId)
        {
            return;
        }

        // Las polilíneas de Stellarium comparten estrellas y algún tramo aparece dos veces:
        // el grafo guarda cada arista una sola vez y sin sentido preferente.
        if (TryFindEdge(firstHipId, secondHipId, out _))
        {
            return;
        }

        int edgeIndex = figureEdges.Count;
        figureEdges.Add(new FigureEdge(firstHipId, secondHipId));
        RegisterEdgeEndpoint(firstHipId, edgeIndex);
        RegisterEdgeEndpoint(secondHipId, edgeIndex);
    }

    private void RegisterEdgeEndpoint(int hipId, int edgeIndex)
    {
        if (!edgeIndicesByHipId.TryGetValue(hipId, out List<int> indices))
        {
            indices = new List<int>(4);
            edgeIndicesByHipId.Add(hipId, indices);
        }

        indices.Add(edgeIndex);
        if (figureHipSet.Add(hipId))
        {
            figureHipIds.Add(hipId);
        }
    }

    private bool TryFindEdge(int firstHipId, int secondHipId, out int edgeIndex)
    {
        edgeIndex = -1;
        if (firstHipId <= 0 || secondHipId <= 0 || !edgeIndicesByHipId.TryGetValue(firstHipId, out List<int> indices))
        {
            return false;
        }

        for (int index = 0; index < indices.Count; index++)
        {
            if (figureEdges[indices[index]].Connects(firstHipId, secondHipId))
            {
                edgeIndex = indices[index];
                return true;
            }
        }

        return false;
    }

    private bool TryFindPendingEdge(int firstHipId, int secondHipId, out int edgeIndex)
    {
        return TryFindEdge(firstHipId, secondHipId, out edgeIndex) && !figureEdges[edgeIndex].Traced;
    }

    private bool HasPendingEdge(int hipId)
    {
        return CountPendingEdges(hipId) > 0;
    }

    private int CountPendingEdges(int hipId)
    {
        if (hipId <= 0 || !edgeIndicesByHipId.TryGetValue(hipId, out List<int> indices))
        {
            return 0;
        }

        int pending = 0;
        for (int index = 0; index < indices.Count; index++)
        {
            if (!figureEdges[indices[index]].Traced)
            {
                pending++;
            }
        }

        return pending;
    }

    private void ClearFigure()
    {
        figureEdges.Clear();
        figureHipIds.Clear();
        figureHipSet.Clear();
        edgeIndicesByHipId.Clear();
        drawnSegments.Clear();
        candidateHipIds.Clear();
        tracedEdgeCount = 0;
        anchorHipId = 0;
        hoveredHipId = 0;
        hoverKind = PointerHover.None;
        guideRebuildRequested = true;
    }

    private void TraceEdgeTo(int hipId)
    {
        if (!TryFindPendingEdge(anchorHipId, hipId, out int edgeIndex))
        {
            return;
        }

        FigureEdge edge = figureEdges[edgeIndex];
        edge.Traced = true;
        figureEdges[edgeIndex] = edge;
        tracedEdgeCount++;

        int rendererIndex = drawnSegments.Count;
        drawnSegments.Add(new DrawnSegment(anchorHipId, hipId, edgeIndex, rendererIndex));
        EnsureDrawnLineRenderer(rendererIndex);
        anchorHipId = hipId;
        guideRebuildRequested = true;

        if (tracedEdgeCount >= figureEdges.Count)
        {
            drawingCompleted = true;
            anchorHipId = 0;
            statusMessage = $"¡Completaste {ActiveConstellationDisplayName}!";
            // The illustration stays hidden while tracing and appears as the completion reward.
            constellationArtRenderer?.SetRevealedConstellationCode(activeConstellationCode);
            HideTargetHints();
            HidePreviewStroke();
            HideGuide();
            return;
        }

        statusMessage = HasPendingEdge(anchorHipId)
            ? $"Correcto ({tracedEdgeCount}/{figureEdges.Count}). Sigue desde esta estrella."
            : $"Tramo terminado ({tracedEdgeCount}/{figureEdges.Count}). Apunta a otra estrella pendiente.";
    }

    private void RegisterFailure(int clickedHipId)
    {
        failureExpiresAt = Time.unscaledTime + failureDisplaySeconds;
        if (clickedHipId > 0 && figureHipSet.Contains(clickedHipId))
        {
            statusMessage = anchorHipId > 0 && TryFindEdge(anchorHipId, clickedHipId, out _)
                ? "Ese trazo ya está hecho: elige otro."
                : "Esa estrella no conecta con el punto actual.";
        }
        else
        {
            statusMessage = $"Esa estrella no pertenece a {ActiveConstellationDisplayName}.";
        }

        // El progreso se conserva: sólo se marca en rojo el trazo inválido.
        int startHipId = anchorHipId > 0 ? anchorHipId : clickedHipId;
        ShowFailureStroke(startHipId, clickedHipId);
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

        if (flyCameraController == null)
        {
            flyCameraController = GetComponent<StellarFlyCameraController>();
        }

        if (starDetailController == null)
        {
            starDetailController = GetComponent<StarDetailController>();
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
    }

    private void SubscribeToClickEvents(bool shouldSubscribe = true)
    {
        if (!shouldSubscribe)
        {
            if (subscribedFlyCameraController != null)
            {
                subscribedFlyCameraController.WorldClickReleased -= HandleWorldClick;
                subscribedFlyCameraController = null;
            }

            return;
        }

        if (subscribedFlyCameraController == flyCameraController)
        {
            return;
        }

        SubscribeToClickEvents(false);
        subscribedFlyCameraController = flyCameraController;
        if (subscribedFlyCameraController != null)
        {
            subscribedFlyCameraController.WorldClickReleased += HandleWorldClick;
        }
    }

    private string ResolveTargetConstellationCode()
    {
        // The figure of the active mission when it names one (to trace it, or to practise on the
        // figure it asks to find); otherwise the fallback.
        if (missionController != null && missionController.HasMission)
        {
            CelestialMissionDefinition mission = missionController.ActiveMission;
            bool namesFigure = mission.targetKind == CelestialMissionTargetKind.Constellation
                               || mission.targetKind == CelestialMissionTargetKind.Trace
                               || mission.targetKind == CelestialMissionTargetKind.Figure;
            if (namesFigure && !string.IsNullOrWhiteSpace(mission.constellationCode) && HasTraceableLines(mission.constellationCode))
            {
                return mission.constellationCode.Trim();
            }
        }

        return fallbackConstellationCode?.Trim() ?? string.Empty;
    }

    /// <summary>True when <paramref name="code"/> has lines to trace (the Pleiades are a ring).</summary>
    public static bool HasTraceableLines(string code)
    {
        if (string.IsNullOrWhiteSpace(code)
            || !ConstellationLineCatalogLoader.TryLoad(SkyCultureController.LineCatalogPathFor(code), out ConstellationLineCatalog lines, out _)
            || !lines.TryGetFigure(code.Trim(), out ConstellationLineFigure figure))
        {
            return false;
        }

        foreach (ConstellationLinePath path in figure.Polylines)
        {
            if (path.HipIds.Count >= 2)
            {
                return true;
            }
        }

        return false;
    }

    private void RefreshPointerState()
    {
        hoveredHipId = 0;
        hoverKind = PointerHover.None;
        hasPointerDirection = false;

        if (vaultRenderer == null || !TryGetPointerRay(out Ray pointerRay))
        {
            return;
        }

        if (TryGetPointerDomeDirection(pointerRay, out Vector3 domeDirection))
        {
            pointerDomeDirection = domeDirection;
            hasPointerDirection = true;
        }

        if (TryFindFigureStarUnderPointer(pointerRay, out StellarVaultRenderer.StarInfo figureStar))
        {
            hoveredStar = figureStar;
            hoveredHipId = figureStar.HipId;
            hoverKind = ClassifyCandidate(figureStar.HipId);
            return;
        }

        if (TryFindAnyStarUnderPointer(pointerRay, out StellarVaultRenderer.StarInfo anyStar))
        {
            hoveredStar = anyStar;
            hoveredHipId = anyStar.HipId;
            hoverKind = PointerHover.Invalid;
        }
    }

    private PointerHover ClassifyCandidate(int hipId)
    {
        if (drawingCompleted)
        {
            return PointerHover.Invalid;
        }

        if (anchorHipId > 0 && TryFindPendingEdge(anchorHipId, hipId, out _))
        {
            return PointerHover.ValidNext;
        }

        // Sólo se permite saltar a otra estrella cuando el ancla se quedó sin tramos pendientes:
        // así una figura de varias polilíneas nunca bloquea al jugador, pero tampoco se puede
        // abandonar un trazo a medias.
        bool anchorIsDeadEnd = anchorHipId <= 0 || !HasPendingEdge(anchorHipId);
        return anchorIsDeadEnd && HasPendingEdge(hipId) ? PointerHover.ValidStart : PointerHover.Invalid;
    }

    private bool TryGetPointerRay(out Ray ray)
    {
        ray = default;
        if (targetCamera == null)
        {
            return false;
        }

        switch (pointerMode)
        {
            case ConstellationPointerMode.ExternalRay:
                if (!hasExternalPointerRay)
                {
                    return false;
                }

                ray = externalPointerRay;
                return true;
            case ConstellationPointerMode.MousePointer:
                if (TryReadMousePosition(out Vector2 mousePosition))
                {
                    pointerScreenPosition = mousePosition;
                }

                ray = targetCamera.ScreenPointToRay(pointerScreenPosition);
                return true;
            default:
                ray = targetCamera.ScreenPointToRay(targetCamera.pixelRect.center);
                return true;
        }
    }

    private bool TryGetPointerDomeDirection(Ray ray, out Vector3 direction)
    {
        direction = Vector3.forward;
        Vector3 rayDirection = ray.direction.normalized;
        if (rayDirection.sqrMagnitude <= 0.0001f || vaultRenderer == null)
        {
            return false;
        }

        Vector3 skyCenter = vaultRenderer.SkyCenterWorldPosition;
        float radius = Mathf.Max(0.01f, vaultRenderer.VaultRadius);
        Vector3 centerToOrigin = ray.origin - skyCenter;
        float projection = Vector3.Dot(centerToOrigin, rayDirection);
        float discriminant = projection * projection - (centerToOrigin.sqrMagnitude - radius * radius);
        if (discriminant >= 0f)
        {
            float sqrtDiscriminant = Mathf.Sqrt(discriminant);
            float nearDistance = -projection - sqrtDiscriminant;
            float farDistance = -projection + sqrtDiscriminant;
            float distance = nearDistance > 0.0001f ? nearDistance : farDistance;
            if (distance > 0.0001f)
            {
                Vector3 domeDirection = ray.origin + rayDirection * distance - skyCenter;
                if (domeDirection.sqrMagnitude > 0.0001f)
                {
                    direction = domeDirection.normalized;
                    return true;
                }
            }
        }

        // Mirando fuera de la bóveda: el propio rayo sigue sirviendo como dirección del puntero.
        direction = rayDirection;
        return true;
    }

    private bool TryFindFigureStarUnderPointer(Ray ray, out StellarVaultRenderer.StarInfo selectedStar)
    {
        selectedStar = default;
        Vector3 rayDirection = ray.direction.normalized;
        if (vaultRenderer == null || figureHipIds.Count == 0 || rayDirection.sqrMagnitude <= 0.0001f)
        {
            return false;
        }

        // El enganche se resuelve sólo contra las estrellas de la figura: así una estrella de
        // fondo más brillante nunca roba el objetivo al puntero.
        Vector3 skyCenter = vaultRenderer.SkyCenterWorldPosition;
        float bestDot = Mathf.Cos(Mathf.Clamp(pointerSnapAngleDegrees, 0.2f, 6f) * Mathf.Deg2Rad);
        bool found = false;

        for (int index = 0; index < figureHipIds.Count; index++)
        {
            if (!vaultRenderer.TryGetStarByHipId(figureHipIds[index], out StellarVaultRenderer.StarInfo star)
                || (vaultRenderer.HorizonClippingEnabled && !star.IsAboveHorizon))
            {
                continue;
            }

            Vector3 toStar = skyCenter + star.WorldPosition - ray.origin;
            if (toStar.sqrMagnitude <= 0.0001f)
            {
                continue;
            }

            float dot = Vector3.Dot(rayDirection, toStar.normalized);
            if (dot <= bestDot)
            {
                continue;
            }

            bestDot = dot;
            selectedStar = star;
            found = true;
        }

        return found;
    }

    private bool TryFindAnyStarUnderPointer(Ray ray, out StellarVaultRenderer.StarInfo selectedStar)
    {
        if (vaultRenderer != null)
        {
            return vaultRenderer.TryFindStarInView(
                ray.origin,
                ray.direction,
                clickSelectionAngleDegrees,
                out selectedStar
            );
        }

        selectedStar = default;
        return false;
    }

    private void EnsureDrawnLineRenderer(int index)
    {
        if (!EnsureRuntimeObjects())
        {
            return;
        }

        while (drawnLineRenderers.Count <= index)
        {
            drawnLineRenderers.Add(CreateLineRenderer("Correct Constellation Stroke", successMaterial));
        }

        drawnLineRenderers[index].gameObject.SetActive(true);
    }

    private void ShowFailureStroke(int firstHipId, int secondHipId)
    {
        if (!EnsureRuntimeObjects() || firstHipId <= 0 || secondHipId <= 0 || firstHipId == secondHipId)
        {
            return;
        }

        if (failureLineRenderer == null)
        {
            failureLineRenderer = CreateLineRenderer("Incorrect Constellation Stroke", failureMaterial);
        }

        failureLineRenderer.gameObject.SetActive(true);
        failureSegment = new DrawnSegment(firstHipId, secondHipId, -1, -1);
        hasFailureSegment = true;
        UpdateSegmentRenderer(failureLineRenderer, failureSegment);
    }

    private bool EnsureRuntimeObjects()
    {
        if (successMaterial != null && failureMaterial != null && previewMaterial != null && runtimeObject != null)
        {
            return true;
        }

        Shader shader = Resources.Load<Shader>(LineShaderResourcePath);
        if (shader == null)
        {
            shader = Shader.Find("Observatorio/ConstellationLineURP");
        }

        if (shader == null)
        {
            statusMessage = "No se encontró el shader de trazos de constelación.";
            return false;
        }

        if (runtimeObject == null)
        {
            runtimeObject = new GameObject("Constellation Drawing (Runtime)")
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = gameObject.layer
            };
        }

        if (successMaterial == null)
        {
            successMaterial = CreateStrokeMaterial(shader, successColor, "Constellation Drawing Success Material");
        }

        if (failureMaterial == null)
        {
            failureMaterial = CreateStrokeMaterial(shader, failureColor, "Constellation Drawing Failure Material");
        }

        if (previewMaterial == null)
        {
            previewMaterial = CreateStrokeMaterial(shader, previewColor, "Constellation Drawing Preview Material");
        }

        return true;
    }

    private bool EnsureGuideObjects()
    {
        if (guideObject != null && guideMaterial != null && guideMesh != null)
        {
            return true;
        }

        Shader shader = Resources.Load<Shader>(GuideShaderResourcePath);
        if (shader == null)
        {
            shader = Shader.Find("Observatorio/ConstellationGuideURP");
        }

        if (shader == null)
        {
            if (!guideShaderMissingLogged)
            {
                Debug.LogWarning("No se encontró el shader traslúcido de la guía de constelaciones.", this);
                guideShaderMissingLogged = true;
            }

            return false;
        }

        if (guideMesh == null)
        {
            guideMesh = new Mesh
            {
                name = "Constellation Guide Mesh",
                indexFormat = IndexFormat.UInt32,
                hideFlags = HideFlags.HideAndDontSave
            };
            guideMesh.MarkDynamic();
        }

        if (guideMaterial == null)
        {
            guideMaterial = new Material(shader)
            {
                name = "Constellation Guide Material",
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        if (guideObject == null)
        {
            guideObject = new GameObject(
                "Constellation Guide (Runtime)",
                typeof(MeshFilter),
                typeof(MeshRenderer)
            )
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = gameObject.layer
            };
            guideMeshFilter = guideObject.GetComponent<MeshFilter>();
            guideMeshRenderer = guideObject.GetComponent<MeshRenderer>();
            guideMeshRenderer.sharedMaterial = guideMaterial;
            guideMeshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            guideMeshRenderer.receiveShadows = false;
            guideMeshRenderer.lightProbeUsage = LightProbeUsage.Off;
            guideMeshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            guideMeshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        guideMeshFilter.sharedMesh = guideMesh;
        return true;
    }

    private bool TryCreateDomeQuad(string quadName, Color tint, out DomeQuad quad)
    {
        quad = null;
        Shader shader = Resources.Load<Shader>(TargetHintShaderResourcePath);
        if (shader == null)
        {
            shader = Shader.Find("Observatorio/ConstellationTargetHintURP");
        }

        if (shader == null)
        {
            if (!targetHintShaderMissingLogged)
            {
                Debug.LogWarning("No se encontró el shader del marcador de objetivo de constelación.", this);
                targetHintShaderMissingLogged = true;
            }

            return false;
        }

        Material material = new Material(shader)
        {
            name = $"{quadName} Material",
            hideFlags = HideFlags.HideAndDontSave
        };
        material.SetColor(TintId, tint);

        GameObject quadObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quadObject.name = quadName;
        quadObject.hideFlags = HideFlags.HideAndDontSave;
        quadObject.layer = gameObject.layer;

        Collider quadCollider = quadObject.GetComponent<Collider>();
        if (quadCollider != null)
        {
            DestroyRuntimeObject(quadCollider);
        }

        MeshRenderer quadRenderer = quadObject.GetComponent<MeshRenderer>();
        quadRenderer.sharedMaterial = material;
        quadRenderer.shadowCastingMode = ShadowCastingMode.Off;
        quadRenderer.receiveShadows = false;
        quadRenderer.lightProbeUsage = LightProbeUsage.Off;
        quadRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        quadRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        quadObject.SetActive(false);

        quad = new DomeQuad(quadObject, material);
        return true;
    }

    private Material CreateStrokeMaterial(Shader shader, Color color, string materialName)
    {
        Material material = new Material(shader)
        {
            name = materialName,
            hideFlags = HideFlags.HideAndDontSave
        };
        material.SetColor(LineColorId, color);
        material.SetFloat(EmissionStrengthId, emissionStrength);
        return material;
    }

    private LineRenderer CreateLineRenderer(string lineName, Material material)
    {
        GameObject lineObject = new GameObject(lineName, typeof(LineRenderer))
        {
            hideFlags = HideFlags.HideAndDontSave,
            layer = gameObject.layer
        };
        lineObject.transform.SetParent(runtimeObject.transform, false);

        LineRenderer lineRenderer = lineObject.GetComponent<LineRenderer>();
        lineRenderer.sharedMaterial = material;
        lineRenderer.useWorldSpace = true;
        lineRenderer.alignment = LineAlignment.View;
        lineRenderer.widthMultiplier = lineWidth;
        lineRenderer.numCapVertices = 4;
        lineRenderer.numCornerVertices = 2;
        lineRenderer.textureMode = LineTextureMode.Stretch;
        lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
        lineRenderer.receiveShadows = false;
        lineRenderer.lightProbeUsage = LightProbeUsage.Off;
        lineRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        lineRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        return lineRenderer;
    }

    private void UpdateVisibleStrokes()
    {
        UpdateStrokeMaterialProperties(successMaterial);
        UpdateStrokeMaterialProperties(failureMaterial);
        UpdateStrokeMaterialProperties(previewMaterial);

        for (int index = 0; index < drawnSegments.Count; index++)
        {
            DrawnSegment segment = drawnSegments[index];
            if (segment.RendererIndex < 0 || segment.RendererIndex >= drawnLineRenderers.Count)
            {
                continue;
            }

            LineRenderer lineRenderer = drawnLineRenderers[segment.RendererIndex];
            if (lineRenderer.gameObject.activeSelf)
            {
                UpdateSegmentRenderer(lineRenderer, segment);
            }
        }

        if (failureLineRenderer != null && failureLineRenderer.gameObject.activeSelf && hasFailureSegment)
        {
            UpdateSegmentRenderer(failureLineRenderer, failureSegment);
        }
    }

    private void UpdatePreviewStroke()
    {
        if (drawingCompleted || anchorHipId <= 0 || vaultRenderer == null
            || !vaultRenderer.TryGetStarDirectionByHipId(anchorHipId, out Vector3 anchorDirection, out bool anchorAboveHorizon)
            || (vaultRenderer.HorizonClippingEnabled && !anchorAboveHorizon)
            || !EnsureRuntimeObjects())
        {
            HidePreviewStroke();
            return;
        }

        Vector3 targetDirection;
        Color strokeColor;
        if (hoveredHipId > 0 && hoveredHipId != anchorHipId
            && vaultRenderer.TryGetStarDirectionByHipId(hoveredHipId, out Vector3 hoveredDirection, out _))
        {
            // El trazo se engancha a la estrella apuntada para que confirmar sea inequívoco.
            bool invalid = hoverKind == PointerHover.Invalid;
            targetDirection = hoveredDirection;
            strokeColor = invalid ? failureColor : successColor;
            strokeColor.a *= invalid ? 0.55f : 0.75f;
        }
        else if (hasPointerDirection)
        {
            targetDirection = pointerDomeDirection;
            strokeColor = previewColor;
        }
        else
        {
            HidePreviewStroke();
            return;
        }

        if (Vector3.Angle(anchorDirection, targetDirection) <= 0.05f)
        {
            HidePreviewStroke();
            return;
        }

        if (previewLineRenderer == null)
        {
            previewLineRenderer = CreateLineRenderer("Constellation Preview Stroke", previewMaterial);
        }

        previewMaterial.SetColor(LineColorId, strokeColor);
        previewLineRenderer.gameObject.SetActive(true);
        UpdateArcRenderer(previewLineRenderer, anchorDirection, targetDirection, lineRadiusInset);
    }

    private void UpdateGuide()
    {
        if (hardMode || drawingCompleted || figureEdges.Count == 0 || vaultRenderer == null || !EnsureGuideObjects())
        {
            HideGuide();
            return;
        }

        int frameRevision = vaultRenderer.CelestialFrameRevision;
        if (guideRebuildRequested || frameRevision != observedGuideFrameRevision)
        {
            RebuildGuideMesh();
            observedGuideFrameRevision = frameRevision;
            guideRebuildRequested = false;
        }

        if (guideVertices.Count == 0)
        {
            HideGuide();
            return;
        }

        guideMaterial.SetColor(TintId, guideLineColor);
        guideMaterial.SetFloat(OpacityId, guideLineOpacity);
        guideMaterial.SetFloat(GuideEdgeSoftnessId, guideEdgeSoftness);
        guideMaterial.SetFloat(GuideCoreBoostId, guideCoreBoost);
        guideMaterial.SetVector(SkyCenterId, vaultRenderer.SkyCenterWorldPosition);
        guideMaterial.SetFloat(HorizonClipEnabledId, vaultRenderer.HorizonClippingEnabled ? 1f : 0f);
        guideMaterial.SetFloat(HorizonClipHeightId, vaultRenderer.HorizonClipRelativeHeight);

        // La malla vive en coordenadas relativas al centro del cielo, igual que el overlay:
        // se traslada para el culling, pero nunca se rota con la cámara.
        guideObject.transform.SetPositionAndRotation(vaultRenderer.SkyCenterWorldPosition, Quaternion.identity);
        guideMeshRenderer.enabled = true;
    }

    private void RebuildGuideMesh()
    {
        guideVertices.Clear();
        guideUvs.Clear();
        guideColors.Clear();
        guideTriangles.Clear();

        for (int index = 0; index < figureEdges.Count; index++)
        {
            FigureEdge edge = figureEdges[index];
            if (!vaultRenderer.TryGetStarDirectionByHipId(edge.FirstHipId, out Vector3 firstDirection, out _)
                || !vaultRenderer.TryGetStarDirectionByHipId(edge.SecondHipId, out Vector3 secondDirection, out _))
            {
                continue;
            }

            AppendGuideRibbon(firstDirection, secondDirection, edge.Traced);
        }

        guideMesh.Clear(false);
        if (guideVertices.Count == 0)
        {
            guideMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 0.01f);
            return;
        }

        guideMesh.SetVertices(guideVertices);
        guideMesh.SetUVs(0, guideUvs);
        guideMesh.SetColors(guideColors);
        guideMesh.SetTriangles(guideTriangles, 0, false);
        float boundsDiameter = Mathf.Max(1f, vaultRenderer.VaultRadius * 2.1f);
        guideMesh.bounds = new Bounds(Vector3.zero, Vector3.one * boundsDiameter);
    }

    private void AppendGuideRibbon(Vector3 firstDirection, Vector3 secondDirection, bool traced)
    {
        float dot = Mathf.Clamp(Vector3.Dot(firstDirection, secondDirection), -1f, 1f);
        float arcDegrees = Mathf.Acos(dot) * Mathf.Rad2Deg;
        if (arcDegrees <= 0.0001f)
        {
            return;
        }

        Vector3 rotationAxis = Vector3.Cross(firstDirection, secondDirection);
        if (rotationAxis.sqrMagnitude <= 0.0000001f)
        {
            rotationAxis = Vector3.Cross(firstDirection, PickStablePerpendicular(firstDirection));
        }

        rotationAxis.Normalize();
        int arcSteps = Mathf.Max(1, Mathf.CeilToInt(arcDegrees / maxArcStepDegrees));
        float radius = Mathf.Max(0.01f, vaultRenderer.VaultRadius - guideRadiusInset);
        // El eje de rotación es perpendicular a todo el arco, así que desplazarse sobre él
        // produce una cinta de ancho constante vista desde el centro de la bóveda.
        Vector3 sideOffset = rotationAxis * (guideWidth * 0.5f);
        // El color de vértice transporta el estado del tramo: lo ya trazado llega con menos
        // alfa, de modo que la guía se disuelve conforme el jugador avanza.
        Color vertexColor = traced
            ? new Color(0.72f, 1f, 0.94f, guideTracedOpacityScale)
            : Color.white;
        int firstVertex = guideVertices.Count;

        for (int step = 0; step <= arcSteps; step++)
        {
            float interpolation = step / (float)arcSteps;
            Vector3 direction = Quaternion.AngleAxis(arcDegrees * interpolation, rotationAxis) * firstDirection;
            direction.Normalize();
            Vector3 center = direction * radius;

            guideVertices.Add(center + sideOffset);
            guideUvs.Add(new Vector2(0f, interpolation));
            guideColors.Add(vertexColor);

            guideVertices.Add(center - sideOffset);
            guideUvs.Add(new Vector2(1f, interpolation));
            guideColors.Add(vertexColor);
        }

        for (int step = 0; step < arcSteps; step++)
        {
            int current = firstVertex + step * 2;
            guideTriangles.Add(current);
            guideTriangles.Add(current + 2);
            guideTriangles.Add(current + 3);
            guideTriangles.Add(current);
            guideTriangles.Add(current + 3);
            guideTriangles.Add(current + 1);
        }
    }

    private void UpdateTargetHints()
    {
        if (hardMode || drawingCompleted || figureEdges.Count == 0 || vaultRenderer == null || targetCamera == null)
        {
            HideTargetHints();
            return;
        }

        CollectCandidateHipIds();
        int visibleCount = 0;
        for (int index = 0; index < candidateHipIds.Count && visibleCount < maxTargetHints; index++)
        {
            if (!vaultRenderer.TryGetStarByHipId(candidateHipIds[index], out StellarVaultRenderer.StarInfo star)
                || (vaultRenderer.HorizonClippingEnabled && !star.IsAboveHorizon)
                || !EnsureTargetHint(visibleCount, out DomeQuad hint))
            {
                continue;
            }

            Color starColor = StarDetailAppearanceFactory.ColorFromColorIndex(star.ColorIndex);
            Color hintColor = Color.Lerp(starColor, targetHintColor, 0.68f);
            hintColor.a = 1f;
            float pulse01 = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.4f + star.TwinkleSeed * Mathf.PI * 2f);
            float scale = targetHintDiameter * (1f + (pulse01 * 2f - 1f) * targetHintPulseScale);
            if (PlaceDomeQuad(hint, star.Direction, targetHintRadiusInset, scale, hintColor, targetHintOpacity, pulse01))
            {
                visibleCount++;
            }
        }

        for (int index = visibleCount; index < targetHints.Count; index++)
        {
            targetHints[index].SetActive(false);
        }
    }

    private void CollectCandidateHipIds()
    {
        candidateHipIds.Clear();
        if (anchorHipId > 0 && edgeIndicesByHipId.TryGetValue(anchorHipId, out List<int> indices))
        {
            for (int index = 0; index < indices.Count; index++)
            {
                FigureEdge edge = figureEdges[indices[index]];
                if (!edge.Traced)
                {
                    candidateHipIds.Add(edge.Other(anchorHipId));
                }
            }
        }

        if (candidateHipIds.Count > 0)
        {
            return;
        }

        // Sin ancla útil la ayuda sugiere un extremo natural: una estrella con un solo tramo
        // pendiente evita que el jugador empiece por el medio de la figura.
        int fallbackHipId = 0;
        for (int index = 0; index < figureEdges.Count; index++)
        {
            FigureEdge edge = figureEdges[index];
            if (edge.Traced)
            {
                continue;
            }

            if (fallbackHipId <= 0)
            {
                fallbackHipId = edge.FirstHipId;
            }

            if (CountPendingEdges(edge.FirstHipId) == 1)
            {
                candidateHipIds.Add(edge.FirstHipId);
                return;
            }

            if (CountPendingEdges(edge.SecondHipId) == 1)
            {
                candidateHipIds.Add(edge.SecondHipId);
                return;
            }
        }

        if (fallbackHipId > 0)
        {
            candidateHipIds.Add(fallbackHipId);
        }
    }

    private void UpdatePointerCursor()
    {
        if (!showPointerCursor || drawingCompleted || !hasPointerDirection || vaultRenderer == null
            || targetCamera == null)
        {
            pointerCursor?.SetActive(false);
            return;
        }

        if (pointerCursor == null
            && !TryCreateDomeQuad("Constellation Pointer Cursor", pointerCursorColor, out pointerCursor))
        {
            return;
        }

        Vector3 cursorDirection = pointerDomeDirection;
        float scale = pointerCursorDiameter;
        Color tint = pointerCursorColor;
        if (hoveredHipId > 0 && vaultRenderer.TryGetStarDirectionByHipId(hoveredHipId, out Vector3 hoveredDirection, out _))
        {
            // Sobre una estrella el cursor se engancha y cambia de color: verde-cian si el
            // trazo es posible, rojo si no lo es.
            cursorDirection = hoveredDirection;
            scale *= 1.35f;
            tint = hoverKind == PointerHover.Invalid
                ? failureColor
                : Color.Lerp(pointerCursorColor, successColor, 0.7f);
        }

        tint.a = 1f;
        PlaceDomeQuad(pointerCursor, cursorDirection, pointerCursorRadiusInset, scale, tint, pointerCursorOpacity, 0.5f);
    }

    private bool PlaceDomeQuad(
        DomeQuad quad,
        Vector3 direction,
        float radiusInset,
        float scale,
        Color tint,
        float opacity,
        float pulse01)
    {
        if (quad == null || vaultRenderer == null || targetCamera == null || direction.sqrMagnitude <= 0.0001f)
        {
            quad?.SetActive(false);
            return false;
        }

        Vector3 worldPosition = vaultRenderer.SkyCenterWorldPosition
            + direction.normalized * Mathf.Max(0.01f, vaultRenderer.VaultRadius - radiusInset);
        Vector3 toCamera = targetCamera.transform.position - worldPosition;
        if (toCamera.sqrMagnitude <= 0.0001f)
        {
            quad.SetActive(false);
            return false;
        }

        quad.Transform.SetPositionAndRotation(
            worldPosition,
            Quaternion.LookRotation(toCamera.normalized, targetCamera.transform.up)
        );
        quad.Transform.localScale = Vector3.one * Mathf.Max(0.01f, scale);
        quad.Material.SetColor(TintId, tint);
        quad.Material.SetFloat(OpacityId, opacity);
        quad.Material.SetFloat(HintPulseId, pulse01);
        quad.SetActive(true);
        return true;
    }

    private bool EnsureTargetHint(int index, out DomeQuad hint)
    {
        while (targetHints.Count <= index)
        {
            if (!TryCreateDomeQuad($"Constellation Target Hint {targetHints.Count}", targetHintColor, out DomeQuad created))
            {
                hint = null;
                return false;
            }

            targetHints.Add(created);
        }

        hint = targetHints[index];
        return true;
    }

    private void UpdateStrokeMaterialProperties(Material material)
    {
        if (material == null)
        {
            return;
        }

        material.SetFloat(EmissionStrengthId, emissionStrength);
        material.SetVector(SkyCenterId, vaultRenderer != null ? vaultRenderer.SkyCenterWorldPosition : Vector3.zero);
        material.SetFloat(
            HorizonClipEnabledId,
            vaultRenderer != null && vaultRenderer.HorizonClippingEnabled ? 1f : 0f
        );
        material.SetFloat(
            HorizonClipHeightId,
            vaultRenderer != null ? vaultRenderer.HorizonClipRelativeHeight : 0f
        );
    }

    private void UpdateSegmentRenderer(LineRenderer lineRenderer, DrawnSegment segment)
    {
        if (lineRenderer == null || vaultRenderer == null
            || !vaultRenderer.TryGetStarDirectionByHipId(segment.FirstHipId, out Vector3 firstDirection, out _)
            || !vaultRenderer.TryGetStarDirectionByHipId(segment.SecondHipId, out Vector3 secondDirection, out _))
        {
            if (lineRenderer != null)
            {
                lineRenderer.gameObject.SetActive(false);
            }

            return;
        }

        UpdateArcRenderer(lineRenderer, firstDirection, secondDirection, lineRadiusInset);
    }

    private void UpdateArcRenderer(
        LineRenderer lineRenderer,
        Vector3 firstDirection,
        Vector3 secondDirection,
        float radiusInset)
    {
        float arcDegrees = Vector3.Angle(firstDirection, secondDirection);
        int arcSteps = Mathf.Max(1, Mathf.CeilToInt(arcDegrees / maxArcStepDegrees));
        float radius = Mathf.Max(0.01f, vaultRenderer.VaultRadius - radiusInset);
        Vector3 skyCenter = vaultRenderer.SkyCenterWorldPosition;
        arcPositions.Clear();

        for (int index = 0; index <= arcSteps; index++)
        {
            float interpolation = index / (float)arcSteps;
            Vector3 direction = Vector3.Slerp(firstDirection, secondDirection, interpolation).normalized;
            arcPositions.Add(skyCenter + direction * radius);
        }

        lineRenderer.widthMultiplier = lineWidth;
        lineRenderer.positionCount = arcPositions.Count;
        for (int index = 0; index < arcPositions.Count; index++)
        {
            lineRenderer.SetPosition(index, arcPositions[index]);
        }
    }

    private void HideDrawnStrokes()
    {
        for (int index = 0; index < drawnLineRenderers.Count; index++)
        {
            drawnLineRenderers[index].gameObject.SetActive(false);
        }
    }

    private void HideAllStrokes()
    {
        HideDrawnStrokes();
        HidePreviewStroke();
        if (failureLineRenderer != null)
        {
            failureLineRenderer.gameObject.SetActive(false);
        }

        hasFailureSegment = false;
        HideTargetHints();
        HideGuide();
        pointerCursor?.SetActive(false);
    }

    private void HidePreviewStroke()
    {
        if (previewLineRenderer != null)
        {
            previewLineRenderer.gameObject.SetActive(false);
        }
    }

    private void HideTargetHints()
    {
        for (int index = 0; index < targetHints.Count; index++)
        {
            targetHints[index].SetActive(false);
        }
    }

    private void HideGuide()
    {
        if (guideMeshRenderer != null)
        {
            guideMeshRenderer.enabled = false;
        }
    }

    private void RestoreStarZoom()
    {
        if (starDetailController != null)
        {
            starDetailController.SetZoomEnabled(zoomWasEnabledBeforeDrawing);
        }
    }

    private void DestroyRuntimeObjects()
    {
        DestroyRuntimeObject(runtimeObject);
        DestroyRuntimeObject(successMaterial);
        DestroyRuntimeObject(failureMaterial);
        DestroyRuntimeObject(previewMaterial);
        DestroyRuntimeObject(guideObject);
        DestroyRuntimeObject(guideMaterial);
        DestroyRuntimeObject(guideMesh);

        for (int index = 0; index < targetHints.Count; index++)
        {
            targetHints[index].Destroy();
        }

        targetHints.Clear();
        pointerCursor?.Destroy();
        pointerCursor = null;

        runtimeObject = null;
        successMaterial = null;
        failureMaterial = null;
        previewMaterial = null;
        guideObject = null;
        guideMaterial = null;
        guideMesh = null;
        guideMeshFilter = null;
        guideMeshRenderer = null;
        failureLineRenderer = null;
        previewLineRenderer = null;
        drawnLineRenderers.Clear();
    }

    private static string DescribeStar(StellarVaultRenderer.StarInfo star)
    {
        return string.IsNullOrWhiteSpace(star.DisplayName) ? $"HIP {star.HipId}" : star.DisplayName;
    }

    private static Vector3 PickStablePerpendicular(Vector3 direction)
    {
        Vector3 reference = Mathf.Abs(direction.y) < 0.9f ? Vector3.up : Vector3.right;
        return Vector3.Cross(reference, direction).normalized;
    }

    private static void DestroyRuntimeObject(UnityEngine.Object target)
    {
        if (target == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(target);
        }
        else
        {
            DestroyImmediate(target);
        }
    }

    private static bool TryReadMousePosition(out Vector2 position)
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            position = mouse.position.ReadValue();
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        position = Input.mousePosition;
        return true;
#else
        position = Vector2.zero;
        return false;
#endif
    }

    private static bool WasHardModeTogglePressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            return keyboard.hKey.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.H);
#else
        return false;
#endif
    }

    private static bool WasSubmitPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            return keyboard.spaceKey.wasPressedThisFrame
                || keyboard.enterKey.wasPressedThisFrame
                || keyboard.numpadEnterKey.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Space)
            || Input.GetKeyDown(KeyCode.Return)
            || Input.GetKeyDown(KeyCode.KeypadEnter);
#else
        return false;
#endif
    }

    private static bool WasUndoPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            return keyboard.backspaceKey.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Backspace);
#else
        return false;
#endif
    }

    private enum PointerHover
    {
        None,
        ValidNext,
        ValidStart,
        Invalid
    }

    private struct FigureEdge
    {
        public readonly int FirstHipId;
        public readonly int SecondHipId;
        public bool Traced;

        public FigureEdge(int firstHipId, int secondHipId)
        {
            FirstHipId = firstHipId;
            SecondHipId = secondHipId;
            Traced = false;
        }

        public bool Connects(int firstHipId, int secondHipId)
        {
            return (FirstHipId == firstHipId && SecondHipId == secondHipId)
                || (FirstHipId == secondHipId && SecondHipId == firstHipId);
        }

        public int Other(int hipId)
        {
            return FirstHipId == hipId ? SecondHipId : FirstHipId;
        }
    }

    private readonly struct DrawnSegment
    {
        public readonly int FirstHipId;
        public readonly int SecondHipId;
        public readonly int EdgeIndex;
        public readonly int RendererIndex;

        public DrawnSegment(int firstHipId, int secondHipId, int edgeIndex, int rendererIndex)
        {
            FirstHipId = firstHipId;
            SecondHipId = secondHipId;
            EdgeIndex = edgeIndex;
            RendererIndex = rendererIndex;
        }
    }

    /// <summary>Quad orientado a la cámara sobre la bóveda: marcador de objetivo o cursor.</summary>
    private sealed class DomeQuad
    {
        public readonly GameObject Root;
        public readonly Transform Transform;
        public readonly Material Material;

        public DomeQuad(GameObject root, Material material)
        {
            Root = root;
            Transform = root.transform;
            Material = material;
        }

        public void SetActive(bool value)
        {
            if (Root != null && Root.activeSelf != value)
            {
                Root.SetActive(value);
            }
        }

        public void Destroy()
        {
            DestroyRuntimeObject(Root);
            DestroyRuntimeObject(Material);
        }
    }
}
