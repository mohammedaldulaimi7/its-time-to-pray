namespace ItsTimeToPray.App.Services;

/// <summary>
/// Platform implementation that schedules and shows local notifications.
/// Android uses AlarmManager + NotificationManager (exact alarms, survives
/// reboots); Windows uses scheduled toast notifications. No network involved.
/// </summary>
public interface INotificationService
{
    /// <summary>Asks for the OS permission to post notifications, if the platform requires one.</summary>
    Task<bool> EnsurePermissionAsync();

    /// <summary>Cancels everything scheduled earlier and schedules the given items.</summary>
    void RescheduleAll(IReadOnlyList<ScheduledNotification> notifications);

    /// <summary>Removes every scheduled notification.</summary>
    void CancelAll();

    /// <summary>Shows a test notification immediately, through the same channel/template as real alerts.</summary>
    void ShowTest();
}
