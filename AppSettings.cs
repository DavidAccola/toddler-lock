using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ToddlerLock;

/// <summary>
/// Persisted user preferences. Loaded from and saved to
/// %AppData%\ToddlerLock\settings.json.
///
/// All properties have sensible defaults so a missing or corrupt
/// settings file silently falls back to those defaults.
/// </summary>
public sealed class AppSettings
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ToddlerLock", "settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    // ── Hotkey chord ──────────────────────────────────────────────────────────
    // The chord is Modifier1 + Modifier2 + Modifier3 + TriggerKey.
    // Stored as virtual-key codes (int). Defaults = Ctrl+Shift+Alt+O.

    public bool ChordCtrl  { get; set; } = true;
    public bool ChordShift { get; set; } = true;
    public bool ChordAlt   { get; set; } = true;
    public int  ChordKey   { get; set; } = 0x4F; // 'O'

    // ── Durations ─────────────────────────────────────────────────────────────

    /// <summary>Seconds to hold the chord to lock (default 1).</summary>
    public double LockHoldSeconds   { get; set; } = 1.0;

    /// <summary>Seconds to hold the chord to unlock (default 2).</summary>
    public double UnlockHoldSeconds { get; set; } = 2.0;

    // ── Startup ───────────────────────────────────────────────────────────────

    public bool StartWithWindows { get; set; } = false;

    // ── Persistence ───────────────────────────────────────────────────────────

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts);
                if (loaded != null) return loaded;
            }
        }
        catch { /* corrupt or missing — use defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, JsonOpts));
        }
        catch { }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    /// <summary>Human-readable display string for the current chord.</summary>
    public string ChordDisplayString()
    {
        var parts = new System.Collections.Generic.List<string>();
        if (ChordCtrl)  parts.Add("Ctrl");
        if (ChordShift) parts.Add("Shift");
        if (ChordAlt)   parts.Add("Alt");
        if (ChordKey != 0) parts.Add(VkToName(ChordKey));
        return string.Join(" + ", parts);
    }

    public static string VkToName(int vk)
    {
        if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
        if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
        return vk switch
        {
            0x20 => "Space",
            0x09 => "Tab",
            0x0D => "Enter",
            0xBC => ",",
            0xBE => ".",
            0xBF => "/",
            0xBA => ";",
            0xBB => "=",
            0xBD => "-",
            _    => $"0x{vk:X2}",
        };
    }
}
