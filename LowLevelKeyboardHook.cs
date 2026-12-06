using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ToddlerLock;

/// <summary>
/// WH_KEYBOARD_LL hook that:
///   • Stays installed for the entire app lifetime (so the chord can be
///     detected whether locked or unlocked)
///   • Only suppresses keystrokes when IsLocked = true
///   • Always tracks the Ctrl+Shift+Alt+O chord regardless of lock state
///
/// IMPORTANT: _proc is static — prevents GC collection of the delegate
/// while the hook is installed, which would cause a silent hook death.
/// </summary>
internal sealed class LowLevelKeyboardHook : IDisposable
{
    private static readonly Win32Helpers.HookProc _proc = HookCallback;
    private static nint _hookHandle = nint.Zero;

    // Set by App to control whether keys are suppressed
    public static bool IsLocked;

    // ── Chord tracking (static — callback is static) ──────────────────────────
    private static bool _unlockCtrl;
    private static bool _unlockShift;
    private static bool _unlockAlt;
    private static bool _unlockTrigger;
    private static bool _lastChordState;

    // Chord configuration — updated from AppSettings via App.cs
    public static bool ChordRequiresCtrl  = true;
    public static bool ChordRequiresShift = true;
    public static bool ChordRequiresAlt   = true;
    public static int  ChordTriggerVk     = 0x4F; // 'O' default

    // Ctrl+Alt+Delete detection: track when Ctrl and Alt were last pressed.
    // GetAsyncKeyState is unreliable when we're suppressing keys.
    // Timestamp-based detection matches what ToddlerType uses.
    private static DateTime _lastCtrlDown = DateTime.MinValue;
    private static DateTime _lastAltDown  = DateTime.MinValue;
    private static readonly TimeSpan CtrlAltWindow = TimeSpan.FromMilliseconds(2000);

    public event Action<bool>? UnlockChordChanged;

    /// <summary>
    /// Fired synchronously from the hook thread when Ctrl+Alt+Delete is detected.
    /// Do NOT marshal to the UI thread — the security screen may kill the message
    /// pump before Dispatcher.BeginInvoke runs. Registry cleanup is thread-safe.
    /// </summary>
    public event Action? CtrlAltDeleteDetected;

    private static LowLevelKeyboardHook? _instance;
    private System.Windows.Threading.DispatcherTimer? _watchdog;

    public LowLevelKeyboardHook()
    {
        _instance = this;
    }

    public void Install()
    {
        if (_hookHandle != nint.Zero) return;
        InstallInternal();
        StartWatchdog();
    }

    private void InstallInternal()
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule  = curProcess.MainModule!;
        _hookHandle = Win32Helpers.SetWindowsHookEx(
            Win32Helpers.WH_KEYBOARD_LL,
            _proc,
            Win32Helpers.GetModuleHandle(curModule.ModuleName),
            0);
    }

    /// <summary>
    /// Windows silently removes WH_KEYBOARD_LL hooks that exceed LowLevelHooksTimeout
    /// (~300ms). There is no notification. This watchdog reinstalls every 10s to
    /// guarantee the hook stays alive — same approach as ToddlerType's KeyboardHook.
    /// </summary>
    private void StartWatchdog()
    {
        _watchdog = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _watchdog.Tick += (_, _) =>
        {
            if (_hookHandle != nint.Zero)
                Win32Helpers.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = nint.Zero;
            InstallInternal();
        };
        _watchdog.Start();
    }

    public void Uninstall()
    {
        _watchdog?.Stop();
        _watchdog = null;
        if (_hookHandle == nint.Zero) return;
        Win32Helpers.UnhookWindowsHookEx(_hookHandle);
        _hookHandle = nint.Zero;
    }

    public void Dispose() => Uninstall();

    private static nint HookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode < 0 || _instance == null)
            return Win32Helpers.CallNextHookEx(_hookHandle, nCode, wParam, lParam);

        int vkCode = Marshal.ReadInt32(lParam);
        bool isDown = wParam == Win32Helpers.WM_KEYDOWN || wParam == Win32Helpers.WM_SYSKEYDOWN;

        // Track chord modifiers — always, regardless of lock state
        if      (vkCode == 0xA2 || vkCode == 0xA3) _unlockCtrl    = isDown; // Ctrl
        else if (vkCode == 0xA0 || vkCode == 0xA1) _unlockShift   = isDown; // Shift
        else if (vkCode == 0xA4 || vkCode == 0xA5) _unlockAlt     = isDown; // Alt
        else if (vkCode == ChordTriggerVk)          _unlockTrigger = isDown; // configurable trigger key

        // Also record timestamps for Ctrl and Alt — used for Ctrl+Alt+Delete detection.
        // We block these keys so GetAsyncKeyState returns 0 for them; timestamps
        // are the only reliable way to know if they were recently held.
        if (isDown)
        {
            if (vkCode == 0xA2 || vkCode == 0xA3 || vkCode == 0x11) // Ctrl
                _lastCtrlDown = DateTime.UtcNow;
            else if (vkCode == 0xA4 || vkCode == 0xA5 || vkCode == 0x12) // Alt
                _lastAltDown = DateTime.UtcNow;
        }

        // Ctrl+Alt+Delete detection (cannot block — kernel SAS — but we can
        // restore settings synchronously before the security screen kills our pump).
        // Fire on Delete key if Ctrl and Alt were both recently pressed.
        if (isDown && vkCode == Win32Helpers.VK_DELETE && IsLocked)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastCtrlDown) < CtrlAltWindow && (now - _lastAltDown) < CtrlAltWindow)
            {
                // Synchronous — do NOT use Dispatcher.BeginInvoke here
                _instance?.CtrlAltDeleteDetected?.Invoke();
            }
        }

        bool chordNow = (!ChordRequiresCtrl  || _unlockCtrl)
                     && (!ChordRequiresShift || _unlockShift)
                     && (!ChordRequiresAlt   || _unlockAlt)
                     && _unlockTrigger;
        if (chordNow != _lastChordState)
        {
            _lastChordState = chordNow;
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                _instance?.UnlockChordChanged?.Invoke(chordNow));
        }

        // Only suppress input when locked
        if (IsLocked)
            return 1;

        return Win32Helpers.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }
}
