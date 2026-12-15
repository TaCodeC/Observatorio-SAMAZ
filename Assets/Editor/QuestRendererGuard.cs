using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Keeps URP's regular post-processing on the renderers Android uses. Meta's Project Setup Tool
/// recommends "On-Tile Post Processing": it adds <see cref="OnTilePostProcessFeature"/>, removes
/// the renderer's post-process data and turns on Tile-Only Mode. Together with the 4x MSAA it
/// also recommends, the on-tile pass is invalid on the Quest 3S every frame (logcat: "RenderPass:
/// Attachment 1 was created with 1 samples but 4 samples were requested"), so nothing is drawn and
/// the headset stays on the blinking Unity logo while the scene keeps running and speaking
/// (2026-11-30). On-tile post-processing has no Bloom either, and the sky's volume uses it.
///
/// The same tool's «Disable HDR» clips every star core to 1, so all stars become the same dull
/// dot and the bloom (threshold 1) never lights them.
///
/// Every Android build and SAMAZ ▸ Quest ▸ Configurar proyecto para Meta Quest undo both
/// recommendations and say so in the console; nothing else on the renderer is touched.
/// </summary>
public static class QuestRendererGuard
{
    private const string DefaultPostProcessDataPath =
        "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

    /// <summary>Returns how many pipeline assets and renderers had to be restored.</summary>
    public static int RestoreRegularPostProcessing()
    {
        List<RenderPipelineAsset> pipelineAssets = new List<RenderPipelineAsset>();
        QualitySettings.GetAllRenderPipelineAssetsForPlatform("Android", ref pipelineAssets);

        HashSet<UniversalRendererData> seen = new HashSet<UniversalRendererData>();
        List<string> restoredRenderers = new List<string>();
        List<string> restoredHdr = new List<string>();
        foreach (RenderPipelineAsset pipelineAsset in pipelineAssets)
        {
            // Package assets (the build profile's quality level points at URP's own) are read-only.
            if (pipelineAsset is not UniversalRenderPipelineAsset urp || !IsProjectAsset(urp))
            {
                continue;
            }

            // The stars' cores are brighter than 1 and the bloom starts at 1: without HDR every
            // star is clipped to the same dull dot. Meta's tool recommends turning it off.
            if (!urp.supportsHDR)
            {
                urp.supportsHDR = true;
                EditorUtility.SetDirty(urp);
                AssetDatabase.SaveAssetIfDirty(urp);
                restoredHdr.Add(AssetDatabase.GetAssetPath(urp));
            }

            foreach (ScriptableRendererData data in urp.rendererDataList)
            {
                if (data is UniversalRendererData renderer && IsProjectAsset(renderer) && seen.Add(renderer) && Restore(renderer))
                {
                    restoredRenderers.Add(AssetDatabase.GetAssetPath(renderer));
                }
            }
        }

        if (restoredRenderers.Count > 0)
        {
            Debug.LogWarning(
                "Post-procesado normal de URP restaurado en " + string.Join(", ", restoredRenderers) + ". "
                + "El «On-Tile Post Processing» del Project Setup Tool de Meta (Tile-Only Mode) deja el visor "
                + "en el logo de Unity con MSAA 4x y no tiene Bloom; ignora esa recomendación en "
                + "Meta XR ▸ Project Setup Tool.");
        }

        if (restoredHdr.Count > 0)
        {
            Debug.LogWarning(
                "HDR encendido otra vez en " + string.Join(", ", restoredHdr) + ". Sin HDR todas las estrellas "
                + "se recortan al mismo punto apagado y el Bloom no las hace brillar; ignora «Disable HDR» en "
                + "Meta XR ▸ Project Setup Tool.");
        }

        return restoredRenderers.Count + restoredHdr.Count;
    }

    private static bool IsProjectAsset(Object asset)
    {
        return AssetDatabase.GetAssetPath(asset).StartsWith("Assets/", System.StringComparison.Ordinal);
    }

    private static bool Restore(UniversalRendererData renderer)
    {
        bool changed = false;
        List<ScriptableRendererFeature> features = renderer.rendererFeatures;
        for (int i = features.Count - 1; i >= 0; i--)
        {
            if (features[i] is OnTilePostProcessFeature onTile)
            {
                features.RemoveAt(i);
                AssetDatabase.RemoveObjectFromAsset(onTile);
                Object.DestroyImmediate(onTile, true);
                changed = true;
            }
        }

        if (renderer.tileOnlyMode)
        {
            renderer.tileOnlyMode = false;
            changed = true;
        }

        if (renderer.postProcessData == null)
        {
            renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(DefaultPostProcessDataPath);
            changed = true;
        }

        if (changed)
        {
            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssetIfDirty(renderer);
        }

        return changed;
    }
}

/// <summary>Also covers builds started from the Build Profiles window, which skip BuildScript.</summary>
internal sealed class QuestRendererBuildProcessor : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform == BuildTarget.Android)
        {
            QuestRendererGuard.RestoreRegularPostProcessing();
        }
    }
}
