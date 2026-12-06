using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ToddlerLock;

/// <summary>
/// Blocks Win+L by registering it as a hotkey against a hidden HWND.
///
/// Win+L is the only Win+key combo that bypasses the low-level keyboard hook —
/// it triggers LockWorkStation() through csrss.exe via a path that doesn't go
/// through the hook chain. All other Win+key combos are blocked by the hook
/// suppressing VK_LWIN, confirmed empirically.
///
/// Belt-and-suspenders: on machines where the registry key
/// DisableLockWorkstation is ACL-locked (e.g. Bitdefender), this RegisterHotKey
/// approach is the only reliable fallback.
///
/// Uses a real HWND (not IntPtr.Zero) so WM_HOTKEY is delivered through the
/// standard WndProc path rather than the thread message queue.
/// </summary>
internal sealed class HotkeyBlocker : IDisposable
{
    private const int WM_HOTKEY        = 0x0312;
    private const int GWL_EXSTYLE      = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int ID_WIN_L         = 101;

    [DllImport("user32.dll")] private static extern int GetWindowLong(nint hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    private Window?     _window;
    private HwndSource? _source;
    private bool _registered;
    private bool _disposed;

    public void Register()
    {
        if (_registered) return;

        _window = new Window
        {
            Width         = 0,
            Height        = 0,
            Left          = -32000,
            Top           = -32000,
            WindowStyle   = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Visibility    = Visibility.Hidden,
        };
        _window.Show();
        _window.Hide();

        var helper = new WindowInteropHelper(_window);
        nint hwnd  = helper.EnsureHandle();

        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW);

        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);

        uint W = Win32Helpers.MOD_WIN | Win32Helpers.MOD_NOREPEAT;
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_L, W, 'L');

        _registered = true;
    }

    public void Unregister()
    {
        if (!_registered || _source == null) return;

        Win32Helpers.UnregisterHotKey(_source.Handle, ID_WIN_L);

        _source.RemoveHook(WndProc);
        _source     = null;
        _window?.Close();
        _window     = null;
        _registered = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Unregister();
    }

    private static nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
            handled = true; // swallow — do nothing
        return nint.Zero;
    }
}
