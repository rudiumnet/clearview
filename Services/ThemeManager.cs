using System.Windows;
using System.Windows.Media;
using Clearview.Models;

namespace Clearview.Services;

public sealed class ThemeManager
{
    private readonly SettingsService _settings;
    private ResourceDictionary? _activeTheme;

    public ThemeManager(SettingsService settings)
    {
        _settings = settings;
    }

    public void Apply()
    {
        var app = Application.Current;
        if (app == null) return;

        var themeName = _settings.Settings.Appearance.Theme == ThemeMode.Light ? "LightTheme" : "DarkTheme";
        var themeUri = new Uri($"Themes/{themeName}.xaml", UriKind.Relative);

        var newTheme = new ResourceDictionary { Source = themeUri };

        // Remove only theme dictionaries (keep Shared.xaml and any other resources).
        var toRemove = app.Resources.MergedDictionaries
            .Where(d =>
            {
                var src = d.Source?.OriginalString ?? string.Empty;
                return src.EndsWith("Themes/DarkTheme.xaml", StringComparison.OrdinalIgnoreCase)
                    || src.EndsWith("Themes/LightTheme.xaml", StringComparison.OrdinalIgnoreCase)
                    || src.Equals("Themes/DarkTheme.xaml", StringComparison.OrdinalIgnoreCase)
                    || src.Equals("Themes/LightTheme.xaml", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();
        foreach (var d in toRemove) app.Resources.MergedDictionaries.Remove(d);

        app.Resources.MergedDictionaries.Add(newTheme);
        _activeTheme = newTheme;

        ApplyAccent(_settings.Settings.Appearance.AccentColor);
        ApplyScale(_settings.Settings.Appearance.UiScale);
    }

    public void ApplyAccent(string hex)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            Application.Current.Resources["AccentColor"] = color;
            Application.Current.Resources["AccentBrush"] = new SolidColorBrush(color);
            // lighter hover variant
            var hover = Color.FromArgb(255,
                (byte)Math.Min(255, color.R + 25),
                (byte)Math.Min(255, color.G + 25),
                (byte)Math.Min(255, color.B + 25));
            Application.Current.Resources["AccentHoverBrush"] = new SolidColorBrush(hover);
            var soft = Color.FromArgb(50, color.R, color.G, color.B);
            Application.Current.Resources["AccentSoftBrush"] = new SolidColorBrush(soft);
        }
        catch
        {
            // ignore invalid color
        }
    }

    public void ApplyScale(double scale)
    {
        Application.Current.Resources["UiScale"] = scale;
    }
}
