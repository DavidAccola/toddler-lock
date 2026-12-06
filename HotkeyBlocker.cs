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
/// Coverage: all single-letter/digit/symbol Win+key combos known to open
/// shell features on Windows 10/11.
/// </summary>
internal sealed class HotkeyBlocker : IDisposable
{
    private const int WM_HOTKEY        = 0x0312;
    private const int GWL_EXSTYLE      = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll")] private static extern int GetWindowLong(nint hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    // Hotkey IDs — contiguous so Unregister can loop from first to last
    private const int ID_FIRST = 101;

    private static readonly (int id, uint vk)[] Hotkeys =
    [
        // ── Letters ───────────────────────────────────────────────────────────
        (101, 'A'),  // Action Center / Quick Settings
        (102, 'B'),  // Focus notification area
        (103, 'C'),  // Copilot
        (104, 'D'),  // Show desktop
        (105, 'E'),  // File Explorer
        (106, 'F'),  // Feedback Hub
        (107, 'G'),  // Xbox Game Bar
        (108, 'H'),  // Voice Typing
        (109, 'I'),  // Settings
        (110, 'J'),  // Focus tip / Connect
        (111, 'K'),  // Cast / Connect
        (112, 'L'),  // Lock screen (critical — ACL-blocked on some machines)
        (113, 'M'),  // Minimize all
        (114, 'N'),  // Notification Center
        (115, 'O'),  // Lock orientation (tablets) — also our unlock chord trigger,
                     // but the chord requires modifiers so bare Win+O is safe to block
        (116, 'P'),  // Project / display settings
        (117, 'Q'),  // Search (alternate)
        (118, 'R'),  // Run dialog
        (119, 'S'),  // Search
        (120, 'T'),  // Cycle taskbar apps
        (121, 'U'),  // Ease of Access / Accessibility settings
        (122, 'V'),  // Clipboard history
        (123, 'W'),  // Widgets
        (124, 'X'),  // Power User menu
        (125, 'Y'),  // Switch to Mixed Reality
        (126, 'Z'),  // Snap layouts

        // ── Digits — launch/switch pinned taskbar items 1-9 ──────────────────
        (130, '1'), (131, '2'), (132, '3'), (133, '4'), (134, '5'),
        (135, '6'), (136, '7'), (137, '8'), (138, '9'), (139, '0'),

        // ── Special keys ──────────────────────────────────────────────────────
        (140, (uint)Win32Helpers.VK_TAB),     // Task View
        (141, 0xBC),  // Win+Comma  — peek at desktop
        (142, 0xBE),  // Win+Period — emoji picker
        (143, 0xBA),  // Win+Semicolon — emoji picker (alternate)
        (144, 0xBB),  // Win+Plus  — Magnifier zoom in
        (145, 0xBD),  // Win+Minus — Magnifier zoom out
    ];

    private const int ID_LAST = 145;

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
        foreach (var (id, vk) in Hotkeys)
            Win32Helpers.RegisterHotKey(hwnd, id, W, vk);

        _registered = true;
    }

    public void Unregister()
    {
        if (!_registered || _source == null) return;

        nint hwnd = _source.Handle;
        foreach (var (id, _) in Hotkeys)
            Win32Helpers.UnregisterHotKey(hwnd, id);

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
