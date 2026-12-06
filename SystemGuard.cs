using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace ToddlerLock;

/// <summary>
/// Applies registry patches at lock and restores them on unlock.
///
/// Crash safety (ToddlerType pattern):
///   1. Before writing any value, persist the original to disk.
///   2. On next launch, check for a leftover disk backup and restore it
///      (handles hard-kill: Task Manager, power loss, End Task from Ctrl+Alt+Del).
///   3. On SessionLock: restore immediately (screen is now secured — Win+L
///      policy no longer needed, and leaving it set would be wrong).
///   4. On SessionUnlock: re-apply (back to toddler mode).
///   5. CtrlAltDeleteDetected: restore synchronously on the hook thread —
///      do NOT use Dispatcher.BeginInvoke; the security screen may kill the
///      message pump before the dispatcher runs.
/// </summary>
internal sealed class SystemGuard : IDisposable
{
    // ── Disk backup ───────────────────────────────────────────────────────────

    private static readonly string BackupPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ToddlerLock", "registry_backup.json");

    private record BackupEntry(string KeyPath, string Name, int? OriginalDword, string? OriginalString);

    // ── Registry path constants ───────────────────────────────────────────────

    private const string KeyPoliciesSystem =
        @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string KeyStickyKeys =
        @"Control Panel\Accessibility\StickyKeys";
    private const string KeyToggleKeys =
        @"Control Panel\Accessibility\ToggleKeys";
    private const string KeyKeyboardResponse =
        @"Control Panel\Accessibility\Keyboard Response";
    private const string KeyPrecisionTouchpad =
        @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
    private const string KeyNotifications =
        @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";
    private const string KeyGameConfigStore =
        @"System\GameConfigStore";

    // ── State ─────────────────────────────────────────────────────────────────

    private readonly Dictionary<(string key, string name), object?> _originals = [];
    private bool _applied;
    private bool _disposed;

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>
    /// Call at startup. Recovers any leftover state from a previous crash,
    /// then subscribes to session events.
    /// </summary>
    public void Initialize()
    {
        RestoreFromDiskIfNeeded();
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    /// <summary>Apply all patches. Called on Lock().</summary>
    public void Apply()
    {
        if (_applied) return;
        _applied = true;

        SetHkcu(KeyPoliciesSystem,  "DisableLockWorkstation",           1);
        SetHkcu(KeyPoliciesSystem,  "DisableTaskMgr",                   1); // block Task Manager after Ctrl+Alt+Del
        SetHkcu(KeyStickyKeys,      "Flags",                            "506");
        SetHkcu(KeyToggleKeys,      "Flags",                            "58");
        SetHkcu(KeyKeyboardResponse,"Flags",                            "122");
        SetHkcu(KeyPrecisionTouchpad,"TouchGestureSetting",             0);
        SetHkcu(KeyNotifications,   "NOC_GLOBAL_SETTING_TOASTS_ENABLED",0);
        SetHkcu(KeyGameConfigStore, "GameDVR_Enabled",                  0); // prevent Win+G Game Bar overlay
    }

    /// <summary>
    /// Restore all patched values. Safe to call from any thread (registry
    /// writes don't require the UI thread). Called on Unlock(), on
    /// CtrlAltDeleteDetected (synchronously from hook thread), and on SessionLock.
    /// </summary>
    public void Restore()
    {
        if (!_applied) return;
        _applied = false;

        foreach (var ((keyPath, name), originalValue) in _originals)
        {
            try
            {
                EnsureWriteAccess(keyPath);
                using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
                if (key == null) continue;

                if (originalValue == null)
                    key.DeleteValue(name, throwOnMissingValue: false);
                else
                    key.SetValue(name, originalValue);
            }
            catch { }
        }
        _originals.Clear();
        DeleteDiskBackup();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        Restore();
    }

    // ── Session monitoring ────────────────────────────────────────────────────

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock:
                // Screen locked — restore so the locked session is properly secured.
                // If DisableLockWorkstation was working, this fires via Ctrl+Alt+Del → Lock
                // or timeout. Restore immediately (this runs on a background thread — OK).
                Restore();
                break;

            case SessionSwitchReason.SessionUnlock:
                // User returned — re-apply protection if the app is still locked
                // (App.cs checks _locked before calling this, but Apply() guards itself)
                Apply();
                break;
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private void SetHkcu(string keyPath, string name, object newValue)
    {
        try
        {
            EnsureWriteAccess(keyPath);

            using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
            if (key == null) return;

            var original = key.GetValue(name);
            _originals[(keyPath, name)] = original;

            // Persist to disk BEFORE writing so a hard-kill can still restore
            PersistToDisk();

            var kind = newValue is int or uint
                ? RegistryValueKind.DWord
                : RegistryValueKind.String;
            key.SetValue(name, newValue, kind);
        }
        catch { }
    }

    private static void EnsureWriteAccess(string keyPath)
    {
        try
        {
            // Test write access cheaply
            using var testKey = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            if (testKey != null) return;

            // Can't write — fix ACL (we have admin from manifest)
            using var readKey = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
            if (readKey == null) return;

            var acl  = readKey.GetAccessControl();
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
            var rule = new System.Security.AccessControl.RegistryAccessRule(
                user,
                System.Security.AccessControl.RegistryRights.FullControl,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit,
                System.Security.AccessControl.PropagationFlags.None,
                System.Security.AccessControl.AccessControlType.Allow);
            acl.AddAccessRule(rule);
            readKey.SetAccessControl(acl);
        }
        catch { }
    }

    // ── Disk persistence ──────────────────────────────────────────────────────

    private void PersistToDisk()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BackupPath)!);
            var entries = _originals.Select(kvp => new BackupEntry(
                kvp.Key.key,
                kvp.Key.name,
                kvp.Value is int i ? i : null,
                kvp.Value is string s ? s : null)).ToList();
            File.WriteAllText(BackupPath, JsonSerializer.Serialize(entries));
        }
        catch { }
    }

    private static void RestoreFromDiskIfNeeded()
    {
        if (!File.Exists(BackupPath)) return;

        try
        {
            var entries = JsonSerializer.Deserialize<List<BackupEntry>>(File.ReadAllText(BackupPath));
            if (entries == null) return;

            foreach (var entry in entries)
            {
                try
                {
                    EnsureWriteAccess(entry.KeyPath);
                    using var key = Registry.CurrentUser.OpenSubKey(entry.KeyPath, writable: true);
                    if (key == null) continue;

                    if (entry.OriginalDword == null && entry.OriginalString == null)
                        key.DeleteValue(entry.Name, throwOnMissingValue: false);
                    else if (entry.OriginalDword != null)
                        key.SetValue(entry.Name, entry.OriginalDword.Value, RegistryValueKind.DWord);
                    else
                        key.SetValue(entry.Name, entry.OriginalString!, RegistryValueKind.String);
                }
                catch { }
            }
        }
        catch { }
        finally { DeleteDiskBackup(); }
    }

    private static void DeleteDiskBackup()
    {
        try { File.Delete(BackupPath); } catch { }
    }
}
