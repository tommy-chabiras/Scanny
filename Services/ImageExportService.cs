using System.IO;
using System.Windows.Media.Imaging;
using BetterScan.ImageProcessing;
using BetterScan.Models;

namespace BetterScan.Services;

public sealed class ImageExportService : IImageExportService
{
    private readonly IImageProcessor _imageProcessor;

    public ImageExportService(IImageProcessor imageProcessor)
    {
        _imageProcessor = imageProcessor ?? throw new ArgumentNullException(nameof(imageProcessor));
    }

    public Task ExportSinglePageAsync(
        ScannedPage page,
        string outputPath,
        ExportFormat format,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Output path is required.", nameof(outputPath));
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var bitmap = _imageProcessor.RenderFullResolution(page.OriginalFilePath, page.Adjustments);
            var encoder = CreateEncoder(format);
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
            encoder.Save(stream);
        }, cancellationToken);
    }

    public Task ExportMultiPageTiffAsync(
        IReadOnlyList<ScannedPage> pages,
        string outputTiffPath,
        IProgress<PdfExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("Cannot export a TIFF with no pages.");
        }

        return Task.Run(() =>
        {
            var encoder = new TiffBitmapEncoder
            {
                Compression = TiffCompressOption.Lzw
            };

            for (var i = 0; i < pages.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var page = pages[i];
                progress?.Report(new PdfExportProgress(
                    i + 1,
                    pages.Count,
                    $"Exporting page {i + 1} of {pages.Count} to TIFF..."));

                var bitmap = _imageProcessor.RenderFullResolution(page.OriginalFilePath, page.Adjustments);
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
            }

            var directory = Path.GetDirectoryName(outputTiffPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var stream = new FileStream(outputTiffPath, FileMode.Create, FileAccess.Write, FileShare.None);
            encoder.Save(stream);
        }, cancellationToken);
    }

    public Task<int> ExportPagesToFolderAsync(
        IReadOnlyList<ScannedPage> pages,
        string outputFolder,
        string fileNamePrefix,
        ExportFormat format,
        IProgress<PdfExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("Cannot export images with no pages.");
        }

        if (format is not (ExportFormat.Png or ExportFormat.Jpeg))
        {
            throw new NotSupportedException($"Folder export only supports PNG and JPEG formats (got {format}).");
        }

        var extension = format == ExportFormat.Png ? "png" : "jpg";
        var formatLabel = format == ExportFormat.Png ? "PNG" : "JPEG";

        return Task.Run(() =>
        {
            Directory.CreateDirectory(outputFolder);

            for (var i = 0; i < pages.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var page = pages[i];
                progress?.Report(new PdfExportProgress(
                    i + 1,
                    pages.Count,
                    $"Exporting page {i + 1} of {pages.Count} as {formatLabel}..."));

                var bitmap = _imageProcessor.RenderFullResolution(page.OriginalFilePath, page.Adjustments);
                var encoder = CreateEncoder(format);
                encoder.Frames.Add(BitmapFrame.Create(bitmap));

                var filePath = Path.Combine(outputFolder, $"{fileNamePrefix}_Page{i + 1:D2}.{extension}");
                using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
                encoder.Save(stream);
            }

            return pages.Count;
        }, cancellationToken);
    }

    private static BitmapEncoder CreateEncoder(ExportFormat format) => format switch
    {
        ExportFormat.Png => new PngBitmapEncoder(),
        ExportFormat.Jpeg => new JpegBitmapEncoder { QualityLevel = 92 },
        ExportFormat.Tiff => new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw },
        ExportFormat.Bmp => new BmpBitmapEncoder(),
        _ => throw new NotSupportedException($"Image export format '{format}' is not supported.")
    };
}
