#if ANDROID
using Android.App;
using Android.Content;
using ItsTimeToPray.App.Resources.Languages;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Re-schedules the prayer alarms after a device reboot (alarms do not survive
/// a reboot). Also fired after app updates on some devices.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
[IntentFilter(new[] { Intent.ActionBootCompleted, "android.intent.action.QUICKBOOT_POWERON" })]
public class BootCompletedReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
            return;

        try
        {
            // Notification text must be in the user's chosen language even in a
            // cold-started receiver process.
            Localizer.ApplyLanguage(Settings.Language);

            var schedule = new PrayerScheduleService();
            var snapshot = schedule.Snapshot();
            new NotificationService().RescheduleAll(schedule.BuildNotifications(snapshot));
        }
        catch (Exception ex)
        {
            // Rescheduling is best-effort; opening the app retries it anyway.
            DeliveryLog.Write($"boot reschedule failed: {ex.Message}");
        }
    }
}
#endif
