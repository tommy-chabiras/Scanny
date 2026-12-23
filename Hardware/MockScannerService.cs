using System.IO;
using BetterScan.Models;

namespace BetterScan.Hardware;

/// <summary>
/// Simulated scanner hardware that imports test images from disk as unaltered original PNG scans.
/// Keeps Hardware strictly decoupled from UI dialogs via an injected file-picker callback.
/// </summary>
public sealed class MockScannerService : IScannerService
{
    public const string FlatbedDeviceId = "mock-flatbed-01";
    public const string FeederDeviceId = "mock-adf-02";

    private readonly IRawImageConverter _imageConverter;
    private readonly Func<bool, IReadOnlyList<string>> _pickImagesFunc;

    private static readonly IReadOnlyList<ScannerDevice> Devices = new[]
    {
        new ScannerDevice
        {
            Id = FlatbedDeviceId,
            Name = "Mock Flatbed Scanner (Import Image)",
            Description = "Simulated flatbed scanner that imports a test image as a scanned PNG.",
            IsMock = true,
            SupportsFeeder = false,
            SupportsDuplex = false,
            SupportedDpis = new[] { 150, 200, 300, 600 }
        },
        new ScannerDevice
        {
            Id = FeederDeviceId,
            Name = "Mock ADF Feeder (Batch Import)",
            Description = "Simulated document feeder that imports multiple test images sequentially.",
            IsMock = true,
            SupportsFeeder = true,
            SupportsDuplex = true,
            SupportedDpis = new[] { 150, 200, 300, 600 }
        }
    };

    public MockScannerService(
        IRawImageConverter imageConverter,
        Func<bool, IReadOnlyList<string>> pickImagesFunc)
    {
        _imageConverter = imageConverter ?? throw new ArgumentNullException(nameof(imageConverter));
        _pickImagesFunc = pickImagesFunc ?? throw new ArgumentNullException(nameof(pickImagesFunc));
    }

    public Task<IReadOnlyList<ScannerDevice>> GetAvailableScannersAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Devices);

    public async Task<IReadOnlyList<ScanResult>> ScanAsync(
        ScanSettings settings,
        string outputDirectory,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var allowMultiple = settings.DeviceId == FeederDeviceId || settings.Source != ScanSource.Flatbed;
        var selectedFiles = _pickImagesFunc(allowMultiple);

        if (selectedFiles.Count == 0)
        {
            return Array.Empty<ScanResult>();
        }

        return await ImportImagesAsync(selectedFiles, settings, outputDirectory, progress, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScanResult>> ImportImagesAsync(
        IReadOnlyList<string> filePaths,
        ScanSettings settings,
        string outputDirectory,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new ScanException("Output directory for scanned originals cannot be empty.");
        }

        Directory.CreateDirectory(outputDirectory);
        var results = new List<ScanResult>(filePaths.Count);
        var device = Devices.FirstOrDefault(d => d.Id == settings.DeviceId) ?? Devices[0];

        for (var i = 0; i < filePaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourcePath = filePaths[i];
            if (!File.Exists(sourcePath))
            {
                throw new ScanException($"Image file not found: {sourcePath}");
            }

            var pageNumber = i + 1;
            var fileName = Path.GetFileNameWithoutExtension(sourcePath);

            progress?.Report(new ScanProgress(
                pageNumber,
                filePaths.Count,
                $"Scanning page {pageNumber} of {filePaths.Count} ({fileName})...",
                (double)i / filePaths.Count));

            // Brief realistic simulated scan delay proportional to DPI
            var delayMs = settings.Dpi >= 600 ? 280 : settings.Dpi >= 300 ? 180 : 100;
            await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);

            var destinationPath = Path.Combine(outputDirectory, $"original_{Guid.NewGuid():N}.png");
            ConvertedImageInfo converted;
            try
            {
                converted = await _imageConverter
                    .ConvertToOriginalPngAsync(sourcePath, destinationPath, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new ScanException($"Failed to import '{Path.GetFileName(sourcePath)}' as a scanned PNG.", ex);
            }

            results.Add(new ScanResult(
                converted.OutputPngPath,
                fileName,
                converted.Width,
                converted.Height,
                settings.Dpi,
                device.Name,
                DateTimeOffset.UtcNow));

            progress?.Report(new ScanProgress(
                pageNumber,
                filePaths.Count,
                $"Scanned page {pageNumber} of {filePaths.Count}.",
                (double)pageNumber / filePaths.Count));
        }

        return results;
    }
}
