using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using Clearview.Models;

namespace Clearview.Services;

public sealed class LinkCollectorService
{
    public ObservableCollection<CollectedLink> Links { get; } = new();
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);

    public event Action? Changed;

    public void RecordVisit(string title, string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme != "http" && uri.Scheme != "https") return;
        if (_seen.Contains(url)) return;

        _seen.Add(url);
        Links.Insert(0, new CollectedLink
        {
            Title = string.IsNullOrWhiteSpace(title) ? url : title.Trim(),
            Url = url,
            CollectedAt = DateTime.Now
        });
        Changed?.Invoke();
    }

    public bool AddManual(string title, string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        url = url.Trim();
        if (!url.Contains("://", StringComparison.Ordinal)) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != "http" && uri.Scheme != "https") return false;
        if (_seen.Contains(uri.ToString())) return false;

        _seen.Add(uri.ToString());
        Links.Insert(0, new CollectedLink
        {
            Title = string.IsNullOrWhiteSpace(title) ? uri.ToString() : title.Trim(),
            Url = uri.ToString(),
            CollectedAt = DateTime.Now
        });
        Changed?.Invoke();
        return true;
    }

    public void Remove(CollectedLink link)
    {
        if (Links.Remove(link))
        {
            _seen.Remove(link.Url);
            Changed?.Invoke();
        }
    }

    public void Clear()
    {
        Links.Clear();
        _seen.Clear();
        Changed?.Invoke();
    }

    public string ExportAsText()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Clearview - Collected Links");
        sb.AppendLine($"Exported: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(new string('-', 60));
        foreach (var link in Links.Reverse())
        {
            sb.AppendLine(link.Title);
            sb.AppendLine(link.Url);
            sb.AppendLine($"Collected: {link.CollectedAt:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public string ExportAsCsv()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Title,URL,CollectedAt");
        foreach (var link in Links.Reverse())
        {
            sb.AppendLine($"{Csv(link.Title)},{Csv(link.Url)},{Csv(link.CollectedAt.ToString("yyyy-MM-dd HH:mm:ss"))}");
        }
        return sb.ToString();
    }

    public string ExportClipboard()
    {
        var sb = new StringBuilder();
        foreach (var link in Links.Reverse())
        {
            sb.AppendLine($"{link.Title} - {link.Url}");
        }
        return sb.ToString().TrimEnd();
    }

    private static string Csv(string value)
    {
        value ??= string.Empty;
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    public void ExportToFile(string path, string format)
    {
        var content = format.ToLowerInvariant() switch
        {
            "csv" => ExportAsCsv(),
            _ => ExportAsText()
        };
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
