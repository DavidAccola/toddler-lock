using System.Runtime.InteropServices;

namespace ToddlerLock;

/// <summary>
/// All Win32 P/Invoke declarations in one place.
/// </summary>
internal static class Win32Helpers
{
    // ── Hook types ────────────────────────────────────────────────────────────

    public const int WH_KEYBOARD_LL = 13;
    public const int WH_MOUSE_LL    = 14;
    public const int WM_KEYDOWN     = 0x0100;
    public const int WM_KEYUP       = 0x0101;
    public const int WM_SYSKEYDOWN  = 0x0104;
    public const int WM_SYSKEYUP    = 0x0105;
    public const int WM_RBUTTONDOWN = 0x0204;
    public const int WM_RBUTTONUP   = 0x0205;
    public const int WM_CONTEXTMENU = 0x007B;

    public delegate nint HookProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern nint SetWindowsHookEx(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern nint GetModuleHandle(string? lpModuleName);

    // ── Keyboard virtual key codes ────────────────────────────────────────────

    public const int VK_LWIN        = 0x5B;
    public const int VK_RWIN        = 0x5C;
    public const int VK_TAB         = 0x09;
    public const int VK_ESCAPE      = 0x1B;
    public const int VK_F1          = 0x70;
    public const int VK_F4          = 0x73;
    public const int VK_F10         = 0x79;
    public const int VK_F12         = 0x7B;
    public const int VK_DELETE      = 0x2E;
    public const int VK_SNAPSHOT    = 0x2C; // PrintScreen

    // ── Foreground window control ─────────────────────────────────────────────

    public const uint LSFW_LOCK   = 1;
    public const uint LSFW_UNLOCK = 2;

    [DllImport("user32.dll")]
    public static extern bool LockSetForegroundWindow(uint uLockCode);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(nint hWnd);

    // ── Execution state (prevent sleep/screen off) ────────────────────────────

    [Flags]
    public enum ExecutionState : uint
    {
        ES_AWAYMODE_REQUIRED = 0x00000040,
        ES_CONTINUOUS        = 0x80000000,
        ES_DISPLAY_REQUIRED  = 0x00000002,
        ES_SYSTEM_REQUIRED   = 0x00000001,
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

    // ── Cursor control ────────────────────────────────────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    public static extern bool ClipCursor(ref RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool ClipCursor(nint lpRect); // pass IntPtr.Zero to release

    [DllImport("user32.dll")]
    public static extern int ShowCursor(bool bShow);

    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int x, int y);

    // ── Window handle ─────────────────────────────────────────────────────────

    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

    // ── Hotkey registration (Win+L suppression) ───────────────────────────────

    public const uint MOD_ALT     = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT   = 0x0004;
    public const uint MOD_WIN     = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll")]
    public static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(nint hWnd, int id);

    // ── Icon handle ───────────────────────────────────────────────────────────

    /// <summary>
    /// Destroys an icon created by CreateIcon, CopyIcon, CreateIconIndirect,
    /// or GetHicon. Must be called to free the GDI handle; Icon.FromHandle
    /// does NOT take ownership.
    /// </summary>
    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(nint hIcon);

    // ── Z-order ───────────────────────────────────────────────────────────────

    public static readonly nint HWND_TOPMOST = new nint(-1);

    [Flags]
    public enum SetWindowPosFlags : uint
    {
        SWP_NOMOVE   = 0x0002,
        SWP_NOSIZE   = 0x0001,
        SWP_NOACTIVATE = 0x0010,
    }

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter,
        int X, int Y, int cx, int cy, SetWindowPosFlags uFlags);

}