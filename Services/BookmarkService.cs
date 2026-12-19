using System.IO;
using System.Text.Json;
using Clearview.Models;

namespace Clearview.Services;

public sealed class BookmarkStore
{
    public List<BookmarkFolder> Folders { get; set; } = new();
    public List<Bookmark> Bookmarks { get; set; } = new();
}

public sealed class BookmarkService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly string _path;
    public BookmarkStore Store { get; private set; } = new();

    public event Action? Changed;

    public BookmarkService(string path)
    {
        _path = path;
    }

    public void Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                Store = JsonSerializer.Deserialize<BookmarkStore>(json, JsonOptions) ?? new BookmarkStore();
            }
        }
        catch
        {
            Store = new BookmarkStore();
        }

        if (Store.Folders.Count == 0)
        {
            Store.Folders.Add(new BookmarkFolder { Name = "Favorites" });
            Store.Folders.Add(new BookmarkFolder { Name = "Work" });
            Save();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(Store, JsonOptions));
        Changed?.Invoke();
    }

    public Bookmark? FindByUrl(string url) =>
        Store.Bookmarks.FirstOrDefault(b => string.Equals(b.Url, url, StringComparison.OrdinalIgnoreCase));

    public Bookmark Add(string title, string url, string? folderId = null)
    {
        var existing = FindByUrl(url);
        if (existing != null)
        {
            existing.Title = string.IsNullOrWhiteSpace(title) ? existing.Title : title;
            existing.FolderId = folderId ?? existing.FolderId;
            Save();
            return existing;
        }

        var b = new Bookmark { Title = string.IsNullOrWhiteSpace(title) ? url : title, Url = url, FolderId = folderId };
        Store.Bookmarks.Add(b);
        Save();
        return b;
    }

    public void Remove(string id)
    {
        Store.Bookmarks.RemoveAll(b => b.Id == id);
        Save();
    }

    public void RemoveByUrl(string url)
    {
        Store.Bookmarks.RemoveAll(b => string.Equals(b.Url, url, StringComparison.OrdinalIgnoreCase));
        Save();
    }

    public BookmarkFolder AddFolder(string name)
    {
        var f = new BookmarkFolder { Name = name.Trim() };
        Store.Folders.Add(f);
        Save();
        return f;
    }

    public void RenameFolder(string id, string name)
    {
        var f = Store.Folders.FirstOrDefault(x => x.Id == id);
        if (f == null) return;
        f.Name = name.Trim();
        Save();
    }

    public void RemoveFolder(string id)
    {
        Store.Folders.RemoveAll(f => f.Id == id);
        foreach (var b in Store.Bookmarks.Where(b => b.FolderId == id)) b.FolderId = null;
        Save();
    }

    public bool IsBookmarked(string url) => FindByUrl(url) != null;
}
