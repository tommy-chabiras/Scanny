# Project: Scanny (Windows Desktop Scanner App)

- **Stack**: .NET 8 WPF (`net8.0-windows`, C#), MVVM pattern (`CommunityToolkit.Mvvm`), `PdfSharpCore` for PDF export.
- **Naming note**: User-facing app name is **Scanny**. The project file (`BetterScan.csproj`), C# root namespace (`BetterScan.*`), and local data directory (`%LOCALAPPDATA%\BetterScan`) retain `BetterScan` for compatibility.
- **Reference Docs**: Read [`ARCHITECTURE.md`](ARCHITECTURE.md) before making structural changes. See [`CHANGELOG.md`](CHANGELOG.md) for revision history and [`BACKLOG.md`](BACKLOG.md) for bugs and planned features.
- **Project Layout**:
  - `BetterScan.csproj` — single root project (`dotnet build` and `dotnet run` work directly from repo root).
  - `Hardware/` — `IScannerService`, `IRawImageConverter`, `CompositeScannerService`, `WiaScannerService`, `MockScannerService`. Must stay decoupled from UI dialogs and Views.
  - `ImageProcessing/` — `IImageProcessor`, `ImageProcessor` (read-only over original PNGs; edits applied from `.meta.json` sidecar on render/export).
  - `Models/` — `ScannedPage`, `PageAdjustments`, `CropRect`, `ScanSettings`, `ScanPreset`, `ScannerDevice`, `ExportFormat`.
  - `Services/` — `SessionStorage`, `PdfExportService`, `ImageExportService`, `PresetService`, `DialogService`, `ThemeService`, `UndoRedoService`.
  - `ViewModels/` — `MainViewModel`, `PageItemViewModel` using `CommunityToolkit.Mvvm`.
  - `Views/` — `MainWindow` (3-pane UI + categorized preview toolbars + export split button), `PreviewViewport`, `CropOverlay`, `PageDragAdorner`, `ScrollBubbling`.
  - `Themes/` — `DarkTheme.xaml`, `LightTheme.xaml`, `Styles.xaml`.
  - `Converters/` — XAML value converters (`ValueConverters.cs`).
- **Architecture**: Strict separation between UI (`ViewModels`/`Views`), `ImageProcessing`, and `Hardware` (`IScannerService`). Wire dependencies manually in `App.xaml.cs`.
- **UI & Shortcuts**: Clean, modern dark/light neutral desktop utility (`Ctrl+Z` undo, `Ctrl+Y`/`Ctrl+Shift+Z` redo, `Del` delete page, `R` / `Shift+R` rotate, `Ctrl+S` export PDF, `Esc` cancel crop, `Left`/`Right` navigate pages).
- **Commands**:
  - Build: `dotnet build` (must succeed with 0 warnings and 0 errors)
  - Run: `dotnet run`

## Tracking & Documentation Rules
Every agent or contributor working on this repo must:
1. Read `ARCHITECTURE.md` before changing layer boundaries, pipelines, or WPF patterns.
2. Track reported bugs, issues, and planned features in `BACKLOG.md`, checking them off under **Completed** when resolved.
3. Record every meaningful change, feature, or bug fix in `CHANGELOG.md` under `## [Unreleased]`.
4. Keep `ARCHITECTURE.md` and `AGENTS.md` in sync whenever files, services, models, or conventions change.
5. Commit every completed change, bug fix, or feature locally with a clear, descriptive commit message (grouped cleanly by logical unit) before finishing a task.
