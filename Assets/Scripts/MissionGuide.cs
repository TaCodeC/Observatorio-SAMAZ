using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Shows children where the active mission's target is. A soft ring pulses on the sky around the
/// target (a star, or the middle of a figure), and when the target is out of view an arrow near the
/// centre of the view points the way to turn, with the target's name. It works the same on a
/// desktop screen and in the headset, where the view is the head.
///
/// Missions to trace a figure already draw its lines as a faint guide (ConstellationDrawingController);
/// here they only get the arrow when the figure is behind the player.
/// </summary>
[DisallowMultipleComponent]
public sealed class MissionGuide : MonoBehaviour
{
    private const string RingShaderResourcePath = "Shaders/ConstellationTargetHintURP";
    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int PulseId = Shader.PropertyToID("_Pulse");

    [SerializeField] private CelestialMissionController missions;
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private Camera viewCamera;

    [Header("Anillo")]
    [SerializeField] private Color ringColor = new Color(1f, 0.82f, 0.45f, 1f);
    [SerializeField, Range(0.5f, 6f)] private float starRingDegrees = 2.2f;
    [SerializeField, Range(0.05f, 1f)] private float ringOpacity = 0.55f;

    [Header("Flecha")]
    [Tooltip("La flecha aparece cuando el objetivo se aleja más que esto del centro de la vista.")]
    [SerializeField, Range(5f, 60f)] private float showArrowBeyondDegrees = 24f;
    [SerializeField, Range(0.5f, 3f)] private float arrowDistanceMeters = 1.2f;
    [Tooltip("Distancia del centro de la vista a la flecha, en metros a la distancia de arriba.")]
    [SerializeField, Range(0.05f, 0.5f)] private float arrowRingMeters = 0.2f;

    private GameObject ringObject;
    private Material ringMaterial;
    private GameObject arrowCanvas;
    private RectTransform arrow;
    private Text arrowLabel;
    private RectTransform labelPill;
    private CanvasGroup arrowGroup;
    private Vector3 smoothedArrowDirection;
    private bool arrowShown;
    private string targetName = string.Empty;
    private bool hasTarget;
    private Vector3 targetDirection;
    private float targetAngularSize;
    private bool ringOnStar;

    private void Awake()
    {
        EnsureReferences();
    }

    private void OnDestroy()
    {
        if (ringObject != null)
        {
            Destroy(ringObject);
        }

        if (ringMaterial != null)
        {
            Destroy(ringMaterial);
        }

        if (arrowCanvas != null)
        {
            Destroy(arrowCanvas);
        }
    }

    private void LateUpdate()
    {
        EnsureReferences();
        if (missions == null || vaultRenderer == null || viewCamera == null || !vaultRenderer.IsCatalogReady || !missions.HasMission)
        {
            Hide();
            return;
        }

        ResolveTarget();
        bool show = hasTarget && missions.TargetObservable && !missions.IsCompleted;
        if (!show)
        {
            Hide();
            return;
        }

        EnsureObjects();
        UpdateRing();
        UpdateArrow();
    }

    /// <summary>Direction (from the sky centre) and name of what the active mission asks for.</summary>
    private void ResolveTarget()
    {
        // Refreshed every frame: the sky turns, slowly, with the hour.
        CelestialMissionDefinition mission = missions.ActiveMission;
        hasTarget = false;
        ringOnStar = false;
        switch (mission.targetKind)
        {
            case CelestialMissionTargetKind.Star:
            case CelestialMissionTargetKind.Zoom:
                if (mission.hipId > 0 && vaultRenderer.TryGetStarDirectionByHipId(mission.hipId, out Vector3 starDirection, out _))
                {
                    targetDirection = starDirection.normalized;
                    targetAngularSize = starRingDegrees;
                    targetName = vaultRenderer.TryGetStarByHipId(mission.hipId, out StellarVaultRenderer.StarInfo star) && !string.IsNullOrWhiteSpace(star.DisplayName)
                        ? star.DisplayName
                        : "la estrella";
                    hasTarget = true;
                    ringOnStar = true;
                }

                break;
            case CelestialMissionTargetKind.Constellation:
            case CelestialMissionTargetKind.Figure:
            case CelestialMissionTargetKind.Trace:
            case CelestialMissionTargetKind.Learn:
                string code = mission.constellationCode?.Trim() ?? string.Empty;
                if (code.Length > 0 && code != "*" && TryFigureCentre(code, out targetDirection, out targetAngularSize))
                {
                    targetName = FigureName(code);
                    hasTarget = true;
                }

                break;
        }
    }

    private bool TryFigureCentre(string code, out Vector3 centre, out float sizeDegrees)
    {
        centre = Vector3.zero;
        sizeDegrees = 0f;
        if (!ConstellationLineCatalogLoader.TryLoad(SkyCultureController.LineCatalogPathFor(code), out ConstellationLineCatalog catalog, out _)
            || !catalog.TryGetFigure(code, out ConstellationLineFigure figure))
        {
            return false;
        }

        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach (ConstellationLinePath path in figure.Polylines)
        {
            foreach (int hipId in path.HipIds)
            {
                if (vaultRenderer.TryGetStarDirectionByHipId(hipId, out Vector3 direction, out _))
                {
                    sum += direction;
                    count++;
                }
            }
        }

        foreach (ConstellationLineRing ring in figure.Rings)
        {
            foreach (int hipId in ring.HipIds)
            {
                if (vaultRenderer.TryGetStarDirectionByHipId(hipId, out Vector3 direction, out _))
                {
                    sum += direction;
                    count++;
                }
            }
        }

        if (count == 0 || sum.sqrMagnitude < 1e-8f)
        {
            return false;
        }

        centre = sum.normalized;
        // The ring around a figure spans it: its farthest star from the middle, plus a margin.
        float farthest = 0f;
        foreach (ConstellationLinePath path in figure.Polylines)
        {
            foreach (int hipId in path.HipIds)
            {
                if (vaultRenderer.TryGetStarDirectionByHipId(hipId, out Vector3 direction, out _))
                {
                    farthest = Mathf.Max(farthest, Vector3.Angle(centre, direction));
                }
            }
        }

        sizeDegrees = Mathf.Clamp(farthest * 2f + 4f, 4f, 40f);
        return true;
    }

    private void UpdateRing()
    {
        // Figures already show their own lines; a big ring around them only adds clutter while
        // tracing, so it marks single stars and figures to find.
        bool tracing = missions.ActiveMission.targetKind == CelestialMissionTargetKind.Trace;
        if (tracing)
        {
            ringObject.SetActive(false);
            return;
        }

        float radius = Mathf.Max(0.01f, vaultRenderer.VaultRadius - 0.5f);
        Vector3 position = vaultRenderer.SkyCenterWorldPosition + targetDirection * radius;
        Vector3 toCamera = viewCamera.transform.position - position;
        float size = 2f * radius * Mathf.Tan(targetAngularSize * 0.5f * Mathf.Deg2Rad);
        // The hint shader draws its ring at two thirds of the quad.
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3f);
        ringObject.transform.SetPositionAndRotation(position, Quaternion.LookRotation(toCamera.normalized, viewCamera.transform.up));
        ringObject.transform.localScale = Vector3.one * size * (1f / 0.66f) * (1f + (pulse - 0.5f) * 0.08f);
        ringMaterial.SetColor(TintId, ringColor);
        ringMaterial.SetFloat(OpacityId, ringOnStar ? ringOpacity : ringOpacity * 0.6f);
        ringMaterial.SetFloat(PulseId, pulse);
        ringObject.SetActive(true);
    }

    private void UpdateArrow()
    {
        Transform head = viewCamera.transform;
        Vector3 targetWorld = vaultRenderer.SkyCenterWorldPosition + targetDirection * vaultRenderer.VaultRadius;
        Vector3 toTarget = (targetWorld - head.position).normalized;
        float angle = Vector3.Angle(head.forward, toTarget);
        // A little hysteresis, so the arrow does not flicker at the edge.
        arrowShown = arrowShown ? angle > showArrowBeyondDegrees * 0.7f : angle > showArrowBeyondDegrees;
        // Not over the floating menu while the player is using it.
        arrowShown &= !VrFloatingMenu.IsAnyLookedAt(head);

        // The way to turn, as seen in the view: the target's direction projected on the view plane.
        Vector3 across = Vector3.ProjectOnPlane(toTarget, head.forward);
        if (across.sqrMagnitude < 1e-6f)
        {
            // Straight behind: turning either way works; up reads best.
            across = head.up;
        }

        across.Normalize();
        float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.15f);
        smoothedArrowDirection = smoothedArrowDirection.sqrMagnitude < 1e-6f
            ? across
            : Vector3.Slerp(smoothedArrowDirection, across, blend).normalized;

        Vector3 centre = head.position + head.forward * arrowDistanceMeters;
        arrowCanvas.transform.SetPositionAndRotation(
            centre + smoothedArrowDirection * arrowRingMeters,
            Quaternion.LookRotation(head.forward, head.up));
        float roll = Vector3.SignedAngle(head.up, smoothedArrowDirection, head.forward);
        arrow.localRotation = Quaternion.Euler(0f, 0f, roll);
        string text = angle > 100f ? $"{targetName}\nestá detrás de ti" : targetName;
        if (arrowLabel.text != text)
        {
            arrowLabel.text = text;
            labelPill.sizeDelta = new Vector2(340f, arrowLabel.preferredHeight + 18f);
        }
        arrowGroup.alpha = Mathf.MoveTowards(arrowGroup.alpha, arrowShown ? 1f : 0f, Time.unscaledDeltaTime / 0.25f);
    }

    private void Hide()
    {
        if (ringObject != null)
        {
            ringObject.SetActive(false);
        }

        if (arrowGroup != null)
        {
            arrowGroup.alpha = 0f;
        }

        arrowShown = false;
    }

    private void EnsureObjects()
    {
        if (ringObject == null)
        {
            Shader shader = Resources.Load<Shader>(RingShaderResourcePath);
            ringMaterial = new Material(shader) { name = "Mission Guide Ring (Runtime)", hideFlags = HideFlags.HideAndDontSave };
            ringObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ringObject.name = "Mission Guide Ring";
            Destroy(ringObject.GetComponent<Collider>());
            MeshRenderer renderer = ringObject.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ringMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ringObject.SetActive(false);
        }

        if (arrowCanvas == null)
        {
            BuildArrow();
        }
    }

    private void BuildArrow()
    {
        arrowCanvas = new GameObject("Mission Guide Arrow", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        Canvas canvas = arrowCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 110;
        arrowCanvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        arrowGroup = arrowCanvas.GetComponent<CanvasGroup>();
        arrowGroup.alpha = 0f;
        arrowGroup.interactable = false;
        arrowGroup.blocksRaycasts = false;
        RectTransform root = (RectTransform)arrowCanvas.transform;
        root.sizeDelta = new Vector2(360f, 300f);
        root.localScale = Vector3.one * 0.0009f;

        // A round glass badge with a golden dart that turns towards the target.
        GameObject badgeObject = new GameObject("Badge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        badgeObject.transform.SetParent(root, false);
        RectTransform badge = badgeObject.GetComponent<RectTransform>();
        badge.anchoredPosition = new Vector2(0f, 60f);
        badge.sizeDelta = new Vector2(128f, 128f);
        Image badgeImage = badgeObject.GetComponent<Image>();
        badgeImage.raycastTarget = false;
        UiTheme.StylePanel(badgeImage, 64f);

        GameObject arrowObject = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        arrowObject.transform.SetParent(badge, false);
        arrow = arrowObject.GetComponent<RectTransform>();
        arrow.sizeDelta = new Vector2(112f, 112f);
        Image arrowImage = arrowObject.GetComponent<Image>();
        arrowImage.sprite = UiTheme.ArrowSprite;
        arrowImage.color = UiTheme.Gold;
        arrowImage.raycastTarget = false;

        // The name on a dark pill, readable over any part of the sky.
        GameObject pillObject = new GameObject("Name", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        pillObject.transform.SetParent(root, false);
        labelPill = pillObject.GetComponent<RectTransform>();
        labelPill.anchoredPosition = new Vector2(0f, -50f);
        labelPill.pivot = new Vector2(0.5f, 1f);
        labelPill.sizeDelta = new Vector2(340f, 56f);
        Image pill = pillObject.GetComponent<Image>();
        pill.raycastTarget = false;
        UiTheme.MakeRounded(pill, 28f);
        pill.color = new Color(UiTheme.PanelFill.r, UiTheme.PanelFill.g, UiTheme.PanelFill.b, 0.85f);

        arrowLabel = UiTheme.CreateText("Target", labelPill, 32, FontStyle.Bold, UiTheme.TitleColor, TextAnchor.MiddleCenter);
        RectTransform labelRect = arrowLabel.rectTransform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(18f, 6f);
        labelRect.offsetMax = new Vector2(-18f, -6f);
    }

    private static string FigureName(string code)
    {
        if (ConstellationInfoCatalogLoader.TryLoad(out ConstellationInfoCatalog cards, out _)
            && cards.TryGetEntry(code, out ConstellationInfoEntry entry)
            && !string.IsNullOrWhiteSpace(entry.name))
        {
            return entry.name;
        }

        return code;
    }

    private void EnsureReferences()
    {
        if (missions == null)
        {
            missions = GetComponent<CelestialMissionController>();
        }

        if (viewCamera == null)
        {
            viewCamera = GetComponent<Camera>();
        }

        if (viewCamera == null)
        {
            viewCamera = Camera.main;
        }

        if (vaultRenderer == null)
        {
            vaultRenderer = FindAnyObjectByType<StellarVaultRenderer>();
        }
    }
}
