#if ANDROID
using Android.App;
using Android.Content;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// The fallback delivery path of a prayer alert: fired by AlarmManager 10 s
/// after the prayer moment (see AndroidNotificationImpl.Schedule). The
/// primary path is a started service (PrayerNotificationService), which
/// skips the system's BroadcastQueue entirely — this receiver stays for
/// devices that refuse background service starts, where a delayed alert is
/// still better than none.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public class PrayerAlarmReceiver : BroadcastReceiver
{
    public const string ExtraId = "id";
    public const string ExtraTitle = "title";
    public const string ExtraBody = "body";
    public const string ExtraSound = "sound";
    public const string ExtraVibrate = "vibrate";
    public const string ExtraAdhan = "adhan";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
            return;

        // Posting lives in AndroidNotificationImpl so both delivery paths
        // notify through exactly the same code (channels, sound healing,
        // and the claim that prevents a duplicate).
        AndroidNotificationImpl.PostFromIntent(context, intent, "receiver");
    }
}
#endif
