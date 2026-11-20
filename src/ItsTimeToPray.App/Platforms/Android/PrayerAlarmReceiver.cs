#if ANDROID
using Android.App;
using Android.Content;
using AndroidX.Core.App;
using ItsTimeToPray.App.Resources.Languages;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Fired by AlarmManager at a scheduled prayer moment; posts the notification.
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

        var id = intent.GetIntExtra(ExtraId, 0);
        var title = intent.GetStringExtra(ExtraTitle) ?? Localizer.Get("AppTitle");
        var body = intent.GetStringExtra(ExtraBody) ?? string.Empty;
        var sound = intent.GetBooleanExtra(ExtraSound, true);
        var vibrate = intent.GetBooleanExtra(ExtraVibrate, true);
        var adhan = intent.GetBooleanExtra(ExtraAdhan, false);

        Android.Util.Log.Info("ItspPrayer",
            $"fired id={id} adhan={adhan} at={DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        var defaults = (NotificationDefaults)0;
        if (sound)
            defaults |= NotificationDefaults.Sound;
        if (vibrate)
            defaults |= NotificationDefaults.Vibrate;

        // Statement style instead of a fluent chain: the AndroidX binding
        // leaves the builder methods' return values unannotated (nullable).
        // The adhan channel plays the selected adhan; everything else uses
        // the main channel's default beep. The id encodes the settings
        // above, and the channel must exist before posting — a settings
        // change after this alarm was set may have created a different one,
        // so make sure this exact channel is there. Its sound must exist
        // too: the published copy lives in the shared Notifications folder
        // and can be removed while this alarm waits, and a channel keeps a
        // dead URI frozen in — re-publish first (bundled adhan as the
        // fallback) so a prayer alert is never silent.
        AndroidNotificationImpl.EnsureAdhanSound();
        AndroidNotificationImpl.EnsureChannel(context, sound, vibrate, adhan);
        var channelId = AndroidNotificationImpl.ChannelIdFor(sound, vibrate, adhan);
        var builder = new NotificationCompat.Builder(context, channelId);
        builder.SetSmallIcon(Resource.Drawable.notification_icon);
        builder.SetContentTitle(title);
        builder.SetContentText(body);
        builder.SetAutoCancel(true);
        builder.SetDefaults((int)defaults);

        try
        {
            NotificationManagerCompat.From(context)!.Notify(id, builder.Build());
        }
        catch (Java.Lang.SecurityException)
        {
            // POST_NOTIFICATIONS not granted — nothing we can do from a receiver.
        }
    }
}
#endif
