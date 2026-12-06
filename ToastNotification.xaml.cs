using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ToddlerLock;

/// <summary>
/// Spotlight-style toast notification:
///   • Borderless, transparent, click-through, hidden from Alt+Tab
///   • Top-right of the main window's screen, flush to screen edge
///   • Fade in 200ms (QuadraticEase EaseOut) → hold → fade out 200ms (EaseIn)
///   • No slide — avoids cross-monitor rendering artefacts at screen edges
///   • DPI-aware positioning via GetDpiForMonitor
/// </summary>
public partial class ToastNotification : Window
{
    // ── Win32 ─────────────────────────────────────────────────────────────────

    [DllImport("user32.dll")] private static extern int  GetWindowLong(nint hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int  SetWindowLong(nint hWnd, int nIndex, int dwNewLong);
    [DllImport("shcore.dll")] private static extern int  GetDpiForMonitor(nint hMonitor, int dpiType, out uint dpiX, out uint dpiY);

    private const int  GWL_EXSTYLE      = -20;
    private const int  WS_EX_TOOLWINDOW = 0x00000080;
    private const int  WS_EX_TRANSPARENT = 0x00000020;
    private const int  MDT_EFFECTIVE_DPI = 0;

    // ── State ─────────────────────────────────────────────────────────────────

    private static ToastNotification? _current;
    private DispatcherTimer? _holdTimer;

    // ── Constructor ───────────────────────────────────────────────────────────

    public ToastNotification()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Click-through and invisible to Alt+Tab / taskbar
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != nint.Zero)
        {
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT);
        }
    }

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>
    /// Show a toast in the top-right corner of whichever screen the main window is on.
    /// Falls back to the primary screen if the main window handle is unavailable.
    /// </summary>
    public static void Show(string message, int holdMs = 2500)
    {
        // Dismiss any current toast immediately (no fade-out race)
        if (_current != null)
        {
            _current._holdTimer?.Stop();
            _current.Close();
            _current = null;
        }

        var toast = new ToastNotification();
        toast.MessageText.Text = message;
        toast.Opacity = 0;
        _current = toast;

        // Position on the screen the main window is currently on.
        // Show() first so WPF measures the content width (SizeToContent="Width"),
        // then reposition flush to the right edge.
        (double top, double right) = GetMainWindowScreenTopRight();
        toast.Top  = top + 16;
        toast.Left = right - 400; // temporary — corrected after layout below
        toast.Show();

        // After layout the actual Width is known — snap flush to screen edge
        toast.Left = right - toast.ActualWidth;

        // Fade in: 200ms QuadraticEase EaseOut (matches Spotlight exactly)
        var fadeIn = new DoubleAnimation(0, 1,
            new Duration(TimeSpan.FromMilliseconds(200)))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        fadeIn.Completed += (_, _) => toast.StartHoldTimer(holdMs);
        toast.BeginAnimation(OpacityProperty, fadeIn);
    }

    // ── Private ───────────────────────────────────────────────────────────────

    private void StartHoldTimer(int holdMs)
    {
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(holdMs) };
        _holdTimer.Tick += (_, _) =>
        {
            _holdTimer.Stop();
            FadeOut();
        };
        _holdTimer.Start();
    }

    private void FadeOut()
    {
        var fadeOut = new DoubleAnimation(1, 0,
            new Duration(TimeSpan.FromMilliseconds(200)))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (_current == this) _current = null;
            Close();
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }

    /// <summary>
    /// Returns the DIP top and right of the work area of the primary screen.
    /// Uses GetDpiForMonitor for accuracy on high-DPI displays.
    /// Falls back to SystemParameters if anything fails.
    /// </summary>
    private static (double top, double right) GetMainWindowScreenTopRight()
    {
        try
        {
            // No main window in this app — position on the primary monitor.
            // The parent is watching their movie there; that's the right place
            // for feedback toasts.
            var primary = System.Windows.Forms.Screen.PrimaryScreen;
            if (primary != null)
            {
                // Get DPI for the primary monitor's top-left corner
                var pt = new System.Drawing.Point(primary.Bounds.X + 1, primary.Bounds.Y + 1);
                double scale = GetDpiScaleForPoint(pt);
                double top   = primary.WorkingArea.Top   / scale;
                double right = primary.WorkingArea.Right / scale;
                return (top, right);
            }
        }
        catch { }

        // Fallback: WPF primary screen work area (already in DIPs)
        return (SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Right);
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(System.Drawing.Point pt, uint dwFlags);
    private const uint MONITOR_DEFAULTTOPRIMARY = 1;

    private static double GetDpiScaleForPoint(System.Drawing.Point pt)
    {
        try
        {
            nint hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTOPRIMARY);
            if (hMon != nint.Zero)
            {
                int hr = GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out uint dpiX, out _);
                if (hr == 0 && dpiX > 0) return dpiX / 96.0;
            }
        }
        catch { }
        return 1.0;
    }
}
