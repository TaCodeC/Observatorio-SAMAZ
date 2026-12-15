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
    private const int MaxSkyTextureSize = 8192;

    public override uint GetVersion()
    {
        return 3;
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

        // ASTC 4x4 (1 byte per texel, about 43 MB with mipmaps for the 8k map). The 8k map has
        // ≈22.8 px per degree, the Quest 3S's density at render scale 1.2: the 4k map showed
        // each of its texels twice as large in the headset (soft, blotchy), and 6x6 blocks had
        // covered some 11 screen pixels each.
        SetPlatform(importer, "Android", TextureImporterFormat.ASTC_4x4);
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
