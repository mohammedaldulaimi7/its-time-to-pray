#if ANDROID
using Android.App;
using Android.Content;
using ItsTimeToPray.App.Resources.Languages;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Re-schedules the prayer alarms whenever the device clock or time zone
/// changes (a manually set clock, an NITZ network update, travelling). Every
/// alarm is stored as an absolute RTC trigger, so a clock jump silently
/// shifts every pending prayer — the 2026-11-21 incident had the device read
/// 2026-12-01 for a moment and every alert of the next two days fired at
/// once. Re-arming from freshly calculated times puts the set back in step;
/// the guard in PostFromIntent rejects anything the jump made stale.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
[IntentFilter(new[] { Intent.ActionTimeChanged, Intent.ActionTimezoneChanged })]
public class TimeChangeReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
            return;

        try
        {
            // Notification text must be in the user's chosen language even in
            // a cold-started receiver process (same as BootCompletedReceiver).
            Localizer.ApplyLanguage(Settings.Language);

            var schedule = new PrayerScheduleService();
            var snapshot = schedule.Snapshot();
            new NotificationService().RescheduleAll(schedule.BuildNotifications(snapshot));
            DeliveryLog.Write("rescheduled after time/timezone change");
        }
        catch (Exception ex)
        {
            // Rescheduling is best-effort; opening the app retries it anyway.
            DeliveryLog.Write($"time-change reschedule failed: {ex.Message}");
        }
    }
}
#endif
