using Microsoft.Win32;

namespace ToddlerLock;

/// <summary>
/// Manages the "Start with Windows" preference by reading and writing
/// HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
/// No elevation needed — HKCU\Run is always writable by the current user.
/// </summary>
internal static class StartupManager
{
    private const string RunKey   = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ToddlerLock";

    /// <summary>Returns true if ToddlerLock is registered to start with Windows.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            return key?.GetValue(ValueName) != null;
        }
        catch { return false; }
    }

    /// <summary>Enable or disable start-with-Windows.</summary>
    public static void SetEnabled(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;

            if (enable)
            {
                // Use the path of the currently running executable
                var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                if (exePath != null)
                    key.SetValue(ValueName, $"\"{exePath}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch { }
    }
}
