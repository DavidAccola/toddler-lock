using System.Diagnostics;

namespace ToddlerLock;

/// <summary>
/// WH_MOUSE_LL hook that swallows all mouse input while locked.
///
/// Movement suppression: WM_MOUSEMOVE is eaten in the hook callback. This is
/// the only reliable way to prevent cursor movement ΓÇö ClipCursor can be
/// overridden by other processes (shell, WPF, accessibility tools). Eating
/// WM_MOUSEMOVE in the low-level hook intercepts the event before Windows
/// processes it, so the cursor physically cannot move.
///
/// All buttons and scroll wheel are also suppressed so the toddler cannot
/// click pause, seek, or interact with anything on screen.
/// </summary>
internal sealed class LowLevelMouseHook : IDisposable
{
    private static readonly Win32Helpers.HookProc _proc = HookCallback;
    private static nint _hookHandle = nint.Zero;

    private const nint WM_MOUSEMOVE   = 0x0200;
    private const nint WM_LBUTTONDOWN = 0x0201;
    private const nint WM_LBUTTONUP   = 0x0202;
    private const nint WM_RBUTTONDOWN = 0x0204;
    private const nint WM_RBUTTONUP   = 0x0205;
    private const nint WM_MBUTTONDOWN = 0x0207;
    private const nint WM_MBUTTONUP   = 0x0208;
    private const nint WM_MOUSEWHEEL  = 0x020A;
    private const nint WM_XBUTTONDOWN = 0x020B;
    private const nint WM_XBUTTONUP   = 0x020C;
    private const nint WM_MOUSEHWHEEL = 0x020E; // horizontal scroll

    public void Install()
    {
        if (_hookHandle != nint.Zero) return;
        using var curProcess = Process.GetCurrentProcess();
        using var curModule  = curProcess.MainModule!;
        _hookHandle = Win32Helpers.SetWindowsHookEx(
            Win32Helpers.WH_MOUSE_LL,
            _proc,
            Win32Helpers.GetModuleHandle(curModule.ModuleName),
            0);
    }

    public void Uninstall()
    {
        if (_hookHandle == nint.Zero) return;
        Win32Helpers.UnhookWindowsHookEx(_hookHandle);
        _hookHandle = nint.Zero;
    }

    public void Dispose() => Uninstall();

    private static nint HookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode < 0)
            return Win32Helpers.CallNextHookEx(_hookHandle, nCode, wParam, lParam);

        // Swallow all mouse input ΓÇö movement, clicks, and scroll
        return 1;
    }
}
