using CosineKitty;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.Rendering;
using AstronomyEngine = CosineKitty.Astronomy;

/// <summary>
/// Renders the real topocentric position of the Sun as a small procedural sphere on the celestial
/// vault. HYG's sentinel Sun record is excluded while the local frame is active, so this component
/// supplies the physical body instead of drawing it as an ordinary distant-star billboard.
/// </summary>
[DisallowMultipleComponent]
public sealed class SolarBodyRenderer : MonoBehaviour
{
    private const string DetailShaderResourcePath = "Shaders/StarDetailURP";
    private const string CoronaShaderResourcePath = "Shaders/StarCoronaURP";

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int CellColorId = Shader.PropertyToID("_CellColor");
    private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
    private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
    private static readonly int GranulationScaleId = Shader.PropertyToID("_GranulationScale");
    private static readonly int GranulationSpeedId = Shader.PropertyToID("_GranulationSpeed");
    private static readonly int SurfaceMotionId = Shader.PropertyToID("_SurfaceMotion");
    private static readonly int SolarStyleId = Shader.PropertyToID("_SolarStyle");
    private static readonly int ActivityId = Shader.PropertyToID("_Activity");
    private static readonly int ConvectionContrastId = Shader.PropertyToID("_ConvectionContrast");
    private static readonly int SpotStrengthId = Shader.PropertyToID("_SpotStrength");
    private static readonly int FaculaStrengthId = Shader.PropertyToID("_FaculaStrength");
    private static readonly int LimbDarkeningId = Shader.PropertyToID("_LimbDarkening");
    private static readonly int ChromosphereStrengthId = Shader.PropertyToID("_ChromosphereStrength");
    private static readonly int TimeSeedId = Shader.PropertyToID("_TimeSeed");
    private static readonly int CoronaColorId = Shader.PropertyToID("_CoronaColor");
    private static readonly int CoronaIntensityId = Shader.PropertyToID("_CoronaIntensity");
    private static readonly int EruptionStrengthId = Shader.PropertyToID("_EruptionStrength");
    private static readonly int EruptionSpeedId = Shader.PropertyToID("_EruptionSpeed");

    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private LocalSkyController localSkyController;

    [Header("Presentación solar")]
    [Tooltip("El disco real mide aproximadamente 0.53°. TEST usa una escala didáctica para que la superficie y la corona sean legibles en VR; usa 0.53 para fidelidad angular.")]
    [SerializeField, Range(0.5f, 4f)] private float visualAngularDiameterDegrees = 2.4f;
    [SerializeField] private bool hideBelowHorizon = true;
    [SerializeField, Min(0.02f)] private float refreshIntervalSeconds = 0.15f;

    private GameObject solarSphereObject;
    private GameObject coronaSphereObject;
    private Material solarMaterial;
    private Material coronaMaterial;
    private StellarVaultRenderer.StarInfo solarStar;
    private float nextRefreshTime;
    private bool hasSolarStar;
    private bool missingShaderLogged;

    public bool IsSunVisible => hasSolarStar && solarSphereObject != null && solarSphereObject.activeInHierarchy;

    private void Awake()
    {
        EnsureReferences();
        EnsureSolarObjects();
    }

    private void OnEnable()
    {
        EnsureReferences();
        EnsureSolarObjects();
        nextRefreshTime = 0f;
    }

    private void OnDisable()
    {
        hasSolarStar = false;
        SetSolarVisible(false);
    }

    private void OnDestroy()
    {
        if (coronaSphereObject != null)
        {
            Destroy(coronaSphereObject);
        }

        if (solarSphereObject != null)
        {
            Destroy(solarSphereObject);
        }

        if (solarMaterial != null)
        {
            Destroy(solarMaterial);
        }

        if (coronaMaterial != null)
        {
            Destroy(coronaMaterial);
        }
    }

    private void OnValidate()
    {
        visualAngularDiameterDegrees = Mathf.Clamp(visualAngularDiameterDegrees, 0.5f, 4f);
        refreshIntervalSeconds = Mathf.Max(0.02f, refreshIntervalSeconds);
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        if (Time.unscaledTime < nextRefreshTime)
        {
            return;
        }

        nextRefreshTime = Time.unscaledTime + refreshIntervalSeconds;
        UpdateSolarPosition();
    }

    private void LateUpdate()
    {
        if (Application.isPlaying)
        {
            // StellarVaultRenderer refreshes its camera-centred material state in LateUpdate.
            // Following it here keeps the cached solar direction on the same dome even while
            // the XR head pose moves between ephemeris refreshes.
            FollowSkyCenterAnchor();
        }
    }

    /// <summary>
    /// Resolves Sol with the same angular selection rule used by catalogue stars. The detail
    /// controller calls this before querying HYG so clicking the visible solar body opens zoom.
    /// </summary>
    public bool TryFindSunInView(
        Vector3 viewOrigin,
        Vector3 viewForward,
        float maxAngleDegrees,
        out StellarVaultRenderer.StarInfo starInfo)
    {
        starInfo = default;
        if (!IsSunVisible || viewForward.sqrMagnitude <= 0.0001f)
        {
            return false;
        }

        Vector3 toSun = solarStar.WorldPosition - viewOrigin;
        if (toSun.sqrMagnitude <= 0.0001f)
        {
            return false;
        }

        // A didactic solar disk can intentionally be larger than the catalogue's ordinary
        // point-star click cone.  Its visible radius must remain clickable across the disk.
        float clampedAngle = Mathf.Clamp(maxAngleDegrees, 0.1f, 10f);
        float selectionRadius = Mathf.Max(clampedAngle, visualAngularDiameterDegrees * 0.5f);
        float minimumDot = Mathf.Cos(selectionRadius * Mathf.Deg2Rad);
        if (Vector3.Dot(viewForward.normalized, toSun.normalized) < minimumDot)
        {
            return false;
        }

        starInfo = solarStar;
        return true;
    }

    private void UpdateSolarPosition()
    {
        EnsureReferences();
        if (!EnsureSolarObjects()
            || localSkyController == null
            || vaultRenderer == null
            || !localSkyController.TryGetCurrentSkyFrame(out SkyFrame skyFrame))
        {
            hasSolarStar = false;
            SetSolarVisible(false);
            return;
        }

        try
        {
            ObservationContext context = skyFrame.Context;
            AstroTime time = new AstroTime(context.UtcTime);
            Observer observer = new Observer(
                context.Location.LatitudeDegrees,
                context.Location.LongitudeDegrees,
                context.Location.ElevationMeters
            );
            Equatorial equatorial = AstronomyEngine.Equator(
                Body.Sun,
                time,
                observer,
                EquatorEpoch.J2000,
                Aberration.Corrected
            );

            // StellarVaultRenderer's J2000 convention is Unity (x=EQJ.y, y=EQJ.z, z=EQJ.x).
            Vector3 equatorialDirection = new Vector3(
                (float)equatorial.vec.y,
                (float)equatorial.vec.z,
                (float)equatorial.vec.x
            ).normalized;
            Vector3 worldDirection = skyFrame.TransformEquatorialJ2000Direction(equatorialDirection);
            float horizonY = vaultRenderer.HorizonClipRelativeHeight / Mathf.Max(vaultRenderer.VaultRadius, 0.001f);
            bool isAboveHorizon = !hideBelowHorizon
                || !vaultRenderer.HorizonClippingEnabled
                || worldDirection.y >= horizonY;
            Vector3 worldPosition = vaultRenderer.SkyCenterWorldPosition + worldDirection * vaultRenderer.VaultRadius;

            float visualDiameter = 2f * vaultRenderer.VaultRadius
                * Mathf.Tan(visualAngularDiameterDegrees * 0.5f * Mathf.Deg2Rad);
            solarSphereObject.transform.position = worldPosition;
            solarSphereObject.transform.localScale = Vector3.one * visualDiameter;
            SetSolarVisible(isAboveHorizon);

            solarStar = new StellarVaultRenderer.StarInfo
            {
                HipId = -1,
                DisplayName = "Sol",
                HasProperName = true,
                EquatorialJ2000Direction = equatorialDirection,
                Direction = worldDirection,
                WorldPosition = worldPosition,
                IsAboveHorizon = isAboveHorizon,
                Magnitude = -26.74f,
                ColorIndex = 0.656f,
                DistanceParsecs = 0f,
                Luminosity = 1f,
                SpectralType = "G2V",
                Constellation = "Sistema Solar",
                TwinkleSeed = 0.23f
            };
            hasSolarStar = isAboveHorizon;
        }
        catch (System.Exception exception)
        {
            hasSolarStar = false;
            SetSolarVisible(false);
            Debug.LogWarning($"No se pudo calcular la posición solar: {exception.Message}", this);
        }
    }

    private void EnsureReferences()
    {
        if (vaultRenderer == null)
        {
            vaultRenderer = FindFirstObjectByType<StellarVaultRenderer>();
        }

        if (localSkyController == null)
        {
            localSkyController = FindFirstObjectByType<LocalSkyController>();
        }
    }

    private bool EnsureSolarObjects()
    {
        if (solarSphereObject != null && solarMaterial != null && coronaSphereObject != null && coronaMaterial != null)
        {
            return true;
        }

        Shader detailShader = Resources.Load<Shader>(DetailShaderResourcePath);
        if (detailShader == null)
        {
            detailShader = Shader.Find("Observatorio/StarDetailURP");
        }

        Shader coronaShader = Resources.Load<Shader>(CoronaShaderResourcePath);
        if (coronaShader == null)
        {
            coronaShader = Shader.Find("Observatorio/StarCoronaURP");
        }

        if (detailShader == null || coronaShader == null)
        {
            if (!missingShaderLogged)
            {
                Debug.LogError("No se encontraron los shaders solares URP para representar el Sol.", this);
                missingShaderLogged = true;
            }

            return false;
        }

        solarMaterial = new Material(detailShader)
        {
            name = "Runtime Solar Surface Material",
            hideFlags = HideFlags.HideAndDontSave
        };
        ConfigureSolarMaterial(solarMaterial);

        coronaMaterial = new Material(coronaShader)
        {
            name = "Runtime Solar Corona Material",
            hideFlags = HideFlags.HideAndDontSave
        };
        ConfigureCoronaMaterial(coronaMaterial);

        solarSphereObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        solarSphereObject.name = "Sol (cuerpo solar)";
        solarSphereObject.hideFlags = HideFlags.HideAndDontSave;
        RemoveCollider(solarSphereObject);

        MeshRenderer solarRenderer = solarSphereObject.GetComponent<MeshRenderer>();
        ConfigureRenderer(solarRenderer, solarMaterial);

        coronaSphereObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        coronaSphereObject.name = "Corona solar";
        coronaSphereObject.hideFlags = HideFlags.HideAndDontSave;
        coronaSphereObject.transform.SetParent(solarSphereObject.transform, false);
        coronaSphereObject.transform.localPosition = Vector3.zero;
        coronaSphereObject.transform.localRotation = Quaternion.identity;
        coronaSphereObject.transform.localScale = Vector3.one * 1.22f;
        RemoveCollider(coronaSphereObject);

        MeshRenderer coronaRenderer = coronaSphereObject.GetComponent<MeshRenderer>();
        ConfigureRenderer(coronaRenderer, coronaMaterial);
        SetSolarVisible(false);
        return true;
    }

    private static void ConfigureSolarMaterial(Material material)
    {
        StarDetailAppearance appearance = StarDetailAppearanceFactory.CreateSolarAppearance();
        material.SetColor(BaseColorId, appearance.PhotosphereColor);
        material.SetColor(CellColorId, appearance.CellColor);
        material.SetColor(RimColorId, appearance.RimColor);
        material.SetFloat(EmissionStrengthId, appearance.EmissionStrength);
        material.SetFloat(GranulationScaleId, appearance.GranulationScale);
        material.SetFloat(GranulationSpeedId, appearance.GranulationSpeed);
        material.SetFloat(SurfaceMotionId, 1.15f);
        material.SetFloat(SolarStyleId, 1f);
        material.SetFloat(ActivityId, appearance.Activity);
        material.SetFloat(ConvectionContrastId, appearance.ConvectionContrast);
        material.SetFloat(SpotStrengthId, appearance.SpotStrength);
        material.SetFloat(FaculaStrengthId, appearance.FaculaStrength);
        material.SetFloat(LimbDarkeningId, appearance.LimbDarkening);
        material.SetFloat(ChromosphereStrengthId, appearance.ChromosphereStrength);
        material.SetFloat(TimeSeedId, appearance.TimeSeed);
    }

    private static void ConfigureCoronaMaterial(Material material)
    {
        StarDetailAppearance appearance = StarDetailAppearanceFactory.CreateSolarAppearance();
        material.SetColor(CoronaColorId, new Color(1f, 0.58f, 0.16f, 1f));
        material.SetFloat(CoronaIntensityId, appearance.CoronaIntensity);
        material.SetFloat(ActivityId, appearance.Activity);
        material.SetFloat(EruptionStrengthId, 0.62f);
        material.SetFloat(EruptionSpeedId, 0.65f);
        material.SetFloat(TimeSeedId, appearance.TimeSeed);
    }

    private void FollowSkyCenterAnchor()
    {
        if (!hasSolarStar || solarSphereObject == null || vaultRenderer == null)
        {
            return;
        }

        Vector3 worldPosition = vaultRenderer.SkyCenterWorldPosition
            + solarStar.Direction * vaultRenderer.VaultRadius;
        solarSphereObject.transform.position = worldPosition;
        solarStar.WorldPosition = worldPosition;
    }

    private static void ConfigureRenderer(MeshRenderer renderer, Material material)
    {
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    private static void RemoveCollider(GameObject gameObject)
    {
        Collider collider = gameObject.GetComponent<Collider>();
        if (collider != null)
        {
            Destroy(collider);
        }
    }

    private void SetSolarVisible(bool visible)
    {
        if (solarSphereObject != null && solarSphereObject.activeSelf != visible)
        {
            solarSphereObject.SetActive(visible);
        }
    }
}
