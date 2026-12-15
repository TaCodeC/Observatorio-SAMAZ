// Distance fields shared by the panel shaders (UiGalaxyPanel, UiPaper). Every function works in
// the card's own canvas units and returns a signed distance: negative inside, positive outside.
#ifndef OBSERVATORIO_UI_SHAPES_INCLUDED
#define OBSERVATORIO_UI_SHAPES_INCLUDED

// UiPanelShape writes this number into TEXCOORD3.z. A canvas that does not pass the extra
// channels hands the shader other data there (another stream, or nothing), never this marker.
#define UI_SHAPE_MARKER 7919.0

bool UiShaped(float4 shapeB)
{
    return abs(shapeB.z - UI_SHAPE_MARKER) < 0.5;
}

float UiHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

// A box of half size b with corner radii r = (top right, bottom right, top left, bottom left).
float UiRoundBox(float2 p, float2 b, float4 r)
{
    r.xy = p.x > 0.0 ? r.xy : r.zw;
    r.x = p.y > 0.0 ? r.x : r.y;
    r.x = min(r.x, min(b.x, b.y));
    float2 q = abs(p) - b + r.x;
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r.x;
}

// Union of two shapes with a rounded fillet of size k where they meet.
float UiSmoothUnion(float a, float b, float k)
{
    float h = max(k - abs(a - b), 0.0) / max(k, 1e-4);
    return min(a, b) - h * h * k * 0.25;
}

float UiTriangle(float2 p, float2 p0, float2 p1, float2 p2)
{
    float2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
    float2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
    float2 pq0 = v0 - e0 * saturate(dot(v0, e0) / dot(e0, e0));
    float2 pq1 = v1 - e1 * saturate(dot(v1, e1) / dot(e1, e1));
    float2 pq2 = v2 - e2 * saturate(dot(v2, e2) / dot(e2, e2));
    float s = sign(e0.x * e2.y - e0.y * e2.x);
    float2 d = min(min(float2(dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                       float2(dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                       float2(dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
    return -sqrt(d.x) * sign(d.y);
}

// How much of a pixel (px card units wide) lies inside a shape at distance d.
float UiInside(float d, float px)
{
    return saturate(0.5 - d / px);
}

// Size of one screen pixel in card units, for antialiased edges.
float UiPixel(float2 p)
{
    return max(length(float2(ddx(p.x), ddy(p.x))), 1e-4);
}

// A shooting star running around a shape's edge: the head goes once around every period
// seconds with a fading tail, on a faint line along the whole edge. d is the shape's distance,
// p the position from its centre, halfSize its half size.
float UiEdgeComet(float d, float2 p, float2 halfSize, float time, float px)
{
    float band = saturate(1.0 - abs(d + 2.0) / (2.5 + px));
    // Position around the edge, 0..1, from the angle in the box's own proportions.
    float around = atan2(p.y / max(halfSize.y, 1.0), p.x / max(halfSize.x, 1.0)) / 6.2831853 + 0.5;
    float behind = frac(time / 7.0 - around);
    float tail = pow(saturate(1.0 - behind / 0.16), 3.0);
    return band * (0.07 + 0.93 * tail);
}

#endif
