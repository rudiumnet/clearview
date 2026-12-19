using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Clearview.Models;
using Clearview.Services;

namespace Clearview.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settings;
    private readonly ThemeManager _theme;
    private bool _loading;

    public SettingsWindow(SettingsService settings, ThemeManager theme, bool openAbout = false)
    {
        InitializeComponent();
        _settings = settings;
        _theme = theme;
        LoadValues();

        if (openAbout)
        {
            NavList.SelectedIndex = 4;
        }
    }

    private void LoadValues()
    {
        _loading = true;
        var s = _settings.Settings;

        // Appearance
        foreach (var item in ThemeCombo.Items.OfType<ComboBoxItem>())
            item.IsSelected = string.Equals(item.Tag?.ToString(), s.Appearance.Theme.ToString(), StringComparison.OrdinalIgnoreCase);

        SelectAccent(s.Appearance.AccentColor);
        ScaleSlider.Value = s.Appearance.UiScale;
        ScaleValueText.Text = $"{Math.Round(s.Appearance.UiScale * 100)}%";

        // Browsing
        SearchEngineCombo.Items.Clear();
        foreach (var engine in SettingsService.SearchEngines)
            SearchEngineCombo.Items.Add(engine);
        SearchEngineCombo.SelectedItem = s.Browsing.DefaultSearchEngine;
        if (SearchEngineCombo.SelectedItem == null) SearchEngineCombo.SelectedIndex = 0;

        HomePageBox.Text = s.Browsing.HomePage;

        foreach (var item in StartupCombo.Items.OfType<ComboBoxItem>())
            item.IsSelected = string.Equals(item.Tag?.ToString(), s.Browsing.StartupBehavior.ToString(), StringComparison.OrdinalIgnoreCase);

        ZoomSlider.Value = s.Browsing.DefaultZoom;
        ZoomValueText.Text = $"{Math.Round(s.Browsing.DefaultZoom * 100)}%";

        // Privacy
        ClearOnExitCheck.IsChecked = s.Privacy.ClearSessionOnExit;
        AllowCookiesSessionCheck.IsChecked = s.Privacy.AllowCookiesDuringSession;
        BlockThirdPartyCookiesCheck.IsChecked = s.Privacy.BlockThirdPartyCookies;

        // Restrictions
        BlockDownloadsCheck.IsChecked = s.Restrictions.BlockDownloads;
        BlockPasswordsCheck.IsChecked = true;
        BlockDevToolsCheck.IsChecked = s.Restrictions.BlockDevTools;
        BlockExtensionsCheck.IsChecked = true;
        BlockContextMenuCheck.IsChecked = s.Restrictions.BlockContextMenu;
        BlockConfigPagesCheck.IsChecked = s.Restrictions.BlockConfigPages;
        BlockPersistentCookiesCheck.IsChecked = true;
        BlockPersistentHistoryCheck.IsChecked = true;

        // About
        var asm = Assembly.GetExecutingAssembly();
        var infoVersion = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";
        var version = asm.GetName().Version?.ToString() ?? "1.0.0.0";
        VersionText.Text = infoVersion;
        BuildText.Text = $"{version} ({(Environment.Is64BitProcess ? "x64" : "x86")})";
        PlatformText.Text = $"{Environment.OSVersion.VersionString} / .NET {Environment.Version}";
        DataPathText.Text = _settings.AppDataDir;
        EngineText.Text = "Microsoft Edge WebView2 (Chromium-based)";

        try
        {
            var webViewVersion = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
            EngineText.Text = $"Microsoft Edge WebView2 (Chromium-based) - Runtime {webViewVersion}";
        }
        catch
        {
            // keep default
        }

        _loading = false;
    }

    private void SelectAccent(string accent)
    {
        var map = new Dictionary<string, RadioButton>(StringComparer.OrdinalIgnoreCase)
        {
            ["#4F8EF7"] = AccentBlue,
            ["#3FB8A4"] = AccentTeal,
            ["#8B7CF6"] = AccentViolet,
            ["#E2A04A"] = AccentAmber,
            ["#D96C8A"] = AccentRose,
        };
        if (map.TryGetValue(accent, out var rb))
            rb.IsChecked = true;
        else
            AccentBlue.IsChecked = true;
    }

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AppearanceSection == null) return; // init
        var tag = (NavList.SelectedItem as ListBoxItem)?.Tag?.ToString();
        AppearanceSection.Visibility = tag == "Appearance" ? Visibility.Visible : Visibility.Collapsed;
        BrowsingSection.Visibility = tag == "Browsing" ? Visibility.Visible : Visibility.Collapsed;
        PrivacySection.Visibility = tag == "Privacy" ? Visibility.Visible : Visibility.Collapsed;
        RestrictionsSection.Visibility = tag == "Restrictions" ? Visibility.Visible : Visibility.Collapsed;
        AboutSection.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ThemeCombo.SelectedItem is ComboBoxItem item)
        {
            var mode = string.Equals(item.Tag?.ToString(), "Light", StringComparison.OrdinalIgnoreCase) ? ThemeMode.Light : ThemeMode.Dark;
            _settings.Update(s => s.Appearance.Theme = mode);
            _theme.Apply();
        }
    }

    private void Accent_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is RadioButton rb && rb.Tag is string hex)
        {
            _settings.Update(s => s.Appearance.AccentColor = hex);
            _theme.ApplyAccent(hex);
        }
    }

    private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ScaleValueText == null) return;
        ScaleValueText.Text = $"{Math.Round(ScaleSlider.Value * 100)}%";
        if (_loading) return;
        _settings.Update(s => s.Appearance.UiScale = Math.Round(ScaleSlider.Value, 2));
        Application.Current.Resources["UiScale"] = _settings.Settings.Appearance.UiScale;
    }

    private void ResetScale_Click(object sender, RoutedEventArgs e) => ScaleSlider.Value = 1.0;

    private void SearchEngineCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (SearchEngineCombo.SelectedItem is string engine)
        {
            _settings.Update(s => s.Browsing.DefaultSearchEngine = engine);
        }
    }

    private void HomePageBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var value = HomePageBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(value)) value = "clearview://newtab";
        _settings.Update(s => s.Browsing.HomePage = value);
        HomePageBox.Text = _settings.Settings.Browsing.HomePage;
    }

    private void StartupCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (StartupCombo.SelectedItem is ComboBoxItem item)
        {
            var val = string.Equals(item.Tag?.ToString(), "HomePage", StringComparison.OrdinalIgnoreCase)
                ? StartupBehavior.HomePage : StartupBehavior.NewTab;
            _settings.Update(s => s.Browsing.StartupBehavior = val);
        }
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ZoomValueText == null) return;
        ZoomValueText.Text = $"{Math.Round(ZoomSlider.Value * 100)}%";
        if (_loading) return;
        _settings.Update(s => s.Browsing.DefaultZoom = Math.Round(ZoomSlider.Value, 2));
    }

    private void ResetZoom_Click(object sender, RoutedEventArgs e) => ZoomSlider.Value = 1.0;

    private void PrivacyToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Update(s =>
        {
            s.Privacy.ClearSessionOnExit = ClearOnExitCheck.IsChecked == true;
            s.Privacy.AllowCookiesDuringSession = AllowCookiesSessionCheck.IsChecked == true;
            s.Privacy.BlockThirdPartyCookies = BlockThirdPartyCookiesCheck.IsChecked == true;
        });
    }

    private async void ClearSessionData_Click(object sender, RoutedEventArgs e)
    {
        if (Owner is MainWindow mw)
        {
            // Use main window's command by invoking via reflection-safe call isn't needed; just call method pattern.
        }
        // We clear via the active profile in the main window's WebView; easiest to signal through a message.
        // Instead, directly clear using the current app's profile by creating a temporary WebView2 is overkill.
        // The main window exposes the actual clearing; call through Owner.
        if (Owner is MainWindow main)
        {
            var method = main.GetType().GetMethod("ClearSessionDataFromSettings", BindingFlags.Instance | BindingFlags.NonPublic);
            if (method != null)
            {
                var task = method.Invoke(main, null) as Task;
                if (task != null) await task;
                PrivacyStatusText.Text = "Session data cleared.";
                return;
            }
        }
        PrivacyStatusText.Text = "Could not clear session data from this context.";
    }

    private void RestrictionToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Update(s =>
        {
            s.Restrictions.BlockDownloads = BlockDownloadsCheck.IsChecked == true;
            s.Restrictions.BlockDevTools = BlockDevToolsCheck.IsChecked == true;
            s.Restrictions.BlockContextMenu = BlockContextMenuCheck.IsChecked == true;
            s.Restrictions.BlockConfigPages = BlockConfigPagesCheck.IsChecked == true;
            // enforced ones remain true via Normalize()
        });
    }
}

