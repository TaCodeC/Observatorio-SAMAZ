using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Selects a catalogue star from a screen click or sustained gaze, then animates a single
/// procedural detail sphere from its rendered sky position to an inspection distance in front of
/// the observer. It never moves the catalogue star itself, so star rendering and mission queries
/// continue using the same local-sky frame.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class StarDetailController : MonoBehaviour
{
    private const string DetailShaderResourcePath = "Shaders/StarDetailURP";
    private const string CoronaShaderResourcePath = "Shaders/StarCoronaURP";

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
    private static readonly int GranulationScaleId = Shader.PropertyToID("_GranulationScale");
    private static readonly int GranulationSpeedId = Shader.PropertyToID("_GranulationSpeed");
    private static readonly int ConvectionContrastId = Shader.PropertyToID("_ConvectionContrast");
    private static readonly int SpotStrengthId = Shader.PropertyToID("_SpotStrength");
    private static readonly int FaculaStrengthId = Shader.PropertyToID("_FaculaStrength");
    private static readonly int LimbDarkeningId = Shader.PropertyToID("_LimbDarkening");
    private static readonly int TimeSeedId = Shader.PropertyToID("_TimeSeed");
    private static readonly int HaloColorId = Shader.PropertyToID("_HaloColor");
    private static readonly int HaloStrengthId = Shader.PropertyToID("_HaloStrength");
    private static readonly int CoronaColorId = Shader.PropertyToID("_CoronaColor");
    private static readonly int CoronaIntensityId = Shader.PropertyToID("_CoronaIntensity");
    private static readonly int ChromosphereColorId = Shader.PropertyToID("_ChromosphereColor");
    private static readonly int ChromosphereStrengthId = Shader.PropertyToID("_ChromosphereStrength");
    private static readonly int EnvelopeStrengthId = Shader.PropertyToID("_EnvelopeStrength");
    private static readonly int ShellRadiusId = Shader.PropertyToID("_ShellRadius");

    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private StellarFlyCameraController flyCameraController;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private SolarBodyRenderer solarBodyRenderer;
    private LunarBodyRenderer lunarBodyRenderer;
    // The Moon in the Sun's zoom during an eclipse: magnified as much as the Sun, where it really is.
    private GameObject eclipseMoonObject;
    private Material eclipseMoonMaterial;

    [Header("Selección")]
    [SerializeField, Range(0.1f, 5f)] private float clickSelectionAngleDegrees = 0.75f;
    [SerializeField] private bool enableGazeSelection = true;
    [SerializeField, Range(0.1f, 5f)] private float gazeSelectionAngleDegrees = 0.5f;
    [SerializeField, Min(0.25f)] private float gazeFocusSeconds = 2.25f;
    [SerializeField, Min(0.02f)] private float gazeScanIntervalSeconds = 0.08f;
    [Tooltip("En el visor la estrella se elige con el gatillo; mirar fijamente sin querer abriría el acercamiento mientras se lee su tarjeta.")]
    [SerializeField] private bool gazeSelectionInHeadset;

    [Header("Vista de detalle")]
    [Tooltip("Permite abrir la estrella seleccionada en primer plano. Se alterna con J en la escena TEST.")]
    [SerializeField] private bool zoomEnabled = true;
    [SerializeField, Min(0.5f)] private float detailDistance = 2.75f;
    [Tooltip("En el visor la estrella en zoom se pone a esta distancia y crece en proporción, así que ocupa el mismo ángulo que a detailDistance. A 2.75 m se sentía como una pelota dentro del cuarto (el Sol, «anticlimático»); más allá de 30 m los dos ojos la ven como al cielo (SkyAtInfinity) y se siente enorme y lejana.")]
    [SerializeField, Min(0.5f)] private float headsetDetailDistance = 40f;
    [SerializeField, Min(0.05f)] private float approachDurationSeconds = 1.25f;
    [SerializeField, Min(0.001f)] private float minimumStartDiameter = 0.015f;
    [Tooltip("En el visor la estrella queda quieta en el espacio, para verla con la cabeza sin que se pegue a la vista. Vuelve al frente si la mirada se aleja más que esto.")]
    [SerializeField, Range(20f, 120f)] private float headsetRecenterDegrees = 55f;
    [SerializeField, Range(0.05f, 2f)] private float headsetRecenterSmoothSeconds = 0.35f;

    [Header("Actividad estelar")]
    [Tooltip("Protuberancias, erupciones, fulguraciones y corona de la estrella ampliada. Los cambios se ven en vivo en modo Play; el Sol del cielo usa la misma configuración.")]
    [SerializeField] private StarActivitySettings activitySettings = new StarActivitySettings();

    private GameObject detailSphereObject;
    private Material detailMaterial;
    private GameObject coronaSphereObject;
    private Material coronaMaterial;
    private StellarFlyCameraController subscribedFlyCameraController;
    private StellarVaultRenderer.StarInfo selectedStar;
    private StarDetailAppearance selectedAppearance;
    private Vector3 approachStartPosition;
    private float approachStartDiameter;
    private float approachStartedAt;
    private float nextGazeScanTime;
    private float lastGazeScanTime;
    private float gazeFocusElapsed;
    private int gazeCandidateHipId = int.MinValue;
    private string gazeCandidateName = string.Empty;
    private DetailState detailState;
    private bool hasSelectedStar;
    private bool coronaShaderMissingLogged;
    private Vector3 headsetAnchor;
    private bool headsetRecentering;
    // Loops, surges and ejections worked out once per frame for both shaders (see StarActivityState).
    private readonly StarActivityState activityState = new StarActivityState();

    public bool HasSelectedStar => hasSelectedStar;
    public bool IsApproaching => detailState == DetailState.Approaching;
    public bool ZoomEnabled => zoomEnabled;
    public StellarVaultRenderer.StarInfo SelectedStar => selectedStar;
    public StarDetailAppearance SelectedAppearance => selectedAppearance;
    public StarActivitySettings ActivitySettings => activitySettings;

    /// <summary>
    /// Uses the same screen-ray query as the zoom interaction without opening the detail view.
    /// Tutorial activities use it so a click always resolves the exact star the player aimed at.
    /// </summary>
    public bool TryGetStarAtScreenPosition(Vector2 screenPosition, out StellarVaultRenderer.StarInfo starInfo)
    {
        return TryGetStarAtScreenPosition(screenPosition, clickSelectionAngleDegrees, out starInfo);
    }

    public bool TryGetStarAtScreenPosition(
        Vector2 screenPosition,
        float selectionAngleDegrees,
        out StellarVaultRenderer.StarInfo starInfo)
    {
        EnsureReferences();
        if (targetCamera == null)
        {
            starInfo = default;
            return false;
        }

        return TryGetStarAlongRay(targetCamera.ScreenPointToRay(screenPosition), selectionAngleDegrees, out starInfo);
    }

    /// <summary>
    /// Same query for a world-space ray: a Touch controller's beam or the head's forward axis.
    /// In the headset the screen centre is not the gaze direction (each eye's projection is
    /// off-axis), so VR callers must use this instead of a screen position.
    /// </summary>
    public bool TryGetStarAlongRay(
        Ray clickRay,
        float selectionAngleDegrees,
        out StellarVaultRenderer.StarInfo starInfo)
    {
        EnsureReferences();
        if (solarBodyRenderer != null && solarBodyRenderer.TryFindSunInView(
                clickRay.origin,
                clickRay.direction,
                selectionAngleDegrees,
                out starInfo))
        {
            return true;
        }

        if (vaultRenderer == null)
        {
            starInfo = default;
            return false;
        }

        return vaultRenderer.TryFindStarInView(
            clickRay.origin,
            clickRay.direction,
            selectionAngleDegrees,
            out starInfo
        );
    }

    /// <summary>
    /// The star a controller's beam points at, with the bright-star preference and stickiness of
    /// <see cref="StellarVaultRenderer.TryFindPointedStar"/>; the Sun wins when the beam is on it.
    /// </summary>
    public bool TryGetPointedStar(
        Ray ray,
        float maxAngleDegrees,
        float brightnessReachDegrees,
        int stickyHipId,
        float stickyBonusDegrees,
        out StellarVaultRenderer.StarInfo starInfo)
    {
        EnsureReferences();
        if (solarBodyRenderer != null && solarBodyRenderer.TryFindSunInView(ray.origin, ray.direction, maxAngleDegrees, out starInfo))
        {
            return true;
        }

        if (vaultRenderer == null)
        {
            starInfo = default;
            return false;
        }

        return vaultRenderer.TryFindPointedStar(
            ray.origin, ray.direction, maxAngleDegrees, brightnessReachDegrees, stickyHipId, stickyBonusDegrees, out starInfo);
    }

    /// <summary>
    /// The star the player is looking straight at: the screen centre on desktop, the head's
    /// forward axis in the headset.
    /// </summary>
    public bool TryGetStarAtViewCenter(float selectionAngleDegrees, out StellarVaultRenderer.StarInfo starInfo)
    {
        EnsureReferences();
        if (targetCamera == null)
        {
            starInfo = default;
            return false;
        }

        if (VrRuntime.IsActive)
        {
            Transform head = targetCamera.transform;
            return TryGetStarAlongRay(new Ray(head.position, head.forward), selectionAngleDegrees, out starInfo);
        }

        return TryGetStarAtScreenPosition(
            new Vector2(targetCamera.pixelWidth * 0.5f, targetCamera.pixelHeight * 0.5f),
            selectionAngleDegrees,
            out starInfo);
    }

    private enum DetailState
    {
        Hidden,
        Approaching,
        Inspecting
    }

    private void Awake()
    {
        EnsureReferences();
        EnsureDetailSphere();
    }

    private void OnEnable()
    {
        EnsureReferences();
        SubscribeToClickEvents();
    }

    private void OnDisable()
    {
        UnsubscribeFromClickEvents();
        DismissSelection();
    }

    private void OnDestroy()
    {
        UnsubscribeFromClickEvents();

        if (coronaSphereObject != null)
        {
            Destroy(coronaSphereObject);
        }

        if (detailSphereObject != null)
        {
            Destroy(detailSphereObject);
        }

        if (detailMaterial != null)
        {
            Destroy(detailMaterial);
        }

        if (coronaMaterial != null)
        {
            Destroy(coronaMaterial);
        }

        if (eclipseMoonObject != null)
        {
            Destroy(eclipseMoonObject);
        }

        if (eclipseMoonMaterial != null)
        {
            Destroy(eclipseMoonMaterial);
        }

    }

    private void OnValidate()
    {
        clickSelectionAngleDegrees = Mathf.Clamp(clickSelectionAngleDegrees, 0.1f, 5f);
        gazeSelectionAngleDegrees = Mathf.Clamp(gazeSelectionAngleDegrees, 0.1f, 5f);
        gazeFocusSeconds = Mathf.Max(0.25f, gazeFocusSeconds);
        gazeScanIntervalSeconds = Mathf.Max(0.02f, gazeScanIntervalSeconds);
        detailDistance = Mathf.Max(0.5f, detailDistance);
        approachDurationSeconds = Mathf.Max(0.05f, approachDurationSeconds);
        minimumStartDiameter = Mathf.Max(0.001f, minimumStartDiameter);

        // Tuning the activity in the inspector shows up at once on the star being inspected.
        if (Application.isPlaying && hasSelectedStar)
        {
            ApplyAppearance(selectedAppearance);
        }
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EnsureReferences();
        SubscribeToClickEvents();

        if (WasZoomTogglePressed())
        {
            SetZoomEnabled(!zoomEnabled);
        }

        if (WasDismissPressed())
        {
            DismissSelection();
            return;
        }

        if (!hasSelectedStar)
        {
            UpdateGazeSelection();
        }
    }

    /// <summary>How far the zoomed star rests from the eyes: farther in the headset (see headsetDetailDistance).</summary>
    private float DetailDistance => VrRuntime.IsActive ? Mathf.Max(0.5f, headsetDetailDistance) : detailDistance;

    /// <summary>The zoomed star's size grows with its distance, so it fills the same angle.</summary>
    private float DetailScale => DetailDistance / Mathf.Max(0.5f, detailDistance);

    private void LateUpdate()
    {
        if (!Application.isPlaying || !hasSelectedStar || detailSphereObject == null || targetCamera == null)
        {
            return;
        }

        Vector3 targetPosition = VrRuntime.IsActive
            ? UpdateHeadsetAnchor()
            : targetCamera.transform.position + targetCamera.transform.forward * DetailDistance;
        if (detailState == DetailState.Approaching)
        {
            float elapsed = Time.unscaledTime - approachStartedAt;
            float progress = Mathf.Clamp01(elapsed / approachDurationSeconds);
            float smoothProgress = progress * progress * (3f - 2f * progress);
            float diameter = Mathf.Lerp(approachStartDiameter, selectedAppearance.VisualDiameter * DetailScale, smoothProgress);

            detailSphereObject.transform.position = Vector3.Lerp(approachStartPosition, targetPosition, smoothProgress);
            detailSphereObject.transform.localScale = Vector3.one * diameter;

            if (progress >= 1f)
            {
                detailState = DetailState.Inspecting;
            }
        }
        else if (detailState == DetailState.Inspecting)
        {
            detailSphereObject.transform.position = targetPosition;
            detailSphereObject.transform.localScale = Vector3.one * selectedAppearance.VisualDiameter * DetailScale;
        }

        RefreshActivityState();
        UpdateEclipseOverlay();
    }

    /// <summary>
    /// In the Sun's zoom, the Moon too, as through a telescope: magnified as much as the Sun and
    /// offset from it by the same factor, so an eclipse shows as it really happens there (the
    /// bite of a partial one, the ring of an annular one, the corona round a total one). On the
    /// sky both keep their true sizes, where an eclipse spans a dozen pixels.
    /// </summary>
    private void UpdateEclipseOverlay()
    {
        bool show = false;
        bool isSun = hasSelectedStar && selectedStar.HipId == -1 && selectedStar.DisplayName == "Sol";
        if (isSun && lunarBodyRenderer == null)
        {
            lunarBodyRenderer = FindFirstObjectByType<LunarBodyRenderer>();
        }

        if (isSun && lunarBodyRenderer != null && targetCamera != null
            && lunarBodyRenderer.TryGetEclipseView(out Vector3 sun, out Vector3 moon, out float sunRadius, out float moonRadius,
                out Vector3 north, out Material skyMoon, out Mesh quad))
        {
            Transform head = targetCamera.transform;
            Vector3 toCentre = detailSphereObject.transform.position - head.position;
            float distance = toCentre.magnitude;
            Vector3 forward = toCentre / Mathf.Max(distance, 1e-4f);
            float sunRadiusMeters = detailSphereObject.transform.localScale.x * 0.5f;
            float magnification = Mathf.Atan2(sunRadiusMeters, distance) * Mathf.Rad2Deg / Mathf.Max(sunRadius, 1e-4f);

            // The Moon's offset from the Sun on the sky, in the Sun's frame (up towards the zenith),
            // carried over to the zoom's frame and magnified.
            Vector3 skyUp = Vector3.ProjectOnPlane(Vector3.up, sun).normalized;
            Vector3 skyRight = Vector3.Cross(skyUp, sun).normalized;
            Vector3 offset = moon - sun;
            float dx = Vector3.Dot(offset, skyRight);
            float dy = Vector3.Dot(offset, skyUp);
            float offsetDegrees = Mathf.Sqrt(dx * dx + dy * dy) * Mathf.Rad2Deg * magnification;
            if (offsetDegrees < 75f)
            {
                Vector3 zoomUp = Vector3.ProjectOnPlane(Vector3.up, forward).normalized;
                Vector3 zoomRight = Vector3.Cross(zoomUp, forward).normalized;
                Vector3 towards = zoomRight * dx + zoomUp * dy;
                Vector3 direction = towards.sqrMagnitude < 1e-12f
                    ? forward
                    : Quaternion.AngleAxis(offsetDegrees, Vector3.Cross(forward, towards.normalized)) * forward;
                // In front of the zoomed Sun's mesh (4 % beyond its surface), so it hides it by depth.
                float overlayDistance = Mathf.Max(1f, distance - sunRadiusMeters * 1.2f - 1.5f);
                float overlayRadius = overlayDistance * Mathf.Tan(Mathf.Min(moonRadius * magnification, 80f) * Mathf.Deg2Rad);
                if (eclipseMoonObject == null)
                {
                    eclipseMoonMaterial = new Material(skyMoon) { name = "Eclipse Moon (Runtime)" };
                    eclipseMoonObject = new GameObject("Eclipse Moon", typeof(MeshFilter), typeof(MeshRenderer));
                    eclipseMoonObject.GetComponent<MeshFilter>().sharedMesh = quad;
                    MeshRenderer renderer = eclipseMoonObject.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = eclipseMoonMaterial;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }

                eclipseMoonMaterial.CopyPropertiesFromMaterial(skyMoon);
                // Near the player the sky's horizon clip would cut it at the wrong height.
                eclipseMoonMaterial.SetFloat("_HorizonClipEnabled", 0f);
                Vector3 up = Vector3.ProjectOnPlane(north, direction);
                if (up.sqrMagnitude < 1e-6f)
                {
                    up = Vector3.ProjectOnPlane(Vector3.up, direction);
                }

                eclipseMoonObject.transform.SetPositionAndRotation(head.position + direction * overlayDistance, Quaternion.LookRotation(direction, up.normalized));
                eclipseMoonObject.transform.localScale = Vector3.one * overlayRadius * 2f;
                show = true;
            }
        }

        if (eclipseMoonObject != null && eclipseMoonObject.activeSelf != show)
        {
            eclipseMoonObject.SetActive(show);
        }
    }

    /// <summary>
    /// Hands this frame's activity to the disk and corona materials. Called every frame the star
    /// is shown, after everything that could change its look.
    /// </summary>
    private void RefreshActivityState()
    {
        if (detailMaterial == null)
        {
            return;
        }

        activityState.Evaluate(detailMaterial, StarActivityState.ShaderTime);
        activityState.ApplyTo(detailMaterial);
        activityState.ApplyTo(coronaMaterial);
    }

    /// <summary>
    /// Where the zoomed star rests in the headset. Content locked to the head is uncomfortable
    /// at this size (a 1-1.5 m sphere fills 20-30° of the view), so the star stays put in the
    /// room: the player can lean and look around it. If the head turns more than
    /// <see cref="headsetRecenterDegrees"/> away, it glides back in front at the same distance.
    /// </summary>
    private Vector3 UpdateHeadsetAnchor()
    {
        Transform head = targetCamera.transform;
        Vector3 inFront = head.position + head.forward * DetailDistance;
        Vector3 toAnchor = headsetAnchor - head.position;
        float angle = Vector3.Angle(toAnchor, head.forward);
        if (angle > headsetRecenterDegrees)
        {
            headsetRecentering = true;
        }

        if (headsetRecentering)
        {
            float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / headsetRecenterSmoothSeconds);
            headsetAnchor = Vector3.Slerp(toAnchor, inFront - head.position, blend) + head.position;
            headsetRecentering = angle > 2f;
        }

        return headsetAnchor;
    }

    /// <summary>
    /// Allows an XR ray interactor or future UI layer to select a catalogue result without
    /// duplicating the approach effect.
    /// </summary>
    public bool SelectStar(StellarVaultRenderer.StarInfo starInfo)
    {
        if (!zoomEnabled)
        {
            return false;
        }

        if (!EnsureDetailSphere())
        {
            return false;
        }

        if (hasSelectedStar && IsSameStar(selectedStar, starInfo))
        {
            return true;
        }

        selectedStar = starInfo;
        selectedAppearance = StarDetailAppearanceFactory.Create(starInfo);
        hasSelectedStar = true;
        detailState = DetailState.Approaching;
        approachStartedAt = Time.unscaledTime;
        approachStartPosition = detailSphereObject.activeSelf
            ? detailSphereObject.transform.position
            : starInfo.WorldPosition;
        approachStartDiameter = detailSphereObject.activeSelf
            ? detailSphereObject.transform.localScale.x
            : minimumStartDiameter;

        ApplyAppearance(selectedAppearance);
        if (targetCamera != null)
        {
            // In the headset the star comes to rest where the player was looking when choosing it.
            Transform head = targetCamera.transform;
            headsetAnchor = head.position + head.forward * DetailDistance;
            headsetRecentering = false;
        }

        detailSphereObject.transform.position = approachStartPosition;
        detailSphereObject.transform.localScale = Vector3.one * Mathf.Max(minimumStartDiameter, approachStartDiameter);
        detailSphereObject.SetActive(true);
        ResetGazeCandidate();
        return true;
    }

    public void DismissSelection()
    {
        hasSelectedStar = false;
        detailState = DetailState.Hidden;
        selectedStar = default;
        selectedAppearance = default;
        ResetGazeCandidate();

        if (detailSphereObject != null)
        {
            detailSphereObject.SetActive(false);
        }

        if (eclipseMoonObject != null)
        {
            eclipseMoonObject.SetActive(false);
        }
    }

    /// <summary>
    /// Enables or disables the close inspection effect without changing the catalogue or its
    /// click query. Disabling also removes an already displayed detail sphere immediately.
    /// </summary>
    public void SetZoomEnabled(bool value)
    {
        if (zoomEnabled == value)
        {
            return;
        }

        zoomEnabled = value;
        if (!zoomEnabled)
        {
            DismissSelection();
        }
    }

    private void HandleWorldClick(Vector2 screenPosition)
    {
        if (TryGetStarAtScreenPosition(screenPosition, out StellarVaultRenderer.StarInfo starInfo))
        {
            SelectStar(starInfo);
        }
    }

    private void UpdateGazeSelection()
    {
        if (!enableGazeSelection || targetCamera == null || VrRuntime.IsActive && !gazeSelectionInHeadset)
        {
            ResetGazeCandidate();
            return;
        }

        if (Time.unscaledTime < nextGazeScanTime)
        {
            return;
        }

        float now = Time.unscaledTime;
        float elapsed = Mathf.Max(0f, now - lastGazeScanTime);
        lastGazeScanTime = now;
        nextGazeScanTime = now + gazeScanIntervalSeconds;

        if (!TryGetStarAtViewCenter(gazeSelectionAngleDegrees, out StellarVaultRenderer.StarInfo starInfo))
        {
            ResetGazeCandidate();
            return;
        }

        string displayName = starInfo.DisplayName ?? string.Empty;
        if (starInfo.HipId != gazeCandidateHipId || displayName != gazeCandidateName)
        {
            gazeCandidateHipId = starInfo.HipId;
            gazeCandidateName = displayName;
            gazeFocusElapsed = 0f;
        }
        else
        {
            gazeFocusElapsed += elapsed;
        }

        if (gazeFocusElapsed >= gazeFocusSeconds)
        {
            SelectStar(starInfo);
        }
    }

    private void ResetGazeCandidate()
    {
        gazeCandidateHipId = int.MinValue;
        gazeCandidateName = string.Empty;
        gazeFocusElapsed = 0f;
        nextGazeScanTime = 0f;
        lastGazeScanTime = Time.unscaledTime;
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
            vaultRenderer = FindFirstObjectByType<StellarVaultRenderer>();
        }

        if (flyCameraController == null)
        {
            flyCameraController = GetComponent<StellarFlyCameraController>();
        }

        if (solarBodyRenderer == null)
        {
            solarBodyRenderer = FindFirstObjectByType<SolarBodyRenderer>();
        }
    }

    private void SubscribeToClickEvents()
    {
        if (subscribedFlyCameraController == flyCameraController)
        {
            return;
        }

        UnsubscribeFromClickEvents();
        subscribedFlyCameraController = flyCameraController;

        if (subscribedFlyCameraController != null)
        {
            subscribedFlyCameraController.WorldClickReleased += HandleWorldClick;
        }
    }

    private void UnsubscribeFromClickEvents()
    {
        if (subscribedFlyCameraController != null)
        {
            subscribedFlyCameraController.WorldClickReleased -= HandleWorldClick;
            subscribedFlyCameraController = null;
        }
    }

    private bool EnsureDetailSphere()
    {
        if (detailSphereObject != null && detailMaterial != null)
        {
            EnsureCoronaShell();
            return true;
        }

        Shader shader = Resources.Load<Shader>(DetailShaderResourcePath);
        if (shader == null)
        {
            shader = Shader.Find("Observatorio/StarDetailURP");
        }

        if (shader == null)
        {
            Debug.LogError("No se encontró el shader Observatorio/StarDetailURP para la vista de detalle.", this);
            return false;
        }

        detailMaterial = new Material(shader)
        {
            name = "Runtime Star Detail Material",
            hideFlags = HideFlags.HideAndDontSave
        };

        detailSphereObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        detailSphereObject.name = "Selected Star Detail";
        detailSphereObject.hideFlags = HideFlags.HideAndDontSave;

        Collider collider = detailSphereObject.GetComponent<Collider>();
        if (collider != null)
        {
            Destroy(collider);
        }

        MeshRenderer meshRenderer = detailSphereObject.GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = detailMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        EnsureCoronaShell();
        detailSphereObject.SetActive(false);
        return true;
    }

    private void EnsureCoronaShell()
    {
        if (detailSphereObject == null || (coronaSphereObject != null && coronaMaterial != null))
        {
            return;
        }

        Shader shader = Resources.Load<Shader>(CoronaShaderResourcePath);
        if (shader == null)
        {
            shader = Shader.Find("Observatorio/StarCoronaURP");
        }

        if (shader == null)
        {
            if (!coronaShaderMissingLogged)
            {
                Debug.LogWarning("No se encontró el shader Observatorio/StarCoronaURP para el halo estelar.", this);
                coronaShaderMissingLogged = true;
            }

            return;
        }

        coronaMaterial = new Material(shader)
        {
            name = "Runtime Star Corona Material",
            hideFlags = HideFlags.HideAndDontSave
        };

        coronaSphereObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        coronaSphereObject.name = "Selected Star Corona";
        coronaSphereObject.hideFlags = HideFlags.HideAndDontSave;
        coronaSphereObject.transform.SetParent(detailSphereObject.transform, false);
        coronaSphereObject.transform.localPosition = Vector3.zero;
        coronaSphereObject.transform.localRotation = Quaternion.identity;
        coronaSphereObject.transform.localScale = Vector3.one * StarDetailAppearanceFactory.CoronaShellRadius;

        Collider collider = coronaSphereObject.GetComponent<Collider>();
        if (collider != null)
        {
            Destroy(collider);
        }

        MeshRenderer meshRenderer = coronaSphereObject.GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = coronaMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    private void ApplyAppearance(StarDetailAppearance appearance)
    {
        if (detailMaterial == null)
        {
            return;
        }

        detailMaterial.SetColor(BaseColorId, appearance.PhotosphereColor);
        detailMaterial.SetFloat(EmissionStrengthId, appearance.EmissionStrength);
        detailMaterial.SetFloat(GranulationScaleId, appearance.GranulationScale);
        detailMaterial.SetFloat(GranulationSpeedId, appearance.GranulationSpeed);
        detailMaterial.SetFloat(ConvectionContrastId, appearance.ConvectionContrast);
        detailMaterial.SetFloat(SpotStrengthId, appearance.SpotStrength);
        detailMaterial.SetFloat(FaculaStrengthId, appearance.FaculaStrength);
        // Prominences in front of the disk are drawn here, the rest by the corona.
        detailMaterial.SetColor(ChromosphereColorId, appearance.ChromosphereColor);
        detailMaterial.SetFloat(LimbDarkeningId, appearance.LimbDarkening);
        detailMaterial.SetFloat(TimeSeedId, appearance.TimeSeed);
        activitySettings.ApplyTo(detailMaterial, appearance);

        if (coronaMaterial != null)
        {
            ApplyCoronaAppearance(coronaMaterial, appearance, activitySettings);
        }

        RefreshActivityState();
    }

    /// <summary>
    /// The halo and corona around a star, shared with <see cref="SolarBodyRenderer"/> so the Sun
    /// in the sky and the zoomed Sun wear the same atmosphere.
    /// </summary>
    public static void ApplyCoronaAppearance(Material material, StarDetailAppearance appearance, StarActivitySettings settings)
    {
        // Scattered light keeps the photosphere's colour; the corona itself is nearly white.
        material.SetColor(HaloColorId, appearance.PhotosphereColor);
        material.SetFloat(HaloStrengthId, appearance.HaloStrength);
        material.SetColor(CoronaColorId, Color.Lerp(appearance.PhotosphereColor, Color.white, 0.78f));
        material.SetFloat(CoronaIntensityId, appearance.CoronaIntensity);
        material.SetColor(ChromosphereColorId, appearance.ChromosphereColor);
        material.SetFloat(ChromosphereStrengthId, appearance.ChromosphereStrength);
        material.SetFloat(EnvelopeStrengthId, appearance.EnvelopeStrength);
        material.SetFloat(TimeSeedId, appearance.TimeSeed);
        material.SetFloat(ShellRadiusId, StarDetailAppearanceFactory.CoronaShellRadius);
        settings.ApplyTo(material, appearance);
    }

    private static bool IsSameStar(StellarVaultRenderer.StarInfo first, StellarVaultRenderer.StarInfo second)
    {
        return IsSolarBody(first) && IsSolarBody(second)
            || first.HipId > 0 && first.HipId == second.HipId
            || (first.HipId <= 0 && second.HipId <= 0
                && first.EquatorialJ2000Direction == second.EquatorialJ2000Direction);
    }

    private static bool IsSolarBody(StellarVaultRenderer.StarInfo starInfo)
    {
        return starInfo.HipId < 0
            && starInfo.Magnitude < -10f
            && starInfo.DistanceParsecs <= 0.0001f;
    }

    private static bool WasDismissPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            return keyboard.escapeKey.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Escape);
#else
        return false;
#endif
    }

    private static bool WasZoomTogglePressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            return keyboard.jKey.wasPressedThisFrame;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.J);
#else
        return false;
#endif
    }
}
