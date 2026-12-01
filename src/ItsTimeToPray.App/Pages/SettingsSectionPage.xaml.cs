using Microsoft.Maui.Controls;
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
        // Unknown/empty key keeps everything visible (safe fallback); the
        // menu always sends one of the five known keys.
        LanguageCard.IsVisible = key is "" or "general";
        ProfileCard.IsVisible = key is "" or "general";
        HijriCard.IsVisible = key is "" or "general";
        CalculationCard.IsVisible = key is "" or "times";
        OffsetsCard.IsVisible = key is "" or "times";
        CityCard.IsVisible = key is "" or "city";
        NotifCard.IsVisible = key is "" or "alerts";
        AdhanCard.IsVisible = key is "" or "adhan";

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
            "times" => Localizer.Get("MenuTimes"),
            "city" => Localizer.Get("City"),
            "alerts" => Localizer.Get("MenuAlerts"),
            "adhan" => Localizer.Get("AdhanSection"),
            _ => Localizer.Get("Settings")
        };
    }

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
        CurrentFajrAdhanLabel.Text = Localizer.Format("AdhanFajrCurrent", CurrentFajrAdhanName());
        CurrentFajrAdhanLabel.IsVisible = Settings.FajrAdhanFile.Length > 0;
        foreach (var (sw, prayer) in _notifySwitches)
            sw.IsToggled = Settings.GetNotify(prayer);

        // Reminder lead time (0 = at prayer time)
        var lead = Settings.ReminderLeadMinutes;
        _leadValues = LeadChoices.Contains(lead) ? LeadChoices : [.. LeadChoices, lead];
        foreach (var value in _leadValues)
            LeadPicker.Items.Add(LeadLabel(value));
        LeadPicker.SelectedIndex = Math.Max(0, Array.IndexOf(_leadValues, lead));

        _loading = false;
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
    /// Display name of the Fajr adhan (or the note that none is chosen —
    /// the general adhan then plays at dawn as it did before 1.0.0.30).
    /// Arabized exactly like <see cref="CurrentAdhanName"/>, from the
    /// fixed Fajr table instead of the API id table.
    /// </summary>
    private static string CurrentFajrAdhanName()
    {
        if (Settings.FajrAdhanFile.Length == 0 || Settings.FajrAdhanName.Length == 0)
            return Localizer.Get("AdhanBundled");

        if (Localizer.IsArabic)
        {
            var id = Path.GetFileNameWithoutExtension(Settings.FajrAdhanFile);
            if (FajrAdhanCatalog.TryGet(id, out var fajr) && fajr.NameAr.Length > 0)
                return fajr.NameAr;
        }

        return Settings.FajrAdhanName;
    }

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

    protected override void OnAppearing()
    {
        base.OnAppearing();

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
        // selection the package does not carry falls back to the bundled one,
        // and only then is a note needed under the current-adhan line rather
        // than letting the choice look like it took effect. Refreshed on every
        // appearance, so it also tracks a change made in the catalogue.
        WindowsAdhanNoteLabel.IsVisible =
            (Settings.CustomAdhanFile.Length > 0 &&
             WindowsNotificationImpl.PackagedAdhan(Settings.CustomAdhanFile) is null) ||
            (Settings.FajrAdhanFile.Length > 0 &&
             WindowsNotificationImpl.PackagedAdhan(Settings.FajrAdhanFile) is null);
#endif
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
}
