# Core Library (`EzTierList.Core`)

`src/EzTierList.Core/` is a pure **.NET 10** class library containing:

- domain models
- layout logic
- configuration handling
- local persistence
- archive bundling
- web image parsing
- external web template parsing, ad blocking, and parallel importing
- self-update mechanics
- Windows shell shortcut integration

Its only external NuGet dependency is `Tomlyn` (`2.11.6`).

---

## Namespace Map

| Namespace | Files | Responsibilities |
| :--- | :--- | :--- |
| `EzTierList.Core.Models` | `Models.cs`, `TierListDocument.cs`, `TierTemplate.cs` | Domain entities, enums, layout math, document mutations, layout switching, library filtering/sorting |
| `EzTierList.Core.Config` | `TomlConfig.cs` | `AppConfig` schema (6 sections + enum helpers), normalization, TOML serialization/deserialization, non-destructive fallback |
| `EzTierList.Core.Storage` | `AssetStore.cs`, `Repositories.cs`, `BundleArchiveService.cs`, `StorageHelpers.cs`, `WebImageHelper.cs`, `GitHubReleaseUpdater.cs`, `StartMenuShortcutService.cs` | Atomic JSON/text I/O, HTTP/2 helper, SHA-256 asset store, list/template repos, `.zip` bundles, browser image fetch, GitHub updater, Start Menu `.lnk` |
| `EzTierList.Core.WebImport` | `WebImportCore.cs`, `WebImportService.cs` | External source URL/slug validation, live page extraction parser, allowlist ad blocker, HTTP/2 image downloader with byte cache, parallel importer |

---

## 1. Domain Models (`Models/`)

### `Models/Models.cs`

Defines the foundational types and static helpers shared across the codebase:

- **Enums:**
  - `TileSize`: `Compact`, `Medium`, `Large`
  - `AssetKind`: `Image`, `File`
  - `TierListLayout`: `Classic = 0`, `Pyramid`, `Grid`, `RankedList`, `AlignmentChart`, `Bracket`, `Spectrum`, `QuadrantChart`
  - `AspectRatioPreset`: `Auto`, `Square` (1:1), `Portrait` (3:4), `Poster` (2:3), `Landscape` (4:3), `Wide` (16:9) — shared by both item and tier aspect ratios
  - `TitleFontStyle`: `Normal`, `Bold`, `Italic`
  - `ListSortOrder`: `RecentlyUpdated`, `NameAscending`, `NameDescending`, `MostItems`, `Layout`
  - `TemplateSortOrder`: `RecentlyUpdated`, `NameAscending`, `NameDescending`, `Layout`, `MostStarterItems`

- **`AssetClassifier`:**
  - `ClassifyExtension(string? ext)` classifies `.png`, `.jpg`, `.jpeg`, `.webp`, `.bmp`, `.gif`, and `.ico` as `AssetKind.Image`, everything else as `AssetKind.File`.
  - `NormalizeExtension(string? ext)` lowercases, ensures a leading `.`, and strips path separators and invalid filename characters via `FileOps.StripInvalidFileChars`.

- **Data Entities:**
  - `AssetRecord`: SHA-256 `Id`, `OriginalFileName`, `Extension`, `Kind`, `SizeBytes`, `StoredFileName`, `AddedAtUtc`.
  - `TierItem`: `Id`, `Label`, `Notes?`, `AssetId?`, `CoverAssetId?`, `AccentColor?`, `CustomSize?`, plus `Clone(bool newId)` and `Normalize()`.
  - `TierRow`: `Id`, `Name`, `ColorHex`, `ItemIds` (`List<Guid>`), `Clone()`.
  - `TierDefinition`: lightweight `(Name, Color)` pair used by templates, summaries, and `config.toml` default tiers.
  - `ItemPosition`: normalized `(X, Y)` coordinates in `[0.0, 1.0]`.
  - `LayoutOptions`: holds all layout-specific settings:
    - Sizing & ratios: `GridColumns` (`2..4`), `BracketSize` (`4`/`8`/`16`), `ItemSize` (`56..260`), `ItemAspectRatio`, `TierAspectRatio`.
    - Axis & corner labels: `AlignmentColumns`, `AlignmentRows`, `SpectrumLeftLabel`, `SpectrumRightLabel`, `QuadrantTopLabel`, `QuadrantBottomLabel`, `QuadrantLeftLabel`, `QuadrantRightLabel`, `QuadrantCornerLabels` (4 strings).
    - Visibility & headers: `ShowTierLabels` (default `true`), `ShowGridTierLabels` (default `false`), `ShowAlignmentHeaders` (default `true`), `ShowBracketRoundHeaders` (default `true`), `BracketRoundHeaders` (up to 5 custom names with `GetDefaultBracketRoundHeaders` / `GetBracketRoundHeader` helpers), `ShowSpectrumLabels` (default `true`), `ShowQuadrantLabels` (default `true`).
    - Styled per-list title & subtitle: `ShowTitle` (default `false`), `TitleFontSize` (`12..72`, default `28`), `TitleFontFamily`, `TitleColorHex`, `TitleStyle` (`TitleFontStyle.Bold`), `SubtitleText`.

- **`LayoutMetadata`:**
  - Supplies display names (`GetDisplayName`), compact card badges (`GetShortBadge`), `BuiltInTitleFonts`, and `UsesTierRows(layout)` (`true` for `Classic`, `Pyramid`, `Grid`, `RankedList`).
  - **Height-Equalized Thumbnail Sizing:**
    - `ResolveRatio(preset, naturalRatio)` returns the preset aspect ratio, or for `Auto` clamps the image's natural width/height ratio into `[0.45, 2.4]` (defaulting to `1.0`).
    - `GetTileSizeForHeight(targetHeight, preset, naturalRatio, maxWidth)` keeps tile heights uniform across mixed aspect ratios (`w = round(h * r)`), scaling both dimensions down proportionally if `w > maxWidth` (with a 24 px height floor).

- **`LibraryQuery`:**
  - `FilterAndSortLists` and `FilterAndSortTemplates` implement case-insensitive category filtering, substring search across title/name, description, category, layout display name, layout badge, and tier names, and deterministic multi-key sorting.

---

### `Models/TierListDocument.cs`

`TierListDocument` is the core aggregate root. Every mutation updates `UpdatedAtUtc` via `Touch()` and enforces layout invariants.

#### Item Placement & Manipulation
- **`AddItem(item, targetTierId?, insertIndex?)`**: Registers the item in `Items`. In `RankedList`, placing into an occupied rank bumps the previous occupant back to `UnrankedItemIds`.
- **`MoveItem(itemId, targetTierId, insertIndex?)`**: Strips any plane position or bracket slots, then:
  - In `RankedList`, moving from one rank to an occupied rank **swaps** the two items; moving from unranked into an occupied rank bumps the existing occupant to unranked.
  - In other tier layouts, moves or reorders within the destination tier (or `UnrankedItemIds` if `targetTierId == null`), adjusting `insertIndex` when shifting forward within the same list.
- **`SwapItems(firstId, secondId, firstBracketSlot?, secondBracketSlot?)`**: Universal swap across all 8 layouts and the unranked tray:
  - *Spectrum / QuadrantChart*: swaps `ItemPositions` (or exchanges a placed position with an unranked slot).
  - *Bracket*: resolves each item's active slot (preferring explicit slot keys when an item appears in multiple rounds) and swaps slot↔slot, slot↔unranked, or unranked↔unranked without removing an advancing item from unranked if it still occupies another round.
  - *Row/Grid/Ranked/Alignment*: swaps exact `(List<Guid>, index)` slots anywhere across tiers and the unranked tray.
- **`RemoveItem(itemId)`** / **`UnplaceItem(itemId)`**: Removes from all placement structures; `RemoveItem` also deletes from `Items`, while `UnplaceItem` appends to `UnrankedItemIds` (and is a no-op returning `false` when already unranked).
- **`SetItemPosition(itemId, x, y)`**: Clamps `(x, y)` to `[0, 1]` and moves the item into `ItemPositions`.

#### Bracket Operations
Bracket slots use string keys `"r{round}_s{slot}"` (`MakeBracketSlotKey` / `TryParseBracketSlotKey`).
- `GetBracketRoundCount()` returns `2` (4 entrants), `3` (8 entrants), or `4` (16 entrants).
- `IsValidBracketSlot(round, slot)` checks `0 <= round <= rc` and `0 <= slot < 2^(rc - round)` (so round `rc` has 1 slot: the Champion `r{rc}_s0`).
- **`SetBracketSlot(slotKey, itemId)`**: Places an item into a slot. In round 0 (`r == 0`), if the item already occupies another round-0 slot, it swaps and clears stale downstream advances via `ClearDownstream`. Displaced occupants not present anywhere else in the bracket return to `UnrankedItemIds`.
- **`AdvanceBracketSlot(slotKey)`**: Advances `r{round}_s{slot}` to `r{round + 1}_s{slot / 2}`, calling `ClearDownstream` if a different previous winner occupied the next round.
- **`ClearBracketSlot(slotKey)`**: Removes the slot and all downstream appearances of that item.
- **`SetBracketSize(size)`**: Snaps to `4`/`8`/`16`, strips out-of-bounds slots, and calls `NormalizeIntegrity()`.

#### Tier & Alignment Operations
- **`EnsureAlignmentDimensions()`**: Resizes `Tiers` to `AlignmentRows.Count * AlignmentColumns.Count`. Auto-names newly added cells (`"{Col} {Row}"`, or `"True {Row}"` when row and column match, e.g. `"True Neutral"`) and cycles through a 9-color palette. Excess cells return their items to unranked before removal.
- **`EnforceRankedListConstraint()`**: Keeps only `ItemIds[0]` per rank and returns extra items to unranked.
- **`DeleteTier(id)`**, **`DeleteTiers(ids)`**, **`ClearTier(id)`**, **`MoveTier(id, delta)`**, **`SetAllTiersColor(hex)`**, **`SetTiersColor(ids, hex)`**, **`ResetAllItemsToUnranked()`**: Non-destructive tier management (items are always preserved in `UnrankedItemIds`).

#### Non-Destructive Layout Switching (`SwitchLayout`)
Switching between any two layouts preserves all items and translates placements intelligently:
- **→ `Spectrum` / `QuadrantChart`** (`SeedPositions`): Groups existing items by tier order (or by highest bracket round reached), assigns each group a top-to-bottom score in `[0..1]`, and spreads items evenly across the horizontal/vertical canvas. Preserves existing coordinates when switching directly between `Spectrum` and `QuadrantChart`.
- **→ `Bracket`**: Clears tier assignments and positions; items remain in `UnrankedItemIds` ready to seed into slots.
- **→ Row/Grid/Ranked/Alignment**:
  - Creates default tiers if none exist (`CreateDefaultTiersForLayout`).
  - If coming from `Spectrum`/`QuadrantChart`, `MapPositionsToTiers` sorts items by `X` (or `(1 - Y) + X` for QuadrantChart) and distributes them evenly into tier buckets.
  - If coming from `Bracket`, `MapBracketToTiers` maps each entrant's highest round `hr` to tier index `clamp(rc - hr, 0, Tiers.Count - 1)` (Champion → top tier).
  - Applies `EnsureAlignmentDimensions()` or `EnforceRankedListConstraint()` as appropriate.
- Always finishes with `NormalizeIntegrity()`.

---

### `Models/TierTemplate.cs`

Represents reusable blueprints with optional starter item pools:
- **`Normalize()`**: Sanitizes null fields, clamps `StarterItems[*].CustomSize` (`48..320`), normalizes `LayoutOptions`.
- **`CreateTierList(title)`**: Instantiates a new `TierListDocument` copying layout, options, category, description, icon, and tier definitions, calls `EnsureAlignmentDimensions()` if needed, and clones every `StarterItem` with a **new `Guid`** into `UnrankedItemIds`.
- **`FromTierList(source, name, description, includeItems)`**: Static factory converting a live `TierListDocument` into a `TierTemplate`. When `includeItems` is `true`, gathers items in deterministic order (placed tiers → unranked → any remaining `Items` keys) and deep-clones them with fresh GUIDs.

---

## 2. Configuration (`Config/TomlConfig.cs`)

- **`AppConfig`** holds 6 configuration sections:
  - `GeneralConfig` (`[general]`): `DataDir`, `ConfirmDelete`, `OpenLastListOnStartup`, `CheckForUpdatesOnStartup`, `LastOpenedListId`, `DefaultListSort`, `DefaultTemplateSort`.
  - `AppearanceConfig` (`[appearance]`): `Theme`, `TileSize`, `ShowItemLabels`, `TierLabelWidth`.
  - `EditorConfig` (`[editor]`): `DefaultLayout`, `DefaultAspectRatio`, `ShowTierLabelsByDefault`, `ShowTitleByDefault`, `DefaultZoomPercent`, `UndoHistoryDepth`, `AutosaveDelayMs`.
  - `WindowConfig` (`[window]`): `Width`, `Height`, `SidebarExpanded`, `PoolDock`, `PoolWidth`, `PoolHeight`, `PoolX`, `PoolY`.
  - `WebConfig` (`[web]`): `AdblockEnabled`, `DefaultUseMutedPalette`, `SaveTemplateOnListImport`, `IncludeCoverIcon`, `MaxParallelDownloads`.
  - `List<TierDefinition>` (`[[default_tiers]]`): default Classic tier rows.
- **Enum conversion helpers** keep string values normalized and symmetric:
  - `GetTileSizeEnum` / `SetTileSizeEnum`
  - `GetDefaultLayoutEnum` / `SetDefaultLayoutEnum`
  - `GetDefaultAspectRatioEnum` / `SetDefaultAspectRatioEnum`
  - `GetDefaultListSortEnum` / `SetDefaultListSortEnum`
  - `GetDefaultTemplateSortEnum` / `SetDefaultTemplateSortEnum`
- **`Normalize()`** null-coalesces missing tables (preserving backward compatibility with older `config.toml` files), validates enum strings, and clamps all numeric ranges.
- **`TomlConfigService`**:
  - Defaults to `%LocalAppData%\ez-tierlist\config.toml` (accepts an override path for testing).
  - `Load()` auto-creates the default file if missing; catches parse errors and returns `ConfigLoadResult { IsFallback = true }` without touching the user's broken file.
  - `Save(config)` normalizes, prepends the documentation comment header, and writes atomically via `FileOps.WriteAtomicText`.
  - `ResolveDataDirectory(config)` expands environment variables in `general.data_dir` or falls back to `<configDir>\data`.

---

## 3. Storage & Integrations (`Storage/`)

### `Storage/StorageHelpers.cs`
Centralizes shared I/O and HTTP primitives:
- **`JsonDefaults`** (internal): Shared `JsonSerializerOptions` (camelCase + string enums + indented).
- **`FileOps`**:
  - `StripInvalidFileChars` and `SanitizeFileName` (stack-allocates small buffers via `SearchValues<char>`).
  - `ValidateArchivePath`: Rejects empty paths, leading `/`, `:`, `\0`, and `..` segments against Zip-Slip.
  - `WriteAtomicText` & `WriteAtomicJsonAsync<T>`: Serializes to a temp file, synchronizes per normalized path via `ConcurrentDictionary<string, SemaphoreSlim>` (`Gates`), and replaces the target with `File.Move(..., overwrite: true)` using 3 retries (`30/60/90 ms` backoff).
- **`HttpOps`** (internal):
  - `CreateClient`: Builds an `HttpClient` backed by `SocketsHttpHandler` (`AutomaticDecompression = All`, 5 min pooled connection lifetime, `MaxConnectionsPerServer = 12`, HTTP/2 `RequestVersionOrLower`).
  - `CopyBoundedAsync`: Pooled 80 KB streaming copy enforcing a strict byte cap.

### `Storage/AssetStore.cs`
- Manages `<dataDir>\assets\` and `index.json`, synchronized via a `SemaphoreSlim _gate`.
- **`RunBatchAsync` / `FlushIndexAsync`**: Defers `index.json` disk writes until the outermost batch finishes (flushing even if cancelled mid-batch), dramatically speeding up bulk imports.
- **`ImportFileAsync` / `ImportStreamAsync`**: Streams bytes in 80 KB chunks into a `.import-<guid>.tmp` file while hashing with `IncrementalHash(SHA256)`. If the hash already exists and the file is present on disk, returns the existing `AssetRecord` without duplicating storage.
- **`TryGetFile`**: Resolves an asset ID to both its `AssetRecord` and verified on-disk full path.
- **`DeleteAssetsAsync(ids)`**, **`CleanupOrphanedAssetsAsync(refs)`**, and **`CleanupOrphanedAssetsDetailedAsync(refs)`**:
  - `CleanupOrphanedAssetsDetailedAsync` returns `(RemovedCount, BytesReclaimed, FailedCount, RemovedIds)`.
  - Hardened deletion clears `FileAttributes.ReadOnly`, retries 3× (`30/60/90 ms`) on `IOException`/`UnauthorizedAccessException`, prunes stale `index.json` records whose files are missing, and removes orphaned `.tmp` files older than 5 minutes.

### `Storage/Repositories.cs`
- **`TierListRepository`**: CRUD for `<dataDir>\lists\<guid>.json`, backed by a timestamp-validated summary cache that automatically refreshes when files are modified externally. Silently skips corrupted JSON files so one damaged file never breaks the whole library.
- **`TemplateRepository`**: CRUD for `<dataDir>\templates\<guid>.json` plus **11 built-in seed templates** (`10000000-0000-0000-0000-000000000001..11`) tracked in `.seeded-ids.json` so deleted seeds stay deleted until `RestoreSeedTemplatesAsync()` is called.

### `Storage/BundleArchiveService.cs`
- Handles `ExportTierListAsync`, `ExportTemplateAsync`, `ExportBatchAsync`, and `ImportBundleAsync`.
- Uses `CompressionLevel.NoCompression` for already-compressed image extensions (PNG, JPEG, WebP, GIF, etc.) to save CPU while deflating JSON/manifest and compressible attachments.
- Imports validate archive paths via `FileOps.ValidateArchivePath`, verify `SchemaVersion == 1`, re-hash embedded assets through `AssetStore`, remap asset IDs, assign fresh GUIDs, and return non-fatal `Warnings`.

### `Storage/WebImageHelper.cs`
Powers dragging images directly from web browsers (Chrome, Edge, Firefox) into EzTierList:
- Uses C# source-generated `[GeneratedRegex]` patterns (`SourceUrlRegex`, `ImgSrcRegex`, `ImgSrcSetRegex`, `DataUriRegex`, `QueryFormatRegex`).
- Extracts and prioritizes `<img src>` / `<img srcset>` ahead of `<a href>` / `webLink`, decodes `data:image/*;base64,...` URIs up to 25 MB, sniffs magic bytes (rejecting HTML/SVG payloads), and retries hotlink-protected URLs with the page's `Referer`.

### `Storage/GitHubReleaseUpdater.cs`
Implements zero-dependency in-app self-updates from GitHub Releases (`LowComDenom/ez-tierlist`):
- Parses SemVer tags (stripping `v`, `+metadata`, and handling `-prerelease` ordering), selects `-win-x64.zip` (or `.exe`) + companion `.sha256` checksum, verifies the digest, checks install-folder write permissions, extracts with Zip-Slip protection, stages `.new` / payload directory, and launches a self-deleting `.cmd` apply script.

### `Storage/StartMenuShortcutService.cs`
- Uses Win32 COM interop (`ShellLinkCoClass`, `IShellLinkW`, `IPersistFile`) to create, inspect (`TryReadTargetPath`), and remove `%AppData%\Microsoft\Windows\Start Menu\Programs\ez-tierlist.lnk`, explicitly releasing COM wrappers via `Marshal.FinalReleaseComObject`.

---

## 4. External Web Import (`WebImport/`)

### `WebImport/WebImportCore.cs`
- **Source Registry (`WebSources`):** Defines supported external sources (`WebSourceKind`, `WebSourceDescriptor`: domain, description, home URL, browse URL, search URL template).
- **Records:**
  - `WebItemSeed`, `WebTierPlacement`, `WebPlanePlacement` for optional item labels, text-only items, and filled-list placement preservation.
  - `WebTemplateDetails`: extracted metadata, `Source`, `SuggestedLayout`, `SuggestedLayoutOptions`, `Items`, `TierPlacements`, `PlanePlacements`, `CatalogNote`, and deduplicated image URLs (`HasPlacements`, `GetEffectiveItems()`).
  - `WebImportOptions`: overrides plus `UseMutedPalette`, `IncludeCoverIcon`, `MaxParallelDownloads` (default `10`), `IncludeItemLabels`, and `PreservePlacements`.
  - `WebImportProgress` & `WebImportResult` (including optional `ImportedDocument` when preserving placements).
- **`WebImportPalettes`**: Default source palette (`SourceDefault`) and `EzMuted` muted tier colors.
- **`WebTemplateParser`**:
  - `TryDetectSource`, `IsAllowedSourceUri`, `IsAllowedImageDownloadUri` (strict host lock for Tier-style sources; public DNS / SSRF-guarded validation for multi-CDN catalog sources), `ResolveUrl`, and `IsImportableUrl`.
  - `TryResolveAddressInput(input, activeSource, out url)`: Routes blank (home), keyword search, relative paths, bare domains, and cross-source full URLs.
  - `TryParseCssColorToHex`, `ParseTemplatesV2Json`, `ParseExtractedPageJson`, `BuildExtractScript`: DOM/API extraction helpers for script-extracted pages.
  - API JSON mappers for structured template and filled user-list payloads (mapping Classic, Pyramid excluding unplaced buckets, Grid, Ranked List, Alignment Chart row/column headers, and Quadrant Chart axes + coordinate conversion).
- **`WebAdBlocker`**:
  - `IsAllowedNavigation`: Restricts WebView2 top-level navigation to allowed source/challenge hosts, `about:blank`, `data:`, and `blob:`.
  - `ShouldBlockResource(rawUrl, pageUrl, isImageResource)`: Source-aware filter combining first-party tracker/ad-boot blocking, known ad/analytics domain blocks, and allowlisted catalog image loading.
  - `CosmeticCss` & `BuildCosmeticInitScript(enabled)`: Injects/toggles a `<style id="ez-adblock">` sheet hiding ad containers and promo rails via `window.__ezSetAdBlock(on)`.

### `WebImport/WebImportService.cs`
- **`WebImportClient`**: Uses `HttpOps.CreateClient` (HTTP/2) for SSRF-checked image downloads (25 MB cap, magic-byte validation, 1 retry on HTTP `429`/5xx, bounded 64-entry / ≤ 2 MB FIFO byte cache, conditional `Referer`) and structured API fetching (paginating custom lists with a 500-item cap and capping large search catalogs at 60 popular items with `CatalogNote`).
- **`WebTemplateImporter`**: `ImportTemplateAsync` deduplicates unique image URLs before running `Parallel.ForEachAsync` (`MaxDegreeOfParallelism = Math.Clamp(options.MaxParallelDownloads, 1, 16)`) inside `AssetStore.RunBatchAsync`, preserves text-only items and per-item labels, copies `SuggestedLayoutOptions`, and builds `ImportedDocument` with exact tier/plane placements when `PreservePlacements` is enabled.

---

Next: **[Desktop App (`EzTierList.App`)](Desktop-App-Source-Code)**
