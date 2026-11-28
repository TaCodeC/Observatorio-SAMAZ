using UnityEngine;
using UnityEngine.UI;

/// <summary>Colour families for the observatory's panels, after Mexican colours.</summary>
public enum UiPaletteName
{
    /// <summary>Marigold (cempasúchil) on deep indigo, with turquoise for the controller's focus.</summary>
    Cempasuchil,
    /// <summary>Maya jade on deep green, with coral.</summary>
    Jade,
    /// <summary>Rosa mexicano on plum, with marigold.</summary>
    RosaMexicano
}

/// <summary>
/// The look shared by every panel of the observatory: friendly cards with generous round corners,
/// large letters and one bright accent for what matters (the main action, what is switched on).
/// Cards are a translucent patch of night sky (<see cref="GalaxyMaterial"/>: the palette's deep
/// purple, see-through, with tiny twinkling stars); buttons and text stay flat, which
/// children read best and which stays crisp in the headset. The shapes are small textures
/// generated once at runtime and drawn as 9-sliced sprites (both eyes, no image assets). The
/// palette can be swapped with <see cref="Use"/> before the panels are built (MainMenuController
/// offers it).
/// </summary>
public static class UiTheme
{
    private struct Palette
    {
        public Color Panel;
        public Color Surface;
        public Color SurfaceHover;
        public Color Accent;
        public Color AccentHover;
        public Color Second;
        public Color Text;
        public Color Muted;
        public Color OnAccent;
        public Color Track;
    }

    private static readonly Palette[] Palettes =
    {
        new Palette
        {
            Panel = Hex(0x201A3D, 0.97f),
            Surface = Hex(0x302960),
            SurfaceHover = Hex(0x2C6E7A),
            Accent = Hex(0xFFB000),
            AccentHover = Hex(0xFFC845),
            Second = Hex(0x2FD3C2),
            Text = Hex(0xFFF6E8),
            Muted = Hex(0xBDB4DE),
            OnAccent = Hex(0x2A1700),
            Track = Hex(0x14102B)
        },
        new Palette
        {
            Panel = Hex(0x0E2A2B, 0.97f),
            Surface = Hex(0x18433F),
            SurfaceHover = Hex(0x2E6B5E),
            Accent = Hex(0x45E3A6),
            AccentHover = Hex(0x7BF0C2),
            Second = Hex(0xFF8A65),
            Text = Hex(0xF0FFF8),
            Muted = Hex(0x9FCBBE),
            OnAccent = Hex(0x062A1F),
            Track = Hex(0x0A1E1F)
        },
        new Palette
        {
            Panel = Hex(0x2A1230, 0.97f),
            Surface = Hex(0x47214F),
            SurfaceHover = Hex(0x6A3270),
            Accent = Hex(0xFF3E8E),
            AccentHover = Hex(0xFF6FAA),
            Second = Hex(0xFFC233),
            Text = Hex(0xFFF2F7),
            Muted = Hex(0xDDB0CC),
            OnAccent = Hex(0xFFFFFF),
            Track = Hex(0x1C0A20)
        }
    };

    public static UiPaletteName Selected { get; private set; } = UiPaletteName.Cempasuchil;

    /// <summary>Chooses the palette for panels built from now on.</summary>
    public static void Use(UiPaletteName palette)
    {
        Selected = palette;
    }

    private static Palette Current => Palettes[Mathf.Clamp((int)Selected, 0, Palettes.Length - 1)];

    public static Color PanelFill => Current.Panel;
    public static Color InsetFill => Current.Track;
    /// <summary>The accent: the main action and whatever is switched on.</summary>
    public static Color Accent => Current.Accent;
    /// <summary>Kept for older call sites: the accent.</summary>
    public static Color Gold => Current.Accent;
    public static Color Second => Current.Second;
    public static Color TitleColor => Current.Text;
    public static Color TextColor => Current.Text;
    public static Color MutedColor => Current.Muted;
    public static Color TextOnGold => Current.OnAccent;
    public static Color ProgressTrack => Current.Track;
    public static Color ButtonIdle => Current.Surface;
    public static Color ButtonHover => Current.SurfaceHover;
    public static Color ButtonPressed => Current.Second;
    public static Color ButtonOn => Current.Accent;
    public static Color ButtonOnHover => Current.AccentHover;

    private static Color Hex(int rgb, float alpha = 1f)
    {
        return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
    }

    // Source textures: 128 px with 48 px corners; the slice border keeps the corners whole.
    private const int Size = 128;
    private const float CornerPixels = 48f;

    private const string GalaxyShaderPath = "Shaders/UiGalaxyPanel";

    private static Sprite rounded;
    private static Sprite divider;
    private static Sprite arrow;
    private static Font font;
    private static Material galaxy;
    private static UiPaletteName galaxyPalette;

    /// <summary>
    /// The cards' translucent galaxy material for the current palette, or null when the shader is
    /// missing (the cards then fall back to flat colour).
    /// </summary>
    public static Material GalaxyMaterial
    {
        get
        {
            if (galaxy != null && galaxyPalette == Selected)
            {
                return galaxy;
            }

            Shader shader = Resources.Load<Shader>(GalaxyShaderPath);
            if (shader == null || !shader.isSupported)
            {
                return null;
            }

            if (galaxy == null)
            {
                galaxy = new Material(shader) { name = "UI Galaxy Panel", hideFlags = HideFlags.HideAndDontSave };
            }

            galaxyPalette = Selected;
            galaxy.SetColor("_StarColor", Color.Lerp(Current.Text, Color.white, 0.5f));
            return galaxy;
        }
    }

    public static Sprite RoundedSprite => rounded != null ? rounded : rounded = BuildRounded();
    public static Sprite DividerSprite => divider != null ? divider : divider = BuildDivider();
    public static Sprite ArrowSprite => arrow != null ? arrow : arrow = BuildArrow();

    public static Font Font
    {
        get
        {
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null)
                {
                    font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
            }

            return font;
        }
    }

    /// <summary>Turns <paramref name="image"/> into a rounded shape with corners of <paramref name="radius"/> canvas units.</summary>
    public static void MakeRounded(Image image, float radius)
    {
        image.sprite = RoundedSprite;
        image.type = Image.Type.Sliced;
        image.fillCenter = true;
        image.pixelsPerUnitMultiplier = CornerPixels / Mathf.Max(1f, radius);
    }

    /// <summary>A card: translucent purple with twinkling specks of starlight, round corners of <paramref name="radius"/> canvas units.</summary>
    public static void StylePanel(Image body, float radius)
    {
        MakeRounded(body, radius);
        body.color = PanelFill;
        body.material = GalaxyMaterial;
    }

    /// <summary>A darker, see-through well inside a card (a section, a progress track).</summary>
    public static void StyleInset(Image image, float radius)
    {
        MakeRounded(image, radius);
        Color well = InsetFill;
        well.a = 0.55f;
        image.color = well;
    }

    /// <summary>
    /// A flat rounded button whose colours live in its ColorBlock (the image stays white).
    /// <paramref name="on"/> paints it in the accent, for the main action or a toggle switched on.
    /// </summary>
    public static void StyleButton(Button button, float radius, bool on = false)
    {
        Image background = (Image)button.targetGraphic;
        MakeRounded(background, radius);
        background.color = Color.white;
        button.transition = Selectable.Transition.ColorTint;
        SetButtonState(button, on);
    }

    /// <summary>Repaints a styled button as on (accent, dark bold text) or off (surface, light text).</summary>
    public static void SetButtonState(Button button, bool on, Text label = null)
    {
        ColorBlock colors = button.colors;
        colors.normalColor = on ? ButtonOn : ButtonIdle;
        colors.selectedColor = colors.normalColor;
        // The controller's beam (or the mouse) lights the button in the second colour.
        colors.highlightedColor = on ? ButtonOnHover : ButtonHover;
        colors.pressedColor = ButtonPressed;
        colors.disabledColor = new Color(colors.normalColor.r, colors.normalColor.g, colors.normalColor.b, colors.normalColor.a * 0.4f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        if (label != null)
        {
            label.color = on ? TextOnGold : TextColor;
            label.fontStyle = FontStyle.Bold;
        }
    }

    /// <summary>A short line in the accent colour that fades out at both ends.</summary>
    public static Image CreateDivider(Transform parent, float alpha = 0.55f)
    {
        GameObject lineObject = new GameObject("Divider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        lineObject.transform.SetParent(parent, false);
        Image line = lineObject.GetComponent<Image>();
        line.sprite = DividerSprite;
        line.color = new Color(Accent.r, Accent.g, Accent.b, alpha);
        line.raycastTarget = false;
        return line;
    }

    public static Text CreateText(string name, Transform parent, int size, FontStyle style, Color color, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        Text text = textObject.GetComponent<Text>();
        text.font = Font;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    // ───────────────────────────── Generated shapes ─────────────────────────────

    private static float RoundedDistance(float x, float y, float halfSize, float corner)
    {
        // Signed distance to a rounded square centred at the origin (negative inside).
        float qx = Mathf.Abs(x) - (halfSize - corner);
        float qy = Mathf.Abs(y) - (halfSize - corner);
        float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
        return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - corner;
    }

    private static Sprite BuildRounded()
    {
        Texture2D texture = NewTexture("UI Rounded");
        Color32[] pixels = new Color32[Size * Size];
        float half = Size * 0.5f;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float distance = RoundedDistance(x + 0.5f - half, y + 0.5f - half, half - 1f, CornerPixels);
                float alpha = Mathf.Clamp01(0.5f - distance);
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        return Finish(texture, pixels, CornerPixels + 2f);
    }

    private static Sprite BuildDivider()
    {
        const int Width = 128;
        const int Height = 8;
        Texture2D texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
        {
            name = "UI Divider",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        Color32[] pixels = new Color32[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            float across = 1f - Mathf.Abs((y + 0.5f) / Height * 2f - 1f);
            for (int x = 0; x < Width; x++)
            {
                float along = Mathf.Sin((x + 0.5f) / Width * Mathf.PI);
                pixels[y * Width + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(along * along * Mathf.Clamp01(across * 2f) * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, Width, Height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    /// <summary>A solid arrowhead pointing up, with softly rounded corners.</summary>
    private static Sprite BuildArrow()
    {
        Texture2D texture = NewTexture("UI Arrow");
        Color32[] pixels = new Color32[Size * Size];
        Vector2 tip = new Vector2(0f, 0.6f);
        Vector2 left = new Vector2(-0.52f, -0.42f);
        Vector2 right = new Vector2(0.52f, -0.42f);
        Vector2 notch = new Vector2(0f, -0.18f);
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / Size * 2f - 1f, (y + 0.5f) / Size * 2f - 1f);
                // Two triangles (tip-left-notch, tip-notch-right) make a dart with a notched back.
                bool inside = InTriangle(p, tip, left, notch) || InTriangle(p, tip, notch, right);
                float edge = Mathf.Min(
                    Mathf.Min(SegmentDistance(p, tip, left), SegmentDistance(p, left, notch)),
                    Mathf.Min(SegmentDistance(p, notch, right), SegmentDistance(p, right, tip)));
                float signedDistance = (inside ? -edge : edge) + 0.05f;
                float alpha = Mathf.Clamp01(0.5f - signedDistance * Size * 0.5f);
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Cross(p - a, b - a);
        float d2 = Cross(p - b, c - b);
        float d3 = Cross(p - c, a - c);
        bool negative = d1 < 0f || d2 < 0f || d3 < 0f;
        bool positive = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(negative && positive);
    }

    private static float Cross(Vector2 a, Vector2 b)
    {
        return a.x * b.y - a.y * b.x;
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (p - (a + ab * t)).magnitude;
    }

    private static Texture2D NewTexture(string name)
    {
        return new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
    }

    private static Sprite Finish(Texture2D texture, Color32[] pixels, float border)
    {
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(
            texture,
            new Rect(0, 0, Size, Size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(border, border, border, border));
    }
}
