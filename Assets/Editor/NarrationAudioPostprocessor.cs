using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for narration clips in Resources/Narration. A voice needs neither stereo
/// nor full-rate audio: mono Vorbis kept compressed in memory takes a fraction of the APK and
/// of Quest's RAM, and each clip is decoded only while it plays.
/// </summary>
public sealed class NarrationAudioPostprocessor : AssetPostprocessor
{
    private const string NarrationFolder = "Assets/Resources/Narration/";

    public override uint GetVersion()
    {
        return 1;
    }

    private void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith(NarrationFolder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        AudioImporter importer = (AudioImporter)assetImporter;
        importer.forceToMono = true;
        importer.loadInBackground = true;

        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.CompressedInMemory;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = 0.5f;
        settings.preloadAudioData = false;
        importer.defaultSampleSettings = settings;
    }
}
