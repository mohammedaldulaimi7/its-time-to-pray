#if WINDOWS
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.UI.Windowing;
using ItsTimeToPray.App.Resources.Languages;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Keeps the app alive behind a tray icon, so closing the window does not
/// close the app.
///
/// The adhan is rung by the process now (WindowsAdhanRinger), which makes
/// an ordinary exit the difference between hearing the call to prayer and
/// not hearing it — and closing the window was exactly how the app used to
/// end up not running at prayer time. So the close button is turned into
/// "hide": the window disappears from the screen and the taskbar, the
/// process stays, and the icon in the notification area is how it comes
/// back (or how it is really quit).
///
/// The icon needs a window of its own to receive its mouse messages — WinUI
/// 3 owns the app window's message procedure and must not be touched — so,
/// like WindowsHotKeys, this service runs a private message loop on a
/// background thread and posts back to the UI only to show or hide.
/// </summary>
internal static class WindowsTray
{
    private const uint CallbackMessage = 0x8040;
    private const uint WmNull = 0x0000;
    private const uint WmCancelMode = 0x001F;
    private const uint WmContextMenu = 0x007B;

    private const int GwlpWndProc = -4;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonUp = 0x0205;

    // What the shell sends when a screen reader *selects* the icon instead
    // of clicking it with a mouse. Nothing else carries those.
    private const uint NinSelect = 0x0400;
    private const uint NinKeySelect = 0x0401;

    private const uint NimAdd = 0x00000000;
    private const uint NimDelete = 0x00000002;
    private const uint NimSetVersion = 0x00000004;

    // winuser.h: NOTIFYICON_VERSION = 3, NOTIFYICON_VERSION_4 = 4. Any other
    // value is silently ignored, the icon stays on the Windows 95 protocol,
    // and a screen reader's "select" never reaches the window.
    private const uint NotifyIconVersion4 = 4;
    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;

    private const uint MfString = 0x00000000;
    private const uint MfSeparator = 0x00000800;
    private const uint TpmRightButton = 0x00000002;
    private const uint TpmReturnCmd = 0x00000100;

    private const int SwHide = 0;
    private const int SwRestore = 9;

    private const uint ImageIcon = 1;
    private const uint LrLoadFromFile = 0x00000010;
    private const uint LrDefaultSize = 0x00000040;
    private static readonly IntPtr IdiApplication = new(32512);

    private const uint IdOpen = 1001;
    private const uint IdExit = 1002;
    private const uint IdClose = 1003;
    private const uint IdStop = 1004;

    private static readonly ManualResetEventSlim Ready = new(false);

    private static Thread? _thread;
    private static IntPtr _trayWindow;
    private static IntPtr _mainWindow;
    private static IntPtr _icon;
    private static bool _attached;
    private static volatile bool _exiting;

    // A menu is modal on this thread: while it is up, anything that opens a
    // second one nests a modal loop inside the first and the menu is never
    // dismissed again. Set around TrackPopupMenu.
    private static volatile bool _menuOpen;

    // Subclassing the hidden window so the icon's messages are handled by the
    // window procedure instead of the pump loop — see TrayWndProc.
    private static IntPtr _originalWndProc;
    private static WndProc? _wndProc;

    private delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Called once when the app's window has been created: remembers the
    /// window handle, turns "close" into "hide", and adds the icon.
    /// Never throws — a machine that refuses a tray icon must still run.
    /// </summary>
    public static void Attach(Window window)
    {
        if (_attached)
            return;
        _attached = true;

        try
        {
            _mainWindow = HandleOf(window);

            if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window platform)
                platform.AppWindow.Closing += OnClosing;

            _thread = new Thread(Run)
            {
                IsBackground = true, // the process exit must never wait on us
                Name = "ItsTimeToPray tray",
            };
            _thread.Start();
            Ready.Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            DeliveryLog.Write($"tray attach failed: {ex.Message}");
        }
    }

    /// <summary>Removes the icon — called when the app really quits.</summary>
    public static void Detach()
    {
        try
        {
            if (_trayWindow != IntPtr.Zero && _icon != IntPtr.Zero)
                RemoveIcon();
        }
        catch
        {
            // The shell removes an icon whose window has gone away by itself.
        }
    }

    /// <summary>Really quits: lets the close through instead of hiding it.</summary>
    public static void Exit()
    {
        _exiting = true;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            Detach();
            Application.Current?.Quit();
        });
    }

    /// <summary>Brings the hidden window back.</summary>
    public static void Show()
    {
        if (_mainWindow == IntPtr.Zero)
            return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            ShowWindow(_mainWindow, SwRestore);
            SetForegroundWindow(_mainWindow);
        });
    }

    private static void Hide()
    {
        if (_mainWindow != IntPtr.Zero)
            ShowWindow(_mainWindow, SwHide);
    }

    /// <summary>
    /// The close button (and Alt+F4, and "close window" from the taskbar)
    /// hides the app instead of ending it. A real quit sets
    /// <see cref="_exiting"/> first and is let through untouched.
    /// </summary>
    private static void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_exiting)
            return;

        args.Cancel = true;
        Hide();
    }

    private static IntPtr HandleOf(Window window)
    {
        try
        {
            if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window platform)
                return WinRT.Interop.WindowNative.GetWindowHandle(platform);
        }
        catch
        {
            // Fall through: a handle we cannot get is better than no icon at all.
        }

        try
        {
            return Process.GetCurrentProcess().MainWindowHandle;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    // --- Tray thread -------------------------------------------------------

    private static void Run()
    {
        try
        {
            // A plain top-level window that is never shown: the shell will
            // deliver the icon's mouse messages here, on this thread's pump.
            _trayWindow = CreateWindowExW(
                0, "STATIC", "its-time-to-pray-tray", 0,
                0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            Ready.Set();
        }

        if (_trayWindow == IntPtr.Zero)
            return;

        // Take over the window procedure. The icon's messages must be handled
        // here and not in the GetMessage loop below: while the menu is open,
        // TrackPopupMenu runs its own modal loop, and anything the loop
        // dispatches never reaches our `if (message.Msg == CallbackMessage)`
        // — so a click made while a menu was up was swallowed outright and
        // the next click looked like it did nothing at all.
        try
        {
            _wndProc = TrayWndProc;
            _originalWndProc = SetWindowLongPtr(
                _trayWindow, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_wndProc));
        }
        catch (Exception ex)
        {
            DeliveryLog.Write($"tray: subclass failed: {ex.Message}");
        }

        DeliveryLog.Write(_originalWndProc == IntPtr.Zero
            ? "tray: wndproc subclass FAILED"
            : "tray: wndproc subclassed");

        try
        {
            AddIcon();
        }
        catch (Exception ex)
        {
            // The icon is a nicety; failing to add one must never end the app.
            DeliveryLog.Write($"tray icon failed: {ex.Message}");
        }

        // The icon's callback is answered by TrayWndProc, so every message
        // just goes through DispatchMessage — including the callback, which
        // the menu's modal loop will also route here while a menu is open.
        try
        {
            while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
                DispatchMessage(ref message);
        }
        catch (Exception ex)
        {
            // An exception escaping this thread would take the whole process —
            // and the adhan with it — down without a word on screen.
            DeliveryLog.Write($"tray pump failed: {ex.Message}");
        }

        DestroyWindow(_trayWindow);
        _trayWindow = IntPtr.Zero;
    }

    /// <summary>
    /// The hidden window's window procedure. The icon's callback is answered
    /// here so it is serviced no matter what else is running on this thread —
    /// including the menu's own modal loop.
    /// </summary>
    private static IntPtr TrayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == CallbackMessage)
        {
            OnCallback(lParam);
            return IntPtr.Zero;
        }

        return _originalWndProc == IntPtr.Zero
            ? DefWindowProc(hWnd, msg, wParam, lParam)
            : CallWindowProc(_originalWndProc, hWnd, msg, wParam, lParam);
    }

    private static void OnCallback(IntPtr lParam)
    {
        // Icon protocol v1 puts the mouse message in lParam as a whole; v4
        // puts it in the low word and the icon id in the high one, and sends
        // WM_CONTEXTMENU instead of WM_RBUTTONUP. Masking keeps both working.
        var raw = (uint)lParam.ToInt64();
        DeliveryLog.Write($"tray: callback raw=0x{raw:X8} low=0x{raw & 0xFFFF:X4}");

        switch (raw & 0xFFFF)
        {
            case WmLButtonUp:
            case NinSelect:
            case NinKeySelect:
                Show();
                break;
            case WmRButtonUp:
            case WmContextMenu:
                ShowMenu();
                break;
        }
    }

    /// <summary>
    /// Makes sure the menu actually gets the foreground, so it is focused,
    /// announced, and dismissible. Falls back to borrowing the current
    /// foreground thread's input queue when Windows refuses outright.
    /// </summary>
    private static void BringMenuToFront()
    {
        if (SetForegroundWindow(_trayWindow))
            return;

        var fg = GetForegroundWindow();
        var fgThread = fg == IntPtr.Zero ? 0u : GetWindowThreadProcessId(fg, out _);
        var ownThread = GetCurrentThreadId();
        var attached = fgThread != 0 && fgThread != ownThread &&
                       AttachThreadInput(ownThread, fgThread, true);
        try
        {
            SetForegroundWindow(_trayWindow);
        }
        finally
        {
            if (attached)
                AttachThreadInput(ownThread, fgThread, false);
        }
    }

    private static void ShowMenu()
    {
        // A menu is already up: cancel it instead of nesting a second modal
        // loop inside the first. The second loop would never return, the menu
        // would never close, and every later click on the icon would be
        // swallowed — "nothing happens" from then on.
        if (_menuOpen)
        {
            PostMessage(_trayWindow, WmCancelMode, IntPtr.Zero, IntPtr.Zero);
            return;
        }

        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            DeliveryLog.Write("tray: CreatePopupMenu failed");
            return;
        }

        var open = Localizer.Get("TrayOpen");
        var close = Localizer.Get("TrayClose");
        var stop = Localizer.Get("TrayStop");
        var exit = Localizer.Get("TrayExit");
        DeliveryLog.Write($"tray: menu items [{open}] [{close}] [{stop}] [{exit}]");

        AppendMenu(menu, MfString, (UIntPtr)IdOpen, open);
        AppendMenu(menu, MfString, (UIntPtr)IdClose, close);
        AppendMenu(menu, MfSeparator, UIntPtr.Zero, null);
        AppendMenu(menu, MfString, (UIntPtr)IdStop, stop);
        AppendMenu(menu, MfSeparator, UIntPtr.Zero, null);
        AppendMenu(menu, MfString, (UIntPtr)IdExit, exit);

        // A hidden window can be refused the foreground. Without it the menu
        // opens without focus: a screen reader never announces it, it does not
        // dismiss on a click outside, and what the user sees is an icon that
        // does nothing at all.
        var previous = GetForegroundWindow();
        BringMenuToFront();
        GetCursorPos(out var at);

        _menuOpen = true;
        uint command;
        try
        {
            command = TrackPopupMenu(
                menu, TpmReturnCmd | TpmRightButton, at.X, at.Y, 0, _trayWindow, IntPtr.Zero);
        }
        finally
        {
            _menuOpen = false;
        }

        DestroyMenu(menu);
        PostMessage(_trayWindow, WmNull, IntPtr.Zero, IntPtr.Zero);

        // TrackPopupMenu gives focus to its owner — this window, which is
        // never shown. Left there, the keyboard has nowhere to go and a
        // screen reader reads nothing at all, so the foreground goes back to
        // whatever had it before the menu opened.
        var now = GetForegroundWindow();
        if (now == _trayWindow && previous != IntPtr.Zero && previous != _trayWindow)
            SetForegroundWindow(previous);

        DeliveryLog.Write($"tray: menu command={command}");

        if (command == IdOpen)
            Show();
        else if (command == IdClose)
            MainThread.BeginInvokeOnMainThread(Hide);
        else if (command == IdStop)
            MainThread.BeginInvokeOnMainThread(WindowsAdhanRinger.Stop);
        else if (command == IdExit)
            Exit();
    }

    private static void AddIcon()
    {
        _icon = LoadAppIcon();
        if (_icon == IntPtr.Zero)
            return;

        var data = NewIconData();
        data.UFlags = NifMessage | NifIcon | NifTip;

        // Without this the shell has no message number to post the icon's
        // clicks to — the icon shows, but right-click reaches nothing and
        // the menu never opens.
        data.UCallbackMessage = CallbackMessage;
        data.HIcon = _icon;

        // The tooltip is the only text NVDA reads to tell one tray icon from
        // another — left empty, the icon exists but is unidentifiable, which
        // is as good as not being there for a screen-reader user.
        var tip = Localizer.Get("AppTitle");
        if (string.IsNullOrWhiteSpace(tip))
            tip = "ItsTimeToPray";
        data.SzTip = tip;
        DeliveryLog.Write($"tray: tooltip='{tip}' len={tip.Length}");

        if (!Shell_NotifyIcon(NimAdd, ref data))
        {
            _icon = IntPtr.Zero;
            return;
        }

        // Protocol version 4. Without it the shell keeps the Windows 2000
        // behaviour: a screen reader selecting the icon produces no message
        // at all, and right-click is WM_CONTEXTMENU rather than WM_RBUTTONUP
        // — which is exactly why the menu never opened under NVDA.
        var version = NewIconData();
        version.UTimeoutOrVersion = NotifyIconVersion4;
        var set = Shell_NotifyIcon(NimSetVersion, ref version);
        DeliveryLog.Write($"tray: icon added, setversion(4)={set}");
    }

    private static void RemoveIcon()
    {
        var data = NewIconData();
        Shell_NotifyIcon(NimDelete, ref data);
    }

    private static NotifyIconData NewIconData() => new()
    {
        CbSize = Marshal.SizeOf<NotifyIconData>(),
        HWnd = _trayWindow,
        UId = 1,
    };

    /// <summary>
    /// The app's own icon when it ships as a file (it does, next to the
    /// executable), otherwise the generic system one — an icon is a nicety
    /// and must never be the reason the tray fails to appear.
    /// </summary>
    private static IntPtr LoadAppIcon()
    {
        try
        {
            var file = Path.Combine(AppContext.BaseDirectory, "appicon.ico");
            if (File.Exists(file))
            {
                var loaded = LoadImage(
                    IntPtr.Zero, file, ImageIcon, 0, 0, LrLoadFromFile | LrDefaultSize);
                if (loaded != IntPtr.Zero)
                    return loaded;
            }
        }
        catch
        {
            // Fall through to the system icon.
        }

        return LoadIcon(IntPtr.Zero, IdiApplication);
    }

    // --- Win32 -------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int CbSize;
        public IntPtr HWnd;
        public uint UId;
        public uint UFlags;
        public uint UCallbackMessage;
        public IntPtr HIcon;

        // Union of the balloon timeout and the icon protocol version. It sits
        // between the icon and the tooltip exactly as winuser.h declares it;
        // anywhere else shifts every later member and garbles the tooltip —
        // which is the text NVDA reads out to find the icon at all.
        public uint UTimeoutOrVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string SzTip;

        public uint DwState;
        public uint DwStateMask;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string SzInfo;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string SzInfoTitle;

        public uint DwInfoFlags;
        public Guid GuidItem;
        public IntPtr HBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Hwnd;
        public uint Msg;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NotifyIconData lpData);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ExtractIcon(IntPtr hInst, string lpszExeFileName, int nIconIndex);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenu(
        IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", ExactSpelling = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CallWindowProc(
        IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point lpPoint);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(
        int exStyle, string className, string windowName, int style,
        int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Message message, IntPtr hWnd, uint min, uint max);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref Message message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImage(
        IntPtr hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);
}
#endif
