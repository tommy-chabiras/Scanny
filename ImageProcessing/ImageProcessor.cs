using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BetterScan.Hardware;
using BetterScan.Models;

namespace BetterScan.ImageProcessing;

public sealed class ImageProcessor : IImageProcessor, IRawImageConverter
{
    public Task<ConvertedImageInfo> ConvertToOriginalPngAsync(
        string sourceImagePath,
        string outputPngPath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(sourceImagePath, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();

            Directory.CreateDirectory(Path.GetDirectoryName(outputPngPath)!);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new FileStream(outputPngPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                encoder.Save(stream);
            }

            return new ConvertedImageInfo(outputPngPath, bitmap.PixelWidth, bitmap.PixelHeight);
        }, cancellationToken);
    }

    public BitmapSource LoadOriginal(string originalPngPath)
    {
        using var stream = new FileStream(originalPngPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    public (int Width, int Height) GetImageDimensions(string pngPath)
    {
        using var stream = new FileStream(pngPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        return (frame.PixelWidth, frame.PixelHeight);
    }

    public BitmapSource RenderPreview(
        string originalPngPath,
        PageAdjustments adjustments,
        int maxPixelDimension = 1800)
    {
        return ApplyPipeline(originalPngPath, adjustments, maxPixelDimension);
    }

    public BitmapSource RenderThumbnail(
        string originalPngPath,
        PageAdjustments adjustments,
        int maxPixelDimension = 220)
    {
        return ApplyPipeline(originalPngPath, adjustments, maxPixelDimension);
    }

    public EncodedPageImage RenderForExport(
        string originalPngPath,
        PageAdjustments adjustments)
    {
        var processed = ApplyPipeline(originalPngPath, adjustments, maxPixelDimension: 0);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(processed));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return new EncodedPageImage(ms.ToArray(), processed.PixelWidth, processed.PixelHeight);
    }

    public BitmapSource RenderFullResolution(
        string originalPngPath,
        PageAdjustments adjustments)
    {
        return ApplyPipeline(originalPngPath, adjustments, maxPixelDimension: 0);
    }

    private BitmapSource ApplyPipeline(string originalPngPath, PageAdjustments adjustments, int maxPixelDimension)
    {
        var source = LoadOriginal(originalPngPath);

        // 1. Apply lossless 90-degree rotation
        var rotation = PageAdjustments.NormalizeRotation(adjustments.RotationDegrees);
        if (rotation != 0)
        {
            var rotated = new TransformedBitmap(source, new RotateTransform(rotation));
            rotated.Freeze();
            source = rotated;
        }

        // 1b. Apply lossless horizontal/vertical flip
        if (adjustments.FlipHorizontal || adjustments.FlipVertical)
        {
            var flipped = new TransformedBitmap(
                source,
                new ScaleTransform(
                    adjustments.FlipHorizontal ? -1.0 : 1.0,
                    adjustments.FlipVertical ? -1.0 : 1.0));
            flipped.Freeze();
            source = flipped;
        }

        // 2. Apply normalized non-destructive crop
        var crop = adjustments.Crop.Clamp();
        if (!crop.IsFull)
        {
            var x = (int)Math.Round(crop.Left * source.PixelWidth);
            var y = (int)Math.Round(crop.Top * source.PixelHeight);
            var w = (int)Math.Round(crop.Width * source.PixelWidth);
            var h = (int)Math.Round(crop.Height * source.PixelHeight);

            x = Math.Clamp(x, 0, Math.Max(0, source.PixelWidth - 1));
            y = Math.Clamp(y, 0, Math.Max(0, source.PixelHeight - 1));
            w = Math.Clamp(w, 1, source.PixelWidth - x);
            h = Math.Clamp(h, 1, source.PixelHeight - y);

            var cropped = new CroppedBitmap(source, new Int32Rect(x, y, w, h));
            cropped.Freeze();
            source = cropped;
        }

        // 3. Downscale for responsive preview/thumbnail before pixel adjustment pass
        if (maxPixelDimension > 0)
        {
            var maxSide = Math.Max(source.PixelWidth, source.PixelHeight);
            if (maxSide > maxPixelDimension)
            {
                var scale = (double)maxPixelDimension / maxSide;
                var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                scaled.Freeze();
                source = scaled;
            }
        }

        // 4. Apply non-destructive color/tone/cleanup filters
        var needsTonePass =
            Math.Abs(adjustments.Brightness) >= 0.01 ||
            Math.Abs(adjustments.Contrast) >= 0.01 ||
            adjustments.Cleanup != CleanupFilter.None;

        if (!needsTonePass)
        {
            return source;
        }

        return ApplyToneAndCleanup(source, adjustments);
    }

    private static BitmapSource ApplyToneAndCleanup(BitmapSource source, PageAdjustments adjustments)
    {
        var formatted = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        var width = formatted.PixelWidth;
        var height = formatted.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[height * stride];
        formatted.CopyPixels(pixels, stride, 0);

        // Precompute luminance histogram if auto-contrast or document-clean is requested
        byte autoLow = 0;
        byte autoHigh = 255;
        if (adjustments.Cleanup is CleanupFilter.AutoContrast or CleanupFilter.DocumentClean)
        {
            (autoLow, autoHigh) = ComputePercentileLevels(pixels, 0.015, 0.985);
        }

        var brightnessOffset = adjustments.Brightness * 1.2; // -120..+120
        var c = Math.Clamp(adjustments.Contrast, -100, 100) * 1.2;
        var contrastFactor = (259.0 * (c + 255.0)) / (255.0 * (259.0 - c));
        var useStretch = autoHigh > autoLow + 10 &&
                         adjustments.Cleanup is CleanupFilter.AutoContrast or CleanupFilter.DocumentClean;
        var stretchScale = useStretch ? 255.0 / (autoHigh - autoLow) : 1.0;

        // Threshold for B&W cleanup
        byte bwThreshold = 165;
        if (adjustments.Cleanup == CleanupFilter.BlackAndWhite)
        {
            bwThreshold = ComputeOtsuThreshold(pixels);
        }

        for (var i = 0; i < pixels.Length; i += 4)
        {
            double b = pixels[i];
            double g = pixels[i + 1];
            double r = pixels[i + 2];

            if (useStretch)
            {
                b = Math.Clamp((b - autoLow) * stretchScale, 0, 255);
                g = Math.Clamp((g - autoLow) * stretchScale, 0, 255);
                r = Math.Clamp((r - autoLow) * stretchScale, 0, 255);
            }

            if (adjustments.Cleanup == CleanupFilter.DocumentClean)
            {
                // Push near-white paper backgrounds cleanly to white while deepening ink
                var lum = 0.299 * r + 0.587 * g + 0.114 * b;
                if (lum > 195)
                {
                    var boost = (lum - 195) / 60.0;
                    r = r + (255 - r) * boost * 0.95;
                    g = g + (255 - g) * boost * 0.95;
                    b = b + (255 - b) * boost * 0.95;
                }
                else if (lum < 120)
                {
                    r *= 0.88;
                    g *= 0.88;
                    b *= 0.88;
                }
            }

            // Brightness + contrast
            r = Math.Clamp(contrastFactor * (r - 128.0) + 128.0 + brightnessOffset, 0, 255);
            g = Math.Clamp(contrastFactor * (g - 128.0) + 128.0 + brightnessOffset, 0, 255);
            b = Math.Clamp(contrastFactor * (b - 128.0) + 128.0 + brightnessOffset, 0, 255);

            if (adjustments.Cleanup == CleanupFilter.Grayscale)
            {
                var lum = Math.Clamp(0.299 * r + 0.587 * g + 0.114 * b, 0, 255);
                r = g = b = lum;
            }
            else if (adjustments.Cleanup == CleanupFilter.BlackAndWhite)
            {
                var lum = 0.299 * r + 0.587 * g + 0.114 * b;
                var val = lum >= bwThreshold ? 255.0 : 0.0;
                r = g = b = val;
            }

            pixels[i] = (byte)b;
            pixels[i + 1] = (byte)g;
            pixels[i + 2] = (byte)r;
        }

        var result = BitmapSource.Create(
            width,
            height,
            source.DpiX > 0 ? source.DpiX : 96,
            source.DpiY > 0 ? source.DpiY : 96,
            PixelFormats.Bgra32,
            null,
            pixels,
            stride);
        result.Freeze();
        return result;
    }

    private static (byte Low, byte High) ComputePercentileLevels(byte[] bgraPixels, double lowPct, double highPct)
    {
        var hist = new int[256];
        var total = 0;
        for (var i = 0; i < bgraPixels.Length; i += 16) // subsample for speed
        {
            var lum = (int)(0.299 * bgraPixels[i + 2] + 0.587 * bgraPixels[i + 1] + 0.114 * bgraPixels[i]);
            hist[Math.Clamp(lum, 0, 255)]++;
            total++;
        }

        if (total == 0)
        {
            return (0, 255);
        }

        var lowTarget = (int)(total * lowPct);
        var highTarget = (int)(total * highPct);
        var acc = 0;
        byte low = 0;
        byte high = 255;
        var foundLow = false;

        for (var i = 0; i < 256; i++)
        {
            acc += hist[i];
            if (!foundLow && acc >= lowTarget)
            {
                low = (byte)i;
                foundLow = true;
            }
            if (acc >= highTarget)
            {
                high = (byte)i;
                break;
            }
        }

        return (low, high);
    }

    private static byte ComputeOtsuThreshold(byte[] bgraPixels)
    {
        var hist = new int[256];
        var total = 0;
        for (var i = 0; i < bgraPixels.Length; i += 16)
        {
            var lum = (int)(0.299 * bgraPixels[i + 2] + 0.587 * bgraPixels[i + 1] + 0.114 * bgraPixels[i]);
            hist[Math.Clamp(lum, 0, 255)]++;
            total++;
        }

        if (total == 0)
        {
            return 165;
        }

        double sum = 0;
        for (var t = 0; t < 256; t++)
        {
            sum += t * hist[t];
        }

        double sumB = 0;
        var wB = 0;
        double maxVar = 0;
        var threshold = 165;

        for (var t = 0; t < 256; t++)
        {
            wB += hist[t];
            if (wB == 0) continue;
            var wF = total - wB;
            if (wF == 0) break;

            sumB += t * hist[t];
            var mB = sumB / wB;
            var mF = (sum - sumB) / wF;
            var varBetween = (double)wB * wF * (mB - mF) * (mB - mF);

            if (varBetween > maxVar)
            {
                maxVar = varBetween;
                threshold = t;
            }
        }

        return (byte)Math.Clamp(threshold, 60, 220);
    }

    public Task<(string Path, int Width, int Height)> GenerateSampleScanAsync(
        string outputDirectory,
        int pageIndex,
        int dpi,
        CancellationToken cancellationToken = default)
    {
        var tcs = new TaskCompletionSource<(string Path, int Width, int Height)>();
        var thread = new Thread(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(outputDirectory);

                // Generate crisp Letter-proportion synthetic scanned page (scaled nicely)
                const int width = 1275;
                const int height = 1650;

                var visual = new DrawingVisual();
                using (var ctx = visual.RenderOpen())
                {
                    // Slightly off-white paper tint so cleanup/contrast effects are visibly noticeable
                    ctx.DrawRectangle(
                        new SolidColorBrush(Color.FromRgb(246, 244, 238)),
                        null,
                        new Rect(0, 0, width, height));

                    // Subtle scan shadow edge
                    var edgeBrush = new LinearGradientBrush(
                        Color.FromArgb(45, 90, 90, 100),
                        Color.FromArgb(0, 90, 90, 100),
                        0);
                    ctx.DrawRectangle(edgeBrush, null, new Rect(0, 0, 36, height));

                    // Document accent bar
                    var accents = new[]
                    {
                        Color.FromRgb(37, 99, 235),
                        Color.FromRgb(16, 124, 65),
                        Color.FromRgb(124, 58, 237),
                        Color.FromRgb(180, 83, 9)
                    };
                    var accent = accents[(pageIndex - 1) % accents.Length];
                    ctx.DrawRectangle(new SolidColorBrush(accent), null, new Rect(90, 88, width - 180, 14));

                    var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
                    var bodyTypeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                    var inkBrush = new SolidColorBrush(Color.FromRgb(32, 34, 40));
                    var mutedBrush = new SolidColorBrush(Color.FromRgb(105, 110, 120));

                    var titles = new[]
                    {
                        "Quarterly Operations Summary",
                        "Hardware Maintenance Checklist",
                        "Vendor Invoice #BS-2026-0418",
                        "Field Inspection Notes"
                    };
                    var title = titles[(pageIndex - 1) % titles.Length];

                    DrawText(ctx, "BETTERSCAN DEMO DOCUMENT", typeface, 24, new SolidColorBrush(accent), 90, 128);
                    DrawText(ctx, title, typeface, 48, inkBrush, 90, 168);
                    DrawText(
                        ctx,
                        $"Sample Page {pageIndex}  |  Captured at {dpi} DPI  |  {DateTime.Now:yyyy-MM-dd HH:mm}",
                        bodyTypeface,
                        22,
                        mutedBrush,
                        90,
                        242);

                    ctx.DrawLine(
                        new Pen(new SolidColorBrush(Color.FromRgb(205, 208, 214)), 2),
                        new Point(90, 290),
                        new Point(width - 90, 290));

                    // Body paragraphs
                    var lines = new[]
                    {
                        "This synthetic document page was generated by BetterScan so you can immediately",
                        "test non-destructive rotation, interactive crop regions, cleanup filters, contrast",
                        "and brightness sliders, page reordering, and multi-page PDF export.",
                        "",
                        "Key Verification Items:",
                        "  1. Press 'R' to rotate the selected page clockwise in 90° steps.",
                        "  2. Enable Crop mode in the preview toolbar and drag the crop frame.",
                        "  3. Try Auto Contrast, Document Clean, Grayscale, or B&W cleanup filters.",
                        "  4. Original PNG remains untouched on disk; edits are stored as JSON metadata.",
                        "  5. Press Ctrl+S or click 'Export to Multi-Page PDF' to build a PDF document."
                    };

                    double y = 340;
                    foreach (var line in lines)
                    {
                        if (string.IsNullOrEmpty(line))
                        {
                            y += 28;
                            continue;
                        }
                        DrawText(ctx, line, bodyTypeface, 24, inkBrush, 90, y);
                        y += 42;
                    }

                    // Summary table box
                    y += 46;
                    var tableRect = new Rect(90, y, width - 180, 310);
                    ctx.DrawRectangle(
                        new SolidColorBrush(Color.FromRgb(236, 238, 242)),
                        new Pen(new SolidColorBrush(Color.FromRgb(185, 190, 200)), 2),
                        tableRect);

                    ctx.DrawRectangle(new SolidColorBrush(accent), null, new Rect(90, y, width - 180, 56));
                    DrawText(ctx, "Metric", typeface, 22, Brushes.White, 120, y + 14);
                    DrawText(ctx, "Specification", typeface, 22, Brushes.White, 520, y + 14);
                    DrawText(ctx, "Status", typeface, 22, Brushes.White, 960, y + 14);

                    var rows = new[]
                    {
                        ("Original Format", "Lossless PNG (read-only)", "Preserved"),
                        ("Metadata Storage", "Sidecar JSON adjustments", "Active"),
                        ("Resolution", $"{dpi} DPI (Letter 8.5 x 11 in)", "Verified"),
                        ("Export Pipeline", "PdfSharpCore multi-page PDF", "Ready")
                    };

                    double ry = y + 76;
                    foreach (var (col1, col2, col3) in rows)
                    {
                        DrawText(ctx, col1, bodyTypeface, 21, inkBrush, 120, ry);
                        DrawText(ctx, col2, bodyTypeface, 21, mutedBrush, 520, ry);
                        DrawText(ctx, col3, typeface, 21, new SolidColorBrush(accent), 960, ry);
                        ry += 56;
                    }

                    // Simulated barcode block + page badge at footer
                    var barY = height - 240;
                    var rng = new Random(pageIndex * 7919);
                    double bx = 90;
                    for (var i = 0; i < 42; i++)
                    {
                        var bw = rng.Next(4, 14);
                        ctx.DrawRectangle(inkBrush, null, new Rect(bx, barY, bw, 76));
                        bx += bw + rng.Next(5, 14);
                    }

                    DrawText(ctx, $"DOC-{pageIndex:D3}-{dpi}DPI", bodyTypeface, 20, mutedBrush, 90, barY + 86);
                    DrawText(
                        ctx,
                        $"Page {pageIndex}",
                        typeface,
                        28,
                        mutedBrush,
                        width - 210,
                        barY + 52);

                    // Subtle registration marks in corners (great visual feedback for crop/rotate!)
                    var regPen = new Pen(new SolidColorBrush(Color.FromRgb(150, 155, 165)), 2);
                    ctx.DrawLine(regPen, new Point(36, 52), new Point(68, 52));
                    ctx.DrawLine(regPen, new Point(52, 36), new Point(52, 68));
                    ctx.DrawLine(regPen, new Point(width - 68, 52), new Point(width - 36, 52));
                    ctx.DrawLine(regPen, new Point(width - 52, 36), new Point(width - 52, 68));
                    ctx.DrawLine(regPen, new Point(36, height - 52), new Point(68, height - 52));
                    ctx.DrawLine(regPen, new Point(52, height - 68), new Point(52, height - 36));
                    ctx.DrawLine(regPen, new Point(width - 68, height - 52), new Point(width - 36, height - 52));
                    ctx.DrawLine(regPen, new Point(width - 52, height - 68), new Point(width - 52, height - 36));
                }

                var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(visual);
                rtb.Freeze();

                var outputPath = Path.Combine(outputDirectory, $"original_{Guid.NewGuid():N}.png");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(rtb));
                using (var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    encoder.Save(stream);
                }

                tcs.SetResult((outputPath, width, height));
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    private static void DrawText(
        DrawingContext ctx,
        string text,
        Typeface typeface,
        double fontSize,
        Brush brush,
        double x,
        double y)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            fontSize,
            brush,
            1.0);
        ctx.DrawText(ft, new Point(x, y));
    }
}
