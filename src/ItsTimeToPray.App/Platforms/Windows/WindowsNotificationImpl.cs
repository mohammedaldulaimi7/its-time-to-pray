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

            // scenario="reminder" keeps the toast on screen until the user acts on it.
            var xml = $"""
                <toast scenario="reminder">
                  <visual>
                    <binding template="ToastGeneric">
                      <text>{Escape(n.Title)}</text>
                      <text>{Escape(n.Body)}</text>
                    </binding>
                  </visual>
                  <audio silent="{(n.Sound ? "false" : "true")}" />
                </toast>
                """;

            var document = new XmlDocument();
            document.LoadXml(xml);
            notifier.AddToSchedule(new ScheduledToastNotification(document, when));
        }
    }

    /// <summary>Shows a test toast immediately, using the same template as real alerts.</summary>
    public static void ShowTest()
    {
        var xml = $"""
            <toast scenario="reminder">
              <visual>
                <binding template="ToastGeneric">
                  <text>{Escape(Localizer.Get("AppTitle"))}</text>
                  <text>{Escape(Localizer.Get("TestNotificationBody"))}</text>
                </binding>
              </visual>
              <audio silent="{(Settings.SoundEnabled ? "false" : "true")}" />
            </toast>
            """;

        var document = new XmlDocument();
        document.LoadXml(xml);
        ToastNotificationManager.CreateToastNotifier().Show(new ToastNotification(document));
    }

    public static void CancelAll()
    {
        var notifier = ToastNotificationManager.CreateToastNotifier();

        foreach (var scheduled in notifier.GetScheduledToastNotifications())
            notifier.RemoveFromSchedule(scheduled);
    }

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
#endif
