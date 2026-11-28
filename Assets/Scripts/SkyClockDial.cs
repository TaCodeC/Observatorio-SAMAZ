using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// A 24-hour sky clock for children. The ring is the whole day at the chosen place and date,
/// painted with the colour of the sky at each moment (blue while the Sun is up, orange at sunset,
/// violet in twilight, deep blue at night), so the length of day and night can be seen at a
/// glance. Midnight is at the bottom and noon at the top, and the hours run clockwise, so the Sun
/// knob climbs the left side in the morning and goes down the right side in the afternoon, the
/// way the real Sun crosses the sky. Pressing or dragging on the ring (mouse or the controller's
/// beam) picks an hour. Everything is drawn as one mesh with the default UI shader.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class SkyClockDial : MaskableGraphic, IPointerDownHandler, IBeginDragHandler, IDragHandler, ICanvasRaycastFilter
{
    /// <summary>Colour samples around the ring, one every 15 minutes.</summary>
    public const int Samples = 96;

    private const int CenterSegments = 64;
    private const float PickToleranceUnits = 26f;

    [SerializeField, Min(10f)] private float ringThickness = 54f;
    [SerializeField, Min(10f)] private float centerRadius = 92f;

    private readonly Color32[] ringColors = new Color32[Samples];
    private Color32 centerColor = new Color32(18, 23, 53, 255);
    private RectTransform knob;
    private Image knobFill;
    private Text centerLabel;
    private float shownHour = -1f;

    /// <summary>Raised with the hour (0 to 24, local clock) the player pressed or dragged to.</summary>
    public event Action<float> HourPicked;

    public float OuterRadius => Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f;
    public float InnerRadius => Mathf.Max(0f, OuterRadius - ringThickness);
    public float CenterRadius => centerRadius;

    // ───────────────────────────── Geometry of the clock ─────────────────────────────

    /// <summary>
    /// Unit direction of <paramref name="hours"/> on the dial, in the canvas plane (x right,
    /// y up): 0 h at the bottom, 6 h on the left, 12 h at the top, 18 h on the right.
    /// </summary>
    public static Vector2 HourToDirection(float hours)
    {
        float angle = (-90f - hours * 15f) * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    /// <summary>Inverse of <see cref="HourToDirection"/>: the hour, 0 up to (not including) 24.</summary>
    public static float DirectionToHour(Vector2 direction)
    {
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        return Mathf.Repeat(-90f - angle, 360f) / 15f;
    }

    /// <summary>
    /// The colour of the sky for a Sun at <paramref name="sunAltitudeDegrees"/>: night below −18°,
    /// deep blue and violet through twilight, orange around sunset, golden then blue by day.
    /// </summary>
    public static Color SkyColor(float sunAltitudeDegrees)
    {
        // (altitude, colour) keys, from night to full day.
        float[] altitudes = { -18f, -12f, -6f, -1.5f, 3f, 10f };
        Color[] colors =
        {
            Hex(0x121735), Hex(0x2E2B78), Hex(0x6B49C0), Hex(0xFF8A4C), Hex(0xFFC861), Hex(0x63C5FF)
        };

        if (sunAltitudeDegrees <= altitudes[0])
        {
            return colors[0];
        }

        for (int index = 1; index < altitudes.Length; index++)
        {
            if (sunAltitudeDegrees <= altitudes[index])
            {
                float t = Mathf.InverseLerp(altitudes[index - 1], altitudes[index], sunAltitudeDegrees);
                return Color.Lerp(colors[index - 1], colors[index], t);
            }
        }

        return colors[colors.Length - 1];
    }

    // ───────────────────────────── Content ─────────────────────────────

    /// <summary>
    /// Paints the ring from <paramref name="sunAltitudes"/>: <see cref="Samples"/> altitudes of
    /// the Sun, the first at local midnight, one every 15 minutes.
    /// </summary>
    public void SetDay(float[] sunAltitudes)
    {
        if (sunAltitudes == null || sunAltitudes.Length != Samples)
        {
            throw new ArgumentException($"Hacen falta {Samples} alturas del Sol.", nameof(sunAltitudes));
        }

        for (int index = 0; index < Samples; index++)
        {
            ringColors[index] = SkyColor(sunAltitudes[index]);
        }

        SetVerticesDirty();
    }

    /// <summary>Moves the knob to <paramref name="hours"/> and paints the centre with the sky of that moment.</summary>
    public void SetNow(float hours, float sunAltitudeDegrees, string word)
    {
        EnsureDecorations();
        Color sky = SkyColor(sunAltitudeDegrees);
        Color32 sky32 = sky;
        if (!sky32.Equals(centerColor))
        {
            centerColor = sky32;
            SetVerticesDirty();
        }

        if (Mathf.Abs(hours - shownHour) > 1e-3f)
        {
            shownHour = hours;
            float radius = OuterRadius - ringThickness * 0.5f;
            knob.anchoredPosition = rectTransform.rect.center + HourToDirection(hours) * radius;
        }

        // A sun while it is up, a pale moon-white disc at night.
        knobFill.color = sunAltitudeDegrees > -0.8f ? Hex(0xFFD34D) : Hex(0xE6E9FF);
        centerLabel.text = word;
        float luminance = 0.2126f * sky.r + 0.7152f * sky.g + 0.0722f * sky.b;
        centerLabel.color = luminance > 0.45f ? Hex(0x10162E) : Hex(0xFFF6E8);
    }

    protected override void Awake()
    {
        base.Awake();
        for (int index = 0; index < Samples; index++)
        {
            ringColors[index] = centerColor;
        }
    }

    /// <summary>Hour labels, the knob and the centre word, built once as children.</summary>
    private void EnsureDecorations()
    {
        if (knob != null)
        {
            return;
        }

        Vector2 center = rectTransform.rect.center;
        float labelRadius = InnerRadius - 24f;
        string[] names = { "0", "6", "12", "18" };
        for (int index = 0; index < names.Length; index++)
        {
            Text label = UiTheme.CreateText("Hour " + names[index], transform, 24, FontStyle.Bold, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter);
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = labelRect.anchorMax = rectTransform.pivot;
            labelRect.pivot = new Vector2(0.5f, 0.5f);
            labelRect.sizeDelta = new Vector2(48f, 30f);
            labelRect.anchoredPosition = center + HourToDirection(index * 6f) * labelRadius;
            label.text = names[index];
        }

        centerLabel = UiTheme.CreateText("Sky Word", transform, 30, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        RectTransform wordRect = centerLabel.rectTransform;
        wordRect.anchorMin = wordRect.anchorMax = rectTransform.pivot;
        wordRect.pivot = new Vector2(0.5f, 0.5f);
        wordRect.sizeDelta = new Vector2(centerRadius * 2f, 40f);
        wordRect.anchoredPosition = center;

        float knobSize = ringThickness + 18f;
        knob = CreateDisc("Knob", transform, knobSize, UiTheme.PanelFill);
        // Its own batch: the knob moves while the clock runs, and the menu around it stays put.
        knob.gameObject.AddComponent<Canvas>();
        knobFill = CreateDisc("Fill", knob, knobSize - 16f, Hex(0xFFD34D)).GetComponent<Image>();
        knob.anchorMin = knob.anchorMax = rectTransform.pivot;
    }

    private static RectTransform CreateDisc(string name, Transform parent, float size, Color color)
    {
        GameObject disc = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        disc.transform.SetParent(parent, false);
        RectTransform rect = disc.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(size, size);
        Image image = disc.GetComponent<Image>();
        UiTheme.MakeRounded(image, size * 0.5f);
        image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    // ───────────────────────────── Mesh ─────────────────────────────

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Vector2 center = rectTransform.rect.center;
        float outer = OuterRadius;
        float inner = InnerRadius;
        Color tint = color;

        // The ring: one quad per 15 minutes, its colour blending into the next sample.
        for (int index = 0; index < Samples; index++)
        {
            float from = index * 24f / Samples;
            float to = (index + 1) * 24f / Samples;
            Color32 a = Multiply(ringColors[index], tint);
            Color32 b = Multiply(ringColors[(index + 1) % Samples], tint);
            Vector2 d0 = HourToDirection(from);
            Vector2 d1 = HourToDirection(to);
            AddQuad(vh, center + d0 * inner, center + d0 * outer, center + d1 * outer, center + d1 * inner, a, a, b, b);
        }

        // Hour ticks across the ring, longer every six hours.
        Color32 tick = Multiply(new Color(0f, 0f, 0f, 0.32f), tint);
        for (int hour = 0; hour < 24; hour++)
        {
            bool major = hour % 6 == 0;
            Vector2 direction = HourToDirection(hour);
            Vector2 across = new Vector2(-direction.y, direction.x) * (major ? 2.5f : 1.5f);
            float start = major ? inner : outer - ringThickness * 0.32f;
            Vector2 p0 = center + direction * start;
            Vector2 p1 = center + direction * outer;
            AddQuad(vh, p0 - across, p1 - across, p1 + across, p0 + across, tick, tick, tick, tick);
        }

        // The centre: the colour of the sky right now.
        Color32 middle = Multiply(centerColor, tint);
        int centerIndex = vh.currentVertCount;
        vh.AddVert(center, middle, Vector4.zero);
        for (int index = 0; index <= CenterSegments; index++)
        {
            vh.AddVert(center + HourToDirection(index * 24f / CenterSegments) * centerRadius, middle, Vector4.zero);
        }

        for (int index = 0; index < CenterSegments; index++)
        {
            vh.AddTriangle(centerIndex, centerIndex + 1 + index, centerIndex + 2 + index);
        }
    }

    private static void AddQuad(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color32 c0, Color32 c1, Color32 c2, Color32 c3)
    {
        int start = vh.currentVertCount;
        vh.AddVert(p0, c0, Vector4.zero);
        vh.AddVert(p1, c1, Vector4.zero);
        vh.AddVert(p2, c2, Vector4.zero);
        vh.AddVert(p3, c3, Vector4.zero);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start, start + 2, start + 3);
    }

    private static Color32 Multiply(Color32 value, Color tint)
    {
        return new Color32(
            (byte)(value.r * tint.r),
            (byte)(value.g * tint.g),
            (byte)(value.b * tint.b),
            (byte)(value.a * tint.a));
    }

    private static Color Hex(int rgb)
    {
        return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }

    // ───────────────────────────── Pointer ─────────────────────────────

    /// <summary>Only the ring takes the pointer; the middle and the corners let it through.</summary>
    public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out Vector2 local))
        {
            return false;
        }

        float distance = (local - rectTransform.rect.center).magnitude;
        return distance >= InnerRadius - PickToleranceUnits && distance <= OuterRadius + PickToleranceUnits;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        Pick(eventData);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        Pick(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        Pick(eventData);
    }

    private void Pick(PointerEventData eventData)
    {
        if (!TryGetLocalPoint(eventData, out Vector2 local))
        {
            return;
        }

        Vector2 fromCenter = local - rectTransform.rect.center;
        if (fromCenter.sqrMagnitude < 1f)
        {
            return;
        }

        HourPicked?.Invoke(DirectionToHour(fromCenter));
    }

    /// <summary>
    /// Where the pointer is on the dial. The controller's beam reports the point it hit in the
    /// world; the mouse is projected through the camera. A drag keeps working when the pointer
    /// slides off the ring, because the whole menu lies in the dial's plane.
    /// </summary>
    private bool TryGetLocalPoint(PointerEventData eventData, out Vector2 local)
    {
        RaycastResult hit = eventData.pointerCurrentRaycast;
        if (hit.isValid && hit.worldPosition != Vector3.zero)
        {
            local = rectTransform.InverseTransformPoint(hit.worldPosition);
            return true;
        }

        Camera eventCamera = eventData.pressEventCamera != null
            ? eventData.pressEventCamera
            : canvas != null ? canvas.worldCamera : null;
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position, eventCamera, out local);
    }
}
