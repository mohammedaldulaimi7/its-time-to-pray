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
#if ANDROID
        // Arm-new-then-prune (never cancel first) with the catch-up pass —
        // see AndroidNotificationImpl.RescheduleAll.
        AndroidNotificationImpl.RescheduleAll(notifications);
#elif WINDOWS
        // Windows toasts have no per-toast claim: the old set is removed and
        // the new one added; a failure between the two is logged so it can
        // never be silent.
        try
        {
            WindowsNotificationImpl.CancelAll();
            WindowsNotificationImpl.Schedule(notifications);
        }
        catch (Exception ex)
        {
            DeliveryLog.Write($"windows reschedule failed: {ex.Message}");
        }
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
