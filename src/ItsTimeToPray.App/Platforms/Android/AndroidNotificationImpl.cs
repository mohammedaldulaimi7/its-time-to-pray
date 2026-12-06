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
using ItsTimeToPray.Core.Models;
using ItsTimeToPray.Core.Notifications;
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

    /// <summary>
    /// The alerts already claimed, as "{id}:{unix milliseconds}" pairs joined
    /// by ';' (the single pair written by earlier versions reads fine). Both
    /// delivery paths (started service + broadcast fallback) cover the same
    /// prayer, and the claim per id is what keeps them from notifying twice.
    /// </summary>
    private const string LastPostedKey = "android_last_posted_alert";

    /// <summary>How long one id stays claimed — longer than any delivery delay.</summary>
    private const long ClaimWindowMs = 12L * 60 * 60 * 1000;

    /// <summary>How far after the prayer moment the broadcast fallback fires.</summary>
    private const long FallbackDelayMs = 10_000;

    // The timeliness window (early/late tolerances around the prayer moment)
    // lives in Core: DeliveryGuard — shared with the unit tests, so the ring /
    // reject policy cannot drift apart between the code and the tests.

    /// <summary>Logcat tag: schedule/fire diagnostics for the adhan timing check.</summary>
    private const string LogTag = "ItspPrayer";

    /// <summary>
    /// Logcat and the persistent delivery log (AppData/delivery.log) together:
    /// logcat evicts itself in minutes on the test device, so every event that
    /// matters after the fact has to land in the file too.
    /// </summary>
    private static void LogInfo(string message)
    {
        Android.Util.Log.Info(LogTag, message);
        DeliveryLog.Write(message);
    }

    private static void LogWarn(string message)
    {
        Android.Util.Log.Warn(LogTag, message);
        DeliveryLog.Write(message);
    }

    /// <summary>True when the system will actually show our notifications.</summary>
    public static bool AreNotificationsEnabled()
    {
        try
        {
            return NotificationManagerCompat.From(Platform.AppContext)!.AreNotificationsEnabled();
        }
        catch
        {
            return false;
        }
    }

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
    /// The channel a notification with these settings must use. The settings
    /// are encoded in the id itself: because Android ignores changes to a
    /// channel's sound and vibration after its first creation, every distinct
    /// combination gets its own id and is created — with the right settings —
    /// the first time that combination is needed.
    /// </summary>
    /// <param name="slot">
    /// The sound slot ringing ("Fajr" … "Isha", "Friday"), or null for the
    /// general slot (the test alert, and every prayer with no recording of
    /// its own — those all sound the same, so they are one channel). What an
    /// id has to freeze is the *sound*, not the prayer: two slots choosing
    /// the same recording correctly share a channel, and choosing a new one
    /// always yields a fresh channel.
    /// </param>
    public static string ChannelIdFor(bool sound, bool vibrate, bool adhan, string? slot = null)
    {
        if (!adhan)
            return $"prayer_{(sound ? "beep" : "silent")}_{(vibrate ? "vib" : "novib")}";

        // A downloaded adhan changes the channel's sound — and Android freezes
        // a channel's sound at first creation — so the selection is part of
        // the id: a new adhan gets a new channel with the right sound.
        var file = AdhanFileFor(slot);
        var uri = AdhanUriFor(slot);
        if (file.Length == 0 || uri.Length == 0)
            return $"prayer_adhan_{(vibrate ? "vib" : "novib")}"; // bundled

        // ... and so does the published URI itself. The copy lives in the
        // shared Notifications folder, where cleaners remove it, and every
        // re-publish produces a *new* URI: folding that URI's identity into
        // the id gives the fresh copy a fresh channel instead of inheriting
        // the dead URI frozen into the old one.
        return $"prayer_adhan_{Path.GetFileNameWithoutExtension(file)}_{SoundToken(uri)}_{(vibrate ? "vib" : "novib")}";
    }

    /// <summary>The file this notification sounds — its slot's own recording, else the general adhan (null slot = the general slot).</summary>
    private static string AdhanFileFor(string? slot) =>
        slot is { } s ? Settings.AdhanFileFor(s) : Settings.CustomAdhanFile;

    /// <summary>The URI that file was published under ("" = the bundled adhan).</summary>
    private static string AdhanUriFor(string? slot) =>
        slot is { } s ? Settings.AdhanUriFor(s) : Settings.CustomAdhanUri;

    /// <summary>
    /// What this channel is called in the system settings: the recording's
    /// own name when it has one, so two channels playing different muezzins
    /// are told apart there, and "الأذان" for the bundled one — which has no
    /// name of its own, and for an id no table knows (a hand-placed file)
    /// rather than showing a hash. Re-created on every pass, so a new choice
    /// renames the channel instead of leaving a stale label behind.
    /// </summary>
    private static string AdhanChannelNameFor(string? slot)
    {
        var name = AdhanCatalogService.DisplayName(AdhanFileFor(slot));
        return name.Length > 0 ? name : Localizer.Get("AdhanChannelName");
    }

    /// <summary>
    /// The sound slot an alert intent names, or null when it names none:
    /// the general slot. The value is a slot name rather than an enum
    /// member because the Friday prayer is not one of the five prayers —
    /// "Friday" travels as itself. Alarms armed before every prayer had a
    /// slot carry only the old Fajr flag, and those still read as Fajr so a
    /// dawn adhan is not lost across an update.
    /// </summary>
    private static string? SlotFromExtra(Android.Content.Intent intent)
    {
        var name = intent.GetStringExtra(PrayerAlarmReceiver.ExtraAdhanPrayer);
        if (name is null)
            return intent.GetBooleanExtra(PrayerAlarmReceiver.ExtraAdhanFajr, false)
                ? "Fajr"
                : null;

        if (name == Settings.FridaySlot)
            return name;

        return System.Enum.TryParse<Prayer>(name, out _) ? name : null;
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
    /// Makes sure every selected adhan still has a sound the system can read.
    /// The published copy lives in the shared Notifications folder, where it
    /// can disappear behind our back — and because Android freezes a channel's
    /// sound at first creation, a dead URI leaves that channel permanently
    /// silent with no error reported anywhere. Re-publishes from the app's own
    /// copy in AppDataDirectory/adhans/; if that copy is gone too, falls back
    /// to the bundled adhan rather than staying silent. Cheap when healthy
    /// (one stream open), so it is safe to call before every schedule, test
    /// and alarm.
    ///
    /// The general slot heals first: it is the sound every slot without a
    /// recording of its own falls back to, so a dead copy there would take
    /// most of the day with it. Each of the six slots then heals on its own
    /// — a recording chosen for Dhuhr must never be repaired under Fajr,
    /// nor Friday's under any of the five.
    /// </summary>
    public static void EnsureAdhanSound()
    {
        EnsureSlotSound(
            Settings.CustomAdhanFile,
            Settings.CustomAdhanUri,
            uri => Settings.CustomAdhanUri = uri,
            "adhan");

        foreach (var slot in Settings.AdhanSlots)
        {
            var file = Settings.GetAdhanFile(slot);
            if (file.Length == 0)
                continue; // nothing of its own: the general slot above covers it

            EnsureSlotSound(
                file,
                Settings.GetAdhanUri(slot),
                uri => Settings.SetAdhanUri(slot, uri),
                $"{slot} adhan");
        }
    }

    /// <summary>
    /// Makes sure the selected adhan of one slot still has a sound the
    /// system can read. The published copy lives in the shared Notifications
    /// folder, where it can disappear behind our back — and because Android
    /// freezes a channel's sound at first creation, a dead URI leaves that
    /// channel permanently silent with no error reported anywhere. Re-publishes
    /// from the app's own copy in AppDataDirectory/adhans/; if that copy is
    /// gone too, falls back to the bundled adhan rather than staying silent.
    /// Cheap when healthy (one stream open), so it is safe to call before
    /// every schedule, test and alarm.
    /// </summary>
    private static void EnsureSlotSound(string file, string uri, Action<string> setUri, string label)
    {
        if (file.Length == 0)
            return; // bundled adhan: android.resource:// lives in the APK

        if (uri.Length > 0 && AdhanSound.IsAlive(uri))
            return; // still readable — nothing to do

        if (uri.Length > 0)
            AdhanSound.Unpublish(uri); // best effort: drop the dead row first

        var source = Path.Combine(FileSystem.AppDataDirectory, "adhans", file);
        var fresh = File.Exists(source) ? AdhanSound.Publish(source) : null;
        if (fresh is { Length: > 0 })
        {
            setUri(fresh);
            Android.Util.Log.Info(LogTag, $"{label} sound re-published file={file} uri={fresh}");
            return;
        }

        // No usable copy: the bundled adhan always plays — better than silence.
        // The file name stays in its setting so the user's choice is not thrown
        // away; the channel id then resolves to the bundled one and this is
        // retried on the next schedule.
        setUri(string.Empty);
        Android.Util.Log.Warn(LogTag, $"{label} sound unreadable, bundled fallback file={file}");
    }

    /// <summary>
    /// Posts the prayer notification an alarm intent describes. Both delivery
    /// paths run this: the started service (fast — service starts are
    /// dispatched by ActiveServices and never wait in the system's
    /// BroadcastQueue) and the broadcast receiver (the fallback for devices
    /// that refuse background service starts). Whichever gets there first
    /// claims the alert id; the other logs a skip instead of notifying twice.
    /// </summary>
    public static void PostFromIntent(Context context, Intent intent, string via)
    {
        var id = intent.GetIntExtra(PrayerAlarmReceiver.ExtraId, 0);
        var title = intent.GetStringExtra(PrayerAlarmReceiver.ExtraTitle) ?? Localizer.Get("AppTitle");
        var body = intent.GetStringExtra(PrayerAlarmReceiver.ExtraBody) ?? string.Empty;
        var sound = intent.GetBooleanExtra(PrayerAlarmReceiver.ExtraSound, true);
        var vibrate = intent.GetBooleanExtra(PrayerAlarmReceiver.ExtraVibrate, true);
        var adhan = intent.GetBooleanExtra(PrayerAlarmReceiver.ExtraAdhan, false);
        var slot = SlotFromExtra(intent);

        LogInfo(
            $"fired id={id} adhan={adhan} slot={slot ?? "none"} " +
            $"via={via} at={DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        // Rings only inside its own window (DeliveryGuard in Core: shared
        // with the unit tests). A clock that jumps makes every pending alarm
        // fire in one burst, so the id alone cannot say whether this prayer
        // is now, already past, or still two days away — the fire time in the
        // payload can, and one rejected delivery is always better than an
        // adhan for a prayer that has not been called yet.
        var fireAtMs = intent.GetLongExtra(PrayerAlarmReceiver.ExtraFireAt, 0);
        if (fireAtMs == 0)
        {
            // Alarms armed before 1.0.0.21 carry no fire time: posted, but the
            // gap is visible in the log until the next schedule rewrites them.
            LogWarn($"no fire time id={id} via={via}, posting unguarded");
        }
        else if (!DeliveryGuard.IsTimely(Java.Lang.JavaSystem.CurrentTimeMillis(), fireAtMs))
        {
            var skew = Java.Lang.JavaSystem.CurrentTimeMillis() - fireAtMs;
            LogWarn($"skipped untimely id={id} via={via} skewMs={skew} fireAt={fireAtMs}");
            return;
        }

        if (IsClaimed(id))
        {
            LogInfo($"skipped duplicate id={id} via={via}");
            return;
        }

        // Without the permission the system drops Notify() silently. Checking
        // before the claim keeps an undelivered alert claimable: the other
        // path — or the catch-up of the next app open — can still deliver it
        // once the permission is granted.
        if (!NotificationManagerCompat.From(context)!.AreNotificationsEnabled())
        {
            LogWarn($"notifications disabled id={id} via={via}");
            return;
        }

        var defaults = (NotificationDefaults)0;
        if (sound)
            defaults |= NotificationDefaults.Sound;
        if (vibrate)
            defaults |= NotificationDefaults.Vibrate;

        // Statement style instead of a fluent chain: the AndroidX binding
        // leaves the builder methods' return values unannotated (nullable).
        // The adhan channel plays *this prayer's* selected adhan; everything
        // else uses the main channel's default beep. The id encodes the
        // settings above, and the channel must exist before posting — a
        // settings change after this alarm was set may have created a
        // different one, so make sure this exact channel is there. Its sound
        // must exist too: the published copy lives in the shared
        // Notifications folder and can be removed while this alarm waits, and
        // a channel keeps a dead URI frozen in — re-publish first (bundled
        // adhan as the fallback) so a prayer alert is never silent.
        EnsureAdhanSound(); // any slot may hold the recording ringing now
        EnsureChannel(context, sound, vibrate, adhan, slot);
        var builder = new NotificationCompat.Builder(context, ChannelIdFor(sound, vibrate, adhan, slot));
        builder.SetSmallIcon(Resource.Drawable.notification_icon);
        builder.SetContentTitle(title);
        builder.SetContentText(body);
        builder.SetAutoCancel(true);
        builder.SetDefaults((int)defaults);

        try
        {
            NotificationManagerCompat.From(context)!.Notify(id, builder.Build());
            // Claimed only after the post succeeded: a claim written first
            // would burn the alert when Notify throws, and the other path
            // would then skip it as a duplicate — a silently lost adhan (the
            // ordering fixed in 1.0.0.22 after the 2026-11-25 investigation).
            Claim(id);
            LogInfo($"posted id={id} via={via}");
        }
        catch (Java.Lang.SecurityException)
        {
            // POST_NOTIFICATIONS not granted — nothing we can do from here,
            // and no claim: delivery stays possible for the next attempt.
            LogWarn($"notify denied id={id} via={via}");
        }
        catch (Exception ex)
        {
            LogWarn($"notify failed id={id} via={via}: {ex.Message}");
        }
    }

    /// <summary>
    /// True once an alert id has been posted (a claim lasts 12 hours —
    /// longer than any plausible delay of the fallback path). Every id keeps
    /// its own claim: the single-slot form it replaced was defeated as soon as
    /// other ids interleaved, and the fallback batch of 2026-11-21 delivered
    /// ten different ids in a row — so each one looked "first" and the same
    /// prayer rang twice. Read-only twin of <see cref="Claim"/>: the catch-up
    /// path uses it to stay quiet when the adhan already went out.
    /// </summary>
    private static bool IsClaimed(int id)
    {
        var now = Java.Lang.JavaSystem.CurrentTimeMillis();

        foreach (var entry in PackedClaims())
        {
            var parts = entry.Split(':');
            if (parts.Length != 2
                || !int.TryParse(parts[0], out var seen)
                || !long.TryParse(parts[1], out var at)
                || now - at >= ClaimWindowMs)
                continue; // foreign or expired claim: ignored

            if (seen == id)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Records that an alert id has been posted — written only *after* a
    /// successful Notify (see PostFromIntent), so a failed post leaves the
    /// claim free for the other delivery path instead of silently burning
    /// the adhan.
    /// </summary>
    private static void Claim(int id)
    {
        var now = Java.Lang.JavaSystem.CurrentTimeMillis();
        var kept = new List<string>();

        foreach (var entry in PackedClaims())
        {
            var parts = entry.Split(':');
            if (parts.Length != 2
                || !int.TryParse(parts[0], out var seen)
                || !long.TryParse(parts[1], out var at)
                || now - at >= ClaimWindowMs)
                continue; // foreign or expired claim: read once, then dropped

            if (seen != id)
                kept.Add($"{seen}:{at}");
        }

        kept.Add($"{id}:{now}");
        Preferences.Default.Set(LastPostedKey, string.Join(";", kept));
    }

    /// <summary>The raw "{id}:{unix ms}" claim entries, ';' separated.</summary>
    private static string[] PackedClaims() =>
        Preferences.Default.Get(LastPostedKey, string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Copies a prayer's payload into an alarm intent.</summary>
    private static void FillPayload(Intent intent, ScheduledNotification n, long fireAtMs)
    {
        intent.PutExtra(PrayerAlarmReceiver.ExtraId, n.Id);
        intent.PutExtra(PrayerAlarmReceiver.ExtraTitle, n.Title);
        intent.PutExtra(PrayerAlarmReceiver.ExtraBody, n.Body);
        intent.PutExtra(PrayerAlarmReceiver.ExtraSound, n.Sound);
        intent.PutExtra(PrayerAlarmReceiver.ExtraVibrate, n.Vibrate);
        var adhan = n.Sound && n.IsPrayerMoment && Settings.AdhanEnabled;
        intent.PutExtra(PrayerAlarmReceiver.ExtraAdhan, adhan);
        // Which slot is ringing travels with the alert: each of the six
        // slots (the five prayers + Friday) may carry a recording of its
        // own, so the player has to know whose to sound — the dawn call says
        // "الصلاة خير من النوم" and must not leak into the other slots, nor
        // a recording chosen for Dhuhr ring at Asr, nor a weekday Dhuhr take
        // Friday's sound. Empty when no adhan sounds, which reads as the
        // general slot.
        intent.PutExtra(
            PrayerAlarmReceiver.ExtraAdhanPrayer,
            adhan ? Settings.SlotFor(n.Prayer, n.Friday) : string.Empty);
        intent.PutExtra(PrayerAlarmReceiver.ExtraFireAt, fireAtMs);
    }

    public static void Schedule(IReadOnlyList<ScheduledNotification> notifications)
    {
        var context = Platform.AppContext;

        // A broken preflight step (sound publish, channel housekeeping) must
        // never abort the arming: PostFromIntent re-creates its own channel
        // and re-publishes the sound before every post, so the alarms stay
        // safe without this. Before 1.0.0.22 an exception here was swallowed
        // by the caller *after* CancelAll had already run — every alarm gone,
        // no replacement (the lost Dhuhr of 2026-11-25).
        try
        {
            EnsureAdhanSound(); // a dead published adhan must be replaced before the channels are built
            EnsureCurrentChannels(context);
        }
        catch (Exception ex)
        {
            LogWarn($"schedule preflight failed: {ex.Message}");
        }

        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarmManager)
        {
            LogWarn("schedule failed: alarm service unavailable");
            return;
        }

        var ids = new List<int>(notifications.Count);
        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;

        foreach (var n in notifications)
        {
            var triggerAt = new DateTimeOffset(n.FireAt).ToUnixTimeMilliseconds();
            if (triggerAt <= Java.Lang.JavaSystem.CurrentTimeMillis())
                continue; // already past: PostCatchUp posts these, alarms are never armed in the past

            // Wanted from now on — recorded whether or not arming succeeds, so
            // a later reschedule does not treat a still-valid old alarm of
            // this id as stale.
            ids.Add(n.Id);

            // Primary — a started service at the prayer moment. A service
            // start is dispatched by ActiveServices: it never waits in the
            // system's BroadcastQueue, where broadcasts from chatty apps
            // (Instagram's KeepWarmReceiver on the test device: ~1 s each,
            // 1100+ queued) delayed the Maghrib alert of 2026-11-20 from
            // 17:00:30 to 17:23:29. The alarm carries the full payload.
            var serviceIntent = new Intent(context, typeof(PrayerNotificationService));
            serviceIntent.SetAction($"PRAYER_NOTIFICATION_{n.Id}");
            FillPayload(serviceIntent, n, triggerAt);
            var servicePending = PendingIntent.GetService(context, n.Id, serviceIntent, flags)!;

            // Fallback — the original broadcast path 10 s later: if a device
            // refuses background service starts the alert still arrives (late,
            // as before), and PostFromIntent's claim keeps the two paths from
            // posting the same prayer twice.
            var broadcastIntent = new Intent(context, typeof(PrayerAlarmReceiver));
            broadcastIntent.SetAction($"PRAYER_NOTIFICATION_{n.Id}");
            FillPayload(broadcastIntent, n, triggerAt);
            var broadcastPending = PendingIntent.GetBroadcast(context, n.Id, broadcastIntent, flags)!;

            try
            {
                // Strongest mechanism first: SetAlarmClock is a user-visible
                // alarm, so it survives Doze, app standby and OEM battery
                // killers (Realme/Xiaomi...) that delay plain alarms by minutes.
                var via = SetAlarm(context, alarmManager, triggerAt, servicePending, n.Id);
                LogInfo(
                    $"scheduled id={n.Id} at={n.FireAt:yyyy-MM-dd HH:mm:ss} via={via} path=service");
            }
            catch (Exception ex)
            {
                // Logged so a missed adhan is never silent about its cause;
                // one broken id must not stop the remaining alarms from
                // being armed (the fallback below is still tried too).
                LogWarn($"schedule failed id={n.Id}: {ex.Message}");
            }

            try
            {
                var via = SetExactFallback(alarmManager, triggerAt + FallbackDelayMs, broadcastPending);
                LogInfo(
                    $"scheduled id={n.Id} at={n.FireAt:yyyy-MM-dd HH:mm:ss} via={via} path=broadcastFallback");
            }
            catch (Exception ex)
            {
                LogWarn($"fallback schedule failed id={n.Id}: {ex.Message}");
            }
        }

        Preferences.Default.Set(ScheduledIdsKey, string.Join(",", ids));
        DeliveryLog.Write($"scheduled {ids.Count} prayer alert(s)");
    }

    /// <summary>
    /// The reschedule used everywhere the app (or a receiver) re-arms:
    /// 1. catch up on a prayer moment of the last two hours that was never
    ///    posted (alarm cancelled by an app open, service refused, queue jam)
    ///    — posted immediately, in-process;
    /// 2. arm the new set;
    /// 3. only then prune the ids the new set no longer wants.
    /// Pruning last is the atomicity fix: before 1.0.0.22 the old alarms were
    /// cancelled first, so an exception mid-schedule — or an app opened right
    /// after a prayer, whose passed time dropped it from the new set — left
    /// the alert with no alarm at all (the lost Dhuhr of 2026-11-25).
    /// </summary>
    public static void RescheduleAll(IReadOnlyList<ScheduledNotification> notifications)
    {
        var oldPacked = Preferences.Default.Get(ScheduledIdsKey, string.Empty);

        PostCatchUp(notifications);
        Schedule(notifications);

        var newPacked = Preferences.Default.Get(ScheduledIdsKey, string.Empty);
        CancelStale(oldPacked, newPacked);
    }

    /// <summary>
    /// Posts prayer moments of the last two hours that were never claimed:
    /// the user opening the app right after a missed alert is exactly when a
    /// late adhan is still wanted. The guard inside PostFromIntent re-checks
    /// the window (nothing older than DeliveryGuard.LateToleranceMs can slip
    /// through) and the claim keeps a catch-up from doubling an adhan that
    /// did go out.
    /// </summary>
    private static void PostCatchUp(IReadOnlyList<ScheduledNotification> notifications)
    {
        var nowMs = Java.Lang.JavaSystem.CurrentTimeMillis();

        foreach (var n in notifications)
        {
            if (!n.IsPrayerMoment)
                continue; // a late lead-time reminder is noise; a late adhan is not

            var fireAtMs = new DateTimeOffset(n.FireAt).ToUnixTimeMilliseconds();
            var pastMs = nowMs - fireAtMs;
            if (pastMs <= 0 || pastMs > DeliveryGuard.LateToleranceMs)
                continue;
            if (IsClaimed(n.Id))
                continue; // the adhan already went out — stay quiet

            var intent = new Intent();
            FillPayload(intent, n, fireAtMs);
            PostFromIntent(Platform.AppContext, intent, "catchup");
        }
    }

    /// <summary>Cancels both alarm paths of the ids the new set does not want.</summary>
    private static void CancelStale(string oldPacked, string newPacked)
    {
        if (oldPacked.Length == 0)
            return;

        var wanted = new HashSet<int>();
        foreach (var part in newPacked.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part, out var id))
                wanted.Add(id);
        }

        foreach (var part in oldPacked.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part, out var id) && !wanted.Contains(id))
                CancelId(id, null);
        }
    }

    /// <summary>Cancels the service + fallback alarm pair of one alert id.</summary>
    private static void CancelId(int id, AlarmManager? alarmManager)
    {
        var context = Platform.AppContext;
        alarmManager ??= context.GetSystemService(Context.AlarmService) as AlarmManager;
        if (alarmManager is null)
            return;

        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;

        var broadcastIntent = new Intent(context, typeof(PrayerAlarmReceiver));
        broadcastIntent.SetAction($"PRAYER_NOTIFICATION_{id}");
        var broadcastPending = PendingIntent.GetBroadcast(context, id, broadcastIntent, flags)!;
        alarmManager.Cancel(broadcastPending);
        broadcastPending.Cancel();

        var serviceIntent = new Intent(context, typeof(PrayerNotificationService));
        serviceIntent.SetAction($"PRAYER_NOTIFICATION_{id}");
        var servicePending = PendingIntent.GetService(context, id, serviceIntent, flags)!;
        alarmManager.Cancel(servicePending);
        servicePending.Cancel();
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

    /// <summary>
    /// The backup alarm: exact and Doze-proof like the primary one, but via
    /// SetExactAndAllowWhileIdle — deliberately without the status-bar
    /// alarm-clock chip of SetAlarmClock (one chip per prayer is enough).
    /// </summary>
    private static string SetExactFallback(AlarmManager alarmManager, long triggerAt, PendingIntent pending)
    {
        try
        {
            alarmManager.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAt, pending);
            return "exactWhileIdle";
        }
        catch (Java.Lang.SecurityException)
        {
            // Exact alarms denied: the fallback still fires, just less precisely.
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
            if (int.TryParse(part, out var id))
                CancelId(id, alarmManager);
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

        // Every channel an adhan alert could land on: the general slot (the
        // test, and each slot with no recording of its own) plus one per
        // slot that has one — the five prayers and Friday's Dhuhr alike.
        // The id collapses two slots that chose the same recording into a
        // single channel, which is exactly right — they sound identically,
        // and only the sound is frozen.
        var keep = new HashSet<string> { ChannelIdFor(sound, vibrate, adhan: false) };
        if (adhan)
        {
            EnsureChannel(context, sound, vibrate, adhan: true);
            keep.Add(ChannelIdFor(sound, vibrate, adhan: true));

            foreach (var slot in Settings.AdhanSlots)
            {
                if (Settings.GetAdhanFile(slot).Length == 0)
                    continue; // sounds the general slot, already kept above

                EnsureChannel(context, sound, vibrate, adhan: true, slot);
                keep.Add(ChannelIdFor(sound, vibrate, adhan: true, slot));
            }
        }

        // Remove the ids of abandoned settings and the legacy ids. The receiver
        // re-creates its own channel on demand before every post, so nothing
        // pending breaks; this only keeps the system settings free of duplicate
        // entries (same name, different frozen sound) and of the stale legacy
        // channels that would keep playing the default beep instead of the adhan.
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
    public static void EnsureChannel(
        Context context, bool sound, bool vibrate, bool adhan, string? slot = null)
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
            ChannelIdFor(sound, vibrate, adhan, slot),
            adhan ? AdhanChannelNameFor(slot) : Localizer.Get("NotificationChannelName"),
            NotificationImportance.Default)
        {
            Description = Localizer.Get("NotificationChannelDesc")
        };

        if (adhan)
        {
            // A downloaded adhan was published to a place the system can read
            // (see AdhanSound); its URI is frozen into this channel like any
            // other sound. Each slot's channel freezes that slot's own URI —
            // the selections are kept apart so no two can freeze each
            // other's sound (Friday's Dhuhr among them, ringing its own
            // recording while the weekday noon keeps the general one).
            // Without one, the bundled full-length adhan, addressed
            // by resource *name*: numeric resource ids change on every app
            // update while the sound stored in a channel outlives updates, so
            // the string form stays valid after the app is upgraded.
            var custom = AdhanUriFor(slot);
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
