using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Turns a screen-space HUD canvas into a world-space panel for the headset. The canvas keeps
/// its 1920×1080 reference layout, so corner-anchored panels stay where they were designed.
/// The panel follows the view lazily: it rests while the head stays within a dead zone and
/// glides back in front when the player looks elsewhere, which is far more comfortable than
/// text rigidly locked to the head.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrHudCanvas : MonoBehaviour
{
    private static readonly Vector2 ReferenceSize = new Vector2(1920f, 1080f);

    [SerializeField, Min(0.5f)] private float distanceMeters = 1.6f;
    [SerializeField, Min(0.2f)] private float widthMeters = 1.6f;
    [SerializeField, Range(1f, 45f)] private float deadZoneDegrees = 14f;
    [SerializeField, Min(0.02f)] private float followSmoothSeconds = 0.3f;

    private Camera viewCamera;
    private Vector3 direction = Vector3.forward;
    private bool recentering;

    public float DistanceMeters => distanceMeters;

    public void Initialize(Camera camera)
    {
        viewCamera = camera != null ? camera : Camera.main;

        Canvas canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = viewCamera;

        CanvasScaler scaler = GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            // World-space canvases ignore the screen-size scaling; this only sharpens the
            // dynamic font atlas, which is magnified in the headset.
            scaler.dynamicPixelsPerUnit = 3f;
        }

        RectTransform rect = (RectTransform)transform;
        rect.sizeDelta = ReferenceSize;
        rect.localScale = Vector3.one * (widthMeters / ReferenceSize.x);

#if ENABLE_INPUT_SYSTEM
        GraphicRaycaster screenRaycaster = GetComponent<GraphicRaycaster>();
        if (screenRaycaster != null && screenRaycaster.enabled && GetComponent<TrackedDeviceRaycaster>() == null)
        {
            // Lets the controller ray press the HUD's buttons through the Input System UI module.
            gameObject.AddComponent<TrackedDeviceRaycaster>();
        }
#endif

        if (viewCamera != null)
        {
            direction = viewCamera.transform.forward;
            ApplyPose();
        }
    }

    private void LateUpdate()
    {
        if (viewCamera == null)
        {
            return;
        }

        Vector3 headForward = viewCamera.transform.forward;
        float angle = Vector3.Angle(direction, headForward);
        if (angle > deadZoneDegrees)
        {
            recentering = true;
        }
        else if (angle < 1.5f)
        {
            recentering = false;
        }

        if (recentering)
        {
            float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime / followSmoothSeconds);
            direction = Vector3.Slerp(direction, headForward, blend).normalized;
        }

        ApplyPose();
    }

    private void ApplyPose()
    {
        Transform head = viewCamera.transform;
        // Level with the horizon unless the player looks almost straight up or down.
        Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.98f ? head.up : Vector3.up;
        transform.SetPositionAndRotation(
            head.position + direction * distanceMeters,
            Quaternion.LookRotation(direction, up));
    }
}
