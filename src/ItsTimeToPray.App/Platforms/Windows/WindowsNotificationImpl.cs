#if WINDOWS
using System.IO;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;
using Microsoft.Maui.Storage;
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
    // of the default Windows notification sound: a downloaded adhan from app
    // data (ms-appdata — the only toast-readable location outside the
    // package), or the bundled one from the package (ms-appx).
    private static XmlDocument BuildToast(string title, string body, bool sound, bool adhan)
    {
        var audio = adhan
            ? $"""<audio src="{CustomAdhanAudioSrc() ?? "ms-appx:///adhan.mp3"}" />"""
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
    /// Toast audio source of the selected adhan, or null to use the bundled
    /// one. The toast platform only reads package files (ms-appx) and app
    /// data (ms-appdata), so a downloaded file is addressed relative to
    /// AppDataDirectory — which IS the ms-appdata "Local" root.
    /// </summary>
    private static string? CustomAdhanAudioSrc()
    {
        try
        {
            var file = Settings.CustomAdhanFile;
            if (file.Length == 0)
                return null;

            var root = FileSystem.AppDataDirectory;
            var full = Path.Combine(root, "adhans", file);
            if (!File.Exists(full))
                return null;

            var relative = Path.GetRelativePath(root, full).Replace('\\', '/');
            return $"ms-appdata:///Local/{relative}";
        }
        catch
        {
            return null; // never break scheduling over a missing file
        }
    }
}
#endif
