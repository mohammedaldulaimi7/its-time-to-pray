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
                BuildToast(n.Title, n.Body, n.Sound, adhan), when);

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

        // The toast carries no audio of its own — the app rings the adhan —
        // so the test has to ring it too, otherwise pressing the button would
        // prove nothing about the path a real prayer takes.
        if (adhan)
            WindowsAdhanRinger.PlayNow();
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
        // The ringing comes from the app now, so silencing it is the first
        // thing this must do — dismissing the toast alone would leave the
        // recording playing with nothing on screen to say so.
        WindowsAdhanRinger.Stop();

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

    // The adhan is rung by the app itself (WindowsAdhanRinger): on a machine
    // where the notification platform refuses to open the recording a toast
    // points at, the toast's own <audio> never starts and the call to prayer
    // goes out silent with nothing in the log to explain it. So this toast is
    // a visual confirmation only, and it drops both of the things that existed
    // purely to serve a toast's audio: the reminder scenario (which needs a
    // background button to be honoured at all, and this app registers no
    // background task — the button stopped nothing) and duration="long".
    private static XmlDocument BuildToast(
        string title, string body, bool sound, bool adhan)
    {
        var audio = $"""<audio silent="{(sound && !adhan ? "false" : "true")}" />""";
        const string actions = "";
        const string open = "<toast>";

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
