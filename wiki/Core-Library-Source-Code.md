# Core Library (`EzTierList.Core`)

`src/EzTierList.Core/` is a pure **.NET 10** class library containing:

- domain models
- layout logic
- configuration handling
- local persistence
- archive bundling
- web image parsing
- self-update mechanics
- Windows shell shortcut integration

Its only external NuGet dependency is `Tomlyn` (`2.11.6`).

---

## Namespace Map

| Namespace | Files | Responsibilities |
| :--- | :--- | :--- |
| `EzTierList.Core.Models` | `Models.cs`, `TierListDocument.cs`, `TierTemplate.cs` | Domain entities, enums, layout math, document mutations, layout switching, library filtering/sorting |
| `EzTierList.Core.Config` | `TomlConfig.cs` | `AppConfig` schema, normalization, TOML serialization/deserialization, non-destructive fallback |
| `EzTierList.Core.Storage` | `AssetStore.cs`, `Repositories.cs`, `BundleArchiveService.cs`, `WebImageHelper.cs`, `GitHubReleaseUpdater.cs`, `StartMenuShortcutService.cs` | Atomic JSON I/O, SHA-256 asset store, list/template repos, `.zip` bundles, browser image fetch, GitHub updater, Start Menu `.lnk` |

---

## 1. Domain Models (`Models/`)

### `Models/Models.cs`

Defines the foundational types and static helpers shared across the codebase:

- **Enums:**
  - `TileSize`: `Compact`, `Medium`, `Large`
  - `AssetKind`: `Image`, `File`
  - `TierListLayout`: `Classic = 0`, `Pyramid`, `Grid`, `RankedList`, `AlignmentChart`, `Bracket`, `Spectrum`, `QuadrantChart`
  - `AspectRatioPreset` & `TierAspectRatioPreset`: `Auto`, `Square` (1:1), `Portrait` (3:4), `Poster` (2:3), `Landscape` (4:3), `Wide` (16:9)
  - `ListSortOrder`: `RecentlyUpdated`, `NameAscending`, `NameDescending`, `MostItems`, `Layout`
  - `TemplateSortOrder`: `RecentlyUpdated`, `NameAscending`, `NameDescending`, `Layout`, `MostStarterItems`

- **`AssetClassifier`:**
  - `ClassifyExtension(string? ext)` classifies `.png`, `.jpg`, `.jpeg`, `.webp`, `.bmp`, `.gif`, and `.ico` as `AssetKind.Image`, everything else as `AssetKind.File`.
  - `NormalizeExtension(string? ext)` lowercases, ensures a leading `.`, and strips path separators and invalid filename characters.

- **Data Entities:**
  - `AssetRecord`: SHA-256 `Id`, `OriginalFileName`, `Extension`, `Kind`, `SizeBytes`, `StoredFileName`, `AddedAtUtc`.
  - `TierItem`: `Id`, `Label`, `Notes?`, `AssetId?`, `CoverAssetId?`, `AccentColor?`, `CustomSize?`, plus `Clone(bool newId)`.
  - `TierRow`: `Id`, `Name`, `ColorHex`, `ItemIds` (`List<Guid>`), `Clone()`.
  - `TierDefinition`: lightweight `(Name, Color)` pair used by templates, summaries, and `config.toml` default tiers.
  - `ItemPosition`: normalized `(X, Y)` coordinates in `[0.0, 1.0]`.
  - `LayoutOptions`: holds all layout-specific settings (`GridColumns`, `AlignmentColumns`, `AlignmentRows`, `BracketSize`, `Spectrum*Label`, `Quadrant*Label`, `QuadrantCornerLabels`, `ItemAspectRatio`, `TierAspectRatio`, `ItemSize`, `ShowGridTierLabels`). `Normalize()` clamps `GridColumns` (`2..4`), snaps `BracketSize` to `4`/`8`/`16`, clamps `ItemSize` (`56..260`), guarantees 2–5 alignment headers per axis, and pads/truncates `QuadrantCornerLabels` to exactly 4 strings.

- **`LayoutMetadata`:**
  - Supplies display names (`GetDisplayName`), compact card badges (`GetShortBadge`), descriptions (`GetDescription`), and `UsesTierRows(layout)` (`true` for `Classic`, `Pyramid`, `Grid`, `RankedList`).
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
- **`RemoveItem(itemId)`** / **`UnplaceItem(itemId)`**: Removes from all placement structures; `RemoveItem` also deletes from `Items`, while `UnplaceItem` appends to `UnrankedItemIds`.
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
- **`EnsureAlignmentDimensions()`**: Resizes `Tiers` to `AlignmentRows.Count * AlignmentColumns.Count`. Auto-names newly added cells (`"{Col} {Row}"`, or `"True {Row}"` when row and column match, e.g. `"True Neutral"`) and cycles through a 9-color `AlignPalette`. Excess cells return their items to unranked before removal.
- **`EnforceRankedListConstraint()`**: Keeps only `ItemIds[0]` per rank and returns extra items to unranked.
- **`DeleteTier(id)`**, **`DeleteTiers(ids)`**, **`ClearTier(id)`**, **`MoveTier(id, delta)`**, **`ResetAllItemsToUnranked()`**: Non-destructive tier management (items are always preserved in `UnrankedItemIds`).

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

- **`AppConfig`**, **`GeneralConfig`**, **`AppearanceConfig`**, **`WindowConfig`**: Strongly typed settings hierarchy with `CreateDefault()` and `Normalize()`.
- **`TomlConfigService`**:
  - Defaults to `%LocalAppData%\ez-tierlist\config.toml` (accepts an override path for testing).
  - `Load()` auto-creates the default file if missing; catches parse errors and returns `ConfigLoadResult { IsFallback = true }` without touching the user's broken file.
  - `Save(config)` normalizes, prepends the documentation comment header, and performs a locked, atomic temp-file + move write with 3 retries.
  - `ResolveDataDirectory(config)` expands environment variables in `general.data_dir` or falls back to `<configDir>\data`.

---

## 3. Storage & Integrations (`Storage/`)

### `Storage/AssetStore.cs`
- **`JsonDefaults`** (internal): Shared `JsonSerializerOptions` (camelCase + string enums + indented) and `WriteAtomicAsync<T>` guarded by a `ConcurrentDictionary<string, SemaphoreSlim>` keyed by normalized full file path.
- **`AssetStore`**:
  - Manages `<dataDir>\assets\` and `index.json`, synchronized via a `SemaphoreSlim _gate`.
  - `ImportFileAsync` / `ImportStreamAsync`: Streams bytes in 80 KB chunks into a `.import-<guid>.tmp` file while hashing with `IncrementalHash(SHA256)`. If `hash` already exists in `_index` and the file is present on disk, returns the existing `AssetRecord` without duplicating storage.
  - `DeleteAssetsAsync(ids)` and `CleanupOrphanedAssetsAsync(referencedIds)`: Delete unreferenced files, update `index.json` atomically, and return `(RemovedCount, BytesReclaimed)`.

### `Storage/Repositories.cs`
- **`TierListRepository`**: CRUD for `<dataDir>\lists\<guid>.json`. Silently skips corrupted JSON files during `GetAllAsync()` so one damaged file never breaks the whole library.
- **`TemplateRepository`**: CRUD for `<dataDir>\templates\<guid>.json` plus built-in template seeding:
  - `CreateSeedTemplates()` returns **11 built-in templates** with deterministic GUIDs `10000000-0000-0000-0000-000000000001..11`:
    1. *Classic S–F* (`Classic`)
    2. *Compact S–D* (`Classic`)
    3. *Priority Matrix* (`Classic`, Productivity)
    4. *5-Star Scale* (`Classic`)
    5. *Pyramid Ranking* (`Pyramid`)
    6. *Category Grid* (`Grid`, 3 columns)
    7. *Top 5 Ranked List* (`RankedList`)
    8. *Alignment Chart (3×3)* (`AlignmentChart`)
    9. *8-Team Bracket* (`Bracket`, 8 entrants)
    10. *Rating Spectrum* (`Spectrum`)
    11. *2×2 Quadrant Chart* (`QuadrantChart`)
  - `EnsureSeedTemplatesAsync()` tracks seeded IDs in `.seeded-ids.json` (with backwards-compatible migration for older installs that already had the first 4 seeds) so deleted built-in templates stay deleted until the user invokes `RestoreSeedTemplatesAsync()`.

### `Storage/BundleArchiveService.cs`
- Handles `ExportTierListAsync`, `ExportTemplateAsync`, `ExportBatchAsync`, and `ImportBundleAsync`.
- Exports deep-cloned, normalized documents alongside deduplicated `assets/<sha256><ext>` entries into a `.tmp` zip, then atomically moves it into place.
- Imports validate every entry path against Zip-Slip (`ValidatePath`), verify `SchemaVersion == 1`, import embedded assets into `AssetStore`, remap asset references, assign fresh GUIDs, and return a `BundleImportResult` with any non-fatal warnings.

### `Storage/WebImageHelper.cs`
Powers dragging images directly from web browsers (Chrome, Edge, Firefox) into EzTierList:
- Uses C# source-generated `[GeneratedRegex]` patterns (`SourceUrlRegex`, `ImgSrcRegex`, `ImgSrcSetRegex`, `DataUriRegex`, `QueryFormatRegex`).
- **`ExtractImageCandidates(html, webLink, text)`**: Parses Windows CF_HTML `SourceURL:` for resolving relative URLs and deriving a `Referer` origin; prioritizes `<img src>` and `<img srcset>` ahead of `<a href>` / `webLink` so dragging a linked image downloads the actual image rather than the target HTML page.
- **`TryDecodeDataUri`**: Decodes `data:image/*;base64,...` inline images up to 25 MB.
- **`DetectImageExtension`**: Inspects magic bytes first (PNG, JPEG, GIF, RIFF/WEBP, BMP, ICO), rejects payloads starting with `<` (HTML/SVG error pages), and falls back to MIME type and URL path/query extension hints.
- **`DownloadImageAsync`**: Tries each candidate sequentially; if an initial GET fails (e.g., hotlink protection), retries with the page's `Referer` header. Enforces a 25 MB streaming limit and 20-second timeout.

### `Storage/GitHubReleaseUpdater.cs`
Implements zero-dependency in-app self-updates from GitHub Releases (`LowComDenom/ez-tierlist`):
- **`TryParseVersion` / `IsNewerVersion`**: Strips leading `v`, build metadata (`+...`), and prerelease tags (`-...`); considers stable `v1.4.0` newer than `v1.4.0-beta.1`.
- **`GetLatestReleaseAsync` / `ParseLatestReleaseJson`**: Calls `/repos/{owner}/{repo}/releases/latest`, selects HTTPS assets ending in `-win-x64.zip` (or `-win-x64.exe`), and pairs the companion `.sha256` checksum asset.
- **`DownloadAndStageReleaseAsync`**: Downloads up to 250 MB into `%TEMP%\ez-tierlist-dl-*`, verifies SHA-256 via `VerifySha256` if a checksum URL exists, calls `ExtractAndStageUpdate`, and writes a `.cmd` script.
- **`ExtractAndStageUpdate`**: Blocks running under `dotnet.exe`, probes write permissions in the install folder (`EnsureWritableDirectory`), extracts with Zip-Slip protection, and stages either `<currentExe>.new` (single-file) or a payload directory (multi-file).
- **`BuildApplyScript` / `LaunchApplyScript`**: Generates a hidden `cmd.exe` script that retries replacing the locked `.exe` up to 40 times (~40s) after the app exits, relaunches `"%TARGET%"`, deletes the staging folder, and self-deletes (`del /f /q "%~f0"`).

### `Storage/StartMenuShortcutService.cs`
- Uses Win32 COM interop (`[ComImport]` `ShellLinkCoClass` `00021401-...`, `IShellLinkW` `000214F9-...`, and `IPersistFile`) to create, inspect (`TryReadTargetPath`), and remove `%AppData%\Microsoft\Windows\Start Menu\Programs\ez-tierlist.lnk` without requiring PowerShell or external dependencies. Explicitly releases COM wrappers via `Marshal.FinalReleaseComObject`.

---

Next: **[Desktop App (`EzTierList.App`)](Desktop-App-Source-Code)**
