using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BetterScan.Hardware;
using BetterScan.ImageProcessing;
using BetterScan.Models;
using BetterScan.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BetterScan.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IScannerService _scannerService;
    private readonly IImageProcessor _imageProcessor;
    private readonly IPdfExportService _pdfExportService;
    private readonly IPresetService _presetService;
    private readonly ISessionStorage _sessionStorage;
    private readonly IDialogService _dialogService;
    private readonly IThemeService _themeService;
    private readonly DispatcherTimer _renderDebounceTimer;

    private bool _suppressAdjustmentUpdates;
    private bool _suppressPresetSync;
    private int _previewGeneration;
    private int _sampleCounter = 1;

    public ObservableCollection<ScannerDevice> AvailableScanners { get; } = new();
    public ObservableCollection<ScanPreset> Presets { get; } = new();
    public ObservableCollection<PageItemViewModel> Pages { get; } = new();

    public IReadOnlyList<int> AvailableDpis { get; } = new[] { 150, 200, 300, 600 };
    public IReadOnlyList<ColorMode> ColorModes { get; } = Enum.GetValues<ColorMode>();
    public IReadOnlyList<PaperSize> PaperSizes { get; } = Enum.GetValues<PaperSize>();
    public IReadOnlyList<ScanSource> ScanSources { get; } = Enum.GetValues<ScanSource>();
    public IReadOnlyList<CleanupFilter> CleanupFilters { get; } = Enum.GetValues<CleanupFilter>();

    // Left panel: scanner & preset settings
    [ObservableProperty]
    private ScannerDevice? _selectedScanner;

    [ObservableProperty]
    private ScanPreset? _selectedPreset;

    [ObservableProperty]
    private int _selectedDpi = 300;

    [ObservableProperty]
    private ColorMode _selectedColorMode = ColorMode.Color;

    [ObservableProperty]
    private PaperSize _selectedPaperSize = PaperSize.Letter;

    [ObservableProperty]
    private ScanSource _selectedSource = ScanSource.Flatbed;

    [ObservableProperty]
    private bool _applyPresetAdjustmentsOnScan = true;

    [ObservableProperty]
    private bool _canUseFeeder;

    // Active page & center preview state
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RotateLeftCommand))]
    [NotifyCanExecuteChangedFor(nameof(RotateRightCommand))]
    [NotifyCanExecuteChangedFor(nameof(FlipHorizontalCommand))]
    [NotifyCanExecuteChangedFor(nameof(FlipVerticalCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleCropModeCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResetCropCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResetAdjustmentsCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemovePageCommand))]
    [NotifyCanExecuteChangedFor(nameof(MovePageLeftCommand))]
    [NotifyCanExecuteChangedFor(nameof(MovePageRightCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplyAdjustmentsToAllCommand))]
    private PageItemViewModel? _selectedPage;

    [ObservableProperty]
    private BitmapSource? _previewImage;

    [ObservableProperty]
    private bool _isCropMode;

    [ObservableProperty]
    private CropRect _pendingCrop = CropRect.Full;

    [ObservableProperty]
    private bool _showOriginal;

    [ObservableProperty]
    private CleanupFilter _selectedCleanup = CleanupFilter.None;

    [ObservableProperty]
    private double _brightness;

    [ObservableProperty]
    private double _contrast;

    [ObservableProperty]
    private double _zoomLevel = 1.0;

    [ObservableProperty]
    private bool _isFitToView = true;

    [ObservableProperty]
    private string _activePageSummary = "No page selected";

    [ObservableProperty]
    private string _originalFileLabel = string.Empty;

    [ObservableProperty]
    private bool _activePageHasAdjustments;

    // Global status / export / theme
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddSamplePageCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportPdfCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshScannersCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private double _progressValue;

    [ObservableProperty]
    private string _statusMessage = "Ready — click Scan Page or Add Sample Page to start.";

    [ObservableProperty]
    private bool _isDarkTheme = true;

    [ObservableProperty]
    private string _themeToggleLabel = "Light Mode";

    public bool HasPages => Pages.Count > 0;
    public int PageCount => Pages.Count;

    public string ExportButtonText => Pages.Count switch
    {
        0 => "Export to Multi-Page PDF",
        1 => "Export PDF (1 page)",
        _ => $"Export PDF ({Pages.Count} pages)"
    };

    public MainViewModel(
        IScannerService scannerService,
        IImageProcessor imageProcessor,
        IPdfExportService pdfExportService,
        IPresetService presetService,
        ISessionStorage sessionStorage,
        IDialogService dialogService,
        IThemeService themeService)
    {
        _scannerService = scannerService ?? throw new ArgumentNullException(nameof(scannerService));
        _imageProcessor = imageProcessor ?? throw new ArgumentNullException(nameof(imageProcessor));
        _pdfExportService = pdfExportService ?? throw new ArgumentNullException(nameof(pdfExportService));
        _presetService = presetService ?? throw new ArgumentNullException(nameof(presetService));
        _sessionStorage = sessionStorage ?? throw new ArgumentNullException(nameof(sessionStorage));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));

        _renderDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(90)
        };
        _renderDebounceTimer.Tick += (_, _) =>
        {
            _renderDebounceTimer.Stop();
            CommitAndRenderSelectedPage();
        };

        Pages.CollectionChanged += (_, _) =>
        {
            RenumberPages();
            OnPropertyChanged(nameof(HasPages));
            OnPropertyChanged(nameof(PageCount));
            OnPropertyChanged(nameof(ExportButtonText));
            ExportPdfCommand.NotifyCanExecuteChanged();
            ClearAllPagesCommand.NotifyCanExecuteChanged();
            MovePageLeftCommand.NotifyCanExecuteChanged();
            MovePageRightCommand.NotifyCanExecuteChanged();
        };

        _isDarkTheme = _themeService.CurrentTheme == AppTheme.Dark;
        _themeToggleLabel = _isDarkTheme ? "Light Mode" : "Dark Mode";
    }

    public async Task InitializeAsync()
    {
        try
        {
            var scannerSummary = await LoadScannersAsync(preserveSelection: false);

            Presets.Clear();
            foreach (var preset in _presetService.GetPresets())
            {
                Presets.Add(preset);
            }
            SelectedPreset = Presets.FirstOrDefault();

            // Restore any previous session pages (original PNGs + JSON metadata)
            var restored = _sessionStorage.LoadExistingSession();
            if (restored.Count > 0)
            {
                foreach (var page in restored)
                {
                    var vm = new PageItemViewModel(page, Pages.Count + 1);
                    Pages.Add(vm);
                    _ = RenderThumbnailAsync(vm);
                }
                SelectedPage = Pages.LastOrDefault();
                StatusMessage = $"Restored {Pages.Count} page(s) from your previous session. {scannerSummary}";
            }
            else
            {
                StatusMessage = scannerSummary;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Initialization error: {ex.Message}";
            _dialogService.ShowError("BetterScan Initialization", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunScanOrImport))]
    private async Task RefreshScannersAsync()
    {
        IsBusy = true;
        try
        {
            StatusMessage = "Refreshing Windows (WIA) scanners...";
            StatusMessage = await LoadScannersAsync(preserveSelection: true);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Scanner refresh failed: {ex.Message}";
            _dialogService.ShowError("Refresh Scanners", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<string> LoadScannersAsync(bool preserveSelection)
    {
        var previousId = preserveSelection ? SelectedScanner?.Id : null;
        var scanners = await _scannerService.GetAvailableScannersAsync();

        AvailableScanners.Clear();
        foreach (var device in scanners)
        {
            AvailableScanners.Add(device);
        }

        SelectedScanner = previousId is not null
            ? AvailableScanners.FirstOrDefault(d => string.Equals(d.Id, previousId, StringComparison.OrdinalIgnoreCase))
              ?? AvailableScanners.FirstOrDefault()
            : AvailableScanners.FirstOrDefault();

        var realCount = scanners.Count(d => !d.IsMock);
        var mockCount = scanners.Count(d => d.IsMock);

        return realCount > 0
            ? $"Found {realCount} WIA scanner(s) and {mockCount} mock device(s)."
            : $"No WIA scanners detected ({mockCount} mock device(s) available).";
    }

    partial void OnSelectedScannerChanged(ScannerDevice? value)
    {
        CanUseFeeder = value?.SupportsFeeder ?? false;
        if (!CanUseFeeder && SelectedSource != ScanSource.Flatbed)
        {
            SelectedSource = ScanSource.Flatbed;
        }
    }

    partial void OnSelectedPresetChanged(ScanPreset? value)
    {
        if (value is null || _suppressPresetSync) return;

        SelectedDpi = value.Settings.Dpi;
        SelectedColorMode = value.Settings.ColorMode;
        SelectedPaperSize = value.Settings.PaperSize;
        SelectedSource = CanUseFeeder ? value.Settings.Source : ScanSource.Flatbed;
        StatusMessage = $"Applied preset: {value.Name}";
    }

    partial void OnSelectedPageChanged(PageItemViewModel? value)
    {
        _renderDebounceTimer.Stop();
        IsCropMode = false;
        ShowOriginal = false;

        _suppressAdjustmentUpdates = true;
        try
        {
            if (value is null)
            {
                SelectedCleanup = CleanupFilter.None;
                Brightness = 0;
                Contrast = 0;
                PendingCrop = CropRect.Full;
                PreviewImage = null;
                ActivePageSummary = "No page selected";
                OriginalFileLabel = string.Empty;
                ActivePageHasAdjustments = false;
            }
            else
            {
                SelectedCleanup = value.Model.Adjustments.Cleanup;
                Brightness = value.Model.Adjustments.Brightness;
                Contrast = value.Model.Adjustments.Contrast;
                PendingCrop = value.Model.Adjustments.Crop;
                UpdateActivePageLabels(value);
            }
        }
        finally
        {
            _suppressAdjustmentUpdates = false;
        }

        if (value is not null)
        {
            _ = RenderPreviewAsync(value);
        }
    }

    partial void OnSelectedCleanupChanged(CleanupFilter value)
    {
        if (_suppressAdjustmentUpdates || SelectedPage is null) return;
        CommitAndRenderSelectedPage();
    }

    partial void OnBrightnessChanged(double value)
    {
        if (_suppressAdjustmentUpdates || SelectedPage is null) return;
        ScheduleAdjustmentRender();
    }

    partial void OnContrastChanged(double value)
    {
        if (_suppressAdjustmentUpdates || SelectedPage is null) return;
        ScheduleAdjustmentRender();
    }

    partial void OnShowOriginalChanged(bool value)
    {
        if (SelectedPage is null) return;
        if (value && IsCropMode)
        {
            IsCropMode = false;
        }
        _ = RenderPreviewAsync(SelectedPage);
        StatusMessage = value
            ? "Viewing unaltered original PNG from disk."
            : "Viewing live non-destructive preview.";
    }

    partial void OnIsCropModeChanged(bool value)
    {
        if (SelectedPage is null)
        {
            PendingCrop = CropRect.Full;
            return;
        }
        if (value)
        {
            ShowOriginal = false;
            PendingCrop = SelectedPage.Model.Adjustments.Crop;
            StatusMessage = "Crop mode active — drag the frame or handles, then press Apply Crop (or Esc to cancel).";
        }
        else
        {
            PendingCrop = SelectedPage.Model.Adjustments.Crop;
        }
        _ = RenderPreviewAsync(SelectedPage);
    }

    private ScanSettings BuildCurrentScanSettings() => new()
    {
        DeviceId = SelectedScanner?.Id ?? MockScannerService.FlatbedDeviceId,
        Dpi = SelectedDpi,
        ColorMode = SelectedColorMode,
        PaperSize = SelectedPaperSize,
        Source = SelectedSource,
        DefaultCleanup = SelectedPreset?.Settings.DefaultCleanup ?? CleanupFilter.None,
        DefaultBrightness = SelectedPreset?.Settings.DefaultBrightness ?? 0,
        DefaultContrast = SelectedPreset?.Settings.DefaultContrast ?? 0
    };

    private PageAdjustments BuildInitialAdjustments(ScanSettings settings)
    {
        var adj = new PageAdjustments();
        if (!ApplyPresetAdjustmentsOnScan)
        {
            return adj;
        }

        adj.Brightness = settings.DefaultBrightness;
        adj.Contrast = settings.DefaultContrast;
        adj.Cleanup = settings.DefaultCleanup != CleanupFilter.None
            ? settings.DefaultCleanup
            : settings.ColorMode switch
            {
                ColorMode.Grayscale => CleanupFilter.Grayscale,
                ColorMode.BlackAndWhite => CleanupFilter.BlackAndWhite,
                _ => CleanupFilter.None
            };
        return adj;
    }

    private bool CanRunScanOrImport() => !IsBusy;
    private bool CanEditSelectedPage() => SelectedPage is not null;
    private bool CanExport() => !IsBusy && Pages.Count > 0;
    private bool CanMoveLeft() => SelectedPage is not null && Pages.IndexOf(SelectedPage) > 0;
    private bool CanMoveRight() => SelectedPage is not null && Pages.IndexOf(SelectedPage) < Pages.Count - 1;

    [RelayCommand(CanExecute = nameof(CanRunScanOrImport))]
    private async Task ScanAsync()
    {
        var settings = BuildCurrentScanSettings();
        await ExecuteScanOperationAsync(progress =>
            _scannerService.ScanAsync(settings, _sessionStorage.SessionDirectory, progress),
            settings);
    }

    public async Task ImportDroppedFilesAsync(IReadOnlyList<string> filePaths)
    {
        if (filePaths.Count == 0 || IsBusy) return;

        var supported = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff"
        };
        var validFiles = filePaths.Where(f => supported.Contains(Path.GetExtension(f))).ToList();
        if (validFiles.Count == 0)
        {
            StatusMessage = "No supported image files found (PNG, JPG, BMP, TIFF).";
            return;
        }

        var settings = BuildCurrentScanSettings();
        await ExecuteScanOperationAsync(progress =>
            _scannerService.ImportImagesAsync(validFiles, settings, _sessionStorage.SessionDirectory, progress),
            settings);
    }

    private async Task ExecuteScanOperationAsync(
        Func<IProgress<ScanProgress>, Task<IReadOnlyList<ScanResult>>> scanFunc,
        ScanSettings settings)
    {
        IsBusy = true;
        ProgressValue = 0;
        try
        {
            var progress = new Progress<ScanProgress>(p =>
            {
                ProgressValue = p.FractionComplete;
                StatusMessage = p.StatusMessage;
            });

            var results = await scanFunc(progress);
            if (results.Count == 0)
            {
                StatusMessage = "Scan cancelled — no test images selected.";
                return;
            }

            PageItemViewModel? lastAdded = null;
            foreach (var result in results)
            {
                var initialAdj = BuildInitialAdjustments(settings);
                var page = _sessionStorage.RegisterPage(
                    result.OriginalPngPath,
                    result.DisplayName,
                    result.SourceName,
                    result.Dpi,
                    result.Width,
                    result.Height,
                    result.CapturedAt,
                    initialAdj);

                var vm = new PageItemViewModel(page, Pages.Count + 1);
                Pages.Add(vm);
                lastAdded = vm;
                _ = RenderThumbnailAsync(vm);
            }

            if (lastAdded is not null)
            {
                SelectedPage = lastAdded;
            }

            StatusMessage = results.Count == 1
                ? $"Imported 1 page ({results[0].DisplayName}) as an unaltered original PNG."
                : $"Imported {results.Count} pages via mock scanner.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Scan failed: {ex.Message}";
            _dialogService.ShowError("Scan Error", ex.Message);
        }
        finally
        {
            IsBusy = false;
            ProgressValue = 0;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunScanOrImport))]
    private async Task AddSamplePageAsync()
    {
        IsBusy = true;
        try
        {
            var settings = BuildCurrentScanSettings();
            var idx = _sampleCounter++;
            StatusMessage = $"Generating synthetic sample scan #{idx}...";
            var (path, width, height) = await _imageProcessor.GenerateSampleScanAsync(
                _sessionStorage.SessionDirectory,
                idx,
                settings.Dpi);

            var page = _sessionStorage.RegisterPage(
                path,
                $"Sample Page {idx}",
                "Built-in Sample Generator",
                settings.Dpi,
                width,
                height,
                DateTimeOffset.UtcNow,
                BuildInitialAdjustments(settings));

            var vm = new PageItemViewModel(page, Pages.Count + 1);
            Pages.Add(vm);
            SelectedPage = vm;
            _ = RenderThumbnailAsync(vm);
            StatusMessage = $"Added Sample Page {idx} (original PNG preserved on disk).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Sample generation failed: {ex.Message}";
            _dialogService.ShowError("Sample Page Error", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void RotateLeft() => RotatePage(SelectedPage, -90);

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void RotateRight() => RotatePage(SelectedPage, 90);

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void FlipHorizontal() => ToggleFlipPage(SelectedPage, horizontal: true);

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void FlipVertical() => ToggleFlipPage(SelectedPage, horizontal: false);

    [RelayCommand]
    private void RotatePageLeft(PageItemViewModel? page) => RotatePage(page, -90);

    [RelayCommand]
    private void RotatePageRight(PageItemViewModel? page) => RotatePage(page, 90);

    [RelayCommand]
    private void FlipPageHorizontal(PageItemViewModel? page) => ToggleFlipPage(page, horizontal: true);

    [RelayCommand]
    private void FlipPageVertical(PageItemViewModel? page) => ToggleFlipPage(page, horizontal: false);

    private void RotatePage(PageItemViewModel? page, int deltaDegrees)
    {
        if (page is null) return;
        var current = page.Model.Adjustments.RotationDegrees;
        var next = PageAdjustments.NormalizeRotation(current + deltaDegrees);
        page.Model.Adjustments.RotationDegrees = next;

        if (page == SelectedPage && IsCropMode)
        {
            // Keep crop intuitive when rotating inside crop mode by resetting to full frame
            page.Model.Adjustments.Crop = CropRect.Full;
            PendingCrop = CropRect.Full;
        }

        PersistAndRefresh(page);
        StatusMessage = $"Rotated page {page.PageNumber} to {next}° (non-destructive).";
    }

    private void ToggleFlipPage(PageItemViewModel? page, bool horizontal)
    {
        if (page is null) return;
        if (horizontal)
        {
            page.Model.Adjustments.FlipHorizontal = !page.Model.Adjustments.FlipHorizontal;
        }
        else
        {
            page.Model.Adjustments.FlipVertical = !page.Model.Adjustments.FlipVertical;
        }

        PersistAndRefresh(page);
        var state = horizontal
            ? (page.Model.Adjustments.FlipHorizontal ? "flipped horizontally" : "unflipped horizontally")
            : (page.Model.Adjustments.FlipVertical ? "flipped vertically" : "unflipped vertically");
        StatusMessage = $"Page {page.PageNumber} {state} (non-destructive).";
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void ToggleCropMode()
    {
        if (SelectedPage is null) return;
        IsCropMode = !IsCropMode;
    }

    [RelayCommand]
    private void ApplyCrop()
    {
        if (SelectedPage is null) return;
        SelectedPage.Model.Adjustments.Crop = PendingCrop.Clamp();
        IsCropMode = false;
        PersistAndRefresh(SelectedPage);
        StatusMessage = SelectedPage.Model.Adjustments.Crop.IsFull
            ? "Crop cleared (showing full page)."
            : $"Applied crop to page {SelectedPage.PageNumber} (non-destructive).";
    }

    [RelayCommand]
    private void CancelCrop()
    {
        PendingCrop = SelectedPage?.Model.Adjustments.Crop ?? CropRect.Full;
        if (!IsCropMode) return;
        IsCropMode = false;
        StatusMessage = "Crop cancelled.";
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void ResetCrop()
    {
        if (SelectedPage is null) return;
        SelectedPage.Model.Adjustments.Crop = CropRect.Full;
        PendingCrop = CropRect.Full;
        IsCropMode = false;
        PersistAndRefresh(SelectedPage);
        StatusMessage = $"Reset crop for page {SelectedPage.PageNumber}.";
    }

    [RelayCommand]
    private void SetCleanup(CleanupFilter filter)
    {
        if (SelectedPage is null) return;
        SelectedCleanup = filter;
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void ResetAdjustments() => ResetPageAdjustments(SelectedPage);

    [RelayCommand]
    private void ResetPageAdjustments(PageItemViewModel? page)
    {
        if (page is null) return;
        page.Model.Adjustments.Reset();

        if (page == SelectedPage)
        {
            IsCropMode = false;
            ShowOriginal = false;

            _suppressAdjustmentUpdates = true;
            try
            {
                SelectedCleanup = CleanupFilter.None;
                Brightness = 0;
                Contrast = 0;
                PendingCrop = CropRect.Full;
            }
            finally
            {
                _suppressAdjustmentUpdates = false;
            }
        }

        PersistAndRefresh(page);
        StatusMessage = $"Reset all adjustments for page {page.PageNumber} to original PNG.";
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void ApplyAdjustmentsToAll()
    {
        if (SelectedPage is null || Pages.Count <= 1) return;
        var sourceAdj = SelectedPage.Model.Adjustments;
        foreach (var page in Pages)
        {
            if (page == SelectedPage) continue;
            page.Model.Adjustments.Cleanup = sourceAdj.Cleanup;
            page.Model.Adjustments.Brightness = sourceAdj.Brightness;
            page.Model.Adjustments.Contrast = sourceAdj.Contrast;
            _sessionStorage.SaveMetadata(page.Model);
            page.RefreshMetadata(page.PageNumber);
            _ = RenderThumbnailAsync(page);
        }
        StatusMessage = $"Applied tone & cleanup settings to all {Pages.Count} pages.";
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void RemovePage() => RemoveSpecificPage(SelectedPage);

    [RelayCommand]
    private void RemoveSpecificPage(PageItemViewModel? page)
    {
        if (page is null) return;
        var index = Pages.IndexOf(page);
        if (index < 0) return;

        var wasSelected = ReferenceEquals(page, SelectedPage);
        Pages.Remove(page);
        _sessionStorage.RemovePageFiles(page.Model);

        if (Pages.Count == 0)
        {
            SelectedPage = null;
        }
        else if (wasSelected)
        {
            var nextIndex = Math.Clamp(index, 0, Pages.Count - 1);
            SelectedPage = Pages[nextIndex];
        }

        StatusMessage = $"Removed page '{page.DisplayName}'.";
    }

    [RelayCommand(CanExecute = nameof(CanMoveLeft))]
    private void MovePageLeft() => MoveSpecificPageLeft(SelectedPage);

    [RelayCommand(CanExecute = nameof(CanMoveRight))]
    private void MovePageRight() => MoveSpecificPageRight(SelectedPage);

    [RelayCommand]
    private void MoveSpecificPageLeft(PageItemViewModel? page)
    {
        if (page is null) return;
        var idx = Pages.IndexOf(page);
        if (idx <= 0) return;
        Pages.Move(idx, idx - 1);
        MovePageLeftCommand.NotifyCanExecuteChanged();
        MovePageRightCommand.NotifyCanExecuteChanged();
        StatusMessage = $"Moved page '{page.DisplayName}' to position {idx}.";
    }

    [RelayCommand]
    private void MoveSpecificPageRight(PageItemViewModel? page)
    {
        if (page is null) return;
        var idx = Pages.IndexOf(page);
        if (idx < 0 || idx >= Pages.Count - 1) return;
        Pages.Move(idx, idx + 1);
        MovePageLeftCommand.NotifyCanExecuteChanged();
        MovePageRightCommand.NotifyCanExecuteChanged();
        StatusMessage = $"Moved page '{page.DisplayName}' to position {idx + 2}.";
    }

    public void MovePage(PageItemViewModel source, PageItemViewModel target)
    {
        if (ReferenceEquals(source, target)) return;
        var oldIndex = Pages.IndexOf(source);
        var newIndex = Pages.IndexOf(target);
        if (oldIndex < 0 || newIndex < 0 || oldIndex == newIndex) return;

        Pages.Move(oldIndex, newIndex);
        MovePageLeftCommand.NotifyCanExecuteChanged();
        MovePageRightCommand.NotifyCanExecuteChanged();
        StatusMessage = $"Moved page '{source.DisplayName}' to position {newIndex + 1}.";
    }

    [RelayCommand(CanExecute = nameof(HasPages))]
    private void ClearAllPages()
    {
        if (Pages.Count == 0) return;
        if (!_dialogService.Confirm("Clear All Pages", $"Remove all {Pages.Count} scanned page(s) from the current session?"))
        {
            return;
        }

        var copy = Pages.ToList();
        Pages.Clear();
        foreach (var p in copy)
        {
            _sessionStorage.RemovePageFiles(p.Model);
        }
        SelectedPage = null;
        StatusMessage = "Cleared all pages from session.";
    }

    [RelayCommand]
    private void SavePreset()
    {
        var name = $"{SelectedColorMode} {SelectedDpi} DPI ({SelectedPaperSize})";
        var preset = new ScanPreset
        {
            Id = $"custom-{Guid.NewGuid():N}",
            Name = name,
            Description = $"{SelectedDpi} DPI · {SelectedColorMode} · {SelectedPaperSize} · {SelectedSource}",
            Settings = BuildCurrentScanSettings()
        };
        _presetService.SaveCustomPreset(preset);
        _suppressPresetSync = true;
        try
        {
            Presets.Add(preset);
            SelectedPreset = preset;
        }
        finally
        {
            _suppressPresetSync = false;
        }
        StatusMessage = $"Saved custom preset '{name}'.";
    }

    [RelayCommand]
    private void DeletePreset(ScanPreset? preset)
    {
        if (preset is null || !preset.IsCustom) return;
        if (!_presetService.DeleteCustomPreset(preset.Id)) return;

        var wasSelected = ReferenceEquals(SelectedPreset, preset);
        Presets.Remove(preset);

        if (wasSelected)
        {
            _suppressPresetSync = true;
            try
            {
                SelectedPreset = Presets.FirstOrDefault();
            }
            finally
            {
                _suppressPresetSync = false;
            }
        }

        StatusMessage = $"Deleted custom preset '{preset.Name}'.";
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportPdfAsync()
    {
        if (Pages.Count == 0) return;

        var defaultName = $"BetterScan_{DateTime.Now:yyyy-MM-dd_HHmm}.pdf";
        var savePath = _dialogService.PickPdfSavePath(defaultName);
        if (string.IsNullOrWhiteSpace(savePath))
        {
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        try
        {
            var models = Pages.Select(p => p.Model).ToList();
            var progress = new Progress<PdfExportProgress>(p =>
            {
                ProgressValue = (double)p.CurrentPage / p.TotalPages;
                StatusMessage = p.Message;
            });

            await _pdfExportService.ExportAsync(models, savePath, SelectedPaperSize, progress);
            StatusMessage = $"Exported {models.Count} page(s) to {Path.GetFileName(savePath)}.";
            _dialogService.ShowInfo(
                "PDF Export Complete",
                $"Successfully exported {models.Count} page(s) to:\n{savePath}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"PDF export failed: {ex.Message}";
            _dialogService.ShowError("PDF Export Error", ex.Message);
        }
        finally
        {
            IsBusy = false;
            ProgressValue = 0;
        }
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        var next = _themeService.ToggleTheme();
        IsDarkTheme = next == AppTheme.Dark;
        ThemeToggleLabel = IsDarkTheme ? "Light Mode" : "Dark Mode";
    }

    [RelayCommand]
    private void ZoomIn()
    {
        IsFitToView = false;
        ZoomLevel = Math.Min(3.0, Math.Round(ZoomLevel + 0.15, 2));
    }

    [RelayCommand]
    private void ZoomOut()
    {
        IsFitToView = false;
        ZoomLevel = Math.Max(0.25, Math.Round(ZoomLevel - 0.15, 2));
    }

    [RelayCommand]
    private void ZoomFit()
    {
        IsFitToView = true;
        ZoomLevel = 1.0;
    }

    public void SelectPreviousPage()
    {
        if (SelectedPage is null) return;
        var idx = Pages.IndexOf(SelectedPage);
        if (idx > 0) SelectedPage = Pages[idx - 1];
    }

    public void SelectNextPage()
    {
        if (SelectedPage is null) return;
        var idx = Pages.IndexOf(SelectedPage);
        if (idx >= 0 && idx < Pages.Count - 1) SelectedPage = Pages[idx + 1];
    }

    private void ScheduleAdjustmentRender()
    {
        _renderDebounceTimer.Stop();
        _renderDebounceTimer.Start();
    }

    private void CommitAndRenderSelectedPage()
    {
        if (SelectedPage is null) return;
        SelectedPage.Model.Adjustments.Cleanup = SelectedCleanup;
        SelectedPage.Model.Adjustments.Brightness = Math.Round(Brightness, 1);
        SelectedPage.Model.Adjustments.Contrast = Math.Round(Contrast, 1);
        PersistAndRefresh(SelectedPage);
    }

    private void PersistAndRefresh(PageItemViewModel page)
    {
        _sessionStorage.SaveMetadata(page.Model);
        page.RefreshMetadata(page.PageNumber);
        if (page == SelectedPage)
        {
            UpdateActivePageLabels(page);
            _ = RenderPreviewAsync(page);
        }
        _ = RenderThumbnailAsync(page);
    }

    private void UpdateActivePageLabels(PageItemViewModel page)
    {
        var adj = page.Model.Adjustments;
        var rot = PageAdjustments.NormalizeRotation(adj.RotationDegrees);
        var cropTag = adj.Crop.IsFull ? "Full" : "Cropped";
        var flipParts = new List<string>(2);
        if (adj.FlipHorizontal) flipParts.Add("Flip H");
        if (adj.FlipVertical) flipParts.Add("Flip V");
        var flipTag = flipParts.Count > 0 ? $"  ·  {string.Join("/", flipParts)}" : string.Empty;
        ActivePageSummary = $"Page {page.PageNumber} of {Pages.Count}  ·  {page.Dpi} DPI  ·  {rot}°{flipTag}  ·  {cropTag}";
        OriginalFileLabel = Path.GetFileName(page.OriginalFilePath);
        ActivePageHasAdjustments = !adj.IsDefault;
    }

    private void RenumberPages()
    {
        for (var i = 0; i < Pages.Count; i++)
        {
            Pages[i].RefreshMetadata(i + 1);
        }
        if (SelectedPage is not null)
        {
            UpdateActivePageLabels(SelectedPage);
        }
    }

    private async Task RenderPreviewAsync(PageItemViewModel page)
    {
        var gen = Interlocked.Increment(ref _previewGeneration);
        var path = page.OriginalFilePath;
        var adjustments = page.Model.Adjustments.Clone();
        var showOriginal = ShowOriginal;
        var cropMode = IsCropMode;

        if (cropMode)
        {
            // Render uncropped so user can drag crop box over full rotated page
            adjustments.Crop = CropRect.Full;
        }

        try
        {
            var bitmap = await Task.Run(() =>
                showOriginal
                    ? _imageProcessor.RenderPreview(path, new PageAdjustments(), 1800)
                    : _imageProcessor.RenderPreview(path, adjustments, 1800));

            if (gen == _previewGeneration && SelectedPage == page)
            {
                PreviewImage = bitmap;
            }
        }
        catch (Exception ex)
        {
            if (gen == _previewGeneration)
            {
                StatusMessage = $"Preview error: {ex.Message}";
            }
        }
    }

    private async Task RenderThumbnailAsync(PageItemViewModel page)
    {
        var path = page.OriginalFilePath;
        var adjustments = page.Model.Adjustments.Clone();
        try
        {
            var thumb = await Task.Run(() => _imageProcessor.RenderThumbnail(path, adjustments, 220));
            Application.Current?.Dispatcher.Invoke(() => page.Thumbnail = thumb);
        }
        catch
        {
            // Ignore thumbnail errors for removed pages.
        }
    }
}
