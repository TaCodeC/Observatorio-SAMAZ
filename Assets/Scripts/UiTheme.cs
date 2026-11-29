using UnityEngine;
using UnityEngine.UI;

/// <summary>Small pictures drawn next to titles and tabs (see <see cref="UiTheme.Icon"/>).</summary>
public enum UiIcon
{
    /// <summary>A five-pointed star: missions, stars.</summary>
    Star,
    /// <summary>A four-pointed sparkle: success, learning.</summary>
    Sparkle,
    /// <summary>Four stars joined by lines: constellations, the sky switches.</summary>
    Constellation,
    /// <summary>A clock face: the hour.</summary>
    Clock,
    /// <summary>A map pin: the place.</summary>
    Pin,
    /// <summary>A game controller: the controls.</summary>
    Gamepad,
    /// <summary>A sun with rays: the cultures' skies.</summary>
    Sun,
    /// <summary>Three dots in a row: a handle to grab and move a panel.</summary>
    Grip
}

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
    private static readonly System.Collections.Generic.Dictionary<UiIcon, Sprite> Icons = new System.Collections.Generic.Dictionary<UiIcon, Sprite>();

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

            if (galaxy == null)
            {
                // The saved material keeps panels generated into a scene starry.
                galaxy = Resources.Load<Material>(GeneratedFolder + "UiGalaxyPanel");
            }

            if (galaxy == null)
            {
                Shader shader = Resources.Load<Shader>(GalaxyShaderPath);
                if (shader == null || !shader.isSupported)
                {
                    return null;
                }

                galaxy = new Material(shader) { name = "UI Galaxy Panel", hideFlags = HideFlags.HideAndDontSave };
            }

            galaxyPalette = Selected;
            Color starColour = Color.Lerp(Current.Text, Color.white, 0.5f);
            // Only when it changes: the material may be a saved asset.
            if (galaxy.GetColor("_StarColor") != starColour)
            {
                galaxy.SetColor("_StarColor", starColour);
            }
            return galaxy;
        }
    }

    /// <summary>Resources folder of the shapes and material saved as assets (UiThemeAssets in the Editor).</summary>
    public const string GeneratedFolder = "UI/Generado/";

    // Saved assets win over shapes drawn in memory: a panel generated into a scene must reference
    // something that is saved with the project, or it would lose its corners and icons.
    public static Sprite RoundedSprite => rounded != null ? rounded : rounded = LoadOrBuild("Rounded", BuildRounded);
    public static Sprite DividerSprite => divider != null ? divider : divider = LoadOrBuild("Divider", BuildDivider);
    public static Sprite ArrowSprite => arrow != null ? arrow : arrow = LoadOrBuild("Arrow", BuildArrow);

    private static Sprite LoadOrBuild(string name, System.Func<Sprite> build)
    {
        Sprite saved = Resources.Load<Sprite>(GeneratedFolder + name);
        return saved != null ? saved : build();
    }

    /// <summary>Forgets the shapes and material in memory, so the saved assets are picked up.</summary>
    public static void ResetCaches()
    {
        rounded = null;
        divider = null;
        arrow = null;
        galaxy = null;
        Icons.Clear();
    }

    private static bool keepReadable;

    /// <summary>
    /// The shapes drawn in code, by asset name and 9-slice border, readable so the Editor can save
    /// them as PNGs (SceneUiBaker).
    /// </summary>
    public static System.Collections.Generic.List<(string name, Texture2D texture, float border)> DrawAllShapes()
    {
        var shapes = new System.Collections.Generic.List<(string, Texture2D, float)>();
        keepReadable = true;
        try
        {
            shapes.Add(("Rounded", BuildRounded().texture, CornerPixels + 2f));
            shapes.Add(("Divider", BuildDivider().texture, 0f));
            shapes.Add(("Arrow", BuildArrow().texture, 0f));
            foreach (UiIcon icon in System.Enum.GetValues(typeof(UiIcon)))
            {
                shapes.Add(("Icon" + icon, BuildIcon(icon).texture, 0f));
            }
        }
        finally
        {
            keepReadable = false;
        }

        return shapes;
    }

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

        // An icon on the button takes the same colour as its words.
        foreach (Image image in button.GetComponentsInChildren<Image>(true))
        {
            if (image != button.targetGraphic && image.name.StartsWith("Icon ", System.StringComparison.Ordinal))
            {
                image.color = on ? TextOnGold : TextColor;
            }
        }
    }

    /// <summary>
    /// Puts <paramref name="icon"/> before the label of <paramref name="button"/>, the pair centred
    /// on the button.
    /// </summary>
    public static void AddIconToButton(Button button, UiIcon icon, float size, float gap = 10f)
    {
        Text label = button.GetComponentInChildren<Text>(true);
        RectTransform rect = (RectTransform)button.transform;
        Image image = CreateIcon(button.transform, icon, size, label != null ? label.color : TextColor);
        RectTransform iconRect = image.rectTransform;
        float labelWidth = label != null ? Mathf.Min(label.preferredWidth, rect.rect.width - size - gap - 12f) : 0f;
        float groupWidth = size + gap + labelWidth;
        float left = (rect.rect.width - groupWidth) * 0.5f;
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
        iconRect.pivot = new Vector2(0f, 0.5f);
        iconRect.anchoredPosition = new Vector2(left, 0f);
        if (label != null)
        {
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(left + size + gap, 0f);
            labelRect.offsetMax = Vector2.zero;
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

    /// <summary>An icon as a white sprite, tinted by the Image's colour.</summary>
    public static Sprite Icon(UiIcon icon)
    {
        if (!Icons.TryGetValue(icon, out Sprite sprite) || sprite == null)
        {
            sprite = LoadOrBuild("Icon" + icon, () => BuildIcon(icon));
            Icons[icon] = sprite;
        }

        return sprite;
    }

    /// <summary>A square icon image of <paramref name="size"/> canvas units, centred on its pivot.</summary>
    public static Image CreateIcon(Transform parent, UiIcon icon, float size, Color color)
    {
        GameObject iconObject = new GameObject("Icon " + icon, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconObject.transform.SetParent(parent, false);
        Image image = iconObject.GetComponent<Image>();
        image.sprite = Icon(icon);
        image.color = color;
        image.raycastTarget = false;
        image.preserveAspect = true;
        ((RectTransform)iconObject.transform).sizeDelta = new Vector2(size, size);
        return image;
    }

    // ───────────────────────────── Generated shapes ─────────────────────────────

    private const int IconSize = 96;

    /// <summary>
    /// Draws an icon from a signed distance (negative inside) over [-1, 1]², y up, with one
    /// pixel of antialiasing, like the rounded card shape.
    /// </summary>
    private static Sprite BuildIcon(UiIcon icon)
    {
        Texture2D texture = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false)
        {
            name = "UI Icon " + icon,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        Color32[] pixels = new Color32[IconSize * IconSize];
        float pixel = 2f / IconSize;
        for (int y = 0; y < IconSize; y++)
        {
            for (int x = 0; x < IconSize; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / IconSize * 2f - 1f, (y + 0.5f) / IconSize * 2f - 1f);
                float distance = IconDistance(icon, p);
                float alpha = Mathf.Clamp01(0.5f - distance / pixel);
                pixels[y * IconSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, !keepReadable);
        return Sprite.Create(texture, new Rect(0, 0, IconSize, IconSize), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    private static float IconDistance(UiIcon icon, Vector2 p)
    {
        switch (icon)
        {
            case UiIcon.Star:
                return StarDistance(p, 5, 0.92f, 0.4f, 0.06f);
            case UiIcon.Sparkle:
                return StarDistance(p, 4, 0.95f, 0.24f, 0.03f);
            case UiIcon.Constellation:
            {
                Vector2 a = new Vector2(-0.72f, -0.55f), b = new Vector2(-0.2f, 0.05f), c = new Vector2(0.35f, -0.25f), d = new Vector2(0.7f, 0.62f);
                float lines = Mathf.Min(Segment(p, a, b), Mathf.Min(Segment(p, b, c), Segment(p, c, d))) - 0.06f;
                float dots = Mathf.Min(Mathf.Min(Circle(p, a, 0.2f), Circle(p, b, 0.17f)), Mathf.Min(Circle(p, c, 0.15f), Circle(p, d, 0.22f)));
                return Mathf.Min(lines, dots);
            }

            case UiIcon.Clock:
            {
                float ring = Mathf.Abs(p.magnitude - 0.78f) - 0.12f;
                float hands = Mathf.Min(Segment(p, Vector2.zero, new Vector2(0f, 0.52f)), Segment(p, Vector2.zero, new Vector2(0.38f, -0.1f))) - 0.08f;
                return Mathf.Min(ring, hands);
            }

            case UiIcon.Pin:
            {
                Vector2 head = new Vector2(0f, 0.28f);
                float body = Mathf.Min(Circle(p, head, 0.58f), Triangle(p, new Vector2(-0.5f, 0.0f), new Vector2(0.5f, 0.0f), new Vector2(0f, -0.92f)));
                return Mathf.Max(body, -Circle(p, head, 0.24f));
            }

            case UiIcon.Gamepad:
            {
                float body = RoundedBox(p - new Vector2(0f, -0.05f), new Vector2(0.92f, 0.5f), 0.4f);
                float cross = Mathf.Min(RoundedBox(p - new Vector2(-0.45f, -0.05f), new Vector2(0.24f, 0.08f), 0.03f),
                                        RoundedBox(p - new Vector2(-0.45f, -0.05f), new Vector2(0.08f, 0.24f), 0.03f));
                float buttons = Mathf.Min(Circle(p, new Vector2(0.35f, 0.08f), 0.1f), Circle(p, new Vector2(0.55f, -0.16f), 0.1f));
                return Mathf.Max(body, -Mathf.Min(cross, buttons));
            }

            case UiIcon.Sun:
            {
                float disc = Circle(p, Vector2.zero, 0.42f);
                float rays = float.MaxValue;
                for (int ray = 0; ray < 8; ray++)
                {
                    float angle = ray * Mathf.PI / 4f;
                    Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    rays = Mathf.Min(rays, Segment(p, direction * 0.6f, direction * 0.9f) - 0.08f);
                }

                return Mathf.Min(disc, rays);
            }

            default:
                return Mathf.Min(Circle(p, new Vector2(-0.6f, 0f), 0.2f), Mathf.Min(Circle(p, Vector2.zero, 0.2f), Circle(p, new Vector2(0.6f, 0f), 0.2f)));
        }
    }

    /// <summary>Signed distance to a star with <paramref name="points"/> points, rounded by <paramref name="round"/>.</summary>
    private static float StarDistance(Vector2 p, int points, float outer, float inner, float round)
    {
        Vector2[] corners = new Vector2[points * 2];
        for (int index = 0; index < corners.Length; index++)
        {
            float angle = Mathf.PI * 0.5f + index * Mathf.PI / points;
            float radius = index % 2 == 0 ? outer : inner;
            corners[index] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (radius - round);
        }

        return Polygon(p, corners) - round;
    }

    private static float Circle(Vector2 p, Vector2 centre, float radius)
    {
        return (p - centre).magnitude - radius;
    }

    private static float Segment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return (p - (a + ab * t)).magnitude;
    }

    private static float RoundedBox(Vector2 p, Vector2 half, float radius)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - half + new Vector2(radius, radius);
        return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
    }

    private static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        return Polygon(p, new[] { a, b, c });
    }

    private static float Polygon(Vector2 p, Vector2[] corners)
    {
        float distance = float.MaxValue;
        bool inside = false;
        for (int index = 0, previous = corners.Length - 1; index < corners.Length; previous = index++)
        {
            Vector2 a = corners[previous];
            Vector2 b = corners[index];
            distance = Mathf.Min(distance, Segment(p, a, b));
            if ((b.y > p.y) != (a.y > p.y) && p.x < (a.x - b.x) * (p.y - b.y) / (a.y - b.y) + b.x)
            {
                inside = !inside;
            }
        }

        return inside ? -distance : distance;
    }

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
        texture.Apply(false, !keepReadable);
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
        texture.Apply(false, !keepReadable);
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
        texture.Apply(false, !keepReadable);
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
