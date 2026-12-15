using System;
using System.Collections.Generic;
using Samaz.Observatory.Astronomy;
using UnityEngine;

/// <summary>What a mission asks the player to do.</summary>
public enum CelestialMissionTargetKind
{
    /// <summary>Hold one catalogue star (HIP) in view, or point at it with the controller.</summary>
    Star,
    /// <summary>Hold any visible star of an IAU constellation in view.</summary>
    Constellation,
    /// <summary>Hold any star of a figure (modern, Mexica Mex-… or Maya Maya-…) in view.</summary>
    Figure,
    /// <summary>Trace a figure with ConstellationDrawingController.</summary>
    Trace,
    /// <summary>Open the close-up view of a star (HIP), or of any star when the HIP is 0.</summary>
    Zoom,
    /// <summary>Read or listen to a tab of the constellation card.</summary>
    Learn,
    /// <summary>Switch the sky to another culture's figures.</summary>
    Culture,
    /// <summary>Move the sky's clock (any step, speed or "Esta noche"), to watch the sky turn.</summary>
    Time
}

/// <summary>
/// One mission, as the HUD and the other controllers see it. The route lives in
/// Resources/Missions/MisionesObservatorio_es.json (see <see cref="MissionCatalog"/>); this inline
/// form is also the fallback list serialized in the scene.
/// </summary>
[Serializable]
public struct CelestialMissionDefinition
{
    [Tooltip("Identificador estable; también nombra sus narraciones (mision_<id>).")]
    public string id;
    public string title;
    [TextArea]
    public string instruction;
    public CelestialMissionTargetKind targetKind;
    [Tooltip("HIP de la estrella para misiones de estrella o de acercamiento (0 = cualquiera).")]
    public int hipId;
    [Tooltip("Código IAU (Ori, UMa), figura cultural (Mex-…, Maya-…) o entrada de la tarjeta (* = cualquiera).")]
    public string constellationCode;
    [Tooltip("Pestaña de la tarjeta para misiones de aprender (que-es, mexica, maya, mexico-hoy).")]
    public string tab;
    [Tooltip("Cultura del cielo para misiones de cultura.")]
    public SkyCulture culture;
    [TextArea]
    public string success;
}

/// <summary>
/// The observatory's mission route: acts of missions (the sky of everyone with its Greek stories,
/// and the Mexican skies) that teach every activity of the app (finding, zooming, reading and
/// listening, tracing, the cultures' skies, moving the clock) one at a time.
///
/// Every act can be chosen at any moment (<see cref="SelectAct"/>); inside an act the missions
/// unlock in order. Each act happens on one night of the year: entering it sets the sky's clock to
/// that night at the chosen place, so the summer and autumn figures are up too. A mission whose
/// target is below the horizon at this place and hour can be passed over, so an act never stalls.
/// Each mission is spoken when it starts; when it is accomplished a chime plays, a short cheer is
/// spoken and the completion card waits for "Siguiente misión". Missions also switch on what they
/// need: the tracing activity, the star zoom, or the sky of the culture they talk about. Progress
/// lives only in this session unless <c>rememberProgress</c> is on.
///
/// Targets are checked against the rendered catalogue (and, in the headset, against the
/// controller's beam as well as the view centre), so a mission never disagrees with what is drawn.
/// </summary>
[DisallowMultipleComponent]
public sealed class CelestialMissionController : MonoBehaviour
{
    private const string CompletedKey = "SAMAZ.Misiones.Logradas";
    private const string PassedKey = "SAMAZ.Misiones.Saltadas";
    private const string CurrentKey = "SAMAZ.Misiones.Actual";
    private const float AnyStarDegrees = 1.25f;

    [Header("Referencias")]
    [SerializeField] private StellarVaultRenderer vaultRenderer;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private ConstellationDrawingController drawingController;
    [SerializeField] private StarDetailController starDetailController;
    [SerializeField] private ConstellationInfoPanel infoPanel;
    [SerializeField] private ConstellationNarrator narrator;
    [SerializeField] private SkyCultureController cultureController;
    [SerializeField] private LocalSkyController localSkyController;

    [Header("Validación")]
    [SerializeField, Range(0.1f, 5f)] private float targetAngleDegrees = 1.25f;
    [Tooltip("Una estrella cuenta como encontrada dentro de este ángulo del centro de la vista o del rayo. Es más que el radio del anillo de la guía, así que «dentro del anillo» siempre vale.")]
    [SerializeField, Range(0.5f, 6f)] private float starTargetDegrees = 2.2f;
    [Tooltip("Segundos apuntando a cada estrella del trazo guiado para pasar a la siguiente.")]
    [SerializeField, Range(0.1f, 2f)] private float guidedStepSeconds = 0.35f;
    [SerializeField, Min(0.1f)] private float requiredFocusSeconds = 1.25f;
    [Tooltip("Segundos con la pestaña pedida a la vista para dar por leída una tarjeta.")]
    [SerializeField, Min(0.5f)] private float requiredReadingSeconds = 5f;
    [SerializeField, Min(0.01f)] private float scanIntervalSeconds = 0.05f;

    [Header("Progresión")]
    [Tooltip("Lee la ruta de Resources/Missions. Si falta, usa la lista de abajo.")]
    [SerializeField] private bool useMissionCatalog = true;
    [Tooltip("Guarda en el dispositivo qué misiones se lograron y sigue ahí la próxima vez. Apagado (lo normal), cada vez que se abre la app empieza de cero, como para una niña o un niño nuevo.")]
    [SerializeField] private bool rememberProgress;
    [Tooltip("Al entrar a un acto, el reloj del cielo se pone en la noche de ese acto (en el lugar elegido), para que sus figuras estén arriba.")]
    [SerializeField] private bool setSkyForActs = true;
    [Tooltip("Horas de cielo que hay que avanzar (o retroceder) en las misiones de reloj.")]
    [SerializeField, Range(0.25f, 12f)] private float requiredClockHours = 2f;
    [Tooltip("Solo para pruebas: permite elegir cualquier misión.")]
    [SerializeField] private bool unlockAll;
    [Tooltip("Pasar sola a la siguiente misión. Apagado, la tarjeta de logro espera a que el niño pulse «Siguiente misión», así puede leer y escuchar lo que aprendió.")]
    [SerializeField] private bool advanceAutomatically;
    [Tooltip("Segundos de festejo antes de pasar sola a la siguiente misión (sólo con el avance automático).")]
    [SerializeField, Range(0f, 15f)] private float advanceDelaySeconds = 5f;
    [Tooltip("Segundos con el objetivo bajo el horizonte antes de permitir saltar la misión.")]
    [SerializeField, Range(0f, 10f)] private float unobservableGraceSeconds = 2f;

    [Header("Voz")]
    [SerializeField] private bool speakMissions = true;
    [SerializeField, Range(0f, 1f)] private float voiceVolume = 0.9f;
    [SerializeField, Range(0f, 1f)] private float chimeVolume = 0.35f;

    [Header("Misiones de respaldo")]
    [SerializeField] private CelestialMissionDefinition[] missions =
    {
        new CelestialMissionDefinition
        {
            id = "find-polaris",
            title = "Localiza Polaris",
            instruction = "Encuentra la Estrella Polar y mantenla en el centro de tu vista.",
            targetKind = CelestialMissionTargetKind.Star,
            hipId = 11767
        }
    };

    private readonly List<CelestialMissionDefinition> route = new List<CelestialMissionDefinition>();
    private readonly List<int> chapterOfMission = new List<int>();
    private readonly List<MissionChapter> acts = new List<MissionChapter>();
    private readonly List<int> firstMissionOfAct = new List<int>();
    private readonly HashSet<string> completedIds = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> passedIds = new HashSet<string>(StringComparer.Ordinal);
    private readonly List<int> figureHipIds = new List<int>();
    private readonly List<int[]> ringHipIds = new List<int[]>();
    private readonly List<float> ringRadii = new List<float>();
    private readonly List<GuidedTraceStep> guidedSteps = new List<GuidedTraceStep>();

    private string finalMessage = string.Empty;
    private int activeMissionIndex;
    private float focusSeconds;
    private float readingSeconds;
    private float unobservableSeconds;
    private float nextScanTime;
    private float lastScanTime;
    private float advanceAt = -1f;
    private bool targetInView;
    private bool targetObservable;
    private bool completed;
    private bool drawingStartedByMission;
    private bool routeLoaded;
    private bool started;
    private bool finished;
    private string statusMessage = "Esperando catálogo estelar.";
    private string transientMessage = string.Empty;
    private float transientUntil;
    private string figureCodeLoaded = string.Empty;
    private AudioSource voice;
    private AudioClip chime;
    private AudioClip tick;
    private ConstellationArtRenderer artRenderer;
    private bool missionMode = true;
    private int guidedStepIndex;
    private float guidedDwell;
    private bool revealedByMission;
    private string completionMessage = string.Empty;
    private int skyAppliedForAct = -1;
    private DateTime clockMissionStartUtc;
    private bool clockMissionStarted;
    private double clockMissionHours;

    public bool HasMission => EnsureRoute() && route.Count > 0;

    /// <summary>
    /// True while the child plays the route. In free exploration (false) nothing is evaluated,
    /// guided or spoken, and the sky switches may show every constellation.
    /// </summary>
    public bool MissionModeActive => missionMode;

    /// <summary>True when the active mission is found by drawing its figure star after star.</summary>
    public bool IsGuidedTrace => HasMission && missionMode && guidedSteps.Count > 0 && IsGuidedKind(route[activeMissionIndex].targetKind);

    /// <summary>The steps of the guided trace, the one to reach now, and how far its aim has filled.</summary>
    public IReadOnlyList<GuidedTraceStep> GuidedSteps => guidedSteps;
    public int GuidedStepIndex => guidedStepIndex;
    public float GuidedStepProgress01 => guidedStepSeconds <= 0f ? 0f : Mathf.Clamp01(guidedDwell / guidedStepSeconds);

    /// <summary>Radius within which a star counts as found; the guide's ring is drawn inside it.</summary>
    public float StarTargetDegrees => starTargetDegrees;
    public CelestialMissionDefinition ActiveMission => HasMission ? route[activeMissionIndex] : default;
    public int ActiveMissionIndex => activeMissionIndex;
    public int MissionCount => HasMission ? route.Count : 0;
    public int CompletedCount => completedIds.Count;
    public string ActiveChapterTitle => HasMission ? ActTitle(ActiveActIndex) : string.Empty;
    public int ActiveChapterNumber => HasMission ? ActiveActIndex + 1 : 0;

    // ───────────────────────────── Acts ─────────────────────────────

    public int ActCount => HasMission ? acts.Count : 0;
    public int ActiveActIndex => HasMission ? chapterOfMission[activeMissionIndex] : 0;
    /// <summary>The active mission's place in its act, from 1.</summary>
    public int ActiveMissionNumberInAct => HasMission ? activeMissionIndex - firstMissionOfAct[ActiveActIndex] + 1 : 0;
    public int ActiveActMissionCount => HasMission ? ActMissionCount(ActiveActIndex) : 0;

    public string ActTitle(int act) => IsAct(act) ? acts[act].title ?? string.Empty : string.Empty;
    public string ActSummary(int act) => IsAct(act) ? acts[act].summary ?? string.Empty : string.Empty;
    public bool ActIsMexican(int act) => IsAct(act) && acts[act].IsMexican;

    public int ActMissionCount(int act)
    {
        if (!IsAct(act))
        {
            return 0;
        }

        int end = act + 1 < firstMissionOfAct.Count ? firstMissionOfAct[act + 1] : route.Count;
        return end - firstMissionOfAct[act];
    }

    public int ActCompletedCount(int act)
    {
        int count = 0;
        for (int index = 0; index < ActMissionCount(act); index++)
        {
            if (completedIds.Contains(route[firstMissionOfAct[act] + index].id))
            {
                count++;
            }
        }

        return count;
    }

    public bool IsActFinished(int act) => IsAct(act) && ActCompletedCount(act) >= ActMissionCount(act);

    /// <summary>"Acto II", "Acto X": acts are counted in Roman numerals, like in a play.</summary>
    public static string ActLabel(int act) => $"Acto {ActNumeral(act)}";

    /// <summary>The act's Roman numeral, counted from 0 ("I" for act 0).</summary>
    public static string ActNumeral(int act)
    {
        string[] numerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV" };
        return act >= 0 && act < numerals.Length ? numerals[act] : (act + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private bool IsAct(int act) => HasMission && act >= 0 && act < acts.Count;
    public bool IsActiveMissionCompleted => HasMission && completedIds.Contains(route[activeMissionIndex].id);
    public bool IsRouteFinished => finished;
    public bool IsActiveMissionFirstOfAct => HasMission && firstMissionOfAct[ActiveActIndex] == activeMissionIndex;
    public bool CanSelectNext => HasMission && activeMissionIndex < route.Count - 1 && (unlockAll || IsUnlocked(activeMissionIndex + 1) || CanPassActive);

    /// <summary>True when "next" would pass over a mission whose target cannot be seen now.</summary>
    public bool NextPassesOver => HasMission && activeMissionIndex < route.Count - 1 && !unlockAll
                                  && !IsUnlocked(activeMissionIndex + 1) && CanPassActive;

    /// <summary>The focus progress of find missions, kept for the HUD's older bar.</summary>
    public float FocusProgress01 => Progress01;

    /// <summary>How far the active mission is, 0 to 1, whatever its kind.</summary>
    public float Progress01
    {
        get
        {
            if (!HasMission)
            {
                return 0f;
            }

            if (completed)
            {
                return 1f;
            }

            CelestialMissionDefinition mission = route[activeMissionIndex];
            switch (mission.targetKind)
            {
                case CelestialMissionTargetKind.Trace:
                    return drawingController != null && drawingController.IsDrawingEnabled
                           && string.Equals(drawingController.ActiveConstellationCode, mission.constellationCode, StringComparison.OrdinalIgnoreCase)
                        ? drawingController.Progress01
                        : 0f;
                case CelestialMissionTargetKind.Learn:
                    return Mathf.Clamp01(readingSeconds / requiredReadingSeconds);
                case CelestialMissionTargetKind.Zoom:
                case CelestialMissionTargetKind.Culture:
                    return 0f;
                case CelestialMissionTargetKind.Time:
                    return Mathf.Clamp01((float)(clockMissionHours / requiredClockHours));
                case CelestialMissionTargetKind.Constellation:
                case CelestialMissionTargetKind.Figure:
                    if (guidedSteps.Count > 0)
                    {
                        return Mathf.Clamp01((guidedStepIndex + GuidedStepProgress01) / guidedSteps.Count);
                    }

                    goto default;
                default:
                    return requiredFocusSeconds <= 0f ? 0f : Mathf.Clamp01(focusSeconds / requiredFocusSeconds);
            }
        }
    }

    public bool TargetInView => targetInView;
    public bool TargetObservable => targetObservable;
    public bool IsCompleted => completed;
    /// <summary>What the mission said when it was accomplished (its success line, or the end of the route).</summary>
    public string CompletionMessage => completionMessage;
    /// <summary>What is said when every mission of every act is accomplished.</summary>
    public string FinalMessage => finalMessage;
    public string StatusMessage => Time.unscaledTime < transientUntil ? transientMessage : statusMessage;

    private bool CanPassActive => targetObservable == false && unobservableSeconds >= unobservableGraceSeconds;

    private void Awake()
    {
        EnsureReferences();
        EnsureRoute();
    }

    private void Start()
    {
        // After every component of the camera has woken up: the first mission may switch on the
        // tracing activity or the zoom.
        started = true;
        EnsureReferences();
        // The ring on the target and the arrow that shows where to turn.
        if (GetComponent<MissionGuide>() == null)
        {
            gameObject.AddComponent<MissionGuide>();
        }

        // The card that celebrates each mission and keeps its lesson on screen.
        if (GetComponent<MissionCompletionCard>() == null)
        {
            gameObject.AddComponent<MissionCompletionCard>();
        }

        // The title screen's choice: the route of missions or free exploration.
        if (ObservatorySession.TryTakeMissionMode(out bool requestedMissionMode))
        {
            missionMode = requestedMissionMode;
        }

        if (HasMission && missionMode)
        {
            ActivateMission(activeMissionIndex, true);
        }
    }

    private void OnEnable()
    {
        EnsureReferences();
        if (started && Application.isPlaying && HasMission && missionMode)
        {
            ActivateMission(activeMissionIndex, false);
        }
    }

    private void OnDisable()
    {
        StopMissionDrawing();
    }

    private void OnValidate()
    {
        targetAngleDegrees = Mathf.Clamp(targetAngleDegrees, 0.1f, 5f);
        requiredFocusSeconds = Mathf.Max(0.1f, requiredFocusSeconds);
        requiredReadingSeconds = Mathf.Max(0.5f, requiredReadingSeconds);
        scanIntervalSeconds = Mathf.Max(0.01f, scanIntervalSeconds);
    }

    private void Update()
    {
        if (!Application.isPlaying || !HasMission || !missionMode)
        {
            return;
        }

        // A card being read aloud always wins over the mission's voice.
        if (voice != null && voice.isPlaying && narrator != null && narrator.IsPlaying)
        {
            voice.Stop();
        }

        if (advanceAt >= 0f && Time.unscaledTime >= advanceAt)
        {
            advanceAt = -1f;
            AdvanceAfterSuccess();
        }

        if (Time.unscaledTime < nextScanTime)
        {
            return;
        }

        float currentTime = Time.unscaledTime;
        float elapsedSeconds = Mathf.Max(0f, currentTime - lastScanTime);
        lastScanTime = currentTime;
        nextScanTime = currentTime + scanIntervalSeconds;
        EvaluateMission(elapsedSeconds);
    }

    /// <summary>
    /// Switches between the route of missions and free exploration. Leaving the missions stops
    /// their voice, guide and tracing; coming back starts the active mission again.
    /// </summary>
    public void SetMissionMode(bool active)
    {
        if (missionMode == active)
        {
            return;
        }

        missionMode = active;
        if (!Application.isPlaying)
        {
            return;
        }

        if (active)
        {
            if (HasMission)
            {
                ActivateMission(activeMissionIndex, true);
            }

            return;
        }

        StopMissionDrawing();
        ClearMissionReveal();
        advanceAt = -1f;
        guidedSteps.Clear();
        // Back in the missions the act's night is set again: exploring may have moved the clock.
        skyAppliedForAct = -1;
        // Exploring, every star opens up close (the menu has no zoom switch any more), even after
        // a drawing mission that kept the zoom off.
        if (starDetailController != null && !starDetailController.ZoomEnabled)
        {
            starDetailController.SetZoomEnabled(true);
        }
        if (voice != null)
        {
            voice.Stop();
        }

        statusMessage = "Explorando el cielo libremente.";
    }

    // ───────────────────────────── Navigation ─────────────────────────────

    /// <summary>
    /// The next mission, if it is unlocked. A mission whose target cannot be seen from here right
    /// now may be passed over, which unlocks the next one without counting as accomplished.
    /// </summary>
    public void SelectNextMission()
    {
        if (!HasMission)
        {
            return;
        }

        if (activeMissionIndex >= route.Count - 1)
        {
            ShowTransient("Esta es la última misión del último acto. Elige otro acto en «Actos».");
            return;
        }

        if (!unlockAll && !IsUnlocked(activeMissionIndex + 1))
        {
            if (!CanPassActive)
            {
                ShowTransient("Logra esta misión para abrir la siguiente.");
                return;
            }

            passedIds.Add(route[activeMissionIndex].id);
            SaveProgress();
        }

        ActivateMission(activeMissionIndex + 1, true);
    }

    public void SelectPreviousMission()
    {
        if (!HasMission || activeMissionIndex == 0)
        {
            return;
        }

        ActivateMission(activeMissionIndex - 1, true);
    }

    /// <summary>Starts the active mission over (after a change of place, for instance).</summary>
    public void ResetActiveMission()
    {
        if (HasMission)
        {
            ActivateMission(activeMissionIndex, false);
        }
    }

    [ContextMenu("Reiniciar progreso de misiones")]
    public void ResetProgress()
    {
        completedIds.Clear();
        passedIds.Clear();
        finished = false;
        skyAppliedForAct = -1;
        SaveProgress();
        if (HasMission)
        {
            ActivateMission(0, true);
        }
    }

    /// <summary>
    /// Goes to act <paramref name="act"/> (from 0): its first mission not yet accomplished, or its
    /// first one when the act is complete, on the act's night. Acts can be played in any order.
    /// </summary>
    public void SelectAct(int act)
    {
        if (!IsAct(act))
        {
            return;
        }

        // Missions open in order inside an act, so the first one not accomplished is always open.
        int first = firstMissionOfAct[act];
        int target = first;
        for (int index = first; index < first + ActMissionCount(act); index++)
        {
            if (!completedIds.Contains(route[index].id))
            {
                target = index;
                break;
            }
        }

        // The act's night is set again even when it is the act already open: a fresh start.
        // Choosing an act while exploring goes back to the missions (spoken once, by the act).
        skyAppliedForAct = -1;
        missionMode = true;
        ActivateMission(target, true);
    }

    private bool IsUnlocked(int index)
    {
        if (index <= 0 || index < route.Count && firstMissionOfAct.Contains(index))
        {
            // The first mission of every act is open: acts can be played in any order.
            return true;
        }

        string previous = route[index - 1].id;
        return completedIds.Contains(previous) || passedIds.Contains(previous);
    }

    private void ActivateMission(int index, bool speak)
    {
        if (!HasMission)
        {
            return;
        }

        StopMissionDrawing();
        ClearMissionReveal();
        advanceAt = -1f;
        activeMissionIndex = Mathf.Clamp(index, 0, route.Count - 1);
        CelestialMissionDefinition mission = route[activeMissionIndex];
        focusSeconds = 0f;
        readingSeconds = 0f;
        unobservableSeconds = 0f;
        targetInView = false;
        targetObservable = true;
        completed = false;
        transientUntil = 0f;
        nextScanTime = 0f;
        lastScanTime = Time.unscaledTime;
        statusMessage = "Busca el objetivo en el cielo.";
        figureCodeLoaded = string.Empty;
        guidedSteps.Clear();
        guidedStepIndex = 0;
        guidedDwell = 0f;
        clockMissionStarted = false;
        clockMissionHours = 0d;
        if (rememberProgress)
        {
            PlayerPrefs.SetString(CurrentKey, mission.id);
        }

        if (!Application.isPlaying)
        {
            return;
        }

        EnsureReferences();
        ApplyActSkyIfNeeded();
        PrepareForMission(mission);
        PrepareGuidedTrace(mission);
        if (speak)
        {
            Speak(MissionCatalogLoader.StartClipId(mission.id), false);
        }
    }

    /// <summary>
    /// Switches on what the mission needs: the sky of the culture it talks about, the star zoom,
    /// or the tracing activity on its figure.
    /// </summary>
    private void PrepareForMission(CelestialMissionDefinition mission)
    {
        // Every mission starts in front of the open sky: a star left zoomed from the previous one
        // would hide the cards and could count as an instant success.
        if (starDetailController != null && starDetailController.HasSelectedStar)
        {
            starDetailController.DismissSelection();
        }

        bool aboutFigure = mission.targetKind == CelestialMissionTargetKind.Figure
                           || mission.targetKind == CelestialMissionTargetKind.Trace
                           || mission.targetKind == CelestialMissionTargetKind.Learn
                           || mission.targetKind == CelestialMissionTargetKind.Constellation;
        string figureCode = mission.constellationCode?.Trim() ?? string.Empty;
        if (aboutFigure && cultureController != null && figureCode.Length > 0 && figureCode != "*")
        {
            // The sky of the figure the mission talks about: a Mexica or Maya figure shows its
            // culture's sky, an IAU constellation the modern one (acts can be played in any order,
            // and under another culture's lens the card would not find the constellation).
            SkyCulture culture = SkyCultureController.CultureOfFigure(figureCode);
            if (cultureController.Culture != culture)
            {
                cultureController.SetCulture(culture);
            }
        }

        if (mission.targetKind == CelestialMissionTargetKind.Culture && cultureController != null
            && cultureController.Culture == mission.culture && mission.culture != SkyCulture.Moderna)
        {
            // "Look like the Mexica" asks the child to change the sky: it starts from the modern one.
            cultureController.SetCulture(SkyCulture.Moderna);
        }

        if (mission.targetKind == CelestialMissionTargetKind.Zoom)
        {
            // The tracing activity keeps the zoom off while it runs.
            if (drawingController != null && drawingController.IsDrawingEnabled)
            {
                drawingController.SetDrawingEnabled(false);
            }

            if (starDetailController != null && !starDetailController.ZoomEnabled)
            {
                starDetailController.SetZoomEnabled(true);
            }
        }

        // In the headset the trigger on the star in the blue ring is a deliberate choice (the
        // view never opens a star there), so stars open in every mission except the drawings,
        // where an open star would cover the figure being drawn.
        bool headsetOpensStars = VrRuntime.IsActive
            && mission.targetKind != CelestialMissionTargetKind.Trace
            && !IsGuidedKind(mission.targetKind);
        if (mission.targetKind != CelestialMissionTargetKind.Zoom && headsetOpensStars
            && starDetailController != null && !starDetailController.ZoomEnabled)
        {
            starDetailController.SetZoomEnabled(true);
        }

        if (mission.targetKind != CelestialMissionTargetKind.Zoom && !headsetOpensStars
            && starDetailController != null && starDetailController.ZoomEnabled)
        {
            // Only the missions about a star seen up close open stars. In the others the child
            // rests the view on stars and figures, and an open star would hide the card, the
            // drawing or the sky the mission asks for (on a desktop, resting the view opens one).
            starDetailController.SetZoomEnabled(false);
        }

        if (mission.targetKind == CelestialMissionTargetKind.Trace && drawingController != null)
        {
            // A tracing mission always shows its faint guide lines and the next-star markers.
            drawingController.SetHardMode(false);
            if (!drawingController.IsDrawingEnabled)
            {
                drawingController.SetDrawingEnabled(true);
                drawingStartedByMission = true;
            }
        }
    }

    private void StopMissionDrawing()
    {
        if (drawingStartedByMission && drawingController != null && drawingController.IsDrawingEnabled)
        {
            drawingController.SetDrawingEnabled(false);
        }

        drawingStartedByMission = false;
    }

    // ───────────────────────────── Evaluation ─────────────────────────────

    private void EvaluateMission(float elapsedSeconds)
    {
        EnsureReferences();
        if (vaultRenderer == null || targetCamera == null)
        {
            statusMessage = "Falta conectar la cámara o la bóveda estelar.";
            return;
        }

        if (!vaultRenderer.IsCatalogReady)
        {
            statusMessage = "Cargando catálogo estelar…";
            return;
        }

        CelestialMissionDefinition mission = route[activeMissionIndex];
        if (completed)
        {
            // What Complete said stays: the success line, or the end of the route.
            statusMessage = completionMessage;
            return;
        }

        if (ApplyActSkyIfNeeded())
        {
            // The sky just moved to the act's night: look again on the next scan.
            return;
        }

        if (mission.targetKind == CelestialMissionTargetKind.Time)
        {
            EvaluateClock(mission);
            return;
        }

        targetObservable = IsObservable(mission);
        if (!targetObservable)
        {
            unobservableSeconds += elapsedSeconds;
            focusSeconds = 0f;
            targetInView = false;
            string where = mission.targetKind == CelestialMissionTargetKind.Trace
                ? "Una parte de la figura está bajo el horizonte"
                : "Desde aquí, a esta hora, está bajo el horizonte";
            statusMessage = CanPassActive
                ? $"{where}. Cambia la hora en «Hora», prueba otro lugar o pulsa «Saltar»."
                : "Buscando el objetivo…";
            return;
        }

        unobservableSeconds = 0f;
        switch (mission.targetKind)
        {
            case CelestialMissionTargetKind.Trace:
                EvaluateTrace(mission);
                break;
            case CelestialMissionTargetKind.Zoom:
                EvaluateZoom(mission);
                break;
            case CelestialMissionTargetKind.Learn:
                EvaluateLearn(mission, elapsedSeconds);
                break;
            case CelestialMissionTargetKind.Culture:
                EvaluateCulture(mission);
                break;
            case CelestialMissionTargetKind.Constellation:
            case CelestialMissionTargetKind.Figure:
                if (guidedSteps.Count > 0)
                {
                    EvaluateGuidedTrace(mission, elapsedSeconds);
                }
                else
                {
                    EvaluateFind(mission, elapsedSeconds);
                }

                break;
            default:
                EvaluateFind(mission, elapsedSeconds);
                break;
        }
    }

    private void EvaluateFind(CelestialMissionDefinition mission, float elapsedSeconds)
    {
        // Opening the star itself (trigger or click) is the clearest way of saying "found it".
        if (mission.targetKind == CelestialMissionTargetKind.Star
            && starDetailController != null
            && starDetailController.HasSelectedStar
            && starDetailController.SelectedStar.HipId == mission.hipId)
        {
            Complete(mission);
            return;
        }

        targetInView = IsMissionInView(mission);
        if (!targetInView)
        {
            // A trembling hand or head loses the star for an instant: the progress fades instead
            // of starting over, so a child who keeps finding it always gets there.
            focusSeconds = Mathf.Max(0f, focusSeconds - elapsedSeconds * 1.5f);
            statusMessage = VrRuntime.UsesHeadsetUi
                ? "Apúntale con el rayo del mando o mírala de frente."
                : "Pon el ratón sobre ella o llévala al centro de tu vista.";
            return;
        }

        focusSeconds = Mathf.Min(requiredFocusSeconds, focusSeconds + elapsedSeconds);
        if (focusSeconds >= requiredFocusSeconds)
        {
            Complete(mission);
            return;
        }

        statusMessage = "¡Ahí está! No la sueltes…";
    }

    private void EvaluateTrace(CelestialMissionDefinition mission)
    {
        if (drawingController == null)
        {
            statusMessage = "Falta el controlador de trazado en la escena.";
            return;
        }

        if (!drawingController.IsDrawingEnabled)
        {
            statusMessage = "Activa «Dibujar» en el menú para trazar la figura.";
            return;
        }

        if (!string.Equals(drawingController.ActiveConstellationCode, mission.constellationCode, StringComparison.OrdinalIgnoreCase))
        {
            statusMessage = "Preparando la figura…";
            return;
        }

        if (drawingController.IsCompleted)
        {
            Complete(mission);
            return;
        }

        string controls = VrRuntime.UsesHeadsetUi
            ? "Gatillo derecho: unir · B: deshacer"
            : "Clic en la siguiente estrella: unir · Retroceso: deshacer";
        statusMessage = $"Trazos: {drawingController.TracedSegmentCount} de {drawingController.TotalSegmentCount}. {controls}";
    }

    private void EvaluateZoom(CelestialMissionDefinition mission)
    {
        if (starDetailController == null)
        {
            statusMessage = "Falta el acercamiento de estrellas en la escena.";
            return;
        }

        if (!starDetailController.ZoomEnabled)
        {
            statusMessage = "Activa «Zoom estrella» en el menú.";
            return;
        }

        string how = VrRuntime.UsesHeadsetUi
            ? "apúntale con el mando y aprieta el gatillo derecho"
            : "haz clic en ella";
        if (!starDetailController.HasSelectedStar)
        {
            string target = mission.hipId > 0 ? StarName(mission.hipId) : "una estrella";
            statusMessage = $"Para acercarte a {target}, {how}.";
            return;
        }

        if (mission.hipId > 0 && starDetailController.SelectedStar.HipId != mission.hipId)
        {
            string back = VrRuntime.UsesHeadsetUi ? "B" : "Esc";
            statusMessage = $"Esa es otra estrella. Pulsa {back} y busca {StarName(mission.hipId)}.";
            return;
        }

        if (starDetailController.IsApproaching)
        {
            statusMessage = "Acercándote…";
            return;
        }

        Complete(mission);
    }

    private void EvaluateLearn(CelestialMissionDefinition mission, float elapsedSeconds)
    {
        if (infoPanel == null)
        {
            statusMessage = "Falta la tarjeta de constelaciones en la escena.";
            return;
        }

        bool anyEntry = mission.constellationCode == "*";
        bool showing = infoPanel.IsVisible
                       && (anyEntry
                           || string.Equals(infoPanel.FocusedFigureCode, mission.constellationCode, StringComparison.OrdinalIgnoreCase)
                           || string.IsNullOrEmpty(infoPanel.FocusedFigureCode)
                           && string.Equals(infoPanel.FocusedEntryId, mission.constellationCode, StringComparison.OrdinalIgnoreCase));
        bool rightTab = string.IsNullOrWhiteSpace(mission.tab) || infoPanel.ActiveTab == mission.tab;
        bool listening = showing && rightTab && narrator != null && narrator.IsPlaying
                         && narrator.CurrentClipId == ConstellationInfoCatalogLoader.NarrationId(infoPanel.FocusedEntryId, infoPanel.ActiveTab);

        string listen = VrRuntime.UsesHeadsetUi ? "el gatillo izquierdo" : "la tecla N";
        string target = anyEntry ? "una constelación" : FigureName(mission.constellationCode);
        if (!showing)
        {
            readingSeconds = 0f;
            if (starDetailController != null && starDetailController.HasSelectedStar)
            {
                statusMessage = VrRuntime.UsesHeadsetUi ? "Pulsa B para volver al cielo." : "Pulsa Esc para volver al cielo.";
                return;
            }

            statusMessage = VrRuntime.UsesHeadsetUi
                ? $"Apunta con el mando a {target} hasta que aparezca su tarjeta."
                : $"Mira hacia {target} hasta que aparezca su tarjeta.";
            return;
        }

        if (!rightTab)
        {
            statusMessage = $"Abre la pestaña «{ConstellationInfoTabs.DisplayName(mission.tab)}» de la tarjeta.";
            return;
        }

        // Listening counts double: a child who cannot read yet completes it just as well.
        readingSeconds += elapsedSeconds * (listening ? 2f : 1f);
        if (readingSeconds >= requiredReadingSeconds)
        {
            Complete(mission);
            return;
        }

        statusMessage = listening ? "Escuchando…" : $"Leyendo… o escúchala con {listen}.";
    }

    private void EvaluateCulture(CelestialMissionDefinition mission)
    {
        if (cultureController == null)
        {
            statusMessage = "Falta el cambio de cultura en la escena.";
            return;
        }

        if (cultureController.Culture == mission.culture)
        {
            Complete(mission);
            return;
        }

        string how = VrRuntime.UsesHeadsetUi ? "Aprieta Y en el mando izquierdo" : "Pulsa V o el botón «Cielo» del menú";
        statusMessage = $"{how} hasta ver el cielo {SkyCultureController.CultureDisplayNameOf(mission.culture)}.";
    }

    /// <summary>A clock mission: the sky's clock moved <see cref="requiredClockHours"/> either way.</summary>
    private void EvaluateClock(CelestialMissionDefinition mission)
    {
        targetObservable = true;
        if (localSkyController == null || !localSkyController.HasActiveLocation)
        {
            statusMessage = "Falta el reloj del cielo en la escena.";
            return;
        }

        DateTime now = localSkyController.CurrentUtcTime;
        if (!clockMissionStarted)
        {
            clockMissionStarted = true;
            clockMissionStartUtc = now;
        }

        clockMissionHours = Math.Abs((now - clockMissionStartUtc).TotalHours);
        if (clockMissionHours >= requiredClockHours)
        {
            Complete(mission);
            return;
        }

        string how = VrRuntime.UsesHeadsetUi
            ? "En el menú, página «Hora», aprieta «Avanzar» o arrastra sobre el anillo del reloj"
            : "En el panel del reloj aprieta «Avanzar» o «+1 h»";
        statusMessage = clockMissionHours < 0.05d
            ? $"{how}."
            : $"Llevas {clockMissionHours.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} de {requiredClockHours.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} horas. ¡Mira cómo se mueven las estrellas!";
    }

    /// <summary>
    /// Sets the sky's clock to the night of the active mission's act, once per entry into the act.
    /// True when it moved the clock now. Waits for the place to be known.
    /// </summary>
    private bool ApplyActSkyIfNeeded()
    {
        if (!setSkyForActs || !HasMission || !Application.isPlaying)
        {
            return false;
        }

        int act = ActiveActIndex;
        if (act == skyAppliedForAct)
        {
            return false;
        }

        MissionSky sky = acts[act].sky;
        if (sky == null || !sky.IsSet)
        {
            skyAppliedForAct = act;
            return false;
        }

        if (localSkyController == null || !localSkyController.HasActiveLocation)
        {
            return false;
        }

        if (!TryActNightUtc(sky, localSkyController.ActiveLocation, localSkyController.CurrentUtcTime, out DateTime utc))
        {
            skyAppliedForAct = act;
            return false;
        }

        skyAppliedForAct = act;
        localSkyController.SetFixedUtcTime(utc);
        localSkyController.RequestRefresh();
        return true;
    }

    /// <summary>
    /// The UTC moment of an act's night at <paramref name="location"/>: that month, day and hour on
    /// the place's own clock, in the year the sky is showing now.
    /// </summary>
    public static bool TryActNightUtc(MissionSky sky, GeoCoordinate location, DateTime nowUtc, out DateTime utc)
    {
        utc = default;
        if (sky == null || !sky.IsSet)
        {
            return false;
        }

        int year = LocalTime.ToLocal(nowUtc, location).Year;
        int day = Mathf.Clamp(sky.day, 1, DateTime.DaysInMonth(year, sky.month));
        DateTime local = new DateTime(year, sky.month, day, Mathf.Clamp(sky.hour, 0, 23), Mathf.Clamp(sky.minute, 0, 59), 0, DateTimeKind.Unspecified);
        utc = LocalTime.ToUtc(local, location);
        return true;
    }

    /// <summary>The night of act <paramref name="act"/>, or null when the act keeps the clock as it is.</summary>
    public MissionSky ActSky(int act) => IsAct(act) ? acts[act].sky : null;

    private bool IsObservable(CelestialMissionDefinition mission)
    {
        switch (mission.targetKind)
        {
            case CelestialMissionTargetKind.Star:
                return vaultRenderer.TryGetStarByHipId(mission.hipId, out StellarVaultRenderer.StarInfo star) && star.IsAboveHorizon;
            case CelestialMissionTargetKind.Zoom:
                return mission.hipId <= 0
                       || vaultRenderer.TryGetStarByHipId(mission.hipId, out StellarVaultRenderer.StarInfo zoomStar) && zoomStar.IsAboveHorizon;
            case CelestialMissionTargetKind.Constellation:
                return vaultRenderer.TryGetBrightestStarInConstellation(mission.constellationCode, true, out _);
            case CelestialMissionTargetKind.Figure:
                return AnyFigureStarAboveHorizon(mission.constellationCode);
            case CelestialMissionTargetKind.Trace:
                // Every line must be reachable, or the drawing could never be finished.
                return AllFigureStarsAboveHorizon(mission.constellationCode);
            case CelestialMissionTargetKind.Learn:
                if (mission.constellationCode == "*" || string.IsNullOrWhiteSpace(mission.constellationCode))
                {
                    return true;
                }

                return mission.constellationCode.Contains("-")
                    ? AnyFigureStarAboveHorizon(mission.constellationCode)
                    : vaultRenderer.TryGetBrightestStarInConstellation(mission.constellationCode, true, out _);
            default:
                return true;
        }
    }

    private bool IsMissionInView(CelestialMissionDefinition mission)
    {
        // In the headset only the controller's beam counts: the texts ask children to "point at"
        // a star, and that is what a hand does. On a desktop the view centre and the mouse
        // cursor (the hand there) both count.
        if (VrRuntime.IsActive)
        {
            return VrRigController.TryGetSkyPointer(out Ray pointer) && IsInView(mission, pointer.origin, pointer.direction);
        }

        Transform view = targetCamera.transform;
        if (IsInView(mission, view.position, view.forward))
        {
            return true;
        }

        return DesktopPointer.TryGetSkyRay(targetCamera, out Ray mouse) && IsInView(mission, mouse.origin, mouse.direction);
    }

    private bool IsInView(CelestialMissionDefinition mission, Vector3 origin, Vector3 direction)
    {
        switch (mission.targetKind)
        {
            case CelestialMissionTargetKind.Star:
                // Anywhere inside the guide's ring counts, and once found the star may wander a
                // little further before it counts as lost.
                float starAngle = starTargetDegrees * (targetInView ? 1.4f : 1f);
                return vaultRenderer.TryFindStarWithHipIdAlongRay(origin, direction, mission.hipId, starAngle, out _);
            case CelestialMissionTargetKind.Constellation:
                return vaultRenderer.TryFindStarInConstellationAlongRay(origin, direction, mission.constellationCode, targetAngleDegrees, out _);
            case CelestialMissionTargetKind.Figure:
                return IsFigureInView(mission.constellationCode, origin, direction);
            default:
                return false;
        }
    }

    private bool IsFigureInView(string code, Vector3 origin, Vector3 direction)
    {
        LoadFigure(code);
        // TryGetStarByHipId gives positions relative to the sky centre (the view queries, absolute ones).
        Vector3 skyCentre = vaultRenderer.SkyCenterWorldPosition;
        foreach (int hipId in figureHipIds)
        {
            if (vaultRenderer.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo star)
                && star.IsAboveHorizon
                && Vector3.Angle(skyCentre + star.WorldPosition - origin, direction) <= Mathf.Max(targetAngleDegrees, AnyStarDegrees))
            {
                return true;
            }
        }

        // Looking anywhere inside a ring (the Pleiades) counts as looking at it.
        for (int index = 0; index < ringHipIds.Count; index++)
        {
            if (TryGetGuidedRing(index, out Vector3 ringDirection, out float ringRadius))
            {
                Vector3 centre = vaultRenderer.SkyCenterWorldPosition + ringDirection * vaultRenderer.VaultRadius;
                if (Vector3.Angle(centre - origin, direction) <= ringRadius)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool AnyFigureStarAboveHorizon(string code)
    {
        LoadFigure(code);
        foreach (int hipId in figureHipIds)
        {
            if (vaultRenderer.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo star) && star.IsAboveHorizon)
            {
                return true;
            }
        }

        return false;
    }

    private bool AllFigureStarsAboveHorizon(string code)
    {
        LoadFigure(code);
        if (figureHipIds.Count == 0)
        {
            return false;
        }

        foreach (int hipId in figureHipIds)
        {
            if (!vaultRenderer.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo star)
                || vaultRenderer.HorizonClippingEnabled && !star.IsAboveHorizon)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The stars of a figure from the catalog of its culture, and its rings.</summary>
    private void LoadFigure(string code)
    {
        if (code == figureCodeLoaded)
        {
            return;
        }

        figureCodeLoaded = code;
        figureHipIds.Clear();
        ringHipIds.Clear();
        ringRadii.Clear();
        if (string.IsNullOrWhiteSpace(code)
            || !ConstellationLineCatalogLoader.TryLoad(SkyCultureController.LineCatalogPathFor(code), out ConstellationLineCatalog catalog, out _)
            || !catalog.TryGetFigure(code.Trim(), out ConstellationLineFigure figure))
        {
            return;
        }

        foreach (ConstellationLinePath path in figure.Polylines)
        {
            foreach (int hipId in path.HipIds)
            {
                if (!figureHipIds.Contains(hipId))
                {
                    figureHipIds.Add(hipId);
                }
            }
        }

        // Ring centres are worked out when asked: the sky turns with the clock.
        foreach (ConstellationLineRing ring in figure.Rings)
        {
            int[] hipIds = new int[ring.HipIds.Count];
            for (int index = 0; index < hipIds.Length; index++)
            {
                hipIds[index] = ring.HipIds[index];
                if (!figureHipIds.Contains(hipIds[index]))
                {
                    figureHipIds.Add(hipIds[index]);
                }
            }

            ringHipIds.Add(hipIds);
            ringRadii.Add(ring.radiusDegrees);
        }
    }

    /// <summary>Where ring <paramref name="ring"/> of the loaded figure is now, seen from the sky centre.</summary>
    public bool TryGetGuidedRing(int ring, out Vector3 direction, out float radiusDegrees)
    {
        direction = Vector3.zero;
        radiusDegrees = 0f;
        if (vaultRenderer == null || ring < 0 || ring >= ringHipIds.Count)
        {
            return false;
        }

        Vector3 sum = Vector3.zero;
        foreach (int hipId in ringHipIds[ring])
        {
            if (vaultRenderer.TryGetStarDirectionByHipId(hipId, out Vector3 starDirection, out _))
            {
                sum += starDirection;
            }
        }

        if (sum.sqrMagnitude < 1e-8f)
        {
            return false;
        }

        direction = sum.normalized;
        radiusDegrees = ringRadii[ring];
        return true;
    }

    // ───────────────────────────── Guided trace ─────────────────────────────

    private static bool IsGuidedKind(CelestialMissionTargetKind kind)
    {
        return kind == CelestialMissionTargetKind.Constellation || kind == CelestialMissionTargetKind.Figure;
    }

    /// <summary>
    /// Missions to find a figure are drawn, not searched: the guide shows the first star, and
    /// each star the child points at draws the line to the next one, until the whole figure is
    /// on the sky (GuidedTracePath).
    /// </summary>
    private void PrepareGuidedTrace(CelestialMissionDefinition mission)
    {
        guidedSteps.Clear();
        guidedStepIndex = 0;
        guidedDwell = 0f;
        string code = mission.constellationCode?.Trim() ?? string.Empty;
        if (!IsGuidedKind(mission.targetKind) || code.Length == 0 || vaultRenderer == null
            || !ConstellationLineCatalogLoader.TryLoad(SkyCultureController.LineCatalogPathFor(code), out ConstellationLineCatalog catalog, out _)
            || !catalog.TryGetFigure(code, out ConstellationLineFigure figure))
        {
            return;
        }

        LoadFigure(code);
        List<int[]> lines = new List<int[]>();
        foreach (ConstellationLinePath path in figure.Polylines)
        {
            int[] hipIds = new int[path.HipIds.Count];
            for (int index = 0; index < hipIds.Length; index++)
            {
                hipIds[index] = path.HipIds[index];
            }

            lines.Add(hipIds);
        }

        guidedSteps.AddRange(GuidedTracePath.Build(
            lines,
            figure.Rings.Count,
            hipId => vaultRenderer.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo star) ? star.Magnitude : float.NaN,
            hipId => vaultRenderer.TryGetStarDirectionByHipId(hipId, out Vector3 direction, out _) ? direction.normalized : Vector3.zero));
    }

    private void EvaluateGuidedTrace(CelestialMissionDefinition mission, float elapsedSeconds)
    {
        // A star that has set cannot be pointed at: the guide draws that line for the child.
        while (guidedStepIndex < guidedSteps.Count && !IsGuidedStepObservable(guidedSteps[guidedStepIndex]))
        {
            guidedStepIndex++;
            guidedDwell = 0f;
        }

        if (guidedStepIndex >= guidedSteps.Count)
        {
            Complete(mission);
            return;
        }

        GuidedTraceStep step = guidedSteps[guidedStepIndex];
        targetInView = IsGuidedStepInView(step, guidedDwell > 0f);
        if (targetInView)
        {
            guidedDwell += elapsedSeconds;
            if (guidedDwell >= guidedStepSeconds)
            {
                guidedStepIndex++;
                guidedDwell = 0f;
                targetInView = false;
                if (guidedStepIndex >= guidedSteps.Count)
                {
                    Complete(mission);
                    return;
                }

                PlayTick();
                step = guidedSteps[guidedStepIndex];
            }
        }
        else
        {
            guidedDwell = Mathf.Max(0f, guidedDwell - elapsedSeconds);
        }

        statusMessage = GuidedInstruction(step);
    }

    private bool IsGuidedStepObservable(GuidedTraceStep step)
    {
        if (!vaultRenderer.HorizonClippingEnabled)
        {
            return true;
        }

        if (step.IsRing)
        {
            return step.RingIndex < ringHipIds.Count && Array.Exists(ringHipIds[step.RingIndex],
                hipId => vaultRenderer.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo ringStar) && ringStar.IsAboveHorizon);
        }

        return vaultRenderer.TryGetStarByHipId(step.ToHipId, out StellarVaultRenderer.StarInfo star) && star.IsAboveHorizon;
    }

    private bool IsGuidedStepInView(GuidedTraceStep step, bool wasInView)
    {
        float tolerance = starTargetDegrees * (wasInView ? 1.4f : 1f);
        Vector3 target;
        if (step.IsRing)
        {
            if (!TryGetGuidedRing(step.RingIndex, out Vector3 ringDirection, out float ringRadius))
            {
                return false;
            }

            target = vaultRenderer.SkyCenterWorldPosition + ringDirection * vaultRenderer.VaultRadius;
            tolerance = Mathf.Max(tolerance, ringRadius + 0.5f);
        }
        else
        {
            // TryGetStarByHipId gives positions relative to the sky centre.
            if (!vaultRenderer.TryGetStarByHipId(step.ToHipId, out StellarVaultRenderer.StarInfo star))
            {
                return false;
            }

            target = vaultRenderer.SkyCenterWorldPosition + star.WorldPosition;
        }

        // In the headset only the controller's beam draws (see IsMissionInView).
        if (VrRuntime.IsActive)
        {
            return VrRigController.TryGetSkyPointer(out Ray pointer) && Vector3.Angle(target - pointer.origin, pointer.direction) <= tolerance;
        }

        Transform view = targetCamera.transform;
        if (Vector3.Angle(target - view.position, view.forward) <= tolerance)
        {
            return true;
        }

        return DesktopPointer.TryGetSkyRay(targetCamera, out Ray mouse) && Vector3.Angle(target - mouse.origin, mouse.direction) <= tolerance;
    }

    private string GuidedInstruction(GuidedTraceStep step)
    {
        string count = $" ({guidedStepIndex + 1} de {guidedSteps.Count})";
        if (step.IsRing)
        {
            return VrRuntime.UsesHeadsetUi
                ? "Apunta al grupito de estrellas del círculo." + count
                : "Pon el ratón sobre el grupito de estrellas del círculo." + count;
        }

        string star = GuidedStarName(step.ToHipId);
        if (guidedStepIndex == 0)
        {
            return VrRuntime.UsesHeadsetUi
                ? $"Empieza en {star}: apúntale con el mando, dentro del anillo." + count
                : $"Empieza en {star}: pon el ratón sobre ella, dentro del anillo." + count;
        }

        return step.DrawsLine
            ? $"Sigue la línea hasta {star}." + count
            : $"Ahora salta a {star}, en el anillo." + count;
    }

    private string GuidedStarName(int hipId)
    {
        return vaultRenderer != null && vaultRenderer.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo star) && star.HasProperName
            ? star.DisplayName
            : "la estrella del anillo";
    }

    private void ClearMissionReveal()
    {
        if (revealedByMission && artRenderer != null)
        {
            artRenderer.SetRevealedConstellationCode(string.Empty);
        }

        revealedByMission = false;
    }

    // ───────────────────────────── Success ─────────────────────────────

    private void Complete(CelestialMissionDefinition mission)
    {
        if (completed)
        {
            return;
        }

        completed = true;
        targetInView = true;
        focusSeconds = requiredFocusSeconds;
        if (IsGuidedKind(mission.targetKind) && guidedSteps.Count > 0)
        {
            guidedStepIndex = guidedSteps.Count;
            // The reward for a figure drawn to the end: its illustration, whatever «Dibujos» says.
            if (artRenderer != null && !string.IsNullOrWhiteSpace(mission.constellationCode))
            {
                artRenderer.SetRevealedConstellationCode(mission.constellationCode.Trim());
                revealedByMission = true;
            }
        }
        bool firstTime = completedIds.Add(mission.id);
        passedIds.Remove(mission.id);
        SaveProgress();
        statusMessage = string.IsNullOrWhiteSpace(mission.success) ? "¡Misión lograda!" : mission.success;
        PlayChime();
        Speak(MissionCatalogLoader.SuccessClipId(mission.id), true);

        // A mission replayed from the past does not drag the player forward again.
        int act = ActiveActIndex;
        bool lastOfAct = activeMissionIndex >= firstMissionOfAct[act] + ActMissionCount(act) - 1;
        bool routeDone = completedIds.Count >= route.Count;
        if (routeDone && firstTime)
        {
            finished = true;
            statusMessage = finalMessage;
            Speak(MissionCatalogLoader.FinalClipId, true, 4f);
        }
        else if (lastOfAct)
        {
            int missing = ActMissionCount(act) - ActCompletedCount(act);
            string actName = $"«{ActTitle(act)}»";
            if (missing == 0)
            {
                statusMessage += acts.Count > 1
                    ? $" ¡Terminaste el acto {ActNumeral(act)}, {actName}! Sigue con el próximo acto o elige otro en «Actos»."
                    : string.Empty;
            }
            else
            {
                statusMessage += missing == 1
                    ? " Te falta una misión de este acto que estaba bajo el horizonte: vuelve a ella con «Anterior» y cambia la hora o el lugar."
                    : $" Te faltan {missing} misiones de este acto que estaban bajo el horizonte: vuelve a ellas con «Anterior» y cambia la hora o el lugar.";
            }

            if (firstTime && advanceAutomatically && activeMissionIndex < route.Count - 1)
            {
                advanceAt = Time.unscaledTime + advanceDelaySeconds;
            }
        }
        else if (firstTime && advanceAutomatically)
        {
            advanceAt = Time.unscaledTime + advanceDelaySeconds;
        }

        completionMessage = statusMessage;
    }

    private void AdvanceAfterSuccess()
    {
        if (HasMission && activeMissionIndex < route.Count - 1)
        {
            ActivateMission(activeMissionIndex + 1, true);
        }
    }

    private void ShowTransient(string message)
    {
        transientMessage = message;
        transientUntil = Time.unscaledTime + 3f;
    }

    // ───────────────────────────── Voice ─────────────────────────────

    private void Speak(string clipId, bool afterChime, float extraDelay = 0f)
    {
        if (!speakMissions || !Application.isPlaying)
        {
            return;
        }

        AudioClip clip = ConstellationNarrator.FindClip(clipId);
        if (clip == null)
        {
            return;
        }

        EnsureVoice();
        if (narrator != null)
        {
            // One voice at a time.
            narrator.Stop();
        }

        voice.Stop();
        voice.clip = clip;
        voice.volume = voiceVolume;
        float delay = (afterChime ? 0.7f : 0f) + extraDelay;
        if (delay > 0f)
        {
            voice.PlayDelayed(delay);
        }
        else
        {
            voice.Play();
        }
    }

    private void PlayChime()
    {
        if (!Application.isPlaying || chimeVolume <= 0f)
        {
            return;
        }

        EnsureVoice();
        if (chime == null)
        {
            chime = BuildChime();
        }

        voice.PlayOneShot(chime, chimeVolume);
    }

    /// <summary>One soft high note for each star of a guided trace.</summary>
    private void PlayTick()
    {
        if (!Application.isPlaying || chimeVolume <= 0f)
        {
            return;
        }

        EnsureVoice();
        if (tick == null)
        {
            const int SampleRate = 22050;
            const float Seconds = 0.25f;
            int length = Mathf.CeilToInt(Seconds * SampleRate);
            float[] samples = new float[length];
            for (int index = 0; index < length; index++)
            {
                float t = index / (float)SampleRate;
                samples[index] = Mathf.Exp(-t * 14f) * Mathf.Clamp01(t * 400f) * 0.25f * Mathf.Sin(2f * Mathf.PI * 1760f * t);
            }

            tick = AudioClip.Create("Guided Trace Tick", length, 1, SampleRate, false);
            tick.SetData(samples, 0);
        }

        voice.PlayOneShot(tick, chimeVolume * 0.7f);
    }

    /// <summary>Three rising bell notes (C, E, G), synthesised so no sound file is needed.</summary>
    private static AudioClip BuildChime()
    {
        const int SampleRate = 22050;
        float[] notes = { 1046.5f, 1318.5f, 1568f };
        const float NoteSeconds = 0.13f;
        const float TailSeconds = 0.5f;
        int length = Mathf.CeilToInt((NoteSeconds * notes.Length + TailSeconds) * SampleRate);
        float[] samples = new float[length];
        for (int note = 0; note < notes.Length; note++)
        {
            int start = Mathf.RoundToInt(note * NoteSeconds * SampleRate);
            for (int index = start; index < length; index++)
            {
                float t = (index - start) / (float)SampleRate;
                float envelope = Mathf.Exp(-t * 6f) * Mathf.Clamp01(t * 400f);
                samples[index] += envelope * 0.3f * (Mathf.Sin(2f * Mathf.PI * notes[note] * t)
                                                     + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[note] * t));
            }
        }

        AudioClip clip = AudioClip.Create("Mission Chime", length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void EnsureVoice()
    {
        if (voice != null)
        {
            return;
        }

        GameObject voiceObject = new GameObject("Mission Voice", typeof(AudioSource));
        voiceObject.transform.SetParent(transform, false);
        voice = voiceObject.GetComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.loop = false;
        // Not spatial, so it is understood wherever the child is looking.
        voice.spatialBlend = 0f;
    }

    // ───────────────────────────── Route and progress ─────────────────────────────

    private bool EnsureRoute()
    {
        if (routeLoaded)
        {
            return true;
        }

        routeLoaded = true;
        route.Clear();
        chapterOfMission.Clear();
        acts.Clear();
        firstMissionOfAct.Clear();
        string error = null;
        MissionCatalog catalog = null;
        if (useMissionCatalog && MissionCatalogLoader.TryLoad(out catalog, out error))
        {
            finalMessage = catalog.finalMessage ?? string.Empty;
            foreach (MissionChapter chapter in catalog.Chapters)
            {
                if (chapter.Missions.Count == 0)
                {
                    continue;
                }

                firstMissionOfAct.Add(route.Count);
                acts.Add(chapter);
                foreach (MissionEntry entry in chapter.Missions)
                {
                    route.Add(ToDefinition(entry));
                    chapterOfMission.Add(acts.Count - 1);
                }
            }
        }
        else
        {
            if (useMissionCatalog)
            {
                Debug.LogWarning($"Misiones: se usa la lista de respaldo. {error}", this);
            }

            acts.Add(new MissionChapter { id = "misiones", title = "Misiones", group = "general" });
            firstMissionOfAct.Add(0);
            foreach (CelestialMissionDefinition mission in missions ?? Array.Empty<CelestialMissionDefinition>())
            {
                route.Add(mission);
                chapterOfMission.Add(0);
            }
        }

        LoadProgress();
        return true;
    }

    private static CelestialMissionDefinition ToDefinition(MissionEntry entry)
    {
        MissionCatalogLoader.TryParseKind(entry.kind, out CelestialMissionTargetKind kind);
        MissionCatalogLoader.TryParseCulture(entry.culture, out SkyCulture culture);
        return new CelestialMissionDefinition
        {
            id = entry.id,
            title = entry.title,
            instruction = entry.instruction,
            targetKind = kind,
            hipId = entry.hip,
            constellationCode = entry.code?.Trim() ?? string.Empty,
            tab = entry.tab?.Trim() ?? string.Empty,
            culture = culture,
            success = entry.success
        };
    }

    private void LoadProgress()
    {
        completedIds.Clear();
        passedIds.Clear();
        activeMissionIndex = 0;
        if (!rememberProgress || route.Count == 0)
        {
            return;
        }

        Split(PlayerPrefs.GetString(CompletedKey, string.Empty), completedIds);
        Split(PlayerPrefs.GetString(PassedKey, string.Empty), passedIds);
        // Resume on the remembered mission if it is still open, else on the first one not done.
        string current = PlayerPrefs.GetString(CurrentKey, string.Empty);
        int remembered = route.FindIndex(mission => mission.id == current);
        int firstOpen = route.FindIndex(mission => !completedIds.Contains(mission.id) && !passedIds.Contains(mission.id));
        if (remembered >= 0 && (unlockAll || IsUnlocked(remembered)))
        {
            activeMissionIndex = remembered;
        }
        else
        {
            activeMissionIndex = firstOpen >= 0 ? firstOpen : route.Count - 1;
        }

        finished = completedIds.Count >= route.Count;
    }

    private void SaveProgress()
    {
        if (!rememberProgress)
        {
            return;
        }

        PlayerPrefs.SetString(CompletedKey, string.Join("|", completedIds));
        PlayerPrefs.SetString(PassedKey, string.Join("|", passedIds));
        PlayerPrefs.Save();
    }

    private static void Split(string value, HashSet<string> into)
    {
        foreach (string id in value.Split('|'))
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                into.Add(id);
            }
        }
    }

    // ───────────────────────────── Names and references ─────────────────────────────

    private string StarName(int hipId)
    {
        return vaultRenderer != null && vaultRenderer.TryGetStarByHipId(hipId, out StellarVaultRenderer.StarInfo star)
               && !string.IsNullOrWhiteSpace(star.DisplayName)
            ? star.DisplayName
            : "la estrella";
    }

    private static string FigureName(string code)
    {
        if (ConstellationInfoCatalogLoader.TryLoad(out ConstellationInfoCatalog catalog, out _)
            && catalog.TryGetEntry(code, out ConstellationInfoEntry entry))
        {
            return entry.name;
        }

        return code;
    }

    private void EnsureReferences()
    {
        if (targetCamera == null)
        {
            targetCamera = GetComponent<Camera>();
        }

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (vaultRenderer == null)
        {
            vaultRenderer = FindAnyObjectByType<StellarVaultRenderer>();
        }

        if (drawingController == null)
        {
            drawingController = GetComponent<ConstellationDrawingController>();
        }

        if (starDetailController == null)
        {
            starDetailController = GetComponent<StarDetailController>();
        }

        if (infoPanel == null)
        {
            infoPanel = GetComponent<ConstellationInfoPanel>();
        }

        if (narrator == null)
        {
            narrator = GetComponent<ConstellationNarrator>();
        }

        if (cultureController == null)
        {
            cultureController = FindAnyObjectByType<SkyCultureController>();
        }

        if (artRenderer == null)
        {
            artRenderer = FindAnyObjectByType<ConstellationArtRenderer>();
        }

        if (localSkyController == null)
        {
            localSkyController = FindAnyObjectByType<LocalSkyController>();
        }
    }
}
