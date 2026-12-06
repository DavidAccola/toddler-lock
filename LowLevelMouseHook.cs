using System.Diagnostics;

namespace ToddlerLock;

/// <summary>
/// WH_MOUSE_LL hook that swallows all mouse input while locked.
///
/// Movement suppression: WM_MOUSEMOVE is eaten in the hook callback. This is
/// the only reliable approach — ClipCursor can be overridden by other processes.
/// The low-level hook intercepts before Windows processes the event.
///
/// Watchdog: Windows silently removes WH_MOUSE_LL hooks that exceed the
/// LowLevelHooksTimeout (~300ms). The watchdog reinstalls every 5 seconds.
/// </summary>
internal sealed class LowLevelMouseHook : IDisposable
{
    private static readonly Win32Helpers.HookProc _proc = HookCallback;
    private static nint _hookHandle = nint.Zero;
    private System.Windows.Threading.DispatcherTimer? _watchdog;

    public void Install()
    {
        if (_hookHandle != nint.Zero) return;
        InstallInternal();
        StartWatchdog();
    }

    private static void InstallInternal()
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule  = curProcess.MainModule!;
        _hookHandle = Win32Helpers.SetWindowsHookEx(
            Win32Helpers.WH_MOUSE_LL,
            _proc,
            Win32Helpers.GetModuleHandle(curModule.ModuleName),
            0);
    }

    private void StartWatchdog()
    {
        _watchdog = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _watchdog.Tick += (_, _) =>
        {
            // Reinstall in case Windows silently removed the hook due to timeout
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
        if (nCode < 0)
            return Win32Helpers.CallNextHookEx(_hookHandle, nCode, wParam, lParam);

        // Swallow everything — movement, clicks, scroll
        return 1;
    }
}
