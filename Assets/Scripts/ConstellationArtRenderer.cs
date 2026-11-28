using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Projects Stellarium's constellation illustrations onto the celestial dome. It follows the
/// figure selection of <see cref="ConstellationOverlayRenderer"/> (mission, all, hidden) and
/// places each texture exactly as Stellarium does through <see cref="ConstellationArtProjection"/>.
/// Only the illustrations are styled here: star positions and star rendering belong to
/// <see cref="StellarVaultRenderer"/> and are only ever read.
/// </summary>
[DisallowMultipleComponent]
public sealed class ConstellationArtRenderer : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/ConstellationArtURP";
    private const int NoiseTextureSize = 128;
    // Mask resolution follows each figure's size on the sky, so a faint star's window spans a
    // few texels whether the illustration covers 8° or 60°.
    private const float ClearanceDegreesPerTexel = 0.15f;
    private const int MinimumClearanceTextureSize = 32;
    private const int MaximumClearanceTextureSize = 256;
    // Inside this fraction of the clearance radius the drawing is fully stepped aside.
    private const float ClearanceCoreFraction = 0.45f;
    private const float ClearanceScaleProbeUv = 0.01f;
    private const float FaintestClearanceMagnitude = 6f;
    private const float BrightestClearanceMagnitude = -1f;

    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int NoiseTexId = Shader.PropertyToID("_NoiseTex");
    private static readonly int ClearanceTexId = Shader.PropertyToID("_ClearanceTex");
    private static readonly int LineTintId = Shader.PropertyToID("_LineTint");
    private static readonly int NebulaColorAId = Shader.PropertyToID("_NebulaColorA");
    private static readonly int NebulaColorBId = Shader.PropertyToID("_NebulaColorB");
    private static readonly int NebulaColorCId = Shader.PropertyToID("_NebulaColorC");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int RevealId = Shader.PropertyToID("_Reveal");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int LineGainId = Shader.PropertyToID("_LineGain");
    private static readonly int LineStrengthId = Shader.PropertyToID("_LineStrength");
    private static readonly int LineGlowStrengthId = Shader.PropertyToID("_LineGlowStrength");
    private static readonly int NebulaStrengthId = Shader.PropertyToID("_NebulaStrength");
    private static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
    private static readonly int GlowLodId = Shader.PropertyToID("_GlowLod");
    private static readonly int MistStrengthId = Shader.PropertyToID("_MistStrength");
    private static readonly int MistLodId = Shader.PropertyToID("_MistLod");
    private static readonly int MistWarpId = Shader.PropertyToID("_MistWarp");
    private static readonly int MistFloorId = Shader.PropertyToID("_MistFloor");
    private static readonly int NebulaScaleDegreesId = Shader.PropertyToID("_NebulaScaleDegrees");
    private static readonly int TurbulenceId = Shader.PropertyToID("_Turbulence");
    private static readonly int NebulaDriftSpeedId = Shader.PropertyToID("_NebulaDriftSpeed");
    private static readonly int DustStrengthId = Shader.PropertyToID("_DustStrength");
    private static readonly int StarClearanceId = Shader.PropertyToID("_StarClearance");
    private static readonly int RevealFrontStrengthId = Shader.PropertyToID("_RevealFrontStrength");
    private static readonly int SkySpanDegreesId = Shader.PropertyToID("_SkySpanDegrees");
    private static readonly int AnchorUv01Id = Shader.PropertyToID("_AnchorUv01");
    private static readonly int AnchorUv2Id = Shader.PropertyToID("_AnchorUv2");
    private static readonly int SkyCenterId = Shader.PropertyToID("_SkyCenter");
    private static readonly int HorizonClipEnabledId = Shader.PropertyToID("_HorizonClipEnabled");
    private static readonly int HorizonClipHeightId = Shader.PropertyToID("_HorizonClipHeight");

    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private ConstellationOverlayRenderer overlayRenderer;

    [Header("Ilustraciones")]
    [Tooltip("Ilustraciones encendidas al empezar. Apagadas: solo aparecen como premio al terminar de trazar una figura, o si se encienden con «Dibujos» en el menú.")]
    [SerializeField] private bool artOnAtStart;
    [SerializeField] private bool enableRuntimeToggleKey = true;
    [Tooltip("Las ilustraciones quedan entre las estrellas y las líneas del trazado.")]
    [SerializeField, Range(0.001f, 5f)] private float artRadiusInset = 0.1f;
    [Tooltip("Subdivisiones por lado de la malla que curva cada ilustración sobre la bóveda.")]
    [SerializeField, Range(2, 32)] private int gridResolution = 8;
    [Tooltip("Opacidad de las ilustraciones secundarias cuando se muestran todas las figuras.")]
    [SerializeField, Range(0f, 1f)] private float artOpacity = 0.3f;
    [Tooltip("Opacidad de la ilustración de la misión o de la figura recién completada.")]
    [SerializeField, Range(0f, 1f)] private float activeArtOpacity = 0.5f;
    [Tooltip("Duración del cambio de brillo entre figura secundaria y activa, en segundos.")]
    [SerializeField, Range(0f, 3f)] private float fadeSeconds = 0.4f;
    [Tooltip("Duración de la aparición: la bruma se reúne desde las estrellas ancla y los trazos se condensan en ella.")]
    [SerializeField, Range(0f, 5f)] private float revealSeconds = 1.4f;

    [Header("Aspecto nebular")]
    [Tooltip("Color de las líneas del dibujo: luz de estrellas.")]
    [SerializeField] private Color lineTint = new Color(0.88f, 0.94f, 1f, 1f);
    [Tooltip("Color dominante del gas (azul de nebulosa de reflexión).")]
    [SerializeField] private Color nebulaColorA = new Color(0.4f, 0.58f, 1f, 1f);
    [Tooltip("Regiones de hidrógeno ionizado (violeta rosado).")]
    [SerializeField] private Color nebulaColorB = new Color(0.78f, 0.46f, 0.92f, 1f);
    [Tooltip("Gas más denso y zonas iluminadas de la pintura (turquesa de oxígeno ionizado).")]
    [SerializeField] private Color nebulaColorC = new Color(0.38f, 0.88f, 0.92f, 1f);
    [Tooltip("Nitidez con que la tinta y el contorno del dibujo se convierten en líneas de luz.")]
    [SerializeField, Range(0f, 12f)] private float lineGain = 5f;
    [Tooltip("Brillo de las líneas de luz.")]
    [SerializeField, Range(0f, 3f)] private float lineStrength = 1.1f;
    [Tooltip("Resplandor estrecho alrededor de las líneas; alto, las líneas parecen neón cercano.")]
    [SerializeField, Range(0f, 4f)] private float lineGlowStrength = 0.55f;
    [Tooltip("Gas que llena la silueta, más brillante junto a las líneas.")]
    [SerializeField, Range(0f, 2f)] private float nebulaStrength = 0.5f;
    [Tooltip("Gas que desborda el contorno de la silueta.")]
    [SerializeField, Range(0f, 2f)] private float rimStrength = 0.2f;
    [Tooltip("Mipmap del resplandor de las líneas y del borde: más alto, más ancho.")]
    [SerializeField, Range(0f, 6f)] private float glowMipLevel = 2.6f;
    [Tooltip("Bruma exterior en jirones alrededor de la figura.")]
    [SerializeField, Range(0f, 4f)] private float mistStrength = 1f;
    [SerializeField, Range(0f, 7f)] private float mistMipLevel = 4.6f;
    [Tooltip("Cuánto se desplaza la bruma; los trazos nunca se mueven.")]
    [SerializeField, Range(0f, 0.2f)] private float mistWarp = 0.05f;
    [Tooltip("La bruma por debajo de este valor se corta: el cielo abierto entre trazos queda negro.")]
    [SerializeField, Range(0f, 0.2f)] private float mistFloor = 0.035f;
    [Tooltip("Grados de cielo que abarca un ciclo de la textura de nebulosa. Es igual en todas las figuras, sin importar su tamaño.")]
    [SerializeField, Range(4f, 60f)] private float nebulaScaleDegrees = 18f;
    [Tooltip("Cuánto retuerce la estructura grande del gas a su turbulencia fina.")]
    [SerializeField, Range(0f, 2f)] private float turbulence = 0.9f;
    [Tooltip("Evolución de la turbulencia fina, en ciclos por segundo. Debe ser casi imperceptible: lo que se mueve a simple vista se siente cercano.")]
    [SerializeField, Range(0f, 0.02f)] private float nebulaDriftSpeed = 0.002f;
    [Tooltip("Opacidad de las vetas de polvo oscuro que cruzan el gas y las líneas.")]
    [SerializeField, Range(0f, 1f)] private float dustStrength = 0.6f;
    [Tooltip("Brillo del frente que recorre los trazos mientras se condensan.")]
    [SerializeField, Range(0f, 8f)] private float revealFrontStrength = 2f;

    [Header("Respeto a las estrellas")]
    [Tooltip("Cuánto se aparta el dibujo alrededor de las estrellas reales de las figuras (1 = por completo).")]
    [SerializeField, Range(0f, 1f)] private float starClearance = 0.75f;
    [Tooltip("Radio del hueco alrededor de una estrella tenue, en grados.")]
    [SerializeField, Range(0f, 2f)] private float starClearanceMinDegrees = 0.2f;
    [Tooltip("Radio del hueco alrededor de una estrella muy brillante, en grados.")]
    [SerializeField, Range(0f, 3f)] private float starClearanceMaxDegrees = 0.45f;

    private sealed class FigureSlot
    {
        public GameObject Object;
        public MeshRenderer Renderer;
        public Mesh Mesh;
        public string Code;
        public float Opacity;
        public float TargetOpacity;
        public float Reveal;
    }

    private readonly Dictionary<string, FigureSlot> activeSlots =
        new Dictionary<string, FigureSlot>(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<FigureSlot> slotPool = new Stack<FigureSlot>();
    private readonly List<FigureSlot> allSlots = new List<FigureSlot>();
    private readonly List<string> releasedCodes = new List<string>();
    private readonly Dictionary<string, Material> materialsByCode =
        new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture2D> clearanceByCode =
        new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, float> desiredOpacities =
        new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
    private readonly List<Vector3> meshVertices = new List<Vector3>(1089);
    private readonly List<Vector2> meshUvs = new List<Vector2>(1089);
    private readonly List<int> meshTriangles = new List<int>(6144);
    private readonly List<Vector3> windowDirections = new List<Vector3>(64);
    private readonly List<float> windowRadii = new List<float>(64);

    private ConstellationArtCatalog catalog;
    private Shader artShader;
    private Texture2D nebulaNoiseTexture;
    private GameObject runtimeRoot;
    private int[] windowHipIds;
    private int observedFrameRevision = int.MinValue;
    private ConstellationOverlayMode observedOverlayMode;
    private string observedActiveCode;
    private string revealedConstellationCode = string.Empty;
    // Whether the "Dibujos" toggle is on; the reward of a finished tracing shows either way.
    private bool artEnabled;
    private bool rebuildRequested = true;
    private bool lookPropertiesDirty = true;
    private bool clearanceDirty;
    private bool loadFailureLogged;
    private int drawnFigureCount;
    private int missingAnchorFigureCount;
    private int missingTextureCount;

    public bool ArtEnabled => artEnabled;
    public int LoadedFigureCount => catalog == null ? 0 : catalog.FigureCount;
    public int DrawnFigureCount => drawnFigureCount;
    public int MissingAnchorFigureCount => missingAnchorFigureCount;
    public int MissingTextureCount => missingTextureCount;
    public string RevealedConstellationCode => revealedConstellationCode;

    private void Awake()
    {
        artEnabled = artOnAtStart;
        EnsureReferences();
    }

    private void OnEnable()
    {
        EnsureReferences();
        rebuildRequested = true;
    }

    private void OnDisable()
    {
        for (int index = 0; index < allSlots.Count; index++)
        {
            FigureSlot slot = allSlots[index];
            if (slot.Renderer != null)
            {
                slot.Renderer.enabled = false;
            }
        }
    }

    private void OnDestroy()
    {
        DestroyRuntimeObjects();
    }

    private void OnValidate()
    {
        artRadiusInset = Mathf.Clamp(artRadiusInset, 0.001f, 5f);
        gridResolution = Mathf.Clamp(gridResolution, 2, 32);
        artOpacity = Mathf.Clamp01(artOpacity);
        activeArtOpacity = Mathf.Clamp01(activeArtOpacity);
        fadeSeconds = Mathf.Clamp(fadeSeconds, 0f, 3f);
        revealSeconds = Mathf.Clamp(revealSeconds, 0f, 5f);
        lineGain = Mathf.Clamp(lineGain, 0f, 12f);
        lineStrength = Mathf.Clamp(lineStrength, 0f, 3f);
        lineGlowStrength = Mathf.Clamp(lineGlowStrength, 0f, 4f);
        nebulaStrength = Mathf.Clamp(nebulaStrength, 0f, 2f);
        rimStrength = Mathf.Clamp(rimStrength, 0f, 2f);
        glowMipLevel = Mathf.Clamp(glowMipLevel, 0f, 6f);
        mistStrength = Mathf.Clamp(mistStrength, 0f, 4f);
        mistMipLevel = Mathf.Clamp(mistMipLevel, 0f, 7f);
        mistWarp = Mathf.Clamp(mistWarp, 0f, 0.2f);
        mistFloor = Mathf.Clamp(mistFloor, 0f, 0.2f);
        nebulaScaleDegrees = Mathf.Clamp(nebulaScaleDegrees, 4f, 60f);
        turbulence = Mathf.Clamp(turbulence, 0f, 2f);
        nebulaDriftSpeed = Mathf.Clamp(nebulaDriftSpeed, 0f, 0.02f);
        dustStrength = Mathf.Clamp01(dustStrength);
        revealFrontStrength = Mathf.Clamp(revealFrontStrength, 0f, 8f);
        starClearance = Mathf.Clamp01(starClearance);
        starClearanceMinDegrees = Mathf.Clamp(starClearanceMinDegrees, 0f, 2f);
        starClearanceMaxDegrees = Mathf.Clamp(starClearanceMaxDegrees, starClearanceMinDegrees, 3f);
        rebuildRequested = true;
        lookPropertiesDirty = true;
        clearanceDirty = true;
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

        int currentFrameRevision = vaultRenderer != null ? vaultRenderer.CelestialFrameRevision : int.MinValue;
        ConstellationOverlayMode currentOverlayMode = overlayRenderer != null
            ? overlayRenderer.Mode
            : ConstellationOverlayMode.Hidden;
        string currentActiveCode = overlayRenderer != null ? overlayRenderer.ActiveConstellationCode : string.Empty;
        if (rebuildRequested
            || currentFrameRevision != observedFrameRevision
            || currentOverlayMode != observedOverlayMode
            || !string.Equals(currentActiveCode, observedActiveCode, StringComparison.OrdinalIgnoreCase))
        {
            RebuildMeshes();
            observedFrameRevision = currentFrameRevision;
            observedOverlayMode = currentOverlayMode;
            observedActiveCode = currentActiveCode;
            rebuildRequested = false;
        }
    }

    private void LateUpdate()
    {
        UpdateFadesAndMaterials();
    }

    public void SetArtEnabled(bool value)
    {
        if (artEnabled == value)
        {
            return;
        }

        artEnabled = value;
        rebuildRequested = true;
    }

    public void ToggleArt()
    {
        SetArtEnabled(!artEnabled);
    }

    /// <summary>
    /// Shows one illustration even while the line overlay is hidden. The drawing activity uses
    /// it to reveal the figure the player has just completed; an empty code clears it.
    /// </summary>
    public void SetRevealedConstellationCode(string constellationCode)
    {
        string normalizedCode = constellationCode?.Trim() ?? string.Empty;
        if (string.Equals(revealedConstellationCode, normalizedCode, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        revealedConstellationCode = normalizedCode;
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

        if (overlayRenderer == null)
        {
            overlayRenderer = GetComponent<ConstellationOverlayRenderer>();
        }

        if (overlayRenderer == null)
        {
            overlayRenderer = FindFirstObjectByType<ConstellationOverlayRenderer>();
        }
    }

    private bool EnsureCatalogLoaded()
    {
        if (catalog != null)
        {
            return true;
        }

        if (ConstellationArtCatalogLoader.TryLoad(out catalog, out string error))
        {
            return true;
        }

        if (!loadFailureLogged)
        {
            Debug.LogError($"No se pudieron cargar las ilustraciones de constelaciones: {error}", this);
            loadFailureLogged = true;
        }

        return false;
    }

    private bool EnsureRuntimeObjects()
    {
        if (artShader == null)
        {
            artShader = Resources.Load<Shader>(ShaderResourcePath);
            if (artShader == null)
            {
                artShader = Shader.Find("Observatorio/ConstellationArtURP");
            }

            if (artShader == null)
            {
                if (!loadFailureLogged)
                {
                    Debug.LogError("No se encontró el shader Observatorio/ConstellationArtURP.", this);
                    loadFailureLogged = true;
                }

                return false;
            }
        }

        EnsureNebulaNoiseTexture();

        if (runtimeRoot == null)
        {
            runtimeRoot = new GameObject("Constellation Art (Runtime)")
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = gameObject.layer
            };
            runtimeRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        return true;
    }

    private void RebuildMeshes()
    {
        drawnFigureCount = 0;
        missingAnchorFigureCount = 0;
        missingTextureCount = 0;
        CollectDesiredFigures();

        if (vaultRenderer == null || !vaultRenderer.IsCatalogReady || catalog == null || runtimeRoot == null)
        {
            desiredOpacities.Clear();
        }

        if (clearanceDirty)
        {
            DestroyClearanceTextures();
            clearanceDirty = false;
        }

        // Figures that leave the selection fade out on their current mesh; the rest are rebuilt
        // for the present frame so they keep following the stars.
        foreach (KeyValuePair<string, FigureSlot> pair in activeSlots)
        {
            if (!desiredOpacities.ContainsKey(pair.Key))
            {
                pair.Value.TargetOpacity = 0f;
            }
        }

        foreach (KeyValuePair<string, float> pair in desiredOpacities)
        {
            if (!catalog.TryGetFigure(pair.Key, out ConstellationArtFigure figure))
            {
                // Puppis, Vela and Serpens have no illustration of their own: Stellarium draws
                // them inside Argo Navis (Car) and Ophiuchus.
                continue;
            }

            if (!TryCreateProjection(figure, out ConstellationArtProjection projection))
            {
                missingAnchorFigureCount++;
                HideSlot(figure.Code);
                continue;
            }

            if (!TryGetMaterial(figure, projection, out Material material))
            {
                missingTextureCount++;
                continue;
            }

            bool hasSlot = activeSlots.TryGetValue(figure.Code, out FigureSlot slot);
            if (!hasSlot)
            {
                slot = AcquireSlot(figure.Code, material);
            }

            if (!TryBuildFigureMesh(projection, slot.Mesh, out bool anyVertexAboveHorizon))
            {
                missingAnchorFigureCount++;
                slot.TargetOpacity = 0f;
                continue;
            }

            if (vaultRenderer.HorizonClippingEnabled && !anyVertexAboveHorizon)
            {
                slot.TargetOpacity = 0f;
                continue;
            }

            // Visibility is carried by the reveal; a figure that is fully dark starts directly at
            // its brightness so the gathering mist is not also fading in.
            if (slot.Reveal <= 0f)
            {
                slot.Opacity = pair.Value;
            }

            slot.TargetOpacity = pair.Value;
            drawnFigureCount++;
        }
    }

    private void HideSlot(string code)
    {
        if (activeSlots.TryGetValue(code, out FigureSlot slot))
        {
            slot.TargetOpacity = 0f;
        }
    }

    private void CollectDesiredFigures()
    {
        desiredOpacities.Clear();
        if (catalog == null)
        {
            return;
        }

        // The reward for a figure traced to the end, whatever the toggle says.
        if (!string.IsNullOrWhiteSpace(revealedConstellationCode))
        {
            desiredOpacities[revealedConstellationCode] = activeArtOpacity;
        }

        if (!artEnabled)
        {
            return;
        }

        string activeCode = overlayRenderer != null ? overlayRenderer.ActiveConstellationCode : string.Empty;
        ConstellationOverlayMode overlayMode = overlayRenderer != null
            ? overlayRenderer.Mode
            : ConstellationOverlayMode.Hidden;

        if (overlayMode == ConstellationOverlayMode.All)
        {
            IReadOnlyList<ConstellationArtFigure> figures = catalog.Figures;
            for (int index = 0; index < figures.Count; index++)
            {
                desiredOpacities[figures[index].Code] = artOpacity;
            }
        }

        if (overlayMode != ConstellationOverlayMode.Hidden && !string.IsNullOrWhiteSpace(activeCode))
        {
            desiredOpacities[activeCode] = activeArtOpacity;
        }
    }

    private bool TryCreateProjection(ConstellationArtFigure figure, out ConstellationArtProjection projection)
    {
        projection = default;
        IReadOnlyList<ConstellationArtAnchor> anchors = figure.Anchors;
        return anchors.Count == ConstellationArtCatalog.AnchorsPerFigure
               && vaultRenderer.TryGetStarByHipId(anchors[0].HipId, out StellarVaultRenderer.StarInfo star0)
               && vaultRenderer.TryGetStarByHipId(anchors[1].HipId, out StellarVaultRenderer.StarInfo star1)
               && vaultRenderer.TryGetStarByHipId(anchors[2].HipId, out StellarVaultRenderer.StarInfo star2)
               && ConstellationArtProjection.TryCreate(
                   figure,
                   star0.Direction,
                   star1.Direction,
                   star2.Direction,
                   out projection
               );
    }

    private bool TryBuildFigureMesh(ConstellationArtProjection projection, Mesh mesh, out bool anyVertexAboveHorizon)
    {
        anyVertexAboveHorizon = false;
        float radius = Mathf.Max(0.01f, vaultRenderer.VaultRadius - artRadiusInset);
        float horizonHeight = vaultRenderer.HorizonClipRelativeHeight;
        int verticesPerRow = gridResolution + 1;

        meshVertices.Clear();
        meshUvs.Clear();
        meshTriangles.Clear();

        for (int row = 0; row <= gridResolution; row++)
        {
            float v = row / (float)gridResolution;
            for (int column = 0; column <= gridResolution; column++)
            {
                float u = column / (float)gridResolution;
                if (!projection.TryProject(new Vector2(u, v), out Vector3 direction))
                {
                    return false;
                }

                Vector3 position = direction * radius;
                if (position.y >= horizonHeight)
                {
                    anyVertexAboveHorizon = true;
                }

                meshVertices.Add(position);
                meshUvs.Add(new Vector2(u, v));
            }
        }

        for (int row = 0; row < gridResolution; row++)
        {
            for (int column = 0; column < gridResolution; column++)
            {
                int corner = row * verticesPerRow + column;
                meshTriangles.Add(corner);
                meshTriangles.Add(corner + verticesPerRow);
                meshTriangles.Add(corner + 1);
                meshTriangles.Add(corner + 1);
                meshTriangles.Add(corner + verticesPerRow);
                meshTriangles.Add(corner + verticesPerRow + 1);
            }
        }

        mesh.Clear(false);
        mesh.SetVertices(meshVertices);
        mesh.SetUVs(0, meshUvs);
        mesh.SetTriangles(meshTriangles, 0, false);
        // Tight bounds let Unity frustum-cull the illustrations that are behind the observer.
        mesh.RecalculateBounds();
        return true;
    }

    private bool TryGetMaterial(ConstellationArtFigure figure, ConstellationArtProjection projection, out Material material)
    {
        if (!materialsByCode.TryGetValue(figure.Code, out material) || material == null)
        {
            Texture2D texture = ConstellationArtCatalogLoader.LoadTexture(figure);
            if (texture == null)
            {
                material = null;
                return false;
            }

            material = new Material(artShader)
            {
                name = $"Runtime Constellation Art Material ({figure.Code})",
                hideFlags = HideFlags.HideAndDontSave
            };
            material.SetTexture(MainTexId, texture);
            material.SetTexture(NoiseTexId, nebulaNoiseTexture);
            material.SetFloat(SeedId, SeedFromCode(figure.Code));
            SetAnchorUvs(material, figure);
            SetSkySpan(material, projection);
            ApplyLookProperties(material);
            materialsByCode[figure.Code] = material;
        }

        EnsureStarClearance(figure, projection, material);
        return true;
    }

    /// <summary>The mist gathers outwards from the texture pixels of the three anchor stars.</summary>
    private static void SetAnchorUvs(Material material, ConstellationArtFigure figure)
    {
        IReadOnlyList<ConstellationArtAnchor> anchors = figure.Anchors;
        if (anchors.Count != ConstellationArtCatalog.AnchorsPerFigure)
        {
            return;
        }

        Vector2 anchor0 = AnchorToUv(anchors[0], figure);
        Vector2 anchor1 = AnchorToUv(anchors[1], figure);
        Vector2 anchor2 = AnchorToUv(anchors[2], figure);
        material.SetVector(AnchorUv01Id, new Vector4(anchor0.x, anchor0.y, anchor1.x, anchor1.y));
        material.SetVector(AnchorUv2Id, new Vector4(anchor2.x, anchor2.y, 0f, 0f));
    }

    private static Vector2 AnchorToUv(ConstellationArtAnchor anchor, ConstellationArtFigure figure)
    {
        // Anchor pixels are authored from the top-left; UV space starts at the bottom-left.
        return new Vector2(anchor.X / (float)figure.Width, 1f - anchor.Y / (float)figure.Height);
    }

    private void ApplyLookProperties(Material material)
    {
        material.SetColor(LineTintId, lineTint);
        material.SetColor(NebulaColorAId, nebulaColorA);
        material.SetColor(NebulaColorBId, nebulaColorB);
        material.SetColor(NebulaColorCId, nebulaColorC);
        material.SetFloat(LineGainId, lineGain);
        material.SetFloat(LineStrengthId, lineStrength);
        material.SetFloat(LineGlowStrengthId, lineGlowStrength);
        material.SetFloat(NebulaStrengthId, nebulaStrength);
        material.SetFloat(RimStrengthId, rimStrength);
        material.SetFloat(GlowLodId, glowMipLevel);
        material.SetFloat(MistStrengthId, mistStrength);
        material.SetFloat(MistLodId, mistMipLevel);
        material.SetFloat(MistWarpId, mistWarp);
        material.SetFloat(MistFloorId, mistFloor);
        material.SetFloat(NebulaScaleDegreesId, nebulaScaleDegrees);
        material.SetFloat(TurbulenceId, turbulence);
        material.SetFloat(NebulaDriftSpeedId, nebulaDriftSpeed);
        material.SetFloat(DustStrengthId, dustStrength);
        material.SetFloat(StarClearanceId, starClearance);
        material.SetFloat(RevealFrontStrengthId, revealFrontStrength);
    }

    /// <summary>
    /// The shader sizes the nebula in degrees of sky, so it needs how far the texture's sides
    /// reach. Like the clearance mask this belongs to the placement alone: the whole sky only
    /// ever turns as one rotation, which leaves every angle unchanged.
    /// </summary>
    private static void SetSkySpan(Material material, ConstellationArtProjection projection)
    {
        if (!projection.TryProject(new Vector2(0f, 0.5f), out Vector3 left)
            || !projection.TryProject(new Vector2(1f, 0.5f), out Vector3 right)
            || !projection.TryProject(new Vector2(0.5f, 0f), out Vector3 bottom)
            || !projection.TryProject(new Vector2(0.5f, 1f), out Vector3 top))
        {
            return;
        }

        material.SetVector(SkySpanDegreesId, new Vector4(
            AngleRadians(left, right) * Mathf.Rad2Deg,
            AngleRadians(bottom, top) * Mathf.Rad2Deg,
            0f,
            0f
        ));
    }

    /// <summary>
    /// Bakes, once per figure, where the drawing steps aside for real stars. A star's place on
    /// its illustration never changes: the whole sky, drawing included, turns as one rotation.
    /// </summary>
    private void EnsureStarClearance(ConstellationArtFigure figure, ConstellationArtProjection projection, Material material)
    {
        if (clearanceByCode.TryGetValue(figure.Code, out Texture2D existing) && existing != null)
        {
            return;
        }

        CollectStarWindows(projection, out float patchRadius);
        int size = ClearanceSizeFor(patchRadius);
        byte[] mask = BakeStarClearance(projection, windowDirections, windowRadii, size);
        Texture2D texture = CreateClearanceTexture(figure.Code, mask, size);
        clearanceByCode[figure.Code] = texture;
        material.SetTexture(ClearanceTexId, texture);
    }

    private static int ClearanceSizeFor(float patchRadiusRadians)
    {
        // The patch radius runs from its center to a corner: half a diagonal of the square.
        float sideDegrees = patchRadiusRadians * Mathf.Rad2Deg * 1.4142136f;
        int texels = Mathf.CeilToInt(sideDegrees / ClearanceDegreesPerTexel);
        return Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(1, texels)), MinimumClearanceTextureSize, MaximumClearanceTextureSize);
    }

    private void CollectStarWindows(ConstellationArtProjection projection, out float patchRadius)
    {
        windowDirections.Clear();
        windowRadii.Clear();
        patchRadius = 0f;
        if (!projection.TryProject(new Vector2(0.5f, 0.5f), out Vector3 patchCenter))
        {
            return;
        }

        for (int corner = 0; corner < 4; corner++)
        {
            Vector2 cornerUv = new Vector2(corner & 1, corner >> 1);
            if (projection.TryProject(cornerUv, out Vector3 cornerDirection))
            {
                patchRadius = Mathf.Max(patchRadius, AngleRadians(patchCenter, cornerDirection));
            }
        }

        float reach = Mathf.Min(Mathf.PI, patchRadius + starClearanceMaxDegrees * Mathf.Deg2Rad);
        float minimumDot = Mathf.Cos(reach);
        int[] hipIds = GetWindowHipIds();
        for (int index = 0; index < hipIds.Length; index++)
        {
            if (!vaultRenderer.TryGetStarByHipId(hipIds[index], out StellarVaultRenderer.StarInfo star)
                || Vector3.Dot(star.Direction, patchCenter) < minimumDot)
            {
                continue;
            }

            windowDirections.Add(star.Direction);
            windowRadii.Add(CalculateClearanceRadiusRadians(star.Magnitude));
        }
    }

    /// <summary>
    /// The stars that matter for recognising figures: every star of the stick figures plus the
    /// illustration anchors. The vault offers no bulk query, and it is only ever read here.
    /// </summary>
    private int[] GetWindowHipIds()
    {
        if (windowHipIds != null)
        {
            return windowHipIds;
        }

        HashSet<int> hipIds = new HashSet<int>();
        if (ConstellationLineCatalogLoader.TryLoad(out ConstellationLineCatalog lineCatalog, out _))
        {
            IReadOnlyList<ConstellationLineFigure> lineFigures = lineCatalog.Figures;
            for (int figureIndex = 0; figureIndex < lineFigures.Count; figureIndex++)
            {
                IReadOnlyList<ConstellationLinePath> paths = lineFigures[figureIndex].Polylines;
                for (int pathIndex = 0; pathIndex < paths.Count; pathIndex++)
                {
                    IReadOnlyList<int> pathHipIds = paths[pathIndex].HipIds;
                    for (int hipIndex = 0; hipIndex < pathHipIds.Count; hipIndex++)
                    {
                        hipIds.Add(pathHipIds[hipIndex]);
                    }
                }
            }
        }

        if (catalog != null)
        {
            IReadOnlyList<ConstellationArtFigure> artFigures = catalog.Figures;
            for (int figureIndex = 0; figureIndex < artFigures.Count; figureIndex++)
            {
                IReadOnlyList<ConstellationArtAnchor> anchors = artFigures[figureIndex].Anchors;
                for (int anchorIndex = 0; anchorIndex < anchors.Count; anchorIndex++)
                {
                    hipIds.Add(anchors[anchorIndex].HipId);
                }
            }
        }

        windowHipIds = new int[hipIds.Count];
        hipIds.CopyTo(windowHipIds);
        return windowHipIds;
    }

    private float CalculateClearanceRadiusRadians(float magnitude)
    {
        if (float.IsNaN(magnitude) || float.IsInfinity(magnitude))
        {
            return starClearanceMinDegrees * Mathf.Deg2Rad;
        }

        float brightness01 = Mathf.InverseLerp(FaintestClearanceMagnitude, BrightestClearanceMagnitude, magnitude);
        return Mathf.Lerp(starClearanceMinDegrees, starClearanceMaxDegrees, brightness01) * Mathf.Deg2Rad;
    }

    /// <summary>
    /// Rasterises one window per star into a square mask over the illustration: 0 at the star,
    /// easing back to 255 where the drawing is free. Distances are true angles on the sky, so
    /// the windows stay round even where Stellarium's placement shears the image.
    /// </summary>
    private static byte[] BakeStarClearance(
        ConstellationArtProjection projection,
        IReadOnlyList<Vector3> starDirections,
        IReadOnlyList<float> radiiRadians,
        int size)
    {
        float[] openness = new float[size * size];
        for (int index = 0; index < openness.Length; index++)
        {
            openness[index] = 1f;
        }

        int starCount = Mathf.Min(starDirections.Count, radiiRadians.Count);
        for (int starIndex = 0; starIndex < starCount; starIndex++)
        {
            Vector3 starDirection = starDirections[starIndex];
            float radius = radiiRadians[starIndex];
            if (radius <= 0f
                || !projection.TryUnproject(starDirection, out Vector2 starUv)
                || !projection.TryProject(starUv + new Vector2(ClearanceScaleProbeUv, 0f), out Vector3 alongU)
                || !projection.TryProject(starUv + new Vector2(0f, ClearanceScaleProbeUv), out Vector3 alongV))
            {
                continue;
            }

            // The local sky scale bounds the texel box the window can touch; the margin covers shear.
            float radiansPerUv = Mathf.Min(
                AngleRadians(starDirection, alongU),
                AngleRadians(starDirection, alongV)
            ) / ClearanceScaleProbeUv;
            float halfBox = Mathf.Min(0.5f, radius / Mathf.Max(radiansPerUv, 1e-5f) * 1.5f);
            if (starUv.x + halfBox < 0f || starUv.x - halfBox > 1f || starUv.y + halfBox < 0f || starUv.y - halfBox > 1f)
            {
                continue;
            }

            int minimumX = Mathf.Clamp(Mathf.FloorToInt((starUv.x - halfBox) * size), 0, size - 1);
            int maximumX = Mathf.Clamp(Mathf.CeilToInt((starUv.x + halfBox) * size), 0, size - 1);
            int minimumY = Mathf.Clamp(Mathf.FloorToInt((starUv.y - halfBox) * size), 0, size - 1);
            int maximumY = Mathf.Clamp(Mathf.CeilToInt((starUv.y + halfBox) * size), 0, size - 1);
            float innerRadius = radius * ClearanceCoreFraction;

            for (int y = minimumY; y <= maximumY; y++)
            {
                for (int x = minimumX; x <= maximumX; x++)
                {
                    Vector2 texelUv = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    if (!projection.TryProject(texelUv, out Vector3 texelDirection))
                    {
                        continue;
                    }

                    float angle = AngleRadians(starDirection, texelDirection);
                    if (angle >= radius)
                    {
                        continue;
                    }

                    float ramp = Mathf.Clamp01((angle - innerRadius) / (radius - innerRadius));
                    float value = ramp * ramp * (3f - 2f * ramp);
                    int texelIndex = y * size + x;
                    if (value < openness[texelIndex])
                    {
                        openness[texelIndex] = value;
                    }
                }
            }
        }

        byte[] mask = new byte[openness.Length];
        for (int index = 0; index < openness.Length; index++)
        {
            mask[index] = (byte)Mathf.RoundToInt(openness[index] * 255f);
        }

        return mask;
    }

    private static float AngleRadians(Vector3 first, Vector3 second)
    {
        // atan2 keeps sub-degree angles precise, where acos of a dot product loses them in float.
        return Mathf.Atan2(Vector3.Cross(first, second).magnitude, Vector3.Dot(first, second));
    }

    private static Texture2D CreateClearanceTexture(string code, byte[] mask, int size)
    {
        bool singleChannel = SystemInfo.SupportsTextureFormat(TextureFormat.R8);
        Texture2D texture = new Texture2D(
            size,
            size,
            singleChannel ? TextureFormat.R8 : TextureFormat.RGBA32,
            false,
            true
        )
        {
            name = $"Runtime Constellation Star Clearance ({code})",
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        if (singleChannel)
        {
            texture.SetPixelData(mask, 0);
        }
        else
        {
            Color32[] pixels = new Color32[mask.Length];
            for (int index = 0; index < mask.Length; index++)
            {
                pixels[index] = new Color32(mask[index], mask[index], mask[index], 255);
            }

            texture.SetPixels32(pixels);
        }

        texture.Apply(false, true);
        return texture;
    }

    /// <summary>
    /// One small tileable texture of soft fractal noise shared by every illustration: three
    /// independent channels drive the gas density, its dust lanes and its colour regions, read
    /// once at a large and once at a fine scale. Sampling it is far cheaper on Quest than
    /// evaluating several octaves of noise per pixel.
    /// </summary>
    private void EnsureNebulaNoiseTexture()
    {
        if (nebulaNoiseTexture != null)
        {
            return;
        }

        Color32[] pixels = new Color32[NoiseTextureSize * NoiseTextureSize];
        for (int y = 0; y < NoiseTextureSize; y++)
        {
            for (int x = 0; x < NoiseTextureSize; x++)
            {
                float u = x / (float)NoiseTextureSize;
                float v = y / (float)NoiseTextureSize;
                pixels[y * NoiseTextureSize + x] = new Color32(
                    NoiseByte(u, v, 11),
                    NoiseByte(u, v, 23),
                    NoiseByte(u, v, 37),
                    255
                );
            }
        }

        nebulaNoiseTexture = new Texture2D(NoiseTextureSize, NoiseTextureSize, TextureFormat.RGBA32, true, true)
        {
            name = "Runtime Constellation Nebula Noise",
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear
        };
        nebulaNoiseTexture.SetPixels32(pixels);
        nebulaNoiseTexture.Apply(true, true);
    }

    private static byte NoiseByte(float u, float v, int seed)
    {
        // Fractal noise clusters around one half; stretch it so the shader gets the full range.
        float value = Mathf.Clamp01((TileableFractalNoise(u, v, seed) - 0.5f) * 1.8f + 0.5f);
        return (byte)Mathf.RoundToInt(value * 255f);
    }

    private static float TileableFractalNoise(float u, float v, int seed)
    {
        float sum = 0f;
        float amplitude = 0.5f;
        float totalAmplitude = 0f;
        int period = 4;
        for (int octave = 0; octave < 5; octave++)
        {
            sum += amplitude * TileableValueNoise(u * period, v * period, period, seed + octave * 101);
            totalAmplitude += amplitude;
            amplitude *= 0.5f;
            period *= 2;
        }

        return sum / totalAmplitude;
    }

    private static float TileableValueNoise(float x, float y, int period, int seed)
    {
        int cellX = Mathf.FloorToInt(x);
        int cellY = Mathf.FloorToInt(y);
        float blendX = x - cellX;
        float blendY = y - cellY;
        blendX = blendX * blendX * (3f - 2f * blendX);
        blendY = blendY * blendY * (3f - 2f * blendY);

        int x0 = Wrap(cellX, period);
        int x1 = Wrap(cellX + 1, period);
        int y0 = Wrap(cellY, period);
        int y1 = Wrap(cellY + 1, period);
        float bottom = Mathf.Lerp(LatticeValue(x0, y0, seed), LatticeValue(x1, y0, seed), blendX);
        float top = Mathf.Lerp(LatticeValue(x0, y1, seed), LatticeValue(x1, y1, seed), blendX);
        return Mathf.Lerp(bottom, top, blendY);
    }

    private static int Wrap(int value, int period)
    {
        int remainder = value % period;
        return remainder < 0 ? remainder + period : remainder;
    }

    private static float LatticeValue(int x, int y, int seed)
    {
        unchecked
        {
            // Spatial-hash primes, then the MurmurHash3 finaliser (public domain) to spread bits.
            uint hash = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(seed * 83492791);
            hash ^= hash >> 16;
            hash *= 0x85EBCA6Bu;
            hash ^= hash >> 13;
            hash *= 0xC2B2AE35u;
            hash ^= hash >> 16;
            return (hash & 0x00FFFFFFu) / 16777215f;
        }
    }

    private static float SeedFromCode(string code)
    {
        unchecked
        {
            // FNV-1a: a stable per-figure offset, so neighbouring figures never share one gas pattern.
            uint hash = 2166136261u;
            for (int index = 0; index < code.Length; index++)
            {
                hash ^= code[index];
                hash *= 16777619u;
            }

            return (hash & 0xFFFFu) / 65535f;
        }
    }

    private FigureSlot AcquireSlot(string code, Material material)
    {
        FigureSlot slot = slotPool.Count > 0 ? slotPool.Pop() : CreateSlot();
        slot.Code = code;
        slot.Opacity = 0f;
        slot.TargetOpacity = 0f;
        slot.Reveal = 0f;
        slot.Object.name = $"Constellation Art {code} (Runtime)";
        slot.Renderer.sharedMaterial = material;
        slot.Renderer.enabled = false;
        slot.Object.SetActive(true);
        activeSlots[code] = slot;
        return slot;
    }

    private FigureSlot CreateSlot()
    {
        GameObject slotObject = new GameObject("Constellation Art (Runtime)", typeof(MeshFilter), typeof(MeshRenderer))
        {
            hideFlags = HideFlags.HideAndDontSave,
            layer = gameObject.layer
        };
        slotObject.transform.SetParent(runtimeRoot.transform, false);

        Mesh mesh = new Mesh
        {
            name = "Runtime Constellation Art Mesh",
            hideFlags = HideFlags.HideAndDontSave
        };
        mesh.MarkDynamic();

        slotObject.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer meshRenderer = slotObject.GetComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        FigureSlot slot = new FigureSlot
        {
            Object = slotObject,
            Renderer = meshRenderer,
            Mesh = mesh
        };
        allSlots.Add(slot);
        return slot;
    }

    private void ReleaseSlot(FigureSlot slot)
    {
        activeSlots.Remove(slot.Code);
        slot.Code = string.Empty;
        slot.Renderer.enabled = false;
        slot.Mesh.Clear(false);
        slot.Object.SetActive(false);
        slotPool.Push(slot);
    }

    private void UpdateFadesAndMaterials()
    {
        if (runtimeRoot == null)
        {
            return;
        }

        Vector3 skyCenter = vaultRenderer != null ? vaultRenderer.SkyCenterWorldPosition : Vector3.zero;
        bool horizonClipping = vaultRenderer != null && vaultRenderer.HorizonClippingEnabled;
        float horizonHeight = vaultRenderer != null ? vaultRenderer.HorizonClipRelativeHeight : 0f;
        float fadeStep = fadeSeconds <= 0f ? 1f : Time.unscaledDeltaTime / fadeSeconds;
        float revealStep = revealSeconds <= 0f ? 1f : Time.unscaledDeltaTime / revealSeconds;
        // Hiding dissolves at twice the speed of the reveal, so toggling off feels responsive.
        float hideStep = revealStep * 2f;

        if (lookPropertiesDirty)
        {
            foreach (KeyValuePair<string, Material> pair in materialsByCode)
            {
                if (pair.Value != null)
                {
                    ApplyLookProperties(pair.Value);
                }
            }

            lookPropertiesDirty = false;
        }

        // The meshes are relative to the observer's sky center. Translate the root for correct
        // frustum culling, but never rotate it: celestial rotation belongs to StellarVaultRenderer.
        runtimeRoot.transform.SetPositionAndRotation(skyCenter, Quaternion.identity);

        releasedCodes.Clear();
        foreach (KeyValuePair<string, FigureSlot> pair in activeSlots)
        {
            FigureSlot slot = pair.Value;
            bool shouldShow = slot.TargetOpacity > 0f;
            slot.Reveal = Mathf.MoveTowards(slot.Reveal, shouldShow ? 1f : 0f, shouldShow ? revealStep : hideStep);
            if (shouldShow)
            {
                // Brightness only moves while the figure stays wanted; a hiding figure dissolves
                // at the brightness it had.
                slot.Opacity = Mathf.MoveTowards(slot.Opacity, slot.TargetOpacity, fadeStep);
            }

            if (slot.Reveal <= 0f && !shouldShow)
            {
                releasedCodes.Add(pair.Key);
                continue;
            }

            Material material = slot.Renderer.sharedMaterial;
            if (material != null)
            {
                material.SetFloat(OpacityId, slot.Opacity);
                material.SetFloat(RevealId, slot.Reveal);
                material.SetVector(SkyCenterId, skyCenter);
                material.SetFloat(HorizonClipEnabledId, horizonClipping ? 1f : 0f);
                material.SetFloat(HorizonClipHeightId, horizonHeight);
            }

            slot.Renderer.enabled = true;
        }

        for (int index = 0; index < releasedCodes.Count; index++)
        {
            if (activeSlots.TryGetValue(releasedCodes[index], out FigureSlot slot))
            {
                ReleaseSlot(slot);
            }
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
            if (keyboard.bKey.wasPressedThisFrame)
            {
                ToggleArt();
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!readInputSystem && Input.GetKeyDown(KeyCode.B))
        {
            ToggleArt();
        }
#endif
    }

    private void DestroyClearanceTextures()
    {
        foreach (KeyValuePair<string, Texture2D> pair in clearanceByCode)
        {
            DestroyRuntimeObject(pair.Value);
        }

        clearanceByCode.Clear();
    }

    private void DestroyRuntimeObjects()
    {
        for (int index = 0; index < allSlots.Count; index++)
        {
            DestroyRuntimeObject(allSlots[index].Mesh);
        }

        foreach (KeyValuePair<string, Material> pair in materialsByCode)
        {
            DestroyRuntimeObject(pair.Value);
        }

        DestroyClearanceTextures();

        Texture2D noiseToDestroy = nebulaNoiseTexture;
        GameObject rootToDestroy = runtimeRoot;
        nebulaNoiseTexture = null;
        runtimeRoot = null;
        allSlots.Clear();
        activeSlots.Clear();
        slotPool.Clear();
        materialsByCode.Clear();

        DestroyRuntimeObject(noiseToDestroy);
        // Destroying the root also destroys every slot object parented to it.
        DestroyRuntimeObject(rootToDestroy);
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
