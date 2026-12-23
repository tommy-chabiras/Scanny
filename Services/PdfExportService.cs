using System.IO;
using BetterScan.ImageProcessing;
using BetterScan.Models;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;

namespace BetterScan.Services;

public sealed class PdfExportService : IPdfExportService
{
    private readonly IImageProcessor _imageProcessor;

    public PdfExportService(IImageProcessor imageProcessor)
    {
        _imageProcessor = imageProcessor ?? throw new ArgumentNullException(nameof(imageProcessor));
    }

    public Task ExportAsync(
        IReadOnlyList<ScannedPage> pages,
        string outputPdfPath,
        PaperSize paperSize,
        IProgress<PdfExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("Cannot export a PDF with no pages.");
        }

        return Task.Run(() =>
        {
            using var document = new PdfDocument();
            document.Info.Title = Path.GetFileNameWithoutExtension(outputPdfPath);
            document.Info.Creator = "BetterScan";
            document.Info.CreationDate = DateTime.Now;

            for (var i = 0; i < pages.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var scanned = pages[i];
                progress?.Report(new PdfExportProgress(
                    i + 1,
                    pages.Count,
                    $"Exporting page {i + 1} of {pages.Count}..."));

                var rendered = _imageProcessor.RenderForExport(scanned.OriginalFilePath, scanned.Adjustments);

                var pdfPage = document.AddPage();
                var isLandscape = rendered.Width > rendered.Height;
                var (pageWidthPt, pageHeightPt) = ResolvePageDimensionsPoints(
                    paperSize,
                    rendered.Width,
                    rendered.Height,
                    scanned.Dpi,
                    isLandscape);

                pdfPage.Width = XUnit.FromPoint(pageWidthPt);
                pdfPage.Height = XUnit.FromPoint(pageHeightPt);

                using var gfx = XGraphics.FromPdfPage(pdfPage);
                using var xImage = XImage.FromStream(() => new MemoryStream(rendered.PngBytes));

                // Fit image proportionally inside page bounds (full-bleed for Auto, clean centered fit for fixed sizes)
                var scale = Math.Min(pageWidthPt / rendered.Width, pageHeightPt / rendered.Height);
                var drawWidth = rendered.Width * scale;
                var drawHeight = rendered.Height * scale;
                var drawX = (pageWidthPt - drawWidth) / 2.0;
                var drawY = (pageHeightPt - drawHeight) / 2.0;

                gfx.DrawImage(xImage, drawX, drawY, drawWidth, drawHeight);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(outputPdfPath)!);
            document.Save(outputPdfPath);
        }, cancellationToken);
    }

    private static (double WidthPt, double HeightPt) ResolvePageDimensionsPoints(
        PaperSize paperSize,
        int pixelWidth,
        int pixelHeight,
        int dpi,
        bool isLandscape)
    {
        var safeDpi = dpi > 0 ? dpi : 300;
        var (w, h) = paperSize switch
        {
            PaperSize.Letter => (8.5 * 72.0, 11.0 * 72.0),
            PaperSize.A4 => (210.0 / 25.4 * 72.0, 297.0 / 25.4 * 72.0),
            PaperSize.Legal => (8.5 * 72.0, 14.0 * 72.0),
            _ => (pixelWidth / (double)safeDpi * 72.0, pixelHeight / (double)safeDpi * 72.0)
        };

        if (paperSize != PaperSize.Auto && isLandscape && h > w)
        {
            return (h, w);
        }

        return (w, h);
    }
}
