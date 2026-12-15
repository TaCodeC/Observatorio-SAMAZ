using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Shows which star the right controller points at. The beam leaves the hand, a palm below the
/// eyes, and the stars sit at the far end of the sky, so the beam's tip is 10–15° away from the
/// star it aims at and a child cannot tell which one the trigger will take. A ring in the beam's
/// blue (the golden ring stays the mission's) sits on that star with its name beside it when it
/// has one, and the controller ticks when the ring moves to another star.
///
/// The choice prefers bright stars and sticks to the current one
/// (<see cref="StellarVaultRenderer.TryFindPointedStar"/>); the trigger and the star card use the
/// same star (<see cref="TryGetPointedStar"/>). Added to the camera by <see cref="VrRigController"/>
/// in the headset only.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class VrSkyCursor : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/VrPointerURP";
    private const float RingFraction = 0.72f;   // where VrPointerURP draws the ring inside its quad
    private const float LetterUnits = 32f;      // the label's font size, in canvas units

    [Tooltip("Cono alrededor del rayo donde se buscan estrellas.")]
    [SerializeField, Range(0.5f, 6f)] private float searchConeDegrees = 3f;
    [Tooltip("Cuánto más cerca cuenta la estrella más brillante (magnitud −1.5); las más débiles que 5.5 no reciben ayuda.")]
    [SerializeField, Range(0f, 3f)] private float brightnessReachDegrees = 1.5f;
    [Tooltip("Ventaja de la estrella ya elegida, para que el anillo no salte entre dos vecinas.")]
    [SerializeField, Range(0f, 1f)] private float stickyDegrees = 0.35f;
    [SerializeField, Range(0.3f, 4f)] private float ringDegrees = 1.3f;
    [SerializeField, Range(0.3f, 3f)] private float labelLetterDegrees = 0.9f;
    [SerializeField] private Color ringColor = new Color(0.55f, 0.8f, 1f, 1f);
    [SerializeField, Range(0f, 2f)] private float ringIntensity = 1.1f;
    [Tooltip("Vibración breve del mando derecho cuando el anillo pasa a otra estrella (0 = sin vibración).")]
    [SerializeField, Range(0f, 1f)] private float tickAmplitude = 0.25f;

    private static VrSkyCursor current;

    private Camera viewCamera;
    private StarDetailController starDetail;
    private ConstellationDrawingController drawing;
    private GameObject ringObject;
    private Material ringMaterial;
    private Mesh quadMesh;
    private GameObject labelCanvas;
    private RectTransform labelPill;
    private Text labelText;
    private bool hasTarget;
    private StellarVaultRenderer.StarInfo target;
    private float tickStopTime = -1f;

    /// <summary>The star under the ring, when the beam points at the sky.</summary>
    public static bool TryGetPointedStar(out StellarVaultRenderer.StarInfo star)
    {
        if (current != null && current.isActiveAndEnabled && current.hasTarget)
        {
            star = current.target;
            return true;
        }

        star = default;
        return false;
    }

    private void Awake()
    {
        viewCamera = GetComponent<Camera>();
        current = this;
    }

    private void OnEnable()
    {
        current = this;
    }

    private void OnDisable()
    {
        hasTarget = false;
        Hide();
        StopTick();
    }

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
        }

        if (ringObject != null)
        {
            Destroy(ringObject);
        }

        if (labelCanvas != null)
        {
            Destroy(labelCanvas);
        }

        if (ringMaterial != null)
        {
            Destroy(ringMaterial);
        }

        if (quadMesh != null)
        {
            Destroy(quadMesh);
        }
    }

    private void LateUpdate()
    {
        if (starDetail == null)
        {
            starDetail = GetComponent<StarDetailController>();
        }

        if (drawing == null)
        {
            drawing = GetComponent<ConstellationDrawingController>();
        }

        UpdateTarget();
        UpdateVisuals();
        if (tickStopTime >= 0f && Time.unscaledTime >= tickStopTime)
        {
            StopTick();
        }
    }

    private void UpdateTarget()
    {
        // Tracing has its own star markers, and an open star fills the view.
        bool tracing = drawing != null && drawing.IsDrawingEnabled;
        bool detailOpen = starDetail != null && starDetail.HasSelectedStar;
        if (tracing || detailOpen || starDetail == null || !VrRigController.TryGetSkyPointer(out Ray ray))
        {
            hasTarget = false;
            return;
        }

        int sticky = hasTarget ? target.HipId : 0;
        if (!starDetail.TryGetPointedStar(ray, searchConeDegrees, brightnessReachDegrees, sticky, stickyDegrees, out StellarVaultRenderer.StarInfo star))
        {
            hasTarget = false;
            return;
        }

        if (!hasTarget || !IsSameStar(star, target))
        {
            Tick();
        }

        target = star;
        hasTarget = true;
    }

    private static bool IsSameStar(StellarVaultRenderer.StarInfo a, StellarVaultRenderer.StarInfo b)
    {
        // Catalogue stars without a HIP number share id 0; their positions tell them apart.
        return a.HipId == b.HipId && (a.HipId != 0 || (a.WorldPosition - b.WorldPosition).sqrMagnitude < 0.01f);
    }

    private void UpdateVisuals()
    {
        if (!hasTarget || viewCamera == null)
        {
            Hide();
            return;
        }

        EnsureObjects();
        if (ringObject == null)
        {
            return;
        }

        // Just in front of the star, facing the eyes, so both eyes see it on the star.
        Vector3 eye = viewCamera.transform.position;
        Vector3 toStar = target.WorldPosition - eye;
        float distance = Mathf.Max(1f, toStar.magnitude - 0.5f);
        Vector3 direction = toStar.normalized;
        Vector3 up = viewCamera.transform.up;
        Vector3 position = eye + direction * distance;
        float ringSize = 2f * distance * Mathf.Tan(ringDegrees * 0.5f * Mathf.Deg2Rad);
        ringObject.SetActive(true);
        ringObject.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction, up));
        ringObject.transform.localScale = Vector3.one * (ringSize / RingFraction);

        bool named = target.HasProperName && !string.IsNullOrWhiteSpace(target.DisplayName);
        labelCanvas.SetActive(named);
        if (!named)
        {
            return;
        }

        if (labelText.text != target.DisplayName)
        {
            labelText.text = target.DisplayName;
            labelPill.sizeDelta = new Vector2(labelText.preferredWidth + 40f, 56f);
        }

        // Letters about labelLetterDegrees tall, starting just right of the ring.
        float unit = distance * Mathf.Tan(labelLetterDegrees * Mathf.Deg2Rad) / LetterUnits;
        Vector3 right = Vector3.Cross(up, direction).normalized;
        Vector3 labelPosition = position + right * (ringSize * 0.5f + unit * 14f);
        labelCanvas.transform.SetPositionAndRotation(labelPosition, Quaternion.LookRotation(direction, up));
        labelCanvas.transform.localScale = Vector3.one * unit;
    }

    private void Hide()
    {
        if (ringObject != null && ringObject.activeSelf)
        {
            ringObject.SetActive(false);
        }

        if (labelCanvas != null && labelCanvas.activeSelf)
        {
            labelCanvas.SetActive(false);
        }
    }

    private void Tick()
    {
        if (tickAmplitude <= 0f || !OVRManager.OVRManagerinitialized)
        {
            return;
        }

        OVRInput.SetControllerVibration(0.6f, tickAmplitude, OVRInput.Controller.RTouch);
        tickStopTime = Time.unscaledTime + 0.04f;
    }

    private void StopTick()
    {
        if (tickStopTime < 0f)
        {
            return;
        }

        tickStopTime = -1f;
        if (OVRManager.OVRManagerinitialized)
        {
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
        }
    }

    private void EnsureObjects()
    {
        if (ringObject == null)
        {
            Shader shader = Resources.Load<Shader>(ShaderResourcePath);
            if (shader == null)
            {
                return;
            }

            ringMaterial = new Material(shader) { name = "VR Sky Ring (Runtime)", hideFlags = HideFlags.HideAndDontSave };
            ringMaterial.SetFloat("_Shape", 2f);
            ringMaterial.SetColor("_PointerColor", ringColor);
            ringMaterial.SetFloat("_Intensity", ringIntensity);

            // Built by hand: CreatePrimitive would add a collider, and the build strips physics.
            quadMesh = new Mesh
            {
                name = "VR Sky Ring Quad",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f),
                    new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f),
                    new Vector3(0.5f, 0.5f, 0f)
                },
                uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
                triangles = new[] { 0, 2, 1, 2, 3, 1 }
            };
            quadMesh.RecalculateBounds();

            ringObject = new GameObject("VR Sky Ring", typeof(MeshFilter), typeof(MeshRenderer));
            ringObject.GetComponent<MeshFilter>().sharedMesh = quadMesh;
            MeshRenderer renderer = ringObject.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ringMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ringObject.SetActive(false);
        }

        if (labelCanvas == null)
        {
            BuildLabel();
        }
    }

    /// <summary>The star's name on a dark pill, like the mission guide's.</summary>
    private void BuildLabel()
    {
        labelCanvas = new GameObject("VR Sky Ring Label", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = labelCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 105;
        labelCanvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        RectTransform root = (RectTransform)labelCanvas.transform;
        root.sizeDelta = new Vector2(10f, 10f);

        GameObject pillObject = new GameObject("Name", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        pillObject.transform.SetParent(root, false);
        labelPill = pillObject.GetComponent<RectTransform>();
        labelPill.pivot = new Vector2(0f, 0.5f);
        labelPill.anchoredPosition = Vector2.zero;
        labelPill.sizeDelta = new Vector2(200f, 56f);
        Image pill = pillObject.GetComponent<Image>();
        pill.raycastTarget = false;
        UiTheme.MakeRounded(pill, 28f);
        pill.color = new Color(UiTheme.PanelFill.r, UiTheme.PanelFill.g, UiTheme.PanelFill.b, 0.85f);

        labelText = UiTheme.CreateText("Star", labelPill, (int)LetterUnits, FontStyle.Bold, UiTheme.TitleColor, TextAnchor.MiddleCenter);
        labelText.raycastTarget = false;
        RectTransform textRect = labelText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(20f, 4f);
        textRect.offsetMax = new Vector2(-20f, -4f);
        labelText.text = string.Empty;
        labelCanvas.SetActive(false);
    }
}
