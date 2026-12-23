using BetterScan.Models;

namespace BetterScan.Services;

public interface IImageExportService
{
    Task ExportSinglePageAsync(
        ScannedPage page,
        string outputPath,
        ExportFormat format,
        CancellationToken cancellationToken = default);

    Task ExportMultiPageTiffAsync(
        IReadOnlyList<ScannedPage> pages,
        string outputTiffPath,
        IProgress<PdfExportProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<int> ExportPagesToFolderAsync(
        IReadOnlyList<ScannedPage> pages,
        string outputFolder,
        string fileNamePrefix,
        ExportFormat format,
        IProgress<PdfExportProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
