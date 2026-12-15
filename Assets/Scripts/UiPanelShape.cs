using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>The outlines a card can take (<see cref="UiPanelShape"/>).</summary>
public enum UiPanelSilhouette
{
    /// <summary>A rounded rectangle.</summary>
    Tarjeta = 0,
    /// <summary>A rounded rectangle with a round bump in the middle of the top edge: the main menus.</summary>
    Cresta = 1,
    /// <summary>A book's cover with its spine left of the card and pages peeking out.</summary>
    Libro = 2,
    /// <summary>A rounded rectangle with a tail under its middle: the card above the controller.</summary>
    Globo = 3,
    /// <summary>The notebook's top sheet (paper shader): grid, ring holes in a margin left of the card.</summary>
    Hoja = 4,
    /// <summary>A page or the board behind the sheet (paper shader): the sheet's outline in one colour.</summary>
    Capa = 5,
    /// <summary>A section tab (paper shader): rounded on top, square at the bottom.</summary>
    Pestana = 6,
    /// <summary>A starry card with the open section's tab growing out of its top edge: the observatory's menu.</summary>
    Carpeta = 7
}

/// <summary>
/// Gives a card drawn with the galaxy or the paper material (<see cref="UiTheme.GalaxyMaterial"/>,
/// <see cref="UiTheme.PaperMaterial"/>) its outline: it replaces the image's quads with one quad
/// large enough for the shape and sends the shape to the shader, which draws it as a distance
/// field (crisp at any size, one piece, no seams). The card's RectTransform stays the body of the
/// shape: the crest's bump, the book's spine, the notebook's ring margin, the folder's tab and
/// the bubble's tail lie outside it, so the content laid out inside the card does not move.
/// Without one of those shaders the image is left as it is (its rounded sprite).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Graphic))]
public sealed class UiPanelShape : BaseMeshEffect
{
    private const string GalaxyShaderName = "Observatorio/UiGalaxyPanel";
    private const string PaperShaderName = "Observatorio/UiPaper";
    private const float EdgeMargin = 2f;
    // The shaders draw an outline only for vertices carrying this number (UiShapes.hlsl): a
    // canvas without the extra channels hands them other data, and those cards keep their sprite.
    private const float ShapeMarker = 7919f;

    [SerializeField] private UiPanelSilhouette silhouette = UiPanelSilhouette.Tarjeta;
    [Tooltip("Radio de las esquinas, en unidades del canvas (en el libro, las del lado que abre).")]
    [SerializeField, Min(0f)] private float cornerRadius = 44f;
    [Tooltip("Una estrella fugaz recorre el borde (cresta y carpeta).")]
    [SerializeField] private bool edgeComet;

    [Header("Cresta")]
    [Tooltip("Radio del bulto de arriba.")]
    [SerializeField, Min(0f)] private float crestRadius = 64f;
    [Tooltip("Altura del centro del bulto sobre el borde de arriba.")]
    [SerializeField] private float crestRise = 34f;
    [Tooltip("Tamaño de la curva que une el bulto con el borde.")]
    [SerializeField, Min(0f)] private float crestBlend = 48f;

    [Header("Libro")]
    [SerializeField, Min(0f)] private float spineWidth = 30f;
    [SerializeField, Min(0f)] private float spineRadius = 10f;
    [Tooltip("Grosor de las hojas que asoman a la derecha y abajo.")]
    [SerializeField, Min(0f)] private float pageDepth = 14f;

    [Header("Globo")]
    [SerializeField, Min(0f)] private float tailWidth = 70f;
    [SerializeField, Min(0f)] private float tailLength = 34f;

    [Header("Cuaderno (hoja y capas)")]
    [Tooltip("Margen a la izquierda de la tarjeta con las perforaciones de las argollas.")]
    [SerializeField, Min(0f)] private float ringMargin = 56f;
    [SerializeField, Min(40f)] private float holeSpacing = 96f;
    [Tooltip("Radio de la esquina de abajo a la derecha, como una hoja que se dobla.")]
    [SerializeField, Min(0f)] private float sweepRadius = 110f;
    [SerializeField, Min(8f)] private float gridCell = 34f;

    [Header("Carpeta")]
    [Tooltip("Centro de la pestaña abierta, desde el centro de la tarjeta.")]
    [SerializeField] private float tabCentre;
    [SerializeField, Min(0f)] private float tabWidth = 200f;
    [SerializeField, Min(0f)] private float tabHeight = 92f;
    [SerializeField, Min(0f)] private float tabRadius = 30f;

    public UiPanelSilhouette Silhouette => silhouette;
    public float CornerRadius => cornerRadius;
    public float CrestRadius => crestRadius;
    public float CrestRise => crestRise;
    public float PageDepth => pageDepth;
    public float SpineWidth => spineWidth;
    public float RingMargin => ringMargin;
    public float TabHeight => tabHeight;

    /// <summary>Sets the outline; the other measures keep their defaults unless given.</summary>
    public void Configure(UiPanelSilhouette shape, float radius, float crest = -1f, float rise = float.NaN)
    {
        silhouette = shape;
        cornerRadius = radius;
        if (crest >= 0f)
        {
            crestRadius = crest;
            crestBlend = crest * 0.75f;
        }

        if (!float.IsNaN(rise))
        {
            crestRise = rise;
        }

        Refresh();
    }

    /// <summary>The bubble's tail, in canvas units.</summary>
    public void ConfigureTail(float width, float length)
    {
        tailWidth = width;
        tailLength = length;
        Refresh();
    }

    /// <summary>The notebook's ring margin, the sweep of its bottom right corner and its grid cell.</summary>
    public void ConfigureNotebook(float margin, float sweep, float cell)
    {
        ringMargin = margin;
        sweepRadius = sweep;
        gridCell = cell;
        Refresh();
    }

    /// <summary>
    /// The folder's open tab: <paramref name="centre"/> from the card's centre, its width, height
    /// and top corners, in canvas units. Called whenever another section opens.
    /// </summary>
    public void SetFolderTab(float centre, float width, float height, float radius)
    {
        if (Mathf.Approximately(centre, tabCentre) && Mathf.Approximately(width, tabWidth)
            && Mathf.Approximately(height, tabHeight) && Mathf.Approximately(radius, tabRadius))
        {
            return;
        }

        tabCentre = centre;
        tabWidth = width;
        tabHeight = height;
        tabRadius = radius;
        Refresh();
    }

    /// <summary>Switches the shooting star around the edge.</summary>
    public void SetEdgeComet(bool on)
    {
        edgeComet = on;
        Refresh();
    }

    private void Refresh()
    {
        RequestChannels();
        if (graphic != null)
        {
            graphic.SetVerticesDirty();
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        RequestChannels();
    }

    protected override void OnCanvasHierarchyChanged()
    {
        base.OnCanvasHierarchyChanged();
        RequestChannels();
    }

    protected override void OnTransformParentChanged()
    {
        base.OnTransformParentChanged();
        RequestChannels();
    }

    /// <summary>The canvas must pass TEXCOORD1-3 to the shader, or the shape arrives as zeros.</summary>
    private void RequestChannels()
    {
        Canvas canvas = graphic != null ? graphic.canvas : null;
        const AdditionalCanvasShaderChannels Needed = AdditionalCanvasShaderChannels.TexCoord1
                                                      | AdditionalCanvasShaderChannels.TexCoord2
                                                      | AdditionalCanvasShaderChannels.TexCoord3;
        if (canvas != null && (canvas.additionalShaderChannels & Needed) != Needed)
        {
            canvas.additionalShaderChannels |= Needed;
        }
    }

    /// <summary>How far the shape reaches outside the card's rectangle: left, bottom, right, top.</summary>
    public Vector4 Overhang()
    {
        switch (silhouette)
        {
            case UiPanelSilhouette.Cresta:
                return new Vector4(0f, 0f, 0f, Mathf.Max(0f, crestRise + crestRadius));
            case UiPanelSilhouette.Libro:
                return new Vector4(spineWidth, pageDepth, pageDepth, 0f);
            case UiPanelSilhouette.Globo:
                return new Vector4(0f, tailLength, 0f, 0f);
            case UiPanelSilhouette.Hoja:
            case UiPanelSilhouette.Capa:
                return new Vector4(ringMargin, 0f, 0f, 0f);
            case UiPanelSilhouette.Carpeta:
                return new Vector4(0f, 0f, 0f, tabHeight);
            default:
                return Vector4.zero;
        }
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || !UsesShapeShader())
        {
            return;
        }

        Color32 colour = graphic.color;
        if (vh.currentVertCount > 0)
        {
            UIVertex first = default;
            vh.PopulateUIVertex(ref first, 0);
            colour = first.color;
        }

        Rect rect = graphic.rectTransform.rect;
        Vector2 centre = rect.center;
        Vector2 half = rect.size * 0.5f;
        Vector4 overhang = Overhang() + Vector4.one * EdgeMargin;
        float left = rect.xMin - overhang.x;
        float bottom = rect.yMin - overhang.y;
        float right = rect.xMax + overhang.z;
        float top = rect.yMax + overhang.w;

        Vector4 shapeA;
        Vector4 shapeB = Vector4.zero;
        switch (silhouette)
        {
            case UiPanelSilhouette.Cresta:
                shapeA = new Vector4(2f, cornerRadius, crestRadius, crestRise);
                shapeB.x = crestBlend;
                break;
            case UiPanelSilhouette.Libro:
                shapeA = new Vector4(3f, cornerRadius, spineRadius, spineWidth);
                shapeB.x = pageDepth;
                break;
            case UiPanelSilhouette.Globo:
                shapeA = new Vector4(4f, cornerRadius, tailWidth, tailLength);
                break;
            case UiPanelSilhouette.Hoja:
                shapeA = new Vector4(5f, cornerRadius, ringMargin, holeSpacing);
                shapeB = new Vector4(sweepRadius, gridCell, 0f, 0f);
                break;
            case UiPanelSilhouette.Capa:
                shapeA = new Vector4(6f, cornerRadius, ringMargin, holeSpacing);
                shapeB = new Vector4(sweepRadius, gridCell, 0f, 0f);
                break;
            case UiPanelSilhouette.Pestana:
                shapeA = new Vector4(7f, cornerRadius, 0f, 0f);
                break;
            case UiPanelSilhouette.Carpeta:
                shapeA = new Vector4(8f, cornerRadius, tabCentre, tabWidth * 0.5f);
                shapeB = new Vector4(tabHeight, tabRadius, 0f, 0f);
                break;
            default:
                shapeA = new Vector4(1f, cornerRadius, 0f, 0f);
                break;
        }

        shapeB.z = ShapeMarker;
        shapeB.w = edgeComet ? 1f : 0f;

        vh.Clear();
        AddCorner(vh, new Vector2(left, bottom), centre, half, colour, shapeA, shapeB);
        AddCorner(vh, new Vector2(left, top), centre, half, colour, shapeA, shapeB);
        AddCorner(vh, new Vector2(right, top), centre, half, colour, shapeA, shapeB);
        AddCorner(vh, new Vector2(right, bottom), centre, half, colour, shapeA, shapeB);
        vh.AddTriangle(0, 1, 2);
        vh.AddTriangle(2, 3, 0);
    }

    private static void AddCorner(VertexHelper vh, Vector2 position, Vector2 centre, Vector2 half, Color32 colour, Vector4 shapeA, Vector4 shapeB)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.position = position;
        vertex.color = colour;
        // The shader draws the outline itself and does not read the sprite.
        vertex.uv0 = new Vector4(0.5f, 0.5f, 0f, 0f);
        vertex.uv1 = new Vector4(position.x - centre.x, position.y - centre.y, half.x, half.y);
        vertex.uv2 = shapeA;
        vertex.uv3 = shapeB;
        vh.AddVert(vertex);
    }

    private bool UsesShapeShader()
    {
        Material material = graphic.material;
        if (material == null || material.shader == null)
        {
            return false;
        }

        string name = material.shader.name;
        return name == GalaxyShaderName || name == PaperShaderName;
    }
}
