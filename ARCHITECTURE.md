# Scanny — Architecture & Developer Guide

## Overview & Naming Note

**Scanny** is a Windows desktop scanner utility built with **.NET 8 WPF** (`net8.0-windows`, C#), **MVVM** (`CommunityToolkit.Mvvm`), and **`PdfSharpCore`**.

> **Naming compatibility note:** The user-facing app name is **Scanny**. The project file (`BetterScan.csproj`), C# root namespace (`BetterScan.*`), and local data directory (`%LOCALAPPDATA%\BetterScan`) intentionally retain `BetterScan` to avoid breaking existing sessions, saved presets, and build tooling.

---

## Layer Boundaries & Composition Root

Dependencies are wired manually in `App.xaml.cs` (no external DI container):

```text
Views (XAML + minimal code-behind)
  └── ViewModels (CommunityToolkit.Mvvm)
        ├── Hardware (IScannerService, IRawImageConverter)
        ├── ImageProcessing (IImageProcessor)
        └── Services (IPdfExportService, IImageExportService, IPresetService,
                      ISessionStorage, IDialogService, IThemeService, IUndoRedoService)
              └── Models (plain domain data & enums)
```

- **`Hardware/`** must stay decoupled from UI dialogs and Views. UI interactions (such as picking mock image files) are passed in as delegates from `App.xaml.cs`.
- **`ImageProcessing/`** is a pure read-only pipeline over original scanned PNGs. Edits are stored in sidecar `.meta.json` files and applied on preview, thumbnail render, and export.
- **`ViewModels/`** never reference WPF Views directly; user prompts/file pickers go through `IDialogService`.

---

## Directory & File Map

| Path | Responsibility |
| --- | --- |
| `BetterScan.csproj` | Single root project (`dotnet build` / `dotnet run` from repo root). |
| `App.xaml`, `App.xaml.cs` | App startup, theme initialization, and manual composition root. |
| **Hardware/** | |
| `IScannerService.cs` | Scanner device discovery, scan execution, and image import contract. |
| `IRawImageConverter.cs` | Converts imported/scanned images into canonical unaltered PNGs. |
| `CompositeScannerService.cs` | Combines detected WIA scanners with the mock scanner devices. |
| `WiaScannerService.cs` | Windows Image Acquisition (WIA) device discovery (with WS-Discovery wake probe for sleeping WSD scanners) and scanning with nearest-supported DPI snapping. |
| `MockScannerService.cs` | Simulated scanner backed by user-selected image files. |
| **ImageProcessing/** | |
| `IImageProcessor.cs` | Pipeline interface (`LoadOriginal`, `RenderPreview`, `RenderThumbnail`, `RenderForExport`, `RenderFullResolution`, `GetImageDimensions`, `GenerateSampleScanAsync`). |
| `ImageProcessor.cs` | Implements `IImageProcessor` and `IRawImageConverter`. |
| **Models/** | |
| `ScannedPage.cs` | Domain model for a scanned page (file path, DPI, dimensions, `PageAdjustments`). |
| `PageAdjustments.cs` | Per-page edit state (rotation, flips, `CropRect`, `CleanupFilter`, brightness, contrast). |
| `CropRect.cs` | Normalized `[0..1]` crop bounds with `Clamp()` and `IsFull`. |
| `ScanSettings.cs` | Active scan parameters (`DeviceId`, DPI, `ColorMode`, `PaperSize`, `ScanSource`, defaults). |
| `ScanPreset.cs` | Built-in and user-saved custom scan presets (`IsCustom`). |
| `ScannerDevice.cs` | Metadata for a WIA or mock scanner device. |
| `ExportFormat.cs` | Supported export formats: `Pdf`, `Png`, `Jpeg`, `Tiff`, `Bmp`. |
| **Services/** | |
| `SessionStorage.cs` | Persists and restores scanned pages and sidecar `.meta.json` files; removes sidecars on delete/clear/undo (keeping PNGs for in-session undo) and prunes orphaned files on load and exit. |
| `PresetService.cs` | Loads built-in presets and persists/deletes custom presets. |
| `PdfExportService.cs` | Single- and multi-page PDF export using `PdfSharpCore`. |
| `ImageExportService.cs` | Single-page image export (PNG, JPEG, TIFF, BMP), multi-page LZW TIFF export, and batch PNG/JPEG folder export. |
| `DialogService.cs` | File open/save dialogs (`OpenFileDialog`, `SaveFileDialog`, `OpenFolderDialog`) and message boxes. |
| `ThemeService.cs` | Runtime dark/light resource dictionary switching and DWM dark titlebar integration. |
| `UndoRedoService.cs` | App-wide undo/redo stack with `coalesceKey` merging for continuous adjustments. |
| **ViewModels/** | |
| `MainViewModel.cs` | Primary application state, scan/import, editing, reordering, presets, undo/redo, and export commands. |
| `PageItemViewModel.cs` | Wrapper for a single page thumbnail, display name, adjustment badge, and metadata. |
| **Views/** | |
| `MainWindow.xaml` / `.cs` | 3-pane layout (left settings/presets, center preview + categorized toolbars, bottom thumbnail strip), keyboard shortcuts, drag-and-drop file import, live thumbnail drag-reorder, `WM_DEVICECHANGE` scanner refresh hook, and export split-button menu. |
| `PreviewViewport.xaml` / `.cs` | Cursor-anchored zoom/pan surface keeping the image and `CropOverlay` aligned 1:1. |
| `CropOverlay.xaml` / `.cs` | Interactive drag-to-crop overlay with zoom-invariant edge/corner handles. |
| `PageDragAdorner.cs` | Visual adorner rendered while dragging a thumbnail to reorder pages live. |
| `ScrollBubbling.cs` | Attached behavior so mouse-wheel scrolling passes cleanly through nested list controls and closed `ComboBox`es. |
| `SliderDragBehavior.cs` | Attached behavior allowing click-and-hold dragging anywhere along slider tracks. |
| **Themes/** | |
| `DarkTheme.xaml` | Dark neutral palette color and brush tokens. |
| `LightTheme.xaml` | Light neutral palette color and brush tokens. |
| `Styles.xaml` | Shared button, split-button, toolbar group card, segmented control, danger button, slider, combo box, checkbox, list item, and context menu styles. |
| **Converters/** | |
| `ValueConverters.cs` | XAML converters (`NotNullToBool`, `NullToVisibility`, `ZeroToVisibility`, `BoolToVisibility`, `EnumDisplay`, `EnumEquals`, `DpiFormat`, `PercentFormat`). |

---

## Core Pipelines

### 1. Scan & Import Flow
1. `MainViewModel` builds `ScanSettings` from the left pane and calls `IScannerService.ScanAsync` or `ImportImagesAsync`.
2. `CompositeScannerService` routes to `WiaScannerService` (real WIA hardware) or `MockScannerService` (file import).
3. `IRawImageConverter.ConvertToOriginalPngAsync` writes an unaltered PNG into the session directory.
4. `SessionStorage.RegisterPage` creates the `ScannedPage` and sidecar `.meta.json` file; `MainViewModel` adds a `PageItemViewModel` and pushes an undo action.

### 2. Imaging Pipeline (`ImageProcessor.ApplyPipeline`)
Applied in order on every preview, thumbnail, and export render:
1. Load original PNG from disk (read-only).
2. Lossless 90° rotation (`RotationDegrees`).
3. Lossless horizontal / vertical flip (`FlipHorizontal`, `FlipVertical`).
4. Normalized crop (`CropRect`).
5. Cleanup filter (`None`, `AutoContrast`, `DocumentClean`, `Grayscale`, `BlackAndWhite`).
6. Brightness / contrast adjustments.
7. Optional downscale (`maxPixelDimension > 0` for previews/thumbnails; `0` for full-resolution export).

### 3. Export Pipeline
- **Top-right split button**:
  - Primary left button runs `ExportPdfCommand` (`Ctrl+S`) for all pages.
  - Right chevron opens a `ContextMenu` offering:
    - **All pages**: PDF, Multi-Page TIFF (LZW), PNG Images (folder), JPEG Images (folder).
    - **Current page**: PDF, PNG, JPEG, TIFF, BMP.
- `PdfExportService` renders each page via `IImageProcessor.RenderForExport` and embeds it into `PdfSharpCore`, respecting `PaperSize` (`Letter`, `A4`, `Legal`, `Auto`) and orientation.
- `ImageExportService` renders full-resolution bitmaps via `IImageProcessor.RenderFullResolution` and encodes with WPF codecs (`PngBitmapEncoder`, `JpegBitmapEncoder` at quality 92, `TiffBitmapEncoder` with LZW compression, `BmpBitmapEncoder`).

### 4. App-Wide Undo/Redo (`UndoRedoService`)
- Tracks `UndoAction(description, undo, redo, coalesceKey?)`.
- Continuous slider edits (brightness/contrast) are debounced in `MainViewModel` (90 ms) and merged via `coalesceKey` (`tone-{pageId}`).
- Reordering, rotation, flips, crops, cleanup changes, resets, apply-to-all, page add/delete/delete-all, and custom preset save/delete are all undoable (`Ctrl+Z` / `Ctrl+Y` / `Ctrl+Shift+Z`).

---

## WPF Patterns & Gotchas

- **`ContextMenu` command binding**: `ContextMenu` lives in a separate visual tree. Store the window `DataContext` in the anchor button's `Tag` and bind menu item commands via `PlacementTarget.Tag.<CommandName>` with `RelativeSource={RelativeSource AncestorType=ContextMenu}`.
- **Always-one-selected segmented controls**: Use `RadioButton` (with `GroupName`) and `Mode=TwoWay` binding against `EnumEqualsConverter` (which returns `Binding.DoNothing` when `value` is `false`). This prevents users from accidentally unselecting the active option (e.g., Cleanup filters).
- **Split-button styles**: `PrimarySplitLeftButtonStyle` and `PrimarySplitRightButtonStyle` share the accent palette with joined inner corners and a subtle translucent divider border.
- **No `CornerRadius` on `Button` styles**: In WPF, `CornerRadius` belongs on the template `Border`, never as a `<Setter>` on `TargetType="Button"`.
- **1:1 Crop coordinates**: `CropOverlay` sits inside `PreviewViewport` directly over the rendered image bounds so normalized `[0..1]` `CropRect` coordinates match pixels regardless of zoom or pan.
- **Dark titlebar**: `ThemeService` calls Windows DWM attributes when switching themes so the native window chrome matches the app palette.
- **Local storage paths**:
  - Active session (PNGs + `.meta.json` sidecars): `%LOCALAPPDATA%\BetterScan\CurrentSession` (sidecars are deleted on page delete/clear/undo and orphaned PNGs are pruned on startup and window close).
  - Custom scan presets: `%LOCALAPPDATA%\BetterScan\presets.json`
