using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ToddlerLock;

/// <summary>
/// System tray icon.
///   • Left-click  → opens Preferences window (Spotlight pattern)
///   • Right-click → context menu: Lock/Unlock | Preferences… | Exit
/// Start with Windows moved to Preferences window.
/// </summary>
internal sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _lockItem;
    private readonly Icon _iconLocked;
    private readonly Icon _iconUnlocked;
    private bool _disposed;
    private bool _locked;

    public event EventHandler? LockRequested;
    public event EventHandler? UnlockRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler? PreferencesRequested;

    public TrayIconService()
    {
        _iconLocked   = LoadIcon("ToddlerLock.app.ico");
        _iconUnlocked = LoadIcon("ToddlerLock.app-unlocked.ico");

        // ── Right-click context menu ──────────────────────────────────────────
        _lockItem = new ToolStripMenuItem("🔒  Lock now");
        _lockItem.Font = new Font(_lockItem.Font, System.Drawing.FontStyle.Bold);
        _lockItem.Click += (_, _) =>
        {
            if (_locked) UnlockRequested?.Invoke(this, EventArgs.Empty);
            else         LockRequested?.Invoke(this, EventArgs.Empty);
        };

        var prefsItem = new ToolStripMenuItem("Preferences…");
        prefsItem.Click += (_, _) => PreferencesRequested?.Invoke(this, EventArgs.Empty);

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        var menu = new ContextMenuStrip();
        menu.Items.Add(_lockItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(prefsItem);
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
            Icon             = _iconUnlocked,
            ContextMenuStrip = menu,
            Visible          = true,
        };

        // Left-click → Preferences (Spotlight pattern)
        _notifyIcon.Click += (_, e) =>
        {
            if (e is MouseEventArgs me && me.Button == MouseButtons.Left)
                PreferencesRequested?.Invoke(this, EventArgs.Empty);
        };
    }

    public void SetLocked(bool locked)
    {
        _locked = locked;
        _notifyIcon.Icon  = locked ? _iconLocked : _iconUnlocked;
        _notifyIcon.Text  = locked ? "ToddlerLock — LOCKED" : "ToddlerLock — unlocked";
        _lockItem.Text    = locked ? "🔓  Unlock"           : "🔒  Lock now";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _iconLocked.Dispose();
        _iconUnlocked.Dispose();
    }

    private static Icon LoadIcon(string resourceName)
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream != null)
                return new Icon(stream);
        }
        catch { }
        return SystemIcons.Application;
    }
}
