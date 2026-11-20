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
    // Channel ids used by app versions up to 1.0.0.4, created before the settings
    // were encoded in the id. Android freezes a channel's sound and vibration at
    // its first creation (later changes are silently ignored, and a deleted
    // channel recreated with the same id comes back with its old settings), so
    // these ids are never reused — they are only deleted, as housekeeping.
    private const string LegacyChannelId = "prayer_times";
    private const string LegacyAdhanChannelId = "prayer_adhan";

    private const string ScheduledIdsKey = "android_scheduled_notification_ids";

    /// <summary>Logcat tag: schedule/fire diagnostics for the adhan timing check.</summary>
    private const string LogTag = "ItspPrayer";

    /// <summary>
    /// True when Android 12+ has not granted the exact-alarm permission yet
    /// (without it alarms degrade to inexact ones and can fire minutes late).
    /// </summary>
    public static bool NeedsExactAlarmPermission()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31))
            return false;

        var context = Platform.AppContext;
        return context.GetSystemService(Context.AlarmService) is AlarmManager alarmManager
               && !alarmManager.CanScheduleExactAlarms();
    }

    /// <summary>
    /// True when the battery optimizer may still freeze this app's alarms
    /// (common on Chinese OEM launchers: Realme, Xiaomi, ...).
    /// </summary>
    public static bool NeedsBatteryExemption()
    {
        var context = Platform.AppContext;
        if (context.GetSystemService(Context.PowerService) is not PowerManager powerManager)
            return false;

        try
        {
            return !powerManager.IsIgnoringBatteryOptimizations(context.PackageName);
        }
        catch (Java.Lang.SecurityException)
        {
            return false; // permission missing: treated as "no action needed" here
        }
    }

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

    /// <summary>
    /// The channel a notification with these settings must use. The settings are
    /// encoded in the id itself: because Android ignores changes to a channel's
    /// sound and vibration after its first creation, every distinct combination
    /// gets its own id and is created — with the right settings — the first time
    /// that combination is needed.
    /// </summary>
    public static string ChannelIdFor(bool sound, bool vibrate, bool adhan)
    {
        if (!adhan)
            return $"prayer_{(sound ? "beep" : "silent")}_{(vibrate ? "vib" : "novib")}";

        // A downloaded adhan changes the channel's sound — and Android freezes
        // a channel's sound at first creation — so the selection is part of
        // the id: a new adhan gets a new channel with the right sound.
        var custom = Settings.CustomAdhanFile;
        var uri = Settings.CustomAdhanUri;
        if (custom.Length == 0 || uri.Length == 0)
            return $"prayer_adhan_{(vibrate ? "vib" : "novib")}"; // bundled

        // ... and so does the published URI itself. The copy lives in the
        // shared Notifications folder, where cleaners remove it, and every
        // re-publish produces a *new* URI: folding that URI's identity into
        // the id gives the fresh copy a fresh channel instead of inheriting
        // the dead URI frozen into the old one.
        return $"prayer_adhan_{Path.GetFileNameWithoutExtension(custom)}_{SoundToken(uri)}_{(vibrate ? "vib" : "novib")}";
    }

    /// <summary>
    /// The part of a published URI that changes when the sound is
    /// re-published — the MediaStore row id on Android 10+ (1000203662 …),
    /// the file name before that — reduced to letters and digits so it is a
    /// legal channel-id fragment.
    /// </summary>
    private static string SoundToken(string uri)
    {
        var last = uri.Substring(uri.LastIndexOf('/') + 1);
        var kept = last.Where(char.IsLetterOrDigit).ToArray();
        return kept.Length > 0 ? new string(kept) : "0";
    }

    /// <summary>
    /// Makes sure the selected adhan still has a sound the system can read.
    /// The published copy lives in the shared Notifications folder, where it
    /// can disappear behind our back — and because Android freezes a channel's
    /// sound at first creation, a dead URI leaves that channel permanently
    /// silent with no error reported anywhere. Re-publishes from the app's own
    /// copy in AppDataDirectory/adhans/; if that copy is gone too, falls back
    /// to the bundled adhan rather than staying silent. Cheap when healthy
    /// (one stream open), so it is safe to call before every schedule, test
    /// and alarm.
    /// </summary>
    public static void EnsureAdhanSound()
    {
        var file = Settings.CustomAdhanFile;
        if (file.Length == 0)
            return; // bundled adhan: android.resource:// lives in the APK

        var uri = Settings.CustomAdhanUri;
        if (uri.Length > 0 && AdhanSound.IsAlive(uri))
            return; // still readable — nothing to do

        if (uri.Length > 0)
            AdhanSound.Unpublish(uri); // best effort: drop the dead row first

        var source = Path.Combine(FileSystem.AppDataDirectory, "adhans", file);
        var fresh = File.Exists(source) ? AdhanSound.Publish(source) : null;
        if (fresh is { Length: > 0 })
        {
            Settings.CustomAdhanUri = fresh;
            Android.Util.Log.Info(LogTag, $"adhan sound re-published file={file} uri={fresh}");
            return;
        }

        // No usable copy: the bundled adhan always plays — better than silence.
        // CustomAdhanFile stays so the user's choice is not thrown away; the
        // channel id then resolves to the bundled one and this is retried on
        // the next schedule.
        Settings.CustomAdhanUri = string.Empty;
        Android.Util.Log.Warn(LogTag, $"adhan sound unreadable, bundled fallback file={file}");
    }

    public static void Schedule(IReadOnlyList<ScheduledNotification> notifications)
    {
        var context = Platform.AppContext;
        EnsureAdhanSound(); // a dead published adhan must be replaced before the channels are built
        EnsureCurrentChannels(context);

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
                // Strongest mechanism first: SetAlarmClock is a user-visible
                // alarm, so it survives Doze, app standby and OEM battery
                // killers (Realme/Xiaomi...) that delay plain alarms by minutes.
                var via = SetAlarm(context, alarmManager, triggerAt, pending, n.Id);
                Android.Util.Log.Info(LogTag,
                    $"scheduled id={n.Id} at={n.FireAt:yyyy-MM-dd HH:mm:ss} via={via}");
            }
            catch (Java.Lang.SecurityException ex)
            {
                // Should not happen (we declare USE_EXACT_ALARM); logged so a
                // missed adhan is never silent about its cause.
                Android.Util.Log.Warn(LogTag, $"schedule failed id={n.Id}: {ex.Message}");
                continue;
            }

            ids.Add(n.Id);
        }

        Preferences.Default.Set(ScheduledIdsKey, string.Join(",", ids));
    }

    /// <summary>
    /// Registers the alarm with the strongest mechanism the device allows and
    /// returns which one was used (for the log):
    ///   alarmClock    — SetAlarmClock: user-visible, exempt from Doze and from
    ///                   OEM battery killers; the most reliable option.
    ///   exactWhileIdle— SetExactAndAllowWhileIdle: exact, survives Doze, but
    ///                   can still be delayed by aggressive OEM managers.
    ///   inexact       — SetAndAllowWhileIdle: the last resort; may fire minutes
    ///                   late — only used when exact alarms are denied.
    /// </summary>
    private static string SetAlarm(
        Context context, AlarmManager alarmManager, long triggerAt, PendingIntent pending, int id)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(21))
        {
            try
            {
                // Tapping the "next alarm" chip in the status bar opens the app.
                var showIntent = context.PackageManager?
                    .GetLaunchIntentForPackage(context.PackageName!);
                var showPending = showIntent is null
                    ? null
                    : PendingIntent.GetActivity(
                        context, id, showIntent,
                        PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

                if (showPending is not null)
                {
                    alarmManager.SetAlarmClock(
                        new AlarmManager.AlarmClockInfo(triggerAt, showPending), pending);
                    return "alarmClock";
                }
            }
            catch (Java.Lang.SecurityException)
            {
                // Exact-alarm permission denied → try the exact-while-idle path.
            }
        }

        try
        {
            alarmManager.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAt, pending);
            return "exactWhileIdle";
        }
        catch (Java.Lang.SecurityException)
        {
            // Exact alarms denied by the user in system settings.
        }

        alarmManager.SetAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAt, pending);
        return "inexact";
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

        var sound = Settings.SoundEnabled;
        var vibrate = Settings.VibrationEnabled;
        // Same channel choice as a real prayer alert so the test is faithful.
        var adhan = sound && Settings.AdhanEnabled;
        EnsureAdhanSound(); // the test must not land on a dead published URI
        EnsureChannel(context, sound, vibrate, adhan);

        var defaults = (NotificationDefaults)0;
        if (sound)
            defaults |= NotificationDefaults.Sound;
        if (vibrate)
            defaults |= NotificationDefaults.Vibrate;

        // Statement style instead of a fluent chain: the Android binding
        // leaves the builder methods' return values unannotated (nullable).
        var builder = new NotificationCompat.Builder(context, ChannelIdFor(sound, vibrate, adhan));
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

    /// <summary>Creates the channels the current settings need and drops the rest.</summary>
    private static void EnsureCurrentChannels(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            return;

        var sound = Settings.SoundEnabled;
        var vibrate = Settings.VibrationEnabled;
        var adhan = sound && Settings.AdhanEnabled;

        EnsureChannel(context, sound, vibrate, adhan: false);
        if (adhan)
            EnsureChannel(context, sound, vibrate, adhan: true);

        // Remove the ids of abandoned settings and the legacy ids. The receiver
        // re-creates its own channel on demand before every post, so nothing
        // pending breaks; this only keeps the system settings free of duplicate
        // entries (same name, different frozen sound) and of the stale legacy
        // channels that would keep playing the default beep instead of the adhan.
        var keep = new HashSet<string> { ChannelIdFor(sound, vibrate, adhan: false) };
        if (adhan)
            keep.Add(ChannelIdFor(sound, vibrate, adhan: true));

        var manager = NotificationManagerCompat.From(context)!;
        foreach (var s in new[] { true, false })
        foreach (var v in new[] { true, false })
        foreach (var a in new[] { true, false })
        {
            var id = ChannelIdFor(s, v, a);
            if (!keep.Contains(id))
                manager.DeleteNotificationChannel(id);
        }

        manager.DeleteNotificationChannel(LegacyChannelId);
        manager.DeleteNotificationChannel(LegacyAdhanChannelId);

        // A previously selected custom adhan's channel is not covered by the
        // loop above (its id contains that adhan's file name): drop whatever
        // id we kept last time and remember the current set.
        var previous = Preferences.Default.Get("last_channel_ids", string.Empty);
        foreach (var id in previous.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!keep.Contains(id))
                manager.DeleteNotificationChannel(id);
        }
        Preferences.Default.Set("last_channel_ids", string.Join(",", keep));
    }

    /// <summary>
    /// Creates — or re-names — the single channel identified by the given
    /// settings. The id encodes the settings, so re-creating it with the same
    /// arguments is always a no-op sound-wise and safe to call at any time.
    /// </summary>
    public static void EnsureChannel(Context context, bool sound, bool vibrate, bool adhan)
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

        var channel = new NotificationChannel(
            ChannelIdFor(sound, vibrate, adhan),
            Localizer.Get(adhan ? "AdhanChannelName" : "NotificationChannelName"),
            NotificationImportance.Default)
        {
            Description = Localizer.Get("NotificationChannelDesc")
        };

        if (adhan)
        {
            // A downloaded adhan was published to a place the system can read
            // (see AdhanSound); its URI is frozen into this channel like any
            // other sound. Without one, the bundled full-length adhan, addressed
            // by resource *name*: numeric resource ids change on every app
            // update while the sound stored in a channel outlives updates, so
            // the string form stays valid after the app is upgraded.
            var custom = Settings.CustomAdhanUri;
            if (custom.Length > 0)
            {
                channel.SetSound(Android.Net.Uri.Parse(custom), attributes);
            }
            else
            {
                var resources = context.Resources!;
                var resType = resources.GetResourceTypeName(Resource.Raw.adhan);
                var resName = resources.GetResourceEntryName(Resource.Raw.adhan);
                var uri = Android.Net.Uri.Parse($"android.resource://{context.PackageName}/{resType}/{resName}");
                channel.SetSound(uri, attributes);
            }
        }
        else if (sound)
            channel.SetSound(RingtoneManager.GetDefaultUri(RingtoneType.Notification), attributes);
        else
            channel.SetSound(null, null);

        // Enabled without a pattern: the system then falls back to its default
        // vibration, the same behaviour Notification.DEFAULT_VIBRATE had.
        channel.EnableVibration(vibrate);
        manager.CreateNotificationChannel(channel);
    }
}
#endif
