using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>
/// In-headset performance read-out for tuning the Quest build. It is on from the start
/// (VrRigController.showPerformanceReadout); the Cielo page's «FPS» switch or a click of the left
/// thumbstick hides it. While visible, the left stick compares rendering costs on the device:
///   ←/→  preset: full → full with the compositor's sharpening → Milky Way one mip softer →
///        the previous contrast (background lifted, no black point) → background as on the PC
///        (neither lifted nor black point) → URP's post-processing pass as before (bloom,
///        tonemapping in the pass) → dark ground instead of the sea → without the compositor's
///        automatic filtering (on by default, VrRigController.eyeBufferSharpening: Meta picks the
///        eye buffer's filter itself; the buffer at 1.4 is larger than the panel, and a plain
///        bilinear reduction can make stars and the Milky Way's fine light shimmer) → the Milky
///        Way without colour (grey, as the naked eye sees it; at the headset's low brightness its
///        warm tint read as brown in a recording of the left eye)
/// Holding the thumbstick click (VrRigController) runs a benchmark: render scales 1.4, 1.5 and
/// 1.6, each with the authored fixed foveation and without it, 5 s each, twice, logged as "PERF bench" lines to
/// read against the VrApi GPU times in logcat; then everything returns as it was. In a
/// development build it also starts when a file named "samaz_bench" appears in the app's
/// persistent data folder (adb shell touch /sdcard/Android/data/com.samaz.observatorio/files/samaz_bench),
/// so it can be run from the computer while the headset is in use.
///   ↑/↓  render scale in steps of 0.1
/// Nothing is saved: presets and scale return to the authored values when the scene unloads.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrPerformanceHud : MonoBehaviour
{
    private static readonly string[] PresetNames =
    {
        "Completo",
        "Completo + nitidez del compositor",
        "Vía Láctea suavizada",
        "Contraste anterior (fondo aclarado)",
        "Fondo como en PC",
        "Posprocesado de Unity (como antes)",
        "Suelo oscuro (sin mar)",
        "Sin filtro del compositor (como antes)",
        "Vía Láctea sin color (como a simple vista)",
        "Resolución dinámica 1.4–1.6",
        "Sin foveado (orilla nítida, cuesta 3–7 ms)"
    };

    // Meta's dynamic resolution (preset 9): the eye texture at the top scale, and the runtime
    // renders a smaller part of it when the GPU is busy, never below the bottom scale. Measured on
    // 2026-12-14: 1.6 fits the light views (10 ms) but not «Dibujos» with the menu (13.8 ms).
    private const float DynamicMinScale = 1.4f;
    private const float DynamicMaxScale = 1.6f;
    private float nextDynamicLog;

    private const float SampleWindowSeconds = 0.5f;
    private const float MinRenderScale = 0.5f;
    private const float MaxRenderScale = 1.6f;

    private readonly FrameTiming[] frameTimings = new FrameTiming[1];
    private GameObject canvasObject;
    private Text label;
    private Camera viewCamera;
    private UniversalAdditionalCameraData cameraData;
    private UniversalRenderPipelineAsset pipelineAsset;
    private SkyBackgroundRenderer skyBackground;
    private Bloom bloom;
    private bool authoredBloomActive;
    private bool authoredPostProcessing;
    private float authoredRenderScale;
    private float authoredFoveation = -1f;
    private SkyGroundStyle authoredGroundStyle;
    private OVRPlugin.LayerSharpenType authoredSharpening;
    private float authoredBackgroundGain;
    private float authoredMilkyWayLodBias;
    private float authoredBlackPoint;
    private float authoredMilkyWaySaturation;
    private bool authoredAllowHdr;
    private float authoredInShaderTonemap;
    private static readonly int InShaderTonemapId = Shader.PropertyToID("_SamazInShaderTonemap");
    private bool authoredStateCaptured;
    private int preset;
    private int frames;
    private float windowSeconds;
    private float worstFrameSeconds;
    private double gpuMillisecondsSum;
    private int gpuSamples;

    public bool Visible => canvasObject != null && canvasObject.activeSelf;

    private void Awake()
    {
        viewCamera = GetComponent<Camera>();
    }

    private void OnDestroy()
    {
        RestoreAuthoredState();
        if (canvasObject != null)
        {
            Destroy(canvasObject);
        }
    }

    public void SetVisible(bool value)
    {
        if (value && canvasObject == null)
        {
            BuildLabel();
        }

        if (canvasObject != null)
        {
            canvasObject.SetActive(value);
        }
    }

    public void StepPreset(int direction)
    {
        CaptureAuthoredState();
        ApplyPreset((preset + direction + PresetNames.Length) % PresetNames.Length);
    }

    private void ApplyPreset(int index)
    {
        preset = index;
        // Preset 5 brings URP's post-processing pass back (bloom and tonemapping in it, HDR).
        bool unityPost = preset == 5;
        if (cameraData != null)
        {
            cameraData.renderPostProcessing = unityPost || authoredPostProcessing;
        }

        if (viewCamera != null)
        {
            viewCamera.allowHDR = unityPost || authoredAllowHdr;
        }

        Shader.SetGlobalFloat(InShaderTonemapId, unityPost ? 0f : authoredInShaderTonemap);

        if (skyBackground != null)
        {
            skyBackground.SetGroundStyle(preset == 6 ? SkyGroundStyle.Tierra : authoredGroundStyle);
            skyBackground.HeadsetMilkyWayLodBias = preset == 2 ? authoredMilkyWayLodBias + 1f : authoredMilkyWayLodBias;
            skyBackground.HeadsetBackgroundGain = preset == 4 ? 1f : authoredBackgroundGain;
            skyBackground.HeadsetBlackPoint = preset == 3 || preset == 4 ? 0f : authoredBlackPoint;
            skyBackground.MilkyWaySaturation = preset == 8 ? 0f : authoredMilkyWaySaturation;
        }

        ApplyDynamicResolution(preset == 9);
        // Preset 10: no fixed foveation, which shades the edge of the view in blocks of pixels;
        // the user saw "squares" in the dense yellow star clouds of the Milky Way's centre.
        if (benchStep < 0)
        {
            SetFoveation(preset == 10 ? 0f : authoredFoveation);
        }

        if (OVRManager.instance != null)
        {
            OVRManager.instance.sharpenType = preset == 1 ? OVRPlugin.LayerSharpenType.Quality
                : preset == 7 ? OVRPlugin.LayerSharpenType.None
                : authoredSharpening;
        }
    }

    public void StepRenderScale(int direction)
    {
        CaptureAuthoredState();
        if (pipelineAsset == null)
        {
            return;
        }

        float scale = Mathf.Round((pipelineAsset.renderScale + 0.1f * direction) * 10f) / 10f;
        pipelineAsset.renderScale = Mathf.Clamp(scale, MinRenderScale, MaxRenderScale);
    }

    // ───────────────────────────── Benchmark ─────────────────────────────

    // How much headroom is left above the shipped 1.4 with low foveation: higher scales, and
    // each without fixed foveation (sharper at the edge of the view). Foveation -1 keeps the
    // authored level. The lower scales, URP's post-processing (13.7 ms at 1.4) and the
    // compositor's filter (no cost) were measured on 2026-12-07.
    private static readonly (string Name, float Scale, int Preset, float Foveation)[] BenchSteps =
    {
        ("escala 1.4", 1.4f, 0, -1f),
        ("1.4 sin foveado", 1.4f, 0, 0f),
        ("escala 1.5", 1.5f, 0, -1f),
        ("1.5 sin foveado", 1.5f, 0, 0f),
        ("escala 1.6", 1.6f, 0, -1f),
        ("1.6 sin foveado", 1.6f, 0, 0f),
    };

    private const float BenchStepSeconds = 5f;
    private const string BenchTriggerFile = "samaz_bench";
    private const float BenchTriggerCheckSeconds = 2f;
    private float nextBenchTriggerCheck;
    private const int BenchRounds = 2;
    private int benchStep = -1;
    private float benchStepEnds;

    public bool Benchmarking => benchStep >= 0;

    /// <summary>Starts the benchmark (see the class summary); the player should look at the sky and keep still.</summary>
    public void StartBenchmark()
    {
        CaptureAuthoredState();
        SetVisible(true);
        benchStep = 0;
        ApplyBenchStep();
    }

    private void ApplyBenchStep()
    {
        if (benchStep >= BenchSteps.Length * BenchRounds)
        {
            benchStep = -1;
            ApplyPreset(0);
            if (pipelineAsset != null)
            {
                pipelineAsset.renderScale = authoredRenderScale;
            }

            SetFoveation(authoredFoveation);
            Debug.Log("PERF bench end");
            return;
        }

        var step = BenchSteps[benchStep % BenchSteps.Length];
        ApplyPreset(step.Preset);
        if (pipelineAsset != null)
        {
            pipelineAsset.renderScale = step.Scale;
        }

        SetFoveation(step.Foveation >= 0f ? step.Foveation : authoredFoveation);
        benchStepEnds = Time.unscaledTime + BenchStepSeconds;
        Debug.Log($"PERF bench step={benchStep} cfg={step.Name} scale={step.Scale:0.0} preset={step.Preset} foveado={(step.Foveation >= 0f ? step.Foveation : authoredFoveation):0.00}");
    }

    /// <summary>
    /// Turns Meta's dynamic resolution on (between <see cref="DynamicMinScale"/> and
    /// <see cref="DynamicMaxScale"/>) or back off, returning to the authored render scale.
    /// </summary>
    private void ApplyDynamicResolution(bool on)
    {
        OVRManager manager = OVRManager.instance;
        if (manager == null || manager.enableDynamicResolution == on)
        {
            return;
        }

        if (on)
        {
            manager.minDynamicResolutionScale = DynamicMinScale;
            manager.maxDynamicResolutionScale = DynamicMaxScale;
            // Also raises the eye texture (and URP's render scale) to the top scale.
            manager.EnableDynamicResolution(true);
            Debug.Log($"PERF dinámica encendida {DynamicMinScale:0.0}–{DynamicMaxScale:0.0}");
            return;
        }

        manager.enableDynamicResolution = false;
        XRSettings.renderViewportScale = 1f;
        if (pipelineAsset != null)
        {
            pipelineAsset.renderScale = authoredRenderScale;
        }

        Debug.Log("PERF dinámica apagada");
    }

    /// <summary>Fixed foveation for a benchmark step (0 = off); a negative level leaves it alone.</summary>
    private static void SetFoveation(float level)
    {
        XRDisplaySubsystem display = VrRuntime.Display;
        if (display != null && level >= 0f)
        {
            display.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.None;
            display.foveatedRenderingLevel = level;
        }
    }

    private void CheckBenchTrigger()
    {
        if (!Debug.isDebugBuild || benchStep >= 0 || Time.unscaledTime < nextBenchTriggerCheck)
        {
            return;
        }

        nextBenchTriggerCheck = Time.unscaledTime + BenchTriggerCheckSeconds;
        string trigger = Path.Combine(Application.persistentDataPath, BenchTriggerFile);
        if (File.Exists(trigger))
        {
            File.Delete(trigger);
            StartBenchmark();
        }
    }

    private void Update()
    {
        CheckBenchTrigger();
        if (benchStep >= 0 && Time.unscaledTime >= benchStepEnds)
        {
            benchStep++;
            ApplyBenchStep();
        }

        if (!Visible)
        {
            return;
        }

        float delta = Time.unscaledDeltaTime;
        frames++;
        windowSeconds += delta;
        worstFrameSeconds = Mathf.Max(worstFrameSeconds, delta);

        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, frameTimings) > 0 && frameTimings[0].gpuFrameTime > 0d)
        {
            gpuMillisecondsSum += frameTimings[0].gpuFrameTime;
            gpuSamples++;
        }

        if (windowSeconds < SampleWindowSeconds)
        {
            return;
        }

        float fps = frames / windowSeconds;
        string gpu = gpuSamples > 0 ? $"{gpuMillisecondsSum / gpuSamples:0.0} ms" : "n/d";
        XRDisplaySubsystem display = VrRuntime.Display;
        string refresh = display != null && display.TryGetDisplayRefreshRate(out float hertz) ? $"{hertz:0} Hz" : "?";
        float renderScale = pipelineAsset != null ? pipelineAsset.renderScale : 1f;
        bool dynamic = OVRManager.instance != null && OVRManager.instance.enableDynamicResolution;
        if (dynamic)
        {
            // The scale actually rendered this frame.
            renderScale *= XRSettings.renderViewportScale;
            if (Time.unscaledTime >= nextDynamicLog)
            {
                nextDynamicLog = Time.unscaledTime + 2f;
                Debug.Log($"PERF dinámica escala={renderScale:0.00}");
            }
        }

        string hint = benchStep >= 0
            ? $"Midiendo {benchStep + 1} de {BenchSteps.Length * BenchRounds}: mira el cielo y no te muevas"
            : "Palanca izquierda: ←/→ calidad, ↑/↓ escala; mantén el clic para medir";
        label.text =
            $"{fps:0} fps (pantalla {refresh})   peor cuadro {worstFrameSeconds * 1000f:0.0} ms   GPU {gpu}\n"
            + $"Escala {renderScale:0.00}{(dynamic ? " (dinámica)" : string.Empty)}  ·  {PresetNames[preset]}\n"
            + hint;
        label.color = fps >= 71f ? new Color(0.6f, 1f, 0.7f) : fps >= 60f ? new Color(1f, 0.9f, 0.5f) : new Color(1f, 0.55f, 0.5f);

        frames = 0;
        windowSeconds = 0f;
        worstFrameSeconds = 0f;
        gpuMillisecondsSum = 0d;
        gpuSamples = 0;
    }

    private void CaptureAuthoredState()
    {
        if (authoredStateCaptured)
        {
            return;
        }

        authoredStateCaptured = true;
        cameraData = viewCamera != null ? viewCamera.GetComponent<UniversalAdditionalCameraData>() : null;
        authoredPostProcessing = cameraData != null && cameraData.renderPostProcessing;
        authoredAllowHdr = viewCamera != null && viewCamera.allowHDR;
        authoredInShaderTonemap = Shader.GetGlobalFloat(InShaderTonemapId);

        pipelineAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        authoredRenderScale = pipelineAsset != null ? pipelineAsset.renderScale : 1f;

        authoredSharpening = OVRManager.instance != null ? OVRManager.instance.sharpenType : OVRPlugin.LayerSharpenType.None;
        XRDisplaySubsystem foveationDisplay = VrRuntime.Display;
        authoredFoveation = foveationDisplay != null ? foveationDisplay.foveatedRenderingLevel : -1f;
        skyBackground = FindAnyObjectByType<SkyBackgroundRenderer>();
        authoredGroundStyle = skyBackground != null ? skyBackground.GroundStyle : SkyGroundStyle.Oceano;
        authoredBackgroundGain = skyBackground != null ? skyBackground.HeadsetBackgroundGain : 2f;
        authoredMilkyWayLodBias = skyBackground != null ? skyBackground.HeadsetMilkyWayLodBias : 0f;
        authoredBlackPoint = skyBackground != null ? skyBackground.HeadsetBlackPoint : 0f;
        authoredMilkyWaySaturation = skyBackground != null ? skyBackground.MilkyWaySaturation : 0f;

        foreach (Volume volume in FindObjectsByType<Volume>())
        {
            // `profile` is this volume's private copy; the shared asset is never modified.
            if (volume.sharedProfile != null && volume.profile.TryGet(out Bloom found))
            {
                bloom = found;
                authoredBloomActive = found.active;
                break;
            }
        }
    }

    private void RestoreAuthoredState()
    {
        if (!authoredStateCaptured)
        {
            return;
        }

        ApplyDynamicResolution(false);
        // The pipeline asset is shared (and a real file in the Editor), so it must not keep a test value.
        if (pipelineAsset != null)
        {
            pipelineAsset.renderScale = authoredRenderScale;
        }

        SetFoveation(authoredFoveation);

        if (OVRManager.instance != null)
        {
            OVRManager.instance.sharpenType = authoredSharpening;
        }

        if (skyBackground != null)
        {
            skyBackground.HeadsetBackgroundGain = authoredBackgroundGain;
            skyBackground.HeadsetMilkyWayLodBias = authoredMilkyWayLodBias;
            skyBackground.HeadsetBlackPoint = authoredBlackPoint;
            skyBackground.MilkyWaySaturation = authoredMilkyWaySaturation;
        }

        if (cameraData != null)
        {
            cameraData.renderPostProcessing = authoredPostProcessing;
        }

        if (viewCamera != null)
        {
            viewCamera.allowHDR = authoredAllowHdr;
        }

        Shader.SetGlobalFloat(InShaderTonemapId, authoredInShaderTonemap);
    }

    private void BuildLabel()
    {
        CaptureAuthoredState();
        canvasObject = new GameObject("VR Performance HUD", typeof(Canvas), typeof(CanvasScaler));
        canvasObject.GetComponent<Canvas>().sortingOrder = 200;

        GameObject textObject = new GameObject("Read-out", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(canvasObject.transform, false);
        label = textObject.GetComponent<Text>();
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null)
        {
            label.font = font;
        }

        label.fontSize = 22;
        label.alignment = TextAnchor.LowerCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        label.text = "Midiendo…";

        // Bottom centre of the same 1920×1080 frame the other HUD panels use.
        RectTransform rect = label.rectTransform;
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 230f);
        rect.sizeDelta = new Vector2(900f, 90f);

        canvasObject.AddComponent<VrHudCanvas>().Initialize(viewCamera);
    }
}
