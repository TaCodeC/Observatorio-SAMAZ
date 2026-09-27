using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Placement data for Stellarium's constellation illustrations. Each figure pins three pixels
/// of its texture to three HIP stars; the star positions themselves always come from
/// <see cref="StellarVaultRenderer"/>, so the artwork follows the same HYG frame and horizon.
/// </summary>
[Serializable]
public sealed class ConstellationArtCatalog
{
    public const int AnchorsPerFigure = 3;

    public int schemaVersion;
    public string skyCulture;
    public string sourceName;
    public string sourceRepository;
    public string sourceCommit;
    public string sourceFileSha256;
    public string artAuthor;
    public string artLicense;
    public ConstellationArtFigure[] figures;

    private Dictionary<string, ConstellationArtFigure> figuresByCode;

    public IReadOnlyList<ConstellationArtFigure> Figures => figures ?? Array.Empty<ConstellationArtFigure>();
    public int FigureCount => figures == null ? 0 : figures.Length;

    public bool TryGetFigure(string code, out ConstellationArtFigure figure)
    {
        figure = null;
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        EnsureIndex();
        return figuresByCode.TryGetValue(code.Trim(), out figure);
    }

    internal void Validate()
    {
        if (schemaVersion != 1)
        {
            throw new InvalidOperationException($"Versión no compatible del catálogo de ilustraciones: {schemaVersion}.");
        }

        if (figures == null || figures.Length == 0)
        {
            throw new InvalidOperationException("El catálogo de ilustraciones no contiene figuras.");
        }

        EnsureIndex();
        for (int index = 0; index < figures.Length; index++)
        {
            ConstellationArtFigure figure = figures[index];
            if (figure == null || string.IsNullOrWhiteSpace(figure.code))
            {
                throw new InvalidOperationException("El catálogo de ilustraciones contiene una figura sin código.");
            }

            if (string.IsNullOrWhiteSpace(figure.texture))
            {
                throw new InvalidOperationException($"La ilustración de {figure.code} no indica su textura.");
            }

            if (figure.width <= 0 || figure.height <= 0)
            {
                throw new InvalidOperationException($"La ilustración de {figure.code} tiene un tamaño inválido.");
            }

            if (figure.anchors == null || figure.anchors.Length != AnchorsPerFigure)
            {
                throw new InvalidOperationException(
                    $"La ilustración de {figure.code} debe tener exactamente {AnchorsPerFigure} anclas."
                );
            }

            for (int anchorIndex = 0; anchorIndex < figure.anchors.Length; anchorIndex++)
            {
                ConstellationArtAnchor anchor = figure.anchors[anchorIndex];
                if (anchor == null || anchor.hip <= 0)
                {
                    throw new InvalidOperationException($"La ilustración de {figure.code} tiene un ancla HIP inválida.");
                }
            }
        }
    }

    private void EnsureIndex()
    {
        if (figuresByCode != null)
        {
            return;
        }

        figuresByCode = new Dictionary<string, ConstellationArtFigure>(StringComparer.OrdinalIgnoreCase);
        if (figures == null)
        {
            return;
        }

        for (int index = 0; index < figures.Length; index++)
        {
            ConstellationArtFigure figure = figures[index];
            if (figure == null || string.IsNullOrWhiteSpace(figure.code))
            {
                continue;
            }

            if (figuresByCode.ContainsKey(figure.code))
            {
                throw new InvalidOperationException($"El catálogo de ilustraciones repite el código {figure.code}.");
            }

            figuresByCode.Add(figure.code, figure);
        }
    }
}

[Serializable]
public sealed class ConstellationArtFigure
{
    public string code;
    public string texture;
    public string fileSha256;
    public int width;
    public int height;
    public ConstellationArtAnchor[] anchors;

    public string Code => code;
    public string TextureName => texture;
    public int Width => width;
    public int Height => height;
    public IReadOnlyList<ConstellationArtAnchor> Anchors => anchors ?? Array.Empty<ConstellationArtAnchor>();
}

/// <summary>A texture pixel (origin at the top-left, as authored) pinned to one HIP star.</summary>
[Serializable]
public sealed class ConstellationArtAnchor
{
    public int x;
    public int y;
    public int hip;

    public int X => x;
    public int Y => y;
    public int HipId => hip;
}

/// <summary>
/// Loads the generated placement resource. Like the line catalogue it ships inside the build,
/// so illustrations render fully offline on Quest.
/// </summary>
public static class ConstellationArtCatalogLoader
{
    public const string ResourcePath = "Constellations/ModernConstellationArt";
    public const string TextureResourceFolder = "Constellations/Art/";

    private static ConstellationArtCatalog cachedCatalog;

    public static ConstellationArtCatalog Load()
    {
        if (cachedCatalog != null)
        {
            return cachedCatalog;
        }

        TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
        if (asset == null)
        {
            throw new InvalidOperationException(
                $"No se encontró Resources/{ResourcePath}.json para las ilustraciones de constelaciones."
            );
        }

        ConstellationArtCatalog loaded = JsonUtility.FromJson<ConstellationArtCatalog>(asset.text);
        if (loaded == null)
        {
            throw new InvalidOperationException("No se pudo deserializar el catálogo de ilustraciones.");
        }

        loaded.Validate();
        cachedCatalog = loaded;
        return cachedCatalog;
    }

    public static bool TryLoad(out ConstellationArtCatalog catalog, out string error)
    {
        try
        {
            catalog = Load();
            error = null;
            return true;
        }
        catch (Exception exception)
        {
            catalog = null;
            error = exception.Message;
            return false;
        }
    }

    public static Texture2D LoadTexture(ConstellationArtFigure figure)
    {
        return figure == null ? null : Resources.Load<Texture2D>(TextureResourceFolder + figure.texture);
    }
}
