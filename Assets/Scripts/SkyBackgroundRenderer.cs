using System.Collections.Generic;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>What lies below the horizon.</summary>
public enum SkyGroundStyle
{
    Tierra,
    Oceano
}

/// <summary>
/// Draws what lies behind the catalogue stars: the diffuse light of the Milky Way from the
/// NASA SVS Deep Star Maps 2020 (Gaia DR2 + Tycho-2, every HYG star already drawn as a point
/// removed), the natural airglow, atmospheric extinction and, below the horizon, dark land or an
/// open sea. The map is oriented with <see cref="StellarVaultRenderer.RaDecToWorld"/>, so it can
/// never drift from the stars. It also publishes the extinction globals the star shader uses.
/// The sea is traced in the same full-sphere pass, without reflection cameras or extra geometry:
/// it mirrors the same sky function and the brightest stars, with wave slopes from the wind.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class SkyBackgroundRenderer : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/SkyBackgroundURP";
    private const string MilkyWayResourcePath = "Sky/MilkyWayGaiaDR2";
    private const string LanternGlowShaderResourcePath = "Shaders/LanternGlowURP";

    // Encoding written by Tools/build_milky_way_background.py.
    private const float MilkyWayKnee = 0.004f;
    private const float MilkyWayMaximum = 1.5f;

    // Calibration of the SVS map against HYG (printed by Tools/build_milky_way_background.py):
    // on the 11,929 unsaturated HYG stars of V 5-7 within 60° of the equator, a V = 0 star sums
    // to a pixel value of 106 × sec δ in hiptyc_2020_4k. The SVS stars are stretched by sec δ,
    // so pixels hold surface brightness: with equatorial pixels of 316.4" × 316.4", a value v is
    // v / (106 × 100,112) V = 0 stars per arcsec². The 8k map in Resources is written in these
    // same 4k units (each texel holds the value a 4k pixel of its surface brightness would).
    private const float SvsPixelValuePerZeroMagnitudeStarPerArcsec2 = 106f * 100112f;

    private static readonly int MilkyWayTexId = Shader.PropertyToID("_MilkyWayTex");
    private static readonly int MilkyWayKneeId = Shader.PropertyToID("_MilkyWayKnee");
    private static readonly int MilkyWayDecodeScaleId = Shader.PropertyToID("_MilkyWayDecodeScale");
    private static readonly int MilkyWayToSkyUnitsId = Shader.PropertyToID("_MilkyWayToSkyUnits");
    private static readonly int MilkyWayStrengthId = Shader.PropertyToID("_MilkyWayStrength");
    private static readonly int MilkyWaySaturationId = Shader.PropertyToID("_MilkyWaySaturation");
    private static readonly int MilkyWayLodBiasId = Shader.PropertyToID("_MilkyWayLodBias");
    private static readonly int HeadsetBlackPointId = Shader.PropertyToID("_HeadsetBlackPoint");
    private static readonly int AirglowStrengthId = Shader.PropertyToID("_AirglowStrength");
    private static readonly int AirglowColorId = Shader.PropertyToID("_AirglowColor");
    private static readonly int ScatteredSkyFactorId = Shader.PropertyToID("_ScatteredSkyFactor");
    private static readonly int GroundAlbedoId = Shader.PropertyToID("_GroundAlbedo");
    private static readonly int GroundColorId = Shader.PropertyToID("_GroundColor");
    private static readonly int SkyExposureId = Shader.PropertyToID("_SkyExposure");
    private static readonly int SkyCenterId = Shader.PropertyToID("_SkyCenter");
    private static readonly int HorizonEnabledId = Shader.PropertyToID("_HorizonEnabled");
    private static readonly int HorizonSinId = Shader.PropertyToID("_HorizonSin");
    private static readonly int WorldToRaDecRow0Id = Shader.PropertyToID("_WorldToRaDecRow0");
    private static readonly int WorldToRaDecRow1Id = Shader.PropertyToID("_WorldToRaDecRow1");
    private static readonly int WorldToRaDecRow2Id = Shader.PropertyToID("_WorldToRaDecRow2");
    private static readonly int AtmosphereEnabledId = Shader.PropertyToID("_SamazAtmosphereEnabled");
    private static readonly int ExtinctionRgbId = Shader.PropertyToID("_SamazExtinctionRgb");
    private static readonly int OceanWaveTexId = Shader.PropertyToID("_OceanWaveTex");
    private static readonly int OceanWaveTexSizeId = Shader.PropertyToID("_OceanWaveTexSize");
    private static readonly int OceanEyeHeightId = Shader.PropertyToID("_OceanEyeHeight");
    private static readonly int OceanLayer0Id = Shader.PropertyToID("_OceanLayer0");
    private static readonly int OceanLayer1Id = Shader.PropertyToID("_OceanLayer1");
    private static readonly int OceanLayer2Id = Shader.PropertyToID("_OceanLayer2");
    private static readonly int OceanLayerRotationsId = Shader.PropertyToID("_OceanLayerRotations");
    private static readonly int OceanLayerVarianceId = Shader.PropertyToID("_OceanLayerVariance");
    private static readonly int OceanUnresolvedSlopeId = Shader.PropertyToID("_OceanUnresolvedSlope");
    private static readonly int OceanWaterColorId = Shader.PropertyToID("_OceanWaterColor");
    private static readonly int OceanHorizontalExtinctionId = Shader.PropertyToID("_OceanHorizontalExtinction");
    private static readonly int OceanStarDirectionsId = Shader.PropertyToID("_OceanStarDirections");
    private static readonly int OceanStarColorsId = Shader.PropertyToID("_OceanStarColors");
    private static readonly int OceanStarCountId = Shader.PropertyToID("_OceanStarCount");
    private static readonly int OceanLanternPositionId = Shader.PropertyToID("_OceanLanternPosition");
    private static readonly int OceanLanternColorId = Shader.PropertyToID("_OceanLanternColor");
    private static readonly int OceanLanternSpotId = Shader.PropertyToID("_OceanLanternSpot");
    private static readonly int OceanLanternSpotInnerId = Shader.PropertyToID("_OceanLanternSpotInner");
    private static readonly int OceanLanternScatterId = Shader.PropertyToID("_OceanLanternScatter");
    private static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");

    private const string OceanKeyword = "_SKY_GROUND_OCEAN";
    private const int WaveTextureSize = 256;
    private const int WaveComponentCount = 64;
    // Slopes are stored in 8 bits as ±3.5 times the RMS slope of the generated field.
    private const float WaveSlopeEncodingRange = 3.5f;
    // Share of the Cox-Munk slope variance carried by the three texture layers (swell, wind
    // waves, ripples); the rest belongs to waves too small for the texture and becomes
    // microfacet roughness.
    private const float ResolvedSlopeVarianceFraction = 0.6f;
    private const float WindWaveRotationDegrees = 37f;
    private const float RippleRotationDegrees = -71f;
    private const int MaxGlintStars = 8;
    private const float GlintRefreshSeconds = 0.25f;
    // Lantern calibration for this sky's exposure: water only sends back 2-5 % of the light, so
    // intensity 1 is chosen to light a visible blue-green circle about 5 m across around the
    // player (≈ 0.06 on screen 2 m away, 0.2 straight below) and to make its glints sparkle.
    private const float LanternIntensityToSkyUnits = 28000f;
    // Scene lights use Unity's intensity; 2 (the usual default) equals the built-in lantern.
    private const float UnityLightIntensityToSkyUnits = LanternIntensityToSkyUnits * 0.5f;
    private const float SceneLightSearchRadiusMeters = 15f;
    private const float SceneLightSearchSeconds = 1f;
    // Minimum height of the lantern above the water, so it never ends up under the surface.
    private const float LanternMinimumHeightMeters = 0.3f;
    // A star of V = 0 delivers 10^0 "V = 0 fluxes"; spread over one steradian that is a surface
    // brightness of 1 / 4.2545e10 per arcsec², expressed here in zenith-airglow units.
    private static readonly float ZeroMagnitudeFluxToSkyUnitsPerSteradian =
        1f / (4.2545e10f * Mathf.Pow(10f, -0.4f * AtmosphericOptics.NaturalZenithSkyBrightness));

    private static Texture2D waveTexture;

    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private LocalSkyController localSkyController;

    [Header("Vía Láctea")]
    [SerializeField] private bool milkyWayEnabled = true;
    [Tooltip("1 = brillo calibrado contra el catálogo HYG.")]
    [SerializeField, Range(0f, 4f)] private float milkyWayStrength = 1f;
    [Tooltip("La luz tenue y extensa se ve con los bastones del ojo, casi sin color.")]
    [SerializeField, Range(0f, 1f)] private float milkyWaySaturation = 0.2f;

    [Header("Atmósfera")]
    [Tooltip("Extinción, enrojecimiento y centelleo cerca del horizonte, y brillo natural del cielo.")]
    [SerializeField] private bool atmosphereEnabled = true;
    [Tooltip("Brillo natural del cielo en el cenit, mag/arcsec² en V. 21.9 es un sitio oscuro sin Luna.")]
    [SerializeField, Range(18f, 22.5f)] private float zenithSkyBrightness = AtmosphericOptics.NaturalZenithSkyBrightness;
    [Tooltip("Multiplica la extinción típica de una noche despejada (más de 1 = cielo con bruma).")]
    [SerializeField, Range(0.5f, 2.5f)] private float extinctionScale = 1f;
    [SerializeField] private Color airglowColor = new Color(0.8f, 0.9f, 1.2f, 1f);
    [Tooltip("Brillo medio del cielo que la atmósfera dispersa hacia el horizonte, en unidades del cenit.")]
    [SerializeField, Range(0f, 4f)] private float scatteredSkyFactor = 2f;
    [SerializeField, Range(0f, 0.5f)] private float groundAlbedo = 0.12f;
    [SerializeField] private Color groundColor = new Color(0.55f, 0.6f, 0.7f, 1f);

    [Header("Suelo")]
    [SerializeField] private SkyGroundStyle groundStyle = SkyGroundStyle.Oceano;

    [Header("Océano")]
    [Tooltip("Altura de los ojos sobre el agua, en metros (cubierta de una lancha).")]
    [SerializeField, Range(0.5f, 30f)] private float eyeHeightMeters = 3f;
    [Tooltip("Viento a 12.5 m, en m/s. Fija la pendiente de las olas con la relación de Cox y Munk.")]
    [SerializeField, Range(0f, 12f)] private float windSpeedMetersPerSecond = 3f;
    [Tooltip("Hacia dónde sopla el viento, en grados desde el norte hacia el este.")]
    [SerializeField, Range(0f, 360f)] private float windDirectionDegrees = 60f;
    [Tooltip("Tamaño de la textura de olas en tres escalas: mar de fondo, olas de viento y rizos.")]
    [SerializeField, Range(10f, 120f)] private float swellTileMeters = 37f;
    [SerializeField, Range(3f, 30f)] private float windWaveTileMeters = 9.1f;
    [SerializeField, Range(0.5f, 6f)] private float rippleTileMeters = 2.2f;
    [Tooltip("Velocidad de las olas más largas, en m/s; las cortas van más lento, en proporción a √λ como en aguas profundas.")]
    [SerializeField, Range(0f, 4f)] private float waveDriftMetersPerSecond = 1.2f;
    [Tooltip("Luz que sale del agua misma; de noche es casi nula.")]
    [SerializeField] private Color oceanWaterColor = new Color(0.02f, 0.035f, 0.05f, 1f);
    [Tooltip("Cuántas de las estrellas más brillantes sobre el horizonte se reflejan en el agua.")]
    [SerializeField, Range(0, MaxGlintStars)] private int glintStarCount = MaxGlintStars;
    [Tooltip("1 = brillo físico del reflejo, calibrado igual que la Vía Láctea.")]
    [SerializeField, Range(0f, 4f)] private float glintStrength = 1f;

    [Header("Luz junto al jugador")]
    [Tooltip("Luz puntual o de foco que ilumina el mar. Vacía: se usa la más cercana al jugador (hasta 15 m) o, si no hay, el farol integrado.")]
    [SerializeField] private Light playerLight;
    [Tooltip("Farol de la lancha cuando no hay una luz de la escena cerca del jugador.")]
    [SerializeField] private bool lanternEnabled = true;
    [Tooltip("Posición del farol respecto a los ojos, en metros: a un lado, a la altura de la rodilla y a 1.8 m del agua.")]
    [SerializeField] private Vector3 lanternOffsetMeters = new Vector3(0.45f, -1.2f, 0.35f);
    [Tooltip("Dibuja la llama del farol integrado, para que se vea de dónde sale la luz.")]
    [SerializeField] private bool showLanternGlow = true;
    [Tooltip("Luz de farol LED cálido, unos 3800 K. Más rojiza casi no aclara el agua, que devuelve sobre todo azul verdoso.")]
    [SerializeField] private Color lanternColor = new Color(1f, 0.85f, 0.65f, 1f);
    [SerializeField, Range(0f, 5f)] private float lanternIntensity = 1f;
    [SerializeField, Range(1f, 40f)] private float lanternRangeMeters = 15f;
    [Tooltip("Fracción de la luz que el agua devuelve desde adentro; el mar la tiñe de azul verdoso.")]
    [SerializeField] private Color waterBodyReflectance = new Color(0.015f, 0.04f, 0.05f, 1f);

    [Header("Pantalla")]
    [Tooltip("Valor lineal en pantalla del brillo natural del cielo en el cenit.")]
    [SerializeField, Min(0f)] private float skyExposure = 0.003f;
    [Tooltip("Solo en el visor: aclara el fondo (resplandor del aire, Vía Láctea y mar), no las estrellas. La pantalla LCD del Quest aplasta los tonos casi negros (el cenit queda en ≈9/255 y el horizonte en ≈20/255), y sin esto la atmósfera que se ve en el monitor desaparece.")]
    [SerializeField, Range(1f, 4f)] private float headsetBackgroundGain = 2f;
    [Tooltip("Solo en el visor: punto negro del fondo, como fracción del resplandor del aire en el cenit. Con el aclarado de arriba solo, el cielo era un velo gris (~30/255) y la Vía Láctea apenas sobresalía; restando 0.6 del cenit el cielo queda casi negro y la Vía Láctea y el resplandor del horizonte ganan contraste. 0 lo apaga.")]
    [SerializeField, Range(0f, 0.95f)] private float headsetBlackPoint = 0.6f;
    [Tooltip("En el visor la Vía Láctea se lee de un mipmap más grueso (1 = la mitad de resolución). 0: con el grano de Gaia suavizado y el polo corregido, el mapa de 8k se ve limpio a todo detalle, y el usuario pidió más resolución; el panel de rendimiento compara +1.")]
    [SerializeField, Range(0f, 3f)] private float headsetMilkyWayLodBias = 0f;
    [SerializeField, Min(1f)] private float sphereRadiusScale = 1.05f;

    private readonly List<StellarVaultRenderer.StarInfo> glintStars = new List<StellarVaultRenderer.StarInfo>(MaxGlintStars);
    private readonly Vector4[] glintDirections = new Vector4[MaxGlintStars];
    private readonly Vector4[] glintColors = new Vector4[MaxGlintStars];
    private Mesh sphereMesh;
    private Material runtimeMaterial;
    private Texture2D milkyWayTexture;
    private bool loadFailureLogged;
    private float nextGlintRefreshTime;
    private int activeGlintCount;
    private Light nearbySceneLight;
    private float nextSceneLightSearchTime;
    private Mesh glowQuad;
    private Material glowMaterial;
    private bool drawLanternGlow;
    private Vector3 lanternGlowPosition;

    public bool MilkyWayEnabled => milkyWayEnabled;

    /// <summary>Headset only: how much the background is lifted (VrPerformanceHud compares values on the device).</summary>
    public float HeadsetBackgroundGain
    {
        get => headsetBackgroundGain;
        set => headsetBackgroundGain = Mathf.Clamp(value, 1f, 4f);
    }

    /// <summary>Headset only: the background's black point, as a fraction of the zenith airglow.</summary>
    public float HeadsetBlackPoint
    {
        get => headsetBlackPoint;
        set => headsetBlackPoint = Mathf.Clamp(value, 0f, 0.95f);
    }

    /// <summary>
    /// The Milky Way's colour, 0 (grey, as the naked eye sees it at night) to 1 (the map's own
    /// colours). VrPerformanceHud compares 0 in the headset, where the map's warm tint at its
    /// low brightness read as brown.
    /// </summary>
    public float MilkyWaySaturation
    {
        get => milkyWaySaturation;
        set => milkyWaySaturation = Mathf.Clamp01(value);
    }

    /// <summary>Headset only: how many mip levels coarser the Milky Way is read.</summary>
    public float HeadsetMilkyWayLodBias
    {
        get => headsetMilkyWayLodBias;
        set => headsetMilkyWayLodBias = Mathf.Clamp(value, 0f, 3f);
    }
    public bool AtmosphereEnabled => atmosphereEnabled;
    public SkyGroundStyle GroundStyle => groundStyle;

    public void SetGroundStyle(SkyGroundStyle value)
    {
        groundStyle = value;
    }

    /// <summary>True while the stars are seen from the ground, through air, with a horizon.</summary>
    public bool AtmosphereActive => atmosphereEnabled && vaultRenderer != null && vaultRenderer.HorizonClippingEnabled;

    public void SetMilkyWayEnabled(bool value)
    {
        milkyWayEnabled = value;
    }

    public void SetAtmosphereEnabled(bool value)
    {
        atmosphereEnabled = value;
        PublishAtmosphereGlobals();
    }

    private void OnEnable()
    {
        EnsureReferences();
    }

    private void OnDisable()
    {
        Shader.SetGlobalFloat(AtmosphereEnabledId, 0f);
    }

    private void OnDestroy()
    {
        DestroyRuntimeObject(runtimeMaterial);
        DestroyRuntimeObject(sphereMesh);
        DestroyRuntimeObject(glowMaterial);
        DestroyRuntimeObject(glowQuad);
        runtimeMaterial = null;
        sphereMesh = null;
        glowMaterial = null;
        glowQuad = null;
    }

    private void OnValidate()
    {
        sphereRadiusScale = Mathf.Max(1f, sphereRadiusScale);
        skyExposure = Mathf.Max(0f, skyExposure);
        windWaveTileMeters = Mathf.Min(windWaveTileMeters, swellTileMeters);
        rippleTileMeters = Mathf.Min(rippleTileMeters, windWaveTileMeters);
        glintStarCount = Mathf.Clamp(glintStarCount, 0, MaxGlintStars);
    }

    private void LateUpdate()
    {
        EnsureReferences();
        PublishAtmosphereGlobals();
        if (vaultRenderer == null || !vaultRenderer.isActiveAndEnabled || !EnsureRuntimeAssets())
        {
            return;
        }

        UpdateMaterialProperties();
        Vector3 center = vaultRenderer.SkyCenterWorldPosition;
        float radius = vaultRenderer.VaultRadius * sphereRadiusScale;
        Graphics.DrawMesh(
            sphereMesh,
            Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * radius),
            runtimeMaterial,
            vaultRenderer.gameObject.layer,
            null,
            0,
            null,
            ShadowCastingMode.Off,
            false
        );

        if (drawLanternGlow && groundStyle == SkyGroundStyle.Oceano && EnsureGlowAssets())
        {
            Graphics.DrawMesh(glowQuad, Matrix4x4.Translate(lanternGlowPosition), glowMaterial, vaultRenderer.gameObject.layer,
                null, 0, null, ShadowCastingMode.Off, false);
        }
    }

    private bool EnsureGlowAssets()
    {
        if (glowQuad == null)
        {
            glowQuad = new Mesh
            {
                name = "Lantern Glow Quad",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[] { Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero },
                uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
                triangles = new[] { 0, 2, 1, 2, 3, 1 },
                // The shader expands the quad around its origin; bounds only need to cover the glow.
                bounds = new Bounds(Vector3.zero, Vector3.one)
            };
        }

        if (glowMaterial == null)
        {
            Shader shader = Resources.Load<Shader>(LanternGlowShaderResourcePath);
            if (shader == null)
            {
                return false;
            }

            glowMaterial = new Material(shader)
            {
                name = "Runtime Lantern Glow Material",
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        Color color = lanternColor.linear * (6f * lanternIntensity);
        glowMaterial.SetColor(GlowColorId, color);
        return true;
    }

    private void PublishAtmosphereGlobals()
    {
        bool active = AtmosphereActive;
        Shader.SetGlobalFloat(AtmosphereEnabledId, active ? 1f : 0f);
        Vector3 extinction = AtmosphericOptics.ExtinctionCoefficientsRgb(ObserverElevationMeters) * extinctionScale;
        Shader.SetGlobalVector(ExtinctionRgbId, new Vector4(extinction.x, extinction.y, extinction.z, 0f));
    }

    private void UpdateMaterialProperties()
    {
        // Airglow brighter than the natural 21.9 mag/arcsec² (moonlight, light pollution) raises
        // the background in the same zenith units the Milky Way is converted to.
        float airglowStrength = Mathf.Pow(10f, 0.4f * (AtmosphericOptics.NaturalZenithSkyBrightness - zenithSkyBrightness));
        float milkyWayToSkyUnits = 1f / (SvsPixelValuePerZeroMagnitudeStarPerArcsec2
                                         * Mathf.Pow(10f, -0.4f * AtmosphericOptics.NaturalZenithSkyBrightness));

        runtimeMaterial.SetTexture(MilkyWayTexId, milkyWayTexture);
        runtimeMaterial.SetFloat(MilkyWayKneeId, MilkyWayKnee);
        runtimeMaterial.SetFloat(MilkyWayDecodeScaleId, Asinh(MilkyWayMaximum / MilkyWayKnee));
        runtimeMaterial.SetFloat(MilkyWayToSkyUnitsId, milkyWayToSkyUnits);
        runtimeMaterial.SetFloat(MilkyWayStrengthId, milkyWayEnabled && milkyWayTexture != null ? milkyWayStrength : 0f);
        runtimeMaterial.SetFloat(MilkyWaySaturationId, milkyWaySaturation);
        runtimeMaterial.SetFloat(MilkyWayLodBiasId, VrRuntime.IsActive ? headsetMilkyWayLodBias : 0f);
        runtimeMaterial.SetFloat(AirglowStrengthId, airglowStrength);
        runtimeMaterial.SetColor(AirglowColorId, airglowColor);
        runtimeMaterial.SetFloat(ScatteredSkyFactorId, scatteredSkyFactor);
        runtimeMaterial.SetFloat(GroundAlbedoId, groundAlbedo);
        runtimeMaterial.SetColor(GroundColorId, groundColor);
        runtimeMaterial.SetFloat(SkyExposureId, skyExposure * (VrRuntime.IsActive ? headsetBackgroundGain : 1f));
        runtimeMaterial.SetFloat(HeadsetBlackPointId, VrRuntime.IsActive ? headsetBlackPoint : 0f);
        runtimeMaterial.SetVector(SkyCenterId, vaultRenderer.SkyCenterWorldPosition);
        runtimeMaterial.SetFloat(HorizonEnabledId, vaultRenderer.HorizonClippingEnabled ? 1f : 0f);
        runtimeMaterial.SetFloat(HorizonSinId, Mathf.Sin(vaultRenderer.HorizonAltitudeDegrees * Mathf.Deg2Rad));

        // RaDecToWorld is a rotation, so its inverse is its transpose: the rows of the inverse
        // are the columns of the forward matrix.
        Matrix4x4 raDecToWorld = vaultRenderer.RaDecToWorld;
        runtimeMaterial.SetVector(WorldToRaDecRow0Id, raDecToWorld.GetColumn(0));
        runtimeMaterial.SetVector(WorldToRaDecRow1Id, raDecToWorld.GetColumn(1));
        runtimeMaterial.SetVector(WorldToRaDecRow2Id, raDecToWorld.GetColumn(2));

        bool ocean = groundStyle == SkyGroundStyle.Oceano;
        if (ocean)
        {
            runtimeMaterial.EnableKeyword(OceanKeyword);
            UpdateOceanProperties();
        }
        else
        {
            runtimeMaterial.DisableKeyword(OceanKeyword);
        }
    }

    private void UpdateOceanProperties()
    {
        if (waveTexture == null)
        {
            waveTexture = CreateWaveTexture();
        }

        float meanSquareSlope = SeaSurfaceOptics.MeanSquareSlope(windSpeedMetersPerSecond);
        float layerVariance = meanSquareSlope * ResolvedSlopeVarianceFraction / 3f;
        float slopeScale = WaveSlopeEncodingRange * Mathf.Sqrt(layerVariance);
        float windRadians = windDirectionDegrees * Mathf.Deg2Rad;
        // Unity world: +x east, +z north; the wind direction is measured from north to east.
        Vector2 windDirection = new Vector2(Mathf.Sin(windRadians), Mathf.Cos(windRadians));
        float windWaveRotation = WindWaveRotationDegrees * Mathf.Deg2Rad;
        float rippleRotation = RippleRotationDegrees * Mathf.Deg2Rad;

        runtimeMaterial.SetTexture(OceanWaveTexId, waveTexture);
        runtimeMaterial.SetFloat(OceanWaveTexSizeId, WaveTextureSize);
        runtimeMaterial.SetFloat(OceanEyeHeightId, eyeHeightMeters);
        runtimeMaterial.SetVector(OceanLayer0Id, LayerParameters(swellTileMeters, windDirection, 0f, slopeScale));
        runtimeMaterial.SetVector(OceanLayer1Id, LayerParameters(windWaveTileMeters, windDirection, windWaveRotation, slopeScale));
        runtimeMaterial.SetVector(OceanLayer2Id, LayerParameters(rippleTileMeters, windDirection, rippleRotation, slopeScale));
        runtimeMaterial.SetVector(OceanLayerRotationsId, new Vector4(
            Mathf.Cos(windWaveRotation), Mathf.Sin(windWaveRotation), Mathf.Cos(rippleRotation), Mathf.Sin(rippleRotation)));
        runtimeMaterial.SetFloat(OceanLayerVarianceId, layerVariance);
        runtimeMaterial.SetFloat(OceanUnresolvedSlopeId, Mathf.Sqrt(meanSquareSlope * (1f - ResolvedSlopeVarianceFraction)));
        runtimeMaterial.SetColor(OceanWaterColorId, oceanWaterColor);
        Vector3 horizontal = AtmosphericOptics.HorizontalExtinctionPerKilometerRgb(ObserverElevationMeters) * extinctionScale;
        runtimeMaterial.SetVector(OceanHorizontalExtinctionId, new Vector4(horizontal.x, horizontal.y, horizontal.z, 0f));

        if (Time.unscaledTime >= nextGlintRefreshTime || !Application.isPlaying)
        {
            nextGlintRefreshTime = Time.unscaledTime + GlintRefreshSeconds;
            RefreshGlintStars();
        }

        runtimeMaterial.SetVectorArray(OceanStarDirectionsId, glintDirections);
        runtimeMaterial.SetVectorArray(OceanStarColorsId, glintColors);
        runtimeMaterial.SetFloat(OceanStarCountId, activeGlintCount);
        UpdateLantern();
    }

    /// <summary>
    /// The sea is computed in the sky shader, so URP's lights never reach it. The light next to
    /// the player is passed in by hand instead: the assigned light, else the nearest point or
    /// spot light of the scene, else the built-in lantern that travels with the player.
    /// </summary>
    private void UpdateLantern()
    {
        Light sceneLight = ResolveSceneLight();
        drawLanternGlow = false;
        Vector3 skyCenter = vaultRenderer.SkyCenterWorldPosition;
        float waterLevel = skyCenter.y - eyeHeightMeters;
        Vector3 position;
        Vector3 intensity;
        float range;
        Vector4 spot = new Vector4(0f, -1f, 0f, -2f);
        float spotInner = -1f;

        if (sceneLight != null)
        {
            position = sceneLight.transform.position;
            Color color = sceneLight.color.linear;
            if (sceneLight.useColorTemperature)
            {
                color *= Mathf.CorrelatedColorTemperatureToRGB(sceneLight.colorTemperature);
            }

            intensity = new Vector3(color.r, color.g, color.b) * (sceneLight.intensity * UnityLightIntensityToSkyUnits);
            range = sceneLight.range;
            if (sceneLight.type == LightType.Spot)
            {
                Vector3 forward = sceneLight.transform.forward;
                spot = new Vector4(forward.x, forward.y, forward.z, Mathf.Cos(sceneLight.spotAngle * 0.5f * Mathf.Deg2Rad));
                spotInner = Mathf.Cos(sceneLight.innerSpotAngle * 0.5f * Mathf.Deg2Rad);
            }
        }
        else if (lanternEnabled && lanternIntensity > 0f)
        {
            position = skyCenter + lanternOffsetMeters;
            position.y = Mathf.Max(position.y, waterLevel + LanternMinimumHeightMeters);
            drawLanternGlow = showLanternGlow;
            lanternGlowPosition = position;
            Color color = lanternColor.linear;
            intensity = new Vector3(color.r, color.g, color.b) * (lanternIntensity * LanternIntensityToSkyUnits);
            range = lanternRangeMeters;
        }
        else
        {
            runtimeMaterial.SetVector(OceanLanternPositionId, Vector4.zero);
            return;
        }

        runtimeMaterial.SetVector(OceanLanternPositionId, new Vector4(position.x, position.y, position.z, 1f));
        runtimeMaterial.SetVector(OceanLanternColorId, new Vector4(intensity.x, intensity.y, intensity.z, Mathf.Max(range, 0.1f)));
        runtimeMaterial.SetVector(OceanLanternSpotId, spot);
        runtimeMaterial.SetFloat(OceanLanternSpotInnerId, spotInner);
        runtimeMaterial.SetColor(OceanLanternScatterId, waterBodyReflectance);
    }

    private Light ResolveSceneLight()
    {
        if (playerLight != null)
        {
            return playerLight.isActiveAndEnabled ? playerLight : null;
        }

        if (Time.unscaledTime >= nextSceneLightSearchTime || !Application.isPlaying)
        {
            nextSceneLightSearchTime = Time.unscaledTime + SceneLightSearchSeconds;
            nearbySceneLight = null;
            Vector3 skyCenter = vaultRenderer.SkyCenterWorldPosition;
            float bestDistance = SceneLightSearchRadiusMeters;
            foreach (Light candidate in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (!candidate.isActiveAndEnabled || candidate.type != LightType.Point && candidate.type != LightType.Spot)
                {
                    continue;
                }

                float distance = Vector3.Distance(candidate.transform.position, skyCenter);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    nearbySceneLight = candidate;
                }
            }
        }

        return nearbySceneLight != null && nearbySceneLight.isActiveAndEnabled ? nearbySceneLight : null;
    }

    /// <summary>
    /// (1/tile, drift in tiles per second in the layer's rotated frame, slope scale). The wave
    /// pattern drifts with the wind; shorter layers move slower, as √λ in deep water.
    /// </summary>
    private Vector4 LayerParameters(float tileMeters, Vector2 windDirection, float rotationRadians, float slopeScale)
    {
        float speed = waveDriftMetersPerSecond * Mathf.Sqrt(tileMeters / swellTileMeters);
        float cos = Mathf.Cos(rotationRadians);
        float sin = Mathf.Sin(rotationRadians);
        Vector2 drift = new Vector2(cos * windDirection.x - sin * windDirection.y, sin * windDirection.x + cos * windDirection.y) * speed;
        return new Vector4(1f / tileMeters, drift.x / tileMeters, drift.y / tileMeters, slopeScale);
    }

    /// <summary>
    /// The sky turns slowly, so the brightest stars above the horizon are picked four times a
    /// second. Each carries its B-V colour, its flux and the light lost on its way down through
    /// the air, so the shader only adds the reflection geometry.
    /// </summary>
    private void RefreshGlintStars()
    {
        activeGlintCount = 0;
        if (glintStarCount <= 0 || !vaultRenderer.IsCatalogReady)
        {
            return;
        }

        vaultRenderer.GetBrightestStarsAboveHorizon(glintStarCount, glintStars);
        Vector3 extinction = AtmosphericOptics.ExtinctionCoefficientsRgb(ObserverElevationMeters) * extinctionScale;
        bool atmosphere = AtmosphereActive;
        foreach (StellarVaultRenderer.StarInfo star in glintStars)
        {
            Vector3 direction = star.Direction.normalized;
            float airMass = atmosphere ? AtmosphericOptics.RelativeAirMass(Mathf.Asin(Mathf.Clamp01(direction.y)) * Mathf.Rad2Deg) : 0f;
            Color chroma = StarDetailAppearanceFactory.ColorFromColorIndex(star.ColorIndex);
            float luminance = 0.2126f * chroma.r + 0.7152f * chroma.g + 0.0722f * chroma.b;
            float flux = Mathf.Pow(10f, -0.4f * star.Magnitude) * ZeroMagnitudeFluxToSkyUnitsPerSteradian * glintStrength
                         / Mathf.Max(luminance, 1e-4f);
            glintDirections[activeGlintCount] = new Vector4(direction.x, direction.y, direction.z, 0f);
            glintColors[activeGlintCount] = new Vector4(
                chroma.r * flux * Mathf.Pow(10f, -0.4f * extinction.x * airMass),
                chroma.g * flux * Mathf.Pow(10f, -0.4f * extinction.y * airMass),
                chroma.b * flux * Mathf.Pow(10f, -0.4f * extinction.z * airMass),
                0f);
            activeGlintCount++;
        }
    }

    private double ObserverElevationMeters => localSkyController != null && localSkyController.HasActiveLocation
        ? localSkyController.ActiveLocation.ElevationMeters
        : 0d;

    /// <summary>
    /// Tileable slope field (RG = ∂h/∂x, ∂h/∂z) built once at start-up: 256² texels, mip-mapped,
    /// about 128 KB. The mips average slopes, so distant water flattens exactly as filtering
    /// demands while the shader moves the lost variance into the microfacet roughness.
    /// </summary>
    private static Texture2D CreateWaveTexture()
    {
        int count = WaveTextureSize * WaveTextureSize;
        float[] slopeX = new float[count];
        float[] slopeZ = new float[count];
        SeaSurfaceOptics.GenerateSlopeField(WaveTextureSize, WaveComponentCount, 2026, 0f, 35f, slopeX, slopeZ);

        byte[] pixels = new byte[count * 2];
        for (int index = 0; index < count; index++)
        {
            pixels[index * 2] = EncodeSlope(slopeX[index]);
            pixels[index * 2 + 1] = EncodeSlope(slopeZ[index]);
        }

        Texture2D texture = new Texture2D(WaveTextureSize, WaveTextureSize, TextureFormat.RG16, true, true)
        {
            name = "Ocean Wave Slopes",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4,
            hideFlags = HideFlags.HideAndDontSave
        };
        texture.SetPixelData(pixels, 0);
        texture.Apply(true, true);
        return texture;
    }

    private static byte EncodeSlope(float slopeInRmsUnits)
    {
        float encoded = 0.5f + 0.5f * Mathf.Clamp(slopeInRmsUnits / WaveSlopeEncodingRange, -1f, 1f);
        return (byte)Mathf.RoundToInt(encoded * 255f);
    }

    private bool EnsureRuntimeAssets()
    {
        if (sphereMesh == null)
        {
            sphereMesh = CreateSphereMesh(64, 32);
        }

        if (milkyWayTexture == null)
        {
            milkyWayTexture = Resources.Load<Texture2D>(MilkyWayResourcePath);
        }

        if (runtimeMaterial != null)
        {
            return true;
        }

        Shader shader = Resources.Load<Shader>(ShaderResourcePath);
        if (shader == null)
        {
            shader = Shader.Find("Observatorio/SkyBackgroundURP");
        }

        if (shader == null)
        {
            if (!loadFailureLogged)
            {
                Debug.LogError("No se encontró el shader Observatorio/SkyBackgroundURP para el fondo del cielo.", this);
                loadFailureLogged = true;
            }

            return false;
        }

        runtimeMaterial = new Material(shader)
        {
            name = "Runtime Sky Background Material",
            hideFlags = HideFlags.HideAndDontSave
        };
        return true;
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

        if (localSkyController == null)
        {
            localSkyController = GetComponent<LocalSkyController>();
        }
    }

    /// <summary>Unit UV sphere; the shader works per pixel, so its tessellation never shows.</summary>
    private static Mesh CreateSphereMesh(int longitudeSegments, int latitudeSegments)
    {
        Vector3[] vertices = new Vector3[(longitudeSegments + 1) * (latitudeSegments + 1)];
        int[] triangles = new int[longitudeSegments * latitudeSegments * 6];
        int vertexIndex = 0;
        for (int lat = 0; lat <= latitudeSegments; lat++)
        {
            float polar = Mathf.PI * lat / latitudeSegments;
            for (int lon = 0; lon <= longitudeSegments; lon++)
            {
                float azimuth = 2f * Mathf.PI * lon / longitudeSegments;
                vertices[vertexIndex++] = new Vector3(
                    Mathf.Sin(polar) * Mathf.Cos(azimuth),
                    Mathf.Cos(polar),
                    Mathf.Sin(polar) * Mathf.Sin(azimuth)
                );
            }
        }

        int triangleIndex = 0;
        for (int lat = 0; lat < latitudeSegments; lat++)
        {
            for (int lon = 0; lon < longitudeSegments; lon++)
            {
                int current = lat * (longitudeSegments + 1) + lon;
                int below = current + longitudeSegments + 1;
                triangles[triangleIndex++] = current;
                triangles[triangleIndex++] = current + 1;
                triangles[triangleIndex++] = below;
                triangles[triangleIndex++] = current + 1;
                triangles[triangleIndex++] = below + 1;
                triangles[triangleIndex++] = below;
            }
        }

        Mesh mesh = new Mesh
        {
            name = "Sky Background Sphere",
            hideFlags = HideFlags.HideAndDontSave
        };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        mesh.UploadMeshData(true);
        return mesh;
    }

    private static float Asinh(float value)
    {
        return Mathf.Log(value + Mathf.Sqrt(value * value + 1f));
    }

    private static void DestroyRuntimeObject(Object target)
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
}
