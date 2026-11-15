#if WINDOWS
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

        foreach (var n in notifications)
        {
            var when = new DateTimeOffset(n.FireAt);
            if (when <= DateTimeOffset.Now)
                continue;

            var adhan = n.Sound && n.IsPrayerMoment && Settings.AdhanEnabled;
            notifier.AddToSchedule(
                new ScheduledToastNotification(BuildToast(n.Title, n.Body, n.Sound, adhan), when));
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
    // With the adhan toggle on, the toast plays the bundled adhan file itself
    // instead of the default Windows notification sound.
    private static XmlDocument BuildToast(string title, string body, bool sound, bool adhan)
    {
        var audio = adhan
            ? """<audio src="ms-appx:///adhan.mp3" />"""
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
}
#endif
