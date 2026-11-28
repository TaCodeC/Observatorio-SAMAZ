using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds flat ribbons along great-circle arcs of the star dome, in coordinates relative to the
/// sky centre, for the Observatorio/ConstellationGuideURP shader: uv.x runs across the ribbon (for
/// its soft edges) and the vertex colour carries each piece's tint and opacity. Same construction
/// as the tracing game's guide lines (ConstellationDrawingController).
/// </summary>
public static class SkyRibbon
{
    /// <summary>
    /// Appends the arc from <paramref name="from"/> towards <paramref name="to"/> (unit directions),
    /// stopping at <paramref name="fraction"/> of the way, at <paramref name="radius"/> from the
    /// sky centre and <paramref name="width"/> wide.
    /// </summary>
    public static void AppendArc(
        List<Vector3> vertices,
        List<Vector2> uvs,
        List<Color> colors,
        List<int> triangles,
        Vector3 from,
        Vector3 to,
        float radius,
        float width,
        Color color,
        float fraction = 1f,
        float maxStepDegrees = 2.5f)
    {
        float dot = Mathf.Clamp(Vector3.Dot(from, to), -1f, 1f);
        float arcDegrees = Mathf.Acos(dot) * Mathf.Rad2Deg * Mathf.Clamp01(fraction);
        if (arcDegrees <= 0.0001f)
        {
            return;
        }

        Vector3 axis = Vector3.Cross(from, to);
        if (axis.sqrMagnitude <= 1e-7f)
        {
            axis = Vector3.Cross(from, Mathf.Abs(from.y) < 0.9f ? Vector3.up : Vector3.right);
        }

        axis.Normalize();
        // The rotation axis is perpendicular to the whole arc, so offsetting along it gives a
        // ribbon of constant width as seen from the centre of the dome.
        Vector3 side = axis * (width * 0.5f);
        int steps = Mathf.Max(1, Mathf.CeilToInt(arcDegrees / Mathf.Max(0.25f, maxStepDegrees)));
        int first = vertices.Count;
        for (int step = 0; step <= steps; step++)
        {
            float along = step / (float)steps;
            Vector3 centre = (Quaternion.AngleAxis(arcDegrees * along, axis) * from).normalized * radius;
            vertices.Add(centre + side);
            uvs.Add(new Vector2(0f, along));
            colors.Add(color);
            vertices.Add(centre - side);
            uvs.Add(new Vector2(1f, along));
            colors.Add(color);
        }

        for (int step = 0; step < steps; step++)
        {
            int current = first + step * 2;
            triangles.Add(current);
            triangles.Add(current + 2);
            triangles.Add(current + 3);
            triangles.Add(current);
            triangles.Add(current + 3);
            triangles.Add(current + 1);
        }
    }

    /// <summary>Appends a circle of <paramref name="radiusDegrees"/> around <paramref name="centre"/>.</summary>
    public static void AppendCircle(
        List<Vector3> vertices,
        List<Vector2> uvs,
        List<Color> colors,
        List<int> triangles,
        Vector3 centre,
        float radiusDegrees,
        float radius,
        float width,
        Color color,
        int segments = 24)
    {
        Vector3 axis = Vector3.Cross(centre, Mathf.Abs(centre.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 start = Quaternion.AngleAxis(radiusDegrees, axis) * centre;
        Vector3 previous = start;
        for (int segment = 1; segment <= segments; segment++)
        {
            Vector3 next = Quaternion.AngleAxis(360f * segment / segments, centre) * start;
            AppendArc(vertices, uvs, colors, triangles, previous.normalized, next.normalized, radius, width, color);
            previous = next;
        }
    }
}
