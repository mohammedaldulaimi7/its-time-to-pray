#if ANDROID
using Android.App;
using Android.Content;
using Android.Media;
using Android.OS;
using Android.Provider;
using AndroidX.Core.App;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using ItsTimeToPray.App.Resources.Languages;
using PermissionStatus = Microsoft.Maui.ApplicationModel.PermissionStatus;

namespace ItsTimeToPray.App.Services;

/// <summary>AlarmManager-based scheduling of prayer notifications.</summary>
internal static class AndroidNotificationImpl
{
    public const string ChannelId = "prayer_times";
    public const string AdhanChannelId = "prayer_adhan";

    private const string ScheduledIdsKey = "android_scheduled_notification_ids";

    public static async Task<bool> EnsurePermissionAsync()
    {
        // POST_NOTIFICATIONS is a runtime permission starting with Android 13.
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            return true;

        var status = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
        if (status != PermissionStatus.Granted)
            status = await Permissions.RequestAsync<Permissions.PostNotifications>();
        return status == PermissionStatus.Granted;
    }

    public static void Schedule(IReadOnlyList<ScheduledNotification> notifications)
    {
        var context = Platform.AppContext;
        EnsureChannel(context);

        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarmManager)
            return;

        var ids = new List<int>(notifications.Count);

        foreach (var n in notifications)
        {
            var triggerAt = new DateTimeOffset(n.FireAt).ToUnixTimeMilliseconds();
            if (triggerAt <= Java.Lang.JavaSystem.CurrentTimeMillis())
                continue;

            var intent = new Intent(context, typeof(PrayerAlarmReceiver));
            intent.SetAction($"PRAYER_NOTIFICATION_{n.Id}");
            intent.PutExtra(PrayerAlarmReceiver.ExtraId, n.Id);
            intent.PutExtra(PrayerAlarmReceiver.ExtraTitle, n.Title);
            intent.PutExtra(PrayerAlarmReceiver.ExtraBody, n.Body);
            intent.PutExtra(PrayerAlarmReceiver.ExtraSound, n.Sound);
            intent.PutExtra(PrayerAlarmReceiver.ExtraVibrate, n.Vibrate);
            intent.PutExtra(PrayerAlarmReceiver.ExtraAdhan, n.Sound && n.IsPrayerMoment && Settings.AdhanEnabled);

            var pending = PendingIntent.GetBroadcast(
                context, n.Id, intent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;

            try
            {
                // Exact alarm so the adhan time is respected precisely.
                alarmManager.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAt, pending);
            }
            catch (Java.Lang.SecurityException)
            {
                // Exact-alarm permission not granted: fall back to an inexact alarm.
                alarmManager.SetAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAt, pending);
            }

            ids.Add(n.Id);
        }

        Preferences.Default.Set(ScheduledIdsKey, string.Join(",", ids));
    }

    public static void CancelAll()
    {
        var context = Platform.AppContext;
        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarmManager)
            return;

        var packed = Preferences.Default.Get(ScheduledIdsKey, string.Empty);
        if (packed.Length == 0)
            return;

        foreach (var part in packed.Split(','))
        {
            if (!int.TryParse(part, out var id))
                continue;

            var intent = new Intent(context, typeof(PrayerAlarmReceiver));
            intent.SetAction($"PRAYER_NOTIFICATION_{id}");
            var pending = PendingIntent.GetBroadcast(
                context, id, intent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;

            alarmManager.Cancel(pending);
            pending.Cancel();
        }

        Preferences.Default.Set(ScheduledIdsKey, string.Empty);
    }

    /// <summary>Posts a test notification right now through the real channel.</summary>
    public static void ShowTest()
    {
        var context = Platform.AppContext;
        EnsureChannel(context);

        var defaults = (NotificationDefaults)0;
        if (Settings.SoundEnabled)
            defaults |= NotificationDefaults.Sound;
        if (Settings.VibrationEnabled)
            defaults |= NotificationDefaults.Vibrate;

        // Same channel choice as a real prayer alert so the test is faithful.
        var adhan = Settings.SoundEnabled && Settings.AdhanEnabled;
        var channelId = adhan ? AdhanChannelId : ChannelId;
        var builder = new NotificationCompat.Builder(context, channelId);
        builder.SetSmallIcon(Resource.Drawable.notification_icon);
        builder.SetContentTitle(Localizer.Get("AppTitle"));
        builder.SetContentText(Localizer.Get("TestNotificationBody"));
        builder.SetAutoCancel(true);
        builder.SetDefaults((int)defaults);

        try
        {
            // Fixed id outside the scheduled range so a real alert is never overwritten.
            NotificationManagerCompat.From(context)!.Notify(999_999, builder.Build());
        }
        catch (Java.Lang.SecurityException)
        {
            // POST_NOTIFICATIONS not granted — the click handler requests it first.
        }
    }

    private static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            return;

        var manager = NotificationManagerCompat.From(context)!;

        // Statement style instead of a fluent chain: the Android binding
        // leaves the builder methods' return values unannotated (nullable).
        var attributeBuilder = new AudioAttributes.Builder();
        attributeBuilder.SetUsage(AudioUsageKind.Notification);
        attributeBuilder.SetContentType(AudioContentType.Sonification);
        var attributes = attributeBuilder.Build()!;

        // Main channel: system default beep, or silence when the sound toggle is off.
        var main = new NotificationChannel(
            ChannelId,
            Localizer.Get("NotificationChannelName"),
            NotificationImportance.Default)
        {
            Description = Localizer.Get("NotificationChannelDesc")
        };
        if (Settings.SoundEnabled)
            main.SetSound(RingtoneManager.GetDefaultUri(RingtoneType.Notification), attributes);
        else
            main.SetSound(null, null);
        manager.CreateNotificationChannel(main);

        // Second channel: the full adhan plays at prayer time while lead-time
        // reminders keep using the main channel. Channel sound updates apply
        // immediately as long as the user has not customized this channel.
        var adhan = new NotificationChannel(
            AdhanChannelId,
            Localizer.Get("AdhanChannelName"),
            NotificationImportance.Default)
        {
            Description = Localizer.Get("NotificationChannelDesc")
        };
        if (Settings.SoundEnabled && Settings.AdhanEnabled)
        {
            var uri = Android.Net.Uri.Parse($"android.resource://{context.PackageName}/{Resource.Raw.adhan}");
            adhan.SetSound(uri, attributes);
        }
        else if (Settings.SoundEnabled)
            adhan.SetSound(RingtoneManager.GetDefaultUri(RingtoneType.Notification), attributes);
        else
            adhan.SetSound(null, null);
        manager.CreateNotificationChannel(adhan);
    }
}
#endif
