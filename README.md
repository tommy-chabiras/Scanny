# BetterScan

A modern, non-destructive Windows desktop scanner utility built with **.NET 8 WPF**, **CommunityToolkit.Mvvm**, and **PdfSharpCore**.

## Features
- **3-Pane Desktop UI**:
  - **Left panel**: Scanner selector, scan presets (+ save custom), DPI/paper size/color mode/source settings, **Scan Page (Import Image)**, and **Add Synthetic Sample Page**.
  - **Center preview**: High-res page preview with zoom/fit, rotation, interactive drag-to-crop overlay, cleanup filters (Auto Contrast, Document Clean, Grayscale, Otsu B&W), brightness/contrast sliders, original-vs-edited toggle, reset, and Apply to All.
  - **Bottom strip**: Multi-page horizontal thumbnail strip with page badges, adjustment pills, move left/right, remove, clear all, and drag-and-drop image import.
- **Non-Destructive Pipeline**: Original scanned PNGs are always kept unaltered on disk. Edits are saved in sidecar `.meta.json` files inside `%LOCALAPPDATA%\BetterScan\CurrentSession` and applied on preview/export.
- **Multi-Page PDF Export**: Exports all pages to a PDF via `PdfSharpCore`, honoring page size (Letter, A4, Legal, or Auto DPI sizing) and orientation after rotation/crop.
- **Dark & Light Themes**: Toggle between neutral dark and light themes from the header bar.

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
| `R` | Rotate selected page 90° clockwise |
| `Shift+R` | Rotate selected page 90° counter-clockwise |
| `Del` | Remove selected page |
| `Ctrl+S` | Export to Multi-Page PDF |
| `Esc` | Cancel crop mode |
| `Left` / `Right` | Navigate between pages |
