using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

using Point = System.Windows.Point;
using Size  = System.Windows.Size;

namespace ToddlerLock;

/// <summary>
/// Small, subtle progress arc shown in the bottom-right corner while the
/// Ctrl+Shift+Alt+O chord is being held. Fades in when the chord starts,
/// fades out when it completes or is released.
///
/// Click-through (WS_EX_TRANSPARENT) and Alt+Tab invisible (WS_EX_TOOLWINDOW).
/// </summary>
public partial class ChordProgressOverlay : Window
{
    [DllImport("user32.dll")] private static extern int  GetWindowLong(nint hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int  SetWindowLong(nint hWnd, int nIndex, int dwNewLong);
    [DllImport("shcore.dll")] private static extern int  GetDpiForMonitor(nint hMonitor, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(POINT pt, uint dwFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x, y; }

    private const int  GWL_EXSTYLE             = -20;
    private const int  WS_EX_TOOLWINDOW        = 0x00000080;
    private const int  WS_EX_TRANSPARENT       = 0x00000020;
    private const uint MONITOR_DEFAULTTOPRIMARY = 1;
    private const int  MDT_EFFECTIVE_DPI        = 0;

    // ── Arc geometry constants ────────────────────────────────────────────────
    // These match the Path/Ellipse dimensions in XAML (80×80 at center 40,40)
    private const double Cx = 40, Cy = 40, R = 37;

    // ── Singleton ─────────────────────────────────────────────────────────────
    private static ChordProgressOverlay? _instance;
    private int _gen; // generation counter — prevents stale fade-out collapsing a new fade-in

    public ChordProgressOverlay()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != nint.Zero)
        {
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT);
        }
    }

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>
    /// Show or update the overlay. Called on every ProgressChanged tick.
    /// progress = 0.0 means chord released — fade out.
    /// progress > 0 means chord held — show and update arc.
    /// </summary>
    public static void Update(double progress, bool isCurrentlyLocked)
    {
        if (progress <= 0)
        {
            _instance?.FadeOut();
            return;
        }

        // Create on first tick
        if (_instance == null)
        {
            _instance = new ChordProgressOverlay();
            _instance.PositionBottomRight();
            _instance.Opacity = 0;
            _instance.Show();
            _instance.FadeIn();
        }

        // Update label and arc
        string label = isCurrentlyLocked ? "Unlocking…" : "Locking…";
        _instance.StatusLabel.Text = label;
        _instance.DrawArc(progress);
    }

    // ── Private ───────────────────────────────────────────────────────────────

    private void FadeIn()
    {
        _gen++;
        var anim = new DoubleAnimation(0, 1,
            new Duration(TimeSpan.FromMilliseconds(150)))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        BeginAnimation(OpacityProperty, anim);
    }

    private void FadeOut()
    {
        if (_instance == null) return;
        int gen = ++_instance._gen;

        var anim = new DoubleAnimation(1, 0,
            new Duration(TimeSpan.FromMilliseconds(200)))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        anim.Completed += (_, _) =>
        {
            if (_instance?._gen == gen)
            {
                _instance.Close();
                _instance = null;
            }
        };
        _instance.BeginAnimation(OpacityProperty, anim);
    }

    private void DrawArc(double progress)
    {
        double angle   = progress * 360.0 - 0.001; // epsilon avoids degenerate full circle
        double radians = (angle - 90.0) * Math.PI / 180.0;
        double endX    = Cx + R * Math.Cos(radians);
        double endY    = Cy + R * Math.Sin(radians);

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(Cx, Cy - R), false, false);
            ctx.ArcTo(
                new Point(endX, endY),
                new Size(R, R),
                rotationAngle: 0,
                isLargeArc: angle > 180.0,
                sweepDirection: SweepDirection.Clockwise,
                isStroked: true,
                isSmoothJoin: true);
        }
        geo.Freeze();
        ArcPath.Data = geo;
    }

    private void PositionBottomRight()
    {
        try
        {
            var pt    = new POINT { x = 1, y = 1 };
            nint hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTOPRIMARY);
            double scale = 1.0;
            if (hMon != nint.Zero)
            {
                int hr = GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out uint dpiX, out _);
                if (hr == 0 && dpiX > 0) scale = dpiX / 96.0;
            }

            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen != null)
            {
                double right  = screen.WorkingArea.Right  / scale;
                double bottom = screen.WorkingArea.Bottom / scale;
                Left = right  - Width  - 20;
                Top  = bottom - Height - 20;
                return;
            }
        }
        catch { }

        // Fallback
        Left = SystemParameters.WorkArea.Right  - Width  - 20;
        Top  = SystemParameters.WorkArea.Bottom - Height - 20;
    }
}
