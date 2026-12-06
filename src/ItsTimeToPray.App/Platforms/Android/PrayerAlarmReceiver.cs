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
    /// Which prayer this alert belongs to, as its enum name ("Fajr",
    /// "Dhuhr" …) — empty when the alert sounds no adhan. Every prayer may
    /// carry a recording of its own now, so the player resolves the sound
    /// from this instead of guessing: the dawn call says "الصلاة خير من
    /// النوم" and must not leak into the other prayers, and a recording
    /// chosen for one prayer must not ring another.
    /// </summary>
    public const string ExtraAdhanPrayer = "adhanPrayer";

    /// <summary>
    /// Legacy spelling of <see cref="ExtraAdhanPrayer"/>: the Fajr flag alone,
    /// written by builds before every prayer had a slot of its own. Still
    /// read in <c>PostFromIntent</c> so an alarm armed before an update keeps
    /// its dawn adhan until the next schedule rewrites it.
    /// </summary>
    public const string ExtraAdhanFajr = "adhanFajr";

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
