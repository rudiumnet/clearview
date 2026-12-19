using System.IO;
using System.Text.Json;
using Clearview.Models;

namespace Clearview.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string AppDataDir { get; }
    public string SettingsPath { get; }
    public string BookmarksPath { get; }
    public string SessionDir { get; }

    public AppSettings Settings { get; private set; } = new();

    public event Action? SettingsChanged;

    public SettingsService()
    {
        AppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clearview");
        SettingsPath = Path.Combine(AppDataDir, "settings.json");
        BookmarksPath = Path.Combine(AppDataDir, "bookmarks.json");
        SessionDir = Path.Combine(AppDataDir, "Session");
        Directory.CreateDirectory(AppDataDir);
    }

    public void Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded != null) Settings = Normalize(loaded);
            }
        }
        catch
        {
            // Corrupt settings should not prevent startup; fall back to defaults.
            Settings = new AppSettings();
        }
        Save(); // ensure file exists with normalized values
    }

    public void Save()
    {
        Directory.CreateDirectory(AppDataDir);
        var json = JsonSerializer.Serialize(Settings, JsonOptions);
        File.WriteAllText(SettingsPath, json);
        SettingsChanged?.Invoke();
    }

    public void Update(Action<AppSettings> mutate)
    {
        mutate(Settings);
        Settings = Normalize(Settings);
        Save();
    }

    private static AppSettings Normalize(AppSettings s)
    {
        s.Appearance.UiScale = Math.Clamp(s.Appearance.UiScale, 0.75, 1.75);
        s.Browsing.DefaultZoom = Math.Clamp(s.Browsing.DefaultZoom, 0.5, 2.5);
        if (string.IsNullOrWhiteSpace(s.Browsing.HomePage)) s.Browsing.HomePage = "clearview://newtab";
        if (string.IsNullOrWhiteSpace(s.Browsing.DefaultSearchEngine)) s.Browsing.DefaultSearchEngine = "DuckDuckGo";
        if (string.IsNullOrWhiteSpace(s.Appearance.AccentColor)) s.Appearance.AccentColor = "#4F8EF7";
        // Enforce privacy model constraints
        s.Restrictions.BlockPersistentHistory = true; // core product promise
        s.Restrictions.BlockPasswordSaving = s.Restrictions.BlockPasswordSaving || true; // always on in this version
        return s;
    }

    public static IReadOnlyList<string> SearchEngines { get; } = new[]
    {
        "DuckDuckGo",
        "Google",
        "Bing",
        "Brave Search"
    };

    public string BuildSearchUrl(string query)
    {
        var q = Uri.EscapeDataString(query);
        return Settings.Browsing.DefaultSearchEngine switch
        {
            "Google" => $"https://www.google.com/search?q={q}",
            "Bing" => $"https://www.bing.com/search?q={q}",
            "Brave Search" => $"https://search.brave.com/search?q={q}",
            _ => $"https://duckduckgo.com/?q={q}"
        };
    }
}
