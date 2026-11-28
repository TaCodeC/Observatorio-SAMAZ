using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Visibility presets for the modern-western constellation overlay used in the TEST scene.
/// The IAU defines constellation regions and names, not one official set of stick figures;
/// this overlay therefore presents Stellarium's modern drawing convention explicitly.
/// </summary>
public enum ConstellationOverlayMode
{
    Hidden,
    Mission,
    All
}

/// <summary>
/// Draws Stellarium's HIP-based constellation topology on the same celestial dome as HYG.
/// One combined mesh is used instead of hundreds of LineRenderers, which keeps the beta
/// suitable for the Quest rendering budget while retaining geodesic arcs on the sphere.
/// </summary>
[DisallowMultipleComponent]
public sealed class ConstellationOverlayRenderer : MonoBehaviour
{
    private const string FallbackShaderResourcePath = "Shaders/ConstellationFigureLineURP";
    // Star gaps never shorten a segment below this arc, so short links stay visible.
    private const float MinimumVisibleArcDegrees = 0.15f;
    private const float FaintestGapMagnitude = 6f;
    private const float BrightestGapMagnitude = -1f;
    private const float NoEndFadeDegrees = 1000f;

    private static readonly int LineColorId = Shader.PropertyToID("_LineColor");
    private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int CoreFractionId = Shader.PropertyToID("_CoreFraction");
    private static readonly int GlowStrengthId = Shader.PropertyToID("_GlowStrength");
    private static readonly int EndFadeDegreesId = Shader.PropertyToID("_EndFadeDegrees");
    private static readonly int SkyCenterId = Shader.PropertyToID("_SkyCenter");
    private static readonly int HorizonClipEnabledId = Shader.PropertyToID("_HorizonClipEnabled");
    private static readonly int HorizonClipHeightId = Shader.PropertyToID("_HorizonClipHeight");

    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private CelestialMissionController missionController;

    [Header("Beta de trazado")]
    [SerializeField] private ConstellationOverlayMode mode = ConstellationOverlayMode.Mission;
    [Tooltip("Las líneas quedan ligeramente delante de las estrellas para conservar legibilidad.")]
    [SerializeField, Min(0.001f)] private float lineRadiusInset = 0.2f;
    [SerializeField, Range(0.25f, 12f)] private float maxArcStepDegrees = 2.5f;
    [SerializeField] private Color lineColor = new Color(0.35f, 0.6f, 1f, 0.8f);
    [SerializeField, Min(0f)] private float emissionStrength = 1.45f;
    [SerializeField] private bool enableRuntimeToggleKey = true;

    [Header("Estilo de línea")]
    [Tooltip("Ancho angular del núcleo nítido de la línea, en grados.")]
    [SerializeField, Range(0.01f, 1f)] private float lineCoreWidthDegrees = 0.07f;
    [Tooltip("Ancho angular total de la cinta, halo incluido, en grados.")]
    [SerializeField, Range(0.02f, 2f)] private float lineGlowWidthDegrees = 0.45f;
    [Tooltip("Intensidad del halo suave alrededor del núcleo.")]
    [SerializeField, Range(0f, 2f)] private float glowStrength = 0.35f;
    [Tooltip("Hueco que deja la línea junto a una estrella tenue, en grados.")]
    [SerializeField, Range(0f, 3f)] private float starGapMinDegrees = 0.25f;
    [Tooltip("Hueco que deja la línea junto a una estrella muy brillante, en grados.")]
    [SerializeField, Range(0f, 3f)] private float starGapMaxDegrees = 0.8f;
    [Tooltip("Longitud del desvanecido en cada extremo de la línea, en grados.")]
    [SerializeField, Range(0f, 2f)] private float endFadeDegrees = 0.25f;
    [Tooltip("Opacidad de las figuras que no son la de la misión cuando se muestran todas.")]
    [SerializeField, Range(0f, 1f)] private float backgroundFigureOpacity = 0.4f;
    [Tooltip("Duración del fundido al mostrar u ocultar el trazado, en segundos.")]
    [SerializeField, Range(0f, 3f)] private float fadeSeconds = 0.35f;

    private readonly List<Vector3> meshVertices = new List<Vector3>(8192);
    private readonly List<Vector4> meshUvs = new List<Vector4>(8192);
    private readonly List<Color> meshColors = new List<Color>(8192);
    private readonly List<int> meshTriangles = new List<int>(16384);

    private ConstellationLineCatalog catalog;
    // Figures of another sky culture (Mexica, Maya) shown instead of the modern ones.
    private ConstellationLineCatalog cultureCatalog;
    private bool hasLineColorOverride;
    private Color lineColorOverride;
    private float starGapScale = 1f;
    private GameObject runtimeObject;
    private MeshFilter runtimeMeshFilter;
    private MeshRenderer runtimeMeshRenderer;
    private Mesh runtimeMesh;
    private Material runtimeMaterial;
    private int observedFrameRevision = int.MinValue;
    private ConstellationOverlayMode observedMode;
    private string observedTargetCode;
    private string highlightedConstellationCode = string.Empty;
    private bool rebuildRequested = true;
    private bool loadFailureLogged;
    private int drawnSegmentCount;
    private int missingEndpointCount;
    private float fadeOpacity;

    public ConstellationOverlayMode Mode => mode;
    public int DrawnSegmentCount => drawnSegmentCount;
    public int MissingEndpointCount => missingEndpointCount;
    public int LoadedFigureCount => catalog == null ? 0 : catalog.FigureCount;
    public ConstellationLineCatalog Catalog => catalog;
    public string ActiveConstellationCode => ResolveRenderedConstellationCode();

    public string ModeDisplayName
    {
        get
        {
            switch (mode)
            {
                case ConstellationOverlayMode.Hidden:
                    return "oculto";
                case ConstellationOverlayMode.All:
                    return "todas";
                default:
                    return "misión";
            }
        }
    }

    public string ActiveConstellationDisplayName
    {
        get
        {
            string code = ResolveRenderedConstellationCode();
            if (string.IsNullOrWhiteSpace(code))
            {
                return string.Empty;
            }

            // The Spanish name from the children's cards (Osa Menor), else the Latin one.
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
    }

    private void Awake()
    {
        EnsureReferences();
    }

    private void OnEnable()
    {
        EnsureReferences();
        rebuildRequested = true;
    }

    private void OnDisable()
    {
        if (runtimeMeshRenderer != null)
        {
            runtimeMeshRenderer.enabled = false;
        }
    }

    private void OnDestroy()
    {
        DestroyRuntimeObjects();
    }

    private void OnValidate()
    {
        lineRadiusInset = Mathf.Max(0.001f, lineRadiusInset);
        maxArcStepDegrees = Mathf.Clamp(maxArcStepDegrees, 0.25f, 12f);
        emissionStrength = Mathf.Max(0f, emissionStrength);
        lineCoreWidthDegrees = Mathf.Clamp(lineCoreWidthDegrees, 0.01f, 1f);
        lineGlowWidthDegrees = Mathf.Clamp(lineGlowWidthDegrees, lineCoreWidthDegrees, 2f);
        glowStrength = Mathf.Clamp(glowStrength, 0f, 2f);
        starGapMinDegrees = Mathf.Clamp(starGapMinDegrees, 0f, 3f);
        starGapMaxDegrees = Mathf.Clamp(starGapMaxDegrees, starGapMinDegrees, 3f);
        endFadeDegrees = Mathf.Clamp(endFadeDegrees, 0f, 2f);
        backgroundFigureOpacity = Mathf.Clamp01(backgroundFigureOpacity);
        fadeSeconds = Mathf.Clamp(fadeSeconds, 0f, 3f);
        rebuildRequested = true;
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        HandleRuntimeToggleKey();
        EnsureReferences();
        if (!EnsureCatalogLoaded() || !EnsureRuntimeObjects())
        {
            return;
        }

        // Entering the missions while every figure is shown narrows the lines to the mission's.
        if (mode == ConstellationOverlayMode.All && !AllowsAllFigures)
        {
            SetVisibilityMode(ConstellationOverlayMode.Mission);
        }

        int currentFrameRevision = vaultRenderer != null ? vaultRenderer.CelestialFrameRevision : int.MinValue;
        string currentTargetCode = ResolveRenderedConstellationCode();
        if (!rebuildRequested
            && currentFrameRevision == observedFrameRevision
            && mode == observedMode
            && string.Equals(currentTargetCode, observedTargetCode, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Hiding keeps the previous mesh until the fade reaches zero; the rebuild that empties
        // it happens on the first frame after the lines have fully dissolved.
        bool fadingOut = mode == ConstellationOverlayMode.Hidden
                         && fadeOpacity > 0f
                         && runtimeMeshRenderer != null
                         && runtimeMeshRenderer.enabled;
        if (fadingOut)
        {
            return;
        }

        RebuildMesh(currentTargetCode);
        observedFrameRevision = currentFrameRevision;
        observedMode = mode;
        observedTargetCode = currentTargetCode;
        rebuildRequested = false;
    }

    private void LateUpdate()
    {
        UpdateFade();
        UpdateMaterialProperties();
    }

    /// <summary>Cycles the TEST controls through mission highlight, all figures, and hidden.</summary>
    /// <summary>
    /// False while the child plays the missions: showing every figure would give the answer away,
    /// so the lines then switch only between the mission's figure and none.
    /// </summary>
    public bool AllowsAllFigures => missionController == null || !missionController.MissionModeActive;

    public void CycleVisibilityMode()
    {
        switch (mode)
        {
            case ConstellationOverlayMode.Mission:
                SetVisibilityMode(AllowsAllFigures ? ConstellationOverlayMode.All : ConstellationOverlayMode.Hidden);
                break;
            case ConstellationOverlayMode.All:
                SetVisibilityMode(ConstellationOverlayMode.Hidden);
                break;
            default:
                SetVisibilityMode(ConstellationOverlayMode.Mission);
                break;
        }
    }

    public void SetVisibilityMode(ConstellationOverlayMode newMode)
    {
        if (newMode == ConstellationOverlayMode.All && !AllowsAllFigures)
        {
            newMode = ConstellationOverlayMode.Mission;
        }

        if (mode == newMode)
        {
            return;
        }

        mode = newMode;
        rebuildRequested = true;
    }

    /// <summary>
    /// Temporarily overrides the mission figure shown by the TEST overlay. The drawing activity
    /// uses this so its guide always matches the constellation the player is tracing.
    /// </summary>
    public void SetHighlightedConstellationCode(string constellationCode)
    {
        string normalizedCode = constellationCode?.Trim() ?? string.Empty;
        if (string.Equals(highlightedConstellationCode, normalizedCode, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        highlightedConstellationCode = normalizedCode;
        rebuildRequested = true;
    }

    /// <summary>
    /// Draws the figures of another sky culture with the same HIP-based geometry; null restores
    /// the modern figures. Used by <see cref="SkyCultureController"/>.
    /// </summary>
    public void SetLineCatalog(ConstellationLineCatalog lineCatalog)
    {
        if (ReferenceEquals(cultureCatalog, lineCatalog))
        {
            return;
        }

        cultureCatalog = lineCatalog;
        catalog = lineCatalog;
        rebuildRequested = true;
    }

    public void SetLineColorOverride(Color color)
    {
        hasLineColorOverride = true;
        lineColorOverride = color;
    }

    public void ClearLineColorOverride()
    {
        hasLineColorOverride = false;
    }

    /// <summary>
    /// Scales the gap each line leaves around its stars. The Mesoamerican figures join stars
    /// only 1-2° apart (Orion's Belt), where the modern gaps would swallow the whole segment.
    /// </summary>
    public void SetStarGapScale(float scale)
    {
        scale = Mathf.Clamp01(scale);
        if (!Mathf.Approximately(starGapScale, scale))
        {
            starGapScale = scale;
            rebuildRequested = true;
        }
    }

    /// <summary>Requests an immediate rebuild after an external test control changes state.</summary>
    public void RequestRebuild()
    {
        rebuildRequested = true;
    }

    private void EnsureReferences()
    {
        if (vaultRenderer == null)
        {
            vaultRenderer = GetComponent<StellarVaultRenderer>();
        }

        if (vaultRenderer == null)
        {
            vaultRenderer = FindFirstObjectByType<StellarVaultRenderer>();
        }

        if (missionController == null)
        {
            missionController = FindFirstObjectByType<CelestialMissionController>();
        }
    }

    private bool EnsureCatalogLoaded()
    {
        if (catalog != null)
        {
            return true;
        }

        if (ConstellationLineCatalogLoader.TryLoad(out catalog, out string error))
        {
            return true;
        }

        if (!loadFailureLogged)
        {
            Debug.LogError($"No se pudo cargar el trazado de constelaciones: {error}", this);
            loadFailureLogged = true;
        }

        return false;
    }

    private bool EnsureRuntimeObjects()
    {
        if (runtimeMesh == null)
        {
            runtimeMesh = new Mesh
            {
                name = "Runtime Constellation Overlay Mesh",
                indexFormat = IndexFormat.UInt32,
                hideFlags = HideFlags.HideAndDontSave
            };
            runtimeMesh.MarkDynamic();
        }

        if (runtimeMaterial == null)
        {
            Shader shader = Resources.Load<Shader>(FallbackShaderResourcePath);
            if (shader == null)
            {
                shader = Shader.Find("Observatorio/ConstellationFigureLineURP");
            }

            if (shader == null)
            {
                if (!loadFailureLogged)
                {
                    Debug.LogError("No se encontró el shader Observatorio/ConstellationFigureLineURP.", this);
                    loadFailureLogged = true;
                }

                return false;
            }

            runtimeMaterial = new Material(shader)
            {
                name = "Runtime Constellation Overlay Material",
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        if (runtimeObject == null)
        {
            runtimeObject = new GameObject(
                "Constellation Overlay (Runtime)",
                typeof(MeshFilter),
                typeof(MeshRenderer)
            )
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = gameObject.layer
            };
            runtimeObject.transform.position = Vector3.zero;
            runtimeObject.transform.rotation = Quaternion.identity;
            runtimeObject.transform.localScale = Vector3.one;

            runtimeMeshFilter = runtimeObject.GetComponent<MeshFilter>();
            runtimeMeshRenderer = runtimeObject.GetComponent<MeshRenderer>();
            runtimeMeshRenderer.sharedMaterial = runtimeMaterial;
            runtimeMeshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            runtimeMeshRenderer.receiveShadows = false;
            runtimeMeshRenderer.lightProbeUsage = LightProbeUsage.Off;
            runtimeMeshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            runtimeMeshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        runtimeMeshFilter.sharedMesh = runtimeMesh;
        return true;
    }

    private void RebuildMesh(string missionConstellationCode)
    {
        meshVertices.Clear();
        meshUvs.Clear();
        meshColors.Clear();
        meshTriangles.Clear();
        drawnSegmentCount = 0;
        missingEndpointCount = 0;

        if (runtimeMesh == null || runtimeMeshRenderer == null || vaultRenderer == null || !vaultRenderer.IsCatalogReady)
        {
            ClearRenderedMesh();
            return;
        }

        if (mode == ConstellationOverlayMode.All)
        {
            // With every figure on screen the active one keeps full strength and the rest step
            // back, so the mission target still reads first. Without a target none are dimmed.
            bool hasActiveFigure = !string.IsNullOrWhiteSpace(missionConstellationCode);
            Color activeColor = Color.white;
            Color backgroundColor = new Color(1f, 1f, 1f, hasActiveFigure ? backgroundFigureOpacity : 1f);
            IReadOnlyList<ConstellationLineFigure> figures = catalog.Figures;
            for (int index = 0; index < figures.Count; index++)
            {
                ConstellationLineFigure candidate = figures[index];
                bool isActive = hasActiveFigure
                                && string.Equals(candidate.Code, missionConstellationCode, StringComparison.OrdinalIgnoreCase);
                AppendFigure(candidate, isActive ? activeColor : backgroundColor);
            }
        }
        else if (mode == ConstellationOverlayMode.Mission
                 && !string.IsNullOrWhiteSpace(missionConstellationCode)
                 && catalog.TryGetFigure(missionConstellationCode, out ConstellationLineFigure figure))
        {
            AppendFigure(figure, Color.white);
        }

        runtimeMesh.Clear(false);
        if (meshVertices.Count == 0)
        {
            runtimeMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 0.01f);
            runtimeMeshRenderer.enabled = false;
            return;
        }

        runtimeMesh.SetVertices(meshVertices);
        runtimeMesh.SetUVs(0, meshUvs);
        runtimeMesh.SetColors(meshColors);
        runtimeMesh.SetTriangles(meshTriangles, 0, false);
        float boundsDiameter = Mathf.Max(1f, vaultRenderer.VaultRadius * 2.1f);
        runtimeMesh.bounds = new Bounds(Vector3.zero, Vector3.one * boundsDiameter);
        runtimeMeshRenderer.enabled = true;
    }

    private void ClearRenderedMesh()
    {
        if (runtimeMesh != null)
        {
            runtimeMesh.Clear(false);
        }

        if (runtimeMeshRenderer != null)
        {
            runtimeMeshRenderer.enabled = false;
        }
    }

    private void AppendFigure(ConstellationLineFigure figure, Color vertexColor)
    {
        IReadOnlyList<ConstellationLinePath> paths = figure.Polylines;
        for (int pathIndex = 0; pathIndex < paths.Count; pathIndex++)
        {
            IReadOnlyList<int> hipIds = paths[pathIndex].HipIds;
            for (int hipIndex = 0; hipIndex < hipIds.Count - 1; hipIndex++)
            {
                if (!vaultRenderer.TryGetStarByHipId(hipIds[hipIndex], out StellarVaultRenderer.StarInfo firstStar)
                    || !vaultRenderer.TryGetStarByHipId(hipIds[hipIndex + 1], out StellarVaultRenderer.StarInfo secondStar))
                {
                    missingEndpointCount++;
                    continue;
                }

                AppendGreatCircleRibbon(
                    firstStar.Direction,
                    secondStar.Direction,
                    CalculateStarGapDegrees(firstStar.Magnitude),
                    CalculateStarGapDegrees(secondStar.Magnitude),
                    vertexColor
                );
                drawnSegmentCount++;
            }
        }

        foreach (ConstellationLineRing ring in figure.Rings)
        {
            AppendRing(ring, vertexColor);
        }
    }

    private void AppendRing(ConstellationLineRing ring, Color vertexColor)
    {
        Vector3 sum = Vector3.zero;
        foreach (int hipId in ring.HipIds)
        {
            if (vaultRenderer.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo star))
            {
                sum += star.Direction;
            }
            else
            {
                missingEndpointCount++;
            }
        }

        if (sum.sqrMagnitude < 1e-8f)
        {
            return;
        }

        const int RingSegments = 32;
        Vector3 centre = sum.normalized;
        Vector3 across = PickStablePerpendicular(centre);
        Vector3 along = Vector3.Cross(centre, across);
        float radius = ring.radiusDegrees * Mathf.Deg2Rad;
        Vector3 previous = Vector3.zero;
        for (int index = 0; index <= RingSegments; index++)
        {
            float angle = 2f * Mathf.PI * index / RingSegments;
            Vector3 point = (Mathf.Cos(radius) * centre
                             + Mathf.Sin(radius) * (Mathf.Cos(angle) * across + Mathf.Sin(angle) * along)).normalized;
            if (index > 0)
            {
                AppendGreatCircleRibbon(previous, point, 0f, 0f, vertexColor, false);
                drawnSegmentCount++;
            }

            previous = point;
        }
    }

    private float CalculateStarGapDegrees(float magnitude)
    {
        if (float.IsNaN(magnitude) || float.IsInfinity(magnitude))
        {
            return starGapMinDegrees * starGapScale;
        }

        float brightness01 = Mathf.InverseLerp(FaintestGapMagnitude, BrightestGapMagnitude, magnitude);
        return Mathf.Lerp(starGapMinDegrees, starGapMaxDegrees, brightness01) * starGapScale;
    }

    private void AppendGreatCircleRibbon(
        Vector3 firstDirection,
        Vector3 secondDirection,
        float startGapDegrees,
        float endGapDegrees,
        Color vertexColor,
        bool fadeEnds = true)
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
            // The supplied Stellarium data has no antipodal segments, but keep this branch
            // deterministic should a future catalogue include one.
            rotationAxis = Vector3.Cross(firstDirection, PickStablePerpendicular(firstDirection));
        }

        rotationAxis.Normalize();

        float totalGap = startGapDegrees + endGapDegrees;
        float availableGap = Mathf.Max(0f, arcDegrees - MinimumVisibleArcDegrees);
        if (totalGap > availableGap)
        {
            float gapScale = totalGap > 0f ? availableGap / totalGap : 0f;
            startGapDegrees *= gapScale;
            endGapDegrees *= gapScale;
        }

        float visibleDegrees = arcDegrees - startGapDegrees - endGapDegrees;
        int arcSteps = Mathf.Max(1, Mathf.CeilToInt(visibleDegrees / maxArcStepDegrees));
        float domeRadius = Mathf.Max(0.01f, vaultRenderer.VaultRadius - lineRadiusInset);
        float halfWidth = Mathf.Tan(lineGlowWidthDegrees * 0.5f * Mathf.Deg2Rad) * domeRadius;
        // The rotation axis is perpendicular to the whole arc, so offsetting along it yields a
        // constant-width ribbon that faces the observer at the dome center.
        Vector3 sideOffset = rotationAxis * halfWidth;
        int firstVertex = meshVertices.Count;

        for (int step = 0; step <= arcSteps; step++)
        {
            float interpolation = step / (float)arcSteps;
            float degreesFromStart = visibleDegrees * interpolation;
            float degreesToEnd = visibleDegrees - degreesFromStart;
            Vector3 direction = Quaternion.AngleAxis(startGapDegrees + degreesFromStart, rotationAxis) * firstDirection;
            direction.Normalize();
            Vector3 center = direction * domeRadius;

            // A ring is a closed chain of short arcs: its joints must not fade.
            float fadeFromStart = fadeEnds ? degreesFromStart : NoEndFadeDegrees;
            float fadeToEnd = fadeEnds ? degreesToEnd : NoEndFadeDegrees;
            meshVertices.Add(center + sideOffset);
            meshUvs.Add(new Vector4(1f, fadeFromStart, fadeToEnd, 0f));
            meshColors.Add(vertexColor);

            meshVertices.Add(center - sideOffset);
            meshUvs.Add(new Vector4(-1f, fadeFromStart, fadeToEnd, 0f));
            meshColors.Add(vertexColor);
        }

        for (int step = 0; step < arcSteps; step++)
        {
            int current = firstVertex + step * 2;
            meshTriangles.Add(current);
            meshTriangles.Add(current + 2);
            meshTriangles.Add(current + 3);
            meshTriangles.Add(current);
            meshTriangles.Add(current + 3);
            meshTriangles.Add(current + 1);
        }
    }

    private void UpdateFade()
    {
        float targetOpacity = mode == ConstellationOverlayMode.Hidden ? 0f : 1f;
        if (fadeSeconds <= 0f)
        {
            fadeOpacity = targetOpacity;
            return;
        }

        fadeOpacity = Mathf.MoveTowards(fadeOpacity, targetOpacity, Time.unscaledDeltaTime / fadeSeconds);
    }

    private void UpdateMaterialProperties()
    {
        if (runtimeMaterial == null)
        {
            return;
        }

        runtimeMaterial.SetColor(LineColorId, hasLineColorOverride ? lineColorOverride : lineColor);
        runtimeMaterial.SetFloat(EmissionStrengthId, emissionStrength);
        runtimeMaterial.SetFloat(OpacityId, fadeOpacity);
        runtimeMaterial.SetFloat(CoreFractionId, Mathf.Clamp(lineCoreWidthDegrees / lineGlowWidthDegrees, 0.01f, 1f));
        runtimeMaterial.SetFloat(GlowStrengthId, glowStrength);
        runtimeMaterial.SetFloat(EndFadeDegreesId, endFadeDegrees);
        runtimeMaterial.SetVector(SkyCenterId, vaultRenderer != null ? vaultRenderer.SkyCenterWorldPosition : Vector3.zero);
        runtimeMaterial.SetFloat(
            HorizonClipEnabledId,
            vaultRenderer != null && vaultRenderer.HorizonClippingEnabled ? 1f : 0f
        );
        runtimeMaterial.SetFloat(
            HorizonClipHeightId,
            vaultRenderer != null ? vaultRenderer.HorizonClipRelativeHeight : 0f
        );

        // The mesh contains positions relative to the observer's sky center. Translate the
        // runtime object for correct Unity frustum culling, but never parent or rotate it with
        // the camera: celestial rotation is owned exclusively by StellarVaultRenderer.
        if (runtimeObject != null)
        {
            runtimeObject.transform.SetPositionAndRotation(
                vaultRenderer != null ? vaultRenderer.SkyCenterWorldPosition : Vector3.zero,
                Quaternion.identity
            );
        }
    }

    private string ResolveMissionConstellationCode()
    {
        if (missionController == null || !missionController.HasMission || !missionController.MissionModeActive)
        {
            return string.Empty;
        }

        // A figure the child is being guided to draw appears line by line (MissionGuide); the
        // whole figure shows only once it is drawn.
        if (missionController.IsGuidedTrace && !missionController.IsCompleted)
        {
            return string.Empty;
        }

        CelestialMissionDefinition mission = missionController.ActiveMission;
        switch (mission.targetKind)
        {
            case CelestialMissionTargetKind.Constellation:
            case CelestialMissionTargetKind.Figure:
            case CelestialMissionTargetKind.Trace:
            case CelestialMissionTargetKind.Learn:
                // Figures and cards name their figure (or * for any, which highlights none).
                string code = mission.constellationCode?.Trim() ?? string.Empty;
                return code == "*" ? string.Empty : code;
            case CelestialMissionTargetKind.Star:
            case CelestialMissionTargetKind.Zoom:
                return mission.hipId > 0
                       && vaultRenderer != null
                       && vaultRenderer.TryGetStarByHipId(mission.hipId, out StellarVaultRenderer.StarInfo star)
                    ? star.Constellation?.Trim() ?? string.Empty
                    : string.Empty;
            default:
                return string.Empty;
        }
    }

    private string ResolveRenderedConstellationCode()
    {
        return string.IsNullOrWhiteSpace(highlightedConstellationCode)
            ? ResolveMissionConstellationCode()
            : highlightedConstellationCode;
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
            if (keyboard.cKey.wasPressedThisFrame)
            {
                CycleVisibilityMode();
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!readInputSystem && Input.GetKeyDown(KeyCode.C))
        {
            CycleVisibilityMode();
        }
#endif
    }

    private void DestroyRuntimeObjects()
    {
        Mesh meshToDestroy = runtimeMesh;
        Material materialToDestroy = runtimeMaterial;
        GameObject objectToDestroy = runtimeObject;

        runtimeMesh = null;
        runtimeMaterial = null;
        runtimeObject = null;
        runtimeMeshFilter = null;
        runtimeMeshRenderer = null;

        DestroyRuntimeObject(meshToDestroy);
        DestroyRuntimeObject(materialToDestroy);
        DestroyRuntimeObject(objectToDestroy);
    }

    private static Vector3 PickStablePerpendicular(Vector3 direction)
    {
        Vector3 reference = Mathf.Abs(direction.y) < 0.9f ? Vector3.up : Vector3.right;
        return Vector3.Cross(reference, direction).normalized;
    }

    private static void DestroyRuntimeObject(UnityEngine.Object objectToDestroy)
    {
        if (objectToDestroy == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(objectToDestroy);
        }
        else
        {
            DestroyImmediate(objectToDestroy);
        }
    }
}
