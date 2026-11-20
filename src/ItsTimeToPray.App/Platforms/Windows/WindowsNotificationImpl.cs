#if WINDOWS
using System.IO;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;
using ItsTimeToPray.App.Resources.Languages;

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
            notifier.AddToSchedule(
                new ScheduledToastNotification(BuildToast(n.Title, n.Body, n.Sound, adhan), when));
            entries.Add($"{when:yyyy-MM-dd HH:mm:ss} id={n.Id} adhan={adhan} {n.Body}");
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
        ToastNotificationManager.CreateToastNotifier().Show(new ToastNotification(document));
    }

    public static void CancelAll()
    {
        var notifier = ToastNotificationManager.CreateToastNotifier();

        foreach (var scheduled in notifier.GetScheduledToastNotifications())
            notifier.RemoveFromSchedule(scheduled);
    }

    // scenario="reminder" keeps the toast on screen until the user acts on it.
    // With the adhan toggle on, the toast plays the adhan file itself instead
    // of the default Windows notification sound.
    private static XmlDocument BuildToast(string title, string body, bool sound, bool adhan)
    {
        var audio = adhan
            ? $"""<audio src="{AdhanAudioSrc()}" />"""
            : $"""<audio silent="{(sound ? "false" : "true")}" />""";

        var xml = $"""
            <toast scenario="reminder">
              <visual>
                <binding template="ToastGeneric">
                  <text>{Escape(title)}</text>
                  <text>{Escape(body)}</text>
                </binding>
              </visual>
              {audio}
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
    /// the scheduled (AddToSchedule) path that real prayers use. A downloaded
    /// adhan therefore cannot be toasted; the bundled one is played instead,
    /// and the settings page says so next to the current-adhan line.
    /// </summary>
    private static string AdhanAudioSrc() => "ms-appx:///adhan.mp3";
}
#endif
