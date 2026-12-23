# Scanny

A modern Windows desktop scanner utility built with **.NET 8 WPF**, **CommunityToolkit.Mvvm**, and **PdfSharpCore**.

## Features
- **3-Pane Resizable Desktop UI**:
  - **Left panel**: Scanner selector (WIA hardware + mock scanner), scan presets (+ save/delete custom), DPI/paper size/color mode/source settings, **Scan Page (Import Image)**, and **Add Synthetic Sample Page**.
  - **Center preview**: Grouped edit toolbar (**History**, **Transform**, **Cleanup**, **Adjustments**), **Tone** sliders (brightness/contrast), **Original** compare toggle, cursor-anchored zoom/pan, lossless rotation/flip, interactive drag-to-crop overlay, cleanup filters (always one selected: `None`, `Auto`, `Clean`, `Gray`, `B&W`), Reset, and Apply to All.
  - **Bottom strip**: Multi-page horizontal thumbnail strip with distinct wells, page badges, adjustment pills, live drag-and-drop reordering, 3-dot page menu, trash button, **Delete Page** / **Delete All** hierarchy, and drag-and-drop image import.
- **Multi-Format Export**: Primary **Export PDF** button (`Ctrl+S`) on the top right with a split-button dropdown for:
  - **All pages**: PDF, Multi-Page TIFF (LZW), PNG images (folder), JPEG images (folder).
  - **Current page**: PDF, PNG, JPEG, TIFF, BMP.
- **App-Wide Undo/Redo**: Full undo/redo history across edits, reordering, deletions, and custom presets.
- **Dark & Light Themes**: Neutral dark and light palettes including dark native titlebar styling.

## Requirements
- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

## Running the Project
From the repository root:

```powershell
dotnet run
```

To build without launching:

```powershell
dotnet build
```

You can also open `BetterScan.csproj` directly in Visual Studio 2022 or JetBrains Rider and press **F5**.

## Keyboard Shortcuts
| Shortcut | Action |
| --- | --- |
| `Ctrl+Z` | Undo |
| `Ctrl+Y` / `Ctrl+Shift+Z` | Redo |
| `R` | Rotate selected page 90° clockwise |
| `Shift+R` | Rotate selected page 90° counter-clockwise |
| `Del` | Delete selected page |
| `Ctrl+S` | Export all pages to Multi-Page PDF |
| `Esc` | Cancel crop mode or active page drag |
| `Left` / `Right` | Navigate between pages |

## Documentation
- [`ARCHITECTURE.md`](ARCHITECTURE.md) — Architecture, file map, pipelines, and WPF conventions.
- [`CHANGELOG.md`](CHANGELOG.md) — Revision history and release notes.
- [`BACKLOG.md`](BACKLOG.md) — Open bugs, planned features, and completed items.
- [`AGENTS.md`](AGENTS.md) — Contributor and AI agent workflow rules.
