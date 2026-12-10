using System.Globalization;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using ItsTimeToPray.Core.Athkar;
using ItsTimeToPray.Core.Calculations;
using ItsTimeToPray.Core.Content;
using ItsTimeToPray.Core.Hijri;
using ItsTimeToPray.Core.Models;
using ItsTimeToPray.Core.Occasions;
using ItsTimeToPray.Core.Personalization;

namespace ItsTimeToPray.App.Pages;

public partial class HomePage : ContentPage
{
    /// <summary>
    /// Arabic ordinals of Ramadan's days for the "اليوم الثاني من رمضان"
    /// line — index is the day of the month; day 1 is greeted instead and
    /// never reaches this array. English just prints the number.
    /// </summary>
    private static readonly string[] RamadanDayWords =
    [
        "", "الأول", "الثاني", "الثالث", "الرابع", "الخامس", "السادس",
        "السابع", "الثامن", "التاسع", "العاشر", "الحادي عشر", "الثاني عشر",
        "الثالث عشر", "الرابع عشر", "الخامس عشر", "السادس عشر", "السابع عشر",
        "الثامن عشر", "التاسع عشر", "العشرون", "الحادي والعشرون",
        "الثاني والعشرون", "الثالث والعشرون", "الرابع والعشرون",
        "الخامس والعشرون", "السادس والعشرون", "السابع والعشرون",
        "الثامن والعشرون", "التاسع والعشرون", "الثلاثون"
    ];

    private readonly PrayerScheduleService _schedule = new();
    private readonly INotificationService _notifications;
    private readonly HijriDateConverter _hijri = new();
    private readonly HomeRow _datesRow = new(HomeRowKind.Dates);
    private readonly HomeRow _dhikrRow = new(HomeRowKind.Dhikr);
    private readonly HomeRow _nextRow = new(HomeRowKind.NextPrayer);
    private readonly HomeRow _countersSectionRow = new(HomeRowKind.Section);
    private readonly HomeRow _occasionRow = new(HomeRowKind.Occasion);
    private readonly HomeRow _gregYearRow = new(HomeRowKind.Occasion);
    private readonly HomeRow _hijriYearRow = new(HomeRowKind.Occasion);
    private readonly HomeRow _contentRow = new(HomeRowKind.Occasion);
    private readonly HomeRow _sectionRow = new(HomeRowKind.Section);
    private readonly Dictionary<Prayer, HomeRow> _timeRows;

    /// <summary>
    /// The list without the content card. The card exists only on days
    /// that have content (Fridays, Ramadan days and nights, occasion
    /// greeting days), so it is inserted into — or removed from — a copy
    /// of this list whenever that changes, rather than being a row that
    /// would sit empty the rest of the year.
    /// </summary>
    private readonly List<HomeRow> _baseRows;
    private bool _contentShown;
    private string? _contentSection;
    private DateOnly _contentDay;
    private bool _contentStale = true;

    private DaySnapshot? _snapshot;
    private IDispatcherTimer? _timer;
    private Dhikr? _dhikr;
    private DateOnly _dhikrDay;
    private bool _dhikrIsMorning;
    private bool _athkarIsMorning;
    private bool _greetingMorning;

    /// <summary>The three tabs the header row switches between.</summary>
    private enum HomeTab { Home, Tasbih, Qibla }

    /// <summary>Which of the three is on screen; the app always opens on Home.</summary>
    private HomeTab _tab = HomeTab.Home;

    public HomePage(INotificationService notifications)
    {
        InitializeComponent();
        _notifications = notifications;

        // The Qibla tab ships on Android only. It exists to turn a compass
        // needle, which a desktop has none of, and its page is plain text
        // that NVDA on Windows walks straight past — a tab that opens to
        // silence is worse than no tab at all. Windows therefore gets two
        // tabs and the grid gives the third column back, so the pair stays
        // evenly spread instead of leaving a hole where the third was.
        if (OperatingSystem.IsWindows())
        {
            TabQiblaButton.IsVisible = false;
            TabBarGrid.ColumnDefinitions.RemoveAt(2);
        }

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
        _baseRows =
        [
            _datesRow,
            _dhikrRow,
            _nextRow,
            _countersSectionRow,
            _occasionRow,
            _gregYearRow,
            _hijriYearRow,
            _sectionRow,
            _timeRows[Prayer.Fajr],
            _timeRows[Prayer.Sunrise],
            _timeRows[Prayer.Dhuhr],
            _timeRows[Prayer.Asr],
            _timeRows[Prayer.Maghrib],
            _timeRows[Prayer.Isha],
        ];
        HomeList.ItemsSource = _baseRows;

        ApplyStaticTexts();
        ApplyRowColors();

        // Describes the open tab as "(current tab)" for screen readers —
        // the XAML text alone cannot say which one is active.
        UpdateTabButtons();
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

        // Every opening of the page gets fresh content — the pick below
        // re-runs on the next render, with the recent-items history that
        // keeps it from repeating the last texts shown.
        _contentStale = true;

        Refresh();
        StartTimer();

        // Returning to this page must not leave a paused dial: if the user
        // had the Qibla tab open when they left, it comes back live.
        if (_tab == HomeTab.Qibla)
            QiblaPanel.Resume();

        // A stale GPS fix (or one taken by an older version of the app) is
        // re-acquired in the background; Refresh() re-runs on the UI thread
        // with the new coordinates so display and notifications both move.
        _ = RefreshGpsIfStaleAsync();

        // Updates are checked at most once a day, Android only; failures are
        // swallowed inside — prayer times must never wait for the network.
        if (Settings.SetupDone)
            _ = UpdateService.CheckOnLaunchAsync();
    }

    private async Task RefreshGpsIfStaleAsync()
    {
        if (!await GpsService.RefreshIfStaleAsync())
            return;

        Dispatcher.Dispatch(Refresh);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        // An off-screen page should not keep the magnetometer running.
        QiblaPanel.Pause();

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
    /// Language-dependent static texts (prayer names, section titles). The
    /// date matters: on a Friday Dhuhr is named "صلاة الجمعة" in every row
    /// it appears in, on every other day it keeps its own name.
    /// </summary>
    private void ApplyStaticTexts(DateOnly? date = null)
    {
        _sectionRow.SectionText = Localizer.Get("A11y_TimesList");
        _countersSectionRow.SectionText = Localizer.Get("CountersSection");
        foreach (var (prayer, row) in _timeRows)
            row.Title = Localizer.Get(date is { } day ? prayer.NameKey(day) : $"{prayer}");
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

    // --- Tabs ----------------------------------------------------------------

    private void OnTabHomeClicked(object? sender, EventArgs e) => SwitchTab(HomeTab.Home);

    private void OnTabTasbihClicked(object? sender, EventArgs e) => SwitchTab(HomeTab.Tasbih);

    private void OnTabQiblaClicked(object? sender, EventArgs e) => SwitchTab(HomeTab.Qibla);

    /// <summary>
    /// Put one tab on screen and take the other two off it. The hidden
    /// views leave the accessibility tree, so a screen reader walks a
    /// single list instead of three stacked ones, and the compass is
    /// stopped the moment its tab is left — an idle sensor should never
    /// drain the battery.
    /// </summary>
    private void SwitchTab(HomeTab tab)
    {
        _tab = tab;

        HomeList.IsVisible = tab == HomeTab.Home;
        TasbihPanel.IsVisible = tab == HomeTab.Tasbih;
        QiblaPanel.IsVisible = tab == HomeTab.Qibla;

        if (tab == HomeTab.Qibla)
            QiblaPanel.Resume();
        else
            QiblaPanel.Pause();

        UpdateTabButtons();

        // Say which tab opened. Focus stays on the button that was
        // pressed, so without this the switch would be silent until the
        // user happened to read the button again.
        SemanticScreenReader.Announce(TabName(tab));
    }

    /// <summary>Re-mark the open tab on each button's spoken description.</summary>
    private void UpdateTabButtons()
    {
        SetTabState(TabHomeButton, _tab == HomeTab.Home, "TabHome");
        SetTabState(TabTasbihButton, _tab == HomeTab.Tasbih, "TabTasbih");
        SetTabState(TabQiblaButton, _tab == HomeTab.Qibla, "TabQibla");
    }

    /// <summary>
    /// A screen reader reads SemanticProperties.Description instead of the
    /// button text, so the open tab announces "… (current tab)" and the
    /// others stay plain. Formatted here rather than in XAML: the resource
    /// still holds the literal "{0}", which a reader would announce out
    /// loud as a placeholder.
    /// </summary>
    private static void SetTabState(Button button, bool current, string key)
    {
        var name = Localizer.Get(key);
        SemanticProperties.SetDescription(
            button,
            current ? Localizer.Format("TabCurrent", name) : name);
    }

    private static string TabName(HomeTab tab) => tab switch
    {
        HomeTab.Tasbih => Localizer.Get("TabTasbih"),
        HomeTab.Qibla => Localizer.Get("TabQibla"),
        _ => Localizer.Get("TabHome"),
    };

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
        ApplyStaticTexts(DateOnly.FromDateTime(snap.LocalNow));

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
            // The date decides the name: Dhuhr tomorrow (Saturday) reads as
            // "الظهر" even when today is Friday.
            _nextRow.NextName = Localizer.Get(next.Prayer.NameKey(DateOnly.FromDateTime(next.Time)));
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
                $"{Localizer.Get("CurrentPrayer")}: {Localizer.Get(current.Prayer.NameKey(DateOnly.FromDateTime(current.Time)))}";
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
    /// The occasion card, the two year counters and the content card.
    /// Re-rendered every second — only the "remaining" lines change.
    /// </summary>
    private void RenderCounters(DateTime now, string lang)
    {
        var adjustment = Settings.HijriAdjustment;

        // --- The occasion chain: countdown → greeting → Ramadan's daily track ---
        var state = OccasionCalculator.StateFor(now, adjustment);
        RenderOccasion(state, now, lang, adjustment);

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

        // --- Content of the day (Friday / Ramadan / occasion) ---
        RenderContent(state, now, lang);
    }

    /// <summary>
    /// The occasion row follows <see cref="OccasionPhase"/>: a plain day
    /// counts down to the next occasion, an occasion's own window greets
    /// for its whole length (three days for Eid al-Fitr, four for
    /// Eid al-Adha), and Ramadan tracks its days while counting to Fitr —
    /// day one with the greeting, every later day with its ordinal.
    /// </summary>
    private void RenderOccasion(OccasionState state, DateTime now, string lang, int adjustment)
    {
        switch (state.Phase)
        {
            case OccasionPhase.Ramadan:
            {
                _occasionRow.InfoTitle = Localizer.Get(OccasionTitleKey(state.Kind));
                var line = state.RamadanDay <= 1
                    ? GreetingText(state.Kind, lang)
                    : Localizer.Format("Ramadan_DayLine", DayWord(state.RamadanDay, lang));
                var fitr = state.Next.Date.ToDateTime(TimeOnly.MinValue);
                _occasionRow.InfoBody = string.Join('\n',
                    line,
                    Localizer.Format("Occasion_Remaining",
                        CountdownBreakdown.From(now, fitr, hijriMonths: true, hijriAdjustment: adjustment).Format(lang)));
                break;
            }

            case OccasionPhase.Greeting:
                _occasionRow.InfoTitle = Localizer.Get(OccasionTitleKey(state.Kind));
                _occasionRow.InfoBody = GreetingText(state.Kind, lang);
                break;

            default:
            {
                var target = state.Next.Date.ToDateTime(TimeOnly.MinValue);
                _occasionRow.InfoTitle = Localizer.Get(OccasionTitleKey(state.Next.Kind));
                _occasionRow.InfoBody = string.Join('\n',
                    Localizer.Format("Occasion_Falls", FormatGregorian(target, lang)),
                    Localizer.Format("Occasion_Remaining",
                        CountdownBreakdown.From(now, target, hijriMonths: true, hijriAdjustment: adjustment).Format(lang)),
                    Localizer.Get("Occasion_AllahKnows"));
                break;
            }
        }
    }

    /// <summary>
    /// The greeting of an occasion, in the profile's gender form and — when
    /// a name is stored — addressed to the user ("يا محمد، …"). No
    /// "don't forget" tail: a greeting is not a reminder.
    /// </summary>
    private static string GreetingText(OccasionKind kind, string lang)
    {
        var text = Localizer.GetGendered(OccasionGreetingKey(kind), Settings.Gender);
        return Addressing.Personalize(
            text, Settings.UserName, Settings.Gender, lang, remindToday: false);
    }

    /// <summary>
    /// The content card: an advice suited to the day plus a hadith (or a
    /// verse) from the same section — Friday's, a Ramadan day's or
    /// night's, an occasion's, or a sacred month's own advice file shown
    /// on every day of that month. Only shown on days that have such a
    /// section; a fresh pick on each page opening, new day or new
    /// section, never repeating the section's last four items.
    /// </summary>
    private void RenderContent(OccasionState state, DateTime now, string lang)
    {
        var sectionId = ContentSectionFor(state, now);
        if (sectionId is null || ContentCatalog.Section(sectionId) is null)
        {
            _contentSection = null;
            SetContentShown(false);
            return;
        }

        var today = DateOnly.FromDateTime(now);
        if (_contentStale || sectionId != _contentSection || today != _contentDay)
        {
            var section = ContentCatalog.Section(sectionId)!;
            var recent = LoadRecent(sectionId);
            var picked = ContentPicker.Pick(section, recent);

            recent.Add(picked.Tip.Id);
            if (picked.Extra is { } extra)
                recent.Add(extra.Id);
            while (recent.Count > 4)
                recent.RemoveAt(0);
            SaveRecent(sectionId, recent);

            _contentSection = sectionId;
            _contentDay = today;
            _contentStale = false;
            ApplyContentText(sectionId, picked, lang);
        }

        SetContentShown(true);
    }

    /// <summary>
    /// Which content section fits the moment, by the display priority:
    /// Ramadan first (its guidance belongs to the day between Fajr and
    /// Maghrib, its night's own after Maghrib), then an occasion's
    /// greeting day, then a sacred month's own advice for every day of
    /// that month, then Friday — and nothing on ordinary days.
    /// </summary>
    private string? ContentSectionFor(OccasionState state, DateTime now)
    {
        if (state.Phase == OccasionPhase.Ramadan)
        {
            var fajr = _snapshot?.Today[Prayer.Fajr] ?? TimeSpan.Zero;
            var maghrib = _snapshot?.Today[Prayer.Maghrib] ?? TimeSpan.FromDays(1);
            var time = now.TimeOfDay;
            return time >= fajr && time < maghrib ? "ramadanDay" : "ramadanNight";
        }

        if (state.Phase == OccasionPhase.Greeting)
            return OccasionSectionId(state.Kind);

        // A sacred month carries its advice file all month long — Muharram,
        // Rajab, Dhul-Qi'dah and Dhul-Hijjah are the four sacred months, and
        // each opens its own section on every day of that month.
        var monthSection = _hijri.Convert(now).Month switch
        {
            1 => "muharram",
            7 => "rajab",
            11 => "dhulQidah",
            12 => "dhulHijjah",
            _ => null,
        };
        if (monthSection is not null)
            return monthSection;

        // The weekly days that carry their own content, exactly as Friday
        // does: a section on those days alone, and nothing at all on any
        // other day — so an ordinary weekday shows no card.
        return DateOnly.FromDateTime(now).DayOfWeek switch
        {
            DayOfWeek.Friday => "friday",
            DayOfWeek.Monday or DayOfWeek.Thursday => "fasting",
            _ => null,
        };
    }

    /// <summary>Writes the picked advice and extra into the content row.</summary>
    private void ApplyContentText(string sectionId, PickedContent picked, string lang)
    {
        _contentRow.InfoTitle = Localizer.Get(ContentTitleKey(sectionId));

        var lines = new List<string> { ItemLine("ContentType_Tip", picked.Tip, lang) };
        if (picked.Extra is { } extra)
        {
            lines.Add(ItemLine(
                picked.ExtraKind == PickedContent.Hadith ? "ContentType_Hadith" : "ContentType_Verse",
                extra, lang));
            var source = extra.Source(lang);
            if (source is not null)
                lines.Add(source);
        }

        _contentRow.InfoBody = string.Join('\n', lines);

        static string ItemLine(string labelKey, ContentItem item, string language) =>
            $"{Localizer.Get(labelKey)}: {item.Text(language)}";
    }

    /// <summary>
    /// Inserts the content row before the prayer-times section, or takes it
    /// back out — the list is rebuilt only when the visibility actually
    /// changes, so the once-a-second renders never disturb the scroll.
    /// </summary>
    private void SetContentShown(bool shown)
    {
        if (_contentShown == shown)
            return;

        _contentShown = shown;
        var rows = new List<HomeRow>(_baseRows);
        if (shown)
            rows.Insert(rows.IndexOf(_sectionRow), _contentRow);
        HomeList.ItemsSource = rows;
    }

    /// <summary>The section's last four shown ids ("", none yet).</summary>
    private static List<string> LoadRecent(string sectionId) =>
        Preferences.Default.Get($"content_recent_{sectionId}", string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .ToList();

    private static void SaveRecent(string sectionId, List<string> ids) =>
        Preferences.Default.Set($"content_recent_{sectionId}", string.Join(',', ids));

    private static string ContentTitleKey(string sectionId) => sectionId switch
    {
        "friday" => "Content_Friday",
        "fasting" => "Content_Fasting",
        "ramadanDay" => "Content_RamadanDay",
        "ramadanNight" => "Content_RamadanNight",
        "muharram" => "Content_Muharram",
        "rajab" => "Content_Rajab",
        "dhulQidah" => "Content_DhulQidah",
        "dhulHijjah" => "Content_DhulHijjah",
        _ => "Content_Occasion",
    };

    /// <summary>The content section of an occasion's greeting day.</summary>
    private static string? OccasionSectionId(OccasionKind kind) =>
        kind == OccasionKind.Ramadan ? null
            : LowerFirst(OccasionSuffix(kind));

    /// <summary>Resource-key fragment shared by an occasion's titles, greetings and section.</summary>
    private static string OccasionSuffix(OccasionKind kind) => kind switch
    {
        OccasionKind.NewYear => "NewYear",
        OccasionKind.Ashura => "Ashura",
        OccasionKind.Mawlid => "Mawlid",
        OccasionKind.Isra => "Isra",
        OccasionKind.Shaban => "Shaban",
        OccasionKind.EidAlFitr => "EidFitr",
        OccasionKind.Arafah => "Arafah",
        OccasionKind.EidAlAdha => "EidAdha",
        _ => "Ramadan",
    };

    private static string OccasionTitleKey(OccasionKind kind) =>
        $"Occasion_{OccasionSuffix(kind)}Title";

    private static string OccasionGreetingKey(OccasionKind kind) =>
        $"Occasion_Greeting_{OccasionSuffix(kind)}";

    private static string LowerFirst(string text) =>
        char.ToLowerInvariant(text[0]) + text[1..];

    /// <summary>Day of Ramadan as a word in Arabic, as a number in English.</summary>
    private static string DayWord(int day, string lang) =>
        lang == "ar" && day > 0 && day < RamadanDayWords.Length
            ? RamadanDayWords[day]
            : day.ToString(CultureInfo.InvariantCulture);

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
