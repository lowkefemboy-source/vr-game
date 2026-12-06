using UnityEditor;
using UnityEngine;

/// <summary>Import settings for the recorded gore sounds in Resources/GoreFoley: mono, unpacked when loaded so they play instantly.</summary>
public class GoreFoleyImport : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.Contains("/GoreFoley/")) return;
        var importer = (AudioImporter)assetImporter;
        importer.forceToMono = true;
        importer.loadInBackground = false;
        var s = importer.defaultSampleSettings;
        s.loadType = AudioClipLoadType.DecompressOnLoad;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = 0.7f;
        importer.defaultSampleSettings = s;
    }
}
