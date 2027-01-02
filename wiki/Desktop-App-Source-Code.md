# Desktop App (`EzTierList.App`)

`src/EzTierList.App/` is an unpackaged **WinUI 3** desktop application targeting `net10.0-windows10.0.26100.0` (`win-x64`) built with `Microsoft.WindowsAppSDK` (`2.7.2`) and `CommunityToolkit.Mvvm` (`8.4.2`).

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
  5. If `config.toml` has `general.check_for_updates_on_startup = true`, starts a silent non-blocking GitHub release check and notifies via `StatusInfoBar` if a newer version is available.

### `Styles/MinimalStyles.xaml`
Defines reusable WinUI 3 `ThemeResource`-backed styles so both Light and Dark themes update automatically:
- Card & container borders: `EzCardBorderStyle`, `EzSelectedCardBorderStyle` (2 px accent border), `EzSecondaryCardBorderStyle`, `EzTileBorderStyle`, `EzSubtlePillBorderStyle`, `EzSmallBadgeBorderStyle`, `EzBracketChampionBorderStyle` (`#E5C07B` gold border), `EzExportSurfaceBorderStyle`.
- Unranked pool borders: `EzFloatingPoolBorderStyle` (elevated floating panel border) and `EzDockPreviewBorderStyle` (translucent accent snap-dock indicator).
- Chart shapes: `EzAxisTickRectStyle`, `EzAxisStemRectStyle`, `EzAccentDotEllipseStyle`.
- Seamless inline metadata inputs: `EzInlineTitleBoxStyle`, `EzInlineDescriptionBoxStyle`, `EzInlineCategoryBoxStyle`.

---

## 2. Services Layer (`Services/Services.cs`)

| Class | Responsibility |
| :--- | :--- |
| **`ColorHelperEx`** | Holds the 10-color `MinimalPalette`, caches `SolidColorBrush` instances (`BrushCache`), parses 6- or 8-digit hex strings (`ParseHex`), formats `#RRGGBB` (`ToHex`), and computes WCAG 2.1 relative luminance (`GetContrastBrush`) to pick crisp dark (`#18181B`) vs white text over any tier color. |
| **`ShellLauncherService`** | Wraps `Process.Start` (`UseShellExecute = true`) for opening attached files (`OpenFile`), opening folders in Explorer (`OpenFolder`), and highlighting specific files (`RevealInExplorer` via `explorer.exe /select,"..."`). |
| **`FilePickerService`** | Wraps WinRT `FileOpenPicker`, `FileSavePicker`, and `FolderPicker`, binding each picker to the `MainWindow` HWND via `WindowNative.GetWindowHandle` + `InitializeWithWindow.Initialize` (mandatory for unpackaged WinUI 3 apps). Sanitizes suggested save filenames. |
| **`BitmapDecodeHelper`** | Shared UI-thread `BitmapImage` decoder (`DecodeAsync(bytes, decodeWidth)`) used by both local and remote image caches so files on disk are never locked. |
| **`AssetVisualService`** | In-memory cache of decoded `ImageSource` thumbnails and their natural aspect ratios (`_cache`, `_ratios`), throttled by `SemaphoreSlim(8)` with a generation counter to discard stale loads after `data_dir` switches. Decodes images at `DecodePixelWidth = 256` and falls back to `StorageFile.GetThumbnailAsync(SingleItem, 192)` for non-image files. Supports `Evict(ids)`. |
| **`RemoteImageCache`** | Bounded in-memory cache (default 200 entries, FIFO eviction) for external template preview thumbnails, throttled by `SemaphoreSlim(6)` and backed by `WebImportClient.DownloadImageAsync(..., cacheBytes: true)`. |
| **`AppServices`** | Central service hub and event bus (`ConfigChanged`, `ConfigReloaded`, `NotificationRequested`, `FocusModeChanged`). Owns `AppVersion` (read from `[AssemblyInformationalVersion]`), `WebImport`, `RemoteImages`, `ResetConfigToDefaults()` (preserving `general.data_dir`), `GetReferencedAssetBreakdownAsync()` (`ListRefs`, `TemplateRefs`, `AllRefs`), and `ApplyTheme(...)` popup theming helpers for `ContentDialog`, `Flyout`, and `MenuFlyout`. |

---

## 3. ViewModels (`ViewModels/`)

The refactored ViewModels use plain C# events (`StateChanged`, `LayoutSurfaceInvalidated`, `ZoomChanged`, `ViewResetRequested`, `DocumentSaved`) instead of heavyweight observable boilerplate.

### `ViewModels/EditorViewModel.cs`

- **`UndoRedoStack<T>(maxDepth = 50)`**: Generic snapshot stack backed by `LinkedList<T>` (O(1) oldest-entry eviction) and `Stack<T>`, supporting live `SetMaxDepth(depth)` (`10..200`).
- **`TierItemViewModel`**: Wraps a `TierItem` + `AssetRecord?`. Computes `ExtensionBadge` (e.g., `"PDF"`), `TooltipText`, `HasAttachedFile`, and asynchronously loads either `CoverAssetId` (preferred) or `AssetId` via `AssetVisualService`, recording `NaturalAspectRatio`.
- **`TierListEditorViewModel`**: Owns the active `TierListDocument` and coordinates all editor operations:
  - **`MutateAsync(change, reloadIcon)`**: Clones a pre-change snapshot, executes `change(Document)`, pushes to `_history`, rebuilds `ItemViewModels` (loading thumbnails asynchronously), fires `StateChanged` + `LayoutSurfaceInvalidated`, and triggers `ScheduleSave()`.
  - **Configurable Autosave & Flush**: `ScheduleSave()` debounces writes using `config.editor.autosave_delay_ms` (`100–2000 ms`, default `250 ms`), raising `DocumentSaved(summary)` on completion. Also exposes `SaveNowAsync()`, `FlushPendingSaveAsync()`, and `FlushPendingSaveSync()` (used on `MainWindow.Closed`).
  - **Zoom & Multi-Tier Selection**: Initializes and resets zoom to `DefaultZoomLevel` (`config.editor.default_zoom_percent / 100.0`), clamps zoom to `[0.5, 2.0]`, and tracks `_selectedTierIds` for batch `DeleteSelectedTiersAsync()` and `SetSelectedTiersColorAsync(hex)`.
  - **File & Browser Drop Ingestion**: `AddFilesAsync` imports local paths inside `AssetStore.RunBatchAsync` with empty default labels (`Label = ""`); `AddBrowserDropAsync` tries `WebImageHelper.ExtractImageCandidates` + `DownloadImageAsync` first and falls back to raw `BitmapBytes`.
  - **Layout Options & Size Reset**: Updating `LayoutOptions.ItemSize` clears individual `TierItem.CustomSize` overrides; `ResetAllThumbnailSizesAsync()` resets all manually resized thumbnails across the document.

### `ViewModels/LibraryViewModels.cs`

- **`LibraryCardData`**: Immutable record used by both **All Lists** and **Templates** grids (`FromList` / `FromTemplate`).
- **`ListsWorkspaceViewModel`**:
  - Manages `Lists`, `SelectedSummary`, `IsGridView`, and the active `TierListEditorViewModel`.
  - Restores `config.toml`'s `last_opened_list_id` on startup when `open_last_list_on_startup` is enabled.
  - `CreateBlankListAsync` seeds `LayoutOptions` from `config.editor` (`default_aspect_ratio`, `show_tier_labels_by_default`, `show_title_by_default`) and Classic tiers from `config.default_tiers`.
  - `DeleteByIdWithAssetsAsync(id)` deletes a tier list, computes remaining referenced assets across all lists and templates, removes only unshared assets from `AssetStore`, evicts them from `AssetVisualService`, and notifies with MB reclaimed and shared-file count.
  - Handles single and batch duplicate, delete, `.zip` export, and `.zip` import.
- **`BundleImportHelper`**: Shared helper routing imported `.zip` bundles (`TierList`, `Template`, `Batch`) into the repositories.

---

## 4. Views & Custom Controls (`Views/`)

### `MainWindow.xaml(.cs)`
- Uses `<MicaBackdrop Kind="Base" />`, extends content into a 40 px custom title bar (`AppTitleBar`), and hosts a `NavigationView` with primary items **Lists**, **Templates**, and **Web**, footer **F.A.Q.**, and built-in **Settings**, plus a global `StatusInfoBar` and `ContentPresenter` (`ContentHost`).
- **Cached Web Browser:** Caches `_webBrowserPage` across tab switches so WebView2 navigation state stays alive; disposes it cleanly on `MainWindow.Closed`.
- **Explicit Window Sizing:** Applies `window.width`/`window.height` on startup and on **Reload config.toml** / **Apply Size Now**. Interactive window resizing does **not** write to `config.toml`. Exposes `CurrentWindowSize` and `ApplyConfiguredWindowSize()` for Settings.
- **Live Sidebar & Theme Sync:** Reacts to `ConfigChanged` to update theme/titlebar caption button colors and sync `NavView.IsPaneOpen` without triggering redundant saves.
- **Focus Mode:** Listens to `AppServices.FocusModeChanged` to hide/restore the navigation pane while remembering `_paneWasOpen`.

### `LibraryBrowserControl.cs`, `ListsWorkspacePage.cs`, & `TemplatesPage.cs`
- Both **All Lists** and **Templates** share the generic `LibraryBrowserControl.Create<T>(getSource, config)` card browser:
  - Search input, dynamic category filter dropdown, sort selector initialized from `config.general.default_list_sort` / `default_template_sort` (`InitialSortIndex`), and **Select** mode for batch duplicate, `.zip` export, and delete.
  - Each 336 px card shows a scrollable colored tier strip, category & layout badges, optional 76×76 icon, title, 2-line description, metadata, primary accent button (`Open` / `Use Template`), and overflow menu including **Delete list & stored items** / **Delete template & stored items**.

### `TierListEditorControl.cs`
- **Header & Toolbar:** 80×80 custom icon button, inline editable Title / Description / Category fields, and compact toolbar (`Undo`/`Redo`, `Zoom` `-`/`%`/`+`, **Focus Mode**, **Tiers** menu, **Items** menu, **Layout Options** sliders, **Save** menu for `.zip`/PNG/template, and **More** `⋯` menu).
- **Multi-Tier Selection Bar:** Toggled from **Tiers → Select Multiple Tiers**, offering **Select All**, **Clear**, **Change Color...**, **Delete Selected**, and **Done**.
- **Movable & Resizable Unranked Pool:** Drag the pool header to float it anywhere or snap-dock it to the bottom, top, left, or right edge (with translucent dock preview), drag its splitter/edges/corner to resize, or double-click the header to reset to bottom. Persists `pool_dock`, `pool_width`, `pool_height`, `pool_x`, and `pool_y` to `config.toml`, and live-syncs if edited in Settings. Uses a `HashCode` skip check in `RenderUnranked()` to avoid redundant visual rebuilds.
- **Keyboard Accelerators:** `Ctrl+Z`, `Ctrl+Y`, `Ctrl++`/`Ctrl+-`, `Ctrl+0`, and `Esc` (ignores shortcuts while a `TextBox` has focus except `Esc`).

### `LayoutSurface.cs` (462 lines)
The visual heart of EzTierList:
- **Viewport & Transform:** Clipped `Canvas` + `CompositeTransform` supporting cursor-anchored `Ctrl+Wheel` zoom (`0.5–2.0`), right-click drag panning on empty space, `Wheel`/`Shift+Wheel` scrolling, and `DefaultZoomLevel` reset.
- **8 Layout Renderers:**
  1. **Classic** — Full-width horizontal rows with colored left label badges and `EzWrapPanel` wrapping.
  2. **Pyramid** — Centered rows tapering from apex (44%) to base (100%).
  3. **Grid** — Equal-width 2–4 column cells with optional `ShowGridTierLabels` and `TierAspectRatio`.
  4. **Ranked List** — Single-item rank cards with drag-to-swap semantics.
  5. **Alignment Chart** — Row × column matrix with toggleable outer axis headers (`ShowAlignmentHeaders`).
  6. **Bracket** — 4/8/16-entrant single-elimination rounds with advance (`→`) buttons, toggleable/editable round headers (`ShowBracketRoundHeaders`, `BracketRoundHeaders`), and gold-bordered Champion slot.
  7. **Spectrum** — 1D horizontal axis with ticks, staggered tiles, stems, and toggleable pole labels (`ShowSpectrumLabels`).
  8. **Quadrant Chart** — 2D crosshair plane with toggleable axis and corner labels (`ShowQuadrantLabels`).
- **Per-List Styled Title Header:** Renders optional title & subtitle (`ShowTitle`, font size `12–72`, family, color, Normal/Bold/Italic) in both the editor and exported PNGs.
- **Pointer-Captured Plane Drag & Cross-Surface Swap:** Smooth 60 fps dragging on `Spectrum` and `QuadrantChart` with live swap previews and cross-surface drops into the Unranked Pool.
- **Auto-Cropped PNG Export (`SaveAsPngAsync`):** Temporarily resets transform to `1.0 / (0, 0)`, removes clipping, tightly crops `Classic` width and `RankedList` card widths, renders via `RenderTargetBitmap` (downscaling if > `4096 px`), encodes PNG, and restores previous view state in `finally`.

### `WebBrowserPage.cs` & `WebImportDialog.cs`
- **`WebBrowserPage`:** Opens on a native **Start Page** listing supported external sources from `WebSources.All` and lazily initializes WinUI 3 `WebView2` (`%LocalAppData%\ez-tierlist\webview2\`) on first navigation:
  - Navigation toolbar with Back/Forward/Reload/Home (Start Page), source switcher `ComboBox`, **Browse**, address/search bar, toggleable **Ad Blocker** shield button showing per-page blocked count, context-aware **Import This Template** / **Import This List** button, and open-in-external-browser button.
  - Tracks SPA route changes via both `SourceChanged` and `HistoryChanged`.
  - Initializes `_adBlockOn` from `config.web.adblock_enabled`; toggling persists back to `config.toml`, removes the previous cosmetic script via `CoreWebView2.RemoveScriptToExecuteOnDocumentCreated`, re-registers the updated init script, updates `window.__ezSetAdBlock`, and reloads.
  - Passes current page URL and image resource context into `WebAdBlocker.ShouldBlockResource`.
  - Routes imports to either the structured API fetcher or live WebView2 `postMessage` extraction depending on the detected source.
- **`WebImportDialog`:** Preview dialog supporting blank templates, structure-only templates, and filled lists (`"Filled list"` badge), displaying `CatalogNote` when a large search catalog is capped, cover thumbnail, category/layout badges, tier strip, up to 16 starter image previews, editable metadata/layout/aspect ratio, checkboxes for muted tier colors, **Include item names as labels**, **Preserve item placements when starting a list**, auto-save template, and cover icon, plus a cancellable parallel import progress bar.

### `SettingsPage.cs`
Full two-way parity with `config.toml`, organized across 8 cards:
1. **Appearance** — Theme, Tile size, Show item labels, Tier label width (px).
2. **Editor & Defaults** — Default layout, Default thumbnail aspect ratio, Show tier labels on new lists, Show title & subtitle on new lists, Default canvas zoom (%), Undo history depth, Autosave delay (ms).
3. **Default Tiers** — Full inline `[[default_tiers]]` editor (swatch/ColorPicker flyout, debounced rename, Move Up/Down, Delete, **+ Add Tier**, **Reset Defaults**).
4. **Window & Unranked Pool** — Startup width/height with **Use Current Size** and **Apply Size Now**, Sidebar expanded toggle, Pool dock (`Bottom`/`Top`/`Left`/`Right`/`Float`), Pool width/height, Floating pool X/Y (`-1` = auto), and **Reset Pool Layout**.
5. **Web** — Built-in ad blocker, Use muted tier colors by default, Save to My Templates when starting list, Use cover image as list icon, Max parallel image downloads (`1–16`).
6. **Behavior & Library** — Confirm before deleting, Open last tier list on startup, Check for updates on startup, Default lists sort, Default templates sort.
7. **Configuration and Storage** — `config.toml` path + **Open config.toml**, **Reload config.toml**, **Reset All Settings** (confirmation dialog; preserves custom `data_dir`); Data folder path + `(X in lists · Y in templates · Z unused)` breakdown + **Change Folder...**, **Reset Default**, **Open Folder**, **Clean Unused Assets**.
8. **About** — Version badge (`AppServices.AppVersion`), Start Menu shortcut toggle, and GitHub update check/apply flow.

Subscribes to external `ConfigChanged` events (skipping self-triggered saves via `_saving`) so changes from the sidebar toggle or Web ad-blocker shield stay synchronized.

### `UiHelpers.cs`, `Dialogs.cs`, & `FaqPage.cs`
- **`UiHelpers.cs`** provides `EzWrapPanel`, `Debouncer`, the `Ui.*` fluent control builder DSL (`Stack`, `HStack`, `Grid`, `Border`, `Box`, `Text`, `Icon`, `Btn`, `IconBtn`, `Toggle`, `Combo`, `Menu`, `ColorPicker`, `Swatches`), drag/drop + browser image drop pipelines, `AttachItemSwapDrop`, `AttachResizeGrip`, `BuildTile`, and the shared `BuildLayoutOptionsEditor`.
- **`Dialogs.cs`** builds all modal `ContentDialog`s guarded by `RunExclusiveAsync`: `ShowNewListAsync` (pre-selecting `config.editor.default_layout`), `ShowSaveAsTemplateAsync`, `ShowAddTextItemAsync`, `ShowEditItemAsync`, `ShowTemplateEditorAsync` (using `config.editor` defaults for new templates), and `ShowTierColorPickerAsync`.
- **`FaqPage.cs`** renders a searchable **Controls & Shortcuts** card and categorized `Expander` accordions covering all layouts, external web importing, canvas controls, Settings, and storage.

---

Next: **[Data Formats & Storage](Data-Formats-and-Storage)**
