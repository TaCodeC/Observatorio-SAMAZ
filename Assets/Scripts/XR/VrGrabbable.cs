using System;
using UnityEngine;

/// <summary>
/// A headset panel the player can move: point the controller's beam at it, hold the grip, move
/// the hand, let go. While held the panel follows the beam at the distance it was grabbed, turned
/// to the eyes and level with the horizon; it trails the beam by a critically damped spring
/// (<see cref="FollowSeconds"/>) instead of riding it rigidly, which had every tremor of the hand,
/// multiplied by the panel's distance, shake it mechanically, and after release it glides to a
/// stop. Its own placement (VrFloatingMenu, VrWorldPanel, the constellation card) pauses until
/// then and takes the new place as its own (<see cref="Released"/>). VrRigController drives it.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrGrabbable : MonoBehaviour
{
    private const float MinimumDistanceMeters = 0.35f;
    private const float MaximumDistanceMeters = 2.5f;
    // Time for the panel to catch up with the beam (SmoothDamp), and for its turn to the eyes.
    private const float FollowSeconds = 0.09f;
    private const float TurnSeconds = 0.08f;
    // Longest glide after release before the panel is placed where the beam left it.
    private const float SettleSeconds = 0.4f;

    private Vector3 grabOffset;
    private float grabDistance;
    private Vector3 targetPosition;
    private Vector3 velocity;
    private Transform releasingHead;
    private bool settling;
    private float settleElapsed;

    /// <summary>True while a hand holds the panel and while it glides to a stop after release.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>Raised when the panel is let go, with the eyes that placed it.</summary>
    public event Action<Transform> Released;

    /// <summary>Starts holding the panel where <paramref name="ray"/> hits it, <paramref name="distance"/> metres along.</summary>
    public void BeginGrab(Ray ray, float distance)
    {
        grabDistance = Mathf.Clamp(distance, MinimumDistanceMeters, MaximumDistanceMeters);
        grabOffset = transform.position - ray.GetPoint(grabDistance);
        targetPosition = transform.position;
        if (!settling)
        {
            velocity = Vector3.zero;
        }

        // Caught again while it glides: it keeps its momentum and stays in the hand.
        settling = false;
        IsHeld = true;
    }

    /// <summary>Moves the held panel with the beam; <paramref name="push"/> (−1 to 1) brings it nearer or farther.</summary>
    public void UpdateGrab(Ray ray, Transform head, float push = 0f)
    {
        if (!IsHeld)
        {
            return;
        }

        grabDistance = Mathf.Clamp(grabDistance + push * Time.unscaledDeltaTime * 0.8f, MinimumDistanceMeters, MaximumDistanceMeters);
        targetPosition = ray.GetPoint(grabDistance) + grabOffset;
        MoveTowardsTarget(head, Time.unscaledDeltaTime);
    }

    /// <summary>Lets go: the panel glides to where the beam left it, then <see cref="Released"/> is raised.</summary>
    public void EndGrab(Transform head)
    {
        if (!IsHeld || settling)
        {
            return;
        }

        releasingHead = head;
        settling = true;
        settleElapsed = 0f;
        if (!isActiveAndEnabled)
        {
            FinishRelease();
        }
    }

    private void LateUpdate()
    {
        if (!settling)
        {
            return;
        }

        float deltaSeconds = Time.unscaledDeltaTime;
        settleElapsed += deltaSeconds;
        MoveTowardsTarget(releasingHead, deltaSeconds);
        if (settleElapsed >= SettleSeconds
            || (transform.position - targetPosition).sqrMagnitude < 1e-6f && velocity.sqrMagnitude < 1e-4f)
        {
            FinishRelease();
        }
    }

    private void OnDisable()
    {
        if (settling)
        {
            FinishRelease();
        }
    }

    private void FinishRelease()
    {
        Quaternion rotation = releasingHead != null ? VrPanelPose.FacingRotation(targetPosition, releasingHead) : transform.rotation;
        transform.SetPositionAndRotation(targetPosition, rotation);
        velocity = Vector3.zero;
        settling = false;
        IsHeld = false;
        Released?.Invoke(releasingHead);
    }

    private void MoveTowardsTarget(Transform head, float deltaSeconds)
    {
        if (deltaSeconds <= 0f)
        {
            return;
        }

        Vector3 position = Vector3.SmoothDamp(transform.position, targetPosition, ref velocity, FollowSeconds, Mathf.Infinity, deltaSeconds);
        Quaternion facing = head != null ? VrPanelPose.FacingRotation(position, head) : transform.rotation;
        float turnBlend = 1f - Mathf.Exp(-deltaSeconds / TurnSeconds);
        transform.SetPositionAndRotation(position, Quaternion.Slerp(transform.rotation, facing, turnBlend));
    }

    /// <summary>
    /// Where the panel sits in the view of <paramref name="head"/>, in the terms of
    /// <see cref="VrPanelPose.PositionInView"/>: metres right and up, and metres ahead.
    /// </summary>
    public static void ViewOffset(Vector3 position, Transform head, out Vector2 offset, out float distance)
    {
        Vector3 forward = head.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude < 0.04f)
        {
            right = head.right;
        }

        right.Normalize();
        Vector3 up = Vector3.Cross(forward, right).normalized;
        Vector3 relative = position - head.position;
        offset = new Vector2(Vector3.Dot(relative, right), Vector3.Dot(relative, up));
        distance = Mathf.Max(MinimumDistanceMeters, Vector3.Dot(relative, forward));
    }
}
