using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using BetterScan.Models;

namespace BetterScan.Services;

public interface ISessionStorage
{
    string SessionDirectory { get; }
    ScannedPage RegisterPage(
        string originalPngPath,
        string displayName,
        string sourceName,
        int dpi,
        int width,
        int height,
        DateTimeOffset capturedAt,
        PageAdjustments? initialAdjustments = null);
    void SaveMetadata(ScannedPage page);
    IReadOnlyList<ScannedPage> LoadExistingSession();
    void RemovePageFiles(ScannedPage page);
}

public sealed class SessionStorage : ISessionStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SessionDirectory { get; }

    public SessionStorage(string? baseDirectory = null)
    {
        var root = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BetterScan",
            "CurrentSession");
        SessionDirectory = root;
        Directory.CreateDirectory(SessionDirectory);
    }

    public ScannedPage RegisterPage(
        string originalPngPath,
        string displayName,
        string sourceName,
        int dpi,
        int width,
        int height,
        DateTimeOffset capturedAt,
        PageAdjustments? initialAdjustments = null)
    {
        var id = Guid.NewGuid();
        var metaPath = Path.ChangeExtension(originalPngPath, ".meta.json");
        var page = new ScannedPage
        {
            Id = id,
            OriginalFilePath = originalPngPath,
            MetadataFilePath = metaPath,
            DisplayName = displayName,
            SourceName = sourceName,
            Dpi = dpi,
            OriginalWidth = width,
            OriginalHeight = height,
            CapturedAt = capturedAt,
            Adjustments = initialAdjustments?.Clone() ?? new PageAdjustments()
        };
        SaveMetadata(page);
        return page;
    }

    public void SaveMetadata(ScannedPage page)
    {
        var envelope = new PageMetadataEnvelope
        {
            Id = page.Id,
            OriginalFileName = Path.GetFileName(page.OriginalFilePath),
            DisplayName = page.DisplayName,
            SourceName = page.SourceName,
            CapturedAt = page.CapturedAt,
            Dpi = page.Dpi,
            OriginalWidth = page.OriginalWidth,
            OriginalHeight = page.OriginalHeight,
            Adjustments = page.Adjustments.Clone()
        };

        Directory.CreateDirectory(SessionDirectory);
        var json = JsonSerializer.Serialize(envelope, JsonOptions);
        File.WriteAllText(page.MetadataFilePath, json);
    }

    public IReadOnlyList<ScannedPage> LoadExistingSession()
    {
        if (!Directory.Exists(SessionDirectory))
        {
            return Array.Empty<ScannedPage>();
        }

        var pages = new List<ScannedPage>();
        foreach (var metaPath in Directory.GetFiles(SessionDirectory, "*.meta.json").OrderBy(File.GetCreationTimeUtc))
        {
            try
            {
                var json = File.ReadAllText(metaPath);
                var envelope = JsonSerializer.Deserialize<PageMetadataEnvelope>(json, JsonOptions);
                if (envelope is null) continue;

                var originalPath = Path.Combine(SessionDirectory, envelope.OriginalFileName);
                if (!File.Exists(originalPath)) continue;

                pages.Add(new ScannedPage
                {
                    Id = envelope.Id,
                    OriginalFilePath = originalPath,
                    MetadataFilePath = metaPath,
                    DisplayName = envelope.DisplayName,
                    SourceName = envelope.SourceName,
                    CapturedAt = envelope.CapturedAt,
                    Dpi = envelope.Dpi > 0 ? envelope.Dpi : 300,
                    OriginalWidth = envelope.OriginalWidth,
                    OriginalHeight = envelope.OriginalHeight,
                    Adjustments = envelope.Adjustments ?? new PageAdjustments()
                });
            }
            catch
            {
                // Ignore corrupted metadata files during session restore.
            }
        }

        return pages;
    }

    public void RemovePageFiles(ScannedPage page)
    {
        TryDelete(page.MetadataFilePath);
        TryDelete(page.OriginalFilePath);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // File may be temporarily held by shell preview; ignore cleanly.
        }
    }
}
