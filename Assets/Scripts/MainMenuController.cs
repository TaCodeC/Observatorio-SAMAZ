using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The title screen. The player already stands under the real sky (the same catalogue, Milky Way
/// and sea as the observatory) with a floating panel in front; "Misiones" or "Explorar" dissolves the panel,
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
    [Tooltip("Escena del observatorio que se carga al pulsar Misiones o Explorar (debe estar en Build Settings).")]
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

    [Header("Tarjeta generada en la escena")]
    [Tooltip("La tarjeta del título guardada en la escena (SAMAZ ▸ Escenas ▸ Generar paneles editables). Si existe se usa tal cual; si no, se construye al ejecutar.")]
    [SerializeField] private GameObject canvasObject;
    [SerializeField, HideInInspector] private CanvasGroup canvasGroup;
    [SerializeField, HideInInspector] private Button startButton;
    [SerializeField, HideInInspector] private Button exploreButton;
    [SerializeField, HideInInspector] private GameObject mainView;
    [SerializeField, HideInInspector] private GameObject creditsView;
    [SerializeField, HideInInspector] private Text hintText;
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

    /// <summary>Starts the trip to the observatory with the route of missions (the Misiones button).</summary>
    public void StartObservatory()
    {
        StartObservatory(true);
    }

    /// <summary>
    /// Starts the trip to the observatory: with the missions, or to explore the sky freely, where
    /// every constellation and drawing may be shown.
    /// </summary>
    public void StartObservatory(bool missionMode)
    {
        if (starting)
        {
            return;
        }

        starting = true;
        ObservatorySession.RequestMissionMode(missionMode);
        if (startButton != null)
        {
            startButton.interactable = false;
        }

        if (exploreButton != null)
        {
            exploreButton.interactable = false;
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

            if (exploreButton != null)
            {
                exploreButton.interactable = true;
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
    /// Everyone whose work the app shows, with the licence that asks for the credit. The
    /// licences of HYG and Stellarium (CC BY-SA), the constellation drawings (Free Art License),
    /// Astronomy Engine (MIT) and the solar shader's reference (CC BY 3.0) all require it.
    /// </summary>
    public const string CreditsText =
        "Hecho por la Sociedad Astronómica Mazatleca (SAMAZ) y la Universidad de Guanajuato.\n"
        + "Estrellas: catálogo HYG de David Nash, licencia CC BY-SA.\n"
        + "Figuras de las constelaciones: Stellarium, licencia CC BY-SA 4.0.\n"
        + "Dibujos de las constelaciones: Johan Meuris, Free Art License 1.3.\n"
        + "Vía Láctea: NASA/Goddard Space Flight Center Scientific Visualization Studio; datos Gaia: ESA/Gaia/DPAC.\n"
        + "Posición del Sol y del cielo: Astronomy Engine de Don Cross, licencia MIT.\n"
        + "Estrella de cerca: inspirada en «Sun» de Johannes Jendersie, CC BY 3.0.\n"
        + "Visor: Meta XR Core SDK, Oculus SDK License.";

    /// <summary>Shows the credits card (true) or the title card (false).</summary>
    public void ShowCredits(bool show)
    {
        if (mainView != null)
        {
            mainView.SetActive(!show);
        }

        if (creditsView != null)
        {
            creditsView.SetActive(show);
        }
    }

    /// <summary>
    /// One card: the name, one line about the trip, two big buttons (Misiones, Explorar) and, small at the bottom,
    /// who made it and a "Créditos" button that turns the card to the full credits. Flat
    /// colours, large letters.
    /// </summary>
    /// <summary>The "Misiones" button: the route of missions.</summary>
    public void StartMissions()
    {
        StartObservatory(true);
    }

    /// <summary>The "Explorar" button: the sky to explore freely.</summary>
    public void StartExploring()
    {
        StartObservatory(false);
    }

    /// <summary>The "Créditos" button.</summary>
    public void ShowCreditsPage()
    {
        ShowCredits(true);
    }

    /// <summary>The credits' "Volver" button.</summary>
    public void ShowTitlePage()
    {
        ShowCredits(false);
    }

    /// <summary>
    /// Builds the title card into the scene (SceneUiBaker) and returns it, or null when the scene
    /// already has one. The caller saves the scene.
    /// </summary>
    public GameObject BakeIntoScene(Transform parent)
    {
        if (canvasObject != null)
        {
            return null;
        }

        EnsureCamera();
        BuildPanel();
        canvasObject.transform.SetParent(parent, true);
        return canvasObject;
    }

    private void BuildPanel()
    {
        const float Width = 1000f;
        const float Height = 690f;
        const float Padding = 60f;

        if (canvasObject != null)
        {
            // The card saved in the scene: only what is not saved with it is set up again.
            canvasObject.GetComponent<Canvas>().worldCamera = menuCamera;
            if (hintText != null)
            {
                hintText.text = HintText;
            }

            ShowCredits(false);
            VrFloatingMenu saved = canvasObject.GetComponent<VrFloatingMenu>();
            if (saved == null)
            {
                saved = canvasObject.AddComponent<VrFloatingMenu>();
            }

            saved.Initialize(menuCamera, panelWidthMeters);
            Transform savedPanel = canvasObject.transform.Find("Panel");
            VrDesktopPreview.Register((RectTransform)canvasObject.transform, savedPanel != null ? (RectTransform)savedPanel : null, VrPanelSlot.Title);
            return;
        }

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

        mainView = CreateView("Title View", panel.transform);
        Transform view = mainView.transform;
        Text title = UiTheme.CreateText("Title", view, 84, FontStyle.Bold, UiTheme.TitleColor, TextAnchor.UpperCenter);
        Place(title.rectTransform, Padding, Padding, Width - Padding * 2f, 104f);
        title.text = "Observatorio Estelar";

        // Three dots on top: the card can be moved with the controller's grip.
        Image grip = UiTheme.CreateIcon(view, UiIcon.Grip, 52f, new Color(1f, 1f, 1f, 0.3f));
        Place(grip.rectTransform, (Width - 52f) * 0.5f, 10f, 52f, 30f);
        // Two small stars around the line about the trip.
        Image leftStar = UiTheme.CreateIcon(view, UiIcon.Sparkle, 40f, UiTheme.Accent);
        Place(leftStar.rectTransform, Padding + 90f, Padding + 120f, 40f, 40f);
        Image rightStar = UiTheme.CreateIcon(view, UiIcon.Star, 36f, UiTheme.Accent);
        Place(rightStar.rectTransform, Width - Padding - 130f, Padding + 122f, 36f, 36f);
        Text subtitle = UiTheme.CreateText("Subtitle", view, 40, FontStyle.Normal, UiTheme.Accent, TextAnchor.UpperCenter);
        Place(subtitle.rectTransform, Padding, Padding + 112f, Width - Padding * 2f, 56f);
        subtitle.text = "Un viaje por el cielo de México";

        // Two ways in: the route of missions (the main action) or the sky to explore freely.
        const float ButtonWidth = 400f;
        const float ButtonHeight = 128f;
        const float ButtonTop = 268f;
        const float ButtonGap = 40f;
        float buttonsLeft = (Width - ButtonWidth * 2f - ButtonGap) * 0.5f;
        startButton = CreateBigButton("Start Button", view, "Misiones", buttonsLeft, ButtonTop, ButtonWidth, ButtonHeight, true, StartMissions);
        exploreButton = CreateBigButton("Explore Button", view, "Explorar", buttonsLeft + ButtonWidth + ButtonGap, ButtonTop, ButtonWidth, ButtonHeight, false, StartExploring);

        Text hint = UiTheme.CreateText("Hint", view, 32, FontStyle.Normal, UiTheme.MutedColor, TextAnchor.UpperCenter);
        hintText = hint;
        Place(hint.rectTransform, Padding, ButtonTop + ButtonHeight + 24f, Width - Padding * 2f, 44f);
        hint.text = HintText;

        // The catalogue's licence (CC BY-SA) asks for this attribution on the title screen too.
        Text credits = UiTheme.CreateText("Credits", view, 25, FontStyle.Normal, UiTheme.MutedColor, TextAnchor.UpperCenter);
        Place(credits.rectTransform, Padding, 478f, Width - Padding * 2f, 70f);
        credits.text = "SAMAZ  ·  Universidad de Guanajuato\nEstrellas: catálogo HYG  ·  Vía Láctea: NASA SVS (Gaia)";
        CreateSmallButton("Credits Button", view, "Créditos", (Width - 260f) * 0.5f, 562f, 260f, 64f, ShowCreditsPage);

        creditsView = CreateView("Credits View", panel.transform);
        Text creditsTitle = UiTheme.CreateText("Credits Title", creditsView.transform, 56, FontStyle.Bold, UiTheme.TitleColor, TextAnchor.UpperCenter);
        Place(creditsTitle.rectTransform, Padding, 44f, Width - Padding * 2f, 70f);
        creditsTitle.text = "Créditos";
        Text creditsBody = UiTheme.CreateText("Credits Body", creditsView.transform, 26, FontStyle.Normal, UiTheme.TextColor, TextAnchor.UpperLeft);
        creditsBody.lineSpacing = 1.15f;
        Place(creditsBody.rectTransform, Padding, 128f, Width - Padding * 2f, 440f);
        creditsBody.text = CreditsText;
        CreateSmallButton("Back Button", creditsView.transform, "Volver", (Width - 260f) * 0.5f, 582f, 260f, 72f, ShowTitlePage);
        ShowCredits(false);

        // In front of the player, still while they look around, back in front past 120° (the
        // headset's menu rule); on a desktop it simply stands in front of the camera.
        canvasObject.AddComponent<VrFloatingMenu>().Initialize(menuCamera, panelWidthMeters);
        VrDesktopPreview.Register(root, panel.rectTransform, VrPanelSlot.Title);
    }

    private static string HintText => VrRuntime.UsesHeadsetUi && !VrRuntime.BakingPanels
        ? "Apunta con el mando y aprieta el gatillo"
        : "Haz clic en Misiones o en Explorar";

    private static Button CreateBigButton(string name, Transform parent, string label, float left, float top, float width, float height, bool main, UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        Place((RectTransform)buttonObject.transform, left, top, width, height);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = buttonObject.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        UiTheme.StyleButton(button, height * 0.5f, main);
        UiBinding.OnClick(button, action);
        Text text = UiTheme.CreateText("Label", buttonObject.transform, 54, FontStyle.Bold, main ? UiTheme.TextOnGold : UiTheme.TextColor, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform);
        text.text = label;
        return button;
    }

    private static GameObject CreateView(string name, Transform parent)
    {
        GameObject viewObject = new GameObject(name, typeof(RectTransform));
        viewObject.transform.SetParent(parent, false);
        Stretch((RectTransform)viewObject.transform);
        return viewObject;
    }

    private static void CreateSmallButton(string name, Transform parent, string label, float left, float top, float width, float height, UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        Place((RectTransform)buttonObject.transform, left, top, width, height);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = buttonObject.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        UiTheme.StyleButton(button, height * 0.5f);
        UiBinding.OnClick(button, action);
        Text text = UiTheme.CreateText("Label", buttonObject.transform, 32, FontStyle.Bold, UiTheme.TextColor, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform);
        text.text = label;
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
