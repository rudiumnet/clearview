using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Clearview.Core;
using Clearview.Models;
using Clearview.Views;

namespace Clearview;

public partial class MainWindow
{
    // ---------------------- UI event handlers ----------------------

    private void NewTab_Click(object sender, RoutedEventArgs e) => CreateTab("clearview://newtab");

    private void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (GetTabFromSender(sender) is BrowserTab tab)
            CloseTab(tab);
    }

    private void Tab_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) return;
        if (GetTabFromSender(sender) is BrowserTab tab)
            ActivateTab(tab);
    }

    private void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        // Middle click closes tab
        if (e.ChangedButton == MouseButton.Middle && GetTabFromSender(sender) is BrowserTab tab)
        {
            CloseTab(tab);
            e.Handled = true;
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e) => GoBack();
    private void Forward_Click(object sender, RoutedEventArgs e) => GoForward();
    private void Reload_Click(object sender, RoutedEventArgs e) => Reload();
    private void Home_Click(object sender, RoutedEventArgs e) => NavigateActive(_settings.Settings.Browsing.HomePage);

    private void GoBack()
    {
        if (_activeTab?.WebView.CoreWebView2?.CanGoBack == true)
            _activeTab.WebView.CoreWebView2.GoBack();
    }

    private void GoForward()
    {
        if (_activeTab?.WebView.CoreWebView2?.CanGoForward == true)
            _activeTab.WebView.CoreWebView2.GoForward();
    }

    private void Reload()
    {
        if (_activeTab == null) return;
        if (_activeTab.SourceUrl.StartsWith("clearview://", StringComparison.OrdinalIgnoreCase))
        {
            LoadInternalPage(_activeTab, _activeTab.SourceUrl);
            return;
        }
        _activeTab.WebView.CoreWebView2?.Reload();
    }

    private void NavigateActive(string input)
    {
        if (_activeTab == null) return;
        Navigate(_activeTab, input);
    }

    private void AddressBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var text = AddressBox.Text?.Trim();
            if (!string.IsNullOrEmpty(text))
            {
                NavigateActive(text);
                // Move focus to web content
                _activeTab?.WebView.Focus();
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            // Restore current address
            if (_activeTab != null) AddressBox.Text = _activeTab.Address;
            _activeTab?.WebView.Focus();
            e.Handled = true;
        }
    }

    private void AddressBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        AddressBox.Dispatcher.BeginInvoke(() => AddressBox.SelectAll());
    }

    private void AddressBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_activeTab != null && !_suppressAddressSync)
            AddressBox.Text = DisplayAddress(_activeTab.Address);
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettingsWindow();

    private void BookmarksButton_Click(object sender, RoutedEventArgs e) => OpenBookmarksWindow();

    private void BookmarkStar_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == null) return;
        var url = _activeTab.SourceUrl;
        if (string.IsNullOrWhiteSpace(url) || url.StartsWith("clearview://", StringComparison.OrdinalIgnoreCase)) return;

        if (_bookmarks.IsBookmarked(url))
        {
            _bookmarks.RemoveByUrl(url);
            SetStatus($"Removed bookmark: {_activeTab.Title}");
        }
        else
        {
            _bookmarks.Add(_activeTab.Title, url);
            SetStatus($"Bookmarked: {_activeTab.Title}");
        }
        RefreshBookmarkStar();
    }

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();

        menu.Items.Add(MakeMenuItem("New tab", (_, _) => CreateTab("clearview://newtab"), "Ctrl+T"));
        menu.Items.Add(MakeMenuItem("New window", (_, _) => OpenNewWindow(), null));
        menu.Items.Add(new Separator());

        var bm = MakeMenuItem("Bookmark this page", (_, _) => BookmarkStar_Click(sender, e), null);
        menu.Items.Add(bm);
        menu.Items.Add(MakeMenuItem("Bookmarks", (_, _) => OpenBookmarksWindow(), null));
        menu.Items.Add(MakeMenuItem("Link Collector", (_, _) => ToggleLinksPanel(), "Ctrl+Shift+L"));
        menu.Items.Add(new Separator());

        menu.Items.Add(MakeMenuItem("Find on page", (_, _) => ShowFind(), "Ctrl+F"));
        menu.Items.Add(MakeMenuItem("Zoom in", (_, _) => ZoomIn(), "Ctrl++"));
        menu.Items.Add(MakeMenuItem("Zoom out", (_, _) => ZoomOut(), "Ctrl+-"));
        menu.Items.Add(MakeMenuItem("Reset zoom", (_, _) => ResetZoom(), "Ctrl+0"));
        menu.Items.Add(new Separator());

        menu.Items.Add(MakeMenuItem("Clear session data", async (_, _) => await ClearSessionDataAsync(), null));
        menu.Items.Add(MakeMenuItem("Settings", (_, _) => OpenSettingsWindow(), null));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeMenuItem("About Clearview", (_, _) => OpenAbout(), null));
        menu.Items.Add(MakeMenuItem("Exit", (_, _) => Close(), null));

        menu.PlacementTarget = MenuButton;
        menu.IsOpen = true;
    }

    private static MenuItem MakeMenuItem(string header, RoutedEventHandler click, string? gesture)
    {
        var item = new MenuItem { Header = header };
        if (!string.IsNullOrWhiteSpace(gesture))
            item.InputGestureText = gesture;
        item.Click += click;
        return item;
    }

    private void OpenNewWindow()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not open a new window: " + ex.Message, "Clearview", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenSettingsWindow()
    {
        if (_settings.Settings.Restrictions.BlockConfigPages)
        {
            MessageBox.Show("Settings are disabled by Clearview restrictions.", "Clearview",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var win = new SettingsWindow(_settings, _theme) { Owner = this };
        win.ShowDialog();
        // Apply after close (settings are saved by the window)
        ApplySettingsToAllTabs();
        RefreshNewTabIfActive();
        RefreshBookmarkStar();
    }

    private void OpenBookmarksWindow()
    {
        var win = new BookmarksWindow(_bookmarks) { Owner = this };
        win.NavigateRequested += url =>
        {
            NavigateActive(url);
        };
        win.ShowDialog();
        RefreshBookmarkStar();
        RefreshNewTabIfActive();
    }

    private void OpenAbout()
    {
        if (_settings.Settings.Restrictions.BlockConfigPages)
        {
            MessageBox.Show("Settings are disabled by Clearview restrictions.", "Clearview",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var win = new SettingsWindow(_settings, _theme, openAbout: true) { Owner = this };
        win.ShowDialog();
        ApplySettingsToAllTabs();
        RefreshNewTabIfActive();
    }

    private void RefreshNewTabIfActive()
    {
        if (_activeTab != null && _activeTab.SourceUrl.StartsWith("clearview://newtab", StringComparison.OrdinalIgnoreCase))
            LoadInternalPage(_activeTab, "clearview://newtab");
    }

    private void ShowFind()
    {
        // WebView2 has built-in find; expose via Ctrl+F accelerator (default). We trigger by sending the command.
        // WebView2 shows its own find UI when enabled; alternatively use script.
        if (_activeTab?.WebView.CoreWebView2 == null) return;
        try
        {
            // Use the browser's built-in find dialog.
            _activeTab.WebView.CoreWebView2.ExecuteScriptAsync("window.find()");
        }
        catch { }
    }

    // ---------------------- Zoom ----------------------

    private void ZoomIn() => SetZoom((_activeTab?.WebView.ZoomFactor ?? 1.0) + 0.1);
    private void ZoomOut() => SetZoom((_activeTab?.WebView.ZoomFactor ?? 1.0) - 0.1);
    private void ResetZoom() => SetZoom(_settings.Settings.Browsing.DefaultZoom);

    private void SetZoom(double factor)
    {
        if (_activeTab == null) return;
        factor = Math.Clamp(factor, 0.25, 5.0);
        _activeTab.WebView.ZoomFactor = factor;
        SetStatus($"Zoom: {Math.Round(factor * 100)}%");
    }

    // ---------------------- Link collector panel ----------------------

    private void LinksPanelToggle_Changed(object sender, RoutedEventArgs e)
    {
        LinkCollectorPanel.Visibility = LinksPanelToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CloseLinksPanel_Click(object sender, RoutedEventArgs e)
    {
        LinksPanelToggle.IsChecked = false;
    }

    private void ToggleLinksPanel()
    {
        LinksPanelToggle.IsChecked = LinksPanelToggle.IsChecked != true;
    }

    private void Collector_Changed()
    {
        Dispatcher.Invoke(() =>
        {
            LinksListBox.Items.Refresh();
            UpdateLinksEmptyState();
            // If new tab is showing, refresh its recent links
            // (lightweight: only when active)
            if (_activeTab != null && _activeTab.SourceUrl.Equals("clearview://newtab", StringComparison.OrdinalIgnoreCase))
            {
                // Don't hard-refresh to avoid disrupting typing; the page will show links on next open.
            }
        });
    }

    private void UpdateLinksEmptyState()
    {
        LinksEmptyHint.Visibility = _collector.Links.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CollectedLink_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is CollectedLink link)
        {
            NavigateActive(link.Url);
        }
    }

    private void RemoveCollectedLink_Click(object sender, RoutedEventArgs e)
    {
        if (GetTabFromSender(sender) is not null) { }
        if (sender is FrameworkElement fe && fe.Tag is CollectedLink link)
        {
            _collector.Remove(link);
            SetStatus("Link removed.");
        }
    }

    private void AddManualLink_Click(object sender, RoutedEventArgs e)
    {
        // "Add" saves the currently selected site. If the user typed a URL manually,
        // that input takes priority.
        var manual = ManualLinkBox.Text?.Trim();
        string? url = null;
        string? title = null;

        if (!string.IsNullOrWhiteSpace(manual))
        {
            url = manual;
            title = manual;
        }
        else if (_activeTab != null && IsCollectableUrl(_activeTab.SourceUrl))
        {
            url = _activeTab.SourceUrl;
            title = _activeTab.Title;
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            SetStatus("Open a website to save it, or paste a URL.");
            return;
        }

        var ok = _collector.AddManual(title ?? url, url);
        if (ok)
        {
            ManualLinkBox.Text = string.Empty;
            SetStatus("Link added.");
        }
        else
        {
            SetStatus("Could not add link. It may already be in the collection or the URL is invalid.");
        }
    }

    private static bool IsCollectableUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private void CopyLinks_Click(object sender, RoutedEventArgs e)
    {
        var text = _collector.ExportClipboard();
        if (string.IsNullOrWhiteSpace(text))
        {
            SetStatus("No links to copy.");
            return;
        }
        Clipboard.SetText(text);
        SetStatus("Links copied to clipboard.");
    }

    private void ExportTxt_Click(object sender, RoutedEventArgs e) => ExportLinks("txt");
    private void ExportCsv_Click(object sender, RoutedEventArgs e) => ExportLinks("csv");

    private void ExportLinks(string format)
    {
        if (_collector.Links.Count == 0)
        {
            SetStatus("No links to export.");
            return;
        }

        var ext = format.ToLowerInvariant();
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export collected links - Clearview",
            FileName = $"clearview-links-{DateTime.Now:yyyyMMdd-HHmmss}.{ext}",
            Filter = ext == "csv" ? "CSV files (*.csv)|*.csv|All files (*.*)|*.*" : "Text files (*.txt)|*.txt|All files (*.*)|*.*",
            DefaultExt = "." + ext,
            OverwritePrompt = true,
            AddExtension = true
        };
        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                _collector.ExportToFile(dlg.FileName, ext);
                SetStatus($"Exported {_collector.Links.Count} link(s) to {System.IO.Path.GetFileName(dlg.FileName)}.");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not export links: " + ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ClearLinks_Click(object sender, RoutedEventArgs e)
    {
        if (_collector.Links.Count == 0) { SetStatus("Collection is already empty."); return; }
        var result = MessageBox.Show("Clear all collected links for this session?", "Clear links",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            _collector.Clear();
            SetStatus("Collected links cleared.");
        }
    }

    private void SetStatus(string message)
    {
        LinksStatusText.Text = message;
    }

    // ---------------------- Session / privacy ----------------------

    private async Task ClearSessionDataAsync()
    {
        var result = MessageBox.Show(
            "Clear this session's browsing data (cookies, cache, site data) now?\n\nOpen tabs will remain, but sites may sign you out.",
            "Clear session data",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        await ClearSessionDataCoreAsync();
        SetStatus("Session browsing data cleared.");
        MessageBox.Show("Session browsing data was cleared.", "Clearview", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    internal async Task ClearSessionDataFromSettings()
    {
        await ClearSessionDataCoreAsync();
    }

    private async Task ClearSessionDataCoreAsync()
    {
        var core = _activeTab?.WebView.CoreWebView2;
        if (core != null)
        {
            await _privacy.ClearCurrentSessionDataAsync(core);
        }
    }

    // ---------------------- Chrome / state updates ----------------------

    private void UpdateChromeForActiveTab()
    {
        if (_activeTab == null) return;

        _suppressAddressSync = true;
        AddressBox.Text = DisplayAddress(_activeTab.Address);
        _suppressAddressSync = false;

        UpdateWindowTitle();
        UpdateSecurityIcon(_activeTab);
        UpdateNavButtons();
        RefreshBookmarkStar();

        LoadingBar.Visibility = _activeTab.IsLoading ? Visibility.Visible : Visibility.Collapsed;
        if (_activeTab.IsLoading) LoadingBar.IsIndeterminate = true;
    }

    private static string DisplayAddress(string address)
    {
        if (string.IsNullOrWhiteSpace(address)) return "clearview://newtab";
        if (address.Equals("clearview://newtab", StringComparison.OrdinalIgnoreCase)) return "";
        return address;
    }

    private void UpdateWindowTitle()
    {
        var title = _activeTab?.Title;
        if (string.IsNullOrWhiteSpace(title) || title == "New Tab")
            Title = "Clearview";
        else
            Title = $"{title} - Clearview";
    }

    private void UpdateSecurityIcon(BrowserTab tab)
    {
        if (tab.SourceUrl.StartsWith("clearview://", StringComparison.OrdinalIgnoreCase))
        {
            SecurityIcon.Text = (string)FindResource("IconShield");
            SecurityIcon.Foreground = (Brush)FindResource("AccentBrush");
            SecurityIcon.ToolTip = "Clearview internal page";
            return;
        }

        if (tab.IsSecure)
        {
            SecurityIcon.Text = (string)FindResource("IconLock");
            SecurityIcon.Foreground = (Brush)FindResource("SuccessBrush");
            SecurityIcon.ToolTip = tab.SecurityStatus;
        }
        else
        {
            SecurityIcon.Text = (string)FindResource("IconUnlock");
            SecurityIcon.Foreground = (Brush)FindResource("WarningBrush");
            SecurityIcon.ToolTip = tab.SecurityStatus + " — do not enter sensitive information on this page.";
        }
    }

    private void UpdateNavButtons()
    {
        BackButton.IsEnabled = _activeTab?.CanGoBack == true;
        ForwardButton.IsEnabled = _activeTab?.CanGoForward == true;
    }

    private void RefreshBookmarkStar()
    {
        if (_activeTab == null) return;
        var url = _activeTab.SourceUrl;
        var canBookmark = !string.IsNullOrWhiteSpace(url) && !url.StartsWith("clearview://", StringComparison.OrdinalIgnoreCase)
                          && (url.StartsWith("http://") || url.StartsWith("https://"));
        BookmarkStarButton.IsEnabled = canBookmark;

        if (canBookmark && _bookmarks.IsBookmarked(url))
        {
            BookmarkStarButton.Content = (string)FindResource("IconBookmarkFilled");
            BookmarkStarButton.Foreground = (Brush)FindResource("AccentBrush");
            BookmarkStarButton.ToolTip = "Remove bookmark";
        }
        else
        {
            BookmarkStarButton.Content = (string)FindResource("IconBookmark");
            BookmarkStarButton.ClearValue(ForegroundProperty);
            BookmarkStarButton.ToolTip = "Bookmark this page";
        }
    }

    private void ApplySettingsToAllTabs()
    {
        ApplyUiScale();
        var zoom = _settings.Settings.Browsing.DefaultZoom;
        var r = _settings.Settings.Restrictions;
        foreach (var tab in _tabs)
        {
            try
            {
                tab.WebView.ZoomFactor = Math.Clamp(zoom, 0.25, 5.0);
                if (tab.WebView.CoreWebView2 != null)
                {
                    tab.WebView.CoreWebView2.Settings.AreDevToolsEnabled = !r.BlockDevTools;
                    tab.WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = !r.BlockContextMenu;
                    tab.WebView.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
                    tab.WebView.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
                }
                tab.WebView.DefaultBackgroundColor = _settings.Settings.Appearance.Theme == ThemeMode.Dark
                    ? System.Drawing.Color.FromArgb(20, 23, 28)
                    : System.Drawing.Color.FromArgb(245, 246, 248);
            }
            catch { }
        }
    }

    private void ApplyUiScale()
    {
        // LayoutTransform is bound to DynamicResource UiScale; update resource.
        Resources["UiScale"] = _settings.Settings.Appearance.UiScale;
        // Also set on app resources for new windows
        Application.Current.Resources["UiScale"] = _settings.Settings.Appearance.UiScale;
    }

    private void Settings_Changed()
    {
        Dispatcher.Invoke(ApplySettingsToAllTabs);
    }

    // ---------------------- Fullscreen ----------------------

    private void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;
        if (_isFullscreen)
        {
            _restoreWindowState = WindowState;
            _restoreWindowStyle = WindowStyle;
            _restoreResizeMode = ResizeMode;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            // Manual maximize to cover taskbar
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Left = SystemParameters.WorkArea.Left;
            Top = SystemParameters.WorkArea.Top;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            // Actually use true fullscreen bounds
            Left = 0; Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;

            FullscreenHint.Visibility = Visibility.Visible;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, _) => { FullscreenHint.Visibility = Visibility.Collapsed; timer.Stop(); };
            timer.Start();
        }
        else
        {
            WindowStyle = _restoreWindowStyle;
            ResizeMode = _restoreResizeMode;
            WindowState = _restoreWindowState;
            if (WindowState == WindowState.Maximized)
            {
                // restore to normal bounds then maximize
                WindowState = WindowState.Normal;
                WindowState = WindowState.Maximized;
            }
            FullscreenHint.Visibility = Visibility.Collapsed;
        }
        UpdateFullscreenChrome();
    }

    private void UpdateFullscreenChrome()
    {
        // Hide tab strip and nav when in HTML fullscreen (video fullscreen) or our fullscreen mode.
        bool htmlFullscreen = _activeTab?.WebView.CoreWebView2?.ContainsFullScreenElement == true;
        bool hideChrome = _isFullscreen || htmlFullscreen;

        // Row 0 = tab strip, Row 1 = nav, Row 2 = loading
        // We hide by collapsing the top chrome container visuals.
        var tabStrip = (UIElement)((Grid)Content).Children[0];
        var navBar = (UIElement)((Grid)Content).Children[1];
        tabStrip.Visibility = hideChrome ? Visibility.Collapsed : Visibility.Visible;
        navBar.Visibility = hideChrome ? Visibility.Collapsed : Visibility.Visible;
        LoadingBar.Visibility = (hideChrome || _activeTab?.IsLoading != true) ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---------------------- Keyboard shortcuts ----------------------

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;
        if (HandleShortcutKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
            e.Handled = true;
    }

    private bool HandleShortcutKey(Key key, ModifierKeys modifiers)
    {
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control);
        bool alt = modifiers.HasFlag(ModifierKeys.Alt);
        bool shift = modifiers.HasFlag(ModifierKeys.Shift);

        // Ctrl+L - focus address bar
        if (ctrl && !shift && !alt && key == Key.L)
        {
            AddressBox.Focus();
            AddressBox.SelectAll();
            return true;
        }

        // Ctrl+T - new tab
        if (ctrl && !shift && !alt && key == Key.T)
        {
            CreateTab("clearview://newtab");
            AddressBox.Focus();
            AddressBox.SelectAll();
            return true;
        }

        // Ctrl+W - close tab
        if (ctrl && !shift && !alt && key == Key.W)
        {
            if (_activeTab != null) CloseTab(_activeTab);
            return true;
        }

        // Ctrl+R or F5 - reload
        if ((ctrl && !shift && !alt && key == Key.R) || (!ctrl && !alt && !shift && key == Key.F5))
        {
            Reload();
            return true;
        }

        // Alt+Left / Alt+Right
        if (alt && !ctrl && !shift && key == Key.Left)
        {
            GoBack();
            return true;
        }
        if (alt && !ctrl && !shift && key == Key.Right)
        {
            GoForward();
            return true;
        }

        // Ctrl+Shift+L - Link Collector
        if (ctrl && shift && !alt && key == Key.L)
        {
            ToggleLinksPanel();
            return true;
        }

        // F11 - fullscreen
        if (!ctrl && !alt && !shift && key == Key.F11)
        {
            ToggleFullscreen();
            return true;
        }

        // Ctrl + Plus / Ctrl + Minus / Ctrl + 0
        if (ctrl && !alt && (key == Key.OemPlus || key == Key.Add))
        {
            ZoomIn();
            return true;
        }
        if (ctrl && !alt && (key == Key.OemMinus || key == Key.Subtract))
        {
            ZoomOut();
            return true;
        }
        if (ctrl && !alt && (key == Key.D0 || key == Key.NumPad0))
        {
            ResetZoom();
            return true;
        }

        // Ctrl+F - find (let WebView handle, but trigger)
        if (ctrl && !shift && !alt && key == Key.F)
        {
            ShowFind();
            return true;
        }

        // Ctrl+D - bookmark
        if (ctrl && !shift && !alt && key == Key.D)
        {
            BookmarkStar_Click(this, new RoutedEventArgs());
            return true;
        }

        // Ctrl+Tab / Ctrl+Shift+Tab - switch tabs
        if (ctrl && !alt && key == Key.Tab)
        {
            if (_tabs.Count > 1 && _activeTab != null)
            {
                var idx = _tabs.IndexOf(_activeTab);
                idx = shift ? (idx - 1 + _tabs.Count) % _tabs.Count : (idx + 1) % _tabs.Count;
                ActivateTab(_tabs[idx]);
            }
            return true;
        }

        // Escape exits fullscreen
        if (!ctrl && !alt && !shift && key == Key.Escape && _isFullscreen)
        {
            ToggleFullscreen();
            return true;
        }

        return false;
    }
}
