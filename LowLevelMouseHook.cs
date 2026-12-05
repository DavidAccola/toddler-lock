using System.Diagnostics;

namespace ToddlerLock;

/// <summary>
/// WH_MOUSE_LL hook that swallows all mouse buttons and scroll wheel while locked.
/// Left, right, middle clicks and scroll are all eaten so the toddler cannot
/// click pause, seek, or interact with anything on screen.
/// Mouse movement is intentionally NOT blocked — the cursor still moves, which
/// is harmless and makes the hook simpler/faster.
/// </summary>
internal sealed class LowLevelMouseHook : IDisposable
{
    private static readonly Win32Helpers.HookProc _proc = HookCallback;
    private static nint _hookHandle = nint.Zero;

    // WM_ constants for mouse messages
    private const nint WM_LBUTTONDOWN = 0x0201;
    private const nint WM_LBUTTONUP   = 0x0202;
    private const nint WM_RBUTTONDOWN = 0x0204;
    private const nint WM_RBUTTONUP   = 0x0205;
    private const nint WM_MBUTTONDOWN = 0x0207;
    private const nint WM_MBUTTONUP   = 0x0208;
    private const nint WM_MOUSEWHEEL  = 0x020A;
    private const nint WM_XBUTTONDOWN = 0x020B;
    private const nint WM_XBUTTONUP   = 0x020C;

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

        // Swallow all button and scroll events — pass only mouse movement
        if (wParam == WM_LBUTTONDOWN || wParam == WM_LBUTTONUP   ||
            wParam == WM_RBUTTONDOWN || wParam == WM_RBUTTONUP   ||
            wParam == WM_MBUTTONDOWN || wParam == WM_MBUTTONUP   ||
            wParam == WM_MOUSEWHEEL  ||
            wParam == WM_XBUTTONDOWN || wParam == WM_XBUTTONUP)
        {
            return 1; // suppress
        }

        return Win32Helpers.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }
}
