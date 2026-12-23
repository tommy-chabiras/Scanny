using System.Windows.Media.Imaging;
using BetterScan.Models;

namespace BetterScan.ImageProcessing;

public sealed record EncodedPageImage(byte[] PngBytes, int Width, int Height);

/// <summary>
/// Pure non-destructive imaging pipeline. Original PNG files are always read-only;
/// rotation, crop, brightness, contrast, and cleanup filters are applied on render/export.
/// </summary>
public interface IImageProcessor
{
    BitmapSource LoadOriginal(string originalPngPath);

    BitmapSource RenderPreview(
        string originalPngPath,
        PageAdjustments adjustments,
        int maxPixelDimension = 1800);

    BitmapSource RenderThumbnail(
        string originalPngPath,
        PageAdjustments adjustments,
        int maxPixelDimension = 220);

    EncodedPageImage RenderForExport(
        string originalPngPath,
        PageAdjustments adjustments);

    BitmapSource RenderFullResolution(
        string originalPngPath,
        PageAdjustments adjustments);

    (int Width, int Height) GetImageDimensions(string pngPath);

    /// <summary>
    /// Creates a crisp synthetic document scan PNG for quick testing without external image files.
    /// </summary>
    Task<(string Path, int Width, int Height)> GenerateSampleScanAsync(
        string outputDirectory,
        int pageIndex,
        int dpi,
        CancellationToken cancellationToken = default);
}
