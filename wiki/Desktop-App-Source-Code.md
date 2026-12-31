# Desktop App (`EzTierList.App`)

`src/EzTierList.App/` is an unpackaged **WinUI 3** desktop application targeting `net10.0-windows10.0.26100.0` (`win-x64`) built with `CommunityToolkit.Mvvm` (`8.4.2`) and `Microsoft.WindowsAppSDK` (`2.7.2`).

---

## 1. Application Bootstrap & Styling

### `App.xaml` & `App.xaml.cs`
- **`App.xaml`** merges WinUI 3's `XamlControlsResources` with `ms-appx:///Styles/MinimalStyles.xaml`.
- **`App.xaml.cs`** exposes two static roots:
  - `App.Services` (`AppServices`)
  - `App.MainWindow` (`MainWindow?`)
- **Crash Logging:** Hooks `Application.UnhandledException`, `AppDomain.CurrentDomain.UnhandledException`, and `TaskScheduler.UnobservedTaskException` to append timestamped exception details and `HResult` values to `%LocalAppData%\ez-tierlist\crash.log`.
- **`OnLaunched` Sequence:**
  1. `await Services.InitializeAsync()` — loads `config.toml`, creates storage directories, initializes `AssetStore`, and runs `TemplateRepository.EnsureSeedTemplatesAsync()`.
  2. Instantiates `MainWindow(Services)`, attaches its Win32 `HWND` to `Services.FilePicker`, and activates the window.
  3. If `config.toml` fell back due to a syntax error, raises a warning notification in the `StatusInfoBar`.
  4. Calls `await MainWindow.InitializeAsync()` to navigate to `ListsWorkspacePage`.

### `Styles/MinimalStyles.xaml` & `Converters/ValueConverters.cs`
- **`MinimalStyles.xaml`** defines reusable WinUI 3 `ThemeResource`-backed styles so both Light and Dark themes update automatically:
  - Card & container borders: `EzCardBorderStyle`, `EzSelectedCardBorderStyle` (2 px accent border), `EzSecondaryCardBorderStyle`, `EzTileBorderStyle`, `EzSubtlePillBorderStyle`, `EzSmallBadgeBorderStyle`, `EzBracketChampionBorderStyle` (`#E5C07B` gold border), `EzExportSurfaceBorderStyle`.
  - Chart shapes: `EzAxisTickRectStyle`, `EzAxisStemRectStyle`, `EzAccentDotEllipseStyle`.
  - Seamless inline metadata inputs: `EzInlineTitleBoxStyle`, `EzInlineDescriptionBoxStyle`, `EzInlineCategoryBoxStyle`.
- **`ValueConverters.cs`** registers five converters into `MinimalStyles.xaml`:
  - `BoolToVisibilityConverter` / `InverseBoolToVisibilityConverter`
  - `NotEmptyStringToVisibilityConverter`
  - `HexToBrushConverter` / `HexToContrastBrushConverter`

---

## 2. Services Layer (`Services/Services.cs`)

| Class | Responsibility |
| :--- | :--- |
| **`ColorHelperEx`** | Holds the 10-color `MinimalPalette`, parses 6- or 8-digit hex strings (`ParseHex`), formats `#RRGGBB` (`ToHex`), and computes WCAG 2.1 relative luminance (`GetContrastBrush`) to pick crisp dark (`#18181B`) vs white text over any tier color. |
| **`ShellLauncherService`** | Wraps `Process.Start` (`UseShellExecute = true`) for opening attached files in their default Windows app (`OpenFile`), opening folders in Explorer (`OpenFolder`), and highlighting specific files (`RevealInExplorer` via `explorer.exe /select,"..."`). |
| **`FilePickerService`** | Wraps WinRT `FileOpenPicker`, `FileSavePicker`, and `FolderPicker`, binding each picker to the `MainWindow` HWND via `WindowNative.GetWindowHandle` + `InitializeWithWindow.Initialize` (mandatory for unpackaged WinUI 3 apps). Sanitizes suggested save filenames. |
| **`AssetVisualService`** | In-memory cache of decoded `ImageSource` thumbnails and their natural width/height aspect ratios (`_cache`, `_ratios`), keyed by `assetId`. Decodes image assets with `DecodePixelWidth = 400` from a memory stream (so files on disk are never locked!) and falls back to `StorageFile.GetThumbnailAsync(ThumbnailMode.SingleItem, 192)` for non-image files. Supports `Evict(ids)` and `UpdateAssetStore(store)`. |
| **`AppServices`** | Central service hub and event bus (`ConfigChanged`, `ConfigReloaded`, `NotificationRequested`, `FocusModeChanged`). Also provides `ApplyTheme(...)` helpers that work around WinUI 3 popup theming quirks on `ContentDialog`, `Flyout`, and `MenuFlyout` by propagating `RequestedTheme` to the popup visual parent when opened. |

---

## 3. ViewModels (`ViewModels/`)

All ViewModels use `CommunityToolkit.Mvvm` `[ObservableProperty]` partial properties.

### `ViewModels/EditorViewModel.cs`

- **`UndoRedoStack<T>(maxDepth = 50)`**: Generic snapshot stack backed by `LinkedList<T>` (for O(1) oldest-entry eviction when exceeding 50 steps) and `Stack<T>` for redo.
- **`TierItemViewModel`**: Wraps a `TierItem` + `AssetRecord?`. Computes `ExtensionBadge` (e.g., `"PDF"`), `TooltipText`, `HasAttachedFile`, and asynchronously loads either `CoverAssetId` (preferred) or `AssetId` via `AssetVisualService`, recording `NaturalAspectRatio`.
- **`TierRowViewModel`**: Wraps `TierRow`, exposing observable `Name`, `ColorHex`, `LabelWidth`, and `ObservableCollection<TierItemViewModel> Items`.
- **`TierListEditorViewModel`**: Owns the active `TierListDocument` and coordinates all editor operations:
  - **`MutateAsync(change, reloadIcon)`**: Clones a pre-change snapshot, executes `change(Document)`, pushes to `_history`, syncs `CanUndo`/`CanRedo`, rebuilds observable collections, fires `LayoutSurfaceInvalidated`, and triggers `ScheduleSave()`.
  - **Debounced Persistence (`ScheduleSave`)**: Cancels any in-flight `CancellationTokenSource`, waits **250 ms**, then saves asynchronously on a background thread and raises `DocumentSaved(summary)` so `ListsWorkspaceViewModel` keeps the library switcher and card grid in sync. `SaveNowAsync()` flushes immediately before switching lists, exporting, or duplicating.
  - **Zoom & Multi-Tier Selection**: Clamps `ZoomLevel` to `[0.5, 2.0]` (0.15 step buttons, `ResetZoom` fires `ViewResetRequested`), and tracks `_selectedTierIds` for batch `DeleteSelectedTiersAsync()`.
  - **File & Browser Drop Ingestion**: `AddFilesAsync` imports local paths into `AssetStore` with empty default labels (`Label = ""`); `AddBrowserDropAsync` tries `WebImageHelper.ExtractImageCandidates` + `DownloadImageAsync` first and falls back to raw `BitmapBytes` from the drop payload.
  - **Layout Options & Size Reset**: Updating `LayoutOptions.ItemSize` clears individual `TierItem.CustomSize` overrides so the per-list slider acts uniformly; `ResetUnrankedThumbnailSizesAsync()` resets only unranked items' custom sizes.

### `ViewModels/LibraryViewModels.cs`

- **`LibraryCardViewModel`**: Unified card VM used by both **All Lists** and **Templates** grids (`FromList` / `FromTemplate`), lazily loading custom card icons via `LoadIconAsync`.
- **`ListsWorkspaceViewModel`**:
  - Manages `Lists`, filtered `ListCards`, dynamic `Categories` dropdown, search query, sort order, grid vs. editor mode (`IsGridView`), and multi-select batch mode (`IsSelectionMode`).
  - Restores `config.toml`'s `last_opened_list_id` on startup when `open_last_list_on_startup` is enabled.
  - **`DeleteByIdWithAssetsAsync(id)`**: Deletes a tier list, scans all remaining lists and templates to build the set of still-referenced asset IDs, deletes only unshared assets from `AssetStore`, evicts them from `AssetVisualService`, and notifies the user with MB reclaimed and shared-file count.
  - Handles single and batch duplicate, delete, `.zip` export, and `.zip` import (automatically routing `TierList`, `Template`, and `Batch` bundles).
- **`TemplatesViewModel`**: Mirror workflow for templates—search, category filter, 5 sort modes, batch selection, built-in restoration (`RestoreBuiltInAsync`), and `.zip` import/export.
- **`SettingsViewModel`**:
  - Two-way binds appearance & behavior controls directly to `AppConfig` and immediately saves to `config.toml`.
  - Handles `ApplyDataDirAsync`, `ReloadConfigAsync`, `CleanOrphansAsync`, `ToggleStartMenuShortcut`, and the two-step GitHub release update flow (`CheckForUpdateAsync` → `ApplyUpdateAsync`).
  - `ResolveAppVersion()` reads `[AssemblyInformationalVersion]` (stripping `+commitHash`), normalizing to `vX.Y.Z`.

---

## 4. Views & Custom Controls (`Views/`)

### `MainWindow.xaml(.cs)`
- Uses `<MicaBackdrop Kind="Base" />` and extends content into a 40 px custom title bar (`AppTitleBar`).
- Hosts a left-hand `NavigationView` (`Lists`, `Templates`, footer `F.A.Q.`, and built-in `Settings`), a global `StatusInfoBar`, and `ContentFrame`.
- **Theme-Aware Caption Buttons**: `ApplyTheme()` updates `AppWindow.TitleBar` foreground/hover/pressed colors when explicitly set to Light or Dark, and resets them to `null` (system default) for System theme.
- **Window Dimension Guard**: Uses `_windowReady`, `_applyingWindowConfig`, and `_userResized` flags (plus `OverlappedPresenterState.Restored` check) so programmatic startup sizing or maximized/minimized states never overwrite the user's saved `config.toml` window dimensions on launch or close.
- **Focus Mode**: Listens to `AppServices.FocusModeChanged` to hide/restore the navigation pane while remembering `_paneWasOpen`.

### `ListsWorkspacePage.xaml(.cs)`, `TemplatesPage.xaml(.cs)`, & `LibraryCardBuilder.cs`
- Both pages embed a shared `GridView` created by `LibraryCardBuilder.CreateGrid()`.
- `LibraryCardBuilder.Build(...)` constructs 336 px cards containing:
  - Row 0: Optional selection `CheckBox`, horizontally scrollable colored tier pill strip, category badge, and layout badge.
  - Row 1: Optional 76×76 custom icon, title, 2-line description (with full tooltip), item/tier metadata, and last-updated timestamp.
  - Row 2: Primary accent button (`Open` / `Use Template`) and overflow `MenuFlyout` (`Edit`, `Duplicate`, `Export .zip`, `Delete`, and `Delete list & stored items` for lists).
  - Subscribes to `card.PropertyChanged` for live icon and selection updates, cleanly unsubscribing on `border.Unloaded`.

### `TierListEditorControl.xaml(.cs)`
- Four-row layout:
  1. **`HeaderBar`**: 80×80 custom icon button with menu, inline editable Title / Description / Category `TextBox`es, Undo/Redo, Zoom (`-` / `%` / `+`), 8-layout `ComboBox`, Layout Options flyout trigger, Focus Mode button, `Save` menu (`Export as .zip...`, `Save as PNG...`, `Save as Template...`), and `More` (`⋯`) menu.
  2. **`TierBarHost`**: `+ Tier`/`+ Rank` and `Select Multiple Tiers` buttons, toggling with the multi-tier selection action bar.
  3. **`LayoutSurface`**: Main interactive canvas.
  4. **`UnrankedTray`**: Drop zone for unplacing items or dropping local/browser files, with `Reset All Items`, `Reset Sizes`, `+ Text Item`, and `+ Add Files`.
- Registers `KeyboardAccelerator` bindings for `Ctrl+Z`, `Ctrl+Y`, `Ctrl++`/`Ctrl+-`, `Ctrl+0`, and `Esc` (exits Focus Mode or multi-tier selection), ignoring shortcuts while a `TextBox` has focus (except `Esc`).

### `LayoutSurface.cs` (The Canvas & 8 Renderers)
`LayoutSurface` (`ContentControl`, 933 lines) is the visual heart of EzTierList:

- **Viewport & Transform:** Wraps `_exportContainer` inside a clipped `Canvas` + `Grid` (`_viewport`) with a `CompositeTransform`:
  - **Zoom:** `Ctrl + Wheel` zooms `[0.5..2.0]` anchored to the cursor position; toolbar buttons zoom anchored to viewport center.
  - **Pan:** Right-click drag on any empty area (`IsEmptySpace` walks up the visual tree to avoid hijacking buttons/inputs/context menus) translates `_transform` with a `SizeAll` cursor; `Wheel` scrolls vertically, `Shift + Wheel` scrolls horizontally.
- **8 Layout Renderers:**
  1. `RenderRows(pyramid: false)` — **Classic**: Full-width horizontal rows with colored left label badges (`tier.LabelWidth`), `EzWrapPanel` item wrapping, and tier edit flyout on badge click.
  2. `RenderRows(pyramid: true)` — **Pyramid**: Centered cards whose width tapers linearly from 44% (apex) to 100% (base) of viewport width, with centered line wrapping and top header bars.
  3. `RenderGrid` — **Grid**: Equal-width 2–4 column star grid of `BuildBucketCard` cells with optional top tier headers (`ShowGridTierLabels`) and dynamic `SizeChanged`-driven `TierAspectRatio` sizing.
  4. `RenderRanked` — **Ranked List**: Single-item horizontal rank cards (`82 px` badge + centered item tile, title, notes, and extension badge) with drag-to-swap semantics.
  5. `RenderAlignment` — **Alignment Chart**: Row × column matrix with outer header pills and `BuildBucketCard` cells (`allowReorder: false`).
  6. `RenderBracket` — **Bracket**: Horizontal round columns (`Round 1` / `Quarterfinals` / `Semifinals` / `Finals` / `Champion`) with paired match cards, per-slot advance (`→`) buttons, and a gold-bordered Champion slot.
  7. `RenderPlane(is2D: false)` — **Spectrum**: Horizontal axis with 5 ticks, alternating-height staggered tiles connected by vertical stems and accent dots, and custom left/right pole pills.
  8. `RenderPlane(is2D: true)` — **Quadrant Chart**: Centered crosshair axes, 4 translucent corner labels, 4 outer axis pills, and free 2D positioning.
- **Pointer-Captured Plane Drag & Cross-Surface Swap:** Items on `Spectrum` and `QuadrantChart` use manual pointer capture (`nativeDrag: false`) for smooth 60 fps positioning, live hit-testing against sibling tiles for swap preview (`Opacity = 0.65`), and `VisualTreeHelper.FindElementsInHostCoordinates` on release so dragging a plane item onto a tile in the bottom `UnrankedTray` swaps them cleanly.
- **Tight-Crop PNG Export (`SaveAsPngAsync`):**
  1. Temporarily removes `_viewport.Clip` and resets zoom/pan to `1.0 / (0, 0)`.
  2. For `Classic`, walks every `EzWrapPanel` child via `TransformToVisual(_exportContainer)` to find the rightmost tile edge and tightens `_exportContainer.Width` to eliminate trailing dead space. For `RankedList`, measures the widest item row and tightens card widths uniformly (`260–760 px`).
  3. Renders `_exportContainer` with `RenderTargetBitmap` (downscaling proportionally if any side exceeds `4096 px`) and encodes BGRA8 pixels to PNG via `BitmapEncoder`.
  4. Restores exact previous zoom, pan, clip, and widths in `finally`.

### `UiHelpers.cs`
- **`EzWrapPanel`**: Custom WinUI `Panel` implementing left-aligned or horizontally centered (`CenterLines`) wrapping flow with vertical centering within each line.
- **Drag-and-Drop Pipeline (`AttachDrop`, `HandleDragOver`, `ExtractBrowserDropAsync`)**: Supports internal `EzTierItemId` moves (with optional `EzDragBracketSlot`), Explorer `StorageItems`, and browser drops (`Html`, `WebLink`, `Text`, and `Bitmap` streams converted to PNG via `BitmapDecoder`/`BitmapEncoder` when raw DIB/unrecognized).
- **Item Swap (`AttachItemSwapDrop`)**: Allows dropping any dragged item directly onto any other item tile to invoke `SwapItemsAsync`.
- **Corner Resize Grip (`AttachResizeGrip`)**: Adds a hover-revealed 16×16 bottom-right handle to tiles; temporarily disables native drag while resizing, maintains aspect ratio live as the pointer drags, and commits `SetItemCustomSizeAsync(48..320)` on release.
- **`BuildTile`**: Renders three visual modes cleanly:
  - *Image / Cover / File*: sized thumbnail (`UniformToFill`), optional dark extension badge (top-right), optional 1-line label below, resize grip, double-click to open file, and context menu.
  - *Text-Only with Notes*: tinted accent box displaying `Notes` inside the tile in place of an image.
  - *Text-Only without Notes*: compact auto-width rounded pill showing only `Label`.
- **`BuildLayoutOptionsEditor`**: Shared options UI used both live in the editor toolbar flyout (with a 160 ms debounced thumbnail size slider) and offline in the Template Editor dialog (`liveApply: false`).

### `Dialogs.cs`, `SettingsPage.xaml(.cs)`, & `FaqPage.xaml(.cs)`
- **`Dialogs.cs`** builds all 5 modal `ContentDialog`s (`ShowNewListAsync`, `ShowSaveAsTemplateAsync`, `ShowAddTextItemAsync`, `ShowEditItemAsync`, `ShowTemplateEditorAsync`) with full theme propagation.
- **`SettingsPage`** binds to `SettingsViewModel` and adds a confirmation `ContentDialog` before downloading and restarting for a GitHub update (`App.MainWindow?.Close(); Application.Current.Exit();`).
- **`FaqPage`** renders a searchable **Controls & Shortcuts** card and categorized `Expander` accordions with **Expand All** / **Collapse All** controls.

---

Next: **[Data Formats & Storage](Data-Formats-and-Storage)**
