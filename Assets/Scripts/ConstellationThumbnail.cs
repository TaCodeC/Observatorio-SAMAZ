using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A constellation in a box: the figure's lines and stars drawn flat inside a UI rectangle, the
/// way it looks on the sky right now (up is towards the zenith), so a child can match the picture
/// with what is overhead. Bigger dots are brighter stars; one star can be marked in a colour of
/// its own (the one a mission asks for; the palette's second colour in a framed box). Clusters drawn as rings (the Pleiades) get their circle. One mesh, the
/// default UI shader; refresh with <see cref="Show"/> when the figure or the hour changes.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ConstellationThumbnail : MaskableGraphic
{
    private const int DotSegments = 14;

    [SerializeField] private Color lineColor = new Color(0.86f, 0.84f, 1f, 0.75f);
    [SerializeField] private Color starColor = new Color(1f, 0.98f, 0.92f, 1f);
    [SerializeField] private Color highlightColor = new Color(1f, 0.79f, 0.2f, 1f);
    [SerializeField, Min(0.5f)] private float lineWidth = 3.5f;
    [SerializeField, Range(0f, 0.4f)] private float margin = 0.12f;

    private readonly List<Vector2> points = new List<Vector2>();
    private readonly List<float> magnitudes = new List<float>();
    private readonly List<int> hipIds = new List<int>();
    private readonly List<Vector2Int> segments = new List<Vector2Int>();
    private readonly List<Vector3> ringCircles = new List<Vector3>();
    private int highlightHipId;

    public bool HasFigure => points.Count > 0;

    /// <summary>
    /// Draws figure <paramref name="code"/> (an IAU code or a cultural figure such as
    /// "Mex-Tianquiztli") with the stars of <paramref name="vault"/>. False when the figure or its
    /// stars are unknown; the box then stays empty.
    /// </summary>
    public bool Show(string code, StellarVaultRenderer vault, int highlightHipId = 0)
    {
        points.Clear();
        magnitudes.Clear();
        hipIds.Clear();
        segments.Clear();
        ringCircles.Clear();
        this.highlightHipId = highlightHipId;
        bool shown = Build(code, vault);
        SetVerticesDirty();
        return shown;
    }

    private bool Build(string code, StellarVaultRenderer vault)
    {
        if (vault == null || string.IsNullOrWhiteSpace(code)
            || !ConstellationLineCatalogLoader.TryLoad(SkyCultureController.LineCatalogPathFor(code.Trim()), out ConstellationLineCatalog catalog, out _)
            || !catalog.TryGetFigure(code.Trim(), out ConstellationLineFigure figure))
        {
            return false;
        }

        Dictionary<int, int> indexOf = new Dictionary<int, int>();
        List<Vector3> directions = new List<Vector3>();
        int Add(int hipId)
        {
            if (indexOf.TryGetValue(hipId, out int existing))
            {
                return existing;
            }

            if (!vault.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo star) || star.Direction.sqrMagnitude < 1e-6f)
            {
                return -1;
            }

            indexOf[hipId] = directions.Count;
            directions.Add(star.Direction.normalized);
            magnitudes.Add(star.Magnitude);
            hipIds.Add(hipId);
            return directions.Count - 1;
        }

        foreach (ConstellationLinePath path in figure.Polylines)
        {
            for (int index = 1; index < path.HipIds.Count; index++)
            {
                int a = Add(path.HipIds[index - 1]);
                int b = Add(path.HipIds[index]);
                if (a >= 0 && b >= 0 && a != b)
                {
                    segments.Add(new Vector2Int(a, b));
                }
            }
        }

        List<(List<int> members, float radius)> rings = new List<(List<int>, float)>();
        foreach (ConstellationLineRing ring in figure.Rings)
        {
            List<int> members = new List<int>();
            foreach (int hipId in ring.HipIds)
            {
                int member = Add(hipId);
                if (member >= 0)
                {
                    members.Add(member);
                }
            }

            rings.Add((members, ring.radiusDegrees));
        }

        if (directions.Count == 0)
        {
            return false;
        }

        // A flat view centred on the figure, up towards the zenith (gnomonic projection).
        Vector3 centre = Vector3.zero;
        foreach (Vector3 direction in directions)
        {
            centre += direction;
        }

        centre.Normalize();
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, centre);
        if (up.sqrMagnitude < 1e-4f)
        {
            up = Vector3.ProjectOnPlane(Vector3.forward, centre);
        }

        up.Normalize();
        Vector3 right = Vector3.Cross(up, centre).normalized;
        foreach (Vector3 direction in directions)
        {
            float depth = Mathf.Max(0.05f, Vector3.Dot(direction, centre));
            points.Add(new Vector2(Vector3.Dot(direction, right), Vector3.Dot(direction, up)) / depth);
        }

        foreach ((List<int> members, float radius) in rings)
        {
            if (members.Count == 0)
            {
                continue;
            }

            Vector2 middle = Vector2.zero;
            foreach (int member in members)
            {
                middle += points[member];
            }

            middle /= members.Count;
            ringCircles.Add(new Vector3(middle.x, middle.y, Mathf.Tan(radius * Mathf.Deg2Rad)));
        }

        return true;
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (points.Count == 0)
        {
            return;
        }

        // Fit the figure, rings included, inside the box with a margin, keeping its proportions.
        Vector2 min = points[0];
        Vector2 max = points[0];
        foreach (Vector2 point in points)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        foreach (Vector3 circle in ringCircles)
        {
            min = Vector2.Min(min, new Vector2(circle.x - circle.z, circle.y - circle.z));
            max = Vector2.Max(max, new Vector2(circle.x + circle.z, circle.y + circle.z));
        }

        Rect box = rectTransform.rect;
        float usable = Mathf.Min(box.width, box.height) * (1f - margin * 2f);
        Vector2 extent = max - min;
        float scale = usable / Mathf.Max(1e-5f, Mathf.Max(extent.x, extent.y));
        Vector2 figureMiddle = (min + max) * 0.5f;
        Vector2 Map(Vector2 point) => box.center + (point - figureMiddle) * scale;

        Color32 line = lineColor * color;
        foreach (Vector2Int segment in segments)
        {
            AddLine(vh, Map(points[segment.x]), Map(points[segment.y]), lineWidth, line);
        }

        foreach (Vector3 circle in ringCircles)
        {
            Vector2 middle = Map(new Vector2(circle.x, circle.y));
            float radius = Mathf.Max(8f, circle.z * scale);
            Vector2 previous = middle + new Vector2(radius, 0f);
            for (int step = 1; step <= 36; step++)
            {
                float angle = step * Mathf.PI * 2f / 36f;
                Vector2 next = middle + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                AddLine(vh, previous, next, lineWidth, line);
                previous = next;
            }
        }

        float unit = Mathf.Min(box.width, box.height) / 100f;
        for (int index = 0; index < points.Count; index++)
        {
            // Brighter stars, bigger dots: from magnitude −1 (big) to 6 (a speck).
            float radius = Mathf.Lerp(4.2f, 1.4f, Mathf.InverseLerp(-1f, 6f, magnitudes[index])) * unit;
            bool marked = hipIds[index] == highlightHipId;
            Vector2 position = Map(points[index]);
            if (marked)
            {
                AddDisc(vh, position, radius + 3.2f * unit, highlightColor * new Color(1f, 1f, 1f, 0.35f) * color);
                AddDisc(vh, position, radius + 1.2f * unit, highlightColor * color);
            }
            else
            {
                AddDisc(vh, position, radius, starColor * color);
            }
        }
    }

    private static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float width, Color32 colour)
    {
        Vector2 along = b - a;
        if (along.sqrMagnitude < 1e-4f)
        {
            return;
        }

        Vector2 side = new Vector2(-along.y, along.x).normalized * (width * 0.5f);
        int start = vh.currentVertCount;
        vh.AddVert(a - side, colour, Vector4.zero);
        vh.AddVert(a + side, colour, Vector4.zero);
        vh.AddVert(b + side, colour, Vector4.zero);
        vh.AddVert(b - side, colour, Vector4.zero);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start, start + 2, start + 3);
    }

    private static void AddDisc(VertexHelper vh, Vector2 centre, float radius, Color32 colour)
    {
        int start = vh.currentVertCount;
        vh.AddVert(centre, colour, Vector4.zero);
        for (int step = 0; step <= DotSegments; step++)
        {
            float angle = step * Mathf.PI * 2f / DotSegments;
            vh.AddVert(centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, colour, Vector4.zero);
        }

        for (int step = 0; step < DotSegments; step++)
        {
            vh.AddTriangle(start, start + 1 + step, start + 2 + step);
        }
    }

    /// <summary>
    /// A framed box holding a thumbnail: a dark inset with a thin accent border, the figure inside.
    /// Returns the thumbnail; the frame is its parent.
    /// </summary>
    public static ConstellationThumbnail CreateFramed(Transform parent, float size)
    {
        GameObject frameObject = new GameObject("Constellation Frame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        frameObject.transform.SetParent(parent, false);
        RectTransform frame = (RectTransform)frameObject.transform;
        frame.sizeDelta = new Vector2(size, size);
        Image border = frameObject.GetComponent<Image>();
        UiTheme.MakeRounded(border, size * 0.14f);
        border.color = new Color(UiTheme.Accent.r, UiTheme.Accent.g, UiTheme.Accent.b, 0.85f);
        border.raycastTarget = false;

        GameObject wellObject = new GameObject("Box", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        wellObject.transform.SetParent(frame, false);
        RectTransform well = (RectTransform)wellObject.transform;
        well.anchorMin = Vector2.zero;
        well.anchorMax = Vector2.one;
        float borderWidth = Mathf.Max(3f, size * 0.022f);
        well.offsetMin = new Vector2(borderWidth, borderWidth);
        well.offsetMax = new Vector2(-borderWidth, -borderWidth);
        Image wellImage = wellObject.GetComponent<Image>();
        UiTheme.MakeRounded(wellImage, size * 0.12f);
        // Opaque, or the accent border behind it tints the box.
        Color deep = UiTheme.InsetFill;
        deep.a = 1f;
        wellImage.color = deep;
        wellImage.raycastTarget = false;

        GameObject figureObject = new GameObject("Figure", typeof(RectTransform), typeof(CanvasRenderer), typeof(ConstellationThumbnail));
        figureObject.transform.SetParent(well, false);
        RectTransform figureRect = (RectTransform)figureObject.transform;
        figureRect.anchorMin = Vector2.zero;
        figureRect.anchorMax = Vector2.one;
        figureRect.offsetMin = Vector2.zero;
        figureRect.offsetMax = Vector2.zero;
        ConstellationThumbnail thumbnail = figureObject.GetComponent<ConstellationThumbnail>();
        thumbnail.raycastTarget = false;
        // The star a mission asks for stands out from the white stars and the accent border.
        thumbnail.highlightColor = UiTheme.Second;
        return thumbnail;
    }
}
