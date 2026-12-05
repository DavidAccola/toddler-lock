using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ToddlerLock;

/// <summary>
/// Blocks Win+key combinations by registering them as hotkeys against a real
/// (hidden, zero-size) HWND and processing WM_HOTKEY in that window's WndProc.
///
/// Why a real HWND instead of IntPtr.Zero:
///   RegisterHotKey(IntPtr.Zero) posts WM_HOTKEY to the thread message queue.
///   In a WPF app without windows the dispatcher may not pump thread messages
///   reliably until at least one HWND has been created on that thread.
///   Using a real HWND guarantees delivery through the standard WndProc path.
///
/// The window is hidden (Width=Height=0, off-screen), never shown to the user,
/// and is not visible in Alt+Tab (WS_EX_TOOLWINDOW).
/// </summary>
internal sealed class HotkeyBlocker : IDisposable
{
    private const int WM_HOTKEY       = 0x0312;
    private const int GWL_EXSTYLE     = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll")] private static extern int  GetWindowLong(nint hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int  SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    // Hotkey IDs
    private const int ID_WIN_L   = 101;
    private const int ID_WIN_D   = 102;
    private const int ID_WIN_M   = 103;
    private const int ID_WIN_TAB = 104;
    private const int ID_WIN_A   = 105;
    private const int ID_WIN_N   = 106;
    private const int ID_WIN_I   = 107;
    private const int ID_WIN_R   = 108;
    private const int ID_WIN_X   = 109;
    private const int ID_WIN_E   = 110;
    private const int ID_WIN_K   = 111;
    private const int ID_WIN_P   = 112;
    private const int ID_WIN_V   = 113;
    private const int ID_WIN_W   = 114;

    private Window?    _window;
    private HwndSource? _source;
    private bool _registered;
    private bool _disposed;

    public void Register()
    {
        if (_registered) return;

        // Create a hidden zero-size window just for its HWND
        _window = new Window
        {
            Width              = 0,
            Height             = 0,
            Left               = -32000, // off-screen
            Top                = -32000,
            WindowStyle        = WindowStyle.None,
            ShowInTaskbar      = false,
            ShowActivated      = false,
            Visibility         = Visibility.Hidden,
        };
        _window.Show(); // must call Show() to create the HWND
        _window.Hide();

        var helper = new WindowInteropHelper(_window);
        nint hwnd  = helper.EnsureHandle();

        // Make it invisible to Alt+Tab
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW);

        // Hook WndProc
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);

        // Register all Win+key hotkeys
        uint W = Win32Helpers.MOD_WIN | Win32Helpers.MOD_NOREPEAT;

        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_L,   W, 'L');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_D,   W, 'D');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_M,   W, 'M');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_TAB, W, (uint)Win32Helpers.VK_TAB);
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_A,   W, 'A');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_N,   W, 'N');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_I,   W, 'I');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_R,   W, 'R');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_X,   W, 'X');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_E,   W, 'E');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_K,   W, 'K');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_P,   W, 'P');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_V,   W, 'V');
        Win32Helpers.RegisterHotKey(hwnd, ID_WIN_W,   W, 'W');

        _registered = true;
    }

    public void Unregister()
    {
        if (!_registered || _source == null) return;

        nint hwnd = _source.Handle;
        for (int id = ID_WIN_L; id <= ID_WIN_W; id++)
            Win32Helpers.UnregisterHotKey(hwnd, id);

        _source.RemoveHook(WndProc);
        _source  = null;
        _window?.Close();
        _window  = null;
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
