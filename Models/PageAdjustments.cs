namespace BetterScan.Models;

public enum CleanupFilter
{
    None,
    AutoContrast,
    DocumentClean,
    Grayscale,
    BlackAndWhite
}

/// <summary>
/// Non-destructive adjustments stored separately from the original scanned PNG.
/// </summary>
public sealed class PageAdjustments
{
    public int RotationDegrees { get; set; }
    public bool FlipHorizontal { get; set; }
    public bool FlipVertical { get; set; }
    public CropRect Crop { get; set; } = CropRect.Full;
    public double Brightness { get; set; }
    public double Contrast { get; set; }
    public CleanupFilter Cleanup { get; set; } = CleanupFilter.None;

    public bool IsDefault =>
        NormalizeRotation(RotationDegrees) == 0 &&
        !FlipHorizontal &&
        !FlipVertical &&
        Crop.IsFull &&
        Math.Abs(Brightness) < 0.01 &&
        Math.Abs(Contrast) < 0.01 &&
        Cleanup == CleanupFilter.None;

    public PageAdjustments Clone() => new()
    {
        RotationDegrees = NormalizeRotation(RotationDegrees),
        FlipHorizontal = FlipHorizontal,
        FlipVertical = FlipVertical,
        Crop = Crop,
        Brightness = Brightness,
        Contrast = Contrast,
        Cleanup = Cleanup
    };

    public void Reset()
    {
        RotationDegrees = 0;
        FlipHorizontal = false;
        FlipVertical = false;
        Crop = CropRect.Full;
        Brightness = 0;
        Contrast = 0;
        Cleanup = CleanupFilter.None;
    }

    public static int NormalizeRotation(int degrees)
    {
        var normalized = degrees % 360;
        if (normalized < 0)
        {
            normalized += 360;
        }
        return (int)(Math.Round(normalized / 90.0) * 90) % 360;
    }
}
