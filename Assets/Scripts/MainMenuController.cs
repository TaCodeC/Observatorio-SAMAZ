using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The title screen. The player already stands under the real sky (the same catalogue, Milky Way
/// and sea as the observatory) with a floating panel in front; "Comenzar" dissolves the panel,
/// fades the view to black with a short message, loads the observatory in the background (in the
/// headset a frozen frame while loading is uncomfortable) and opens the view again once its sky
/// is drawn. The panel is a <see cref="VrFloatingMenu"/>: the Touch controller's beam presses it in
/// the headset and the mouse on a desktop.
/// </summary>
[DisallowMultipleComponent]
public sealed class MainMenuController : MonoBehaviour
{
    private const string WelcomeClipId = "menu_bienvenida";


    [Header("Escena")]
    [Tooltip("Escena del observatorio que se carga al pulsar Comenzar (debe estar en Build Settings).")]
    [SerializeField] private string observatoryScene = "test";
    [SerializeField] private Camera menuCamera;

    [Header("Panel")]
    [SerializeField, Range(0.4f, 1.2f)] private float panelWidthMeters = 0.6f;
    [Tooltip("Colores de todos los paneles (menú, misiones, tarjetas). Se aplica al arrancar el menú y sigue en el observatorio.")]
    [SerializeField] private UiPaletteName palette = UiPaletteName.Cempasuchil;

    [Header("Transición")]
    [SerializeField, Range(0.2f, 3f)] private float fadeOutSeconds = 1.1f;
    [SerializeField, Range(0.2f, 4f)] private float fadeInSeconds = 1.8f;
    [Tooltip("Tiempo máximo en negro esperando a que el cielo del observatorio esté listo.")]
    [SerializeField, Range(1f, 20f)] private float maxWaitForSkySeconds = 8f;
    [SerializeField] private string travelMessage = "Viajando a las estrellas…";

    [Header("Voz")]
    [SerializeField] private bool speakWelcome = true;
    [SerializeField, Range(0f, 1f)] private float voiceVolume = 0.9f;

    private GameObject canvasObject;
    private CanvasGroup canvasGroup;
    private Button startButton;
    private AudioSource voice;
    private bool starting;

    public bool IsStarting => starting;
    public string ObservatoryScene => observatoryScene;

    private void Awake()
    {
        UiTheme.Use(palette);
    }

    private void Start()
    {
        EnsureCamera();
        BuildPanel();
        // A view that may come back from a previous fade (returning to the menu) opens again.
        SceneFader.Instance.FadeTo(0f, fadeInSeconds);
        if (speakWelcome)
        {
            StartCoroutine(Welcome());
        }
    }

    private void OnDestroy()
    {
        if (canvasObject != null)
        {
            Destroy(canvasObject);
        }
    }

    /// <summary>Starts the trip to the observatory (the Comenzar button).</summary>
    public void StartObservatory()
    {
        if (starting)
        {
            return;
        }

        starting = true;
        if (startButton != null)
        {
            startButton.interactable = false;
        }

        StartCoroutine(TravelToObservatory());
    }

    private IEnumerator TravelToObservatory()
    {
        if (voice != null)
        {
            voice.Stop();
        }

        SceneFader fader = SceneFader.Instance;
        fader.SetMessage(travelMessage);
        fader.FadeTo(1f, fadeOutSeconds);

        AsyncOperation loading = SceneManager.LoadSceneAsync(observatoryScene, LoadSceneMode.Single);
        if (loading == null)
        {
            Debug.LogError($"No se pudo cargar la escena '{observatoryScene}'. ¿Está en Build Settings?", this);
            fader.SetMessage(string.Empty);
            fader.FadeTo(0f, fadeInSeconds);
            starting = false;
            if (startButton != null)
            {
                startButton.interactable = true;
            }

            yield break;
        }

        loading.allowSceneActivation = false;
        while (canvasGroup.alpha > 0f || fader.Alpha < 1f || loading.progress < 0.9f)
        {
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, 0f, Time.unscaledDeltaTime / (fadeOutSeconds * 0.6f));
            yield return null;
        }

        HandOver();
        fader.OpenWhenSceneIsReady(observatoryScene, fadeInSeconds, maxWaitForSkySeconds);
        loading.allowSceneActivation = true;
    }

    /// <summary>
    /// For the instant both scenes are alive the observatory's camera, event system and audio
    /// listener must be the ones in charge, so the menu steps aside first.
    /// </summary>
    private void HandOver()
    {
        foreach (EventSystem eventSystem in FindObjectsByType<EventSystem>())
        {
            if (eventSystem.gameObject.scene == gameObject.scene)
            {
                eventSystem.gameObject.SetActive(false);
            }
        }

        if (menuCamera == null)
        {
            return;
        }

        AudioListener listener = menuCamera.GetComponent<AudioListener>();
        if (listener != null)
        {
            listener.enabled = false;
        }

        VrRigController rig = menuCamera.GetComponent<VrRigController>();
        if (rig != null)
        {
            rig.enabled = false;
        }

        // The black fade is all the menu camera still shows; it gives up the MainCamera tag so
        // nothing looking for "the" camera finds it during the handover.
        menuCamera.tag = "Untagged";
    }

    private IEnumerator Welcome()
    {
        yield return new WaitForSecondsRealtime(1.2f);
        AudioClip clip = ConstellationNarrator.FindClip(WelcomeClipId);
        if (clip == null || starting)
        {
            yield break;
        }

        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0f;
        voice.volume = voiceVolume;
        voice.clip = clip;
        voice.Play();
    }

    private void EnsureCamera()
    {
        if (menuCamera == null)
        {
            menuCamera = Camera.main;
        }
    }

    // ───────────────────────────── Panel ─────────────────────────────

    /// <summary>
    /// One card: the name, one line about the trip, a big "Comenzar" and, small at the bottom,
    /// who made it. Flat colours, large letters.
    /// </summary>
    private void BuildPanel()
    {
        const float Width = 1000f;
        const float Height = 600f;
        const float Padding = 60f;

        canvasObject = new GameObject("Main Menu Panel", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 90;
        canvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
        canvasGroup = canvasObject.GetComponent<CanvasGroup>();
        RectTransform root = (RectTransform)canvasObject.transform;
        root.sizeDelta = new Vector2(Width, Height);

        Image panel = CreateImage("Panel", root, UiTheme.PanelFill);
        Stretch(panel.rectTransform);
        UiTheme.StylePanel(panel, 64f);
        // The whole card stops the beam.
        panel.raycastTarget = true;

        Text title = UiTheme.CreateText("Title", panel.transform, 84, FontStyle.Bold, UiTheme.TitleColor, TextAnchor.UpperCenter);
        Place(title.rectTransform, Padding, Padding, Width - Padding * 2f, 104f);
        title.text = "Observatorio Estelar";

        Text subtitle = UiTheme.CreateText("Subtitle", panel.transform, 40, FontStyle.Normal, UiTheme.Accent, TextAnchor.UpperCenter);
        Place(subtitle.rectTransform, Padding, Padding + 112f, Width - Padding * 2f, 56f);
        subtitle.text = "Un viaje por el cielo de México";

        const float ButtonWidth = 480f;
        const float ButtonHeight = 128f;
        const float ButtonTop = 268f;
        GameObject buttonObject = new GameObject("Start Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(panel.transform, false);
        Place((RectTransform)buttonObject.transform, (Width - ButtonWidth) * 0.5f, ButtonTop, ButtonWidth, ButtonHeight);
        startButton = buttonObject.GetComponent<Button>();
        startButton.targetGraphic = buttonObject.GetComponent<Image>();
        startButton.navigation = new Navigation { mode = Navigation.Mode.None };
        UiTheme.StyleButton(startButton, ButtonHeight * 0.5f, true);
        startButton.onClick.AddListener(StartObservatory);
        Text buttonLabel = UiTheme.CreateText("Label", buttonObject.transform, 58, FontStyle.Bold, UiTheme.TextOnGold, TextAnchor.MiddleCenter);
        Stretch(buttonLabel.rectTransform);
        buttonLabel.text = "Comenzar";

        Text hint = UiTheme.CreateText("Hint", panel.transform, 32, FontStyle.Normal, UiTheme.MutedColor, TextAnchor.UpperCenter);
        Place(hint.rectTransform, Padding, ButtonTop + ButtonHeight + 24f, Width - Padding * 2f, 44f);
        hint.text = VrRuntime.IsActive ? "Apunta con el mando y aprieta el gatillo" : "Haz clic en Comenzar";

        // The catalogue's licence (CC BY-SA) asks for this attribution.
        Text credits = UiTheme.CreateText("Credits", panel.transform, 25, FontStyle.Normal, UiTheme.MutedColor, TextAnchor.LowerCenter);
        Place(credits.rectTransform, Padding, Height - Padding - 70f, Width - Padding * 2f, 76f);
        credits.text = "SAMAZ  ·  Universidad de Guanajuato\nEstrellas: catálogo HYG  ·  Vía Láctea: NASA SVS (Gaia)";

        // In front of the player, still while they look around, back in front past 120° (the
        // headset's menu rule); on a desktop it simply stands in front of the camera.
        canvasObject.AddComponent<VrFloatingMenu>().Initialize(menuCamera, panelWidthMeters);
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        GameObject imageObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(parent, false);
        Image image = imageObject.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void Place(RectTransform rect, float left, float top, float width, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(left, -top);
        rect.sizeDelta = new Vector2(width, height);
    }
}
