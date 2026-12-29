# Scanny — Backlog & Issue Tracker

## Open Bugs / Issues
- *(None currently logged. Add new bugs or regressions here as `- [ ] Description`.)*


## Changes
- *(Add changes here as `- [ ] Description`.)*


## Planned Features
- *(Add upcoming features or enhancements here as `- [ ] Description`.)*

## Completed

### UI, Branding & Export Polish
- [x] Rename app to **Scanny**, remove `NON-DESTRUCTIVE` header badge, and remove redundant `"Original PNG preserved"` / `"(non-destructive)"` UI text.
- [x] Categorize and group the main preview pane top toolbars (History, Transform, Cleanup, Adjustments, Tone, View/Zoom).
- [x] Enforce always-one-selected behavior for Cleanup options (`None`, `Auto`, `Clean`, `Gray`, `B&W`) using mutually exclusive radio buttons.
- [x] Unify bottom thumbnail strip destructive button terminology (`Delete Page` / `Delete All`) with tiered visual importance and confirmation copy.
- [x] Add multi-format and current-page export options (PDF, multi-page TIFF, PNG/JPEG folder batch, single-page PDF/PNG/JPEG/TIFF/BMP) via an Export PDF split button.
- [x] Add `ARCHITECTURE.md`, `CHANGELOG.md`, and agent tracking guidelines across `AGENTS.md`, `BACKLOG.md`, and `README.md`.
- [x] Replace left-pane presets list with a dropdown (`ComboBox`) showing description underneath and preserving custom preset deletion.
- [x] Add right-click context menu actions on page thumbnails in the bottom pages pane.
- [x] Add themed vector icons to each device in the scanner dropdown.

### Bugs
- [x] Cropping selection should be same size across all zooms, needs to be larger as well.
- [x] Sliders for brightness and contrast should behave a bit better and slightly larger as well.
- [x] When cropping, resizing then cancelling the crop will persist next time you try to crop and feel unresponsive — reset when cancelling.
- [x] Page names cut off at the bottom panel.
- [x] Dark mode should change top of window color as well.
- [x] Bottom pane, preview background and page should be better distinguished (thumbnail wells).
- [x] Bottom pane, the options menu for each preview should match other dropdowns in dark mode.
- [x] Hover hints (tooltips) not properly viewable in dark mode.
- [x] Left pane "Apply preset cleanup as metadata" checkbox text cut off; raised min width and enabled text wrapping for checkbox and description.
- [x] Bottom pages pane page count badge not vertically centered or aligned with `PAGES` text.
- [x] Dragging pages to reorder no longer selects other pages as the cursor passes over them.
- [x] Scrolling over closed dropdowns no longer changes the selected option; wheel events forward to the parent scroll container.
- [x] Brightness and contrast sliders support click-and-hold dragging directly from the track, not just the thumb circle.
- [x] Scanner dropdown popup width and text now stay constrained to the input width with ellipsis truncation at minimum pane width.
- [x] Deleted or cleared pages no longer reappear when closing and reopening the app (while keeping in-session Undo/Redo intact).
- [x] Real WIA/WSD scanner detection now uses the correct `WIA_DPS_DOCUMENT_HANDLING_CAPABILITIES` property ID, sends a WS-Discovery wake probe when no scanners are initially found, auto-refreshes on `WM_DEVICECHANGE`, auto-selects newly detected real scanners over mock devices, and snaps requested DPI to the nearest supported scanner DPI.

### Features
- [x] Left and bottom panels should be resizable with minimum height/width.
- [x] Drag and drop pages to reorder them.
- [x] Page flipping feature (horizontal and vertical).
- [x] Pages at bottom pane have 3-dot options menu (top-right) and red square trash delete button (bottom-left).
- [x] Way to delete non-default (custom) presets.
- [x] App-wide undo and redo using standard hotkeys (`Ctrl+Z`, `Ctrl+Y` / `Ctrl+Shift+Z`).
- [x] Live drag-and-drop page reordering with visual preview following cursor while siblings adjust.
- [x] Option to import files from the bottom pages panel via file browser (header button and empty-state button).
