namespace Clearview.Models;

public enum ThemeMode
{
    Dark,
    Light
}

public enum StartupBehavior
{
    HomePage,
    NewTab
}

public sealed class AppSettings
{
    public AppearanceSettings Appearance { get; set; } = new();
    public BrowsingSettings Browsing { get; set; } = new();
    public PrivacySettings Privacy { get; set; } = new();
    public RestrictionSettings Restrictions { get; set; } = new();
}

public sealed class AppearanceSettings
{
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;
    public string AccentColor { get; set; } = "#4F8EF7"; // Clearview blue
    public double UiScale { get; set; } = 1.0;
}

public sealed class BrowsingSettings
{
    public string DefaultSearchEngine { get; set; } = "DuckDuckGo";
    public string HomePage { get; set; } = "clearview://newtab";
    public StartupBehavior StartupBehavior { get; set; } = StartupBehavior.NewTab;
    public double DefaultZoom { get; set; } = 1.0;
}

public sealed class PrivacySettings
{
    public bool ClearSessionOnExit { get; set; } = true;
    public bool AllowCookiesDuringSession { get; set; } = true;
    public bool BlockThirdPartyCookies { get; set; } = true;
}

public sealed class RestrictionSettings
{
    public bool BlockDownloads { get; set; } = false;
    public bool BlockPasswordSaving { get; set; } = true;
    public bool BlockDevTools { get; set; } = true;
    public bool BlockExtensions { get; set; } = true;
    public bool BlockContextMenu { get; set; } = false;
    public bool BlockConfigPages { get; set; } = false;
    public bool BlockPersistentCookies { get; set; } = true;
    public bool BlockPersistentHistory { get; set; } = true;
}
