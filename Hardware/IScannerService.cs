using BetterScan.Models;

namespace BetterScan.Hardware;

public sealed record ScanResult(
    string OriginalPngPath,
    string DisplayName,
    int Width,
    int Height,
    int Dpi,
    string SourceName,
    DateTimeOffset CapturedAt);

public sealed record ScanProgress(
    int CurrentPage,
    int TotalPages,
    string StatusMessage,
    double FractionComplete);

public sealed class ScanException : Exception
{
    public ScanException(string message) : base(message) { }
    public ScanException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Abstraction over physical (WIA/TWAIN/eSCL) and simulated scanner hardware.
/// Implementations always write unaltered original PNG files to the output directory.
/// </summary>
public interface IScannerService
{
    Task<IReadOnlyList<ScannerDevice>> GetAvailableScannersAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScanResult>> ScanAsync(
        ScanSettings settings,
        string outputDirectory,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScanResult>> ImportImagesAsync(
        IReadOnlyList<string> filePaths,
        ScanSettings settings,
        string outputDirectory,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
