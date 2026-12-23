using System.Text.Json.Serialization;

namespace BetterScan.Models;

public sealed class ScanPreset
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public ScanSettings Settings { get; init; } = new();

    [JsonIgnore]
    public bool IsCustom => Id.StartsWith("custom-", StringComparison.Ordinal);
}
