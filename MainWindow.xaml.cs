using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Clearview.Core;
using Clearview.Models;
using Clearview.Services;
using Clearview.Views;

namespace Clearview;

public partial class MainWindow : Window
{
    private readonly SettingsService _settings = App.SettingsService;
    private readonly BookmarkService _bookmarks = App.BookmarkService;
    private readonly LinkCollectorService _collector = App.LinkCollectorService;
    private readonly PrivacyManager _privacy = App.PrivacyManager;
    private readonly ThemeManager _theme = App.ThemeManager;

    private readonly List<BrowserTab> _tabs = new();
    private BrowserTab? _activeTab;
    private CoreWebView2Environment? _environment;
    private bool _isFullscreen;
    private WindowState _restoreWindowState = WindowState.Normal;
    private WindowStyle _restoreWindowStyle = WindowStyle.SingleBorderWindow;
    private ResizeMode _restoreResizeMode = ResizeMode.CanResize;
    private bool _suppressAddressSync;
    private readonly string _newTabTemplate;

    public MainWindow()
    {
        InitializeComponent();
        _newTabTemplate = LoadNewTabTemplate();

        TabsItemsControl.ItemsSource = _tabs;
        LinksListBox.ItemsSource = _collector.Links;
        _collector.Changed += Collector_Changed;
        _bookmarks.Changed += RefreshBookmarkStar;
        _settings.SettingsChanged += Settings_Changed;

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        StateChanged += (_, _) => UpdateFullscreenChrome();

        // Global shortcuts
        CommandBindings.Add(new CommandBinding(NavigationCommands.BrowseBack, (_, _) => GoBack(), (_, e) => e.CanExecute = _activeTab?.CanGoBack == true));
        CommandBindings.Add(new CommandBinding(NavigationCommands.BrowseForward, (_, _) => GoForward(), (_, e) => e.CanExecute = _activeTab?.CanGoForward == true));
        CommandBindings.Add(new CommandBinding(NavigationCommands.Refresh, (_, _) => Reload(), (_, e) => e.CanExecute = _activeTab != null));

        UpdateLinksEmptyState();
        ApplyUiScale();
    }

    private static string LoadNewTabTemplate()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "newtab.html");
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        catch { }
        return "<html><body style='font-family:Segoe UI;background:#14171C;color:#eee;display:flex;align-items:center;justify-content:center;height:100vh'><h1>Clearview</h1></body></html>";
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var options = _privacy.BuildEnvironmentOptions();
            _environment = await CoreWebView2Environment.CreateAsync(null, _privacy.UserDataFolder, options);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Clearview could not initialize the WebView2 engine.\n\n" +
                "Make sure the Microsoft Edge WebView2 Runtime is installed.\n\nDetails: " + ex.Message,
                "Clearview - Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Close();
            return;
        }

        var startUrl = _settings.Settings.Browsing.StartupBehavior == StartupBehavior.HomePage
            ? _settings.Settings.Browsing.HomePage
            : "clearview://newtab";

        // Support opening a URL passed as command-line arg
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 1 && Uri.TryCreate(args[1], UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https"))
        {
            CreateTab(args[1]);
        }
        else
        {
            CreateTab(startUrl);
        }

        // Warm-up: apply settings-driven state
        ApplyUiScale();
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        // Detach webviews to allow clean shutdown
        foreach (var tab in _tabs.ToList())
        {
            try
            {
                tab.WebView.CoreWebView2?.Stop();
                tab.WebView.Dispose();
            }
            catch { }
        }
    }

    // ---------------------- Tab management ----------------------

    private async void CreateTab(string initialUrl, bool activate = true)
    {
        if (_environment == null) return;

        var tab = new BrowserTab();
        tab.WebView.CreationProperties = null;
        tab.WebView.DefaultBackgroundColor = _settings.Settings.Appearance.Theme == ThemeMode.Dark
            ? System.Drawing.Color.FromArgb(20, 23, 28)
            : System.Drawing.Color.FromArgb(245, 246, 248);

        BrowserHost.Children.Add(tab.WebView);
        _tabs.Add(tab);
        TabsItemsControl.Items.Refresh();

        await InitializeTabAsync(tab, initialUrl);

        if (activate)
            ActivateTab(tab);
        else
            tab.WebView.Visibility = Visibility.Collapsed;

        UpdateTabStrip();
    }

    private async Task InitializeTabAsync(BrowserTab tab, string initialUrl)
    {
        try
        {
            await tab.WebView.EnsureCoreWebView2Async(_environment);
        }
        catch (Exception ex)
        {
            tab.Title = "Engine error";
            MessageBox.Show("Failed to initialize a browser tab: " + ex.Message, "Clearview", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var core = tab.WebView.CoreWebView2;
        ConfigureCoreWebView2(tab, core);
        Navigate(tab, initialUrl);
    }

    private void ConfigureCoreWebView2(BrowserTab tab, CoreWebView2 core)
    {
        var s = core.Settings;
        var r = _settings.Settings.Restrictions;

        s.AreDevToolsEnabled = !r.BlockDevTools;
        s.AreDefaultContextMenusEnabled = !r.BlockContextMenu;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = true;
        s.IsBuiltInErrorPageEnabled = true;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = true;
        s.IsSwipeNavigationEnabled = true;

        // Apply default zoom
        tab.WebView.ZoomFactor = Math.Clamp(_settings.Settings.Browsing.DefaultZoom, 0.5, 2.0);

        core.NavigationStarting += (_, args) => Core_NavigationStarting(tab, args);
        core.NavigationCompleted += (_, args) => Core_NavigationCompleted(tab, args);
        core.SourceChanged += (_, _) => Core_SourceChanged(tab, core);
        core.DocumentTitleChanged += (_, _) => Core_DocumentTitleChanged(tab, core);
        core.NewWindowRequested += (_, args) => Core_NewWindowRequested(tab, args);
        core.DownloadStarting += (_, args) => Core_DownloadStarting(tab, args);
        core.ContextMenuRequested += (_, args) => Core_ContextMenuRequested(tab, args);
        core.ContainsFullScreenElementChanged += (_, _) => Dispatcher.Invoke(UpdateFullscreenChrome);
        core.WebMessageReceived += (_, args) => Core_WebMessageReceived(tab, args);

        tab.WebView.NavigationStarting += (_, _) =>
        {
            tab.IsLoading = true;
            if (tab == _activeTab) LoadingBar.Visibility = Visibility.Visible;
        };

        // Track accelerator keys inside WebView2 (F12, Ctrl+T, etc.)
        tab.WebView.PreviewKeyDown += WebView_PreviewKeyDown;
    }

    private void ActivateTab(BrowserTab tab)
    {
        if (_activeTab == tab) return;

        foreach (var t in _tabs)
        {
            t.IsActive = t == tab;
            t.WebView.Visibility = t == tab ? Visibility.Visible : Visibility.Collapsed;
        }
        _activeTab = tab;
        UpdateChromeForActiveTab();
        UpdateTabStrip();
    }

    private void CloseTab(BrowserTab tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0) return;

        bool wasActive = tab.IsActive;
        _tabs.Remove(tab);

        try
        {
            tab.WebView.CoreWebView2?.Stop();
            BrowserHost.Children.Remove(tab.WebView);
            tab.WebView.Dispose();
        }
        catch { }

        if (_tabs.Count == 0)
        {
            // Keep the window alive with a fresh new tab.
            CreateTab("clearview://newtab");
            return;
        }

        if (wasActive)
        {
            var next = _tabs[Math.Clamp(index, 0, _tabs.Count - 1)];
            ActivateTab(next);
        }
        else
        {
            UpdateTabStrip();
        }
    }

    private void UpdateTabStrip()
    {
        TabsItemsControl.Items.Refresh();
    }

    private BrowserTab? GetTabFromSender(object sender)
    {
        if (sender is FrameworkElement fe)
        {
            if (fe.Tag is BrowserTab t) return t;
            if (fe.DataContext is BrowserTab dt) return dt;
        }
        return null;
    }

    // ---------------------- Navigation ----------------------

    private void Navigate(BrowserTab tab, string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return;
        var target = ResolveInput(input.Trim());

        if (IsInternalUrl(target))
        {
            LoadInternalPage(tab, target);
            return;
        }

        try
        {
            tab.WebView.Source = new Uri(target);
        }
        catch (Exception ex)
        {
            ShowNavigationError(tab, target, ex.Message);
        }
    }

    private static bool IsInternalUrl(string url) =>
        url.StartsWith("clearview://", StringComparison.OrdinalIgnoreCase) ||
        url.StartsWith("rudy://", StringComparison.OrdinalIgnoreCase) ||
        url.Equals("about:blank", StringComparison.OrdinalIgnoreCase);

    private string ResolveInput(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "clearview://newtab";

                if (input.Equals("clearview://newtab", StringComparison.OrdinalIgnoreCase) ||
            input.Equals("clearview:newtab", StringComparison.OrdinalIgnoreCase) ||
            input.Equals("rudy://newtab", StringComparison.OrdinalIgnoreCase) ||
            input.Equals("about:newtab", StringComparison.OrdinalIgnoreCase))
            return "clearview://newtab";

        if (input.Equals("clearview://settings", StringComparison.OrdinalIgnoreCase) ||
            input.Equals("rudy://settings", StringComparison.OrdinalIgnoreCase))
            return "clearview://settings";

        if (input.Equals("clearview://bookmarks", StringComparison.OrdinalIgnoreCase) ||
            input.Equals("rudy://bookmarks", StringComparison.OrdinalIgnoreCase))
            return "clearview://bookmarks";

        // Already a URI with scheme
        if (Uri.TryCreate(input, UriKind.Absolute, out var absolute) &&
            (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps || absolute.Scheme == Uri.UriSchemeFile))
        {
            return absolute.ToString();
        }

        // Looks like a host/path (has dot, or localhost, or is an IP-ish thing)
        if (LooksLikeUrl(input))
        {
            var candidate = "https://" + input;
            if (Uri.TryCreate(candidate, UriKind.Absolute, out _))
                return candidate;
        }

        // Treat as search
        return _settings.BuildSearchUrl(input);
    }

    private static bool LooksLikeUrl(string input)
    {
        if (input.Contains(' ')) return false;
        if (input.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (input.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase)) return true;
        if (System.Net.IPAddress.TryParse(input.Split(':')[0], out _)) return true;

        // domain.tld or domain.tld/path
        var hostPart = input.Split('/')[0];
        if (!hostPart.Contains('.')) return false;
        // basic sanity: letters/digits/hyphens/dots/colon
        return hostPart.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or ':');
    }

    private void LoadInternalPage(BrowserTab tab, string url)
    {
        if (url.Equals("clearview://settings", StringComparison.OrdinalIgnoreCase))
        {
            // Show settings window and keep tab on a friendly page.
            Dispatcher.Invoke(OpenSettingsWindow);
            if (tab.WebView.CoreWebView2 == null)
            {
                // queue after init by just showing newtab
                tab.SourceUrl = "clearview://newtab";
            }
            LoadInternalPage(tab, "clearview://newtab");
            return;
        }

        if (url.Equals("clearview://bookmarks", StringComparison.OrdinalIgnoreCase))
        {
            Dispatcher.Invoke(OpenBookmarksWindow);
            LoadInternalPage(tab, "clearview://newtab");
            return;
        }

        // New tab
        var html = BuildNewTabHtml();
        tab.SourceUrl = "clearview://newtab";
        tab.Address = "clearview://newtab";
        tab.Title = "New Tab";
        tab.ApplySecurityInfo("clearview://newtab");
        tab.IsLoading = false;

        if (tab.WebView.CoreWebView2 != null)
        {
            tab.WebView.CoreWebView2.NavigateToString(html);
        }
        else
        {
            // If not initialized yet, defer by storing intent; handled after init.
            tab.WebView.CoreWebView2InitializationCompleted += (_, _) =>
            {
                if (tab.SourceUrl == "clearview://newtab")
                    tab.WebView.CoreWebView2?.NavigateToString(html);
            };
        }

        if (tab == _activeTab) UpdateChromeForActiveTab();
    }

    private string BuildNewTabHtml()
    {
        var isDark = _settings.Settings.Appearance.Theme == ThemeMode.Dark;
        var accent = _settings.Settings.Appearance.AccentColor ?? "#4F8EF7";
        var searchEngine = _settings.Settings.Browsing.DefaultSearchEngine;

        // Quick access: bookmarks (top 8)
        var quick = _bookmarks.Store.Bookmarks
            .Take(8)
            .Select(b => new { title = b.Title, url = b.Url })
            .ToList();

        var recent = _collector.Links
            .Take(8)
            .Select(l => new { title = l.Title, url = l.Url, time = l.CollectedAt.ToString("HH:mm") })
            .ToList();

        var quickJson = JsonSerializer.Serialize(quick);
        var recentJson = JsonSerializer.Serialize(recent);
        var engineJson = JsonSerializer.Serialize(searchEngine);
        var accentJson = JsonSerializer.Serialize(accent);

        var html = _newTabTemplate;
        html = html.Replace("__THEME__", isDark ? "dark" : "light");
        html = html.Replace("__ACCENT__", accentJson.Trim('"'));
        html = html.Replace("__ENGINE__", engineJson);
        html = html.Replace("__QUICK__", quickJson);
        html = html.Replace("__RECENT__", recentJson);
        return html;
    }

    private void ShowNavigationError(BrowserTab tab, string url, string message)
    {
        var safeUrl = System.Net.WebUtility.HtmlEncode(url);
        var safeMsg = System.Net.WebUtility.HtmlEncode(message);
        var html = $@"<!DOCTYPE html><html><head><meta charset='utf-8'><style>
body{{margin:0;font-family:'Segoe UI',Arial,sans-serif;background:#14171C;color:#EEF2F8;display:flex;align-items:center;justify-content:center;height:100vh}}
.card{{max-width:640px;padding:32px;background:#1C2028;border:1px solid #333A47;border-radius:14px}}
h1{{margin:0 0 10px 0;font-size:24px;color:#F7F8FB}}p{{color:#A8B0BF;line-height:1.6}}.url{{word-break:break-all;color:#8FB3FF}}
.btn{{display:inline-block;margin-top:18px;padding:10px 16px;background:#4F8EF7;color:white;text-decoration:none;border-radius:8px}}
.small{{margin-top:16px;font-size:12px;color:#7C8596}}
</style></head><body><div class='card'>
<h1>Clearview couldn't open this page</h1>
<p>The address may be incorrect, or the site may be unavailable.</p>
<p class='url'>{safeUrl}</p>
<p class='small'>{safeMsg}</p>
<a class='btn' href='clearview://newtab'>Go to New Tab</a>
</div></body></html>";
        tab.Title = "Page unavailable";
        tab.SourceUrl = url;
        tab.Address = url;
        if (tab.WebView.CoreWebView2 != null)
            tab.WebView.CoreWebView2.NavigateToString(html);
        if (tab == _activeTab) UpdateChromeForActiveTab();
    }

    // ---------------------- WebView2 events ----------------------

    private void Core_NavigationStarting(BrowserTab tab, CoreWebView2NavigationStartingEventArgs args)
    {
        var uri = args.Uri;
        if (string.IsNullOrWhiteSpace(uri)) return;

        // Intercept internal scheme
        if (uri.StartsWith("clearview://", StringComparison.OrdinalIgnoreCase))
        {
            args.Cancel = true;
            Dispatcher.Invoke(() => LoadInternalPage(tab, uri));
            return;
        }

                // Block non-http(s) navigations except about:blank
        if (Uri.TryCreate(uri, UriKind.Absolute, out var parsed))
        {
            var scheme = parsed.Scheme.ToLowerInvariant();
            if (scheme is not ("http" or "https" or "about" or "file" or "data"))
            {
                args.Cancel = true;
                Dispatcher.Invoke(() =>
                {
                    tab.IsLoading = false;
                    if (tab == _activeTab) LoadingBar.Visibility = Visibility.Collapsed;
                    var host = parsed.IsAbsoluteUri ? parsed.Host : string.Empty;
                    var detail = string.IsNullOrWhiteSpace(host) ? scheme : $"{scheme} ({host})";
                    MessageBox.Show(
                        $"Clearview blocked a navigation to an unsupported or potentially unsafe protocol: {detail}.\n\nOnly web pages (http/https) are allowed.",
                        "Navigation blocked",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                });
                return;
            }
        }

        Dispatcher.Invoke(() =>
        {
            tab.IsLoading = true;
            tab.LoadingProgress = 0;
            if (tab == _activeTab)
            {
                LoadingBar.Visibility = Visibility.Visible;
                LoadingBar.IsIndeterminate = true;
            }
        });
    }

    private void Core_NavigationCompleted(BrowserTab tab, CoreWebView2NavigationCompletedEventArgs args)
    {
        Dispatcher.Invoke(() =>
        {
            tab.IsLoading = false;
            tab.UpdateNavigationState();
            tab.ApplySecurityInfo(tab.WebView.Source?.ToString() ?? tab.SourceUrl);

            if (tab == _activeTab)
            {
                LoadingBar.Visibility = Visibility.Collapsed;
                LoadingBar.IsIndeterminate = false;
                UpdateChromeForActiveTab();
            }

            if (!args.IsSuccess && args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
            {
                // Don't override for internal pages
                var current = tab.WebView.Source?.ToString() ?? "";
                if (!current.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    var msg = DescribeWebError(args.WebErrorStatus);
                    ShowNavigationError(tab, current.Length > 0 ? current : tab.SourceUrl, msg);
                }
                return;
            }

            // Update tab metadata (only real http/https pages). Links are saved to the
            // Link Collector only when the user explicitly adds them.
            var source = tab.WebView.Source?.ToString();
            if (!string.IsNullOrWhiteSpace(source) && Uri.TryCreate(source, UriKind.Absolute, out var uri)
                && (uri.Scheme == "http" || uri.Scheme == "https"))
            {
                var title = tab.WebView.CoreWebView2?.DocumentTitle;
                tab.Title = string.IsNullOrWhiteSpace(title) ? uri.Host : title;
                tab.SourceUrl = source;
                tab.Address = source;
            }

            if (tab == _activeTab) UpdateChromeForActiveTab();
        });
    }

    private static string DescribeWebError(CoreWebView2WebErrorStatus status) => status switch
    {
        CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect => "The site's certificate name does not match.",
        CoreWebView2WebErrorStatus.CertificateExpired => "The site's certificate has expired.",
        CoreWebView2WebErrorStatus.ClientCertificateContainsErrors => "The client certificate contains errors.",
        CoreWebView2WebErrorStatus.CertificateRevoked => "The site's certificate was revoked.",
        CoreWebView2WebErrorStatus.CertificateIsInvalid => "The site's certificate is invalid.",
        CoreWebView2WebErrorStatus.ServerUnreachable => "The server is unreachable.",
        CoreWebView2WebErrorStatus.Timeout => "The connection timed out.",
        CoreWebView2WebErrorStatus.ErrorHttpInvalidServerResponse => "The server returned an invalid response.",
        CoreWebView2WebErrorStatus.ConnectionAborted => "The connection was aborted.",
        CoreWebView2WebErrorStatus.ConnectionReset => "The connection was reset.",
        CoreWebView2WebErrorStatus.Disconnected => "The connection was disconnected.",
        CoreWebView2WebErrorStatus.CannotConnect => "Could not connect to the server.",
        CoreWebView2WebErrorStatus.HostNameNotResolved => "The host name could not be resolved.",
        CoreWebView2WebErrorStatus.OperationCanceled => "The operation was canceled.",
        CoreWebView2WebErrorStatus.RedirectFailed => "A redirect failed.",
        CoreWebView2WebErrorStatus.UnexpectedError => "An unexpected error occurred.",
        CoreWebView2WebErrorStatus.ValidAuthenticationCredentialsRequired => "Authentication credentials are required.",
        CoreWebView2WebErrorStatus.ValidProxyAuthenticationRequired => "Proxy authentication is required.",
        _ => $"Navigation failed ({status})."
    };

    private void Core_SourceChanged(BrowserTab tab, CoreWebView2 sender)
    {
        Dispatcher.Invoke(() =>
        {
            var source = sender.Source;
            if (!string.IsNullOrWhiteSpace(source) && !source.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
            {
                // Don't overwrite internal page display name
                if ((tab.SourceUrl.StartsWith("clearview://", StringComparison.OrdinalIgnoreCase) || tab.SourceUrl.StartsWith("rudy://", StringComparison.OrdinalIgnoreCase))
                    && source.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    // NavigateToString uses data: under the hood in some cases; keep clearview:// display
                }
                else if (!source.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    tab.SourceUrl = source;
                    tab.Address = source;
                }
            }
            tab.UpdateNavigationState();
            tab.ApplySecurityInfo(tab.SourceUrl);
            if (tab == _activeTab) UpdateChromeForActiveTab();
        });
    }

    private void Core_DocumentTitleChanged(BrowserTab tab, CoreWebView2 sender)
    {
        Dispatcher.Invoke(() =>
        {
            var title = sender.DocumentTitle;
            if (!string.IsNullOrWhiteSpace(title))
            {
                tab.Title = title;
            }
            if (tab == _activeTab) UpdateWindowTitle();
            UpdateTabStrip();
        });
    }

    private void Core_NewWindowRequested(BrowserTab tab, CoreWebView2NewWindowRequestedEventArgs args)
    {
        // Open in a new tab in the same window (keeps session consistent and simple).
        args.Handled = true;
        var uri = args.Uri;
        Dispatcher.Invoke(() =>
        {
            if (!string.IsNullOrWhiteSpace(uri))
                CreateTab(uri);
        });
    }

    private void Core_DownloadStarting(BrowserTab tab, CoreWebView2DownloadStartingEventArgs args)
    {
        Dispatcher.Invoke(() =>
        {
            if (_settings.Settings.Restrictions.BlockDownloads)
            {
                args.Cancel = true;
                // Defensive: attempt to remove temp file if any
                try { args.ResultFilePath = Path.Combine(Path.GetTempPath(), "_Clearview_blocked_" + Guid.NewGuid().ToString("N")); } catch { }
                MessageBox.Show("Downloads are disabled by Clearview restrictions.", "Download blocked", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Allow download but do NOT persist browsing history; the file is a user choice.
            // Use default download dialog behavior by letting it proceed.
            // We can show a save dialog ourselves for clarity.
            var suggested = Path.GetFileName(args.ResultFilePath);
            if (string.IsNullOrWhiteSpace(suggested)) suggested = "download";

            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = suggested,
                Title = "Save download - Clearview",
                OverwritePrompt = true,
                Filter = "All files (*.*)|*.*"
            };
            var result = dlg.ShowDialog(this);
            if (result == true)
            {
                args.ResultFilePath = dlg.FileName;
                args.Handled = false; // allow
            }
            else
            {
                args.Cancel = true;
            }
        });
    }

    private void Core_ContextMenuRequested(BrowserTab tab, CoreWebView2ContextMenuRequestedEventArgs args)
    {
        if (_settings.Settings.Restrictions.BlockContextMenu)
        {
            args.Handled = true;
        }
    }

    private void Core_WebMessageReceived(BrowserTab tab, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            var json = args.WebMessageAsJson;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
            switch (type)
            {
                case "navigate":
                    if (root.TryGetProperty("url", out var u))
                    {
                        var url = u.GetString();
                        if (!string.IsNullOrWhiteSpace(url))
                            Dispatcher.Invoke(() => Navigate(tab, url));
                    }
                    break;
                case "search":
                    if (root.TryGetProperty("query", out var q))
                    {
                        var query = q.GetString();
                        if (!string.IsNullOrWhiteSpace(query))
                            Dispatcher.Invoke(() => Navigate(tab, query));
                    }
                    break;
                case "open-settings":
                    Dispatcher.Invoke(OpenSettingsWindow);
                    break;
            }
        }
        catch
        {
            // ignore malformed messages
        }
    }

    private void WebView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Ensure our app shortcuts work even when WebView has focus.
        // Some keys are handled by WebView accelerator system; we also handle common ones here.
        if (HandleShortcutKey(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

}
