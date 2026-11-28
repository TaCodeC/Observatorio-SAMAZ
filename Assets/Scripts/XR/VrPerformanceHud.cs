using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>
/// In-headset performance read-out for tuning the Quest build. It is hidden until the left
/// thumbstick is clicked. While visible, the left stick compares rendering costs on the device:
///   ←/→  quality preset (full → no bloom → no post-processing → no post-processing, dark ground)
///   ↑/↓  render scale in steps of 0.1
/// Nothing is saved: presets and scale return to the authored values when the scene unloads.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrPerformanceHud : MonoBehaviour
{
    private static readonly string[] PresetNames =
    {
        "Completo",
        "Sin bloom",
        "Sin posprocesado",
        "Sin posprocesado, suelo oscuro"
    };

    private const float SampleWindowSeconds = 0.5f;
    private const float MinRenderScale = 0.5f;
    private const float MaxRenderScale = 1.5f;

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
    private SkyGroundStyle authoredGroundStyle;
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
        preset = (preset + direction + PresetNames.Length) % PresetNames.Length;

        if (bloom != null)
        {
            bloom.active = authoredBloomActive && preset == 0;
        }

        if (cameraData != null)
        {
            cameraData.renderPostProcessing = authoredPostProcessing && preset < 2;
        }

        if (skyBackground != null)
        {
            skyBackground.SetGroundStyle(preset == 3 ? SkyGroundStyle.Tierra : authoredGroundStyle);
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

    private void Update()
    {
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

        label.text =
            $"{fps:0} fps (pantalla {refresh})   peor cuadro {worstFrameSeconds * 1000f:0.0} ms   GPU {gpu}\n"
            + $"Escala {renderScale:0.0}  ·  {PresetNames[preset]}\n"
            + "Palanca izquierda: ←/→ calidad, ↑/↓ escala";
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

        pipelineAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        authoredRenderScale = pipelineAsset != null ? pipelineAsset.renderScale : 1f;

        skyBackground = FindAnyObjectByType<SkyBackgroundRenderer>();
        authoredGroundStyle = skyBackground != null ? skyBackground.GroundStyle : SkyGroundStyle.Oceano;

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

        // The pipeline asset is shared (and a real file in the Editor), so it must not keep a test value.
        if (pipelineAsset != null)
        {
            pipelineAsset.renderScale = authoredRenderScale;
        }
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
