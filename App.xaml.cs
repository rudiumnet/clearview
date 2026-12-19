using System.Windows;
using Clearview.Services;

namespace Clearview;


public partial class App : Application
{
    public static SettingsService SettingsService { get; private set; } = null!;
    public static BookmarkService BookmarkService { get; private set; } = null!;
    public static LinkCollectorService LinkCollectorService { get; private set; } = null!;
    public static PrivacyManager PrivacyManager { get; private set; } = null!;
    public static ThemeManager ThemeManager { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(
                "Clearview ran into an unexpected error.\n\n" + args.Exception.Message,
                "Clearview",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        SettingsService = new SettingsService();
        SettingsService.Load();

        BookmarkService = new BookmarkService(SettingsService.BookmarksPath);
        BookmarkService.Load();

        LinkCollectorService = new LinkCollectorService();
        PrivacyManager = new PrivacyManager(SettingsService);
        ThemeManager = new ThemeManager(SettingsService);
        ThemeManager.Apply();

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            // Persist only settings/bookmarks (not browsing session).
            SettingsService.Save();
            BookmarkService.Save();
        }
        catch { /* best effort */ }

        try
        {
            PrivacyManager.CleanupOnExit();
        }
        catch { /* best effort */ }

        base.OnExit(e);
    }
}
