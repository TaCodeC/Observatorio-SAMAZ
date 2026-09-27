using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for the Stellarium constellation illustrations. They are shaded grey figures
/// read as additive intensity, so one channel is enough; mipmaps with trilinear filtering keep
/// the fine ink from shimmering when the headset moves.
/// </summary>
public sealed class ConstellationArtTexturePostprocessor : AssetPostprocessor
{
    private const string ArtFolder = "Assets/Resources/Constellations/Art/";
    private const int MaxArtTextureSize = 512;

    public override uint GetVersion()
    {
        return 2;
    }

    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(ArtFolder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        TextureImporter importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Default;
        importer.textureShape = TextureImporterShape.Texture2D;
        // Single-channel formats have no sRGB variant; the shader treats the value as linear
        // intensity, which is also how Stellarium blends the artwork.
        importer.sRGBTexture = false;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.mipmapEnabled = true;
        importer.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = 4;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.isReadable = false;
        importer.maxTextureSize = MaxArtTextureSize;
        importer.textureCompression = TextureImporterCompression.Uncompressed;

        // Uncompressed on purpose: the shader turns the ink into light by comparing the sharp and
        // slightly blurred texture, which amplifies the 4x4 block error of BC4/EAC into a visible
        // grid over soft shading. All 85 images take about 15 MB with mipmaps.
        SetUncompressed(importer, "Android");
        SetUncompressed(importer, "Standalone");
    }

    private static void SetUncompressed(TextureImporter importer, string platform)
    {
        importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = platform,
            overridden = true,
            maxTextureSize = MaxArtTextureSize,
            format = TextureImporterFormat.R8,
            textureCompression = TextureImporterCompression.Uncompressed
        });
    }
}
