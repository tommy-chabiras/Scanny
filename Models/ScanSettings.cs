namespace BetterScan.Models;

public enum ColorMode
{
    Color,
    Grayscale,
    BlackAndWhite
}

public enum PaperSize
{
    Letter,
    A4,
    Legal,
    Auto
}

public enum ScanSource
{
    Flatbed,
    Feeder,
    Duplex
}

public sealed class ScanSettings
{
    public string DeviceId { get; set; } = string.Empty;
    public int Dpi { get; set; } = 300;
    public ColorMode ColorMode { get; set; } = ColorMode.Color;
    public PaperSize PaperSize { get; set; } = PaperSize.Letter;
    public ScanSource Source { get; set; } = ScanSource.Flatbed;
    public CleanupFilter DefaultCleanup { get; set; } = CleanupFilter.None;
    public double DefaultBrightness { get; set; }
    public double DefaultContrast { get; set; }

    public ScanSettings Clone() => new()
    {
        DeviceId = DeviceId,
        Dpi = Dpi,
        ColorMode = ColorMode,
        PaperSize = PaperSize,
        Source = Source,
        DefaultCleanup = DefaultCleanup,
        DefaultBrightness = DefaultBrightness,
        DefaultContrast = DefaultContrast
    };
}
