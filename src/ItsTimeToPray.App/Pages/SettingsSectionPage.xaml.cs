using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using ItsTimeToPray.Core.Adhans;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.App.Pages;

public partial class SettingsSectionPage : ContentPage, IQueryAttributable
{
    private static readonly int[] LeadChoices = [0, 5, 10, 15, 30];

    private readonly PrayerScheduleService _schedule = new();
    private readonly INotificationService _notifications;
    private readonly Dictionary<Entry, Prayer> _offsetEntries;
    private readonly Dictionary<Switch, Prayer> _notifySwitches;

    /// <summary>
    /// The six sound pickers keyed by their slot ("Fajr" … "Isha" plus
    /// "Friday"): slots are plain strings so the Friday prayer — not one
    /// of the five enum prayers — can carry its own recording through
    /// exactly the same code path.
    /// </summary>
    private readonly Dictionary<Picker, string> _adhanPickers;

    /// <summary>
    /// Every sound the device already holds, index-aligned with the picker
    /// items: slot 0 is empty and means "keep the general adhan", the rest
    /// are file names in AppDataDirectory/adhans/. Rebuilt on each fill, so
    /// a download made in the catalogue shows up on the next visit here.
    /// </summary>
    private readonly List<string> _adhanFiles = [];

    private int[] _leadValues = LeadChoices;
    private bool _loading = true;

    public SettingsSectionPage(INotificationService notifications)
    {
        InitializeComponent();
        _notifications = notifications;

        _offsetEntries = new()
        {
            [OffsetFajr] = Prayer.Fajr,
            [OffsetDhuhr] = Prayer.Dhuhr,
            [OffsetAsr] = Prayer.Asr,
            [OffsetMaghrib] = Prayer.Maghrib,
            [OffsetIsha] = Prayer.Isha,
        };
        _notifySwitches = new()
        {
            [NotifyFajrSwitch] = Prayer.Fajr,
            [NotifyDhuhrSwitch] = Prayer.Dhuhr,
            [NotifyAsrSwitch] = Prayer.Asr,
            [NotifyMaghribSwitch] = Prayer.Maghrib,
            [NotifyIshaSwitch] = Prayer.Isha,
        };
        _adhanPickers = new()
        {
            [AdhanFajrPicker] = "Fajr",
            [AdhanDhuhrPicker] = "Dhuhr",
            [AdhanAsrPicker] = "Asr",
            [AdhanMaghribPicker] = "Maghrib",
            [AdhanIshaPicker] = "Isha",
            [AdhanFridayPicker] = Settings.FridaySlot,
        };

        Populate();
        _loading = false;
    }

    // --- Which section this page shows (pushed from the settings menu) ------

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        var key = query.TryGetValue("s", out var value) ? value?.ToString() ?? "" : "";
        ShowSection(key);
    }

    private void ShowSection(string key)
    {
        // The sound and the times it calls to belong on one screen, so the
        // menu has a single entry for both — and the old "adhan" spelling
        // still opens it rather than falling through to the fallback.
        if (key == "adhan")
            key = "times";

        // Unknown/empty key keeps everything visible (safe fallback); the
        // menu always sends one of the four known keys.
        LanguageCard.IsVisible = key is "" or "general";
        ProfileCard.IsVisible = key is "" or "general";
        HijriCard.IsVisible = key is "" or "general";
        CalculationCard.IsVisible = key is "" or "times";
        OffsetsCard.IsVisible = key is "" or "times";
        CityCard.IsVisible = key is "" or "city";
        NotifCard.IsVisible = key is "" or "alerts";
        AdhanCard.IsVisible = key is "" or "times";

        // About is a menu whose three entries each own a page. The entries
        // themselves are deliberately NOT part of the "show everything"
        // fallback: a screen reader must meet the menu first and open one
        // page at a time, never the menu and all three pages stacked.
        AboutCard.IsVisible = key is "" or "about";
        AboutOverviewCard.IsVisible = key is "about-overview";
        AboutPrivacyCard.IsVisible = key is "about-privacy";
        AboutLinksCard.IsVisible = key is "about-links";

        // A global hotkey is a desktop affordance — an Android app cannot
        // register one — so the card is withheld there even on the fallback
        // key that otherwise shows every card.
        ShortcutsCard.IsVisible =
            OperatingSystem.IsWindows() && (key is "" or "shortcuts");

        // The gender choice shapes Arabic wording only: hidden entirely in
        // the English UI (the stored value survives a later switch back).
        var arabic = Localizer.IsArabic;
        ProfileGenderHintLabel.IsVisible = arabic;
        ProfileGenderPicker.IsVisible = arabic;
        ProfileTitleLabel.Text = Localizer.Get(arabic ? "ProfileSection" : "ProfileName");

        // Every navigation re-resolves the gendered hints — they may have
        // changed on another screen (or in setup).
        RefreshGenderedTexts();

        Title = key switch
        {
            "general" => Localizer.Get("MenuGeneral"),
            "times" => Localizer.Get("AdhanTimesSection"),
            "city" => Localizer.Get("City"),
            "alerts" => Localizer.Get("MenuAlerts"),
            "about" => Localizer.Get("MenuAbout"),
            "about-overview" => Localizer.Get("AboutOverview"),
            "about-privacy" => Localizer.Get("PrivacyPolicyTitle"),
            "about-links" => Localizer.Get("AboutLinks"),
            _ => Localizer.Get("Settings")
        };
    }

    /// <summary>
    /// Push another copy of this page for one of the About entries. Each
    /// entry gets its own page rather than swapped content: a screen
    /// reader walks a page from its top, and 56 policy paragraphs only
    /// read in full when they start there.
    /// </summary>
    private static Task OpenSection(string key) =>
        Shell.Current.GoToAsync($"settingssection?s={key}");

    private async void OnAboutOverviewClicked(object? sender, EventArgs e) =>
        await OpenSection("about-overview");

    private async void OnAboutPrivacyClicked(object? sender, EventArgs e) =>
        await OpenSection("about-privacy");

    private async void OnAboutLinksClicked(object? sender, EventArgs e) =>
        await OpenSection("about-links");

    /// <summary>
    /// Re-resolves every label on this page that has a feminine Arabic
    /// variant, so a gender change shows immediately — the same page holds
    /// both the picker and, for example, the Hijri-adjustment hint.
    /// </summary>
    private void RefreshGenderedTexts()
    {
        var gender = Settings.Gender;
        ProfileNameHintLabel.Text = Localizer.GetGendered("SetupNameHint", gender);
        ProfileGenderHintLabel.Text = Localizer.GetGendered("SetupGenderHint", gender);
        HijriHintLabel.Text = Localizer.GetGendered("HijriAdjustmentHint", gender);
        ManualHintLabel.Text = Localizer.GetGendered("ManualAdjustmentsHint", gender);
        AdhanOpenButton.Text = Localizer.GetGendered("AdhanCatalogOpen", gender);
        SemanticProperties.SetDescription(
            AdhanOpenButton, Localizer.GetGendered("AdhanCatalogOpen", gender));
        AdhanPerPrayerHintLabel.Text = Localizer.GetGendered("AdhanPerPrayerHint", gender);

        // The About blurb is the other gendered string on this page.
        AboutDescriptionLabel.Text = Localizer.GetGendered("AboutDescription", gender);

        // The Windows rows carry the same blurb, so a gender change has to
        // rebuild them too — this is the only place the wording moves.
        BuildAboutOverview();
    }
    // --- Fill the controls from the saved settings --------------------------

    private void Populate()
    {
        _loading = true;

        // Language: 0 = auto, 1 = Arabic, 2 = English
        LanguagePicker.Items.Add(Localizer.Get("LanguageAuto"));
        LanguagePicker.Items.Add(Localizer.Get("LanguageArabic"));
        LanguagePicker.Items.Add(Localizer.Get("LanguageEnglish"));
        LanguagePicker.SelectedIndex = Settings.Language switch
        {
            "ar" => 1,
            "en" => 2,
            _ => 0
        };

        // Name + gender (the name shows the stored value; on Windows that
        // is the PC user name until the user stores their own).
        ProfileNameEntry.Text = Settings.UserName;
        ProfileGenderPicker.Items.Clear();
        ProfileGenderPicker.Items.Add(Localizer.Get("ProfileGenderUnset"));
        ProfileGenderPicker.Items.Add(Localizer.Get("ProfileGenderMale"));
        ProfileGenderPicker.Items.Add(Localizer.Get("ProfileGenderFemale"));
        ProfileGenderPicker.SelectedIndex = Settings.Gender switch
        {
            "male" => 1,
            "female" => 2,
            _ => 0
        };

        // Calculation methods (order matches CalculationMethods.All).
        // Show the method actually in effect: until the user picks one, an
        // Iraqi city resolves to the official Iraqi method automatically.
        var effectiveId = Settings.EffectiveMethodId;
        var methodIndex = 0;
        for (var i = 0; i < CalculationMethods.All.Count; i++)
        {
            if (CalculationMethods.All[i].Id == effectiveId)
                methodIndex = i;
        }
        foreach (var method in CalculationMethods.All)
            MethodPicker.Items.Add(Localizer.Get(method.NameKey));
        MethodPicker.SelectedIndex = methodIndex;

        // Asr school
        AsrPicker.Items.Add(Localizer.Get("AsrStandard"));
        AsrPicker.Items.Add(Localizer.Get("AsrHanafi"));
        AsrPicker.SelectedIndex = Settings.HanafiAsr ? 1 : 0;

        // Hijri adjustment
        int hijri = Math.Clamp(Settings.HijriAdjustment, -2, 2);
        HijriValueLabel.Text = FormatSigned(hijri);
        UpdateHijriButtons(hijri);

        // Manual offsets
        foreach (var (entry, prayer) in _offsetEntries)
            entry.Text = Settings.GetOffset(prayer).ToString();

        // City / GPS
        RefreshCityLabel();
        GpsSwitch.IsToggled = Settings.UseGps;

        // Notifications
        NotifMasterSwitch.IsToggled = Settings.NotificationsEnabled;
        SoundSwitch.IsToggled = Settings.SoundEnabled;
        VibrateSwitch.IsToggled = Settings.VibrationEnabled;
        AdhanSwitch.IsToggled = Settings.AdhanEnabled;
        CurrentAdhanLabel.Text = Localizer.Format("AdhanCurrent", CurrentAdhanName());
        FillAdhanPickers();

        foreach (var (sw, prayer) in _notifySwitches)
            sw.IsToggled = Settings.GetNotify(prayer);

        // Reminder lead time (0 = at prayer time)
        var lead = Settings.ReminderLeadMinutes;
        _leadValues = LeadChoices.Contains(lead) ? LeadChoices : [.. LeadChoices, lead];
        foreach (var value in _leadValues)
            LeadPicker.Items.Add(LeadLabel(value));
        LeadPicker.SelectedIndex = Math.Max(0, Array.IndexOf(_leadValues, lead));

        // Windows keyboard shortcuts — read back from Settings and re-armed
        RefreshShortcuts();

        // About: the version line and the privacy policy paragraphs.
        var version = Localizer.Format(
            "CurrentVersion", UpdateService.CurrentVersionLabel());
        AboutVersionLabel.Text = version;
        SemanticProperties.SetDescription(AboutVersionLabel, version);

        BuildPrivacyPolicy();
        BuildAboutOverview();

        _loading = false;
    }

    /// <summary>
    /// Renders the privacy policy one entry per paragraph.
    ///
    /// A single 56-paragraph block would read as one enormous object: a
    /// screen reader could not walk it line by line, and there would be no
    /// way to jump from "أولاً" to "ثالثاً". Splitting on newlines gives
    /// one navigable object per paragraph, and the "#" the resources mark
    /// section headings with is stripped here and turned into bold text at
    /// a higher heading level — the marker never reaches the screen.
    ///
    /// Android keeps those objects as plain Labels: TalkBack reads a label
    /// as soon as it is reached. Windows cannot do that — NVDA walks only
    /// what it can focus, and a label parked inside a scrolling pane is
    /// skipped without a word — so the very same paragraphs are handed to
    /// the page as list rows there, the shape the home page already proved
    /// readable. One rendering or the other, never both at once.
    ///
    /// The wording follows the profile's gender: the Arabic resources
    /// carry a masculine and a feminine text, and English always gets the
    /// neutral one.
    /// </summary>
    private void BuildPrivacyPolicy()
    {
        var policy = Localizer.GetGendered("PrivacyPolicy", Settings.Gender);
        var primary = (Color)Application.Current!.Resources["TextPrimary"];
        var green = (Color)Application.Current!.Resources["PrayerGreen"];

        var lines = new List<PolicyLine>();

        foreach (var raw in policy.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;

            var isHeading = line[0] == '#';
            if (isHeading)
                line = line[1..];

            lines.Add(new PolicyLine(
                line,
                isHeading ? 16 : 14,
                isHeading ? FontAttributes.Bold : FontAttributes.None,
                isHeading ? green : primary,
                isHeading ? SemanticHeadingLevel.Level2 : SemanticHeadingLevel.None));
        }

        if (OperatingSystem.IsWindows())
        {
            PrivacyLayout.IsVisible = false;
            PrivacyList.IsVisible = true;
            PrivacyList.ItemsSource = lines;
            return;
        }

        PrivacyList.ItemsSource = null;
        PrivacyList.IsVisible = false;
        PrivacyLayout.IsVisible = true;
        PrivacyLayout.Children.Clear();

        foreach (var line in lines)
        {
            var label = new Label
            {
                Text = line.Text,
                FontSize = line.Size,
                FontAttributes = line.Weight,
                TextColor = line.Color,
            };

            if (line.Heading != SemanticHeadingLevel.None)
                SemanticProperties.SetHeadingLevel(label, line.Heading);

            PrivacyLayout.Children.Add(label);
        }
    }

    /// <summary>
    /// One policy line as the Windows list needs it: the text, the look it
    /// carries as a label, and the heading level a screen reader jumps by.
    /// </summary>
    private sealed record PolicyLine(
        string Text,
        double Size,
        FontAttributes Weight,
        Color Color,
        SemanticHeadingLevel Heading);

    /// <summary>
    /// Renders the overview one line per row on Windows — the privacy
    /// policy's proven shape: NVDA walks only what it can focus, so the six
    /// static labels Android reads with TalkBack would be skipped there
    /// without a word (the "لمحة" report: the button announces itself and
    /// the page behind it says nothing). Every value is taken from the same
    /// resources the labels bind to, so the two renderings cannot drift, and
    /// a rebuild is cheap enough to run on each navigation and on each
    /// gender change.
    /// </summary>
    private void BuildAboutOverview()
    {
        if (!OperatingSystem.IsWindows())
        {
            AboutOverviewList.ItemsSource = null;
            AboutOverviewList.IsVisible = false;
            AboutOverviewLabels.IsVisible = true;
            return;
        }

        var primary = (Color)Application.Current!.Resources["TextPrimary"];
        var secondary = (Color)Application.Current!.Resources["TextSecondary"];

        AboutOverviewLabels.IsVisible = false;
        AboutOverviewList.IsVisible = true;
        AboutOverviewList.ItemsSource = new List<PolicyLine>
        {
            new(Localizer.Format("CurrentVersion", UpdateService.CurrentVersionLabel()),
                14, FontAttributes.None, secondary, SemanticHeadingLevel.None),
            new(Localizer.GetGendered("AboutDescription", Settings.Gender),
                15, FontAttributes.None, primary, SemanticHeadingLevel.None),
            new(Localizer.Get("AboutDeveloper"),
                14, FontAttributes.None, secondary, SemanticHeadingLevel.None),
            new(Localizer.Get("AboutFeatures"),
                15, FontAttributes.None, primary, SemanticHeadingLevel.None),
            new(Localizer.Get("AboutCopyright"),
                14, FontAttributes.Bold, secondary, SemanticHeadingLevel.None),
            new(Localizer.Get("AboutModifiedBy"),
                14, FontAttributes.None, secondary, SemanticHeadingLevel.None),
        };
    }

    // --- About links ---------------------------------------------------------

    /// <summary>
    /// Opens one of the three addresses in the device browser. Failures are
    /// swallowed: a phone with no browser, or no network, must not throw a
    /// dialog the user cannot act on.
    /// </summary>
    private static async void OpenInBrowser(string url)
    {
        try
        {
            await Launcher.OpenAsync(url);
        }
        catch
        {
            // Nothing useful to say — the link simply stays unopened.
        }
    }

    private void OnAboutWebsiteClicked(object? sender, EventArgs e) =>
        OpenInBrowser("https://mohammedaldulaimi7.github.io/");

    private void OnAboutSourceClicked(object? sender, EventArgs e) =>
        OpenInBrowser("https://github.com/mohammedaldulaimi7/its-time-to-pray");

    private void OnAboutReleasesClicked(object? sender, EventArgs e) =>
        OpenInBrowser("https://github.com/mohammedaldulaimi7/mohammedaldulaimi7.github.io/releases");

    /// <summary>
    /// The policy page on the website — the same text, for anyone who would
    /// rather read it in the browser. The paragraphs stay in the app too.
    /// </summary>
    private void OnAboutPrivacySiteClicked(object? sender, EventArgs e) =>
        OpenInBrowser("https://mohammedaldulaimi7.github.io/privacy.html");

    /// <summary>
    /// Fills the six sound pickers (the five prayers + Friday): index 0 is
    /// "Default" (keep the general adhan above it), every other index a
    /// recording the device already holds. Called on every appearance as
    /// well as on construction — the catalogue is one tap away, and a file
    /// downloaded there has to be choosable on the way back without
    /// restarting the app. Guarded by <see cref="_loading"/> either way,
    /// so filling never reads as a change.
    /// </summary>
    private void FillAdhanPickers()
    {
        var wasLoading = _loading;
        _loading = true;

        _adhanFiles.Clear();
        _adhanFiles.Add(string.Empty);
        var listed = false;
        try
        {
            var dir = Path.Combine(FileSystem.AppDataDirectory, "adhans");
            if (Directory.Exists(dir))
                _adhanFiles.AddRange(Directory.GetFiles(dir, "*.mp3")
                    .Select(Path.GetFileName)
                    .OfType<string>()
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            listed = true;
        }
        catch
        {
            // An unreadable folder proves nothing about what is stored, so no
            // choice is touched — only a list known to be complete may
            // contradict the settings.
        }

        foreach (var (picker, slot) in _adhanPickers)
        {
            picker.Items.Clear();
            picker.Items.Add(Localizer.Get("AdhanDefaultItem"));
            for (var i = 1; i < _adhanFiles.Count; i++)
                picker.Items.Add(AdhanDisplayName(_adhanFiles[i]));

            var stored = Settings.GetAdhanFile(slot);
            var index = _adhanFiles.IndexOf(stored);
            if (index < 0 && stored.Length > 0 && listed)
            {
                // The recording is gone from the device: drop the choice so
                // the row, the stored setting and what actually plays at
                // prayer time tell the same story.
                Settings.SetAdhanFile(slot, string.Empty);
                Settings.SetAdhanUri(slot, string.Empty);
                Settings.SetAdhanName(slot, string.Empty);
                index = 0;
            }

            picker.SelectedIndex = index > 0 ? index : 0;
        }

        _loading = wasLoading;
    }

    private static string LeadLabel(int minutes) =>
        minutes <= 0 ? Localizer.Get("AtTime") : Localizer.MinutesPhrase(minutes);

    /// <summary>
    /// Display name of the chosen adhan (or the bundled one): Arabized in the
    /// Arabic UI — the catalog API only serves Latin names, so the stored
    /// id is looked up in the Core translation table.
    /// </summary>
    private static string CurrentAdhanName()
    {
        if (Settings.CustomAdhanFile.Length == 0 || Settings.CustomAdhanName.Length == 0)
            return Localizer.Get("AdhanBundled");

        if (Localizer.IsArabic)
        {
            var id = Path.GetFileNameWithoutExtension(Settings.CustomAdhanFile);
            if (AdhanNamesAr.TryGet(id, out var name, out var muezzin))
                return muezzin.Length > 0 ? muezzin : name;
        }

        return Settings.CustomAdhanName;
    }

    /// <summary>
    /// Display name of one sound file for a picker row: the shared table
    /// lookup (Fajr table → Arabic table → saved catalog), or the file name
    /// itself when nothing knows it — a row must always say something the
    /// user can read.
    /// </summary>
    private static string AdhanDisplayName(string file) =>
        file.Length == 0
            ? Localizer.Get("AdhanBundled")
            : AdhanCatalogService.DisplayName(file) is { Length: > 0 } name
                ? name
                : Path.GetFileNameWithoutExtension(file);

    private static string FormatSigned(int value) => $"{value:+0;-0;0}";

    // --- Change handlers ----------------------------------------------------

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (_loading)
            return;

        Settings.Language = LanguagePicker.SelectedIndex switch
        {
            1 => "ar",
            2 => "en",
            _ => "auto"
        };
        Localizer.ApplyLanguage(Settings.Language); // App rebuilds the shell
        Reschedule();
    }

    private void OnProfileNameChanged(object? sender, TextChangedEventArgs e)
    {
        if (_loading)
            return;

        Settings.UserName = e.NewTextValue ?? string.Empty;
    }

    private void OnProfileGenderChanged(object? sender, EventArgs e)
    {
        if (_loading || ProfileGenderPicker.SelectedIndex < 0)
            return;

        Settings.Gender = ProfileGenderPicker.SelectedIndex switch
        {
            1 => "male",
            2 => "female",
            _ => string.Empty
        };

        RefreshGenderedTexts(); // the hints flip to the chosen form at once
    }

    private void OnMethodChanged(object? sender, EventArgs e)
    {
        if (_loading || MethodPicker.SelectedIndex < 0)
            return;

        Settings.MethodId = CalculationMethods.All[MethodPicker.SelectedIndex].Id;
        Settings.MethodChosen = true; // explicit choice: never auto-overridden
        Reschedule(); // prayer times shifted
    }

    private void OnAsrChanged(object? sender, EventArgs e)
    {
        if (_loading)
            return;

        Settings.HanafiAsr = AsrPicker.SelectedIndex == 1;
        Reschedule();
    }

    private void OnHijriMinusClicked(object? sender, EventArgs e) => StepHijri(-1);

    private void OnHijriPlusClicked(object? sender, EventArgs e) => StepHijri(+1);

    private void StepHijri(int delta)
    {
        int value = Math.Clamp(Settings.HijriAdjustment + delta, -2, 2);
        Settings.HijriAdjustment = value;
        HijriValueLabel.Text = FormatSigned(value);
        UpdateHijriButtons(value);
    }

    private void UpdateHijriButtons(int value)
    {
        HijriMinusButton.IsEnabled = value > -2;
        HijriPlusButton.IsEnabled = value < 2;
    }

    private void OnOffsetChanged(object? sender, TextChangedEventArgs e)
    {
        if (_loading || sender is not Entry entry || !_offsetEntries.TryGetValue(entry, out var prayer))
            return;

        if (!int.TryParse(e.NewTextValue, out var minutes))
            return; // incomplete or invalid input: keep the last valid value

        Settings.SetOffset(prayer, minutes);
        Reschedule();
    }

    private async void OnPickCityClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("citypicker");

    private async void OnAdhanCatalogClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("adhancatalog");

    private async void OnGpsToggled(object? sender, ToggledEventArgs e)
    {
        if (_loading)
            return;

        if (!e.Value)
        {
            Settings.UseGps = false; // back to the manually chosen city
        }
        else
        {
            GpsStatusLabel.IsVisible = false;
            var result = await GpsService.AcquireAsync();
            if (result == GpsService.Result.Success)
            {
                RefreshCityLabel();
            }
            else
            {
                _loading = true;
                GpsSwitch.IsToggled = false;
                _loading = false;
                GpsStatusLabel.Text = Localizer.Get(
                    result == GpsService.Result.Denied ? "LocationDenied" : "LocationFailed");
                GpsStatusLabel.IsVisible = true;
            }
        }

        Reschedule();
    }

    private void OnNotificationsToggled(object? sender, ToggledEventArgs e)
    {
        if (_loading)
            return;

        Settings.NotificationsEnabled = e.Value;
        Reschedule();
    }

    private void OnLeadChanged(object? sender, EventArgs e)
    {
        if (_loading || LeadPicker.SelectedIndex < 0 || LeadPicker.SelectedIndex >= _leadValues.Length)
            return;

        Settings.ReminderLeadMinutes = _leadValues[LeadPicker.SelectedIndex];
        Reschedule();
    }

    private void OnSoundToggled(object? sender, ToggledEventArgs e)
    {
        if (_loading)
            return;

        Settings.SoundEnabled = e.Value;
        Reschedule();
    }

    private void OnVibrateToggled(object? sender, ToggledEventArgs e)
    {
        if (_loading)
            return;

        Settings.VibrationEnabled = e.Value;
        Reschedule();
    }

    private void OnAdhanToggled(object? sender, ToggledEventArgs e)
    {
        if (_loading)
            return;

        Settings.AdhanEnabled = e.Value;
        Reschedule();   // Windows bakes the toast audio in at schedule time.
    }

    /// <summary>
    /// A slot picked a sound of its own — or gave it back to the default.
    /// Publish first, unpublish the old copy only once the new one stands:
    /// the other order would leave a refused publish with nothing to fall
    /// back on. Turning the adhan on is the catalogue's rule too — choosing
    /// a sound means wanting to hear it.
    /// </summary>
    private void OnPrayerAdhanChanged(object? sender, EventArgs e)
    {
        if (_loading || sender is not Picker picker || !_adhanPickers.TryGetValue(picker, out var slot))
            return;

        if (picker.SelectedIndex < 1 || picker.SelectedIndex >= _adhanFiles.Count)
        {
            // Back to Default: this slot sounds whatever the adhan above
            // does. Its own published copy has no reader left — each slot
            // publishes separately, so nothing another slot holds shares
            // this URI and the shared Notifications folder keeps no litter.
            var dropped = Settings.GetAdhanUri(slot);
            if (dropped.Length > 0)
                AdhanSound.Unpublish(dropped);

            Settings.SetAdhanFile(slot, string.Empty);
            Settings.SetAdhanUri(slot, string.Empty);
            Settings.SetAdhanName(slot, string.Empty);
            Reschedule(); // Windows bakes the toast audio in at schedule time.
            return;
        }

        var file = _adhanFiles[picker.SelectedIndex];

        // Windows publishes nothing (it reads straight from AppData); only a
        // genuine Android failure lands here, and it must not lose the sound
        // already chosen — put the row back to what is still stored, with the
        // guard up so the rollback cannot re-enter this handler.
        var uri = AdhanSound.Publish(Path.Combine(FileSystem.AppDataDirectory, "adhans", file));
        if (uri is null)
        {
            _loading = true;
            picker.SelectedIndex = Math.Max(0, _adhanFiles.IndexOf(Settings.GetAdhanFile(slot)));
            _loading = false;
            return;
        }

        // The old publication has no reader left now that this one stands.
        var previous = Settings.GetAdhanUri(slot);
        if (previous.Length > 0 && previous != uri)
            AdhanSound.Unpublish(previous);

        Settings.SetAdhanName(slot, AdhanDisplayName(file));
        Settings.SetAdhanFile(slot, file);
        Settings.SetAdhanUri(slot, uri);
        Settings.AdhanEnabled = true;
        Reschedule();
    }

    private void OnPerPrayerToggled(object? sender, ToggledEventArgs e)
    {
        if (_loading || sender is not Switch sw || !_notifySwitches.TryGetValue(sw, out var prayer))
            return;

        Settings.SetNotify(prayer, e.Value);
        Reschedule();
    }

    private async void OnTestNotificationClicked(object? sender, EventArgs e)
    {
        try
        {
            // Ask for POST_NOTIFICATIONS on first use, then post through the
            // exact same channel/template as a real prayer alert.
            await _notifications.EnsurePermissionAsync();
            _notifications.ShowTest();
        }
        catch
        {
            // A missing permission or blocked channel must never crash settings.
        }
    }

    private async void OnSetupScreenClicked(object? sender, EventArgs e)
    {
        try
        {
            await Shell.Current.GoToAsync("setup");
        }
        catch
        {
            // Route problems must never crash settings.
        }
    }

    // --- Alert reliability (Android) ----------------------------------------

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // Returning from the catalogue may have brought new recordings, or
        // changed which adhan is the general one — both lines above must not
        // keep showing what was true when this page was built.
        CurrentAdhanLabel.Text = Localizer.Format("AdhanCurrent", CurrentAdhanName());
        FillAdhanPickers();

#if ANDROID
        // Show the fix buttons only when the system actually blocks reliable
        // alerts (exact alarms denied / battery optimizer active). Windows has
        // neither problem, so both buttons stay hidden there for good.
        try
        {
            ExactAlarmButton.IsVisible = AndroidNotificationImpl.NeedsExactAlarmPermission();
            BatteryButton.IsVisible = AndroidNotificationImpl.NeedsBatteryExemption();
            SetupScreenButton.IsVisible = true; // Android-only concept; hidden on Windows
        }
        catch
        {
            // Never let a diagnostics check break the settings page.
        }
#endif

#if WINDOWS
        // Toast audio on Windows only resolves package files. The catalog is
        // bundled now, so the chosen adhan really does sound — only a
        // selection the package does not carry falls back, and only then is a
        // note needed under the current-adhan line rather than letting the
        // choice look like it took effect. Every slot counts: the general
        // adhan and each prayer's own recording, Friday's included.
        // Refreshed on every appearance, so it also tracks a change made in
        // the catalogue.
        WindowsAdhanNoteLabel.IsVisible =
            (Settings.CustomAdhanFile.Length > 0 &&
             WindowsNotificationImpl.PackagedAdhan(Settings.CustomAdhanFile) is null) ||
            Settings.AdhanSlots.Any(slot =>
                Settings.GetAdhanFile(slot).Length > 0 &&
                WindowsNotificationImpl.PackagedAdhan(Settings.GetAdhanFile(slot)) is null);
#endif

        // GPS mode whose permission was revoked keeps silently using the old
        // fix — say so on this screen instead of letting it look healthy.
        try
        {
            if (Settings.UseGps && !await GpsService.HasPermissionAsync())
            {
                GpsStatusLabel.Text = Localizer.Get("LocationDenied");
                GpsStatusLabel.IsVisible = true;
            }
        }
        catch
        {
            // Permission APIs can differ per platform; never block the UI.
        }
    }

    private void OnExactAlarmClicked(object? sender, EventArgs e)
    {
#if ANDROID
        try
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(31))
                return;

            var intent = new Android.Content.Intent(Android.Provider.Settings.ActionRequestScheduleExactAlarm);
            if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is { } activity)
                activity.StartActivity(intent);
        }
        catch
        {
            // The settings screen may be unavailable on exotic OEM builds.
        }
#endif
    }

    private void OnBatteryClicked(object? sender, EventArgs e)
    {
#if ANDROID
        try
        {
            var uri = Android.Net.Uri.Parse(
                $"package:{Android.App.Application.Context.PackageName}");
            var intent = new Android.Content.Intent(
                Android.Provider.Settings.ActionRequestIgnoreBatteryOptimizations, uri);
            if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is { } activity)
                activity.StartActivity(intent);
        }
        catch
        {
            // The settings screen may be unavailable on exotic OEM builds.
        }
#endif
    }

    // --- Helpers ------------------------------------------------------------

    private void RefreshCityLabel()
    {
        var language = Localizer.IsArabic ? "ar" : "en";
        var name = _schedule.GetPlaceName(_schedule.ResolveLocation(), language);
        CurrentCityLabel.Text = Localizer.Format("CurrentCity",
            string.IsNullOrEmpty(name) ? "—" : name);

        // GPS mode: show how good the stored fix is, so "the times are off by
        // minutes" can be read off the screen instead of guessed at.
        var accuracy = Settings.GpsAccuracyMeters;
        if (Settings.UseGps && Settings.HasGpsFix && !double.IsNaN(accuracy) && accuracy > 0)
        {
            GpsStatusLabel.Text = Localizer.Format("GpsFixInfo", Math.Round(accuracy));
            GpsStatusLabel.IsVisible = true;
        }
        else if (!Settings.UseGps)
        {
            GpsStatusLabel.IsVisible = false;
        }
    }

    private void Reschedule()
    {
        try
        {
            var snapshot = _schedule.Snapshot();
            _notifications.RescheduleAll(_schedule.BuildNotifications(snapshot));
        }
        catch
        {
            // Never let notification bookkeeping crash the settings UI.
        }
    }

    // --- Windows keyboard shortcuts -----------------------------------------

    private Button? _capturingButton;
    private Action<string>? _captureAssign;
    private string? _captureOriginal;

    /// <summary>
    /// Writes both rows from Settings and re-arms the global hotkeys, so the
    /// screen always shows what is really stored — and Windows gets another
    /// chance to refuse a combination another program already owns.
    /// </summary>
    private void RefreshShortcuts()
    {
        ShortcutAdhanLabel.Text = Localizer.Get("ShortcutStopAdhan");
        ShortcutSoundLabel.Text = Localizer.Get("ShortcutStopSound");
        ShortcutAdhanButton.Text = Settings.ShortcutStopAdhan;
        ShortcutSoundButton.Text = Settings.ShortcutStopSound;

        // The buttons carry the new value themselves, so a refusal — not a
        // success — is the only thing worth a line of its own.
        if (_capturingButton is null)
            ShortcutStatusLabel.IsVisible = false;

        ArmShortcuts();
    }

    /// <summary>
    /// Hands both combos to the hotkey service and says so when Windows turns
    /// one down: a combination another program already owns cannot be
    /// registered, and a row that displays keys which never fire would be a
    /// lie the user has no way to see through.
    /// </summary>
    private void ArmShortcuts()
    {
#if WINDOWS
        WindowsHotKeys.Arm((adhanArmed, soundArmed) =>
        {
            if (adhanArmed && soundArmed)
            {
                ShortcutStatusLabel.IsVisible = false;
                return;
            }

            ShortcutStatusLabel.Text = Localizer.GetGendered(
                "ShortcutTaken", Settings.Gender);
            ShortcutStatusLabel.IsVisible = true;
        });
#endif
    }

    private void OnShortcutAdhanClicked(object? sender, EventArgs e) =>
        CaptureShortcut(ShortcutAdhanButton, value => Settings.ShortcutStopAdhan = value);

    private void OnShortcutSoundClicked(object? sender, EventArgs e) =>
        CaptureShortcut(ShortcutSoundButton, value => Settings.ShortcutStopSound = value);

    /// <summary>
    /// Arms capture for one row: the button takes over as the prompt, the
    /// next modified key press becomes the new shortcut, and Escape — or a
    /// second tap on the same row — backs out with nothing changed. Tapping
    /// the other row simply moves the capture across.
    /// </summary>
    private void CaptureShortcut(Button button, Action<string> assign)
    {
        if (ReferenceEquals(_capturingButton, button))
        {
            CancelCapture();
            return;
        }

        if (_capturingButton is not null)
            CancelCapture();

        _capturingButton = button;
        _captureAssign = assign;
        _captureOriginal = button.Text;
        button.Text = Localizer.GetGendered("ShortcutPress", Settings.Gender);
        ShortcutStatusLabel.IsVisible = false;

#if WINDOWS
        WindowsHotKeys.Capture(OnComboCaptured);
#else
        // Android never shows this card; the fallback keeps the state honest.
        OnComboCaptured(null);
#endif
    }

    private void OnComboCaptured(string? combo)
    {
        var button = _capturingButton;
        var assign = _captureAssign;
        var original = _captureOriginal;
        _capturingButton = null;
        _captureAssign = null;
        _captureOriginal = null;

        if (button is not null && original is not null)
            button.Text = original;

        if (string.IsNullOrEmpty(combo) || assign is null)
            return;                     // Escape cancelled it

        assign(combo);
        RefreshShortcuts();
    }

    private void CancelCapture()
    {
#if WINDOWS
        WindowsHotKeys.CancelCapture();
#endif
        OnComboCaptured(null);
    }

    /// <summary>
    /// Capture must never outlive the screen that started it: leaving the
    /// page drops the keyboard hook rather than leaving it watching.
    /// </summary>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_capturingButton is not null)
            CancelCapture();
    }
}
