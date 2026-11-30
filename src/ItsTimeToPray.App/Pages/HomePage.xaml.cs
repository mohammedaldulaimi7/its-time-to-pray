using System.Globalization;
using Microsoft.Maui.Controls;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using ItsTimeToPray.Core.Athkar;
using ItsTimeToPray.Core.Calculations;
using ItsTimeToPray.Core.Hijri;
using ItsTimeToPray.Core.Models;
using ItsTimeToPray.Core.Occasions;
using ItsTimeToPray.Core.Personalization;

namespace ItsTimeToPray.App.Pages;

public partial class HomePage : ContentPage
{
    private readonly PrayerScheduleService _schedule = new();
    private readonly INotificationService _notifications;
    private readonly HijriDateConverter _hijri = new();
    private readonly HomeRow _datesRow = new(HomeRowKind.Dates);
    private readonly HomeRow _dhikrRow = new(HomeRowKind.Dhikr);
    private readonly HomeRow _nextRow = new(HomeRowKind.NextPrayer);
    private readonly HomeRow _countersSectionRow = new(HomeRowKind.Section);
    private readonly HomeRow _ramadanRow = new(HomeRowKind.Occasion);
    private readonly HomeRow _gregYearRow = new(HomeRowKind.Occasion);
    private readonly HomeRow _hijriYearRow = new(HomeRowKind.Occasion);
    private readonly HomeRow _fastingRow = new(HomeRowKind.Occasion);
    private readonly HomeRow _sectionRow = new(HomeRowKind.Section);
    private readonly Dictionary<Prayer, HomeRow> _timeRows;
    private DaySnapshot? _snapshot;
    private IDispatcherTimer? _timer;
    private Dhikr? _dhikr;
    private DateOnly _dhikrDay;
    private bool _dhikrIsMorning;
    private bool _athkarIsMorning;
    private bool _greetingMorning;

    public HomePage(INotificationService notifications)
    {
        InitializeComponent();
        _notifications = notifications;

        _timeRows = new()
        {
            [Prayer.Fajr] = new(HomeRowKind.Time, Prayer.Fajr),
            [Prayer.Sunrise] = new(HomeRowKind.Time, Prayer.Sunrise),
            [Prayer.Dhuhr] = new(HomeRowKind.Time, Prayer.Dhuhr),
            [Prayer.Asr] = new(HomeRowKind.Time, Prayer.Asr),
            [Prayer.Maghrib] = new(HomeRowKind.Time, Prayer.Maghrib),
            [Prayer.Isha] = new(HomeRowKind.Time, Prayer.Isha),
        };

        // Row order matches the visual order of the old static layout,
        // with the new cards folded in: date → dhikr → next prayer →
        // counters/occasions → prayer times.
        HomeList.ItemsSource = new List<HomeRow>
        {
            _datesRow,
            _dhikrRow,
            _nextRow,
            _countersSectionRow,
            _ramadanRow,
            _gregYearRow,
            _hijriYearRow,
            _fastingRow,
            _sectionRow,
            _timeRows[Prayer.Fajr],
            _timeRows[Prayer.Sunrise],
            _timeRows[Prayer.Dhuhr],
            _timeRows[Prayer.Asr],
            _timeRows[Prayer.Maghrib],
            _timeRows[Prayer.Isha],
        };

        ApplyStaticTexts();
        ApplyRowColors();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        try
        {
            var granted = await _notifications.EnsurePermissionAsync();
            PermissionHint.Text = Localizer.Get("NotificationsPermissionNeeded");
            PermissionHint.IsVisible = !granted && Settings.NotificationsEnabled;
        }
        catch
        {
            // Permission APIs can differ per platform; never block the UI for them.
            PermissionHint.IsVisible = false;
        }

        ShowSetupOnceIfAndroid();

        Refresh();
        StartTimer();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_timer is not null)
        {
            _timer.Tick -= OnTick;
            _timer.Stop();
        }
    }

    // --- Data ---------------------------------------------------------------

    private void Refresh()
    {
        _snapshot = _schedule.Snapshot();
        _hijri.AdjustmentDays = Settings.HijriAdjustment;
        Render();
        RescheduleNotifications();
    }

    /// <summary>
    /// Language-dependent static texts (prayer names, section title).
    /// </summary>
    private void ApplyStaticTexts()
    {
        _sectionRow.SectionText = Localizer.Get("A11y_TimesList");
        _countersSectionRow.SectionText = Localizer.Get("CountersSection");
        foreach (var (prayer, row) in _timeRows)
            row.Title = Localizer.Get(prayer.ToString());
    }

    /// <summary>
    /// Sunrise renders muted (secondary colour, not bold) like in the
    /// original static layout; every other prayer uses the primary style.
    /// </summary>
    private void ApplyRowColors()
    {
        var primary = (Color)Application.Current!.Resources["TextPrimary"];
        var secondary = (Color)Application.Current!.Resources["TextSecondary"];

        foreach (var (prayer, row) in _timeRows)
        {
            var muted = prayer == Prayer.Sunrise;
            row.TitleColor = muted ? secondary : primary;
            row.TimeColor = muted ? secondary : primary;
            row.TimeAttributes = muted ? FontAttributes.None : FontAttributes.Bold;
        }
    }

    private void Render()
    {
        if (_snapshot is null)
            return;

        var snap = _snapshot;
        var lang = Localizer.IsArabic ? "ar" : "en";

        var city = _schedule.GetPlaceName(snap.Location, lang);
        CityButton.Text = Localizer.Format("CurrentCity",
            string.IsNullOrEmpty(city) ? "—" : city);

        _datesRow.Gregorian = FormatGregorian(snap.LocalNow, lang);
        _datesRow.Hijri = _hijri.Format(snap.LocalNow, lang);
        ApplyStaticTexts();

        RenderDhikr(snap, lang);
        RenderCounters(snap.LocalNow, lang);

        var nextPrayer = snap.Next?.Prayer;
        var nextIsToday = snap.Next is { } n && n.Time.Date == snap.LocalNow.Date;

        foreach (var (prayer, row) in _timeRows)
        {
            row.TimeText = PrayerTimesCalculator.FormatTime(snap.Today[prayer], lang);

            // Highlight only when the next prayer belongs to today's list;
            // after Isha the next prayer is tomorrow's Fajr (shown in the card).
            var isNext = prayer == nextPrayer && nextIsToday;
            var isCurrent = snap.Current is { } cur && cur.Prayer == prayer
                            && cur.Time.Date == snap.LocalNow.Date;

            row.IsActive = isNext;
            row.BadgeVisible = isNext || isCurrent;
            row.BadgeText = isNext ? Localizer.Get("BadgeNext")
                : isCurrent ? Localizer.Get("BadgeCurrent")
                : string.Empty;
        }

        if (snap.Next is { } next)
        {
            _nextRow.NextCaption = next.Time.Date == snap.LocalNow.Date
                ? Localizer.Get("NextPrayer")
                : $"{Localizer.Get("NextPrayer")} — {Localizer.Get("Tomorrow")}";
            _nextRow.NextName = Localizer.Get(next.Prayer.ToString());
            _nextRow.CountdownText = FormatCountdown(next.Time - snap.LocalNow);
        }
        else
        {
            _nextRow.NextCaption = Localizer.Get("TimeRemaining");
            _nextRow.NextName = Localizer.Get("BeforeFajr");
            _nextRow.CountdownText = "--:--:--";
        }

        if (snap.Current is { } current)
        {
            _nextRow.CurrentLineVisible = true;
            _nextRow.CurrentLine =
                $"{Localizer.Get("CurrentPrayer")}: {Localizer.Get(current.Prayer.ToString())}";
        }
        else
        {
            _nextRow.CurrentLineVisible = false;
        }
    }

    /// <summary>
    /// One random dhikr for the part of the day: picked on the first
    /// render of the session, on a new day, and whenever the period flips
    /// (Fajr → Dhuhr), so the text never contradicts its caption.
    /// </summary>
    private void RenderDhikr(DaySnapshot snapshot, string lang)
    {
        var morning = AthkarCatalog.IsMorning(
            snapshot.LocalNow, snapshot.Today[Prayer.Fajr], snapshot.Today[Prayer.Dhuhr]);
        var today = DateOnly.FromDateTime(snapshot.LocalNow);

        if (_dhikr is null || _dhikrDay != today || _dhikrIsMorning != morning)
        {
            _dhikr = AthkarCatalog.Pick(morning);
            _dhikrDay = today;
            _dhikrIsMorning = morning;
        }

        _athkarIsMorning = morning;
        UpdateGreeting(snapshot.LocalNow, lang);

        _dhikrRow.InfoBody = lang == "ar"
            ? _dhikr.Arabic
            : $"{_dhikr.Arabic}\n{_dhikr.English}";
    }

    /// <summary>
    /// The greeting line. With a stored name it follows the greeting's
    /// own clock — "صباح الخير" from midnight to noon, "مساء الخير" from
    /// noon to midnight (the user's rule; deliberately NOT the athkar
    /// window, which ends at Dhuhr) — without one it stays the caption of
    /// the athkar set being shown. Called from the render and whenever
    /// the clock crosses noon, which no prayer moment marks.
    /// </summary>
    private void UpdateGreeting(DateTime localNow, string lang)
    {
        var morning = Addressing.IsGreetingMorning(localNow);
        _greetingMorning = morning;

        var name = Settings.UserName;
        _dhikrRow.InfoTitle = name.Length > 0
            ? Localizer.Format(Addressing.GreetingKey(morning, Settings.Gender, lang), name)
            : Localizer.Get(_athkarIsMorning ? "DhikrMorning" : "DhikrEvening");
    }

    /// <summary>
    /// The four counters: the Ramadan → Eid al-Fitr → Eid al-Adha chain,
    /// the Gregorian year, the Hijri year and the next sunnah fast.
    /// Re-rendered every second — only the "remaining" lines change.
    /// </summary>
    private void RenderCounters(DateTime now, string lang)
    {
        var adjustment = Settings.HijriAdjustment;

        // --- Ramadan → Eid al-Fitr → Eid al-Adha → next Ramadan ---
        var occasion = OccasionCalculator.Next(now, adjustment);
        var (titleKey, lineKey) = occasion.Kind switch
        {
            OccasionKind.Ramadan => ("Occasion_RamadanTitle", "Occasion_RamadanStarts"),
            OccasionKind.EidAlFitr => ("Occasion_EidFitrTitle", "Occasion_EidFitrFalls"),
            _ => ("Occasion_EidAdhaTitle", "Occasion_EidAdhaFalls"),
        };
        var occasionDay = occasion.Date.ToDateTime(TimeOnly.MinValue);
        _ramadanRow.InfoTitle = Localizer.Get(titleKey);
        _ramadanRow.InfoBody = string.Join('\n',
            Localizer.Format(lineKey, FormatGregorian(occasionDay, lang)),
            Localizer.Format("Occasion_Remaining",
                CountdownBreakdown.From(now, occasionDay, hijriMonths: true, hijriAdjustment: adjustment).Format(lang)),
            Localizer.Get("Occasion_AllahKnows"));

        // --- Gregorian year ---
        var gregorianEnd = new DateTime(now.Year + 1, 1, 1);
        _gregYearRow.InfoTitle = Localizer.Get("GregorianYearTitle");
        _gregYearRow.InfoBody = string.Join('\n',
            Localizer.Format("GregorianYearEnds", FormatGregorian(gregorianEnd.AddDays(-1), lang)),
            Localizer.Format("Occasion_Remaining", CountdownBreakdown.From(now, gregorianEnd).Format(lang)));

        // --- Hijri year ---
        var converter = new HijriDateConverter(adjustment);
        var (hijriYear, _, _) = converter.Convert(now);
        var hijriEnd = converter.ToGregorian(hijriYear + 1, 1, 1);
        _hijriYearRow.InfoTitle = Localizer.Get("HijriYearTitle");
        _hijriYearRow.InfoBody = string.Join('\n',
            Localizer.Format("HijriYearEnds", converter.Format(hijriEnd, lang)),
            Localizer.Format("Occasion_Remaining",
                CountdownBreakdown.From(now, hijriEnd, hijriMonths: true, hijriAdjustment: adjustment).Format(lang)));

        // --- Next sunnah fast ---
        var today = DateOnly.FromDateTime(now);
        var fast = SunnahFasting.FindNext(today, adjustment);
        _fastingRow.InfoTitle = Localizer.Get("FastingTitle");
        if (fast is { } next)
        {
            var fastName = Localizer.Get(next.Key);
            var days = next.Date.DayNumber - today.DayNumber;
            var body = days switch
            {
                0 => Localizer.Format("FastingToday", fastName),
                1 => Localizer.Format("FastingTomorrow", fastName),
                _ => Localizer.Format("FastingNext", fastName,
                    Localizer.Format("AfterDays", CountdownBreakdown.FormatDays(days, lang))),
            };

            // "يا محمد، اليوم صيام الاثنين والخميس — لا تنسَ" — the name
            // and the gendered tail appear only when they are known.
            _fastingRow.InfoBody = Addressing.Personalize(
                body, Settings.UserName, Settings.Gender, lang, remindToday: days == 0);
        }
        else
        {
            // Unreachable in practice (Monday/Thursday guarantee a hit
            // within four days) — kept so the row can never crash the tick.
            _fastingRow.InfoBody = string.Empty;
        }
    }

    private void RescheduleNotifications()
    {
        if (_snapshot is null)
            return;

        try
        {
            _notifications.RescheduleAll(_schedule.BuildNotifications(_snapshot));
        }
        catch (Exception ex)
        {
            // Notification scheduling must never crash the UI; it is retried
            // on every appearing / tick boundary anyway — but the failure is
            // kept in the delivery log so it can never be silent.
            DeliveryLog.Write($"home reschedule failed: {ex.Message}");
        }
    }

#if ANDROID
    private bool _setupShown;

    /// <summary>
    /// First launch: show the setup screen (the permissions an adhan needs to
    /// ring while the app is closed) until the user finishes or skips it —
    /// finishing/skipping writes Settings.SetupDone, a system-back leaves it
    /// unset so the next launch asks again. Once per process is enough.
    /// </summary>
    private void ShowSetupOnceIfAndroid()
    {
        if (Settings.SetupDone || _setupShown)
            return;

        _setupShown = true;
        Dispatcher.Dispatch(async () =>
        {
            try
            {
                await Shell.Current.GoToAsync("setup");
            }
            catch
            {
                // Never let the setup navigation break the home page.
            }
        });
    }
#else
    private void ShowSetupOnceIfAndroid()
    {
        // The setup screen is an Android concept (its permissions are
        // Android's); Windows has nothing to ask for.
    }
#endif

    // --- Timer --------------------------------------------------------------

    private void StartTimer()
    {
        _timer ??= Application.Current?.Dispatcher.CreateTimer();
        if (_timer is null)
            return;
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_snapshot is null)
        {
            Refresh();
            return;
        }

        var now = TimeZoneInfo.ConvertTime(DateTime.Now, TimeZoneInfo.Local, _snapshot.TimeZone);

        // A new day (or the next prayer's moment) arrived: recompute everything.
        if (now.Date != _snapshot.LocalNow.Date ||
            (_snapshot.Next is { } next && now >= next.Time))
        {
            Refresh();
            return;
        }

        if (_snapshot.Next is { } upcoming)
            _nextRow.CountdownText = FormatCountdown(upcoming.Time - now);

        var lang = Localizer.IsArabic ? "ar" : "en";

        // The greeting flips on the clock at noon — no prayer moment
        // marks that boundary, so the tick checks it itself.
        if (Addressing.IsGreetingMorning(now) != _greetingMorning)
            UpdateGreeting(now, lang);

        RenderCounters(now, lang);
    }

    // --- Navigation ---------------------------------------------------------

    private async void OnSettingsClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("settings");

    // The city line doubles as the entry point to city selection: NVDA
    // reaches Buttons with Tab and speaks their text, while a plain Label
    // outside the list is silent — so pressing Enter here lands on the
    // city card of Settings, where selection lives.
    private async void OnCityClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("settingssection?s=city");

    // --- Formatting ---------------------------------------------------------

    private static string FormatCountdown(TimeSpan remaining)
    {
        if (remaining < TimeSpan.Zero)
            remaining = TimeSpan.Zero;
        return $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
    }

    /// <summary>
    /// Gregorian date line. Arabic is built from fixed month names so the
    /// result never depends on the culture's default calendar (ar-SA would
    /// otherwise render Hijri month names).
    /// </summary>
    private static string FormatGregorian(DateTime date, string language)
    {
        if (language == "ar")
        {
            string[] days =
            [
                "الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"
            ];
            string[] months =
            [
                "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو",
                "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"
            ];
            return $"{days[(int)date.DayOfWeek]}، {date.Day} {months[date.Month - 1]} {date.Year}";
        }

        return date.ToString("dddd, MMMM d, yyyy", CultureInfo.GetCultureInfo("en-US"));
    }
}
