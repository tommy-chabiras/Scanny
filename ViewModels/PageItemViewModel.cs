using System.Windows.Media.Imaging;
using BetterScan.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BetterScan.ViewModels;

public sealed partial class PageItemViewModel : ObservableObject
{
    public ScannedPage Model { get; }

    [ObservableProperty]
    private int _pageNumber;

    [ObservableProperty]
    private BitmapSource? _thumbnail;

    [ObservableProperty]
    private int _rotationDegrees;

    [ObservableProperty]
    private bool _isCropped;

    [ObservableProperty]
    private bool _hasAdjustments;

    [ObservableProperty]
    private string _adjustmentSummary = string.Empty;

    public string DisplayName => Model.DisplayName;
    public int Dpi => Model.Dpi;
    public string SourceName => Model.SourceName;
    public string OriginalFilePath => Model.OriginalFilePath;

    public string MetadataLine => $"{Model.Dpi} DPI · {Model.OriginalWidth}×{Model.OriginalHeight}";

    public PageItemViewModel(ScannedPage model, int pageNumber)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _pageNumber = pageNumber;
        RefreshMetadata(pageNumber);
    }

    public void RefreshMetadata(int pageNumber)
    {
        PageNumber = pageNumber;
        RotationDegrees = PageAdjustments.NormalizeRotation(Model.Adjustments.RotationDegrees);
        IsCropped = !Model.Adjustments.Crop.IsFull;
        HasAdjustments = !Model.Adjustments.IsDefault;

        var parts = new List<string>(5);
        if (RotationDegrees != 0) parts.Add($"{RotationDegrees}°");
        if (Model.Adjustments.FlipHorizontal) parts.Add("Flip H");
        if (Model.Adjustments.FlipVertical) parts.Add("Flip V");
        if (IsCropped) parts.Add("Crop");
        if (Model.Adjustments.Cleanup != CleanupFilter.None)
        {
            parts.Add(Model.Adjustments.Cleanup switch
            {
                CleanupFilter.AutoContrast => "Auto",
                CleanupFilter.DocumentClean => "Clean",
                CleanupFilter.Grayscale => "Gray",
                CleanupFilter.BlackAndWhite => "B&W",
                _ => string.Empty
            });
        }
        else if (Math.Abs(Model.Adjustments.Brightness) >= 1 || Math.Abs(Model.Adjustments.Contrast) >= 1)
        {
            parts.Add("Tone");
        }

        AdjustmentSummary = string.Join(" · ", parts.Where(p => p.Length > 0));
    }
}
