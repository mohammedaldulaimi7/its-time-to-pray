#if WINDOWS
using System.Runtime.InteropServices;
using Microsoft.Maui.ApplicationModel;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// The two global Windows shortcuts offered in Settings:
///
///   * stop the ringing adhan â€” dismisses the adhan toast, which also cuts
///     its audio, because the platform plays a toast's sound for exactly as
///     long as the toast stays on screen;
///   * stop the sound this app is playing â€” the catalogue preview.
///
/// RegisterHotKey posts WM_HOTKEY to a window handle, and WinUI 3 owns the
/// app window's WndProc, so this service keeps a message-only window on a
/// private thread of its own: the shortcuts fire while the window sits in
/// the background, and nothing here can disturb the UI's message pump.
///
/// Choosing a shortcut needs raw key presses, which RegisterHotKey cannot
/// report (it only ever fires combos already registered), so capture
/// installs a transient low-level keyboard hook. That hook observes and
/// never swallows â€” every key still reaches the rest of Windows â€” and it is
/// removed the moment a usable combo arrives or the capture is cancelled.
/// </summary>
internal static class WindowsHotKeys
{
    private const int IdStopAdhan = 0x4141;
    private const int IdStopSound = 0x5353;

    private const uint WmHotkey = 0x0312;
    private const uint WmArm = 0x8000;     // WmApp: re-register from Settings
    private const uint WmWatch = 0x8001;   // WmApp: start listening for keys
    private const uint WmUnwatch = 0x8002; // WmApp: stop listening

    private const uint WmKeyDown = 0x0100;
    private const uint WmSysKeyDown = 0x0104;
    private const uint VkEscape = 0x1B;
    private const int WhKeyboardLl = 13;

    // Rooted in a static field on purpose: the system holds a managed
    // delegate across native code, and a collected one is an access
    // violation the next time a key is pressed.
    private static readonly LowLevelProc HookProcedure = OnKeyboard;

    private static readonly ManualResetEventSlim WindowReady = new(false);

    private static Thread? _thread;
    private static IntPtr _window;
    private static volatile bool _running;

    private static IntPtr _hook;
    private static volatile Action<string?>? _onCaptured;
    private static volatile Action<bool, bool>? _onArmed;

    private delegate IntPtr LowLevelProc(int code, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Spawns the hotkey thread once and blocks only until its window exists,
    /// so a caller may arm the shortcuts immediately afterwards. Safe to call
    /// from any thread, and safe to call twice.
    /// </summary>
    public static void Start()
    {
        if (_running)
            return;

        _running = true;
        _thread = new Thread(Run)
        {
            IsBackground = true,   // the process exit must never wait on us
            Name = "ItsTimeToPray hotkeys",
        };
        _thread.Start();

        // Nothing can be posted to a window that does not exist yet; the
        // thread signals as soon as it has one (or failed to get one).
        WindowReady.Wait(TimeSpan.FromSeconds(2));
    }

    /// <summary>
    /// Re-registers both combos from Settings and reports whether Windows
    /// accepted each. A combination another program already owns cannot be
    /// registered, and a row that looks armed but never fires would be a lie
    /// the user cannot see through â€” so the page is told, and says so.
    /// </summary>
    public static void Arm(Action<bool, bool>? onArmed = null)
    {
        if (_window == IntPtr.Zero)
        {
            onArmed?.Invoke(false, false);
            return;
        }

        _onArmed = onArmed;
        PostMessage(_window, WmArm, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// Watches the keyboard until a usable combo is pressed, then reports it
    /// on the main thread. Escape reports null, meaning "cancelled". The hook
    /// is installed on this thread, which already pumps messages, and it never
    /// swallows a key.
    /// </summary>
    public static void Capture(Action<string?> onCaptured)
    {
        _onCaptured = onCaptured;
        if (_window == IntPtr.Zero)
        {
            var failed = _onCaptured;
            _onCaptured = null;
            failed?.Invoke(null);
            return;
        }

        PostMessage(_window, WmWatch, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Stops watching without reporting anything back.</summary>
    public static void CancelCapture()
    {
        _onCaptured = null;
        if (_window == IntPtr.Zero)
            return;

        PostMessage(_window, WmUnwatch, IntPtr.Zero, IntPtr.Zero);
    }

    private static void Run()
    {
        try
        {
            // HWND_MESSAGE makes a window that is never shown and never
            // interferes with the WinUI window: it exists only to receive
            // WM_HOTKEY and our own WmApp messages.
            _window = CreateWindowExW(
                0, "STATIC", "its-time-to-pray-hotkeys", 0,
                0, 0, 0, 0, HwndMessage, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            WindowReady.Set();
        }

        if (_window == IntPtr.Zero)
            return;

        try
        {
            RegisterAll();

            while (_running && GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                if (message.Msg == WmHotkey)
                    Fire(message.WParam.ToInt32());
                else if (message.Msg == WmArm)
                    ReportArm();
                else if (message.Msg == WmWatch)
                    StartWatch();
                else if (message.Msg == WmUnwatch)
                    StopWatch();
                else
                    DispatchMessage(ref message);
            }
        }
        finally
        {
            StopWatch();
            UnregisterAll();
            DestroyWindow(_window);
            _window = IntPtr.Zero;
        }
    }

    private static void Fire(int id) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (id == IdStopAdhan)
            WindowsNotificationImpl.StopAdhan();
        else if (id == IdStopSound)
            AdhanPreview.Stop();
    });

    private static void ReportArm()
    {
        var armed = RegisterAll();
        var onArmed = _onArmed;
        _onArmed = null;

        if (onArmed is not null)
            MainThread.BeginInvokeOnMainThread(() => onArmed(armed.Adhan, armed.Sound));
    }

    /// <summary>Arms both rows; returns which of them Windows accepted.</summary>
    private static (bool Adhan, bool Sound) RegisterAll()
    {
        UnregisterAll();
        if (_window == IntPtr.Zero)
            return (false, false);

        return (Register(Settings.ShortcutStopAdhan, IdStopAdhan),
                Register(Settings.ShortcutStopSound, IdStopSound));
    }

    private static bool Register(string combo, int id)
    {
        if (!HotKeyCombo.TryParse(combo, out var modifiers, out var virtualKey))
            return false;   // a stored value we cannot read simply does not arm

        // MOD_NOREPEAT: holding the keys must not machine-gun the action.
        return RegisterHotKey(
            _window, id, modifiers | HotKeyCombo.ModNoRepeat, virtualKey);
    }

    private static void UnregisterAll()
    {
        if (_window == IntPtr.Zero)
            return;

        UnregisterHotKey(_window, IdStopAdhan);
        UnregisterHotKey(_window, IdStopSound);
    }

    private static void StartWatch() => _hook = SetWindowsHookEx(
        WhKeyboardLl, HookProcedure, GetModuleHandleW(null), 0);

    private static void StopWatch()
    {
        if (_hook == IntPtr.Zero)
            return;

        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private static IntPtr OnKeyboard(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && (wParam == (IntPtr)WmKeyDown || wParam == (IntPtr)WmSysKeyDown))
        {
            var key = (uint)Marshal.PtrToStructure<KeyboardHookData>(lParam).VkCode;

            if (key == VkEscape)
            {
                Complete(null);
            }
            else if (!HotKeyCombo.IsModifier(key) &&
                     HotKeyCombo.CurrentModifiers() != 0 &&
                     HotKeyCombo.IsSupportedKey(key))
            {
                // A modifier is required: a bare letter would turn an
                // ordinary word into the shortcut that silences the adhan.
                Complete(HotKeyCombo.Format(HotKeyCombo.CurrentModifiers(), key));
            }
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private static void Complete(string? combo)
    {
        var onCaptured = _onCaptured;
        _onCaptured = null;
        StopWatch();

        if (onCaptured is null)
            return;

        MainThread.BeginInvokeOnMainThread(() => onCaptured(combo));
    }

    // --- Win32 -------------------------------------------------------------

    private const int HwndMessage = -3;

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
    private struct KeyboardHookData
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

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

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(
        int hookType, LowLevelProc procedure, IntPtr module, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);
}

/// <summary>
/// A shortcut as Settings stores it â€” "Ctrl+Alt+A" â€” parsed into the modifier
/// flags and virtual key RegisterHotKey wants, and formatted back for display.
/// Only Aâ€“Z, 0â€“9, F1â€“F12 and Space qualify: those are the keys whose name is
/// written the same way in every keyboard layout, so what a row shows is what
/// the user actually presses. A combo must also carry at least one modifier,
/// which <see cref="TryParse"/> enforces by requiring one to be set before the
/// action key can be read.
/// </summary>
internal static class HotKeyCombo
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;

    private const uint VkShift = 0x10;
    private const uint VkControl = 0x11;
    private const uint VkMenu = 0x12;
    private const uint VkLWin = 0x5B;
    private const uint VkRWin = 0x5C;
    private const uint VkSpace = 0x20;

    /// <summary>True for a key that only changes the meaning of another key.</summary>
    public static bool IsModifier(uint vk) =>
        vk is VkShift or VkControl or VkMenu or VkLWin or VkRWin;

    /// <summary>True for a key this app accepts as the action half of a combo.</summary>
    public static bool IsSupportedKey(uint vk) =>
        vk is (>= 0x30 and <= 0x39) or (>= 0x41 and <= 0x5A) // 0-9, A-Z
            or (>= 0x70 and <= 0x7B)                         // F1-F12
            or VkSpace;

    /// <summary>The modifiers currently held, read straight from the keyboard.</summary>
    public static uint CurrentModifiers()
    {
        uint modifiers = 0;
        if (Down(VkControl)) modifiers |= ModControl;
        if (Down(VkMenu)) modifiers |= ModAlt;
        if (Down(VkShift)) modifiers |= ModShift;
        if (Down(VkLWin) || Down(VkRWin)) modifiers |= ModWin;
        return modifiers;
    }

    private static bool Down(uint vk) => (GetAsyncKeyState((int)vk) & 0x8000) != 0;

    public static string Format(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>(5);
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        if (IsSupportedKey(virtualKey)) parts.Add(KeyName(virtualKey));
        return string.Join('+', parts);
    }

    public static bool TryParse(string? text, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(text))
            return false;

        var key = string.Empty;
        foreach (var raw in text.Split('+'))
        {
            var part = raw.Trim();
            if (part.Length == 0)
                continue;

            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= ModControl;
                    continue;
                case "ALT":
                    modifiers |= ModAlt;
                    continue;
                case "SHIFT":
                    modifiers |= ModShift;
                    continue;
                case "WIN":
                case "WINDOWS":
                case "SUPER":
                    modifiers |= ModWin;
                    continue;
            }

            if (key.Length > 0)
                return false;   // two action keys is not a combo we can arm
            key = part;
        }

        if (key.Length == 0 || modifiers == 0)
            return false;       // no key, or nothing held: not a shortcut

        if (key.Length == 1)
        {
            var letter = char.ToUpperInvariant(key[0]);
            if (letter is (>= 'A' and <= 'Z') or (>= '0' and <= '9'))
            {
                virtualKey = letter;
                return true;
            }

            return false;
        }

        if (char.ToUpperInvariant(key[0]) == 'F' &&
            int.TryParse(key.AsSpan(1), out var function) &&
            function is >= 1 and <= 12)
        {
            virtualKey = 0x6F + (uint)function;
            return true;
        }

        if (key.Equals("Space", StringComparison.OrdinalIgnoreCase))
        {
            virtualKey = VkSpace;
            return true;
        }

        return false;
    }

    private static string KeyName(uint vk) => vk switch
    {
        >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x7B => "F" + (vk - 0x6Fu),
        _ => "Space",
    };

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
#endif
