using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using BetterScan.Models;

namespace BetterScan.Hardware;

/// <summary>
/// Real Windows Image Acquisition (WIA 2.0) scanner adapter using late-bound COM
/// with zero extra NuGet dependencies. Keeps Hardware strictly decoupled from UI layers.
/// </summary>
public sealed class WiaScannerService : IScannerService
{
    private const string WiaDeviceManagerProgId = "WIA.DeviceManager";
    private const int ScannerDeviceType = 1;
    private const string WiaFormatPng = "{B96B3CAF-0728-11D3-9D7B-0000F81EF32E}";

    // WIA Device property IDs (Device.Properties)
    private const int PropDocumentHandlingCapabilities = 3086;
    private const int PropDocumentHandlingSelect = 3088;
    private const int PropPages = 3096;

    // WIA Item property IDs (Item.Properties)
    private const int PropCurrentIntent = 6146;
    private const int PropHorizontalResolution = 6147;
    private const int PropVerticalResolution = 6148;

    // Document handling flags
    private const int CapFeeder = 0x01;
    private const int CapDuplex = 0x04;
    private const int SelectFeeder = 0x01;
    private const int SelectFlatbed = 0x02;
    private const int SelectDuplex = 0x04;

    // WIA image intent flags
    private const int IntentColor = 1;
    private const int IntentGrayscale = 2;
    private const int IntentText = 4;

    // Common WIA HRESULT error codes
    private const int WiaErrorPaperJam = unchecked((int)0x80210002);
    private const int WiaErrorPaperEmpty = unchecked((int)0x80210003);
    private const int WiaErrorOffline = unchecked((int)0x80210005);
    private const int WiaErrorBusy = unchecked((int)0x80210006);
    private const int WiaErrorCoverOpen = unchecked((int)0x80210009);
    private const int WiaErrorUserIntervention = unchecked((int)0x8021000A);
    private const int WiaErrorNoDeviceAvailable = unchecked((int)0x80210015);
    private const int MaxFeederPages = 500;

    private static readonly int[] DefaultDpis = { 150, 200, 300, 600 };

    private readonly IRawImageConverter _imageConverter;

    public WiaScannerService(IRawImageConverter imageConverter)
    {
        _imageConverter = imageConverter ?? throw new ArgumentNullException(nameof(imageConverter));
    }

    public async Task<IReadOnlyList<ScannerDevice>> GetAvailableScannersAsync(CancellationToken cancellationToken = default)
    {
        var devices = await EnumerateWiaScannersAsync(cancellationToken).ConfigureAwait(false);
        if (devices.Count > 0)
        {
            return devices;
        }

        // Send a lightweight WS-Discovery multicast probe to help wake sleeping WSD network scanners.
        await SendWsDiscoveryProbeAsync(cancellationToken).ConfigureAwait(false);
        await Task.Delay(900, cancellationToken).ConfigureAwait(false);

        return await EnumerateWiaScannersAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SendWsDiscoveryProbeAsync(CancellationToken cancellationToken)
    {
        const string multicastAddress = "239.255.255.250";
        const int wsDiscoveryPort = 3702;

        try
        {
            var messageId = $"urn:uuid:{Guid.NewGuid()}";
            var probeXml =
                $"""
                <?xml version="1.0" encoding="utf-8"?>
                <soap:Envelope xmlns:soap="http://www.w3.org/2003/05/soap-envelope"
                               xmlns:wsa="http://schemas.xmlsoap.org/ws/2004/08/addressing"
                               xmlns:wsd="http://schemas.xmlsoap.org/ws/2005/04/discovery"
                               xmlns:wsdp="http://schemas.xmlsoap.org/ws/2006/02/devprof"
                               xmlns:wscn="http://schemas.microsoft.com/windows/2006/08/wdp/scan">
                  <soap:Header>
                    <wsa:To>urn:schemas-xmlsoap-org:ws:2005:04:discovery</wsa:To>
                    <wsa:Action>http://schemas.xmlsoap.org/ws/2005/04/discovery/Probe</wsa:Action>
                    <wsa:MessageID>{messageId}</wsa:MessageID>
                  </soap:Header>
                  <soap:Body>
                    <wsd:Probe>
                      <wsd:Types>wsdp:Device wscn:ScanDeviceType</wsd:Types>
                    </wsd:Probe>
                  </soap:Body>
                </soap:Envelope>
                """;

            var payload = Encoding.UTF8.GetBytes(probeXml);
            using var udpClient = new UdpClient(AddressFamily.InterNetwork);
            var endpoint = new IPEndPoint(IPAddress.Parse(multicastAddress), wsDiscoveryPort);
            await udpClient.SendAsync(payload, endpoint, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Non-fatal: network unavailable or multicast blocked.
        }
    }

    private Task<IReadOnlyList<ScannerDevice>> EnumerateWiaScannersAsync(CancellationToken cancellationToken)
    {
        return RunOnStaThreadAsync<IReadOnlyList<ScannerDevice>>(() =>
        {
            var devices = new List<ScannerDevice>();
            object? deviceManagerObj = null;
            object? deviceInfosObj = null;

            try
            {
                var dmType = Type.GetTypeFromProgID(WiaDeviceManagerProgId);
                if (dmType is null)
                {
                    return devices;
                }

                deviceManagerObj = Activator.CreateInstance(dmType);
                if (deviceManagerObj is null)
                {
                    return devices;
                }

                dynamic deviceManager = deviceManagerObj;
                deviceInfosObj = deviceManager.DeviceInfos;
                if (deviceInfosObj is null)
                {
                    return devices;
                }

                dynamic deviceInfos = deviceInfosObj;
                int count = deviceInfos.Count;

                for (var i = 1; i <= count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    object? deviceInfoObj = null;
                    object? infoPropsObj = null;
                    try
                    {
                        deviceInfoObj = deviceInfos[i];
                        if (deviceInfoObj is null)
                        {
                            continue;
                        }

                        dynamic deviceInfo = deviceInfoObj;
                        int deviceType = deviceInfo.Type;
                        if (deviceType != ScannerDeviceType)
                        {
                            continue;
                        }

                        string deviceId = Convert.ToString(deviceInfo.DeviceID) ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(deviceId))
                        {
                            continue;
                        }

                        infoPropsObj = deviceInfo.Properties;
                        var name = ReadPropertyString(infoPropsObj, "Name");
                        var description = ReadPropertyString(infoPropsObj, "Description");
                        var manufacturer = ReadPropertyString(infoPropsObj, "Manufacturer");
                        var caps = ReadPropertyInt(infoPropsObj, PropDocumentHandlingCapabilities);
                        var supportedDpis = DefaultDpis;

                        // If DeviceInfo doesn't expose capabilities, try a best-effort connect to inspect them.
                        if (!caps.HasValue)
                        {
                            TryReadConnectedCapabilities(deviceInfo, out caps, out supportedDpis);
                        }

                        var displayName = !string.IsNullOrWhiteSpace(name)
                            ? name!
                            : !string.IsNullOrWhiteSpace(description)
                                ? description!
                                : !string.IsNullOrWhiteSpace(manufacturer)
                                    ? $"{manufacturer} Scanner"
                                    : "WIA Scanner";

                        var fullDescription = BuildDescription(description, manufacturer);
                        var capFlags = caps ?? 0;

                        devices.Add(new ScannerDevice
                        {
                            Id = deviceId,
                            Name = displayName,
                            Description = fullDescription,
                            IsMock = false,
                            SupportsFeeder = (capFlags & CapFeeder) != 0,
                            SupportsDuplex = (capFlags & CapDuplex) != 0,
                            SupportedDpis = supportedDpis
                        });
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        // Skip unreadable WIA device entries without failing startup discovery.
                    }
                    finally
                    {
                        SafeReleaseComObject(infoPropsObj);
                        SafeReleaseComObject(deviceInfoObj);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // WIA service stopped, unavailable, or no scanners attached: fail gracefully with empty list.
                return Array.Empty<ScannerDevice>();
            }
            finally
            {
                SafeReleaseComObject(deviceInfosObj);
                SafeReleaseComObject(deviceManagerObj);
            }

            return devices;
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<ScanResult>> ScanAsync(
        ScanSettings settings,
        string outputDirectory,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrWhiteSpace(settings.DeviceId))
        {
            throw new ScanException("No WIA scanner device was selected.");
        }

        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new ScanException("Output directory for scanned originals cannot be empty.");
        }

        Directory.CreateDirectory(outputDirectory);

        var tempFiles = new List<(string TempPath, string SourceName)>();
        try
        {
            var acquired = await RunOnStaThreadAsync(
                () => AcquirePagesToTempFiles(settings, progress, cancellationToken),
                cancellationToken).ConfigureAwait(false);

            tempFiles.AddRange(acquired);

            if (tempFiles.Count == 0)
            {
                return Array.Empty<ScanResult>();
            }

            var results = new List<ScanResult>(tempFiles.Count);
            for (var i = 0; i < tempFiles.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var pageNumber = i + 1;
                var (tempPath, sourceName) = tempFiles[i];
                var displayName = $"Scan Page {pageNumber}";

                progress?.Report(new ScanProgress(
                    pageNumber,
                    tempFiles.Count,
                    $"Saving scanned page {pageNumber} of {tempFiles.Count}...",
                    (double)i / tempFiles.Count));

                var destPngPath = Path.Combine(outputDirectory, $"original_{Guid.NewGuid():N}.png");
                ConvertedImageInfo converted;
                try
                {
                    converted = await _imageConverter
                        .ConvertToOriginalPngAsync(tempPath, destPngPath, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new ScanException($"Failed to save scanned page {pageNumber} as an unaltered PNG.", ex);
                }

                results.Add(new ScanResult(
                    converted.OutputPngPath,
                    displayName,
                    converted.Width,
                    converted.Height,
                    settings.Dpi,
                    sourceName,
                    DateTimeOffset.UtcNow));

                progress?.Report(new ScanProgress(
                    pageNumber,
                    tempFiles.Count,
                    $"Scanned page {pageNumber} of {tempFiles.Count}.",
                    (double)pageNumber / tempFiles.Count));
            }

            return results;
        }
        finally
        {
            foreach (var (tempPath, _) in tempFiles)
            {
                TryDeleteFile(tempPath);
            }
        }
    }

    public Task<IReadOnlyList<ScanResult>> ImportImagesAsync(
        IReadOnlyList<string> filePaths,
        ScanSettings settings,
        string outputDirectory,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        throw new ScanException("Direct image file import is not supported by WIA hardware scanners.");
    }

    private static List<(string TempPath, string SourceName)> AcquirePagesToTempFiles(
        ScanSettings settings,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var savedTempFiles = new List<(string TempPath, string SourceName)>();
        object? deviceManagerObj = null;
        object? deviceInfosObj = null;
        object? targetDeviceInfoObj = null;
        object? targetInfoPropsObj = null;
        object? deviceObj = null;
        object? devicePropsObj = null;
        object? itemsObj = null;
        object? itemObj = null;
        object? itemPropsObj = null;

        try
        {
            progress?.Report(new ScanProgress(0, 1, "Connecting to WIA scanner...", 0.05));

            var dmType = Type.GetTypeFromProgID(WiaDeviceManagerProgId)
                ?? throw new ScanException("Windows Image Acquisition (WIA) is not available on this system.");

            deviceManagerObj = Activator.CreateInstance(dmType)
                ?? throw new ScanException("Could not initialize WIA DeviceManager.");

            dynamic deviceManager = deviceManagerObj;
            deviceInfosObj = deviceManager.DeviceInfos;
            dynamic deviceInfos = deviceInfosObj;
            int count = deviceInfos.Count;

            string sourceName = "WIA Scanner";
            for (var i = 1; i <= count; i++)
            {
                object? candidateObj = null;
                object? candidatePropsObj = null;
                try
                {
                    candidateObj = deviceInfos[i];
                    if (candidateObj is null) continue;

                    dynamic candidate = candidateObj;
                    int type = candidate.Type;
                    if (type != ScannerDeviceType) continue;

                    string id = Convert.ToString(candidate.DeviceID) ?? string.Empty;
                    if (string.Equals(id, settings.DeviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        targetDeviceInfoObj = candidateObj;
                        candidateObj = null; // Ownership transferred
                        candidatePropsObj = ((dynamic)targetDeviceInfoObj).Properties;
                        sourceName = ReadPropertyString(candidatePropsObj, "Name")
                            ?? ReadPropertyString(candidatePropsObj, "Description")
                            ?? "WIA Scanner";
                        targetInfoPropsObj = candidatePropsObj;
                        candidatePropsObj = null;
                        break;
                    }
                }
                finally
                {
                    SafeReleaseComObject(candidatePropsObj);
                    SafeReleaseComObject(candidateObj);
                }
            }

            if (targetDeviceInfoObj is null)
            {
                throw new ScanException("Selected scanner is not connected or no longer available. Try clicking Refresh.");
            }

            dynamic targetDeviceInfo = targetDeviceInfoObj;
            deviceObj = targetDeviceInfo.Connect();
            if (deviceObj is null)
            {
                throw new ScanException($"Could not connect to scanner '{sourceName}'.");
            }

            dynamic device = deviceObj;
            devicePropsObj = device.Properties;

            var isFeeder = settings.Source is ScanSource.Feeder or ScanSource.Duplex;
            var handlingSelect = settings.Source switch
            {
                ScanSource.Duplex => SelectFeeder | SelectDuplex,
                ScanSource.Feeder => SelectFeeder,
                _ => SelectFlatbed
            };

            // Best-effort device-level source selection
            TrySetPropertyValue(devicePropsObj, PropDocumentHandlingSelect, handlingSelect);
            if (isFeeder)
            {
                TrySetPropertyValue(devicePropsObj, PropPages, 1);
            }

            itemsObj = device.Items;
            dynamic items = itemsObj;
            if ((int)items.Count < 1)
            {
                throw new ScanException($"Scanner '{sourceName}' exposed no scannable items.");
            }

            itemObj = items[1];
            dynamic item = itemObj;
            itemPropsObj = item.Properties;

            // Best-effort item-level DPI and color mode
            var intent = settings.ColorMode switch
            {
                ColorMode.Grayscale => IntentGrayscale,
                ColorMode.BlackAndWhite => IntentText,
                _ => IntentColor
            };
            TrySetPropertyValue(itemPropsObj, PropCurrentIntent, intent);
            var supportedDpis = ReadSupportedDpis(itemPropsObj, PropHorizontalResolution);
            var targetDpi = supportedDpis.Length > 0 && !supportedDpis.Contains(settings.Dpi)
                ? supportedDpis.OrderBy(d => Math.Abs(d - settings.Dpi)).First()
                : settings.Dpi;
            TrySetPropertyValue(itemPropsObj, PropHorizontalResolution, targetDpi);
            TrySetPropertyValue(itemPropsObj, PropVerticalResolution, targetDpi);

            var pageNumber = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                pageNumber++;

                progress?.Report(new ScanProgress(
                    pageNumber,
                    isFeeder ? Math.Max(pageNumber, 1) : 1,
                    isFeeder ? $"Scanning page {pageNumber} from feeder..." : "Scanning page from flatbed...",
                    0.15));

                object? imageFileObj = null;
                string? tempPath = null;
                try
                {
                    imageFileObj = TransferImage(item);
                    if (imageFileObj is null)
                    {
                        break;
                    }

                    dynamic imageFile = imageFileObj;
                    var ext = GetSafeExtension(imageFile);
                    tempPath = Path.Combine(Path.GetTempPath(), $"betterscan_wia_{Guid.NewGuid():N}.{ext}");
                    imageFile.SaveFile(tempPath);
                    savedTempFiles.Add((tempPath, sourceName));
                    tempPath = null; // Owned by savedTempFiles now
                }
                catch (COMException ex) when (isFeeder && ex.ErrorCode == WiaErrorPaperEmpty)
                {
                    if (savedTempFiles.Count == 0)
                    {
                        throw TranslateComException(ex, sourceName);
                    }
                    // Normal end of ADF batch.
                    break;
                }
                finally
                {
                    if (tempPath is not null)
                    {
                        TryDeleteFile(tempPath);
                    }
                    SafeReleaseComObject(imageFileObj);
                }

                if (!isFeeder || pageNumber >= MaxFeederPages)
                {
                    break;
                }
            }

            return savedTempFiles;
        }
        catch (OperationCanceledException)
        {
            foreach (var (tempPath, _) in savedTempFiles)
            {
                TryDeleteFile(tempPath);
            }
            throw;
        }
        catch (ScanException)
        {
            foreach (var (tempPath, _) in savedTempFiles)
            {
                TryDeleteFile(tempPath);
            }
            throw;
        }
        catch (COMException ex)
        {
            foreach (var (tempPath, _) in savedTempFiles)
            {
                TryDeleteFile(tempPath);
            }
            throw TranslateComException(ex, "WIA Scanner");
        }
        catch (Exception ex)
        {
            foreach (var (tempPath, _) in savedTempFiles)
            {
                TryDeleteFile(tempPath);
            }
            throw new ScanException($"WIA scan failed: {ex.Message}", ex);
        }
        finally
        {
            SafeReleaseComObject(itemPropsObj);
            SafeReleaseComObject(itemObj);
            SafeReleaseComObject(itemsObj);
            SafeReleaseComObject(devicePropsObj);
            SafeReleaseComObject(deviceObj);
            SafeReleaseComObject(targetInfoPropsObj);
            SafeReleaseComObject(targetDeviceInfoObj);
            SafeReleaseComObject(deviceInfosObj);
            SafeReleaseComObject(deviceManagerObj);
        }
    }

    private static object? TransferImage(dynamic item)
    {
        try
        {
            return item.Transfer(WiaFormatPng);
        }
        catch (COMException ex) when (!IsTerminalWiaError(ex.ErrorCode))
        {
            // Fallback to driver's default transfer format if explicit PNG transfer is rejected.
            return item.Transfer();
        }
    }

    private static bool IsTerminalWiaError(int errorCode) => errorCode is
        WiaErrorPaperEmpty or
        WiaErrorPaperJam or
        WiaErrorOffline or
        WiaErrorBusy or
        WiaErrorCoverOpen or
        WiaErrorUserIntervention or
        WiaErrorNoDeviceAvailable;

    private static ScanException TranslateComException(COMException ex, string sourceName)
    {
        var message = ex.ErrorCode switch
        {
            WiaErrorPaperEmpty => $"No document detected in '{sourceName}'. Load paper and try again.",
            WiaErrorPaperJam => $"Paper jam detected in '{sourceName}'. Clear the jam and try again.",
            WiaErrorOffline => $"'{sourceName}' is offline or unreachable. Check power and network/USB connection.",
            WiaErrorBusy => $"'{sourceName}' is busy. Wait for the current job to finish and try again.",
            WiaErrorCoverOpen => $"Scanner cover is open on '{sourceName}'. Close the cover and try again.",
            WiaErrorUserIntervention => $"'{sourceName}' requires user attention before scanning can continue.",
            WiaErrorNoDeviceAvailable => "No scanner device is available. Make sure it is powered on and connected.",
            _ => $"Scanner error (0x{ex.ErrorCode:X8}): {ex.Message}"
        };

        return new ScanException(message, ex);
    }

    private static void TryReadConnectedCapabilities(
        dynamic deviceInfo,
        out int? capabilities,
        out int[] supportedDpis)
    {
        capabilities = null;
        supportedDpis = DefaultDpis;

        object? deviceObj = null;
        object? devicePropsObj = null;
        object? itemsObj = null;
        object? itemObj = null;
        object? itemPropsObj = null;

        try
        {
            deviceObj = deviceInfo.Connect();
            if (deviceObj is null) return;

            dynamic device = deviceObj;
            devicePropsObj = device.Properties;
            capabilities = ReadPropertyInt(devicePropsObj, PropDocumentHandlingCapabilities);

            itemsObj = device.Items;
            if (itemsObj is not null)
            {
                dynamic items = itemsObj;
                if ((int)items.Count >= 1)
                {
                    itemObj = items[1];
                    itemPropsObj = ((dynamic)itemObj).Properties;
                    var detectedDpis = ReadSupportedDpis(itemPropsObj, PropHorizontalResolution);
                    if (detectedDpis.Length > 0)
                    {
                        supportedDpis = detectedDpis;
                    }
                }
            }
        }
        catch
        {
            // Leave defaults when a device cannot be opened during enumeration.
        }
        finally
        {
            SafeReleaseComObject(itemPropsObj);
            SafeReleaseComObject(itemObj);
            SafeReleaseComObject(itemsObj);
            SafeReleaseComObject(devicePropsObj);
            SafeReleaseComObject(deviceObj);
        }
    }

    private static int[] ReadSupportedDpis(object? propertiesObj, int propertyId)
    {
        if (propertiesObj is null) return DefaultDpis;

        var dpis = new SortedSet<int>();
        dynamic properties = propertiesObj;

        try
        {
            int count = properties.Count;
            for (var i = 1; i <= count; i++)
            {
                object? propObj = null;
                object? subTypeValuesObj = null;
                try
                {
                    propObj = properties[i];
                    if (propObj is null) continue;

                    dynamic prop = propObj;
                    int id = prop.PropertyID;
                    if (id != propertyId) continue;

                    int subType = prop.SubType;
                    if (subType == 2) // ListSubType
                    {
                        subTypeValuesObj = prop.SubTypeValues;
                        if (subTypeValuesObj is not null)
                        {
                            dynamic values = subTypeValuesObj;
                            int valueCount = values.Count;
                            for (var j = 1; j <= valueCount; j++)
                            {
                                var val = Convert.ToInt32(values[j]);
                                if (val > 0) dpis.Add(val);
                            }
                        }
                    }
                    else if (subType == 1) // RangeSubType
                    {
                        int min = Convert.ToInt32(prop.SubTypeMin);
                        int max = Convert.ToInt32(prop.SubTypeMax);
                        foreach (var dpi in DefaultDpis)
                        {
                            if (dpi >= min && dpi <= max) dpis.Add(dpi);
                        }
                    }
                    break;
                }
                finally
                {
                    SafeReleaseComObject(subTypeValuesObj);
                    SafeReleaseComObject(propObj);
                }
            }
        }
        catch
        {
            return DefaultDpis;
        }

        return dpis.Count > 0 ? dpis.ToArray() : DefaultDpis;
    }

    private static string? ReadPropertyString(object? propertiesObj, string propertyName)
    {
        if (propertiesObj is null) return null;

        dynamic properties = propertiesObj;
        try
        {
            int count = properties.Count;
            for (var i = 1; i <= count; i++)
            {
                object? propObj = null;
                try
                {
                    propObj = properties[i];
                    if (propObj is null) continue;

                    dynamic prop = propObj;
                    string? name = Convert.ToString(prop.Name);
                    if (string.Equals(name, propertyName, StringComparison.OrdinalIgnoreCase))
                    {
                        return Convert.ToString(prop.Value)?.Trim();
                    }
                }
                finally
                {
                    SafeReleaseComObject(propObj);
                }
            }
        }
        catch
        {
            // Ignore property lookup failures.
        }

        return null;
    }

    private static int? ReadPropertyInt(object? propertiesObj, int propertyId)
    {
        if (propertiesObj is null) return null;

        dynamic properties = propertiesObj;
        try
        {
            int count = properties.Count;
            for (var i = 1; i <= count; i++)
            {
                object? propObj = null;
                try
                {
                    propObj = properties[i];
                    if (propObj is null) continue;

                    dynamic prop = propObj;
                    int id = prop.PropertyID;
                    if (id == propertyId)
                    {
                        return Convert.ToInt32(prop.Value);
                    }
                }
                finally
                {
                    SafeReleaseComObject(propObj);
                }
            }
        }
        catch
        {
            // Ignore property lookup failures.
        }

        return null;
    }

    private static void TrySetPropertyValue(object? propertiesObj, int propertyId, object value)
    {
        if (propertiesObj is null) return;

        dynamic properties = propertiesObj;
        try
        {
            int count = properties.Count;
            for (var i = 1; i <= count; i++)
            {
                object? propObj = null;
                try
                {
                    propObj = properties[i];
                    if (propObj is null) continue;

                    dynamic prop = propObj;
                    int id = prop.PropertyID;
                    if (id == propertyId)
                    {
                        prop.Value = value;
                        return;
                    }
                }
                catch
                {
                    // Best-effort property application.
                    return;
                }
                finally
                {
                    SafeReleaseComObject(propObj);
                }
            }
        }
        catch
        {
            // Best-effort property application.
        }
    }

    private static string BuildDescription(string? description, string? manufacturer)
    {
        var hasDesc = !string.IsNullOrWhiteSpace(description);
        var hasMfg = !string.IsNullOrWhiteSpace(manufacturer);

        if (hasMfg && hasDesc && !description!.Contains(manufacturer!, StringComparison.OrdinalIgnoreCase))
        {
            return $"{manufacturer} — {description} (WIA)";
        }

        if (hasDesc)
        {
            return $"{description} (WIA)";
        }

        if (hasMfg)
        {
            return $"{manufacturer} WIA Scanner";
        }

        return "Windows Image Acquisition (WIA) scanner.";
    }

    private static string GetSafeExtension(dynamic imageFile)
    {
        try
        {
            string? ext = Convert.ToString(imageFile.FileExtension)?.Trim().TrimStart('.');
            if (!string.IsNullOrWhiteSpace(ext) && ext.All(char.IsLetterOrDigit))
            {
                return ext.ToLowerInvariant();
            }
        }
        catch
        {
            // Fallback below.
        }

        return "png";
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort temp file cleanup.
        }
    }

    private static void SafeReleaseComObject(object? comObj)
    {
        if (comObj is null) return;
        try
        {
            if (Marshal.IsComObject(comObj))
            {
                Marshal.ReleaseComObject(comObj);
            }
        }
        catch
        {
            // Ignore cleanup failures.
        }
    }

    private static Task<T> RunOnStaThreadAsync<T>(Func<T> action, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<T>(cancellationToken);
        }

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                tcs.TrySetResult(action());
            }
            catch (OperationCanceledException ex)
            {
                tcs.TrySetCanceled(ex.CancellationToken.CanBeCanceled ? ex.CancellationToken : cancellationToken);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "BetterScan.WIA"
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
