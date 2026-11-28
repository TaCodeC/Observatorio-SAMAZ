using UnityEngine;

/// <summary>
/// Placement rules shared by the headset's floating panels.
/// </summary>
public static class VrPanelPose
{
    /// <summary>
    /// Rotation that turns a panel at <paramref name="panelPosition"/> towards the eyes and keeps
    /// it level with the horizon, so tilting the head never rolls the text. Near the zenith or the
    /// nadir the horizon gives no "up", and the head's own up vector is used instead.
    /// </summary>
    public static Quaternion FacingRotation(Vector3 panelPosition, Transform head)
    {
        Vector3 facing = panelPosition - head.position;
        if (facing.sqrMagnitude < 1e-6f)
        {
            facing = head.forward;
        }

        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, facing);
        if (up.sqrMagnitude < 0.05f)
        {
            up = Vector3.ProjectOnPlane(head.up, facing);
        }

        return Quaternion.LookRotation(facing, up.sqrMagnitude > 1e-6f ? up : Vector3.up);
    }

    /// <summary>
    /// Where a panel offset by <paramref name="offsetMeters"/> (right, up) sits
    /// <paramref name="distanceMeters"/> in front of the eyes. The offset follows the head's yaw
    /// and pitch but not its roll, so the panel never swings when the head tilts.
    /// </summary>
    public static Vector3 PositionInView(Transform head, Vector2 offsetMeters, float distanceMeters)
    {
        Vector3 forward = head.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude < 0.04f)
        {
            // Looking almost straight up or down: the head's own right axis is the only one left.
            right = head.right;
        }

        right.Normalize();
        Vector3 up = Vector3.Cross(forward, right).normalized;
        return head.position + forward * distanceMeters + right * offsetMeters.x + up * offsetMeters.y;
    }
}
