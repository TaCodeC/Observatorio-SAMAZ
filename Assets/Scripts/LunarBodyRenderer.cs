using System;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The Moon on the celestial vault at its real topocentric place, phase and distance
/// (<see cref="SunMoonSky"/>, Astronomy Engine), drawn by <c>MoonURP</c> with NASA's LRO colour
/// map. Its size follows the Sun's (<see cref="SolarBodyRenderer.DidacticScale"/>): enlarged
/// alike while they are apart, so children see the maria and know the two look the same size,
/// and both at their true size when they meet, so a solar eclipse covers the Sun as it really
/// does there; a lunar eclipse comes from the Earth's real shadow, worked out in the shader. It
/// hides what is behind it (the Sun and stars by depth, the Milky Way through
/// <c>_SamazMoonDisc</c>), not the airglow in front. SolarBodyRenderer adds it at runtime.
/// </summary>
[DisallowMultipleComponent]
public sealed class LunarBodyRenderer : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/MoonURP";
    private const string TextureResourcePath = "Moon/MoonLroc2k";
    // In front of the Sun's sphere (on the vault, a couple of metres across) so it can cover it;
    // the sky is drawn at infinity anyway (SkyAtInfinity), so this only orders the depth.
    private const float DepthInsetMeters = 6f;
    // The quad reaches a little past the disc, room for its anti-aliased edge.
    private const float QuadMargin = 1.04f;

    private static readonly int MoonTexId = Shader.PropertyToID("_MoonTex");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int EarthshineId = Shader.PropertyToID("_Earthshine");
    private static readonly int SunlightDirectionId = Shader.PropertyToID("_SunlightDirection");
    private static readonly int ShadowAxisId = Shader.PropertyToID("_ShadowAxis");
    private static readonly int MoonCentreKmId = Shader.PropertyToID("_MoonCentreKm");
    private static readonly int ShadowRadiiKmId = Shader.PropertyToID("_ShadowRadiiKm");
    private static readonly int SkyCenterId = Shader.PropertyToID("_SkyCenter");
    private static readonly int HorizonClipEnabledId = Shader.PropertyToID("_HorizonClipEnabled");
    private static readonly int HorizonClipHeightId = Shader.PropertyToID("_HorizonClipHeight");
    private static readonly int MoonDiscId = Shader.PropertyToID("_SamazMoonDisc");

    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private LocalSkyController localSkyController;
    [SerializeField] private SolarBodyRenderer solarBodyRenderer;
    [Tooltip("Brillo del centro de la Luna llena (HDR, antes del mapeo de tonos).")]
    [SerializeField, Min(0f)] private float intensity = 10f;
    [Tooltip("Luz cenicienta: el lado de noche iluminado por la Tierra, que la ve llena cuando la Luna es nueva.")]
    [SerializeField, Range(0f, 0.05f)] private float earthshine = 0.006f;
    [SerializeField, Min(0.02f)] private float refreshIntervalSeconds = 0.15f;

    private GameObject moonObject;
    private Material moonMaterial;
    private Mesh quadMesh;
    private SunMoonSky sky;
    private bool hasMoon;
    private Vector3 moonDirection;
    private Vector3 moonNorth;
    private Vector3 sunDirection;
    private bool hasSky;
    private float displayRadiusDegrees;
    private float nextRefreshTime;
    private float nextLogTime;
    private int shownSkyVersion = -1;
    private bool missingAssetsLogged;

    public bool IsMoonVisible => hasMoon && moonObject != null && moonObject.activeSelf;

    /// <summary>
    /// What the Sun's zoom needs to show the Moon in front of it (StarDetailController): the
    /// directions of both from the sky's centre, their true angular radii, the Moon's north, and
    /// the Moon's material and quad, whose lighting and shadow are the sky's.
    /// </summary>
    public bool TryGetEclipseView(out Vector3 sun, out Vector3 moon, out float sunRadiusDegrees, out float moonRadiusDegrees,
        out Vector3 north, out Material material, out Mesh quad)
    {
        sun = sunDirection;
        moon = moonDirection;
        sunRadiusDegrees = sky.SunAngularRadiusDegrees;
        moonRadiusDegrees = sky.MoonAngularRadiusDegrees;
        north = moonNorth;
        material = moonMaterial;
        quad = quadMesh;
        return hasSky && moonMaterial != null && quadMesh != null;
    }

    private void Awake()
    {
        EnsureReferences();
    }

    private void OnEnable()
    {
        nextRefreshTime = 0f;
    }

    private void OnDisable()
    {
        hasMoon = false;
        SetVisible(false);
        Shader.SetGlobalVector(MoonDiscId, Vector4.zero);
    }

    private void OnDestroy()
    {
        Shader.SetGlobalVector(MoonDiscId, Vector4.zero);
        if (moonObject != null)
        {
            Destroy(moonObject);
        }

        if (moonMaterial != null)
        {
            Destroy(moonMaterial);
        }

        if (quadMesh != null)
        {
            Destroy(quadMesh);
        }
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        // A new sky frame is followed at once, in step with the stars (see SolarBodyRenderer).
        int skyVersion = localSkyController != null ? localSkyController.SkyFrameVersion : -1;
        if (Time.unscaledTime < nextRefreshTime && skyVersion == shownSkyVersion)
        {
            return;
        }

        shownSkyVersion = skyVersion;
        nextRefreshTime = Time.unscaledTime + refreshIntervalSeconds;
        UpdateMoon();
    }

    private void LateUpdate()
    {
        // The vault's centre follows the head; the Moon follows it every frame, like the Sun.
        if (Application.isPlaying)
        {
            Place();
        }
    }

    private void UpdateMoon()
    {
        EnsureReferences();
        if (!EnsureObjects()
            || localSkyController == null
            || vaultRenderer == null
            || !localSkyController.TryGetCurrentSkyFrame(out SkyFrame frame))
        {
            Hide();
            return;
        }

        try
        {
            sky = SunMoonSky.ComputeCached(frame.Context.UtcTime, frame.Context.Location);
            moonDirection = frame.TransformEquatorialJ2000Direction(sky.MoonDirection).normalized;
            sunDirection = frame.TransformEquatorialJ2000Direction(sky.SunDirection).normalized;
            hasSky = true;
            moonNorth = frame.TransformEquatorialJ2000Direction(SunMoonSky.EclipticNorth);
            float farScale = solarBodyRenderer != null ? solarBodyRenderer.DidacticScale : 4.5f;
            displayRadiusDegrees = sky.MoonAngularRadiusDegrees * SunMoonSky.DidacticScale(sky.SeparationDegrees, farScale);

            // Hidden once its top edge has set; the shader clips the part below the horizon.
            float horizonSine = vaultRenderer.HorizonClipRelativeHeight / Mathf.Max(vaultRenderer.VaultRadius, 0.001f);
            float topAltitude = Mathf.Asin(Mathf.Clamp(moonDirection.y, -1f, 1f)) + displayRadiusDegrees * Mathf.Deg2Rad;
            hasMoon = !vaultRenderer.HorizonClippingEnabled || Mathf.Sin(topAltitude) >= horizonSine;

            Vector3 centreKm = frame.TransformEquatorialJ2000Direction(sky.MoonCentreKm.normalized) * sky.MoonCentreKm.magnitude;
            moonMaterial.SetVector(SunlightDirectionId, frame.TransformEquatorialJ2000Direction(sky.SunlightOnMoon).normalized);
            moonMaterial.SetVector(ShadowAxisId, frame.TransformEquatorialJ2000Direction(sky.ShadowAxis).normalized);
            moonMaterial.SetVector(MoonCentreKmId, centreKm);
            moonMaterial.SetVector(ShadowRadiiKmId, new Vector4(sky.UmbraRadiusKm, sky.PenumbraRadiusKm, (float)SunMoonSky.MoonRadiusKm, 0f));
            moonMaterial.SetFloat(EarthshineId, earthshine * (1f - sky.IlluminatedFraction));
            moonMaterial.SetFloat(IntensityId, intensity);
            SetVisible(hasMoon);
            Place();
            if (Debug.isDebugBuild && Time.unscaledTime >= nextLogTime)
            {
                // Development builds: where the Sun and the Moon are, to check a session from its log.
                nextLogTime = Time.unscaledTime + 10f;
                Vector3 sun = frame.TransformEquatorialJ2000Direction(sky.SunDirection).normalized;
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "SKY {0:yyyy-MM-dd HH:mm}Z sol alt {1:0.0} luna alt {2:0.0} fase {3:0}% luna visible {4} radio {5:0.00}",
                    frame.Context.UtcTime, Mathf.Asin(sun.y) * Mathf.Rad2Deg, Mathf.Asin(moonDirection.y) * Mathf.Rad2Deg,
                    sky.IlluminatedFraction * 100f, hasMoon, displayRadiusDegrees));
            }
        }
        catch (Exception exception)
        {
            Hide();
            Debug.LogWarning($"No se pudo calcular la Luna: {exception.Message}", this);
        }
    }

    private void Place()
    {
        if (!hasMoon || moonObject == null || vaultRenderer == null)
        {
            Shader.SetGlobalVector(MoonDiscId, Vector4.zero);
            return;
        }

        float distance = Mathf.Max(1f, vaultRenderer.VaultRadius - DepthInsetMeters);
        Vector3 skyCenter = vaultRenderer.SkyCenterWorldPosition;
        Vector3 up = Vector3.ProjectOnPlane(moonNorth, moonDirection);
        if (up.sqrMagnitude < 1e-6f)
        {
            up = Vector3.ProjectOnPlane(Vector3.up, moonDirection);
        }

        float radiansAcross = displayRadiusDegrees * Mathf.Deg2Rad;
        float diameter = 2f * distance * Mathf.Tan(radiansAcross);
        moonObject.transform.SetPositionAndRotation(skyCenter + moonDirection * distance, Quaternion.LookRotation(moonDirection, up.normalized));
        moonObject.transform.localScale = Vector3.one * diameter;

        moonMaterial.SetVector(SkyCenterId, skyCenter);
        moonMaterial.SetFloat(HorizonClipEnabledId, vaultRenderer.HorizonClippingEnabled ? 1f : 0f);
        moonMaterial.SetFloat(HorizonClipHeightId, vaultRenderer.HorizonClipRelativeHeight * distance / Mathf.Max(vaultRenderer.VaultRadius, 0.001f));
        Shader.SetGlobalVector(MoonDiscId, new Vector4(moonDirection.x, moonDirection.y, moonDirection.z, 1f - Mathf.Cos(radiansAcross)));
    }

    private void Hide()
    {
        hasMoon = false;
        SetVisible(false);
        Shader.SetGlobalVector(MoonDiscId, Vector4.zero);
    }

    private void SetVisible(bool visible)
    {
        if (moonObject != null && moonObject.activeSelf != visible)
        {
            moonObject.SetActive(visible);
        }
    }

    private void EnsureReferences()
    {
        if (vaultRenderer == null)
        {
            vaultRenderer = FindAnyObjectByType<StellarVaultRenderer>();
        }

        if (localSkyController == null)
        {
            localSkyController = FindAnyObjectByType<LocalSkyController>();
        }

        if (solarBodyRenderer == null)
        {
            solarBodyRenderer = GetComponent<SolarBodyRenderer>();
        }
    }

    private bool EnsureObjects()
    {
        if (moonObject != null)
        {
            return true;
        }

        Shader shader = Resources.Load<Shader>(ShaderResourcePath);
        Texture2D texture = Resources.Load<Texture2D>(TextureResourcePath);
        if (shader == null || !shader.isSupported || texture == null)
        {
            if (!missingAssetsLogged)
            {
                missingAssetsLogged = true;
                Debug.LogWarning("La Luna necesita Resources/Shaders/MoonURP y Resources/Moon/MoonLroc2k.", this);
            }

            return false;
        }

        moonMaterial = new Material(shader) { name = "Moon (Runtime)" };
        moonMaterial.SetTexture(MoonTexId, texture);

        // A quad a little larger than the disc, its uv running past 0-1 by the same margin.
        float half = 0.5f * QuadMargin;
        float uvLow = 0.5f - 0.5f * QuadMargin;
        float uvHigh = 0.5f + 0.5f * QuadMargin;
        quadMesh = new Mesh
        {
            name = "Moon Quad",
            vertices = new[]
            {
                new Vector3(-half, -half, 0f),
                new Vector3(half, -half, 0f),
                new Vector3(-half, half, 0f),
                new Vector3(half, half, 0f)
            },
            uv = new[]
            {
                new Vector2(uvLow, uvLow),
                new Vector2(uvHigh, uvLow),
                new Vector2(uvLow, uvHigh),
                new Vector2(uvHigh, uvHigh)
            },
            triangles = new[] { 0, 2, 1, 2, 3, 1 }
        };
        // Bounds wide enough that the quad is never culled while it rides the vault.
        quadMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);

        // At the scene's root, so no parent's scale changes its size on the sky.
        moonObject = new GameObject("Moon", typeof(MeshFilter), typeof(MeshRenderer));
        moonObject.GetComponent<MeshFilter>().sharedMesh = quadMesh;
        MeshRenderer renderer = moonObject.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = moonMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        moonObject.SetActive(false);
        return true;
    }
}
