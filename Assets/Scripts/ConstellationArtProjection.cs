using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stellarium's placement of one constellation illustration: an affine map from three anchor
/// pixels to the plane through their three stars, pushed back onto the unit sphere. The mesh and
/// the star clearance mask both go through this type, so they can never disagree.
/// </summary>
public readonly struct ConstellationArtProjection
{
    // Anchors are integer pixels on images of at least 128 px; anything below one square pixel
    // means collinear anchors and an unusable placement.
    private const float MinimumAnchorDeterminant = 1f;

    private readonly Vector2 pixel0;
    private readonly Vector2 edge1;
    private readonly Vector2 edge2;
    private readonly float inverseDeterminant;
    private readonly Vector3 direction0;
    private readonly Vector3 skyEdge1;
    private readonly Vector3 skyEdge2;
    private readonly Vector3 planeNormal;
    private readonly float planeOffset;
    private readonly float gram11;
    private readonly float gram12;
    private readonly float gram22;
    private readonly float inverseGramDeterminant;
    private readonly float width;
    private readonly float height;

    private ConstellationArtProjection(
        Vector2 pixel0,
        Vector2 edge1,
        Vector2 edge2,
        float inverseDeterminant,
        Vector3 direction0,
        Vector3 skyEdge1,
        Vector3 skyEdge2,
        float width,
        float height)
    {
        this.pixel0 = pixel0;
        this.edge1 = edge1;
        this.edge2 = edge2;
        this.inverseDeterminant = inverseDeterminant;
        this.direction0 = direction0;
        this.skyEdge1 = skyEdge1;
        this.skyEdge2 = skyEdge2;
        this.width = width;
        this.height = height;
        planeNormal = Vector3.Cross(skyEdge1, skyEdge2);
        planeOffset = Vector3.Dot(planeNormal, direction0);
        gram11 = Vector3.Dot(skyEdge1, skyEdge1);
        gram12 = Vector3.Dot(skyEdge1, skyEdge2);
        gram22 = Vector3.Dot(skyEdge2, skyEdge2);
        float gramDeterminant = gram11 * gram22 - gram12 * gram12;
        inverseGramDeterminant = gramDeterminant > 0f ? 1f / gramDeterminant : 0f;
    }

    /// <summary>
    /// Builds the placement from the current directions of the figure's three anchor stars.
    /// Stellarium solves it in J2000; the celestial frame is a rotation, which commutes with the
    /// affine combination and the normalisation, so the rendered directions give the same result.
    /// </summary>
    public static bool TryCreate(
        ConstellationArtFigure figure,
        Vector3 anchorDirection0,
        Vector3 anchorDirection1,
        Vector3 anchorDirection2,
        out ConstellationArtProjection projection)
    {
        projection = default;
        if (figure == null || figure.Width <= 0 || figure.Height <= 0)
        {
            return false;
        }

        IReadOnlyList<ConstellationArtAnchor> anchors = figure.Anchors;
        if (anchors.Count != ConstellationArtCatalog.AnchorsPerFigure)
        {
            return false;
        }

        // Texture space with the origin at the bottom-left, as Stellarium flips it (sizeY - y).
        Vector2 firstPixel = new Vector2(anchors[0].X, figure.Height - anchors[0].Y);
        Vector2 firstEdge = new Vector2(anchors[1].X, figure.Height - anchors[1].Y) - firstPixel;
        Vector2 secondEdge = new Vector2(anchors[2].X, figure.Height - anchors[2].Y) - firstPixel;
        float determinant = firstEdge.x * secondEdge.y - firstEdge.y * secondEdge.x;
        if (Mathf.Abs(determinant) < MinimumAnchorDeterminant)
        {
            return false;
        }

        Vector3 firstSkyEdge = anchorDirection1 - anchorDirection0;
        Vector3 secondSkyEdge = anchorDirection2 - anchorDirection0;
        if (Vector3.Cross(firstSkyEdge, secondSkyEdge).sqrMagnitude <= 1e-12f)
        {
            return false;
        }

        projection = new ConstellationArtProjection(
            firstPixel,
            firstEdge,
            secondEdge,
            1f / determinant,
            anchorDirection0,
            firstSkyEdge,
            secondSkyEdge,
            figure.Width,
            figure.Height
        );
        return true;
    }

    /// <summary>Texture coordinate (origin bottom-left) to a unit direction on the dome.</summary>
    public bool TryProject(Vector2 uv, out Vector3 direction)
    {
        Vector2 offset = new Vector2(uv.x * width, uv.y * height) - pixel0;
        float weight1 = (offset.x * edge2.y - offset.y * edge2.x) * inverseDeterminant;
        float weight2 = (edge1.x * offset.y - edge1.y * offset.x) * inverseDeterminant;
        Vector3 planePoint = direction0 + skyEdge1 * weight1 + skyEdge2 * weight2;
        if (planePoint.sqrMagnitude <= 0.000001f)
        {
            direction = Vector3.zero;
            return false;
        }

        direction = planePoint.normalized;
        return true;
    }

    /// <summary>
    /// Inverse of <see cref="TryProject"/>: where a sky direction falls on the texture. Fails for
    /// directions on the far side of the sky, which never meet the anchor plane in front.
    /// </summary>
    public bool TryUnproject(Vector3 direction, out Vector2 uv)
    {
        uv = Vector2.zero;
        float facing = Vector3.Dot(planeNormal, direction);
        if (Mathf.Abs(facing) <= 1e-12f || facing * planeOffset <= 0f || inverseGramDeterminant <= 0f)
        {
            return false;
        }

        Vector3 relative = direction * (planeOffset / facing) - direction0;
        float along1 = Vector3.Dot(skyEdge1, relative);
        float along2 = Vector3.Dot(skyEdge2, relative);
        float weight1 = (gram22 * along1 - gram12 * along2) * inverseGramDeterminant;
        float weight2 = (gram11 * along2 - gram12 * along1) * inverseGramDeterminant;
        Vector2 pixel = pixel0 + edge1 * weight1 + edge2 * weight2;
        uv = new Vector2(pixel.x / width, pixel.y / height);
        return true;
    }
}
