using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ToddlerLock;

/// <summary>
/// System tray icon. Drives the entire app lifecycle:
///   • "Lock" menu item (or double-click) → installs hooks, patches registry
///   • "Unlock" menu item → uninstalls hooks, restores registry
///   • Tooltip shows current state
///
/// SetForegroundWindow fix: WinForms context menus don't dismiss on click-outside
/// unless the app has foreground focus when the menu opens.
/// </summary>
internal sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _lockItem;
    private bool _disposed;
    private bool _locked;

    public event EventHandler? LockRequested;
    public event EventHandler? UnlockRequested;
    public event EventHandler? ExitRequested;

    public TrayIconService()
    {
        _lockItem = new ToolStripMenuItem("🔒  Lock now");
        _lockItem.Font = new Font(_lockItem.Font, System.Drawing.FontStyle.Bold);
        _lockItem.Click += (_, _) =>
        {
            if (_locked) UnlockRequested?.Invoke(this, EventArgs.Empty);
            else         LockRequested?.Invoke(this, EventArgs.Empty);
        };

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        var menu = new ContextMenuStrip();
        menu.Items.Add(_lockItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        menu.Opening += (_, _) =>
        {
            if (menu.Handle != nint.Zero)
                SetForegroundWindow(menu.Handle);
        };

        _notifyIcon = new NotifyIcon
        {
            Text             = "ToddlerLock — unlocked",
            Icon             = BuildIcon(locked: false),
            ContextMenuStrip = menu,
            Visible          = true,
        };

        // Double-click also toggles lock
        _notifyIcon.DoubleClick += (_, _) =>
        {
            if (_locked) UnlockRequested?.Invoke(this, EventArgs.Empty);
            else         LockRequested?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Update icon, tooltip, and menu text to reflect current lock state.</summary>
    public void SetLocked(bool locked)
    {
        _locked = locked;

        _notifyIcon.Icon?.Dispose();
        _notifyIcon.Icon    = BuildIcon(locked);
        _notifyIcon.Text    = locked ? "ToddlerLock — LOCKED" : "ToddlerLock — unlocked";
        _lockItem.Text      = locked ? "🔓  Unlock"           : "🔒  Lock now";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Icon?.Dispose();
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
    }

    // ── Icon drawing ──────────────────────────────────────────────────────────

    /// <summary>
    /// Programmatic lock icon: dark circle, white padlock.
    /// Locked state fills the shackle; unlocked state shows it open (arc only).
    /// </summary>
    private static Icon BuildIcon(bool locked)
    {
        const int S = 32;
        using var bmp = new Bitmap(S, S, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // Background circle: red when locked, dark when unlocked
            var bgColor = locked
                ? Color.FromArgb(220, 180, 30, 30)
                : Color.FromArgb(220, 30,  30, 30);
            using var bgBrush = new SolidBrush(bgColor);
            g.FillEllipse(bgBrush, 1, 1, S - 2, S - 2);

            // Lock body
            using var bodyBrush = new SolidBrush(Color.FromArgb(220, 220, 220));
            g.FillRoundedRect(bodyBrush, 10, 17, 12, 10, 2);

            // Shackle: closed arc when locked, open (lifted) when unlocked
            using var shacklePen = new Pen(Color.FromArgb(220, 220, 220), 2.5f);
            shacklePen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
            shacklePen.EndCap   = System.Drawing.Drawing2D.LineCap.Round;
            if (locked)
                g.DrawArc(shacklePen, 9, 8, 14, 13, 180, 180);  // closed
            else
                g.DrawArc(shacklePen, 9, 4, 14, 13, 180, 180);  // lifted (open)

            // Keyhole
            using var holeBrush = new SolidBrush(bgColor);
            g.FillEllipse(holeBrush, 14, 20, 4, 4);
        }

        nint hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            Win32Helpers.DestroyIcon(hIcon);
        }
    }
}


internal static class GraphicsExtensions
{
    public static void FillRoundedRect(
        this Graphics g, Brush brush,
        float x, float y, float w, float h, float r)
    {
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(x,                 y,                 r * 2, r * 2, 180, 90);
        path.AddArc(x + w - r * 2,     y,                 r * 2, r * 2, 270, 90);
        path.AddArc(x + w - r * 2,     y + h - r * 2,    r * 2, r * 2,   0, 90);
        path.AddArc(x,                 y + h - r * 2,    r * 2, r * 2,  90, 90);
        path.CloseFigure();
        g.FillPath(brush, path);
    }
}
