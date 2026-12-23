# Project: BetterScan (Windows Desktop Scanner App)

- **Stack**: .NET 8 WPF (`net8.0-windows`, C#), MVVM pattern (`CommunityToolkit.Mvvm`), `PdfSharpCore` for multi-page PDF export.
- **Project Layout**:
  - `BetterScan.csproj` — single root project (`dotnet build` and `dotnet run` work directly from repo root).
  - `Hardware/` — scanner hardware abstraction (`IScannerService`, `IRawImageConverter`) and `MockScannerService`. Must stay decoupled from UI dialogs and Views.
  - `ImageProcessing/` — non-destructive imaging pipeline (`IImageProcessor`, `ImageProcessor`).
  - `Models/` — domain models (`ScannedPage`, `PageAdjustments`, `CropRect`, `ScanSettings`, `ScanPreset`, `ScannerDevice`).
  - `Services/` — `SessionStorage`, `PdfExportService`, `PresetService`, `DialogService`, `ThemeService`.
  - `ViewModels/` — `MainViewModel`, `PageItemViewModel` using `CommunityToolkit.Mvvm`.
  - `Views/` — `MainWindow` (3-pane UI: left settings/presets, center preview + toolbar, bottom thumbnail strip) and `CropOverlay`.
  - `Themes/` — `DarkTheme.xaml`, `LightTheme.xaml`, `Styles.xaml`.
  - `Converters/` — XAML value converters (`ValueConverters.cs`).
- **Architecture**: Strict separation between UI (`ViewModels`/`Views`), `ImageProcessing`, and `Hardware` (`IScannerService`). Wire dependencies in `App.xaml.cs`.
- **Non-destructive edits**: Always keep the original scanned PNG unaltered on disk; store rotation, crop, brightness, contrast, and cleanup adjustments as sidecar `.meta.json` metadata applied on preview/export.
- **UI Style**: Clean, modern dark/light neutral desktop utility, keyboard shortcuts (`Del` to remove page, `R` / `Shift+R` to rotate, `Ctrl+S` to export PDF, `Esc` to cancel crop, `Left`/`Right` to navigate pages).
- **Commands**:
  - Build: `dotnet build`
  - Run: `dotnet run`
- **Git / Commits**: Every completed change, bug fix, or feature must be committed locally with a clear, descriptive commit message (grouped cleanly by logical unit) before finishing a task.
