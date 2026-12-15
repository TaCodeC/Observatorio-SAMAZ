using System;
using System.Collections.Generic;
using System.Globalization;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The "Hora" page: a sky clock (<see cref="SkyClockDial"/>) to pick the hour, the date (a day
/// back or forward, or a calendar that slides out of the menu's side like the list of acts), a
/// play button that makes the sky turn, "Ahora" (the real clock) and "Esta noche". Times are the
/// wall clock of the chosen place (<see cref="LocalTime"/>); the sky itself is always computed in
/// UTC. The desktop panel gets a compact row with the same actions.
/// </summary>
public sealed partial class LocalSkyTestHud
{
    /// <summary>"Avanzar": ten minutes of sky per second, a whole night in about a minute.</summary>
    private const double ClockPlaySpeed = 600d;
    /// <summary>"Muy rápido": one hour of sky per second, a whole day in 24 seconds.</summary>
    private const double ClockFastSpeed = 3600d;
    private const int ClockSnapMinutes = 5;
    private const int TonightHour = 21;

    private const int CalendarCells = 42;
    // The calendar and the clock stay within 1900-2100: there the ephemeris is exact (ΔT known
    // since 1900, extrapolated by at most a couple of minutes to 2100, which an eclipse can
    // stand) and the stars, drawn at their J2000 places without proper motion, are off by less
    // than 0.1°; farther away both drift (a degree in a thousand years for the fastest stars).
    private const int FirstSimulatedYear = 1900;
    private const int LastSimulatedYear = 2100;
    private const int CalendarYearCells = 20;
    private static readonly DateTime FirstSimulatedTime = new DateTime(FirstSimulatedYear, 1, 1, 0, 0, 0);
    private static readonly DateTime LastSimulatedTime = new DateTime(LastSimulatedYear, 12, 31, 23, 59, 0);
    // Mexican calendars start the week on Sunday.
    private static readonly string[] WeekdayInitials = { "D", "L", "M", "M", "J", "V", "S" };
    private static readonly string[] ShortMonthNames =
    {
        "ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"
    };

    private static readonly string[] MonthNames =
    {
        "enero", "febrero", "marzo", "abril", "mayo", "junio",
        "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"
    };

    private readonly float[] clockSunAltitudes = new float[SkyClockDial.Samples];
    [SerializeField, HideInInspector] private SkyClockDial clockDial;
    [SerializeField, HideInInspector] private Text clockTimeText;
    [SerializeField, HideInInspector] private Text clockPhraseText;
    [SerializeField, HideInInspector] private Text clockSunText;
    [SerializeField, HideInInspector] private Text clockSkyText;
    [SerializeField, HideInInspector] private Text screenClockText;
    [SerializeField, HideInInspector] private ControlButton clockStopControl;
    [SerializeField, HideInInspector] private ControlButton clockPlayControl;
    [SerializeField, HideInInspector] private ControlButton clockFastControl;
    [SerializeField, HideInInspector] private ControlButton clockNowControl;
    [SerializeField, HideInInspector] private ControlButton screenClockPlayControl;
    [SerializeField, HideInInspector] private ControlButton clockDateControl;
    [SerializeField, HideInInspector] private UiDrawer dateDrawer;
    [SerializeField, HideInInspector] private Text calendarMonthText;
    [SerializeField, HideInInspector] private ControlButton calendarTitleControl;
    [SerializeField, HideInInspector] private List<ControlButton> calendarDayControls = new List<ControlButton>();
    [SerializeField, HideInInspector] private List<ControlButton> calendarYearControls = new List<ControlButton>();
    [SerializeField, HideInInspector] private List<GameObject> calendarWeekdayObjects = new List<GameObject>();
    // First day of the month the calendar shows, whether it shows years instead of days (and
    // from which year), and what it last drew.
    private DateTime calendarMonth = DateTime.MinValue;
    private bool calendarShowsYears;
    private int calendarYearPage = FirstSimulatedYear;
    private string shownCalendarSignature;
    private DateTime shownClockDay = DateTime.MinValue;
    private GeoCoordinate shownClockLocation;
    private string shownClockSunLine = string.Empty;
    private string shownMoonLine = string.Empty;
    private DateTime shownMoonMinute = DateTime.MinValue;
    [SerializeField, HideInInspector] private Text calendarHeadingText;

    // ───────────────────────────── Layout ─────────────────────────────

    private void BuildFloatingTimePage(RectTransform page, float width, float height)
    {
        const float DialSize = 430f;
        const float ColumnGap = 40f;
        const float Gap = 16f;
        const float RowHeight = 70f;
        const float RowStep = 78f;
        float left = DialSize + ColumnGap;
        float column = width - left;

        GameObject dialObject = new GameObject("Sky Clock Dial", typeof(RectTransform), typeof(CanvasRenderer), typeof(SkyClockDial));
        dialObject.transform.SetParent(page, false);
        SetTopRect((RectTransform)dialObject.transform, 0f, Mathf.Max(0f, (height - DialSize) * 0.5f), DialSize, DialSize);
        clockDial = dialObject.GetComponent<SkyClockDial>();
        clockDial.raycastTarget = true;
        WireClock();

        // Text that changes while the clock runs sits on its own canvas (see CreateDynamicLayer).
        RectTransform dynamicLayer = CreateDynamicLayer(page);
        clockTimeText = CreateText("Clock Time", dynamicLayer, 64, FontStyle.Bold, TextAnchor.UpperLeft, UiTheme.TitleColor);
        SetTopRect(clockTimeText.rectTransform, left, 0f, column, 72f);
        clockPhraseText = CreateText("Clock Phrase", dynamicLayer, style.SmallSize, FontStyle.Bold, TextAnchor.UpperLeft, UiTheme.Accent);
        SetTopRect(clockPhraseText.rectTransform, left, 76f, column, 36f);
        clockSunText = CreateText("Clock Sun", dynamicLayer, 25, FontStyle.Normal, TextAnchor.UpperLeft, MutedTextColor);
        SetTopRect(clockSunText.rectTransform, left, 114f, column, 32f);
        clockSkyText = CreateText("Clock Sky", dynamicLayer, 25, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
        SetTopRect(clockSkyText.rectTransform, left, 148f, column, 88f);

        float third = (column - Gap * 2f) / 3f;
        float half = (column - Gap) * 0.5f;
        float top = 240f;
        // The date: a day back, the calendar (it opens beside the menu), a day forward.
        const float StepWidth = 130f;
        CreateClockButton("‹ día", page, left, top, StepWidth, RowHeight, ClockStepDays, -1);
        clockDateControl = CreateClockButton("Fecha", page, left + StepWidth + Gap, top, column - (StepWidth + Gap) * 2f, RowHeight, ToggleCalendar);
        clockDateControl.Button.gameObject.name = "Calendar Button";
        CreateClockButton("día ›", page, left + column - StepWidth, top, StepWidth, RowHeight, ClockStepDays, 1);
        top += RowStep;
        clockStopControl = CreateClockButton("Detener", page, left, top, third, RowHeight, ClockSpeedPreset, 0);
        clockPlayControl = CreateClockButton("Avanzar", page, left + third + Gap, top, third, RowHeight, ClockSpeedPreset, 1);
        clockFastControl = CreateClockButton("Muy rápido", page, left + (third + Gap) * 2f, top, third, RowHeight, ClockSpeedPreset, 2);
        top += RowStep;
        clockNowControl = CreateClockButton("Ahora", page, left, top, third, RowHeight, ClockNow);
        CreateClockButton("Esta noche", page, left + third + Gap, top, third, RowHeight, ClockTonight);
        // The catalogue of eclipses and full Moons, a third drawer beside the menu.
        eventsControl = CreateClockButton("Eventos", page, left + (third + Gap) * 2f, top, third, RowHeight, ToggleEvents);
        eventsControl.Button.gameObject.name = "Events Button";
    }

    /// <summary>The desktop panel's clock: one line of text and four small buttons.</summary>
    private float BuildScreenClock(RectTransform parent, float left, float top, float width)
    {
        screenClockText = CreateText("Clock", CreateDynamicLayer(parent), style.SmallSize, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
        SetTopRect(screenClockText.rectTransform, left, top, width, 20f);
        top += 22f;

        const float Gap = 4f;
        float quarter = (width - Gap * 3f) / 4f;
        CreateClockButton("-1 h", parent, left, top, quarter, style.RowHeight, ClockStepHours, -1);
        CreateClockButton("+1 h", parent, left + quarter + Gap, top, quarter, style.RowHeight, ClockStepHours, 1);
        screenClockPlayControl = CreateClockButton("Avanzar", parent, left + (quarter + Gap) * 2f, top, quarter, style.RowHeight, ToggleClockPlay);
        CreateClockButton("Noche", parent, left + (quarter + Gap) * 3f, top, quarter, style.RowHeight, ClockTonight);
        return 22f + style.RowStep;
    }

    private ControlButton CreateClockButton(string label, RectTransform parent, float left, float top, float width, float height, UnityEngine.Events.UnityAction<int> action, int argument)
    {
        ControlButton control = CreateClockButton(label, parent, left, top, width, height, null);
        UiBinding.OnClick(control.Button, action, argument);
        return control;
    }

    private ControlButton CreateClockButton(string label, RectTransform parent, float left, float top, float width, float height, UnityEngine.Events.UnityAction action)
    {
        Button button = CreateButton(label, parent, left, top, width, height, TextAnchor.MiddleCenter);
        if (action != null)
        {
            UiBinding.OnClick(button, action);
        }

        Text text = button.GetComponentInChildren<Text>(true);
        // Short words on narrow buttons: centred, without the side insets of the row buttons.
        text.rectTransform.offsetMin = new Vector2(6f, 0f);
        text.rectTransform.offsetMax = new Vector2(-6f, 0f);
        return new ControlButton(button, text);
    }

    /// <summary>
    /// The calendar: a drawer that slides out of the menu's right side (like the list of acts)
    /// with the month and year to step through, the days in weeks from Sunday, the chosen day lit
    /// and today in bold, and "Hoy". Picking a day keeps the hour. The month's name opens a grid
    /// of twenty years (the arrows then turn twenty or a hundred at a time), 1900 to 2100.
    /// </summary>
    private void BuildDateDrawer(RectTransform root, float menuHeight)
    {
        const float DrawerWidth = 720f;
        const float Inset = 26f;
        const float HeaderHeight = 62f;
        const float NavHeight = 70f;
        const float WeekHeight = 40f;
        const float CellHeight = 64f;
        const float Gap = 8f;
        const float FooterHeight = 66f;
        float inner = DrawerWidth - Inset * 2f;
        float contentHeight = Inset + HeaderHeight + 12f + NavHeight + 10f + WeekHeight + 6f * (CellHeight + Gap) + 6f + FooterHeight + Inset;
        float drawerHeight = Mathf.Max(menuHeight + MenuOpenTabHeight, contentHeight);

        GameObject drawerObject = new GameObject("Date Drawer", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup), typeof(UiDrawer));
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
        Text title = CreateText("Calendar Title", drawer, style.TitleSize - 4, FontStyle.Bold, TextAnchor.MiddleLeft, UiTheme.Accent);
        SetTopRect(title.rectTransform, Inset, Inset, inner - BackWidth - 16f, HeaderHeight);
        title.text = "Elige el día";
        calendarHeadingText = title;
        Button backButton = CreateButton("Volver", drawer, Inset + inner - BackWidth, Inset, BackWidth, HeaderHeight, TextAnchor.MiddleCenter);
        backButton.gameObject.name = "Back Button";
        UiBinding.OnClick(backButton, HideCalendar);

        // « year  ‹ month  [month of year: opens the years]  month ›  year »
        float top = Inset + HeaderHeight + 12f;
        const float NavWidth = 84f;
        CreateClockButton("«", drawer, Inset, top, NavWidth, NavHeight, CalendarArrow, -2);
        CreateClockButton("‹", drawer, Inset + NavWidth + Gap, top, NavWidth, NavHeight, CalendarArrow, -1);
        CreateClockButton("›", drawer, Inset + inner - NavWidth * 2f - Gap, top, NavWidth, NavHeight, CalendarArrow, 1);
        CreateClockButton("»", drawer, Inset + inner - NavWidth, top, NavWidth, NavHeight, CalendarArrow, 2);
        float monthLeft = Inset + (NavWidth + Gap) * 2f;
        calendarTitleControl = CreateClockButton("Mes", drawer, monthLeft, top, inner - (NavWidth + Gap) * 4f, NavHeight, ToggleCalendarYears);
        calendarTitleControl.Button.gameObject.name = "Calendar Month";
        calendarMonthText = calendarTitleControl.Label;
        calendarMonthText.fontStyle = FontStyle.Bold;
        top += NavHeight + 10f;

        float cellWidth = (inner - Gap * 6f) / 7f;
        calendarWeekdayObjects.Clear();
        for (int day = 0; day < 7; day++)
        {
            Text initial = CreateText("Weekday " + day, drawer, style.SmallSize, FontStyle.Bold, TextAnchor.MiddleCenter, MutedTextColor);
            SetTopRect(initial.rectTransform, Inset + day * (cellWidth + Gap), top, cellWidth, WeekHeight);
            initial.text = WeekdayInitials[day];
            calendarWeekdayObjects.Add(initial.gameObject);
        }

        // The years: five across, four down, over the days' place.
        float gridHeight = WeekHeight + 6f * (CellHeight + Gap) - Gap;
        float yearWidth = (inner - Gap * 4f) / 5f;
        float yearHeight = (gridHeight - Gap * 3f) / 4f;
        calendarYearControls.Clear();
        for (int cell = 0; cell < CalendarYearCells; cell++)
        {
            float x = Inset + cell % 5 * (yearWidth + Gap);
            float y = top + cell / 5 * (yearHeight + Gap);
            ControlButton control = CreateClockButton(" ", drawer, x, y, yearWidth, yearHeight, PickCalendarYear, cell);
            control.Button.gameObject.name = "Year " + cell;
            control.Button.gameObject.SetActive(false);
            calendarYearControls.Add(control);
        }

        top += WeekHeight;
        calendarDayControls.Clear();
        for (int cell = 0; cell < CalendarCells; cell++)
        {
            float x = Inset + cell % 7 * (cellWidth + Gap);
            float y = top + cell / 7 * (CellHeight + Gap);
            ControlButton control = CreateClockButton(" ", drawer, x, y, cellWidth, CellHeight, ClockPickCalendarDay, cell);
            control.Button.gameObject.name = "Day " + cell;
            control.Label.supportRichText = true;
            calendarDayControls.Add(control);
        }

        // Today, and jumps to what is worth seeing: the next full Moon, the next eclipse seen from here.
        float footerTop = drawerHeight - Inset - FooterHeight;
        float footerWidth = (inner - Gap * 2f) / 3f;
        CreateClockButton("Hoy", drawer, Inset, footerTop, footerWidth, FooterHeight, CalendarToday);
        CreateClockButton("Luna llena ›", drawer, Inset + footerWidth + Gap, footerTop, footerWidth, FooterHeight, CalendarFullMoon);
        CreateClockButton("Eclipse ›", drawer, Inset + (footerWidth + Gap) * 2f, footerTop, footerWidth, FooterHeight, CalendarNextEclipse);

        dateDrawer = drawerObject.GetComponent<UiDrawer>();
        // Open just right of the menu; hidden, tucked behind it.
        dateDrawer.Initialize(new Vector2(18f, MenuOpenTabHeight), new Vector2(-DrawerWidth, MenuOpenTabHeight));
        drawerObject.SetActive(false);
    }

    /// <summary>The dial's event is not saved with a scene: it is connected again whenever the menu is taken.</summary>
    private void WireClock()
    {
        if (clockDial != null)
        {
            clockDial.HourPicked -= ClockPickHour;
            clockDial.HourPicked += ClockPickHour;
        }
    }

    // ───────────────────────────── Refresh ─────────────────────────────

    private void RefreshClock()
    {
        if (clockTimeText == null && screenClockText == null)
        {
            return;
        }

        if (localSkyController == null || !localSkyController.HasActiveLocation)
        {
            SetClockTexts("--:--", "Sin cielo local", string.Empty, string.Empty, "Hora: -");
            return;
        }

        GeoCoordinate location = localSkyController.ActiveLocation;
        DateTime utc = localSkyController.CurrentUtcTime;
        DateTime local = LocalTime.ToLocal(utc, location);
        if (local < FirstSimulatedTime || local > LastSimulatedTime)
        {
            // A running clock stops at the edge of the dates the sky is exact for.
            localSkyController.SetFixedUtcTime(LocalTime.ToUtc(ClampToSimulatedRange(local), location));
            utc = localSkyController.CurrentUtcTime;
            local = LocalTime.ToLocal(utc, location);
        }

        float sunAltitude = (float)SolarDay.SunAltitudeDegrees(location, utc);
        SkyLight light = SolarDay.Classify(sunAltitude);
        bool morning = local.Hour < 12;
        bool running = localSkyController.TimeMode == SkyTimeMode.AcceleratedUtc && Math.Abs(localSkyController.SimulationSpeed) > 1d;

        if (local.Date != shownClockDay || location != shownClockLocation)
        {
            shownClockDay = local.Date;
            shownClockLocation = location;
            DateTime midnightUtc = LocalTime.ToUtc(local.Date, location);
            if (clockDial != null)
            {
                SolarDay.SampleDay(location, midnightUtc, clockSunAltitudes);
                clockDial.SetDay(clockSunAltitudes);
            }

            shownClockSunLine = DescribeSunriseAndSunset(location, midnightUtc, local.Date);
        }

        float hours = (float)local.TimeOfDay.TotalHours;
        if (clockDial != null)
        {
            clockDial.SetNow(hours, sunAltitude, SkyWord(light, morning));
        }

        string time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        string phrase = $"{SpokenHour(local)} · {local.Day} de {MonthNames[local.Month - 1]} de {local.Year}";
        DateTime minute = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0);
        if (minute != shownMoonMinute || location != shownClockLocation)
        {
            shownMoonMinute = minute;
            shownMoonLine = DescribeMoon(location, utc);
        }

        // The Moon first: the line cut when the text runs long is the last one.
        string sky = (shownMoonLine.Length > 0 ? shownMoonLine + "\n" : string.Empty)
                     + SkySentence(light, morning) + (running ? " El cielo gira porque la Tierra da vueltas." : string.Empty);
        string screen = $"Hora: {time}, {local.Day} {MonthNames[local.Month - 1].Substring(0, 3)} · {SkyWord(light, morning).ToLowerInvariant()}";
        SetClockTexts(time, phrase, shownClockSunLine, sky, screen);

        SkyTimeMode mode = localSkyController.TimeMode;
        double speed = Math.Abs(localSkyController.SimulationSpeed);
        SetControl(clockStopControl, null, mode == SkyTimeMode.FixedUtc);
        SetControl(clockPlayControl, null, running && Math.Abs(speed - ClockPlaySpeed) < 1d);
        SetControl(clockFastControl, null, running && Math.Abs(speed - ClockFastSpeed) < 1d);
        SetControl(clockNowControl, null, mode == SkyTimeMode.SystemUtc);
        SetControl(screenClockPlayControl, running ? "Detener" : "Avanzar", running);
        SetControl(clockDateControl, $"Fecha: {local.Day} {ShortMonthNames[local.Month - 1]} {local.Year}", dateDrawer != null && dateDrawer.IsOpen);
        SetControl(eventsControl, null, eventsDrawer != null && eventsDrawer.IsOpen);
        RefreshCalendar(location, local);
        RefreshEvents(location, local);
    }

    /// <summary>The month's days on the calendar, the chosen one lit and today in bold, when any of them changes.</summary>
    private void RefreshCalendar(GeoCoordinate location, DateTime local)
    {
        if (dateDrawer == null || !dateDrawer.gameObject.activeSelf || calendarMonthText == null)
        {
            return;
        }

        if (calendarMonth == DateTime.MinValue)
        {
            calendarMonth = new DateTime(local.Year, local.Month, 1);
        }

        DateTime today = LocalTime.ToLocal(DateTime.UtcNow, location).Date;
        string signature = calendarMonth.ToString("yyyyMM", CultureInfo.InvariantCulture)
                           + local.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                           + today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                           + (calendarShowsYears ? "Y" + calendarYearPage : "D");
        if (signature == shownCalendarSignature)
        {
            return;
        }

        shownCalendarSignature = signature;
        foreach (GameObject weekday in calendarWeekdayObjects)
        {
            if (weekday != null)
            {
                weekday.SetActive(!calendarShowsYears);
            }
        }

        for (int cell = 0; cell < calendarYearControls.Count; cell++)
        {
            ControlButton control = calendarYearControls[cell];
            if (!IsBuilt(control))
            {
                continue;
            }

            int year = calendarYearPage + cell;
            bool shown = calendarShowsYears && year <= LastSimulatedYear;
            control.Button.gameObject.SetActive(shown);
            if (shown)
            {
                SetControl(control, year.ToString(CultureInfo.InvariantCulture), year == calendarMonth.Year);
            }
        }

        if (calendarShowsYears)
        {
            int lastYear = Mathf.Min(calendarYearPage + CalendarYearCells - 1, LastSimulatedYear);
            SetControl(calendarTitleControl, $"{calendarYearPage} – {lastYear}", true);
        }
        else
        {
            string month = MonthNames[calendarMonth.Month - 1];
            SetControl(calendarTitleControl, char.ToUpperInvariant(month[0]) + month.Substring(1) + " de " + calendarMonth.Year, false);
        }

        DateTime first = CalendarFirstCell();
        for (int cell = 0; cell < calendarDayControls.Count; cell++)
        {
            ControlButton control = calendarDayControls[cell];
            if (!IsBuilt(control))
            {
                continue;
            }

            DateTime day = first.AddDays(cell);
            bool inMonth = !calendarShowsYears && day.Month == calendarMonth.Month;
            control.Button.gameObject.SetActive(inMonth);
            if (inMonth)
            {
                string number = day.Day.ToString(CultureInfo.InvariantCulture);
                SetControl(control, day == today ? "<b>" + number + "</b>" : number, day == local.Date);
            }
        }
    }

    /// <summary>The Sunday on or before the first of the calendar's month: the first cell of its grid.</summary>
    private DateTime CalendarFirstCell()
    {
        return calendarMonth.AddDays(-(int)calendarMonth.DayOfWeek);
    }

    private void SetClockTexts(string time, string phrase, string sun, string sky, string screen)
    {
        if (clockTimeText != null)
        {
            // Text ignores identical strings, so an unchanged clock does not rebuild the canvas.
            clockTimeText.text = time;
            clockPhraseText.text = phrase;
            clockSunText.text = sun;
            clockSkyText.text = sky;
        }

        if (screenClockText != null)
        {
            screenClockText.text = screen;
        }
    }

    // ───────────────────────────── Actions ─────────────────────────────

    private bool TryGetClock(out GeoCoordinate location, out DateTime local)
    {
        if (localSkyController == null || !localSkyController.HasActiveLocation)
        {
            location = default;
            local = default;
            return false;
        }

        location = localSkyController.ActiveLocation;
        local = LocalTime.ToLocal(localSkyController.CurrentUtcTime, location);
        return true;
    }

    /// <summary>
    /// Shows the sky at <paramref name="local"/> on the place's clock. A running clock keeps
    /// running from there; "Ahora" stops following the real clock.
    /// </summary>
    private void SetClockLocalTime(DateTime local)
    {
        if (!TryGetClock(out GeoCoordinate location, out _))
        {
            return;
        }

        DateTime utc = LocalTime.ToUtc(ClampToSimulatedRange(local), location);
        if (localSkyController.TimeMode == SkyTimeMode.AcceleratedUtc)
        {
            localSkyController.SetAcceleratedUtcTime(utc, localSkyController.SimulationSpeed);
        }
        else
        {
            localSkyController.SetFixedUtcTime(utc);
        }

        RefreshHud();
    }

    private void ClockPickHour(float hours)
    {
        if (!TryGetClock(out _, out DateTime local))
        {
            return;
        }

        int minutes = Mathf.RoundToInt(hours * 60f / ClockSnapMinutes) * ClockSnapMinutes;
        SetClockLocalTime(local.Date.AddMinutes(minutes % (24 * 60)));
    }

    public void ClockStepHours(int hours)
    {
        if (TryGetClock(out _, out DateTime local))
        {
            SetClockLocalTime(local.AddHours(hours));
        }
    }

    public void ClockStepDays(int days)
    {
        if (TryGetClock(out _, out DateTime local))
        {
            SetClockLocalTime(local.AddDays(days));
        }
    }

    public void ClockStepMonths(int months)
    {
        if (TryGetClock(out _, out DateTime local))
        {
            SetClockLocalTime(local.AddMonths(months));
        }
    }

    /// <summary>The date button: opens the calendar on the shown day's month (or closes it).</summary>
    public void ToggleCalendar()
    {
        if (dateDrawer == null)
        {
            return;
        }

        if (dateDrawer.IsOpen && Application.isPlaying)
        {
            HideCalendar();
            return;
        }

        HideActs();
        HideEvents();
        calendarShowsYears = false;
        SetCalendarHeading(null);
        if (TryGetClock(out _, out DateTime local))
        {
            calendarMonth = new DateTime(local.Year, local.Month, 1);
        }

        dateDrawer.Open();
        shownCalendarSignature = null;
        RefreshHud();
    }

    /// <summary>The calendar's "Volver": it slides back behind the menu.</summary>
    public void HideCalendar()
    {
        if (dateDrawer != null)
        {
            dateDrawer.Close();
        }
    }

    /// <summary>The calendar's arrows: a month (±1) or a year (±12) back or forward.</summary>
    public void CalendarStep(int months)
    {
        if (calendarMonth == DateTime.MinValue)
        {
            return;
        }

        DateTime next = calendarMonth.AddMonths(months);
        DateTime firstMonth = new DateTime(FirstSimulatedYear, 1, 1);
        DateTime lastMonth = new DateTime(LastSimulatedYear, 12, 1);
        calendarMonth = next < firstMonth ? firstMonth : next > lastMonth ? lastMonth : next;
        RefreshHud();
    }

    /// <summary>
    /// The calendar's arrows (±1 the near ones, ±2 the outer ones): a month or a year among the
    /// days; twenty or a hundred years among the years.
    /// </summary>
    public void CalendarArrow(int direction)
    {
        int sign = Math.Sign(direction);
        bool far = Math.Abs(direction) > 1;
        if (!calendarShowsYears)
        {
            CalendarStep(sign * (far ? 12 : 1));
            return;
        }

        int page = calendarYearPage + sign * (far ? 100 : CalendarYearCells);
        calendarYearPage = Mathf.Clamp(page, FirstSimulatedYear, YearPageOf(LastSimulatedYear));
        RefreshHud();
    }

    /// <summary>The month's name: shows the twenty years around the calendar's year, or the days again.</summary>
    public void ToggleCalendarYears()
    {
        if (calendarMonth == DateTime.MinValue)
        {
            return;
        }

        calendarShowsYears = !calendarShowsYears;
        calendarYearPage = YearPageOf(calendarMonth.Year);
        RefreshHud();
    }

    /// <summary>A year of the grid (<paramref name="cell"/> from its top left): its days, same month.</summary>
    public void PickCalendarYear(int cell)
    {
        int year = calendarYearPage + cell;
        if (calendarMonth == DateTime.MinValue || year < FirstSimulatedYear || year > LastSimulatedYear)
        {
            return;
        }

        calendarMonth = new DateTime(year, calendarMonth.Month, 1);
        calendarShowsYears = false;
        RefreshHud();
    }

    private static int YearPageOf(int year)
    {
        return FirstSimulatedYear + (year - FirstSimulatedYear) / CalendarYearCells * CalendarYearCells;
    }

    private static DateTime ClampToSimulatedRange(DateTime local)
    {
        return local < FirstSimulatedTime ? FirstSimulatedTime : local > LastSimulatedTime ? LastSimulatedTime : local;
    }

    /// <summary>A day of the calendar (<paramref name="cell"/> counted from its top left): the sky on that day, at the same hour.</summary>
    public void ClockPickCalendarDay(int cell)
    {
        if (calendarMonth == DateTime.MinValue || !TryGetClock(out _, out DateTime local))
        {
            return;
        }

        DateTime day = CalendarFirstCell().AddDays(cell);
        calendarMonth = new DateTime(day.Year, day.Month, 1);
        SetClockLocalTime(day.Date + local.TimeOfDay);
    }

    /// <summary>
    /// The calendar's "Luna llena": the evening of the next full Moon (nine at night on the
    /// place's clock, when it is up in the east), the clock standing still.
    /// </summary>
    public void CalendarFullMoon()
    {
        if (!TryGetClock(out GeoCoordinate location, out DateTime local))
        {
            return;
        }

        DateTime search = localSkyController.CurrentUtcTime;
        for (int tries = 0; tries < 3; tries++)
        {
            DateTime fullLocal = LocalTime.ToLocal(SunMoonSky.NextFullMoon(search), location);
            // Full in the small hours: the evening before shows it rising round.
            DateTime evening = (fullLocal.Hour < 12 ? fullLocal.Date.AddDays(-1d) : fullLocal.Date).AddHours(TonightHour);
            if (evening > local.AddHours(1d))
            {
                JumpTo(location, evening, $"Luna llena\n{evening.Day} de {MonthNames[evening.Month - 1]} de {evening.Year}");
                return;
            }

            search = LocalTime.ToUtc(fullLocal, location).AddDays(2d);
        }
    }

    /// <summary>The calendar's "Eclipse": the peak of the next eclipse seen from this place, the clock standing still.</summary>
    public void CalendarNextEclipse()
    {
        if (!TryGetClock(out GeoCoordinate location, out _))
        {
            return;
        }

        DateTime from = localSkyController.CurrentUtcTime.AddHours(6d);
        DateTime limit = LocalTime.ToUtc(LastSimulatedTime, location);
        if (SunMoonSky.TryFindNextEclipse(from, location, limit, out DateTime peakUtc, out string name))
        {
            DateTime peak = LocalTime.ToLocal(peakUtc, location);
            string title = char.ToUpperInvariant(name[0]) + name.Substring(1);
            JumpTo(location, peak, $"{title}\n{peak.Day} de {MonthNames[peak.Month - 1]} de {peak.Year}, {peak.ToString("H:mm", CultureInfo.InvariantCulture)}");
        }
        else
        {
            SetCalendarHeading("No hay más eclipses\nvisibles aquí hasta 2100");
        }
    }

    private void JumpTo(GeoCoordinate location, DateTime local, string heading)
    {
        DateTime target = ClampToSimulatedRange(local);
        localSkyController.SetFixedUtcTime(LocalTime.ToUtc(target, location));
        calendarMonth = new DateTime(target.Year, target.Month, 1);
        calendarShowsYears = false;
        SetCalendarHeading(heading);
        RefreshHud();
    }

    /// <summary>The calendar's heading: "Elige el día", or what a jump found, smaller and on two lines.</summary>
    private void SetCalendarHeading(string text)
    {
        if (calendarHeadingText == null)
        {
            return;
        }

        bool plain = text == null;
        calendarHeadingText.text = plain ? "Elige el día" : text;
        calendarHeadingText.fontSize = plain ? style.TitleSize - 4 : style.SmallSize;
    }

    /// <summary>The calendar's "Hoy": today's sky at the same hour.</summary>
    public void CalendarToday()
    {
        if (!TryGetClock(out GeoCoordinate location, out DateTime local))
        {
            return;
        }

        DateTime today = LocalTime.ToLocal(DateTime.UtcNow, location).Date;
        calendarMonth = new DateTime(today.Year, today.Month, 1);
        SetClockLocalTime(today + local.TimeOfDay);
    }

    /// <summary>The speed buttons: 0 stops the clock, 1 "Avanzar", 2 "Muy rápido".</summary>
    public void ClockSpeedPreset(int preset)
    {
        ClockSetSpeed(preset <= 0 ? 0d : preset == 1 ? ClockPlaySpeed : ClockFastSpeed);
    }

    /// <summary>0 stops the clock where it is; anything else makes the sky turn that many times faster.</summary>
    private void ClockSetSpeed(double secondsPerSecond)
    {
        if (localSkyController == null || !localSkyController.HasActiveLocation)
        {
            return;
        }

        DateTime utc = localSkyController.CurrentUtcTime;
        if (secondsPerSecond == 0d)
        {
            localSkyController.SetFixedUtcTime(utc);
        }
        else
        {
            localSkyController.SetAcceleratedUtcTime(utc, secondsPerSecond);
        }

        RefreshHud();
    }

    public void ToggleClockPlay()
    {
        bool running = localSkyController != null
                       && localSkyController.TimeMode == SkyTimeMode.AcceleratedUtc
                       && Math.Abs(localSkyController.SimulationSpeed) > 1d;
        ClockSetSpeed(running ? 0d : ClockPlaySpeed);
    }

    /// <summary>The sky right now, following the device's clock.</summary>
    public void ClockNow()
    {
        if (localSkyController == null)
        {
            return;
        }

        localSkyController.SetSystemUtcTime();
        RefreshHud();
    }

    /// <summary>Today, at nine in the evening on the place's clock, standing still.</summary>
    public void ClockTonight()
    {
        if (!TryGetClock(out GeoCoordinate location, out _))
        {
            return;
        }

        DateTime today = LocalTime.ToLocal(DateTime.UtcNow, location).Date;
        localSkyController.SetFixedUtcTime(LocalTime.ToUtc(today.AddHours(TonightHour), location));
        RefreshHud();
    }

    /// <summary>
    /// Changing place keeps the hour on the clock (nine at night in Mazatlán becomes nine at
    /// night in Tokyo), so every place shows its own night sky. The real clock ("Ahora") is
    /// left alone.
    /// </summary>
    private void ChangeLocationKeepingClock(BuiltInSkyLocation location)
    {
        DateTime wallClock = default;
        bool keepClock = localSkyController.TimeMode != SkyTimeMode.SystemUtc && TryGetClock(out _, out wallClock);
        localSkyController.SetBuiltInLocation(location);
        if (keepClock)
        {
            SetClockLocalTime(wallClock);
        }
    }

    // ───────────────────────────── Words ─────────────────────────────

    /// <summary>"9:00 de la noche", "12:30 del mediodía": the way a child says the hour.</summary>
    public static string SpokenHour(DateTime local)
    {
        int hour = local.Hour;
        int twelve = hour % 12 == 0 ? 12 : hour % 12;
        string part = hour < 6 ? "de la madrugada"
            : hour < 12 ? "de la mañana"
            : hour < 13 ? "del mediodía"
            : hour < 20 ? "de la tarde"
            : "de la noche";
        return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00} {2}", twelve, local.Minute, part);
    }

    private static string SkyWord(SkyLight light, bool morning)
    {
        switch (light)
        {
            case SkyLight.Day:
                return "Día";
            case SkyLight.Sunset:
                return morning ? "Amanecer" : "Atardecer";
            case SkyLight.Twilight:
                return morning ? "Alba" : "Anochecer";
            default:
                return "Noche";
        }
    }

    private static string SkySentence(SkyLight light, bool morning)
    {
        switch (light)
        {
            case SkyLight.Day:
                return "Es de día. El Sol tapa las estrellas; aquí las dejamos ver para aprender.";
            case SkyLight.Sunset:
                return morning ? "Amanece: las estrellas se van apagando." : "Atardece: salen las primeras estrellas brillantes.";
            case SkyLight.Twilight:
                return morning ? "Ya casi amanece: el cielo empieza a clarear." : "Anochece: el cielo todavía tiene un poco de luz.";
            default:
                return "Es de noche: la mejor hora para ver estrellas.";
        }
    }

    /// <summary>
    /// Where the Moon is now, in a child's words: its phase and direction and height if it is up,
    /// when it rises if not; at new Moon, that it stands by the Sun and does not show.
    /// </summary>
    private static string DescribeMoon(GeoCoordinate location, DateTime utc)
    {
        try
        {
            string phase = SunMoonSky.PhaseName(utc);
            if (phase == "nueva")
            {
                return "Luna nueva: está junto al Sol y no se ve.";
            }

            string moon = phase.StartsWith("cuarto", StringComparison.Ordinal) ? "La Luna en " + phase : "La Luna " + phase;
            SunMoonSky.MoonAltitudeAzimuth(utc, location, out double altitude, out double azimuth);
            if (altitude > 0d)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} está al {1}, a {2:0}° de altura.", moon, CompassWord(azimuth), altitude);
            }

            return SunMoonSky.TryFindMoonRiseOrSet(utc, location, true, 1.5d, out DateTime rise)
                ? $"{moon} sale a las {ClockText(rise, location)}."
                : $"{moon} no sale hoy.";
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static string CompassWord(double azimuthDegrees)
    {
        string[] words = { "norte", "noreste", "este", "sureste", "sur", "suroeste", "oeste", "noroeste" };
        int sector = (int)Math.Round(((azimuthDegrees % 360d) + 360d) % 360d / 45d) % 8;
        return words[sector];
    }

    private static string DescribeSunriseAndSunset(GeoCoordinate location, DateTime midnightUtc, DateTime day)
    {
        string place = BuiltInSkyLocations.TryFindDefinition(location, out BuiltInSkyLocationDefinition definition)
            ? "En " + definition.ShortName
            : "Aquí";
        bool rises = SolarDay.TryFindRiseOrSet(location, midnightUtc, true, 1d, out DateTime riseUtc);
        bool sets = SolarDay.TryFindRiseOrSet(location, midnightUtc, false, 1d, out DateTime setUtc);
        if (rises && sets)
        {
            return $"{place} el Sol sale a las {ClockText(riseUtc, location)} y se mete a las {ClockText(setUtc, location)}.";
        }

        if (rises)
        {
            return $"{place} el Sol sale a las {ClockText(riseUtc, location)}.";
        }

        if (sets)
        {
            return $"{place} el Sol se mete a las {ClockText(setUtc, location)}.";
        }

        bool up = SolarDay.SunAltitudeDegrees(location, midnightUtc.AddHours(12d)) > 0d;
        return up
            ? $"{place}, este {day.Day} de {MonthNames[day.Month - 1]} el Sol no se mete: es el día polar."
            : $"{place}, este {day.Day} de {MonthNames[day.Month - 1]} el Sol no sale: es la noche polar.";
    }

    private static string ClockText(DateTime utc, GeoCoordinate location)
    {
        return LocalTime.ToLocal(utc, location).ToString("H:mm", CultureInfo.InvariantCulture);
    }
}
