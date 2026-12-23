namespace BetterScan.Models;

public sealed class ScannerDevice
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsMock { get; init; }
    public bool SupportsFeeder { get; init; }
    public bool SupportsDuplex { get; init; }
    public IReadOnlyList<int> SupportedDpis { get; init; } = new[] { 150, 200, 300, 600 };

    public override string ToString() => Name;
}
