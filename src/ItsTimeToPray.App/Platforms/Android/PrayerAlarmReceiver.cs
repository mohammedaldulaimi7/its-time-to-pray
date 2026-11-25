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

    /// <summary>
    /// The prayer moment as unix milliseconds. Without it a delivery cannot
    /// be judged at all — the 2026-11-21 incident rang prayers whose time was
    /// still days away, because the receiver only ever saw id + text.
    /// </summary>
    public const string ExtraFireAt = "fireAt";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
            return;

        // Posting lives in AndroidNotificationImpl so both delivery paths
        // notify through exactly the same code (channels, sound healing,
        // and the claim that prevents a duplicate). An exception escaping
        // here would crash the app *at the prayer moment* — logged instead:
        // the primary path or the next catch-up still gets its chance.
        try
        {
            AndroidNotificationImpl.PostFromIntent(context, intent, "receiver");
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("ItspPrayer", $"receiver post failed: {ex.Message}");
            DeliveryLog.Write($"receiver post failed: {ex.Message}");
        }
    }
}
#endif
