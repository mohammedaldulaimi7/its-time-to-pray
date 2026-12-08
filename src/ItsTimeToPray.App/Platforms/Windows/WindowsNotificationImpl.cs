#if WINDOWS
using System.IO;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.App.Services;

/// <summary>Schedules toast notifications with the Windows notification platform.</summary>
internal static class WindowsNotificationImpl
{
    public static void Schedule(IReadOnlyList<ScheduledNotification> notifications)
    {
        var notifier = ToastNotificationManager.CreateToastNotifier();
        var entries = new List<string>();

        foreach (var n in notifications)
        {
            var when = new DateTimeOffset(n.FireAt);
            if (when <= DateTimeOffset.Now)
                continue;

            var adhan = n.Sound && n.IsPrayerMoment && Settings.AdhanEnabled;
            // Every slot may carry a recording of its own — the five prayers
            // and Friday's Dhuhr alike — so the toast is built for *this*
            // slot: the dawn one says "prayer is better than sleep" and must
            // not ring at noon, nor a weekday noon take Friday's sound.
            var scheduled = new ScheduledToastNotification(
                BuildToast(n.Title, n.Body, n.Sound, adhan, n.Prayer, n.Friday), when);

            if (adhan)
            {
                // Tag and group are what let the "stop the adhan" shortcut find
                // this toast afterwards. The id is unique per day and prayer,
                // so a reschedule replaces its own predecessor rather than
                // leaving an older copy queued to ring as well.
                scheduled.Tag = $"adhan_{n.Id}";
                scheduled.Group = AdhanGroup;

                // The reminder scenario holds the toast until it is dismissed,
                // so bound it: six minutes clears the longest recording the
                // catalog offers (~4 min) and still retires a toast nobody saw
                // instead of leaving it parked on screen all afternoon.
                scheduled.ExpirationTime = when + TimeSpan.FromMinutes(6);
            }

            notifier.AddToSchedule(scheduled);
            entries.Add(
                $"{when:yyyy-MM-dd HH:mm:ss} id={n.Id} adhan={adhan} " +
                $"slot={Settings.SlotFor(n.Prayer, n.Friday)} {n.Body}");
        }

        LogSchedule(entries);
    }

    /// <summary>
    /// Appends every reschedule to %LOCALAPPDATA%\ItsTimeToPray\notify.log so
    /// an early/late adhan report can be checked against what was actually
    /// handed to the Windows notification platform.
    /// </summary>
    private static void LogSchedule(List<string> entries)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ItsTimeToPray");
            Directory.CreateDirectory(dir);

            var text = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] rescheduled {entries.Count} toast(s)";
            foreach (var entry in entries)
                text += Environment.NewLine + "    " + entry;

            File.AppendAllText(
                Path.Combine(dir, "notify.log"), text + Environment.NewLine + Environment.NewLine);
        }
        catch
        {
            // Logging must never break scheduling.
        }
    }

    /// <summary>Shows a test toast immediately, using the same template as real alerts.</summary>
    public static void ShowTest()
    {
        var adhan = Settings.SoundEnabled && Settings.AdhanEnabled;
        var document = BuildToast(
            Localizer.Get("AppTitle"),
            Localizer.Get("TestNotificationBody"),
            Settings.SoundEnabled,
            adhan);

        var toast = new ToastNotification(document);
        if (adhan)
        {
            // A test adhan must be stoppable by the same shortcut as a real one.
            toast.Tag = "adhan_test";
            toast.Group = AdhanGroup;
        }

        ToastNotificationManager.CreateToastNotifier().Show(toast);
    }

    public static void CancelAll()
    {
        var notifier = ToastNotificationManager.CreateToastNotifier();
        var now = DateTimeOffset.Now;

        foreach (var scheduled in notifier.GetScheduledToastNotifications())
        {
            // HomePage re-schedules on the exact second a prayer arrives, and
            // this loop is the "cancel everything" half of that: removing a
            // toast whose delivery time is now (or was seconds ago) races the
            // platform's own delivery, and on a lost race the adhan is
            // cancelled instead of rung — silent prayers with no log line to
            // explain them. Such a toast is left in the queue for the
            // platform to finish showing; anything older than the grace
            // window is stale (the device was off at the time) and goes, and
            // future toasts are removed here only to be re-added by Schedule.
            var justDue = scheduled.DeliveryTime <= now &&
                          scheduled.DeliveryTime >= now - TimeSpan.FromSeconds(15);
            if (justDue)
                continue;

            notifier.RemoveFromSchedule(scheduled);
        }
    }

    /// <summary>
    /// Dismisses every adhan toast that is on screen or parked in the Action
    /// Center, which also cuts its audio: the platform plays a toast's sound
    /// for exactly as long as the toast is shown. This is what the Windows
    /// "stop the adhan" shortcut calls, and it must never throw — it runs on
    /// the hotkey thread.
    /// </summary>
    public static void StopAdhan()
    {
        try
        {
            var history = ToastNotificationManager.History;
            foreach (var toast in history.GetHistory())
            {
                if (!string.Equals(toast.Group, AdhanGroup, StringComparison.Ordinal))
                    continue;

                history.Remove(toast.Tag, toast.Group);
            }
        }
        catch
        {
            // No history, or the notification platform is unavailable: a
            // shortcut that finds nothing to stop is not an error.
        }
    }

    /// <summary>Group every adhan toast carries, so the stop shortcut can find them.</summary>
    private const string AdhanGroup = "adhan";

    // Only an adhan needs the toast to outlive the platform's default seven
    // seconds, so only it asks for the reminder scenario. A reminder is
    // silently ignored unless the toast also carries a button whose
    // activation type is "background" (documented on the toast element);
    // without one the toast degrades to a seven-second display and takes the
    // audio down with it — which is exactly what used to cut the call to
    // prayer off after its opening takbeer. The button is therefore load
    // bearing, not decoration: it is what lets the recording ring to the
    // end, and pressing it is also the on-screen way to stop it.
    //
    // duration="long" is belt and braces: the reminder scenario already
    // overrides display time, but should it ever be ignored again the toast
    // would still outlive seven seconds rather than clip the first verse.
    private static XmlDocument BuildToast(
        string title, string body, bool sound, bool adhan, Prayer? prayer = null, bool friday = false)
    {
        var audio = adhan
            ? $"""<audio src="{AdhanAudioSrc(prayer, friday)}" />"""
            : $"""<audio silent="{(sound ? "false" : "true")}" />""";

        var open = adhan
            ? """<toast duration="long" scenario="reminder">"""
            : "<toast>";

        var actions = adhan
            ? $"""
              <actions>
                <action content="{Escape(Localizer.Get("AdhanStop"))}" activationType="background" arguments="stopAdhan" />
              </actions>
              """
            : string.Empty;

        var xml = $"""
            {open}
              <visual>
                <binding template="ToastGeneric">
                  <text>{Escape(title)}</text>
                  <text>{Escape(body)}</text>
                </binding>
              </visual>
              {audio}
              {actions}
            </toast>
            """;

        var document = new XmlDocument();
        document.LoadXml(xml);
        return document;
    }

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>
    /// Toast audio source for the adhan. The Windows notification platform
    /// only loads package files (ms-appx) here: ms-appdata, file:/// and
    /// absolute paths are rejected outright, so the toast stays silent —
    /// verified 2026-11-20 by probing NTFS last-access times, where the
    /// platform was seen never to open such a file, both for Show() and for
    /// the scheduled (AddToSchedule) path that real prayers use.
    ///
    /// A selection is therefore toasted *from the package*: the Fajr adhans
    /// and every catalog adhan ships as Platforms\Windows\adhans\&lt;id&gt;.mp3 and is addressed
    /// as ms-appx:///adhans/&lt;id&gt;.mp3, so the adhan chosen in Settings is
    /// what really sounds at prayer time. Anything the package does not carry
    /// (a hand-placed file, the test tone, an adhan added to the catalog after
    /// this build) falls back to the next step, and the settings page says so
    /// under the current-adhan line rather than letting the choice look like
    /// it took effect. The slot's own recording wins — Friday's Dhuhr among
    /// them — then the general adhan's, then the bundled one.
    /// </summary>
    private static string AdhanAudioSrc(Prayer? prayer, bool friday)
    {
        var slot = prayer is { } p ? Settings.SlotFor(p, friday) : null;
        var own = slot is { } s ? Settings.GetAdhanFile(s) : string.Empty;
        if (PackagedAdhan(own) is { } ownName)
            return "ms-appx:///adhans/" + ownName;

        if (PackagedAdhan(Settings.CustomAdhanFile) is { } generalName)
            return "ms-appx:///adhans/" + generalName;

        return "ms-appx:///adhan.mp3";
    }

    /// <summary>
    /// File name of the selected adhan when it ships inside the package
    /// (…\adhans\&lt;id&gt;.mp3); null when it does not, in which case the
    /// toast must fall back to the bundled adhan. Never throws — no package
    /// context simply means "not packaged".
    /// </summary>
    internal static string? PackagedAdhan(string? selectedFile)
    {
        var name = Path.GetFileName(selectedFile);
        if (string.IsNullOrEmpty(name))
            return null;

        try
        {
            // AppContext.BaseDirectory is the package install folder for an
            // MSIX app (and the build output folder when running from source),
            // where the assets are laid out next to the executable — no WinRT
            // package API needed.
            var dir = Path.Combine(AppContext.BaseDirectory, "adhans");
            return File.Exists(Path.Combine(dir, name)) ? name : null;
        }
        catch
        {
            return null;
        }
    }
}
#endif
