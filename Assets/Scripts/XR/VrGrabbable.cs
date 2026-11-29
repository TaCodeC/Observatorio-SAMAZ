using System;
using UnityEngine;

/// <summary>
/// A headset panel the player can move: point the controller's beam at it, hold the grip, move
/// the hand, let go. While held the panel rides the beam at the distance it was grabbed, turned to
/// the eyes and level with the horizon; its own placement (VrFloatingMenu, VrLazyFollow, the
/// constellation card) pauses meanwhile and, on release, takes the new place as its own
/// (<see cref="Released"/>). VrRigController drives it.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrGrabbable : MonoBehaviour
{
    private const float MinimumDistanceMeters = 0.35f;
    private const float MaximumDistanceMeters = 2.5f;

    private Vector3 grabOffset;
    private float grabDistance;

    /// <summary>True while a hand holds the panel.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>Raised when the panel is let go, with the eyes that placed it.</summary>
    public event Action<Transform> Released;

    /// <summary>Starts holding the panel where <paramref name="ray"/> hits it, <paramref name="distance"/> metres along.</summary>
    public void BeginGrab(Ray ray, float distance)
    {
        grabDistance = Mathf.Clamp(distance, MinimumDistanceMeters, MaximumDistanceMeters);
        grabOffset = transform.position - ray.GetPoint(grabDistance);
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
        Vector3 position = ray.GetPoint(grabDistance) + grabOffset;
        transform.SetPositionAndRotation(position, head != null ? VrPanelPose.FacingRotation(position, head) : transform.rotation);
    }

    public void EndGrab(Transform head)
    {
        if (!IsHeld)
        {
            return;
        }

        IsHeld = false;
        Released?.Invoke(head);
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
