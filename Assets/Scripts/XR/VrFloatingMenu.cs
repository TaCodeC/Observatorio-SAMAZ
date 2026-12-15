using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Floating menu for the headset. The canvas opens in front of the player, a little below the
/// eyes, and then stays where it is in the room: the player can look at the sky, turn around
/// or snap-turn without dragging it along. Only when the head faces more than
/// <see cref="RecenterAngleDegrees"/> away from the menu, measured around the vertical axis,
/// does it glide back in front. Looking straight up at the zenith therefore never moves it.
/// Every time the menu is shown again it reappears in front of the player.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public sealed class VrFloatingMenu : MonoBehaviour
{
    [Tooltip("Distancia de los ojos al centro del menú. El proyecto pide texto legible a 60-80 cm.")]
    [SerializeField, Range(0.4f, 2f)] private float distanceMeters = 0.8f;
    [Tooltip("Grados por debajo de la línea de los ojos; deja libre el cielo cuando el jugador mira al frente.")]
    [SerializeField, Range(-40f, 10f)] private float elevationDegrees = -20f;
    [Tooltip("El menú se queda quieto hasta que la cabeza gira más que esto respecto a él.")]
    [SerializeField, Range(30f, 180f)] private float recenterAngleDegrees = 120f;
    [SerializeField, Range(0.05f, 2f)] private float recenterSmoothSeconds = 0.25f;
    [Tooltip("Si el jugador camina más que esto, el menú se acerca de nuevo a la cabeza.")]
    [SerializeField, Range(0.05f, 2f)] private float walkToleranceMeters = 0.35f;

    // Tracking can start a few frames after the scene, so the first placement keeps snapping.
    private const float StartupSnapSeconds = 0.75f;
    private const float SettledDegrees = 1f;
    private const float SettledMeters = 0.01f;

    private Camera viewCamera;
    private VrGrabbable grabbable;
    private float yawDegrees;
    private Vector3 anchor;
    private bool turning;
    private bool walking;
    private float startupSnapSeconds;

    private static readonly List<VrFloatingMenu> Open = new List<VrFloatingMenu>();

    public float RecenterAngleDegrees => recenterAngleDegrees;

    /// <summary>
    /// True while <paramref name="head"/> looks at an open floating menu. The cards and the
    /// mission arrow step aside then: the player is using the menu, and panels behind it would
    /// show through its glass.
    /// </summary>
    public static bool IsAnyLookedAt(Transform head, float marginDegrees = 6f)
    {
        // The simulator's flat layout gives every panel its own corner of the screen, so none
        // hides another; the simulator proper behaves like the headset.
        if (head == null || VrRuntime.DesktopPreview && VrRuntime.DesktopPreviewFlat)
        {
            return false;
        }

        for (int index = 0; index < Open.Count; index++)
        {
            // Where the line of sight crosses the menu's plane, against the menu's own rectangle
            // plus the margin: the cards sit just beside the menu (VrWorldPanel), and looking at
            // one of them must not count as looking at the menu.
            RectTransform rect = (RectTransform)Open[index].transform;
            Vector3 normal = rect.forward;
            float facing = Vector3.Dot(head.forward, normal);
            if (Mathf.Abs(facing) < 1e-4f)
            {
                continue;
            }

            float distance = Vector3.Dot(rect.position - head.position, normal) / facing;
            if (distance <= 0f)
            {
                continue;
            }

            Vector3 local = rect.InverseTransformPoint(head.position + head.forward * distance);
            float margin = distance * Mathf.Tan(marginDegrees * Mathf.Deg2Rad) / Mathf.Max(1e-6f, rect.lossyScale.x);
            Rect area = rect.rect;
            if (local.x >= area.xMin - margin && local.x <= area.xMax + margin
                && local.y >= area.yMin - margin && local.y <= area.yMax + margin)
            {
                return true;
            }
        }

        return false;
    }
    public float DistanceMeters => distanceMeters;

    /// <summary>
    /// Makes the canvas a world-space panel <paramref name="widthMeters"/> wide. In the headset
    /// it also takes the Touch controller's beam through the Input System UI module.
    /// </summary>
    /// <summary>
    /// Same as <see cref="Initialize(Camera, float)"/>, <paramref name="distance"/> metres from the
    /// eyes and <paramref name="elevation"/> degrees above the line of sight (negative: below).
    /// </summary>
    public void Initialize(Camera camera, float widthMeters, float distance, float elevation)
    {
        distanceMeters = distance;
        elevationDegrees = elevation;
        Initialize(camera, widthMeters);
    }

    public void Initialize(Camera camera, float widthMeters)
    {
        viewCamera = camera != null ? camera : Camera.main;

        Canvas canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = viewCamera;

        RectTransform rect = (RectTransform)transform;
        rect.localScale = Vector3.one * (widthMeters / Mathf.Max(1f, rect.sizeDelta.x));

        CanvasScaler scaler = GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            // About one canvas unit per headset pixel at the default size and distance; twice
            // that keeps the glyphs sharp without a font atlas full of oversized letters.
            scaler.dynamicPixelsPerUnit = 2f;
        }

#if ENABLE_INPUT_SYSTEM
        if (VrRuntime.IsActive)
        {
            GraphicRaycaster screenRaycaster = GetComponent<GraphicRaycaster>();
            if (screenRaycaster != null)
            {
                // There is no mouse in the headset; the tracked raycaster below serves the beam.
                screenRaycaster.enabled = false;
            }

            if (GetComponent<TrackedDeviceRaycaster>() == null)
            {
                gameObject.AddComponent<TrackedDeviceRaycaster>();
            }
        }
#endif

        // The player may move it with the controller (VrGrabbable); it then stays where it was put.
        if (grabbable == null)
        {
            grabbable = GetComponent<VrGrabbable>();
            if (grabbable == null)
            {
                grabbable = gameObject.AddComponent<VrGrabbable>();
            }

            grabbable.Released += AdoptPlacement;
        }

        startupSnapSeconds = StartupSnapSeconds;
        PlaceInFront();
    }

    /// <summary>Takes the place the player left the menu in as its own: same direction, height and distance.</summary>
    private void AdoptPlacement(Transform head)
    {
        if (head == null)
        {
            return;
        }

        anchor = head.position;
        Vector3 offset = transform.position - anchor;
        float distance = offset.magnitude;
        if (distance < 1e-3f)
        {
            return;
        }

        distanceMeters = Mathf.Clamp(distance, 0.35f, 2.5f);
        yawDegrees = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
        elevationDegrees = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(offset.y / distance, -1f, 1f)) * Mathf.Rad2Deg, -60f, 60f);
        turning = false;
        walking = false;
        startupSnapSeconds = 0f;
        ApplyPose();
    }

    /// <summary>Puts the menu straight in front of the player at once.</summary>
    public void PlaceInFront()
    {
        if (viewCamera == null)
        {
            return;
        }

        Transform head = viewCamera.transform;
        TryGetHeadYaw(head.rotation, out yawDegrees);
        anchor = head.position;
        turning = false;
        walking = false;
        ApplyPose();
    }

    private void OnEnable()
    {
        Open.Add(this);
        // Reopening the menu always brings it back in front of the player.
        PlaceInFront();
    }

    private void OnDisable()
    {
        Open.Remove(this);
    }

    private void LateUpdate()
    {
        Step(Time.unscaledDeltaTime);
    }

    /// <summary>Advances the follow behaviour by one frame of <paramref name="deltaSeconds"/>.</summary>
    public void Step(float deltaSeconds)
    {
        if (viewCamera == null || grabbable != null && grabbable.IsHeld)
        {
            return;
        }

        if (startupSnapSeconds > 0f)
        {
            startupSnapSeconds -= deltaSeconds;
            PlaceInFront();
            return;
        }

        Transform head = viewCamera.transform;
        float blend = 1f - Mathf.Exp(-Mathf.Max(0f, deltaSeconds) / recenterSmoothSeconds);

        if (TryGetHeadYaw(head.rotation, out float headYaw))
        {
            if (!turning && ShouldRecenter(yawDegrees, headYaw, recenterAngleDegrees))
            {
                turning = true;
            }

            if (turning)
            {
                // Around the vertical only, along the shorter way, so it never swings overhead.
                yawDegrees = Mathf.LerpAngle(yawDegrees, headYaw, blend);
                turning = Mathf.Abs(Mathf.DeltaAngle(yawDegrees, headYaw)) > SettledDegrees;
            }
        }

        Vector3 headPosition = head.position;
        if (!walking && (headPosition - anchor).sqrMagnitude > walkToleranceMeters * walkToleranceMeters)
        {
            walking = true;
        }

        if (walking)
        {
            anchor = Vector3.Lerp(anchor, headPosition, blend);
            walking = (headPosition - anchor).sqrMagnitude > SettledMeters * SettledMeters;
        }

        ApplyPose();
    }

    private void ApplyPose()
    {
        Vector3 direction = Quaternion.Euler(-elevationDegrees, yawDegrees, 0f) * Vector3.forward;
        Vector3 position = anchor + direction * distanceMeters;
        // Turned towards the eyes, so the panel tilts back slightly and reads without skew.
        Vector3 facing = position - viewCamera.transform.position;
        if (facing.sqrMagnitude < 1e-6f)
        {
            facing = direction;
        }

        transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing, Vector3.up));
    }

    /// <summary>
    /// True when the head faces more than <paramref name="limitDegrees"/> away from the menu
    /// around the vertical axis.
    /// </summary>
    public static bool ShouldRecenter(float menuYawDegrees, float headYawDegrees, float limitDegrees)
    {
        return Mathf.Abs(Mathf.DeltaAngle(menuYawDegrees, headYawDegrees)) > limitDegrees;
    }

    /// <summary>
    /// Compass direction the body faces, in degrees around the vertical. It is taken from the
    /// head's right vector, which stays level when the player looks up or down; the forward
    /// vector's horizontal part shrinks to nothing at the zenith and would spin wildly there.
    /// </summary>
    public static bool TryGetHeadYaw(Quaternion headRotation, out float yawDegrees)
    {
        Vector3 facing = Vector3.Cross(headRotation * Vector3.right, Vector3.up);
        if (facing.sqrMagnitude < 0.04f)
        {
            // Head rolled onto one side: the view direction is the better guess.
            facing = headRotation * Vector3.forward;
            facing.y = 0f;
        }

        if (facing.sqrMagnitude < 1e-6f)
        {
            yawDegrees = 0f;
            return false;
        }

        yawDegrees = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
        return true;
    }
}
