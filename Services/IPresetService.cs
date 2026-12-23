using BetterScan.Models;

namespace BetterScan.Services;

public interface IPresetService
{
    IReadOnlyList<ScanPreset> GetPresets();
    void SaveCustomPreset(ScanPreset preset);
}
