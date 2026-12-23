namespace BetterScan.Hardware;

public sealed record ConvertedImageInfo(string OutputPngPath, int Width, int Height);

/// <summary>
/// Converts imported image files into unaltered original PNG files for hardware adapters
/// so Hardware remains decoupled from specific imaging libraries and UI layers.
/// </summary>
public interface IRawImageConverter
{
    Task<ConvertedImageInfo> ConvertToOriginalPngAsync(
        string sourceImagePath,
        string outputPngPath,
        CancellationToken cancellationToken = default);
}
