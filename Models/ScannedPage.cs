namespace BetterScan.Models;

public sealed class ScannedPage
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string OriginalFilePath { get; init; } = string.Empty;
    public string MetadataFilePath { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string SourceName { get; init; } = string.Empty;
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;
    public int Dpi { get; init; } = 300;
    public int OriginalWidth { get; init; }
    public int OriginalHeight { get; init; }
    public PageAdjustments Adjustments { get; set; } = new();
}

public sealed class PageMetadataEnvelope
{
    public Guid Id { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string SourceName { get; set; } = string.Empty;
    public DateTimeOffset CapturedAt { get; set; }
    public int Dpi { get; set; } = 300;
    public int OriginalWidth { get; set; }
    public int OriginalHeight { get; set; }
    public PageAdjustments Adjustments { get; set; } = new();
}
