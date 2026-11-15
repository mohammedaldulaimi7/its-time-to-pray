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

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
            return;

        var id = intent.GetIntExtra(ExtraId, 0);
        var title = intent.GetStringExtra(ExtraTitle) ?? Localizer.Get("AppTitle");
        var body = intent.GetStringExtra(ExtraBody) ?? string.Empty;
        var sound = intent.GetBooleanExtra(ExtraSound, true);
        var vibrate = intent.GetBooleanExtra(ExtraVibrate, true);

        var defaults = (NotificationDefaults)0;
        if (sound)
            defaults |= NotificationDefaults.Sound;
        if (vibrate)
            defaults |= NotificationDefaults.Vibrate;

        // Statement style instead of a fluent chain: the AndroidX binding
        // leaves the builder methods' return values unannotated (nullable).
        var builder = new NotificationCompat.Builder(context, AndroidNotificationImpl.ChannelId);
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
