using Velopack;
using Velopack.Sources;

namespace IslamicBrowser;

/// Checks for a new version in the background and applies it on next restart.
static class Updater
{
    // Where releases are published. Either a GitHub repo URL (Releases) or any web folder / local folder.
    // Override without rebuilding: set env var ISLAMIC_BROWSER_UPDATE_URL.
    const string DefaultSource = "https://github.com/advanceseoacademy/islamic-browser";

    static IUpdateSource CreateSource()
    {
        var src = Environment.GetEnvironmentVariable("ISLAMIC_BROWSER_UPDATE_URL") ?? DefaultSource;
        return src.Contains("github.com", StringComparison.OrdinalIgnoreCase)
            ? new GithubSource(src, null, false)
            : new SimpleWebSource(src);
    }

    /// Returns the new version string if an update was downloaded and is ready, else null.
    public static async Task<string?> CheckAsync()
    {
        try
        {
            var mgr = new UpdateManager(CreateSource());
            if (!mgr.IsInstalled) return null;            // running from dev folder
            var info = await mgr.CheckForUpdatesAsync();
            if (info == null) return null;
            await mgr.DownloadUpdatesAsync(info);
            _pending = (mgr, info);
            return info.TargetFullRelease.Version.ToString();
        }
        catch { return null; }                            // offline etc. — ignore silently
    }

    public static bool Ready => _pending != null;
    public static string? ReadyVersion => _pending?.Item2.TargetFullRelease.Version.ToString();

    /// For the About dialog: "dev" (not installed), "latest", "ready" (downloaded, version set), or "error".
    public static async Task<(string status, string? version)> CheckForAboutAsync()
    {
        try
        {
            if (_pending != null) return ("ready", ReadyVersion);
            var mgr = new UpdateManager(CreateSource());
            if (!mgr.IsInstalled) return ("dev", null);
            var info = await mgr.CheckForUpdatesAsync();
            if (info == null) return ("latest", null);
            await mgr.DownloadUpdatesAsync(info);
            _pending = (mgr, info);
            return ("ready", info.TargetFullRelease.Version.ToString());
        }
        catch { return ("error", null); }
    }

    static (UpdateManager, UpdateInfo)? _pending;

    /// Installs the downloaded update after the app closes, so the next launch is the new version.
    public static void ApplyOnExit()
    {
        try { if (_pending is { } p) p.Item1.WaitExitThenApplyUpdates(p.Item2.TargetFullRelease, true, false); }
        catch { }
    }

    public static void ApplyAndRestart()
    {
        if (_pending is { } p) p.Item1.ApplyUpdatesAndRestart(p.Item2);
    }
}
