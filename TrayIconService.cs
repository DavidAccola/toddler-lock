using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ToddlerLock;

/// <summary>
/// System tray icon. Loads icons from embedded assembly resources
/// (same pattern as Spotlight and ToddlerType).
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
    private readonly Icon _iconLocked;
    private readonly Icon _iconUnlocked;
    private bool _disposed;
    private bool _locked;

    public event EventHandler? LockRequested;
    public event EventHandler? UnlockRequested;
    public event EventHandler? ExitRequested;

    public TrayIconService()
    {
        _iconLocked   = LoadIcon("ToddlerLock.app.ico");
        _iconUnlocked = LoadIcon("ToddlerLock.app-unlocked.ico");

        _lockItem = new ToolStripMenuItem("🔒  Lock now");
        _lockItem.Font = new Font(_lockItem.Font, System.Drawing.FontStyle.Bold);
        _lockItem.Click += (_, _) =>
        {
            if (_locked) UnlockRequested?.Invoke(this, EventArgs.Empty);
            else         LockRequested?.Invoke(this, EventArgs.Empty);
        };

        var startupItem = new ToolStripMenuItem("Start with Windows")
        {
            CheckOnClick = true,
            Checked      = StartupManager.IsEnabled(),
        };
        startupItem.Click += (_, _) => StartupManager.SetEnabled(startupItem.Checked);

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        var menu = new ContextMenuStrip();
        menu.Items.Add(_lockItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(startupItem);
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
        // Icons loaded from streams are owned by us — dispose them
        _iconLocked.Dispose();
        _iconUnlocked.Dispose();
    }

    // ── Icon loading (Spotlight pattern) ─────────────────────────────────────

    /// <summary>
    /// Load an icon from an embedded assembly resource by its LogicalName.
    /// Falls back to SystemIcons.Application if the resource is not found.
    /// </summary>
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
