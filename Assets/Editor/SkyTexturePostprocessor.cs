using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for full-sky maps in Resources/Sky. They hold asinh-encoded linear data that
/// the shader decodes, so sRGB conversion must stay off; the plate carrée map repeats in right
/// ascension and clamps at the poles.
/// </summary>
public sealed class SkyTexturePostprocessor : AssetPostprocessor
{
    private const string SkyFolder = "Assets/Resources/Sky/";
    private const int MaxSkyTextureSize = 4096;

    public override uint GetVersion()
    {
        return 1;
    }

    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(SkyFolder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        TextureImporter importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Default;
        importer.textureShape = TextureImporterShape.Texture2D;
        importer.sRGBTexture = false;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.mipmapEnabled = true;
        importer.mipmapFilter = TextureImporterMipFilter.BoxFilter;
        importer.wrapModeU = TextureWrapMode.Repeat;
        importer.wrapModeV = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = 2;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.isReadable = false;
        importer.maxTextureSize = MaxSkyTextureSize;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;

        // About 8 MB with mipmaps on Quest; the map is smooth, so ASTC 6x6 blocks do not show.
        SetPlatform(importer, "Android", TextureImporterFormat.ASTC_6x6);
        SetPlatform(importer, "Standalone", TextureImporterFormat.BC7);
    }

    private static void SetPlatform(TextureImporter importer, string platform, TextureImporterFormat format)
    {
        importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = platform,
            overridden = true,
            maxTextureSize = MaxSkyTextureSize,
            format = format,
            textureCompression = TextureImporterCompression.CompressedHQ
        });
    }
}
