namespace Clearview.Models;

public sealed class CollectedLink
{
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public DateTime CollectedAt { get; set; } = DateTime.Now;
}
