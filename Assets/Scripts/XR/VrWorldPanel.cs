using UnityEngine;

/// <summary>
/// A headset card that lives in the room, like the floating menu (<see cref="VrFloatingMenu"/>):
/// below the line of sight and beside the menu, fixed in the world. It stays put while the
/// player looks around (above all up at the sky, where the controller's beam points, so the beam
/// never runs into it) and only comes back when the body turns more than
/// <see cref="recenterAngleDegrees"/> or the player walks away. The player can move it with the
/// controller (<see cref="VrGrabbable"/>); it keeps that place relative to the player.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrWorldPanel : MonoBehaviour
{
    private const float SettledDegrees = 1f;
    private const float SettledMeters = 0.01f;

    [Tooltip("Grados a la derecha (positivo) o izquierda (negativo) de hacia donde mira el cuerpo.")]
    [SerializeField, Range(-90f, 90f)] private float yawOffsetDegrees = 32f;
    [Tooltip("Grados por debajo (negativo) de la línea de los ojos.")]
    [SerializeField, Range(-60f, 20f)] private float elevationDegrees = -28f;
    [SerializeField, Range(0.35f, 2.5f)] private float distanceMeters = 0.95f;
    [Tooltip("La tarjeta se queda quieta hasta que el cuerpo gira más que esto respecto a ella.")]
    [SerializeField, Range(30f, 180f)] private float recenterAngleDegrees = 120f;
    [SerializeField, Range(0.05f, 2f)] private float recenterSmoothSeconds = 0.25f;
    [SerializeField, Range(0.05f, 2f)] private float walkToleranceMeters = 0.35f;

    private Transform head;
    private VrGrabbable grabbable;
    private float headingYaw;
    private Vector3 anchor;
    private bool hasPose;
    private bool turning;
    private bool walking;
    private bool reappeared;

    public void Initialize(Transform viewHead, float yawOffset, float elevation, float distance)
    {
        head = viewHead;
        yawOffsetDegrees = yawOffset;
        elevationDegrees = elevation;
        distanceMeters = distance;
        hasPose = false;
        if (grabbable != null)
        {
            grabbable.Released -= AdoptPlacement;
        }

        grabbable = GetComponent<VrGrabbable>();
        if (grabbable != null)
        {
            grabbable.Released += AdoptPlacement;
        }
    }

    /// <summary>Puts the card back at its place beside the player on the next frame.</summary>
    public void Snap()
    {
        hasPose = false;
    }

    private void OnEnable()
    {
        reappeared = true;
    }

    private void OnDestroy()
    {
        if (grabbable != null)
        {
            grabbable.Released -= AdoptPlacement;
        }
    }

    /// <summary>Takes the place the player left the card in: same direction, height and distance from the eyes.</summary>
    private void AdoptPlacement(Transform releasingHead)
    {
        if (head == null)
        {
            return;
        }

        Vector3 offset = transform.position - head.position;
        float distance = offset.magnitude;
        if (distance < 1e-3f)
        {
            return;
        }

        anchor = head.position;
        distanceMeters = Mathf.Clamp(distance, 0.35f, 2.5f);
        elevationDegrees = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(offset.y / distance, -1f, 1f)) * Mathf.Rad2Deg, -60f, 20f);
        yawOffsetDegrees = Mathf.DeltaAngle(headingYaw, Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg);
        turning = false;
        walking = false;
        hasPose = true;
    }

    private void LateUpdate()
    {
        Step(Time.unscaledDeltaTime);
    }

    /// <summary>Advances the placement by one frame of <paramref name="deltaSeconds"/>.</summary>
    public void Step(float deltaSeconds)
    {
        if (head == null || grabbable != null && grabbable.IsHeld)
        {
            return;
        }

        float blend = 1f - Mathf.Exp(-Mathf.Max(0f, deltaSeconds) / recenterSmoothSeconds);
        bool hasHeadYaw = VrFloatingMenu.TryGetHeadYaw(head.rotation, out float headYaw);
        if (reappeared)
        {
            // Shown again after the player turned away: it appears at its place at once instead
            // of gliding in from behind.
            reappeared = false;
            if (hasPose && hasHeadYaw && VrFloatingMenu.ShouldRecenter(headingYaw, headYaw, recenterAngleDegrees))
            {
                hasPose = false;
            }
        }

        if (!hasPose)
        {
            if (hasHeadYaw)
            {
                headingYaw = headYaw;
            }

            anchor = head.position;
            turning = false;
            walking = false;
            hasPose = true;
        }
        else
        {
            if (hasHeadYaw)
            {
                if (!turning && VrFloatingMenu.ShouldRecenter(headingYaw, headYaw, recenterAngleDegrees))
                {
                    turning = true;
                }

                if (turning)
                {
                    headingYaw = Mathf.LerpAngle(headingYaw, headYaw, blend);
                    turning = Mathf.Abs(Mathf.DeltaAngle(headingYaw, headYaw)) > SettledDegrees;
                }
            }

            if (!walking && (head.position - anchor).sqrMagnitude > walkToleranceMeters * walkToleranceMeters)
            {
                walking = true;
            }

            if (walking)
            {
                anchor = Vector3.Lerp(anchor, head.position, blend);
                walking = (head.position - anchor).sqrMagnitude > SettledMeters * SettledMeters;
            }
        }

        Vector3 direction = Quaternion.Euler(-elevationDegrees, headingYaw + yawOffsetDegrees, 0f) * Vector3.forward;
        Vector3 position = anchor + direction * distanceMeters;
        transform.SetPositionAndRotation(position, VrPanelPose.FacingRotation(position, head));
    }
}
