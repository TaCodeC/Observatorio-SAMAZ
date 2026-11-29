using UnityEngine;

/// <summary>
/// Lets a world-space panel rest while the head moves a little and glide back once the view has
/// drifted <see cref="FollowAngleDegrees"/> away, the comfortable compromise between text locked
/// to the head and text left behind.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrLazyFollow : MonoBehaviour
{
    [SerializeField] private Vector2 offsetMeters = new Vector2(0.42f, -0.2f);
    [SerializeField, Range(0.4f, 3f)] private float distanceMeters = 1.1f;
    [SerializeField, Range(0f, 60f)] private float followAngleDegrees = 22f;
    [SerializeField, Range(0.5f, 12f)] private float followSpeed = 4f;

    private Transform head;
    private bool following;
    private bool hasPose;
    private VrGrabbable grabbable;

    public float FollowAngleDegrees => followAngleDegrees;

    public void Initialize(Transform viewHead, Vector2 offset, float distance, float followAngle = 22f)
    {
        head = viewHead;
        offsetMeters = offset;
        distanceMeters = distance;
        followAngleDegrees = followAngle;
        hasPose = false;
        // A panel the player can move (it has a VrGrabbable) keeps following from where it is left.
        grabbable = GetComponent<VrGrabbable>();
        if (grabbable != null)
        {
            grabbable.Released -= AdoptPlacement;
            grabbable.Released += AdoptPlacement;
        }
    }

    private void AdoptPlacement(Transform releasingHead)
    {
        if (head == null)
        {
            return;
        }

        VrGrabbable.ViewOffset(transform.position, head, out offsetMeters, out distanceMeters);
        hasPose = true;
        following = false;
    }

    /// <summary>Puts the panel at its place in front of the eyes on the next frame.</summary>
    public void Snap()
    {
        hasPose = false;
    }

    private void OnEnable()
    {
        hasPose = false;
    }

    private void LateUpdate()
    {
        if (head == null || grabbable != null && grabbable.IsHeld)
        {
            return;
        }

        Vector3 desired = VrPanelPose.PositionInView(head, offsetMeters, distanceMeters);
        Transform panel = transform;
        if (!hasPose)
        {
            panel.position = desired;
            hasPose = true;
            following = false;
        }
        else
        {
            float angle = Vector3.Angle(panel.position - head.position, desired - head.position);
            if (angle > followAngleDegrees)
            {
                following = true;
            }

            if (following)
            {
                panel.position = Vector3.Lerp(panel.position, desired, 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime));
                following = angle > 1.5f;
            }
        }

        panel.rotation = VrPanelPose.FacingRotation(panel.position, head);
    }
}
