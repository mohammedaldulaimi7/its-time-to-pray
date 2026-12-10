#if WINDOWS
using Microsoft.Maui.ApplicationModel;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Makes sure only one copy of the app runs.
///
/// The adhan is played by the process now, so two copies would mean two
/// recordings overlapping at prayer time — and with the window hiding to the
/// tray instead of closing, clicking the shortcut again while it is hidden
/// would otherwise do exactly that. The copy that loses asks the first one to
/// show its window and then leaves, so the shortcut still "opens the app".
///
/// Detection fails open on purpose: a mutex this process cannot create is a
/// broken environment, not a second copy, and refusing to start over it would
/// be far worse than a possible duplicate.
/// </summary>
internal static class WindowsSingleInstance
{
    private const string MutexName = @"Local\ItsTimeToPray.App.SingleInstance";
    private const string SignalName = @"Local\ItsTimeToPray.App.Show";

    private static Mutex? _mutex;

    /// <summary>True when this process may run as the only one.</summary>
    public static bool TryBecomePrimary()
    {
        try
        {
            _mutex = new Mutex(true, MutexName, out var createdNew);
            return createdNew;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>Asks an already-running copy to bring its window up.</summary>
    public static void SignalExisting()
    {
        try
        {
            using var signal = EventWaitHandle.OpenExisting(SignalName);
            signal.Set();
        }
        catch
        {
            // Nothing listening (it exited between our two calls) — nothing to do.
        }
    }

    /// <summary>
    /// Listens for a losing copy's request and shows the window. Safe to call
    /// twice; a machine that cannot create the event simply never gets the
    /// shortcut-to-show behaviour.
    /// </summary>
    public static void ListenForShowRequests(Action show)
    {
        try
        {
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName);

            var listener = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        signal.WaitOne();
                        MainThread.BeginInvokeOnMainThread(show);
                    }
                    catch (Exception ex)
                    {
                        // An exception escaping this thread would take the
                        // whole process down; losing the shortcut nicety is
                        // not worth that.
                        DeliveryLog.Write($"single-instance listener failed: {ex.Message}");
                        return;
                    }
                }
            })
            {
                IsBackground = true, // the process exit must never wait on us
                Name = "ItsTimeToPray single-instance",
            };
            listener.Start();
        }
        catch
        {
            // No listener: the app still runs, only without the shortcut nicety.
        }
    }
}
#endif
