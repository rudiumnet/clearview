using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Clearview.Models;
using Clearview.Services;

namespace Clearview.Views;

public partial class BookmarksWindow : Window
{
    private readonly BookmarkService _bookmarks;
    public event Action<string>? NavigateRequested;

    private const string AllFolderId = "__all__";
    private const string UnfiledFolderId = "__unfiled__";

    private sealed class FolderView
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public override string ToString() => Name;
    }

    public BookmarksWindow(BookmarkService bookmarks)
    {
        InitializeComponent();
        _bookmarks = bookmarks;
        LoadFolders();
    }

    private void LoadFolders(string? selectId = null)
    {
        var items = new List<object>
        {
            new FolderView { Id = AllFolderId, Name = "All bookmarks" },
            new FolderView { Id = UnfiledFolderId, Name = "Unfiled" }
        };
        foreach (var f in _bookmarks.Store.Folders)
            items.Add(new FolderView { Id = f.Id, Name = f.Name });

        FoldersList.ItemsSource = items;
        if (selectId != null)
        {
            var match = items.OfType<FolderView>().FirstOrDefault(f => f.Id == selectId);
            FoldersList.SelectedItem = match ?? items.First();
        }
        else
        {
            FoldersList.SelectedIndex = 0;
        }
    }

    private string? SelectedFolderId()
    {
        if (FoldersList.SelectedItem is FolderView fv) return fv.Id;
        if (FoldersList.SelectedItem is BookmarkFolder bf) return bf.Id;
        // handle anonymous/listbox display path items
        var item = FoldersList.SelectedItem;
        if (item == null) return AllFolderId;
        var prop = item.GetType().GetProperty("Id");
        return prop?.GetValue(item)?.ToString() ?? AllFolderId;
    }

    private void FoldersList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshBookmarks();

    private void RefreshBookmarks()
    {
        var id = SelectedFolderId() ?? AllFolderId;
        IEnumerable<Bookmark> list = _bookmarks.Store.Bookmarks;
        string title = "All bookmarks";

        if (id == UnfiledFolderId)
        {
            list = list.Where(b => string.IsNullOrEmpty(b.FolderId) || !_bookmarks.Store.Folders.Any(f => f.Id == b.FolderId));
            title = "Unfiled";
        }
        else if (id != AllFolderId)
        {
            list = list.Where(b => b.FolderId == id);
            var folder = _bookmarks.Store.Folders.FirstOrDefault(f => f.Id == id);
            title = folder?.Name ?? "Bookmarks";
        }

        FolderTitle.Text = title;
        BookmarksList.ItemsSource = list.OrderBy(b => b.Title).ToList();
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var name = Prompt("New folder name:", "New folder");
        if (string.IsNullOrWhiteSpace(name)) return;
        var folder = _bookmarks.AddFolder(name);
        LoadFolders(folder.Id);
        Status("Folder created.");
    }

    private void RenameFolder_Click(object sender, RoutedEventArgs e)
    {
        var id = SelectedFolderId();
        if (id == null || id == AllFolderId || id == UnfiledFolderId) { Status("Select a custom folder to rename."); return; }
        var folder = _bookmarks.Store.Folders.FirstOrDefault(f => f.Id == id);
        if (folder == null) return;
        var name = Prompt("Rename folder:", folder.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        _bookmarks.RenameFolder(id, name);
        LoadFolders(id);
        Status("Folder renamed.");
    }

    private void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        var id = SelectedFolderId();
        if (id == null || id == AllFolderId || id == UnfiledFolderId) { Status("Select a custom folder to remove."); return; }
        var folder = _bookmarks.Store.Folders.FirstOrDefault(f => f.Id == id);
        if (folder == null) return;
        var confirm = MessageBox.Show($"Remove folder '{folder.Name}'? Bookmarks inside will be kept as unfiled.", "Remove folder",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;
        _bookmarks.RemoveFolder(id);
        LoadFolders(AllFolderId);
        Status("Folder removed.");
    }

    private void AddBookmark_Click(object sender, RoutedEventArgs e)
    {
        var title = NewTitleBox.Text?.Trim() ?? "";
        var url = NewUrlBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(url)) { Status("Enter a URL."); return; }
        if (!url.Contains("://", StringComparison.Ordinal)) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            Status("Enter a valid http or https URL.");
            return;
        }

        var folderId = SelectedFolderId();
        if (folderId == AllFolderId || folderId == UnfiledFolderId) folderId = null;
        _bookmarks.Add(string.IsNullOrWhiteSpace(title) ? uri.Host : title, uri.ToString(), folderId);
        NewTitleBox.Text = "";
        NewUrlBox.Text = "";
        RefreshBookmarks();
        Status("Bookmark added.");
    }

    private void DeleteBookmark_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is Bookmark b)
        {
            _bookmarks.Remove(b.Id);
            RefreshBookmarks();
            Status("Bookmark removed.");
        }
    }

    private void OpenBookmark_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is Bookmark b)
        {
            NavigateRequested?.Invoke(b.Url);
            Close();
        }
    }

    private void BookmarksList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (BookmarksList.SelectedItem is Bookmark b)
        {
            NavigateRequested?.Invoke(b.Url);
            Close();
        }
    }

    private void Status(string message) => StatusText.Text = message;

    private static string? Prompt(string message, string defaultValue)
    {
        var win = new Window
        {
            Title = "Clearview",
            Width = 420,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.ToolWindow,
            Background = System.Windows.Media.Brushes.WhiteSmoke
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = message, Margin = new Thickness(0, 0, 0, 8) });
        var box = new TextBox { Text = defaultValue, Margin = new Thickness(0, 0, 0, 12), Padding = new Thickness(6) };
        panel.Children.Add(box);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "OK", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        win.Content = panel;
        win.Owner = Application.Current.MainWindow;
        box.Focus();
        box.SelectAll();
        return win.ShowDialog() == true ? box.Text.Trim() : null;
    }
}
