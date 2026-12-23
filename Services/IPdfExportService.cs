using BetterScan.Models;

namespace BetterScan.Services;

public sealed record PdfExportProgress(int CurrentPage, int TotalPages, string Message);

public interface IPdfExportService
{
    Task ExportAsync(
        IReadOnlyList<ScannedPage> pages,
        string outputPdfPath,
        PaperSize paperSize,
        IProgress<PdfExportProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
