# Changelog

All notable changes to **Scanny** (formerly BetterScan) are documented in this file.
Format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added
- Multi-format and current-page export via top-right **Export PDF** split button:
  - Export all pages as PDF (`Ctrl+S`), Multi-Page TIFF (LZW), PNG images to a folder, or JPEG images to a folder.
  - Export current page as PDF, PNG, JPEG, TIFF, or BMP.
- `ExportFormat` enum (`Models/ExportFormat.cs`), `IImageExportService` / `ImageExportService` (`Services/`), and `IImageProcessor.RenderFullResolution`.
- `IDialogService.PickSaveFilePath` and `IDialogService.PickFolder` (via `OpenFolderDialog`).
- Tiered danger button styles (`DangerSubtleButtonStyle`, `DangerPrimaryButtonStyle`), grouped toolbar styles (`ToolbarGroupBorderStyle`, `ToolbarGroupCaptionStyle`, `CompactToolbarButtonStyle`, `CompactToolbarToggleButtonStyle`), segmented control styles (`SegmentedTrackBorderStyle`, `SegmentedToggleButtonStyle`, `SegmentedRadioButtonStyle`), and split-button styles (`PrimarySplitLeftButtonStyle`, `PrimarySplitRightButtonStyle`).
- Project documentation for agents and contributors: `ARCHITECTURE.md` and `CHANGELOG.md`.
- `SliderDragBehavior` attached behavior (`Views/SliderDragBehavior.cs`) enabling click-and-hold dragging anywhere along slider tracks.
- `ImportFilesCommand` (`ViewModels/MainViewModel.cs`) and **+ Import Files** / **Import Files...** buttons in the bottom pages panel header and empty state (`Views/MainWindow.xaml`).
- Right-click page actions context menu on thumbnail cards in the bottom pages pane, sharing `PageActionsContextMenu` (`x:Shared="False"`) with the 3-dot menu button and selecting the right-clicked page (`Views/MainWindow.xaml`, `Views/MainWindow.xaml.cs`).
- Distinct themed vector icons inside rounded badges for each device type in the **Scanner** dropdown (real WIA flatbed, real WIA ADF feeder, mock flatbed, mock ADF feeder) with ellipsis truncation (`Views/MainWindow.xaml`).

### Changed
- Rebranded app title, header brand, PDF `Creator` metadata, default export filenames, and initialization error title from **BetterScan** to **Scanny** (internal project file/namespace/AppData paths remain `BetterScan` for compatibility).
- Reorganized the center preview toolbar into labeled atomic groups: **HISTORY**, **TRANSFORM**, **CLEANUP**, and **ADJUSTMENTS** (Row 0), plus **TONE** sliders and view/zoom controls (`Original` + zoom bar) (Row 1).
- Changed **Cleanup** options (`None`, `Auto`, `Clean`, `Gray`, `B&W`) to mutually exclusive `RadioButton`s so one option is always selected.
- Unified bottom thumbnail strip destructive button terminology and importance: **Delete Page** (outlined subtle danger + trash icon) and **Delete All** (solid primary danger), separated from reorder buttons; updated confirmation dialog, undo labels, status messages, and shortcut hint (`Del: Delete`).
- Replaced the left-pane **Presets** `ListBox` with a `ComboBox` (`ModernComboBoxStyle`) displaying the preset name in the selection box (with ellipsis truncation), name/description/delete action in dropdown items, selected preset description underneath, and a compact delete button next to the dropdown for custom presets (`Views/MainWindow.xaml`).
- Updated `AGENTS.md`, `BACKLOG.md`, and `README.md` with current architecture, keyboard shortcuts, and tracking rules.

### Fixed
- Added an implicit `ToolTip` style in `Themes/Styles.xaml` using dynamic theme brushes so hover hints are readable in both dark and light modes.
- Enabled text wrapping for `CheckBox` templates (`Themes/Styles.xaml`) and increased the left pane `MinWidth` from `240` to `260` so `"Apply preset cleanup as metadata"` and its description wrap cleanly without clipping (`Views/MainWindow.xaml`).
- Vertically centered the `PAGES` label, badge border, and page count text in the bottom pages pane header (`Views/MainWindow.xaml`).
- Prevented `PagesListBox` built-in drag-selection from selecting hovered sibling pages during live thumbnail drag-to-reorder (`Views/MainWindow.xaml.cs`).
- Suppressed unintended mouse-wheel option changes on closed `ComboBox` controls by registering a global `PreviewMouseWheel` class handler in `ScrollBubbling.RegisterGlobalHandlers()` (`Views/ScrollBubbling.cs`, `App.xaml.cs`) that forwards wheel events to the parent container when the dropdown is closed.
- Enabled click-and-hold dragging from anywhere on Brightness/Contrast slider tracks via `SliderDragBehavior.EnableTrackDrag` (`Views/SliderDragBehavior.cs`, `Themes/Styles.xaml`).
- Constrained `ModernComboBoxStyle` popup width to the input width (`MaxWidth="{TemplateBinding ActualWidth}"`) with disabled horizontal scrolling and ellipsis truncation on both the selection box and dropdown items (`Themes/Styles.xaml`).
- Persisted page deletions, "Delete All", and undone scan/sample additions immediately by removing `.meta.json` sidecar files while preserving original PNGs for in-session Undo/Redo (`Services/SessionStorage.cs`, `ViewModels/MainViewModel.cs`), and pruned orphaned session files on startup and window close (`App.xaml.cs`).
- Fixed real WIA/WSD scanner detection and arrival handling: corrected `PropDocumentHandlingCapabilities` from `3087` to `3086`, added a WS-Discovery multicast wake probe when initial WIA enumeration returns no devices, snapped requested scan DPI to the nearest supported resolution (`Hardware/WiaScannerService.cs`), added debounced `WM_DEVICECHANGE` auto-refresh (`Views/MainWindow.xaml.cs`), and auto-selected newly discovered real scanners over mock devices (`ViewModels/MainViewModel.cs`).

### Removed
- `NON-DESTRUCTIVE` badge from the top utility header.
- `"Original PNG preserved"` text from the center active-page header pill.
- Redundant `"(non-destructive)"` / `"non-destructive"` wording from toolbar tooltips and status messages.

## [0.3.0] — Wave 2 (Undo/Redo, Live Reorder & Thumbnail Polish)

### Added
- App-wide `UndoRedoService` with `coalesceKey` merging for continuous adjustments, toolbar Undo/Redo buttons, and `Ctrl+Z` / `Ctrl+Y` / `Ctrl+Shift+Z` shortcuts (`4b639eb`, `30cc566`).
- Live thumbnail drag-and-drop reordering with `PageDragAdorner` and real-time sibling shifting (`8ce7dd4`, `30cc566`).
- Distinct thumbnail wells and themed `ContextMenu` styling (`8ce7dd4`, `30cc566`).

## [0.2.0] — Wave 1 (UX, Flipping, Presets & Theme Polish)

### Added
- Resizable left and bottom panes with `GridSplitter` and min/max constraints (`31c50a5`).
- Lossless horizontal and vertical page flipping in the imaging pipeline and UI (`2cc346e`, `31c50a5`).
- 3-dot page actions menu and red square trash delete button on thumbnail cards (`31c50a5`).
- Custom preset deletion (`2cc346e`, `31c50a5`).
- Dark titlebar theming via DWM in `ThemeService` (`2cc346e`).
- Windows (WIA) scanner detection via `WiaScannerService` / `CompositeScannerService` and cursor-anchored zoom/pan via `PreviewViewport` (`f242adf`).

### Fixed
- Crop overlay handle sizing across zoom levels and resetting pending crop on cancel (`66434d0`).
- Preset list scroll bubbling and thumbnail page name truncation (`f242adf`, `31c50a5`).
- Brightness/contrast slider sizing and responsiveness (`31c50a5`).

## [0.1.0] — Initial Release
- Initial BetterScan .NET 8 WPF 3-pane desktop scanner app with `MockScannerService`, `ImageProcessor`, `SessionStorage`, `PresetService`, `PdfExportService`, `DialogService`, `ThemeService`, dark/light themes, and `CropOverlay` (`6339471`).
