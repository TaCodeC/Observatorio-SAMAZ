using System;
using System.Globalization;
using Samaz.Observatory.Astronomy;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The "Hora" page: a sky clock (<see cref="SkyClockDial"/>) to pick the hour, the date, a play
/// button that makes the sky turn, "Ahora" (the real clock) and "Esta noche". Times are the wall
/// clock of the chosen place (<see cref="LocalTime"/>); the sky itself is always computed in UTC.
/// The desktop panel gets a compact row with the same actions.
/// </summary>
public sealed partial class LocalSkyTestHud
{
    /// <summary>"Avanzar": ten minutes of sky per second, a whole night in about a minute.</summary>
    private const double ClockPlaySpeed = 600d;
    /// <summary>"Muy rápido": one hour of sky per second, a whole day in 24 seconds.</summary>
    private const double ClockFastSpeed = 3600d;
    private const int ClockSnapMinutes = 5;
    private const int TonightHour = 21;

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
    private DateTime shownClockDay = DateTime.MinValue;
    private GeoCoordinate shownClockLocation;
    private string shownClockSunLine = string.Empty;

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

        float quarter = (column - Gap * 3f) / 4f;
        float third = (column - Gap * 2f) / 3f;
        float half = (column - Gap) * 0.5f;
        float top = 240f;
        CreateClockButton("-1 día", page, left, top, quarter, RowHeight, ClockStepDays, -1);
        CreateClockButton("+1 día", page, left + (quarter + Gap), top, quarter, RowHeight, ClockStepDays, 1);
        CreateClockButton("-1 mes", page, left + (quarter + Gap) * 2f, top, quarter, RowHeight, ClockStepMonths, -1);
        CreateClockButton("+1 mes", page, left + (quarter + Gap) * 3f, top, quarter, RowHeight, ClockStepMonths, 1);
        top += RowStep;
        clockStopControl = CreateClockButton("Detener", page, left, top, third, RowHeight, ClockSpeedPreset, 0);
        clockPlayControl = CreateClockButton("Avanzar", page, left + third + Gap, top, third, RowHeight, ClockSpeedPreset, 1);
        clockFastControl = CreateClockButton("Muy rápido", page, left + (third + Gap) * 2f, top, third, RowHeight, ClockSpeedPreset, 2);
        top += RowStep;
        clockNowControl = CreateClockButton("Ahora", page, left, top, half, RowHeight, ClockNow);
        CreateClockButton("Esta noche", page, left + half + Gap, top, half, RowHeight, ClockTonight);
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
        string sky = SkySentence(light, morning) + (running ? " El cielo gira porque la Tierra da vueltas." : string.Empty);
        string screen = $"Hora: {time}, {local.Day} {MonthNames[local.Month - 1].Substring(0, 3)} · {SkyWord(light, morning).ToLowerInvariant()}";
        SetClockTexts(time, phrase, shownClockSunLine, sky, screen);

        SkyTimeMode mode = localSkyController.TimeMode;
        double speed = Math.Abs(localSkyController.SimulationSpeed);
        SetControl(clockStopControl, null, mode == SkyTimeMode.FixedUtc);
        SetControl(clockPlayControl, null, running && Math.Abs(speed - ClockPlaySpeed) < 1d);
        SetControl(clockFastControl, null, running && Math.Abs(speed - ClockFastSpeed) < 1d);
        SetControl(clockNowControl, null, mode == SkyTimeMode.SystemUtc);
        SetControl(screenClockPlayControl, running ? "Detener" : "Avanzar", running);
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

        DateTime utc = LocalTime.ToUtc(local, location);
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
