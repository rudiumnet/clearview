using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Clearview.Services;

namespace Clearview.Core;

public sealed class BrowserTab : ObservableObject
{
    private string _title = "New Tab";
    private string _address = "clearview://newtab";
    private string _sourceUrl = "clearview://newtab";
    private bool _isLoading;
    private bool _isActive;
    private bool _isSecure;
    private string _securityStatus = "Internal page";
    private double _loadingProgress;
    private bool _canGoBack;
    private bool _canGoForward;
    private string _favicon = string.Empty;

    public Guid Id { get; } = Guid.NewGuid();
    public WebView2 WebView { get; }

    public string Title { get => _title; set => SetProperty(ref _title, value); }
    public string Address { get => _address; set => SetProperty(ref _address, value); }
    public string SourceUrl { get => _sourceUrl; set => SetProperty(ref _sourceUrl, value); }
    public bool IsLoading { get => _isLoading; set => SetProperty(ref _isLoading, value); }
    public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }
    public bool IsSecure { get => _isSecure; set => SetProperty(ref _isSecure, value); }
    public string SecurityStatus { get => _securityStatus; set => SetProperty(ref _securityStatus, value); }
    public double LoadingProgress { get => _loadingProgress; set => SetProperty(ref _loadingProgress, value); }
    public bool CanGoBack { get => _canGoBack; set => SetProperty(ref _canGoBack, value); }
    public bool CanGoForward { get => _canGoForward; set => SetProperty(ref _canGoForward, value); }

    public BrowserTab()
    {
        WebView = new WebView2
        {
            // DefaultBackgroundColor is set after init; keep transparent-ish default.
        };
    }

    public void UpdateNavigationState()
    {
        if (WebView.CoreWebView2 != null)
        {
            CanGoBack = WebView.CoreWebView2.CanGoBack;
            CanGoForward = WebView.CoreWebView2.CanGoForward;
        }
    }

    public void ApplySecurityInfo(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || uri.StartsWith("clearview://", StringComparison.OrdinalIgnoreCase))
        {
            IsSecure = true;
            SecurityStatus = "Clearview internal page";
            return;
        }

        if (Uri.TryCreate(uri, UriKind.Absolute, out var u))
        {
            if (u.Scheme == Uri.UriSchemeHttps)
            {
                IsSecure = true;
                SecurityStatus = "Connection is secure (HTTPS)";
            }
            else if (u.Scheme == Uri.UriSchemeHttp)
            {
                IsSecure = false;
                SecurityStatus = "Not secure (HTTP)";
            }
            else if (u.Scheme == "file")
            {
                IsSecure = false;
                SecurityStatus = "Local file";
            }
            else
            {
                IsSecure = false;
                SecurityStatus = $"Scheme: {u.Scheme}";
            }
        }
        else
        {
            IsSecure = false;
            SecurityStatus = "Unknown";
        }
    }
}
