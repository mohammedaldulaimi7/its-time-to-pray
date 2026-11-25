#if ANDROID
using Android.App;
using Android.Content;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// The primary delivery path of a prayer alert: AlarmManager starts this
/// service directly at the prayer moment. A service start is dispatched by
/// ActiveServices and never enters the system's BroadcastQueue — the queue
/// in which broadcasts from chatty apps (Instagram's KeepWarmReceiver on the
/// test device: ~1 s each, 1100+ queued) delayed the Maghrib alert of
/// 2026-11-20 from 17:00:30 to 17:23:29. The alarm's temporary app
/// allowlist (see the idle-options of every exact alarm in dumpsys) covers
/// this start while the app is in the background or the device is dozing.
/// Posts the notification through the shared code path and stops itself;
/// PrayerAlarmReceiver remains as the fallback for devices that refuse
/// background service starts.
/// </summary>
[Service(Enabled = true, Exported = false)]
public class PrayerNotificationService : Service
{
    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            if (intent is not null)
                AndroidNotificationImpl.PostFromIntent(this, intent, "service");
        }
        catch (Exception ex)
        {
            // An exception escaping OnStartCommand would crash the app at the
            // prayer moment — logged instead; the broadcast fallback 10 s
            // later (or the next catch-up) still gets its chance.
            Android.Util.Log.Warn("ItspPrayer", $"service post failed: {ex.Message}");
            DeliveryLog.Write($"service post failed: {ex.Message}");
        }
        finally
        {
            StopSelf(startId);
        }

        return StartCommandResult.NotSticky;
    }

    public override Android.OS.IBinder? OnBind(Intent? intent) => null;
}
#endif
