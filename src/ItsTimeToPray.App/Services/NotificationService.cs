namespace ItsTimeToPray.App.Services;

/// <summary>
/// Cross-platform orchestration; the platform parts do the actual scheduling
/// (Android: AlarmManager + NotificationManager, Windows: scheduled toasts).
/// The #if branches guarantee that no platform-only type is ever referenced
/// from the wrong target framework.
/// </summary>
public sealed class NotificationService : INotificationService
{
    public Task<bool> EnsurePermissionAsync()
    {
#if ANDROID
        return AndroidNotificationImpl.EnsurePermissionAsync();
#else
        return Task.FromResult(true); // Windows has no runtime notification permission.
#endif
    }

    public void RescheduleAll(IReadOnlyList<ScheduledNotification> notifications)
    {
        CancelAll();

#if ANDROID
        AndroidNotificationImpl.Schedule(notifications);
#elif WINDOWS
        WindowsNotificationImpl.Schedule(notifications);
#endif
    }

    public void CancelAll()
    {
#if ANDROID
        AndroidNotificationImpl.CancelAll();
#elif WINDOWS
        WindowsNotificationImpl.CancelAll();
#endif
    }

    public void ShowTest()
    {
#if ANDROID
        AndroidNotificationImpl.ShowTest();
#elif WINDOWS
        WindowsNotificationImpl.ShowTest();
#endif
    }
}
