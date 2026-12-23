using BetterScan.Models;

namespace BetterScan.Hardware;

/// <summary>
/// Aggregates real WIA scanner hardware ahead of simulated mock scanners,
/// routing scans to the appropriate backend and file imports to MockScannerService.
/// </summary>
public sealed class CompositeScannerService : IScannerService
{
    private readonly IScannerService _wiaScannerService;
    private readonly IScannerService _mockScannerService;
    private readonly object _sync = new();
    private HashSet<string> _wiaDeviceIds = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _mockDeviceIds = new(StringComparer.OrdinalIgnoreCase)
    {
        MockScannerService.FlatbedDeviceId,
        MockScannerService.FeederDeviceId
    };

    public CompositeScannerService(
        IScannerService wiaScannerService,
        IScannerService mockScannerService)
    {
        _wiaScannerService = wiaScannerService ?? throw new ArgumentNullException(nameof(wiaScannerService));
        _mockScannerService = mockScannerService ?? throw new ArgumentNullException(nameof(mockScannerService));
    }

    public async Task<IReadOnlyList<ScannerDevice>> GetAvailableScannersAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ScannerDevice> wiaDevices;
        try
        {
            wiaDevices = await _wiaScannerService.GetAvailableScannersAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            wiaDevices = Array.Empty<ScannerDevice>();
        }

        var mockDevices = await _mockScannerService.GetAvailableScannersAsync(cancellationToken).ConfigureAwait(false);

        lock (_sync)
        {
            _wiaDeviceIds = wiaDevices
                .Select(d => d.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            _mockDeviceIds = mockDevices
                .Select(d => d.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var combined = new List<ScannerDevice>(wiaDevices.Count + mockDevices.Count);
        combined.AddRange(wiaDevices);
        combined.AddRange(mockDevices);
        return combined;
    }

    public Task<IReadOnlyList<ScanResult>> ScanAsync(
        ScanSettings settings,
        string outputDirectory,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        bool routeToWia;
        lock (_sync)
        {
            var deviceId = settings.DeviceId;
            routeToWia = !string.IsNullOrWhiteSpace(deviceId)
                && (_wiaDeviceIds.Contains(deviceId) || !_mockDeviceIds.Contains(deviceId));
        }

        return routeToWia
            ? _wiaScannerService.ScanAsync(settings, outputDirectory, progress, cancellationToken)
            : _mockScannerService.ScanAsync(settings, outputDirectory, progress, cancellationToken);
    }

    public Task<IReadOnlyList<ScanResult>> ImportImagesAsync(
        IReadOnlyList<string> filePaths,
        ScanSettings settings,
        string outputDirectory,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return _mockScannerService.ImportImagesAsync(filePaths, settings, outputDirectory, progress, cancellationToken);
    }
}
