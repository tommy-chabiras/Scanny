using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using BetterScan.Models;

namespace BetterScan.Services;

public sealed class PresetService : IPresetService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _customPresetsPath;
    private readonly List<ScanPreset> _presets;

    public PresetService()
    {
        _customPresetsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BetterScan",
            "presets.json");

        _presets = BuildDefaultPresets();
        LoadCustomPresets();
    }

    public IReadOnlyList<ScanPreset> GetPresets() => _presets.AsReadOnly();

    public void SaveCustomPreset(ScanPreset preset)
    {
        _presets.Add(preset);
        PersistCustomPresets();
    }

    public bool DeleteCustomPreset(string presetId)
    {
        var preset = _presets.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.Ordinal));
        if (preset is null || !preset.IsCustom)
        {
            return false;
        }

        _presets.Remove(preset);
        PersistCustomPresets();
        return true;
    }

    private void PersistCustomPresets()
    {
        var customs = _presets.Where(p => p.IsCustom).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(_customPresetsPath)!);
        File.WriteAllText(_customPresetsPath, JsonSerializer.Serialize(customs, JsonOptions));
    }

    private void LoadCustomPresets()
    {
        if (!File.Exists(_customPresetsPath)) return;
        try
        {
            var json = File.ReadAllText(_customPresetsPath);
            var customs = JsonSerializer.Deserialize<List<ScanPreset>>(json, JsonOptions);
            if (customs is not null)
            {
                _presets.AddRange(customs);
            }
        }
        catch
        {
            // Keep default presets usable if custom presets file cannot be read.
        }
    }

    private static List<ScanPreset> BuildDefaultPresets() => new()
    {
        new ScanPreset
        {
            Id = "builtin-color-doc",
            Name = "Color Document",
            Description = "300 DPI · Color · Auto Contrast",
            Settings = new ScanSettings
            {
                Dpi = 300,
                ColorMode = ColorMode.Color,
                PaperSize = PaperSize.Letter,
                Source = ScanSource.Flatbed,
                DefaultCleanup = CleanupFilter.AutoContrast,
                DefaultContrast = 8
            }
        },
        new ScanPreset
        {
            Id = "builtin-bw-text",
            Name = "B&W Text (Crisp)",
            Description = "300 DPI · Binary B&W · Clean Ink",
            Settings = new ScanSettings
            {
                Dpi = 300,
                ColorMode = ColorMode.BlackAndWhite,
                PaperSize = PaperSize.Letter,
                Source = ScanSource.Feeder,
                DefaultCleanup = CleanupFilter.BlackAndWhite,
                DefaultContrast = 15
            }
        },
        new ScanPreset
        {
            Id = "builtin-grayscale-receipt",
            Name = "Receipt Cleanup",
            Description = "300 DPI · Grayscale · Whiten Paper",
            Settings = new ScanSettings
            {
                Dpi = 300,
                ColorMode = ColorMode.Grayscale,
                PaperSize = PaperSize.Auto,
                Source = ScanSource.Flatbed,
                DefaultCleanup = CleanupFilter.DocumentClean,
                DefaultContrast = 12,
                DefaultBrightness = 6
            }
        },
        new ScanPreset
        {
            Id = "builtin-photo-archive",
            Name = "Photo Archive",
            Description = "600 DPI · Raw Color · No Cleanup",
            Settings = new ScanSettings
            {
                Dpi = 600,
                ColorMode = ColorMode.Color,
                PaperSize = PaperSize.Auto,
                Source = ScanSource.Flatbed,
                DefaultCleanup = CleanupFilter.None
            }
        },
        new ScanPreset
        {
            Id = "builtin-quick-draft",
            Name = "Quick Draft",
            Description = "150 DPI · Color · Fast Preview",
            Settings = new ScanSettings
            {
                Dpi = 150,
                ColorMode = ColorMode.Color,
                PaperSize = PaperSize.A4,
                Source = ScanSource.Feeder,
                DefaultCleanup = CleanupFilter.None
            }
        }
    };
}
