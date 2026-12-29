using System.Windows;
using BetterScan.Hardware;
using BetterScan.ImageProcessing;
using BetterScan.Services;
using BetterScan.ViewModels;
using BetterScan.Views;

namespace BetterScan;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ScrollBubbling.RegisterGlobalHandlers();

        // Strict separation composition root:
        // Hardware (IScannerService) <-> ImageProcessing (IImageProcessor/IRawImageConverter) <-> Services <-> ViewModels <-> Views
        var dialogService = new DialogService();
        var themeService = new ThemeService();
        var imageProcessor = new ImageProcessor();
        var wiaScannerService = new WiaScannerService(imageProcessor);
        var mockScannerService = new MockScannerService(imageProcessor, dialogService.PickImages);
        var scannerService = new CompositeScannerService(wiaScannerService, mockScannerService);
        var pdfExportService = new PdfExportService(imageProcessor);
        var imageExportService = new ImageExportService(imageProcessor);
        var presetService = new PresetService();
        var sessionStorage = new SessionStorage();
        var undoRedoService = new UndoRedoService();

        var viewModel = new MainViewModel(
            scannerService,
            imageProcessor,
            pdfExportService,
            imageExportService,
            presetService,
            sessionStorage,
            dialogService,
            themeService,
            undoRedoService);

        var mainWindow = new MainWindow(viewModel);
        MainWindow = mainWindow;
        mainWindow.Closed += (_, _) => viewModel.CleanupSessionOnExit();
        themeService.ApplyWindowTheme(mainWindow);
        mainWindow.Show();

        await viewModel.InitializeAsync();
    }
}
