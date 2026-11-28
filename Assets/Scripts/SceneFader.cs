using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Fades the view to black and back across a scene change. It is a sphere around the eyes drawn
/// over everything (Shaders/ScreenFadeURP), so it works on a desktop screen and in the headset,
/// where screen-space overlays never reach the eyes; a short message can float in the dark. The
/// fader survives scene loads and follows whichever camera belongs to the active scene, so the
/// view stays black while the next scene wakes up and opens only once its sky is drawn.
/// </summary>
[DisallowMultipleComponent]
public sealed class SceneFader : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/ScreenFadeURP";
    private const float SphereRadiusMeters = 1f;
    private const int SortingOrder = 32000;
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private static SceneFader instance;

    private Material material;
    private MeshRenderer sphereRenderer;
    private Transform sphere;
    private GameObject labelObject;
    private CanvasGroup labelGroup;
    private Text label;
    private VrLazyFollow labelFollow;
    private Camera followedCamera;
    private float alpha;
    private float target;
    private float speed = float.PositiveInfinity;

    /// <summary>The fader of this session, created on first use.</summary>
    public static SceneFader Instance
    {
        get
        {
            if (instance == null)
            {
                GameObject faderObject = new GameObject("Scene Fader");
                DontDestroyOnLoad(faderObject);
                instance = faderObject.AddComponent<SceneFader>();
                instance.Build();
            }

            return instance;
        }
    }

    /// <summary>0 = clear view, 1 = black.</summary>
    public float Alpha => alpha;
    public bool IsSettled => Mathf.Approximately(alpha, target);

    public void FadeTo(float value, float seconds)
    {
        target = Mathf.Clamp01(value);
        speed = seconds > 0f ? 1f / seconds : float.PositiveInfinity;
    }

    /// <summary>Text shown in the dark while the fade is closed; empty hides it.</summary>
    public void SetMessage(string message)
    {
        if (label != null)
        {
            label.text = message ?? string.Empty;
        }
    }

    /// <summary>
    /// Keeps the view black until <paramref name="sceneName"/> is the active scene and its starry
    /// sky has its catalogue (or <paramref name="maxWaitSeconds"/> have passed), then opens it.
    /// </summary>
    public void OpenWhenSceneIsReady(string sceneName, float fadeSeconds, float maxWaitSeconds)
    {
        StopAllCoroutines();
        StartCoroutine(OpenWhenReady(sceneName, fadeSeconds, maxWaitSeconds));
    }

    private IEnumerator OpenWhenReady(string sceneName, float fadeSeconds, float maxWaitSeconds)
    {
        float waited = 0f;
        while (SceneManager.GetActiveScene().name != sceneName && waited < maxWaitSeconds)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        // The sky of the scene that just woke up, not the one of the scene being left.
        while (waited < maxWaitSeconds && !SkyReady(sceneName))
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        // A few more frames, so the first heavy frames (shader warm-up) happen in the dark.
        for (int frame = 0; frame < 10; frame++)
        {
            yield return null;
        }

        SetMessage(string.Empty);
        FadeTo(0f, fadeSeconds);
    }

    private static bool SkyReady(string sceneName)
    {
        foreach (StellarVaultRenderer vault in FindObjectsByType<StellarVaultRenderer>())
        {
            if (vault.gameObject.scene.name == sceneName && vault.IsCatalogReady)
            {
                return true;
            }
        }

        return false;
    }

    private void Build()
    {
        Shader shader = Resources.Load<Shader>(ShaderResourcePath);
        if (shader == null)
        {
            Debug.LogError("No se encontró el shader del fundido entre escenas.", this);
            return;
        }

        material = new Material(shader) { name = "Scene Fade (Runtime)", hideFlags = HideFlags.HideAndDontSave };
        GameObject sphereObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphereObject.name = "Fade Sphere";
        Destroy(sphereObject.GetComponent<Collider>());
        sphereObject.transform.SetParent(transform, false);
        sphereObject.transform.localScale = Vector3.one * SphereRadiusMeters * 2f;
        sphere = sphereObject.transform;
        sphereRenderer = sphereObject.GetComponent<MeshRenderer>();
        sphereRenderer.sharedMaterial = material;
        sphereRenderer.shadowCastingMode = ShadowCastingMode.Off;
        sphereRenderer.receiveShadows = false;
        sphereRenderer.lightProbeUsage = LightProbeUsage.Off;
        sphereRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        // After every menu and panel (their canvases use far lower orders).
        sphereRenderer.sortingOrder = SortingOrder;
        sphereRenderer.enabled = false;

        labelObject = new GameObject("Fade Message", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        labelObject.transform.SetParent(transform, false);
        Canvas canvas = labelObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = SortingOrder + 1;
        labelObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        labelGroup = labelObject.GetComponent<CanvasGroup>();
        labelGroup.alpha = 0f;
        labelGroup.interactable = false;
        labelGroup.blocksRaycasts = false;
        RectTransform root = (RectTransform)labelObject.transform;
        root.sizeDelta = new Vector2(900f, 120f);
        root.localScale = Vector3.one * 0.0011f;

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(root, false);
        label = textObject.GetComponent<Text>();
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.font = font != null ? font : Resources.GetBuiltinResource<Font>("Arial.ttf");
        label.fontSize = 44;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = new Color(1f, 0.93f, 0.72f, 1f);
        label.raycastTarget = false;
        RectTransform textRect = label.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        labelFollow = labelObject.AddComponent<VrLazyFollow>();
    }

    private void OnEnable()
    {
        Application.onBeforeRender += FollowCamera;
    }

    private void OnDisable()
    {
        Application.onBeforeRender -= FollowCamera;
    }

    private void OnDestroy()
    {
        if (material != null)
        {
            Destroy(material);
        }

        if (instance == this)
        {
            instance = null;
        }
    }

    private void LateUpdate()
    {
        alpha = Mathf.MoveTowards(alpha, target, speed * Time.unscaledDeltaTime);
        if (material != null)
        {
            material.SetColor(ColorId, new Color(0f, 0f, 0f, alpha));
            sphereRenderer.enabled = alpha > 0.001f;
        }

        if (labelGroup != null)
        {
            // The message only shows once the view is almost dark.
            labelGroup.alpha = Mathf.Clamp01((alpha - 0.7f) / 0.3f) * (string.IsNullOrEmpty(label.text) ? 0f : 1f);
        }

        FollowCamera();
    }

    /// <summary>Centres the sphere on the eyes of the active scene's camera (latest head pose).</summary>
    private void FollowCamera()
    {
        Camera view = ActiveSceneCamera();
        if (view == null || sphere == null)
        {
            return;
        }

        if (view != followedCamera)
        {
            followedCamera = view;
            labelFollow.Initialize(view.transform, Vector2.zero, 1.5f, 10f);
        }

        sphere.position = view.transform.position;
    }

    private static Camera ActiveSceneCamera()
    {
        Scene active = SceneManager.GetActiveScene();
        foreach (Camera camera in Camera.allCameras)
        {
            if (camera.CompareTag("MainCamera") && camera.gameObject.scene == active)
            {
                return camera;
            }
        }

        return Camera.main;
    }
}
