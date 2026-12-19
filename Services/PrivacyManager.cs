using System.IO;
using Microsoft.Web.WebView2.Core;

namespace Clearview.Services;

/// <summary>
/// Manages the temporary browsing session. WebView2 is pointed at an isolated
/// user-data folder under the app's local data directory. The folder is deleted
/// on exit (best-effort) to satisfy the "no persistence after close" requirement.
/// Cookies/cache may exist during the session so websites function normally.
/// </summary>
public sealed class PrivacyManager
{
    private readonly SettingsService _settings;
    public string UserDataFolder { get; }

    public PrivacyManager(SettingsService settings)
    {
        _settings = settings;
        // Unique per run to avoid lock contention and to guarantee a clean slate.
        var runId = DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N")[..8];
        UserDataFolder = Path.Combine(_settings.SessionDir, runId);
        Directory.CreateDirectory(UserDataFolder);
    }

    public CoreWebView2EnvironmentOptions BuildEnvironmentOptions()
    {
        var opts = new CoreWebView2EnvironmentOptions();
        // Harden: disable autofill/password autosave features at the browser level where possible.
        // (Also enforced by settings/policy in-app.)
        opts.AreBrowserExtensionsEnabled = false;
        opts.AdditionalBrowserArguments = "--disable-features=msAutofillEdgeCoupons,msPasswordBreachDetection";
        return opts;
    }

    public async Task ClearCurrentSessionDataAsync(CoreWebView2? core)
    {
        if (core == null) return;
        try
        {
            // Clears cookies, cache, DOM storage etc for the current profile.
            await core.Profile.ClearBrowsingDataAsync();
        }
        catch
        {
            // Best effort - caller can surface status.
        }
    }

    public void CleanupOnExit()
    {
        if (!_settings.Settings.Privacy.ClearSessionOnExit) return;

        // Delete our run folder. Also sweep stale session folders from previous runs/crashes.
        TryDeleteDirectory(UserDataFolder);

        try
        {
            if (Directory.Exists(_settings.SessionDir))
            {
                foreach (var dir in Directory.EnumerateDirectories(_settings.SessionDir))
                {
                    TryDeleteDirectory(dir);
                }

                // Remove Session dir itself if empty
                if (!Directory.EnumerateFileSystemEntries(_settings.SessionDir).Any())
                    Directory.Delete(_settings.SessionDir, false);
            }
        }
        catch
        {
            // Best effort.
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Files may still be locked briefly; ignore.
        }
    }
}
