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
            // Only the Fajr moment may take the Fajr adhan — a recording
            // that says "prayer is better than sleep" would be wrong here.
            var fajr = adhan && n.Prayer == Prayer.Fajr && Settings.FajrAdhanFile.Length > 0;
            notifier.AddToSchedule(
                new ScheduledToastNotification(BuildToast(n.Title, n.Body, n.Sound, adhan, fajr), when));
            entries.Add(
                $"{when:yyyy-MM-dd HH:mm:ss} id={n.Id} adhan={adhan}{(fajr ? " fajr" : "")} {n.Body}");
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
    private static XmlDocument BuildToast(
        string title, string body, bool sound, bool adhan, bool fajr = false)
    {
        var audio = adhan
            ? $"""<audio src="{AdhanAudioSrc(fajr)}" />"""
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
    /// the scheduled (AddToSchedule) path that real prayers use.
    ///
    /// A selection is therefore toasted *from the package*: the Fajr adhans
    /// and every catalog adhan ships as Platforms\Windows\adhans\&lt;id&gt;.mp3 and is addressed
    /// as ms-appx:///adhans/&lt;id&gt;.mp3, so the adhan chosen in Settings is
    /// what really sounds at prayer time. Anything the package does not carry
    /// (a hand-placed file, the test tone, an adhan added to the catalog after
    /// this build) falls back to the bundled one, and the settings page says
    /// so next to the current-adhan line. On the Fajr moment the chosen Fajr
    /// adhan wins over the general selection.
    /// </summary>
    private static string AdhanAudioSrc(bool fajr)
    {
        if (fajr && PackagedAdhan(Settings.FajrAdhanFile) is { } fajrName)
            return "ms-appx:///adhans/" + fajrName;

        return PackagedAdhan(Settings.CustomAdhanFile) is { } name
            ? "ms-appx:///adhans/" + name
            : "ms-appx:///adhan.mp3";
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
