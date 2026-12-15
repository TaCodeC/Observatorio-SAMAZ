using System;
using System.Collections.Generic;
using System.Globalization;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The «Eventos» drawer of the Hora page, the third that slides out of the menu's side (with
/// «Actos» and the calendar): a catalogue of what is worth seeing from the chosen place, in three
/// lists (solar eclipses, lunar eclipses, full Moons), a decade at a time for the eclipses and a
/// year for the full Moons, 1900 to 2100. Only the eclipses seen from the place are listed (the
/// Sun or the Moon above the horizon at the peak; penumbral lunar ones, which barely show, are
/// left out). A row stops the sky's clock at that moment: an eclipse's peak, a full Moon's evening.
/// </summary>
public sealed partial class LocalSkyTestHud
{
    private const int EventRows = 13;
    private static readonly string[] EventCategoryNames = { "Eclipses de Sol", "Eclipses de Luna", "Lunas llenas" };
    // On the buttons, in two lines: a third of the drawer is too narrow for "Eclipses de Luna".
    private static readonly string[] EventCategoryButtons = { "Eclipses\nde Sol", "Eclipses\nde Luna", "Lunas\nllenas" };

    [SerializeField, HideInInspector] private UiDrawer eventsDrawer;
    [SerializeField, HideInInspector] private Text eventsTitleText;
    [SerializeField, HideInInspector] private Text eventsRangeText;
    [SerializeField, HideInInspector] private List<ControlButton> eventCategoryControls = new List<ControlButton>();
    [SerializeField, HideInInspector] private List<ControlButton> eventRowControls = new List<ControlButton>();
    [SerializeField, HideInInspector] private ControlButton eventsControl;
    private int eventCategory;
    // First year of the page shown (-1: the page of the clock's year, worked out on opening).
    private int eventRangeStart = -1;
    // What each row jumps to, on the place's clock.
    private readonly List<DateTime> eventTimesLocal = new List<DateTime>();
    private string shownEventsSignature;

    private void BuildEventsDrawer(RectTransform root, float menuHeight)
    {
        const float DrawerWidth = 720f;
        const float Inset = 26f;
        const float HeaderHeight = 62f;
        const float TabHeight = 76f;
        const float NavHeight = 64f;
        const float RowHeight = 44f;
        const float RowGap = 6f;
        const float Gap = 8f;
        float inner = DrawerWidth - Inset * 2f;
        float contentHeight = Inset + HeaderHeight + 12f + TabHeight + 10f + NavHeight + 10f + EventRows * (RowHeight + RowGap) + Inset;
        float drawerHeight = Mathf.Max(menuHeight + MenuOpenTabHeight, contentHeight);

        GameObject drawerObject = new GameObject("Events Drawer", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup), typeof(UiDrawer));
        drawerObject.transform.SetParent(root, false);
        RectTransform drawer = (RectTransform)drawerObject.transform;
        drawer.anchorMin = drawer.anchorMax = new Vector2(1f, 1f);
        drawer.pivot = new Vector2(0f, 1f);
        drawer.sizeDelta = new Vector2(DrawerWidth, drawerHeight);
        // A little deeper than the menu, as if it came out from behind it.
        drawer.localPosition = new Vector3(drawer.localPosition.x, drawer.localPosition.y, 12f);
        Image background = drawerObject.GetComponent<Image>();
        UiTheme.StylePanel(background, style.PanelRadius);
        background.raycastTarget = true;

        const float BackWidth = 190f;
        eventsTitleText = CreateText("Events Title", drawer, style.SmallSize, FontStyle.Bold, TextAnchor.MiddleLeft, UiTheme.Accent);
        SetTopRect(eventsTitleText.rectTransform, Inset, Inset, inner - BackWidth - 16f, HeaderHeight);
        eventsTitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
        eventsTitleText.resizeTextForBestFit = true;
        eventsTitleText.resizeTextMinSize = 18;
        eventsTitleText.resizeTextMaxSize = style.SmallSize;
        eventsTitleText.text = "Eventos";
        Button backButton = CreateButton("Volver", drawer, Inset + inner - BackWidth, Inset, BackWidth, HeaderHeight, TextAnchor.MiddleCenter);
        backButton.gameObject.name = "Back Button";
        UiBinding.OnClick(backButton, HideEvents);

        float top = Inset + HeaderHeight + 12f;
        float third = (inner - Gap * 2f) / 3f;
        eventCategoryControls.Clear();
        for (int category = 0; category < EventCategoryNames.Length; category++)
        {
            ControlButton control = CreateClockButton(EventCategoryButtons[category], drawer, Inset + category * (third + Gap), top, third, TabHeight, ChooseEventCategory, category);
            control.Button.gameObject.name = "Category " + category;
            control.Label.fontSize = style.SmallSize - 5;
            control.Label.lineSpacing = 0.9f;
            control.Label.alignment = TextAnchor.MiddleCenter;
            control.Label.horizontalOverflow = HorizontalWrapMode.Wrap;
            eventCategoryControls.Add(control);
        }

        top += TabHeight + 10f;
        const float NavWidth = 100f;
        CreateClockButton("‹", drawer, Inset, top, NavWidth, NavHeight, StepEventsPage, -1);
        CreateClockButton("›", drawer, Inset + inner - NavWidth, top, NavWidth, NavHeight, StepEventsPage, 1);
        eventsRangeText = CreateText("Events Range", drawer, style.TextSize, FontStyle.Bold, TextAnchor.MiddleCenter, UiTheme.TitleColor);
        SetTopRect(eventsRangeText.rectTransform, Inset + NavWidth + Gap, top, inner - (NavWidth + Gap) * 2f, NavHeight);
        top += NavHeight + 10f;

        eventRowControls.Clear();
        for (int row = 0; row < EventRows; row++)
        {
            Button button = CreateButton(" ", drawer, Inset, top + row * (RowHeight + RowGap), inner, RowHeight, TextAnchor.MiddleLeft);
            button.gameObject.name = "Event " + row;
            UiBinding.OnClick(button, PickEvent, row);
            Text label = button.GetComponentInChildren<Text>(true);
            label.fontSize = style.SmallSize - 2;
            eventRowControls.Add(new ControlButton(button, label));
            button.gameObject.SetActive(false);
        }

        eventsDrawer = drawerObject.GetComponent<UiDrawer>();
        // Open just right of the menu; hidden, tucked behind it.
        eventsDrawer.Initialize(new Vector2(18f, MenuOpenTabHeight), new Vector2(-DrawerWidth, MenuOpenTabHeight));
        drawerObject.SetActive(false);
    }

    /// <summary>The Hora page's «Eventos»: opens the catalogue on the clock's decade (or closes it).</summary>
    public void ToggleEvents()
    {
        if (eventsDrawer == null)
        {
            return;
        }

        if (eventsDrawer.IsOpen && Application.isPlaying)
        {
            HideEvents();
            return;
        }

        HideActs();
        HideCalendar();
        eventRangeStart = -1;
        shownEventsSignature = null;
        eventsDrawer.Open();
        RefreshHud();
    }

    /// <summary>The catalogue's «Volver»: it slides back behind the menu.</summary>
    public void HideEvents()
    {
        if (eventsDrawer != null)
        {
            eventsDrawer.Close();
        }
    }

    /// <summary>One of the three lists: 0 solar eclipses, 1 lunar eclipses, 2 full Moons.</summary>
    public void ChooseEventCategory(int category)
    {
        int year = eventRangeStart >= 0 ? eventRangeStart : FirstSimulatedYear;
        if (TryGetClock(out _, out DateTime local))
        {
            year = local.Year;
        }

        eventCategory = Mathf.Clamp(category, 0, EventCategoryNames.Length - 1);
        eventRangeStart = EventPageStart(year);
        RefreshHud();
    }

    /// <summary>The previous or next page: a decade of eclipses, a year of full Moons.</summary>
    public void StepEventsPage(int direction)
    {
        if (eventRangeStart < 0)
        {
            return;
        }

        int years = EventPageYears();
        eventRangeStart = Mathf.Clamp(eventRangeStart + Math.Sign(direction) * years, FirstSimulatedYear, EventPageStart(LastSimulatedYear));
        RefreshHud();
    }

    /// <summary>A row of the list: the sky at that moment, the clock standing still.</summary>
    public void PickEvent(int row)
    {
        if (row < 0 || row >= eventTimesLocal.Count || !TryGetClock(out GeoCoordinate location, out _))
        {
            return;
        }

        DateTime when = eventTimesLocal[row];
        JumpTo(location, when, $"{EventCategoryNames[eventCategory]}\n{when.Day} de {MonthNames[when.Month - 1]} de {when.Year}");
    }

    private int EventPageYears()
    {
        return eventCategory == 2 ? 1 : 10;
    }

    private int EventPageStart(int year)
    {
        int years = EventPageYears();
        int start = FirstSimulatedYear + (year - FirstSimulatedYear) / years * years;
        return Mathf.Clamp(start, FirstSimulatedYear, LastSimulatedYear);
    }

    /// <summary>The page's events, worked out again only when the list, the page or the place changes.</summary>
    private void RefreshEvents(GeoCoordinate location, DateTime local)
    {
        if (eventsDrawer == null || !eventsDrawer.gameObject.activeSelf || eventsRangeText == null)
        {
            return;
        }

        if (eventRangeStart < 0)
        {
            eventRangeStart = EventPageStart(local.Year);
        }

        string signature = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2:0.0000}|{3:0.0000}",
            eventCategory, eventRangeStart, location.LatitudeDegrees, location.LongitudeDegrees);
        if (signature == shownEventsSignature)
        {
            return;
        }

        shownEventsSignature = signature;
        int years = EventPageYears();
        int lastYear = Mathf.Min(eventRangeStart + years - 1, LastSimulatedYear);
        eventsRangeText.text = years == 1 ? eventRangeStart.ToString(CultureInfo.InvariantCulture) : $"{eventRangeStart} – {lastYear}";
        string place = BuiltInSkyLocations.TryFindDefinition(location, out BuiltInSkyLocationDefinition definition) ? definition.ShortName : "aquí";
        eventsTitleText.text = $"Vistos desde {place}";

        for (int category = 0; category < eventCategoryControls.Count; category++)
        {
            SetControl(eventCategoryControls[category], null, category == eventCategory);
        }

        DateTime fromUtc = LocalTime.ToUtc(new DateTime(eventRangeStart, 1, 1), location);
        DateTime toUtc = LocalTime.ToUtc(new DateTime(lastYear + 1 > 9999 ? 9999 : lastYear + 1, 1, 1), location);
        List<string> labels = new List<string>();
        eventTimesLocal.Clear();
        try
        {
            if (eventCategory == 2)
            {
                foreach (DateTime fullUtc in SunMoonSky.FullMoons(fromUtc, toUtc))
                {
                    DateTime full = LocalTime.ToLocal(fullUtc, location);
                    // Full in the small hours: the evening before shows it rising round.
                    DateTime evening = (full.Hour < 12 ? full.Date.AddDays(-1d) : full.Date).AddHours(TonightHour);
                    eventTimesLocal.Add(evening);
                    labels.Add($"{full.Day} {ShortMonthNames[full.Month - 1]} {full.Year} · llena a las {full.ToString("H:mm", CultureInfo.InvariantCulture)}");
                }
            }
            else
            {
                var eclipses = eventCategory == 0
                    ? SunMoonSky.SolarEclipsesSeenFrom(location, fromUtc, toUtc)
                    : SunMoonSky.LunarEclipsesSeenFrom(location, fromUtc, toUtc);
                foreach ((DateTime peakUtc, string kind) in eclipses)
                {
                    DateTime peak = LocalTime.ToLocal(peakUtc, location);
                    eventTimesLocal.Add(peak);
                    labels.Add($"{peak.Day} {ShortMonthNames[peak.Month - 1]} {peak.Year} · {kind} · {peak.ToString("H:mm", CultureInfo.InvariantCulture)}");
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"No se pudieron buscar los eventos: {exception.Message}", this);
        }

        for (int row = 0; row < eventRowControls.Count; row++)
        {
            ControlButton control = eventRowControls[row];
            if (!IsBuilt(control))
            {
                continue;
            }

            bool shown = row < labels.Count || row == 0;
            control.Button.gameObject.SetActive(shown);
            if (shown)
            {
                string label = row < labels.Count ? labels[row] : "Ninguno visible desde aquí en estos años";
                SetControl(control, label, false);
                control.Button.interactable = row < labels.Count;
            }
        }
    }
}
