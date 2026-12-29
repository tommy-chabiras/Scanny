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
    private readonly IImageExportService _imageExportService;
    private readonly IPresetService _presetService;
    private readonly ISessionStorage _sessionStorage;
    private readonly IDialogService _dialogService;
    private readonly IThemeService _themeService;
    private readonly IUndoRedoService _undoRedoService;
    private readonly DispatcherTimer _renderDebounceTimer;

    private bool _suppressAdjustmentUpdates;
    private bool _suppressPresetSync;
    private bool _isSilentRefreshRunning;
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
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsPdfCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsPngCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsJpegCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsTiffCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsBmpCommand))]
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
    [NotifyPropertyChangedFor(nameof(CanExportAny))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportFilesCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddSamplePageCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportPdfCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportAllAsTiffCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportAllAsPngCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportAllAsJpegCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsPdfCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsPngCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsJpegCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsTiffCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCurrentPageAsBmpCommand))]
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
    public bool CanExportAny => !IsBusy && Pages.Count > 0;

    public string ExportButtonText => Pages.Count switch
    {
        0 => "Export to Multi-Page PDF",
        1 => "Export PDF (1 page)",
        _ => $"Export PDF ({Pages.Count} pages)"
    };

    public string UndoTooltip => _undoRedoService.CanUndo
        ? $"Undo {_undoRedoService.UndoDescription} (Ctrl+Z)"
        : "Nothing to undo (Ctrl+Z)";

    public string RedoTooltip => _undoRedoService.CanRedo
        ? $"Redo {_undoRedoService.RedoDescription} (Ctrl+Y)"
        : "Nothing to redo (Ctrl+Y)";

    public MainViewModel(
        IScannerService scannerService,
        IImageProcessor imageProcessor,
        IPdfExportService pdfExportService,
        IImageExportService imageExportService,
        IPresetService presetService,
        ISessionStorage sessionStorage,
        IDialogService dialogService,
        IThemeService themeService,
        IUndoRedoService undoRedoService)
    {
        _scannerService = scannerService ?? throw new ArgumentNullException(nameof(scannerService));
        _imageProcessor = imageProcessor ?? throw new ArgumentNullException(nameof(imageProcessor));
        _pdfExportService = pdfExportService ?? throw new ArgumentNullException(nameof(pdfExportService));
        _imageExportService = imageExportService ?? throw new ArgumentNullException(nameof(imageExportService));
        _presetService = presetService ?? throw new ArgumentNullException(nameof(presetService));
        _sessionStorage = sessionStorage ?? throw new ArgumentNullException(nameof(sessionStorage));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        _undoRedoService = undoRedoService ?? throw new ArgumentNullException(nameof(undoRedoService));

        _undoRedoService.StateChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(UndoTooltip));
            OnPropertyChanged(nameof(RedoTooltip));
            UndoCommand.NotifyCanExecuteChanged();
            RedoCommand.NotifyCanExecuteChanged();
        };

        _renderDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(90)
        };
        _renderDebounceTimer.Tick += (_, _) =>
        {
            _renderDebounceTimer.Stop();
            CommitAndRenderSelectedPage(coalesceKey: SelectedPage is not null ? $"tone-{SelectedPage.Model.Id}" : null);
        };

        Pages.CollectionChanged += (_, _) =>
        {
            RenumberPages();
            OnPropertyChanged(nameof(HasPages));
            OnPropertyChanged(nameof(PageCount));
            OnPropertyChanged(nameof(CanExportAny));
            OnPropertyChanged(nameof(ExportButtonText));
            ExportPdfCommand.NotifyCanExecuteChanged();
            ExportAllAsTiffCommand.NotifyCanExecuteChanged();
            ExportAllAsPngCommand.NotifyCanExecuteChanged();
            ExportAllAsJpegCommand.NotifyCanExecuteChanged();
            ExportCurrentPageAsPdfCommand.NotifyCanExecuteChanged();
            ExportCurrentPageAsPngCommand.NotifyCanExecuteChanged();
            ExportCurrentPageAsJpegCommand.NotifyCanExecuteChanged();
            ExportCurrentPageAsTiffCommand.NotifyCanExecuteChanged();
            ExportCurrentPageAsBmpCommand.NotifyCanExecuteChanged();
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
            _dialogService.ShowError("Scanny Initialization", ex.Message);
        }
    }

    public void CleanupSessionOnExit()
    {
        _sessionStorage.PruneOrphanedFiles(Pages.Select(p => p.Model));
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

    public async Task RefreshScannersSilentlyAsync()
    {
        if (IsBusy || _isSilentRefreshRunning)
        {
            return;
        }

        _isSilentRefreshRunning = true;
        try
        {
            var scanners = await _scannerService.GetAvailableScannersAsync();
            var newIds = scanners.Select(s => s.Id).ToList();
            var currentIds = AvailableScanners.Select(s => s.Id).ToList();

            if (newIds.Count == currentIds.Count &&
                newIds.Zip(currentIds, (a, b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase)).All(eq => eq))
            {
                return;
            }

            var previousScanner = SelectedScanner;
            AvailableScanners.Clear();
            foreach (var device in scanners)
            {
                AvailableScanners.Add(device);
            }

            SelectedScanner = SelectPreferredScanner(previousScanner, preserveSelection: true);

            var realCount = scanners.Count(d => !d.IsMock);
            var mockCount = scanners.Count(d => d.IsMock);
            StatusMessage = realCount > 0
                ? $"Detected {realCount} WIA scanner(s) and {mockCount} mock device(s)."
                : $"No WIA scanners detected ({mockCount} mock device(s) available).";
        }
        catch
        {
            // Silent background refresh should never disrupt the user with dialogs.
        }
        finally
        {
            _isSilentRefreshRunning = false;
        }
    }

    private async Task<string> LoadScannersAsync(bool preserveSelection)
    {
        var previousScanner = preserveSelection ? SelectedScanner : null;
        var scanners = await _scannerService.GetAvailableScannersAsync();

        AvailableScanners.Clear();
        foreach (var device in scanners)
        {
            AvailableScanners.Add(device);
        }

        SelectedScanner = SelectPreferredScanner(previousScanner, preserveSelection);

        var realCount = scanners.Count(d => !d.IsMock);
        var mockCount = scanners.Count(d => d.IsMock);

        return realCount > 0
            ? $"Found {realCount} WIA scanner(s) and {mockCount} mock device(s)."
            : $"No WIA scanners detected ({mockCount} mock device(s) available).";
    }

    private ScannerDevice? SelectPreferredScanner(ScannerDevice? previousScanner, bool preserveSelection)
    {
        var firstReal = AvailableScanners.FirstOrDefault(d => !d.IsMock);
        if (!preserveSelection || previousScanner is null)
        {
            return firstReal ?? AvailableScanners.FirstOrDefault();
        }

        if (previousScanner.IsMock && firstReal is not null)
        {
            return firstReal;
        }

        return AvailableScanners.FirstOrDefault(d =>
                   string.Equals(d.Id, previousScanner.Id, StringComparison.OrdinalIgnoreCase))
               ?? firstReal
               ?? AvailableScanners.FirstOrDefault();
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
        CommitAndRenderSelectedPage(coalesceKey: null);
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
            : "Viewing live preview.";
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
    private bool CanExportCurrentPage() => !IsBusy && SelectedPage is not null;
    private bool CanMoveLeft() => SelectedPage is not null && Pages.IndexOf(SelectedPage) > 0;
    private bool CanMoveRight() => SelectedPage is not null && Pages.IndexOf(SelectedPage) < Pages.Count - 1;
    private bool CanUndo() => _undoRedoService.CanUndo;
    private bool CanRedo() => _undoRedoService.CanRedo;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        var desc = _undoRedoService.Undo();
        if (desc is not null)
        {
            StatusMessage = $"Undid: {desc}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        var desc = _undoRedoService.Redo();
        if (desc is not null)
        {
            StatusMessage = $"Redid: {desc}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunScanOrImport))]
    private async Task ScanAsync()
    {
        var settings = BuildCurrentScanSettings();
        await ExecuteScanOperationAsync(progress =>
            _scannerService.ScanAsync(settings, _sessionStorage.SessionDirectory, progress),
            settings);
    }

    [RelayCommand(CanExecute = nameof(CanRunScanOrImport))]
    private async Task ImportFilesAsync()
    {
        var files = _dialogService.PickImages(allowMultiple: true);
        if (files.Count == 0) return;
        await ImportDroppedFilesAsync(files);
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

            var addedVms = new List<PageItemViewModel>(results.Count);
            var previousSelected = SelectedPage;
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
                addedVms.Add(vm);
                _ = RenderThumbnailAsync(vm);
            }

            if (addedVms.Count > 0)
            {
                SelectedPage = addedVms[^1];
                var addedCopy = addedVms.ToList();
                var desc = addedCopy.Count == 1 ? $"Add '{addedCopy[0].DisplayName}'" : $"Add {addedCopy.Count} pages";
                _undoRedoService.Push(new UndoAction(
                    desc,
                    () =>
                    {
                        foreach (var vm in addedCopy)
                        {
                            Pages.Remove(vm);
                            _sessionStorage.RemoveMetadata(vm.Model);
                        }
                        SelectedPage = previousSelected is not null && Pages.Contains(previousSelected)
                            ? previousSelected
                            : Pages.LastOrDefault();
                    },
                    () =>
                    {
                        foreach (var vm in addedCopy)
                        {
                            if (!Pages.Contains(vm))
                            {
                                Pages.Add(vm);
                                _sessionStorage.SaveMetadata(vm.Model);
                                _ = RenderThumbnailAsync(vm);
                            }
                        }
                        SelectedPage = addedCopy[^1];
                    }));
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

            var previousSelected = SelectedPage;
            var vm = new PageItemViewModel(page, Pages.Count + 1);
            var insertIndex = Pages.Count;
            Pages.Add(vm);
            SelectedPage = vm;
            _ = RenderThumbnailAsync(vm);
            _undoRedoService.Push(new UndoAction(
                $"Add '{vm.DisplayName}'",
                () =>
                {
                    Pages.Remove(vm);
                    _sessionStorage.RemoveMetadata(vm.Model);
                    SelectedPage = previousSelected is not null && Pages.Contains(previousSelected)
                        ? previousSelected
                        : Pages.LastOrDefault();
                },
                () =>
                {
                    if (!Pages.Contains(vm))
                    {
                        var targetIdx = Math.Clamp(insertIndex, 0, Pages.Count);
                        Pages.Insert(targetIdx, vm);
                        _sessionStorage.SaveMetadata(vm.Model);
                        _ = RenderThumbnailAsync(vm);
                    }
                    SelectedPage = vm;
                }));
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
        var before = page.Model.Adjustments.Clone();
        var current = page.Model.Adjustments.RotationDegrees;
        var next = PageAdjustments.NormalizeRotation(current + deltaDegrees);
        page.Model.Adjustments.RotationDegrees = next;

        if (page == SelectedPage && IsCropMode)
        {
            // Keep crop intuitive when rotating inside crop mode by resetting to full frame
            page.Model.Adjustments.Crop = CropRect.Full;
            PendingCrop = CropRect.Full;
        }

        var after = page.Model.Adjustments.Clone();
        PersistAndRefresh(page);
        PushAdjustmentUndo(page, deltaDegrees > 0 ? "Rotate right" : "Rotate left", before, after);
        StatusMessage = $"Rotated page {page.PageNumber} to {next}°.";
    }

    private void ToggleFlipPage(PageItemViewModel? page, bool horizontal)
    {
        if (page is null) return;
        var before = page.Model.Adjustments.Clone();
        if (horizontal)
        {
            page.Model.Adjustments.FlipHorizontal = !page.Model.Adjustments.FlipHorizontal;
        }
        else
        {
            page.Model.Adjustments.FlipVertical = !page.Model.Adjustments.FlipVertical;
        }

        var after = page.Model.Adjustments.Clone();
        PersistAndRefresh(page);
        PushAdjustmentUndo(page, horizontal ? "Flip horizontal" : "Flip vertical", before, after);
        var state = horizontal
            ? (page.Model.Adjustments.FlipHorizontal ? "flipped horizontally" : "unflipped horizontally")
            : (page.Model.Adjustments.FlipVertical ? "flipped vertically" : "unflipped vertically");
        StatusMessage = $"Page {page.PageNumber} {state}.";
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
        var page = SelectedPage;
        var before = page.Model.Adjustments.Clone();
        page.Model.Adjustments.Crop = PendingCrop.Clamp();
        var after = page.Model.Adjustments.Clone();
        IsCropMode = false;
        PersistAndRefresh(page);
        if (!before.Crop.Equals(after.Crop))
        {
            PushAdjustmentUndo(page, "Apply crop", before, after);
        }
        StatusMessage = page.Model.Adjustments.Crop.IsFull
            ? "Crop cleared (showing full page)."
            : $"Applied crop to page {page.PageNumber}.";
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
        var page = SelectedPage;
        var before = page.Model.Adjustments.Clone();
        page.Model.Adjustments.Crop = CropRect.Full;
        PendingCrop = CropRect.Full;
        var after = page.Model.Adjustments.Clone();
        IsCropMode = false;
        PersistAndRefresh(page);
        if (!before.Crop.IsFull)
        {
            PushAdjustmentUndo(page, "Reset crop", before, after);
        }
        StatusMessage = $"Reset crop for page {page.PageNumber}.";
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
        var before = page.Model.Adjustments.Clone();
        page.Model.Adjustments.Reset();
        var after = page.Model.Adjustments.Clone();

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
        if (!before.IsDefault)
        {
            PushAdjustmentUndo(page, "Reset adjustments", before, after);
        }
        StatusMessage = $"Reset all adjustments for page {page.PageNumber} to original PNG.";
    }

    [RelayCommand(CanExecute = nameof(CanEditSelectedPage))]
    private void ApplyAdjustmentsToAll()
    {
        if (SelectedPage is null || Pages.Count <= 1) return;
        var sourceAdj = SelectedPage.Model.Adjustments;
        var snapshots = new List<(PageItemViewModel Page, PageAdjustments Before, PageAdjustments After)>();

        foreach (var page in Pages)
        {
            if (page == SelectedPage) continue;
            var before = page.Model.Adjustments.Clone();
            page.Model.Adjustments.Cleanup = sourceAdj.Cleanup;
            page.Model.Adjustments.Brightness = sourceAdj.Brightness;
            page.Model.Adjustments.Contrast = sourceAdj.Contrast;
            var after = page.Model.Adjustments.Clone();
            snapshots.Add((page, before, after));
            _sessionStorage.SaveMetadata(page.Model);
            page.RefreshMetadata(page.PageNumber);
            _ = RenderThumbnailAsync(page);
        }

        if (snapshots.Count > 0)
        {
            _undoRedoService.Push(new UndoAction(
                "Apply adjustments to all",
                () =>
                {
                    foreach (var s in snapshots)
                    {
                        ApplyAdjustmentSnapshot(s.Page, s.Before);
                    }
                },
                () =>
                {
                    foreach (var s in snapshots)
                    {
                        ApplyAdjustmentSnapshot(s.Page, s.After);
                    }
                }));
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
        var previousSelected = SelectedPage;
        Pages.Remove(page);
        _sessionStorage.RemoveMetadata(page.Model);

        if (Pages.Count == 0)
        {
            SelectedPage = null;
        }
        else if (wasSelected)
        {
            var nextIndex = Math.Clamp(index, 0, Pages.Count - 1);
            SelectedPage = Pages[nextIndex];
        }

        _undoRedoService.Push(new UndoAction(
            $"Delete '{page.DisplayName}'",
            () =>
            {
                if (!Pages.Contains(page))
                {
                    var insertIdx = Math.Clamp(index, 0, Pages.Count);
                    Pages.Insert(insertIdx, page);
                    _sessionStorage.SaveMetadata(page.Model);
                    _ = RenderThumbnailAsync(page);
                }
                SelectedPage = wasSelected ? page : previousSelected;
            },
            () =>
            {
                var curIdx = Pages.IndexOf(page);
                if (curIdx >= 0)
                {
                    var isSel = ReferenceEquals(page, SelectedPage);
                    Pages.RemoveAt(curIdx);
                    _sessionStorage.RemoveMetadata(page.Model);
                    if (Pages.Count == 0)
                    {
                        SelectedPage = null;
                    }
                    else if (isSel)
                    {
                        SelectedPage = Pages[Math.Clamp(curIdx, 0, Pages.Count - 1)];
                    }
                }
            }));

        StatusMessage = $"Deleted page '{page.DisplayName}'. Press Ctrl+Z to undo.";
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
        var targetIdx = idx - 1;
        Pages.Move(idx, targetIdx);
        MovePageLeftCommand.NotifyCanExecuteChanged();
        MovePageRightCommand.NotifyCanExecuteChanged();
        _undoRedoService.Push(new UndoAction(
            "Move page left",
            () =>
            {
                if (targetIdx < Pages.Count && idx < Pages.Count)
                {
                    Pages.Move(targetIdx, idx);
                    MovePageLeftCommand.NotifyCanExecuteChanged();
                    MovePageRightCommand.NotifyCanExecuteChanged();
                }
            },
            () =>
            {
                if (idx < Pages.Count && targetIdx < Pages.Count)
                {
                    Pages.Move(idx, targetIdx);
                    MovePageLeftCommand.NotifyCanExecuteChanged();
                    MovePageRightCommand.NotifyCanExecuteChanged();
                }
            }));
        StatusMessage = $"Moved page '{page.DisplayName}' to position {idx}.";
    }

    [RelayCommand]
    private void MoveSpecificPageRight(PageItemViewModel? page)
    {
        if (page is null) return;
        var idx = Pages.IndexOf(page);
        if (idx < 0 || idx >= Pages.Count - 1) return;
        var targetIdx = idx + 1;
        Pages.Move(idx, targetIdx);
        MovePageLeftCommand.NotifyCanExecuteChanged();
        MovePageRightCommand.NotifyCanExecuteChanged();
        _undoRedoService.Push(new UndoAction(
            "Move page right",
            () =>
            {
                if (targetIdx < Pages.Count && idx < Pages.Count)
                {
                    Pages.Move(targetIdx, idx);
                    MovePageLeftCommand.NotifyCanExecuteChanged();
                    MovePageRightCommand.NotifyCanExecuteChanged();
                }
            },
            () =>
            {
                if (idx < Pages.Count && targetIdx < Pages.Count)
                {
                    Pages.Move(idx, targetIdx);
                    MovePageLeftCommand.NotifyCanExecuteChanged();
                    MovePageRightCommand.NotifyCanExecuteChanged();
                }
            }));
        StatusMessage = $"Moved page '{page.DisplayName}' to position {idx + 2}.";
    }

    public void MovePageLive(PageItemViewModel page, int targetIndex)
    {
        var currentIndex = Pages.IndexOf(page);
        if (currentIndex < 0) return;
        var clamped = Math.Clamp(targetIndex, 0, Pages.Count - 1);
        if (currentIndex == clamped) return;

        Pages.Move(currentIndex, clamped);
        MovePageLeftCommand.NotifyCanExecuteChanged();
        MovePageRightCommand.NotifyCanExecuteChanged();
    }

    public void CommitPageMove(int originalIndex, int finalIndex)
    {
        if (originalIndex == finalIndex || originalIndex < 0 || finalIndex < 0 ||
            originalIndex >= Pages.Count || finalIndex >= Pages.Count)
        {
            return;
        }

        var movedPage = Pages[finalIndex];
        MovePageLeftCommand.NotifyCanExecuteChanged();
        MovePageRightCommand.NotifyCanExecuteChanged();

        _undoRedoService.Push(new UndoAction(
            "Reorder page",
            () =>
            {
                if (finalIndex < Pages.Count && originalIndex < Pages.Count)
                {
                    Pages.Move(finalIndex, originalIndex);
                    MovePageLeftCommand.NotifyCanExecuteChanged();
                    MovePageRightCommand.NotifyCanExecuteChanged();
                }
            },
            () =>
            {
                if (originalIndex < Pages.Count && finalIndex < Pages.Count)
                {
                    Pages.Move(originalIndex, finalIndex);
                    MovePageLeftCommand.NotifyCanExecuteChanged();
                    MovePageRightCommand.NotifyCanExecuteChanged();
                }
            }));

        StatusMessage = $"Moved page '{movedPage.DisplayName}' to position {finalIndex + 1}.";
    }

    public void MovePage(PageItemViewModel source, PageItemViewModel target)
    {
        if (ReferenceEquals(source, target)) return;
        var oldIndex = Pages.IndexOf(source);
        var newIndex = Pages.IndexOf(target);
        if (oldIndex < 0 || newIndex < 0 || oldIndex == newIndex) return;

        MovePageLive(source, newIndex);
        CommitPageMove(oldIndex, newIndex);
    }

    [RelayCommand(CanExecute = nameof(HasPages))]
    private void ClearAllPages()
    {
        if (Pages.Count == 0) return;
        if (!_dialogService.Confirm("Delete All Pages", $"Delete all {Pages.Count} scanned page(s) from the current session?\n\nYou can undo this with Ctrl+Z."))
        {
            return;
        }

        var copy = Pages.ToList();
        var prevSelected = SelectedPage;
        Pages.Clear();
        SelectedPage = null;
        foreach (var p in copy)
        {
            _sessionStorage.RemoveMetadata(p.Model);
        }

        _undoRedoService.Push(new UndoAction(
            "Delete all pages",
            () =>
            {
                Pages.Clear();
                foreach (var p in copy)
                {
                    Pages.Add(p);
                    _sessionStorage.SaveMetadata(p.Model);
                    _ = RenderThumbnailAsync(p);
                }
                SelectedPage = prevSelected is not null && Pages.Contains(prevSelected)
                    ? prevSelected
                    : Pages.LastOrDefault();
            },
            () =>
            {
                Pages.Clear();
                SelectedPage = null;
                foreach (var p in copy)
                {
                    _sessionStorage.RemoveMetadata(p.Model);
                }
            }));

        StatusMessage = "Deleted all pages from session. Press Ctrl+Z to undo.";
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
        var prevPreset = SelectedPreset;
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

        _undoRedoService.Push(new UndoAction(
            $"Save preset '{preset.Name}'",
            () =>
            {
                _presetService.DeleteCustomPreset(preset.Id);
                _suppressPresetSync = true;
                try
                {
                    Presets.Remove(preset);
                    if (ReferenceEquals(SelectedPreset, preset))
                    {
                        SelectedPreset = prevPreset is not null && Presets.Contains(prevPreset)
                            ? prevPreset
                            : Presets.FirstOrDefault();
                    }
                }
                finally
                {
                    _suppressPresetSync = false;
                }
            },
            () =>
            {
                _presetService.SaveCustomPreset(preset);
                _suppressPresetSync = true;
                try
                {
                    if (!Presets.Contains(preset))
                    {
                        Presets.Add(preset);
                    }
                    SelectedPreset = preset;
                }
                finally
                {
                    _suppressPresetSync = false;
                }
            }));

        StatusMessage = $"Saved custom preset '{name}'.";
    }

    [RelayCommand]
    private void DeletePreset(ScanPreset? preset)
    {
        if (preset is null || !preset.IsCustom) return;
        var index = Presets.IndexOf(preset);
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

        _undoRedoService.Push(new UndoAction(
            $"Delete preset '{preset.Name}'",
            () =>
            {
                _presetService.SaveCustomPreset(preset);
                _suppressPresetSync = true;
                try
                {
                    if (!Presets.Contains(preset))
                    {
                        var insertIdx = Math.Clamp(index, 0, Presets.Count);
                        Presets.Insert(insertIdx, preset);
                    }
                    if (wasSelected)
                    {
                        SelectedPreset = preset;
                    }
                }
                finally
                {
                    _suppressPresetSync = false;
                }
            },
            () =>
            {
                _presetService.DeleteCustomPreset(preset.Id);
                _suppressPresetSync = true;
                try
                {
                    var isSel = ReferenceEquals(SelectedPreset, preset);
                    Presets.Remove(preset);
                    if (isSel)
                    {
                        SelectedPreset = Presets.FirstOrDefault();
                    }
                }
                finally
                {
                    _suppressPresetSync = false;
                }
            }));

        StatusMessage = $"Deleted custom preset '{preset.Name}'.";
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportPdfAsync()
    {
        if (Pages.Count == 0) return;

        var defaultName = $"Scanny_{DateTime.Now:yyyy-MM-dd_HHmm}.pdf";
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

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAllAsTiffAsync()
    {
        if (Pages.Count == 0) return;

        var defaultName = $"Scanny_{DateTime.Now:yyyy-MM-dd_HHmm}.tif";
        var savePath = _dialogService.PickSaveFilePath(
            "Export All Pages as Multi-Page TIFF",
            "TIFF Image (*.tif;*.tiff)|*.tif;*.tiff",
            ".tif",
            defaultName);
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

            await _imageExportService.ExportMultiPageTiffAsync(models, savePath, progress);
            StatusMessage = $"Exported {models.Count} page(s) to {Path.GetFileName(savePath)}.";
            _dialogService.ShowInfo(
                "TIFF Export Complete",
                $"Successfully exported {models.Count} page(s) to:\n{savePath}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"TIFF export failed: {ex.Message}";
            _dialogService.ShowError("TIFF Export Error", ex.Message);
        }
        finally
        {
            IsBusy = false;
            ProgressValue = 0;
        }
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportAllAsPngAsync() => ExportAllImagesToFolderAsync(ExportFormat.Png, "PNG");

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportAllAsJpegAsync() => ExportAllImagesToFolderAsync(ExportFormat.Jpeg, "JPEG");

    private async Task ExportAllImagesToFolderAsync(ExportFormat format, string formatLabel)
    {
        if (Pages.Count == 0) return;

        var folder = _dialogService.PickFolder($"Select Folder for {formatLabel} Export");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        try
        {
            var models = Pages.Select(p => p.Model).ToList();
            var prefix = $"Scanny_{DateTime.Now:yyyy-MM-dd_HHmm}";
            var progress = new Progress<PdfExportProgress>(p =>
            {
                ProgressValue = (double)p.CurrentPage / p.TotalPages;
                StatusMessage = p.Message;
            });

            var count = await _imageExportService.ExportPagesToFolderAsync(models, folder, prefix, format, progress);
            StatusMessage = $"Exported {count} {formatLabel} image(s) to {folder}.";
            _dialogService.ShowInfo(
                $"{formatLabel} Export Complete",
                $"Successfully exported {count} page(s) as {formatLabel} images to:\n{folder}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"{formatLabel} export failed: {ex.Message}";
            _dialogService.ShowError($"{formatLabel} Export Error", ex.Message);
        }
        finally
        {
            IsBusy = false;
            ProgressValue = 0;
        }
    }

    [RelayCommand(CanExecute = nameof(CanExportCurrentPage))]
    private async Task ExportCurrentPageAsPdfAsync()
    {
        if (SelectedPage is null) return;

        var page = SelectedPage;
        var defaultName = $"Scanny_Page{page.PageNumber}_{DateTime.Now:yyyy-MM-dd_HHmm}.pdf";
        var savePath = _dialogService.PickSaveFilePath(
            $"Export Page {page.PageNumber} as PDF",
            "PDF Document (*.pdf)|*.pdf",
            ".pdf",
            defaultName);
        if (string.IsNullOrWhiteSpace(savePath))
        {
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        try
        {
            var progress = new Progress<PdfExportProgress>(p =>
            {
                ProgressValue = (double)p.CurrentPage / p.TotalPages;
                StatusMessage = p.Message;
            });

            await _pdfExportService.ExportAsync(new[] { page.Model }, savePath, SelectedPaperSize, progress);
            StatusMessage = $"Exported page {page.PageNumber} to {Path.GetFileName(savePath)}.";
            _dialogService.ShowInfo(
                "PDF Export Complete",
                $"Successfully exported page {page.PageNumber} to:\n{savePath}");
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

    [RelayCommand(CanExecute = nameof(CanExportCurrentPage))]
    private Task ExportCurrentPageAsPngAsync()
        => ExportCurrentPageAsImageAsync(ExportFormat.Png, "PNG", "PNG Image (*.png)|*.png", ".png");

    [RelayCommand(CanExecute = nameof(CanExportCurrentPage))]
    private Task ExportCurrentPageAsJpegAsync()
        => ExportCurrentPageAsImageAsync(ExportFormat.Jpeg, "JPEG", "JPEG Image (*.jpg;*.jpeg)|*.jpg;*.jpeg", ".jpg");

    [RelayCommand(CanExecute = nameof(CanExportCurrentPage))]
    private Task ExportCurrentPageAsTiffAsync()
        => ExportCurrentPageAsImageAsync(ExportFormat.Tiff, "TIFF", "TIFF Image (*.tif;*.tiff)|*.tif;*.tiff", ".tif");

    [RelayCommand(CanExecute = nameof(CanExportCurrentPage))]
    private Task ExportCurrentPageAsBmpAsync()
        => ExportCurrentPageAsImageAsync(ExportFormat.Bmp, "BMP", "Bitmap Image (*.bmp)|*.bmp", ".bmp");

    private async Task ExportCurrentPageAsImageAsync(
        ExportFormat format,
        string formatLabel,
        string filter,
        string defaultExt)
    {
        if (SelectedPage is null) return;

        var page = SelectedPage;
        var defaultName = $"Scanny_Page{page.PageNumber}_{DateTime.Now:yyyy-MM-dd_HHmm}{defaultExt}";
        var savePath = _dialogService.PickSaveFilePath(
            $"Export Page {page.PageNumber} as {formatLabel}",
            filter,
            defaultExt,
            defaultName);
        if (string.IsNullOrWhiteSpace(savePath))
        {
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        try
        {
            StatusMessage = $"Exporting page {page.PageNumber} as {formatLabel}...";
            await _imageExportService.ExportSinglePageAsync(page.Model, savePath, format);
            ProgressValue = 1;
            StatusMessage = $"Exported page {page.PageNumber} to {Path.GetFileName(savePath)}.";
            _dialogService.ShowInfo(
                $"{formatLabel} Export Complete",
                $"Successfully exported page {page.PageNumber} to:\n{savePath}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"{formatLabel} export failed: {ex.Message}";
            _dialogService.ShowError($"{formatLabel} Export Error", ex.Message);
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

    private void CommitAndRenderSelectedPage(string? coalesceKey)
    {
        if (SelectedPage is null) return;
        var page = SelectedPage;
        var before = page.Model.Adjustments.Clone();
        var nextCleanup = SelectedCleanup;
        var nextBrightness = Math.Round(Brightness, 1);
        var nextContrast = Math.Round(Contrast, 1);

        if (before.Cleanup == nextCleanup &&
            Math.Abs(before.Brightness - nextBrightness) < 0.01 &&
            Math.Abs(before.Contrast - nextContrast) < 0.01)
        {
            return;
        }

        page.Model.Adjustments.Cleanup = nextCleanup;
        page.Model.Adjustments.Brightness = nextBrightness;
        page.Model.Adjustments.Contrast = nextContrast;
        var after = page.Model.Adjustments.Clone();
        PersistAndRefresh(page);

        var desc = coalesceKey is not null ? "Adjust tone" : $"Cleanup: {nextCleanup}";
        PushAdjustmentUndo(page, desc, before, after, coalesceKey);
    }

    private void ApplyAdjustmentSnapshot(PageItemViewModel page, PageAdjustments snapshot)
    {
        page.Model.Adjustments = snapshot.Clone();
        if (page == SelectedPage)
        {
            _renderDebounceTimer.Stop();
            _suppressAdjustmentUpdates = true;
            try
            {
                SelectedCleanup = page.Model.Adjustments.Cleanup;
                Brightness = page.Model.Adjustments.Brightness;
                Contrast = page.Model.Adjustments.Contrast;
                PendingCrop = page.Model.Adjustments.Crop;
            }
            finally
            {
                _suppressAdjustmentUpdates = false;
            }
        }
        PersistAndRefresh(page);
    }

    private void PushAdjustmentUndo(
        PageItemViewModel page,
        string description,
        PageAdjustments before,
        PageAdjustments after,
        string? coalesceKey = null)
    {
        var beforeClone = before.Clone();
        var afterClone = after.Clone();
        _undoRedoService.Push(new UndoAction(
            description,
            () => ApplyAdjustmentSnapshot(page, beforeClone),
            () => ApplyAdjustmentSnapshot(page, afterClone),
            coalesceKey));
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
