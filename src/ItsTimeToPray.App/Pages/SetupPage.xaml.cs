using Microsoft.Maui.Controls;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;

namespace ItsTimeToPray.App.Pages;

public partial class SetupPage : ContentPage
{
    private readonly INotificationService _notifications = new NotificationService();

    public SetupPage() => InitializeComponent();

    protected override void OnAppearing()
    {
        base.OnAppearing();
        RefreshStatus();

        // Returning from a system settings screen does not re-navigate, so
        // the statuses are re-checked every second while the page is visible
        // (cheap local checks; the buttons show/hide themselves from them).
        if (!_refreshTimerOn)
        {
            _refreshTimerOn = true;
            Dispatcher.StartTimer(TimeSpan.FromSeconds(1), () =>
            {
                if (!_refreshTimerOn)
                    return false;

                RefreshStatus();
                return true;
            });
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _refreshTimerOn = false; // the running timer stops on its next tick
    }

    private bool _refreshTimerOn;

    /// <summary>One status line per step; the fix button shows only when needed.</summary>
    private void RefreshStatus()
    {
#if ANDROID
        var notificationsOk = AndroidNotificationImpl.AreNotificationsEnabled();
        var exactOk = !AndroidNotificationImpl.NeedsExactAlarmPermission();
        var batteryOk = !AndroidNotificationImpl.NeedsBatteryExemption();

        NotificationsStatus.Text = StatusLine("SetupStepNotifications", notificationsOk);
        ExactAlarmStatus.Text = StatusLine("SetupStepExactAlarm", exactOk);
        BatteryStatus.Text = StatusLine("SetupStepBattery", batteryOk);

        GrantNotificationsButton.IsVisible = !notificationsOk;
        ExactAlarmButton.IsVisible = !exactOk;
        BatteryButton.IsVisible = !batteryOk;

        AutostartGuideLabel.Text = AutostartGuide();
#else
        // Windows has none of these Android concepts: only the test and
        // finish buttons remain (the page itself is never auto-shown there).
        NotificationsStatus.IsVisible = false;
        GrantNotificationsButton.IsVisible = false;
        ExactAlarmStatus.IsVisible = false;
        ExactAlarmButton.IsVisible = false;
        BatteryStatus.IsVisible = false;
        BatteryButton.IsVisible = false;
        AutostartTitle.IsVisible = false;
        AutostartGuideLabel.IsVisible = false;
#endif
    }

    private static string StatusLine(string stepKey, bool ok) =>
        $"{Localizer.Get(stepKey)} — {(ok ? Localizer.Get("SetupStatusOk") : Localizer.Get("SetupStatusNeeded"))}";

#if ANDROID
    /// <summary>
    /// The auto-start guide for this device's maker. No permission API
    /// exists for OEM background killers — this is exactly the gap the
    /// battery-optimization exemption cannot cover.
    /// </summary>
    private static string AutostartGuide()
    {
        var maker = Android.OS.Build.Manufacturer?.ToLowerInvariant() ?? string.Empty;
        if (maker.Contains("realme") || maker.Contains("oppo"))
            return Localizer.Get("SetupAutostartRealme");
        if (maker.Contains("xiaomi") || maker.Contains("redmi") || maker.Contains("poco"))
            return Localizer.Get("SetupAutostartXiaomi");
        if (maker.Contains("samsung"))
            return Localizer.Get("SetupAutostartSamsung");
        if (maker.Contains("huawei") || maker.Contains("honor"))
            return Localizer.Get("SetupAutostartHuawei");
        return Localizer.Get("SetupAutostartGeneric");
    }
#endif

    private async void OnGrantNotificationsClicked(object? sender, EventArgs e)
    {
        try
        {
            await _notifications.EnsurePermissionAsync();
        }
        catch
        {
            // Permission APIs differ per platform; the status refresh shows reality.
        }

        RefreshStatus();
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

    private void OnOpenAppSettingsClicked(object? sender, EventArgs e)
    {
#if ANDROID
        try
        {
            var uri = Android.Net.Uri.Parse(
                $"package:{Android.App.Application.Context.PackageName}");
            var intent = new Android.Content.Intent(
                Android.Provider.Settings.ActionApplicationDetailsSettings, uri);
            if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is { } activity)
                activity.StartActivity(intent);
        }
        catch
        {
            // The settings screen may be unavailable on exotic OEM builds.
        }
#endif
    }

    private async void OnTestClicked(object? sender, EventArgs e)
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
            // A missing permission or blocked channel must never crash the page.
        }
    }

    private async void OnFinishClicked(object? sender, EventArgs e) => await CloseAsync();

    private async void OnSkipClicked(object? sender, EventArgs e) => await CloseAsync();

    /// <summary>Marks the setup as done (finish and skip are equal here) and returns home.</summary>
    private static async Task CloseAsync()
    {
        Settings.SetupDone = true;
        DeliveryLog.Write("setup finished");

        try
        {
            await Shell.Current.GoToAsync("..");
        }
        catch
        {
            // Closing is best-effort; the flag is already written.
        }
    }
}
