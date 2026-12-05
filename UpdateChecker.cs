using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace ToddlerLock;

/// <summary>
/// Checks GitHub releases for a newer version of ToddlerLock.
/// Never throws — all network errors return null silently.
/// </summary>
public static class UpdateChecker
{
    private const string ReleasesApiUrl  = "https://api.github.com/repos/DavidAccola/toddler-lock/releases/latest";
    private const string ReleasesPageUrl = "https://github.com/DavidAccola/toddler-lock/releases/latest";

    // Static singleton — HttpClient is intended to be long-lived. Creating one
    // per call holds sockets in TIME_WAIT and can exhaust the connection pool.
    private static readonly HttpClient _http = new()
    {
        DefaultRequestHeaders = { { "User-Agent", "ToddlerLock-UpdateChecker" } },
        Timeout = TimeSpan.FromSeconds(5),
    };

    /// <summary>
    /// Checks GitHub for a newer version with a hard timeout.
    /// Returns the new version string (e.g. "1.1.0") if one is available, null otherwise.
    /// </summary>
    public static async Task<string?> CheckWithTimeoutAsync(TimeSpan timeout)
    {
        try
        {
            var current = GetCurrentVersion();
            if (current == null) return null;

            using var cts = new System.Threading.CancellationTokenSource(timeout);
            var json = await _http.GetStringAsync(ReleasesApiUrl, cts.Token);
            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty("tag_name", out var tagEl)) return null;
            var tag = tagEl.GetString()?.TrimStart('v');
            if (tag == null) return null;

            if (!Version.TryParse(tag, out var latest)) return null;
            if (latest <= current) return null;

            return tag;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Opens the GitHub releases page in the default browser.</summary>
    public static void OpenReleasesPage()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName        = ReleasesPageUrl,
            UseShellExecute = true,
        });
    }

    private static Version? GetCurrentVersion()
    {
        var v = Assembly.GetEntryAssembly()?.GetName().Version;
        return v == null ? null : new Version(v.Major, v.Minor, v.Build);
    }
}
