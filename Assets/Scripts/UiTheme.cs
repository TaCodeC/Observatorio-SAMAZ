using UnityEngine;
using UnityEngine.UI;

/// <summary>Small pictures drawn next to titles and tabs (see <see cref="UiTheme.Icon"/>).</summary>
public enum UiIcon
{
    /// <summary>A five-pointed star: missions, stars.</summary>
    Star,
    /// <summary>A four-pointed sparkle with curved sides: the main menus' crest, success, learning.</summary>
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
    Grip,
    /// <summary>A Greek column: the Greek myths' tab.</summary>
    Column,
    /// <summary>A stepped pyramid with its temple: the Maya tab.</summary>
    Pyramid,
    /// <summary>Three waves: the sea under the sky.</summary>
    Wave,
    /// <summary>A pencil: drawing the constellations yourself.</summary>
    Pencil,
    /// <summary>A speed dial: the frame-rate read-out.</summary>
    Gauge,
    /// <summary>A globe with its meridian and parallels: places around the world.</summary>
    Globe
}

/// <summary>Colour families for the observatory's panels, after Mexican colours.</summary>
public enum UiPaletteName
{
    /// <summary>Maya blue (the Maya's sky pigment) on night violet, with rosa mexicano for ribbons and presses.</summary>
    AzulMaya,
    /// <summary>Maya jade on deep green, with lilac.</summary>
    Jade,
    /// <summary>Rosa mexicano on plum, with Maya blue.</summary>
    RosaMexicano
}

/// <summary>
/// The look shared by every panel of the observatory: friendly cards with generous round corners,
/// large letters and one bright accent for what matters (the main action, what is switched on).
/// Cards are a translucent patch of night sky (<see cref="GalaxyMaterial"/>: the palette's deep
/// purple, see-through, with tiny twinkling stars); buttons and text stay flat, which
/// children read best and which stays crisp in the headset. Each kind of panel has its own
/// silhouette (<see cref="StyleCrest"/>, <see cref="StyleBook"/>, <see cref="StyleBubble"/>), so
/// they do not all look like the same rounded box. The shapes are small textures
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
        /// <summary>The paper of the book cards' pages.</summary>
        public Color Page;
        /// <summary>The notebook's sheet, the page under it and the board behind them.</summary>
        public Color Paper;
        public Color PaperBack;
        public Color Board;
        /// <summary>Writing on paper: the words, the quieter words, and the colour for what matters.</summary>
        public Color Ink;
        public Color InkMuted;
        public Color InkAccent;
    }

    private static readonly Palette[] Palettes =
    {
        // Azul maya: the soft sky blue the Maya painted with, on the night violet of the cards.
        new Palette
        {
            Panel = Hex(0x211A46, 0.97f),
            Surface = Hex(0x372D73),
            SurfaceHover = Hex(0x4A43A0),
            Accent = Hex(0x6CC8FA),
            AccentHover = Hex(0xA2DDFD),
            Second = Hex(0xFF4F9E),
            Text = Hex(0xF5F3FF),
            Muted = Hex(0xB9B3E6),
            OnAccent = Hex(0x0C1A3E),
            Track = Hex(0x140F2E),
            Page = Hex(0xD3CCF7),
            Paper = Hex(0xF4F3FC),
            PaperBack = Hex(0xD8D5EF),
            Board = Hex(0x3B3188),
            Ink = Hex(0x221C52),
            InkMuted = Hex(0x5E5990),
            InkAccent = Hex(0x1E63B5)
        },
        new Palette
        {
            Panel = Hex(0x0E2A2B, 0.97f),
            Surface = Hex(0x18433F),
            SurfaceHover = Hex(0x2E6B5E),
            Accent = Hex(0x45E3A6),
            AccentHover = Hex(0x7BF0C2),
            Second = Hex(0xC39BFF),
            Text = Hex(0xF0FFF8),
            Muted = Hex(0x9FCBBE),
            OnAccent = Hex(0x062A1F),
            Track = Hex(0x0A1E1F),
            Page = Hex(0xC8EEDF),
            Paper = Hex(0xF1F8F5),
            PaperBack = Hex(0xD2E6DE),
            Board = Hex(0x1D5A50),
            Ink = Hex(0x10332D),
            InkMuted = Hex(0x4C6D65),
            InkAccent = Hex(0x0C7A58)
        },
        new Palette
        {
            Panel = Hex(0x2A1230, 0.97f),
            Surface = Hex(0x47214F),
            SurfaceHover = Hex(0x6A3270),
            Accent = Hex(0xFF3E8E),
            AccentHover = Hex(0xFF6FAA),
            Second = Hex(0x6CC8FA),
            Text = Hex(0xFFF2F7),
            Muted = Hex(0xDDB0CC),
            OnAccent = Hex(0xFFFFFF),
            Track = Hex(0x1C0A20),
            Page = Hex(0xF4CFE0),
            Paper = Hex(0xFBF3F7),
            PaperBack = Hex(0xEDD6E2),
            Board = Hex(0x6A2466),
            Ink = Hex(0x3A1036),
            InkMuted = Hex(0x7A5172),
            InkAccent = Hex(0xC2185B)
        }
    };

    public static UiPaletteName Selected { get; private set; } = UiPaletteName.AzulMaya;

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
    /// <summary>The second colour: a pressed button's flash and the book cards' ribbon.</summary>
    public static Color Second => Current.Second;
    /// <summary>The paper of the book cards' pages.</summary>
    public static Color PageColor => Current.Page;
    /// <summary>The notebook's top sheet.</summary>
    public static Color PaperColor => Current.Paper;
    /// <summary>The page under the notebook's sheet, and its closed section tabs.</summary>
    public static Color PaperBackColor => Current.PaperBack;
    /// <summary>The board behind the notebook's pages.</summary>
    public static Color BoardColor => Current.Board;
    /// <summary>Words written on paper.</summary>
    public static Color InkColor => Current.Ink;
    /// <summary>Quieter words on paper.</summary>
    public static Color InkMutedColor => Current.InkMuted;
    /// <summary>What matters, written on paper (the accent is too light to read there).</summary>
    public static Color InkAccent => Current.InkAccent;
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
    // The raised button's lip under its face, in texture pixels.
    private const int LipPixels = 12;

    private const string GalaxyShaderPath = "Shaders/UiGalaxyPanel";
    private const string PaperShaderPath = "Shaders/UiPaper";

    private static Sprite rounded;
    private static Sprite divider;
    private static Sprite arrow;
    private static Sprite ribbon;
    private static Sprite raised;
    private static Sprite raisedPressed;
    private static Sprite sectionTab;
    private static Font font;
    private static Material galaxy;
    private static Material paper;
    private static UiPaletteName paperPalette;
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

            if (galaxy.HasProperty("_PageColor") && galaxy.GetColor("_PageColor") != Current.Page)
            {
                galaxy.SetColor("_PageColor", Current.Page);
            }

            Color edge = new Color(Current.Accent.r, Current.Accent.g, Current.Accent.b, 0.9f);
            if (galaxy.HasProperty("_EdgeColor") && galaxy.GetColor("_EdgeColor") != edge)
            {
                galaxy.SetColor("_EdgeColor", edge);
            }

            return galaxy;
        }
    }

    /// <summary>
    /// The notebook's paper material (sheet, pages, board and section tabs) for the current
    /// palette, or null when the shader is missing (the notebook then falls back to flat cards).
    /// </summary>
    public static Material PaperMaterial
    {
        get
        {
            if (paper != null && paperPalette == Selected)
            {
                return paper;
            }

            if (paper == null)
            {
                paper = Resources.Load<Material>(GeneratedFolder + "UiPaper");
            }

            if (paper == null)
            {
                Shader shader = Resources.Load<Shader>(PaperShaderPath);
                if (shader == null || !shader.isSupported)
                {
                    return null;
                }

                paper = new Material(shader) { name = "UI Paper", hideFlags = HideFlags.HideAndDontSave };
            }

            paperPalette = Selected;
            Color grid = new Color(Current.InkAccent.r, Current.InkAccent.g, Current.InkAccent.b, 0.22f);
            if (paper.GetColor("_GridColor") != grid)
            {
                paper.SetColor("_GridColor", grid);
            }

            return paper;
        }
    }

    /// <summary>Resources folder of the shapes and material saved as assets (UiThemeAssets in the Editor).</summary>
    public const string GeneratedFolder = "UI/Generado/";

    // Saved assets win over shapes drawn in memory: a panel generated into a scene must reference
    // something that is saved with the project, or it would lose its corners and icons.
    public static Sprite RoundedSprite => rounded != null ? rounded : rounded = LoadOrBuild("Rounded", BuildRounded);
    public static Sprite DividerSprite => divider != null ? divider : divider = LoadOrBuild("Divider", BuildDivider);
    public static Sprite ArrowSprite => arrow != null ? arrow : arrow = LoadOrBuild("Arrow", BuildArrow);
    /// <summary>A bookmark ribbon hanging down, with a V cut at its end.</summary>
    public static Sprite RibbonSprite => ribbon != null ? ribbon : ribbon = LoadOrBuild("Ribbon", BuildRibbon);
    /// <summary>A game button: a rounded face on a darker lip, 9-sliced.</summary>
    public static Sprite RaisedButtonSprite => raised != null ? raised : raised = LoadOrBuild("RaisedButton", () => BuildRaised(false));
    /// <summary>The same button pressed down onto its lip.</summary>
    public static Sprite RaisedButtonPressedSprite => raisedPressed != null ? raisedPressed : raisedPressed = LoadOrBuild("RaisedButtonPressed", () => BuildRaised(true));
    /// <summary>A section tab: rounded top corners, square bottom, 9-sliced.</summary>
    public static Sprite SectionTabSprite => sectionTab != null ? sectionTab : sectionTab = LoadOrBuild("SectionTab", BuildSectionTab);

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
        ribbon = null;
        raised = null;
        raisedPressed = null;
        sectionTab = null;
        galaxy = null;
        paper = null;
        Icons.Clear();
    }

    private static bool keepReadable;

    /// <summary>
    /// The shapes drawn in code, by asset name and 9-slice border, readable so the Editor can save
    /// them as PNGs (SceneUiBaker).
    /// </summary>
    public static System.Collections.Generic.List<(string name, Texture2D texture, Vector4 border)> DrawAllShapes()
    {
        var shapes = new System.Collections.Generic.List<(string, Texture2D, Vector4)>();
        keepReadable = true;
        try
        {
            shapes.Add(("Rounded", BuildRounded().texture, Vector4.one * (CornerPixels + 2f)));
            shapes.Add(("Divider", BuildDivider().texture, Vector4.zero));
            shapes.Add(("Arrow", BuildArrow().texture, Vector4.zero));
            shapes.Add(("Ribbon", BuildRibbon().texture, Vector4.zero));
            Sprite raisedShape = BuildRaised(false);
            shapes.Add(("RaisedButton", raisedShape.texture, raisedShape.border));
            Sprite pressedShape = BuildRaised(true);
            shapes.Add(("RaisedButtonPressed", pressedShape.texture, pressedShape.border));
            Sprite tabShape = BuildSectionTab();
            shapes.Add(("SectionTab", tabShape.texture, tabShape.border));
            foreach (UiIcon icon in System.Enum.GetValues(typeof(UiIcon)))
            {
                shapes.Add(("Icon" + icon, BuildIcon(icon).texture, Vector4.zero));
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

    // ───────────────────────────── Silhouettes ─────────────────────────────
    // Each kind of panel has its own outline (UiPanelShape, drawn by the galaxy shader), so the
    // menus, the books and the hand's card do not all look like the same rounded box.

    /// <summary>
    /// A main menu (the title screen, the observatory's menu, a mission's success): the starry
    /// card with a round bump in the middle of its top edge that carries a big four-pointed star
    /// (<paramref name="emblem"/>) and two small ones that twinkle. The bump lies above the card's
    /// rectangle, so nothing inside it moves.
    /// </summary>
    public static UiPanelShape StyleCrest(Image body, float radius, UiIcon emblem = UiIcon.Sparkle, float crestRadius = 76f)
    {
        float rise = crestRadius * 0.55f;
        UiPanelShape shape = Shape(body, UiPanelSilhouette.Cresta, radius);
        if (shape != null)
        {
            shape.Configure(UiPanelSilhouette.Cresta, radius, crestRadius, rise);
            shape.SetEdgeComet(true);
            RectTransform stars = CreateSparkleCluster(body.rectTransform, emblem, crestRadius);
            stars.anchorMin = stars.anchorMax = new Vector2(0.5f, 1f);
            stars.anchoredPosition = new Vector2(0f, rise);
        }

        return shape;
    }

    /// <summary>
    /// The observatory's menu: a starry folder whose open section's tab grows out of its top
    /// edge (<see cref="UiPanelShape.SetFolderTab"/>), with a shooting star running around it.
    /// </summary>
    public static UiPanelShape StyleFolder(Image body, float radius)
    {
        UiPanelShape shape = Shape(body, UiPanelSilhouette.Carpeta, radius);
        if (shape != null)
        {
            shape.SetEdgeComet(true);
        }

        return shape;
    }

    /// <summary>What <see cref="StyleNotebook"/> builds: the paper layers, back to front.</summary>
    public sealed class Notebook
    {
        public RectTransform Board;
        public RectTransform BackPage;
        public RectTransform Sheet;
        public UiAppear Appear;
    }

    /// <summary>
    /// An information card as an astronomer's notebook: a sheet of grid paper punched for the
    /// binder's rings, a page under it and a board behind, each a little deeper in the room so
    /// the headset shows real depth (back layer: context; middle: the words; front: what you
    /// point at). The card's own image goes clear but still stops the controller's beam; the
    /// words go on top in ink (<see cref="InkColor"/>). The layers fan out when the card opens.
    /// Without the paper shader it falls back to the starry card and returns null.
    /// </summary>
    public static Notebook StyleNotebook(Image body, float radius, float ringMargin = 56f)
    {
        Material material = PaperMaterial;
        if (material == null)
        {
            StylePanel(body, radius);
            return null;
        }

        body.sprite = null;
        body.material = null;
        body.color = new Color(1f, 1f, 1f, 0f);
        RectTransform parent = body.rectTransform;
        Notebook notebook = new Notebook
        {
            // The board shows left of and below the pages, the page under the sheet on the right.
            Board = CreatePaperLayer("Notebook Board", parent, UiPanelSilhouette.Capa, BoardColor, radius, ringMargin, 14f, new Vector2(-12f, -14f), 26f),
            // The page under the sheet stops short of the ring margin, so the holes show the board.
            BackPage = CreatePaperLayer("Notebook Page", parent, UiPanelSilhouette.Capa, PaperBackColor, radius, 0f, 2f, new Vector2(14f, -9f), 12f),
            Sheet = CreatePaperLayer("Notebook Sheet", parent, UiPanelSilhouette.Hoja, PaperColor, radius, ringMargin, 0f, Vector2.zero, 0f)
        };

        CanvasGroup group = body.GetComponent<CanvasGroup>();
        if (group == null)
        {
            group = body.gameObject.AddComponent<CanvasGroup>();
        }

        notebook.Appear = body.GetComponent<UiAppear>();
        if (notebook.Appear == null)
        {
            notebook.Appear = body.gameObject.AddComponent<UiAppear>();
        }

        notebook.Appear.Initialize(0.94f, 18f, group, notebook.Board, notebook.BackPage);
        return notebook;
    }

    private static RectTransform CreatePaperLayer(string name, RectTransform parent, UiPanelSilhouette silhouette, Color colour, float radius, float ringMargin, float grow, Vector2 shift, float depth)
    {
        GameObject layer = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(UiPanelShape));
        layer.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)layer.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-grow, -grow);
        rect.offsetMax = new Vector2(grow, grow);
        rect.anchoredPosition = shift;
        // Deeper in the room: the canvas's z grows away from the viewer.
        rect.localPosition = new Vector3(rect.localPosition.x, rect.localPosition.y, depth);
        Image image = layer.GetComponent<Image>();
        image.material = PaperMaterial;
        image.color = colour;
        image.raycastTarget = false;
        UiPanelShape shape = layer.GetComponent<UiPanelShape>();
        shape.Configure(silhouette, radius);
        shape.ConfigureNotebook(ringMargin, radius * 2.6f, 34f);
        return rect;
    }

    /// <summary>
    /// A big four-pointed sparkle and two small ones that breathe (<see cref="UiTwinkle"/>), on a
    /// nested canvas so their motion rebuilds only them: the crest's emblem and the charm that
    /// sits on the menu's open tab. <paramref name="size"/> is the cluster's radius.
    /// </summary>
    public static RectTransform CreateSparkleCluster(RectTransform parent, UiIcon emblem, float size)
    {
        GameObject group = new GameObject("Crest Stars", typeof(RectTransform), typeof(Canvas), typeof(UiTwinkle));
        group.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)group.transform;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = Vector2.one * size * 2f;

        float big = size * (emblem == UiIcon.Sparkle ? 1.35f : 1.15f);
        Image main = CreateIcon(rect, emblem, big, Accent);
        main.rectTransform.anchoredPosition = new Vector2(-size * 0.1f, -size * 0.06f);
        Image upper = CreateIcon(rect, UiIcon.Sparkle, size * 0.42f, Accent);
        upper.rectTransform.anchoredPosition = new Vector2(size * 0.42f, size * 0.5f);
        Image side = CreateIcon(rect, UiIcon.Sparkle, size * 0.32f, Accent);
        side.rectTransform.anchoredPosition = new Vector2(size * 0.7f, size * 0.08f);

        group.GetComponent<UiTwinkle>().Initialize(
            new[] { main.rectTransform, upper.rectTransform, side.rectTransform },
            new[] { 0.05f, 0.22f, 0.28f });
        return rect;
    }

    /// <summary>
    /// An information card dressed as a book of the sky: the starry cover with a darker spine
    /// on the left, page edges peeking out along the right and the bottom and a ribbon hanging
    /// below. The spine and pages lie outside the card's rectangle, so nothing inside it moves.
    /// </summary>
    public static UiPanelShape StyleBook(Image body, float radius)
    {
        UiPanelShape shape = Shape(body, UiPanelSilhouette.Libro, radius);
        if (shape != null)
        {
            AddRibbon(body.rectTransform, radius + 56f, shape.PageDepth);
        }

        return shape;
    }

    /// <summary>A card that speaks for something below it: a tail under its middle points down.</summary>
    public static UiPanelShape StyleBubble(Image body, float radius, float tailWidth = 70f, float tailLength = 34f)
    {
        UiPanelShape shape = Shape(body, UiPanelSilhouette.Globo, radius);
        if (shape != null)
        {
            shape.ConfigureTail(tailWidth, tailLength);
        }

        return shape;
    }

    /// <summary>The starry card with an outline, or a plain rounded card when the shader is missing.</summary>
    private static UiPanelShape Shape(Image body, UiPanelSilhouette silhouette, float radius)
    {
        StylePanel(body, radius);
        if (body.material == null || body.material != GalaxyMaterial)
        {
            return null;
        }

        UiPanelShape shape = body.GetComponent<UiPanelShape>();
        if (shape == null)
        {
            shape = body.gameObject.AddComponent<UiPanelShape>();
        }

        shape.Configure(silhouette, radius);
        return shape;
    }

    /// <summary>A bookmark ribbon hanging from under the cover, <paramref name="fromRight"/> units from its right edge.</summary>
    private static void AddRibbon(RectTransform body, float fromRight, float pageDepth)
    {
        GameObject ribbonObject = new GameObject("Ribbon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        ribbonObject.transform.SetParent(body, false);
        Image image = ribbonObject.GetComponent<Image>();
        image.sprite = RibbonSprite;
        image.color = Second;
        image.raycastTarget = false;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0.5f, 1f);
        // Tucked a little under the cover's edge, hanging past the pages.
        rect.anchoredPosition = new Vector2(-fromRight, 4f);
        rect.sizeDelta = new Vector2(32f, 64f + pageDepth);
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
    /// A game button whose colours live in its ColorBlock (the image stays white): a rounded face
    /// standing on a darker lip of its own colour, which sinks onto the lip while it is pressed
    /// (<see cref="UiPressable"/>), not a flat web button. <paramref name="on"/> paints it in the
    /// accent, for the main action or a toggle switched on.
    /// </summary>
    public static void StyleButton(Button button, float radius, bool on = false)
    {
        Image background = (Image)button.targetGraphic;
        MakeRaised(background, radius);
        background.color = Color.white;
        button.transition = Selectable.Transition.ColorTint;
        SetButtonState(button, on);
    }

    /// <summary>Turns <paramref name="image"/> into a raised game button with corners of <paramref name="radius"/> units.</summary>
    public static void MakeRaised(Image image, float radius)
    {
        image.sprite = RaisedButtonSprite;
        image.type = Image.Type.Sliced;
        image.fillCenter = true;
        image.pixelsPerUnitMultiplier = CornerPixels / Mathf.Max(1f, radius);
        UiPressable press = image.GetComponent<UiPressable>();
        if (press == null)
        {
            press = image.gameObject.AddComponent<UiPressable>();
        }

        press.Initialize(RaisedButtonSprite, RaisedButtonPressedSprite, LipPixels * Mathf.Max(1f, radius) / CornerPixels);
    }

    /// <summary>
    /// A section tab, like a folder's or a notebook's: rounded on top, square at the bottom,
    /// standing on the edge of its panel. Its colours come from <see cref="SetSectionTabState"/>.
    /// </summary>
    public static void StyleSectionTab(Button button, float radius, bool open, bool onPaper)
    {
        Image background = (Image)button.targetGraphic;
        // A tab does not sink like a game button: it is chosen, not pressed.
        UiPressable press = background.GetComponent<UiPressable>();
        if (press != null)
        {
            Object.DestroyImmediate(press);
        }

        background.sprite = SectionTabSprite;
        background.type = Image.Type.Sliced;
        background.fillCenter = true;
        background.pixelsPerUnitMultiplier = CornerPixels / Mathf.Max(1f, radius);
        background.color = Color.white;
        button.transition = Selectable.Transition.ColorTint;
        SetSectionTabState(button, open, button.GetComponentInChildren<Text>(true), onPaper);
    }

    /// <summary>
    /// Repaints a section tab. On paper the open tab is the sheet's own paper and the closed ones
    /// the darker page behind; on the starry menu the open tab is drawn by the menu's own outline
    /// (<see cref="UiPanelSilhouette.Carpeta"/>), so its image goes clear, and the closed ones are
    /// a deep violet that steps back.
    /// </summary>
    public static void SetSectionTabState(Button button, bool open, Text label, bool onPaper)
    {
        Color normal;
        Color hover;
        Color words;
        Color iconColour;
        if (onPaper)
        {
            normal = open ? PaperColor : PaperBackColor;
            hover = open ? PaperColor : Color.Lerp(PaperBackColor, PaperColor, 0.6f);
            words = open ? InkColor : InkMutedColor;
            iconColour = open ? InkAccent : InkMutedColor;
        }
        else
        {
            normal = open ? new Color(1f, 1f, 1f, 0f) : Color.Lerp(Current.Track, Current.Surface, 0.45f);
            hover = open ? normal : Current.SurfaceHover;
            words = open ? TextColor : MutedColor;
            iconColour = open ? Accent : MutedColor;
        }

        ColorBlock colors = button.colors;
        colors.normalColor = normal;
        colors.selectedColor = normal;
        colors.highlightedColor = hover;
        colors.pressedColor = open ? normal : (onPaper ? PaperColor : Current.SurfaceHover);
        colors.disabledColor = new Color(normal.r, normal.g, normal.b, normal.a * 0.4f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;
        if (label != null)
        {
            label.color = words;
            label.fontStyle = FontStyle.Bold;
        }

        foreach (Image image in button.GetComponentsInChildren<Image>(true))
        {
            if (image != button.targetGraphic && image.name.StartsWith("Icon ", System.StringComparison.Ordinal))
            {
                image.color = iconColour;
            }
        }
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
    /// on the button. A word too long for the pill's straight part ("Controles") gets slightly
    /// smaller letters instead of running into the round ends.
    /// </summary>
    public static void AddIconToButton(Button button, UiIcon icon, float size, float gap = 10f)
    {
        Text label = button.GetComponentInChildren<Text>(true);
        RectTransform rect = (RectTransform)button.transform;
        Image image = CreateIcon(button.transform, icon, size, label != null ? label.color : TextColor);
        RectTransform iconRect = image.rectTransform;
        float room = rect.rect.width - rect.rect.height * 0.6f - size - gap;
        if (label != null)
        {
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            while (label.preferredWidth > room && label.fontSize > 18)
            {
                label.fontSize--;
            }
        }

        float labelWidth = label != null ? Mathf.Min(label.preferredWidth, room) : 0f;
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

    /// <summary>
    /// A section tab's picture above its word, like the reference notebook's dividers: the icon
    /// at the top centre, the word along the bottom (<see cref="PlaceSectionTabContent"/>).
    /// </summary>
    public static void AddIconAboveLabel(Button button, UiIcon icon, float size)
    {
        Text label = button.GetComponentInChildren<Text>(true);
        Image image = CreateIcon(button.transform, icon, size, label != null ? label.color : TextColor);
        RectTransform iconRect = image.rectTransform;
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 1f);
        iconRect.pivot = new Vector2(0.5f, 1f);
        iconRect.anchoredPosition = new Vector2(0f, -12f);
        if (label != null)
        {
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.fontStyle = FontStyle.Bold;
        }

        PlaceSectionTabContent(button, 0f);
    }

    /// <summary>Puts a section tab's word along its bottom, <paramref name="overlap"/> units higher when the tab reaches into its panel.</summary>
    public static void PlaceSectionTabContent(Button button, float overlap)
    {
        Text label = button.GetComponentInChildren<Text>(true);
        if (label == null)
        {
            return;
        }

        RectTransform rect = label.rectTransform;
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.sizeDelta = new Vector2(0f, label.fontSize + 10f);
        rect.anchoredPosition = new Vector2(0f, 8f + overlap);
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
                // The sparkle is lit from the top left, like the classic gradient sparkle; the
                // image's colour tints it, so it goes from light to deep in any palette.
                byte shade = icon == UiIcon.Sparkle
                    ? (byte)Mathf.RoundToInt(255f * Mathf.Lerp(1f, 0.74f, Mathf.Clamp01((p.x - p.y) * 0.5f + 0.5f)))
                    : (byte)255;
                pixels[y * IconSize + x] = new Color32(shade, shade, shade, (byte)Mathf.RoundToInt(alpha * 255f));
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
                return SparkleDistance(p);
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

            case UiIcon.Column:
            {
                // A roof, a capital, three fluted shafts and a base.
                float roof = Triangle(p, new Vector2(-0.86f, 0.62f), new Vector2(0.86f, 0.62f), new Vector2(0f, 0.95f));
                float capital = RoundedBox(p - new Vector2(0f, 0.5f), new Vector2(0.8f, 0.08f), 0.03f);
                float shafts = float.MaxValue;
                for (int shaft = -1; shaft <= 1; shaft++)
                {
                    shafts = Mathf.Min(shafts, RoundedBox(p - new Vector2(shaft * 0.5f, -0.1f), new Vector2(0.11f, 0.48f), 0.04f));
                }

                float baseStep = RoundedBox(p - new Vector2(0f, -0.74f), new Vector2(0.86f, 0.1f), 0.03f);
                return Mathf.Min(Mathf.Min(roof, capital), Mathf.Min(shafts, baseStep));
            }

            case UiIcon.Pyramid:
            {
                // Four steps narrowing upwards and the temple on top, with its door.
                float steps = float.MaxValue;
                for (int step = 0; step < 4; step++)
                {
                    float half = 0.92f - step * 0.2f;
                    steps = Mathf.Min(steps, RoundedBox(p - new Vector2(0f, -0.78f + step * 0.27f), new Vector2(half, 0.115f), 0.02f));
                }

                float temple = RoundedBox(p - new Vector2(0f, 0.5f), new Vector2(0.24f, 0.2f), 0.04f);
                float door = RoundedBox(p - new Vector2(0f, 0.42f), new Vector2(0.08f, 0.1f), 0.02f);
                return Mathf.Max(Mathf.Min(steps, temple), -door);
            }

            case UiIcon.Wave:
            {
                // Three rows of waves, the middle one shifted half a wave, with rounded ends.
                float waves = float.MaxValue;
                for (int row = -1; row <= 1; row++)
                {
                    float phase = row == 0 ? Mathf.PI : 0f;
                    float k = Mathf.PI * 1.6f;
                    float a = 0.13f;
                    float x = Mathf.Clamp(p.x, -0.78f, 0.78f);
                    float y = row * 0.46f + a * Mathf.Sin(k * x + phase);
                    float slope = a * k * Mathf.Cos(k * x + phase);
                    float across = Mathf.Abs(p.y - y) / Mathf.Sqrt(1f + slope * slope);
                    float along = Mathf.Abs(p.x) - 0.78f;
                    float wave = along > 0f ? new Vector2(along, p.y - y).magnitude : across;
                    waves = Mathf.Min(waves, wave - 0.085f);
                }

                return waves;
            }

            case UiIcon.Pencil:
            {
                // Lying from the bottom left to the top right: the tip, the body and the eraser.
                const float Cos = 0.70710678f;
                Vector2 q = new Vector2((p.x + p.y) * Cos, (p.y - p.x) * Cos);
                float body = RoundedBox(q - new Vector2(0.12f, 0f), new Vector2(0.56f, 0.2f), 0.04f);
                float tip = Triangle(q, new Vector2(-0.44f, 0.2f), new Vector2(-0.44f, -0.2f), new Vector2(-0.92f, 0f));
                float band = Mathf.Max(Mathf.Abs(q.x - 0.4f) - 0.035f, Mathf.Abs(q.y) - 0.3f);
                return Mathf.Max(Mathf.Min(body, tip), -band);
            }

            case UiIcon.Gauge:
            {
                // The upper half of a dial, its needle and hub.
                Vector2 centre = new Vector2(0f, -0.3f);
                Vector2 d = p - centre;
                float arc = Mathf.Max(Mathf.Abs(d.magnitude - 0.78f) - 0.1f, -d.y - 0.02f);
                Vector2 needleEnd = centre + new Vector2(Mathf.Cos(0.9f), Mathf.Sin(0.9f)) * 0.58f;
                float needle = Segment(p, centre, needleEnd) - 0.08f;
                return Mathf.Min(arc, Mathf.Min(needle, Circle(p, centre, 0.16f)));
            }

            case UiIcon.Globe:
            {
                float radius = p.magnitude;
                float rim = Mathf.Abs(radius - 0.8f) - 0.08f;
                float inside = radius - 0.8f;
                float equator = Mathf.Max(Mathf.Abs(p.y) - 0.055f, inside);
                float parallels = Mathf.Max(Mathf.Abs(Mathf.Abs(p.y) - 0.42f) - 0.05f, inside);
                Vector2 e = new Vector2(p.x / 0.36f, p.y / 0.8f);
                float meridian = Mathf.Max(Mathf.Abs(e.magnitude - 1f) * 0.36f - 0.055f, inside);
                return Mathf.Min(Mathf.Min(rim, equator), Mathf.Min(parallels, meridian));
            }

            default:
                return Mathf.Min(Circle(p, new Vector2(-0.6f, 0f), 0.2f), Mathf.Min(Circle(p, Vector2.zero, 0.2f), Circle(p, new Vector2(0.6f, 0f), 0.2f)));
        }
    }

    /// <summary>
    /// The classic sparkle: four slender points joined by curved (concave) sides, taller than it
    /// is wide. The curve is |x/a|^q + |y/b|^q = 1; its distance is estimated from its gradient.
    /// </summary>
    private static float SparkleDistance(Vector2 p)
    {
        const float Step = 0.002f;
        float value = SparkleField(p);
        float dx = (SparkleField(p + new Vector2(Step, 0f)) - SparkleField(p - new Vector2(Step, 0f))) / (2f * Step);
        float dy = (SparkleField(p + new Vector2(0f, Step)) - SparkleField(p - new Vector2(0f, Step))) / (2f * Step);
        return value / Mathf.Max(0.5f, new Vector2(dx, dy).magnitude);
    }

    private static float SparkleField(Vector2 p)
    {
        const float Width = 0.72f;
        const float Height = 0.97f;
        const float Curve = 0.46f;
        float x = Mathf.Pow(Mathf.Abs(p.x) / Width, Curve);
        float y = Mathf.Pow(Mathf.Abs(p.y) / Height, Curve);
        return Mathf.Pow(x + y, 1f / Curve) - 1f;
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

    /// <summary>
    /// A game button: the rounded face on top and, under it, the same shape a little lower in a
    /// darker grey, the lip (the image's colour tints both). Pressed, the face sits on the lip.
    /// The bottom slice border covers the lip, so it keeps its thickness at any size.
    /// </summary>
    private static Sprite BuildRaised(bool pressed)
    {
        const int Height = Size + LipPixels;
        Texture2D texture = new Texture2D(Size, Height, TextureFormat.RGBA32, false)
        {
            name = pressed ? "UI Raised Button Pressed" : "UI Raised Button",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        Color32[] pixels = new Color32[Size * Height];
        float half = Size * 0.5f;
        float faceBottom = pressed ? 0f : LipPixels;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float face = RoundedDistance(x + 0.5f - half, y + 0.5f - faceBottom - half, half - 1f, CornerPixels);
                float lip = pressed ? float.MaxValue : RoundedDistance(x + 0.5f - half, y + 0.5f - half, half - 1f, CornerPixels);
                float faceAlpha = Mathf.Clamp01(0.5f - face);
                float lipAlpha = Mathf.Clamp01(0.5f - lip);
                float alpha = Mathf.Max(faceAlpha, lipAlpha);
                // The face, with a faint light along its top edge; the lip, darker.
                float shade = Mathf.Lerp(0.62f, 1f, faceAlpha);
                float top = Mathf.Clamp01(1f - (Height - (pressed ? LipPixels : 0) - (y + 0.5f)) / 10f);
                shade = Mathf.Min(1f, shade + 0.06f * top * faceAlpha);
                byte grey = (byte)Mathf.RoundToInt(255f * shade);
                pixels[y * Size + x] = new Color32(grey, grey, grey, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, !keepReadable);
        float border = CornerPixels + 2f;
        return Sprite.Create(texture, new Rect(0, 0, Size, Height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
            new Vector4(border, border + LipPixels, border, border));
    }

    /// <summary>A section tab: rounded top corners and a square bottom that stands on its panel.</summary>
    private static Sprite BuildSectionTab()
    {
        Texture2D texture = NewTexture("UI Section Tab");
        Color32[] pixels = new Color32[Size * Size];
        float half = Size * 0.5f;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                // A rounded square whose bottom half is extended below the texture: square bottom.
                float py = y + 0.5f - half;
                float distance = RoundedDistance(x + 0.5f - half, Mathf.Max(py, 0f), half - 1f, CornerPixels);
                float alpha = Mathf.Clamp01(0.5f - distance);
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, !keepReadable);
        float border = CornerPixels + 2f;
        return Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
            new Vector4(border, 4f, border, border));
    }

    /// <summary>A ribbon hanging down: a strip with a V cut into its end and a soft fold down its middle.</summary>
    private static Sprite BuildRibbon()
    {
        const int Width = 64;
        const int Height = 128;
        Texture2D texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
        {
            name = "UI Ribbon",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        Color32[] pixels = new Color32[Width * Height];
        const float Notch = 20f;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;
                float side = Mathf.Min(px, Width - px);
                // The V: the cut rises from the corners to its tip in the middle.
                float cut = py - Notch * (1f - Mathf.Abs(px - Width * 0.5f) / (Width * 0.5f));
                float inside = Mathf.Min(side, Mathf.Min(cut * 0.7f, Height - py));
                float alpha = Mathf.Clamp01(inside + 0.5f);
                float fold = 1f - 0.12f * Mathf.Clamp01(1f - Mathf.Abs(px - Width * 0.5f) / 3f);
                byte shade = (byte)Mathf.RoundToInt(255f * fold);
                pixels[y * Width + x] = new Color32(shade, shade, shade, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, !keepReadable);
        return Sprite.Create(texture, new Rect(0, 0, Width, Height), new Vector2(0.5f, 1f), 100f, 0, SpriteMeshType.FullRect);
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
