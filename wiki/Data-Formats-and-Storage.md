# Data Formats & Storage

EzTierList stores all user data locally as TOML and JSON files alongside a content-addressed binary asset folder. All persistence operations use **atomic temp-file + move writes** with retry loops so concurrent saves or abrupt crashes cannot leave half-written files.

---

## On-Disk Directory Structure

```text
%LocalAppData%\ez-tierlist\
├── config.toml                  # Application settings (TOML, snake_case)
├── crash.log                    # Unhandled exception log (created on crash)
├── webview2\                    # Persistent Microsoft Edge WebView2 profile (TierMaker browser)
└── data\                        # Default data_dir (overridable in config.toml)
    ├── lists\
    │   └── <list-guid>.json     # One TierListDocument JSON file per tier list
    ├── templates\
    │   ├── .seeded-ids.json     # GUID array tracking which built-in seeds were initialized
    │   └── <template-guid>.json # One TierTemplate JSON file per template
    └── assets\
        ├── index.json           # Sorted JSON array of AssetRecord metadata
        └── <sha256><ext>        # Deduplicated binary files (images & arbitrary attachments)
```

---

## 1. Configuration File (`config.toml`)

Managed by `TomlConfigService` (`src/EzTierList.Core/Config/TomlConfig.cs`) using `Tomlyn` with `JsonNamingPolicy.SnakeCaseLower`, case-insensitive property matching, and blank lines before table headers. Every user-configurable key has two-way parity with **Settings**.

### Example & Schema

```toml
# ez-tierlist configuration
# Leave data_dir empty to use %LocalAppData%\ez-tierlist\data.
# theme: "system" | "light" | "dark"
# tile_size: "compact" | "medium" | "large"
# default_layout: "classic" | "pyramid" | "grid" | "ranked_list" | "alignment_chart" | "bracket" | "spectrum" | "quadrant_chart"
# default_aspect_ratio: "auto" | "square" | "portrait" | "poster" | "landscape" | "wide"
# default_list_sort: "recently_updated" | "name_asc" | "name_desc" | "most_items" | "layout"
# default_template_sort: "recently_updated" | "name_asc" | "name_desc" | "layout" | "most_starter_items"
# pool_dock: "bottom" | "top" | "left" | "right" | "float" (pool_x / pool_y = -1 for auto)

[general]
data_dir = ""
confirm_delete = true
open_last_list_on_startup = true
check_for_updates_on_startup = false
last_opened_list_id = ""
default_list_sort = "recently_updated"
default_template_sort = "recently_updated"

[appearance]
theme = "system"
tile_size = "medium"
show_item_labels = true
tier_label_width = 96

[editor]
default_layout = "classic"
default_aspect_ratio = "auto"
show_tier_labels_by_default = true
show_title_by_default = false
default_zoom_percent = 100
undo_history_depth = 50
autosave_delay_ms = 250

[window]
width = 1280
height = 820
sidebar_expanded = true
pool_dock = "bottom"
pool_width = 360
pool_height = 168
pool_x = -1
pool_y = -1

[tier_maker]
adblock_enabled = true
default_use_muted_palette = false
save_template_on_list_import = false
include_cover_icon = true
max_parallel_downloads = 10

[[default_tiers]]
name = "S"
color = "#E06C75"

[[default_tiers]]
name = "A"
color = "#E59A6B"
# ... B (#E5C07B), C (#98C379), D (#61AFEF), F (#8A8F98)
```

### Normalization & Clamping Rules (`AppConfig.Normalize()`)

| Field | Allowed Values / Bounds | Default / Fallback |
| :--- | :--- | :--- |
| `general.data_dir` | Path string (expands env vars) | `""` → `<configDir>\data` |
| `general.confirm_delete` | `bool` | `true` |
| `general.open_last_list_on_startup` | `bool` | `true` |
| `general.check_for_updates_on_startup` | `bool` | `false` |
| `general.last_opened_list_id` | GUID string | `""` |
| `general.default_list_sort` | `"recently_updated"`, `"name_asc"`, `"name_desc"`, `"most_items"`, `"layout"` | `"recently_updated"` |
| `general.default_template_sort` | `"recently_updated"`, `"name_asc"`, `"name_desc"`, `"layout"`, `"most_starter_items"` | `"recently_updated"` |
| `appearance.theme` | `"system"`, `"light"`, `"dark"` | `"system"` |
| `appearance.tile_size` | `"compact"` (88 px), `"medium"` (124 px), `"large"` (164 px) | `"medium"` |
| `appearance.show_item_labels` | `bool` | `true` |
| `appearance.tier_label_width` | `56`–`220` px | `96` (clamped) |
| `editor.default_layout` | `"classic"`, `"pyramid"`, `"grid"`, `"ranked_list"`, `"alignment_chart"`, `"bracket"`, `"spectrum"`, `"quadrant_chart"` | `"classic"` |
| `editor.default_aspect_ratio` | `"auto"`, `"square"`, `"portrait"`, `"poster"`, `"landscape"`, `"wide"` | `"auto"` |
| `editor.show_tier_labels_by_default` | `bool` | `true` |
| `editor.show_title_by_default` | `bool` | `false` |
| `editor.default_zoom_percent` | `50`–`200` | `100` (clamped) |
| `editor.undo_history_depth` | `10`–`200` | `50` (clamped) |
| `editor.autosave_delay_ms` | `100`–`2000` | `250` (clamped) |
| `window.width` | `400`–`7680` px | `1280` (clamped) |
| `window.height` | `300`–`4320` px | `820` (clamped) |
| `window.sidebar_expanded` | `bool` | `true` |
| `window.pool_dock` | `"bottom"`, `"top"`, `"left"`, `"right"`, `"float"` | `"bottom"` |
| `window.pool_width` | `240`–`2400` px | `360` (clamped) |
| `window.pool_height` | `112`–`1600` px | `168` (clamped) |
| `window.pool_x` | `-1` (auto) or `0`–`7680` px | `-1` (clamped) |
| `window.pool_y` | `-1` (auto) or `0`–`4320` px | `-1` (clamped) |
| `tier_maker.adblock_enabled` | `bool` | `true` |
| `tier_maker.default_use_muted_palette` | `bool` | `false` |
| `tier_maker.save_template_on_list_import` | `bool` | `false` |
| `tier_maker.include_cover_icon` | `bool` | `true` |
| `tier_maker.max_parallel_downloads` | `1`–`16` | `10` (clamped) |
| `default_tiers` | Entries with non-empty `name`; missing `color` defaults to `"#8A8F98"` | 6-tier S–F preset if empty |

> **Notes:** Interactive window resizing does **not** write to `window.width` / `window.height`; update startup dimensions in **Settings** (or via **Use Current Size**) or by editing `config.toml` directly. Clicking **Reset All Settings** restores defaults while preserving `general.data_dir`.

### Safe Parse Fallback & Legacy Compatibility
- Older `config.toml` files missing `[editor]`, `[tier_maker]`, or newer keys load cleanly with `IsFallback = false`, automatically populating defaults.
- If `config.toml` has invalid TOML syntax, `TomlConfigService.Load()` returns `IsFallback = true` with defaults and **never overwrites your broken file**; `AppServices.SaveConfig()` becomes a no-op until the file is fixed and reloaded (or `data_dir` / **Reset All Settings** is explicitly applied).

---

## 2. Tier List Document (`lists/<guid>.json`)

Serialized with `JsonDefaults.Options`: camelCase properties, indented JSON, and camelCase enum strings (`JsonStringEnumConverter`).

### Root Fields (`TierListDocument`)

| Property | Type | Description |
| :--- | :--- | :--- |
| `schemaVersion` | `int` | Currently `1`. |
| `id` | `Guid` | Unique identifier matching the `<guid>.json` filename. |
| `title`, `description`, `category` | `string` | Display metadata; `category` is used for library filtering. |
| `iconAssetId` | `string?` | Optional SHA-256 asset ID displayed on library cards and the editor header. |
| `templateId` | `Guid?` | Optional source template ID if created from a template. |
| `layout` | `TierListLayout` | One of: `classic`, `pyramid`, `grid`, `rankedList`, `alignmentChart`, `bracket`, `spectrum`, `quadrantChart`. |
| `layoutOptions` | `LayoutOptions` | Per-list layout parameters, visibility toggles, styled title/subtitle, aspect ratios, and thumbnail size override. |
| `createdAtUtc`, `updatedAtUtc` | `DateTimeOffset` | UTC timestamps. |
| `items` | `Dictionary<Guid, TierItem>` | Master map of all items belonging to this tier list. |
| `tiers` | `List<TierRow>` | Ordered rows/buckets used by `classic`, `pyramid`, `grid`, `rankedList`, and `alignmentChart` (flattened row-major). |
| `unrankedItemIds` | `List<Guid>` | Ordered item IDs currently in the unranked pool. |
| `itemPositions` | `Dictionary<Guid, ItemPosition>` | Normalized `[0..1]` `x`/`y` coordinates for `spectrum` (`y = 0.5`) and `quadrantChart`. |
| `bracketSlots` | `Dictionary<string, Guid>` | Bracket placement keyed by `"r{round}_s{slot}"` (e.g., `"r0_s0"` through champion `"r3_s0"` for 8 entrants). |

### Nested Models

- **`TierItem`**: `id`, `label` (may be empty `""`), `notes?`, `assetId?`, `coverAssetId?` (custom thumbnail image for non-image files), `accentColor?` (hex fallback tint), `customSize?` (clamped `48`–`320` px).
- **`TierRow`**: `id`, `name`, `colorHex`, `itemIds` (`List<Guid>`).
- **`LayoutOptions`**:
  - `gridColumns` (`2`–`4`, default `3`), `bracketSize` (`4`, `8`, or `16`, default `8`), `itemSize` (`int?`, clamped `56`–`260` px)
  - `alignmentColumns` / `alignmentRows` (`2`–`5` labels each, default 3×3 Lawful/Neutral/Chaotic × Good/Neutral/Evil)
  - `spectrumLeftLabel` / `spectrumRightLabel` (defaults `"Overrated"` / `"Underrated"`)
  - `quadrantTopLabel`, `quadrantBottomLabel`, `quadrantLeftLabel`, `quadrantRightLabel`, `quadrantCornerLabels` (4 strings: TL, TR, BL, BR)
  - `itemAspectRatio` / `tierAspectRatio` (`auto`, `square`, `portrait`, `poster`, `landscape`, `wide`)
  - `showTierLabels` (default `true`), `showGridTierLabels` (default `false`), `showAlignmentHeaders` (default `true`), `showBracketRoundHeaders` (default `true`), `bracketRoundHeaders` (up to 5 custom names), `showSpectrumLabels` (default `true`), `showQuadrantLabels` (default `true`)
  - `showTitle` (default `false`), `titleFontSize` (`12`–`72`, default `28`), `titleFontFamily`, `titleColorHex`, `titleStyle` (`normal`, `bold`, `italic`), `subtitleText`

### Placement Invariants (`NormalizeIntegrity()`)
Every load and save runs `TierListDocument.NormalizeIntegrity()`:
- Drops null/corrupted entries, clamps NaN/out-of-range coordinates and custom sizes.
- Guarantees every item ID in `items` appears **at most once** in active placement (except `bracket`, where an advancing winner occupies slots across multiple rounds) and that any unplaced item automatically lands in `unrankedItemIds`.
- Drops references to non-existent item IDs or out-of-bounds bracket slot keys.
- In `rankedList`, enforces at most 1 item per rank (moving any extras to `unrankedItemIds`).

---

## 3. Template JSON (`templates/<guid>.json`)

`TierTemplate` shares the same `LayoutOptions` and `TierItem` structures:
- `schemaVersion` (`1`), `id`, `name`, `description`, `category`, `iconAssetId?`, `layout`, `layoutOptions`, `createdAtUtc`, `updatedAtUtc`, `defaultTileSize?`
- `tiers`: `List<TierDefinition>` (`name`, `color`)
- `starterItems`: `List<TierItem>` (cloned with fresh GUIDs into `unrankedItemIds` when creating a new list)

### Built-in Seed Tracking (`.seeded-ids.json`)
`TemplateRepository` stores a JSON array of `Guid`s in `templates/.seeded-ids.json` so built-in templates (deterministic GUIDs `10000000-0000-0000-0000-000000000001` through `...000011`) are seeded once on first run and **not re-added** if the user deletes them—unless the user explicitly clicks **Restore Built-in** (`RestoreSeedTemplatesAsync`).

---

## 4. Content-Addressed Asset Store (`assets/`)

Managed by `AssetStore` (`src/EzTierList.Core/Storage/AssetStore.cs`):

- Every imported file is streamed to a temporary file while incrementally computing its **SHA-256 hash**.
- Stored at `assets/<sha256><normalizedExt>` (e.g., `assets/242aa252...88bc.png`); identical bytes resolve to the same `AssetRecord.Id`.
- `RunBatchAsync` defers `index.json` writes until the batch completes (including cancellation), speeding up multi-file and TierMaker imports.
- `AssetClassifier` marks `.png`, `.jpg`, `.jpeg`, `.webp`, `.bmp`, `.gif`, and `.ico` as `AssetKind.Image`; all other extensions are classified as `AssetKind.File`.
- Metadata is persisted in `assets/index.json` (array of `AssetRecord`: `id`, `originalFileName`, `extension`, `kind`, `sizeBytes`, `storedFileName`, `addedAtUtc`).
- **Orphan & Targeted Cleanup:**
  - `DeleteAssetsAsync(ids)` powers **Delete list & stored items** and **Delete template & stored items** (keeping any file still referenced elsewhere).
  - `CleanupOrphanedAssetsDetailedAsync(referencedIds)` returns `(RemovedCount, BytesReclaimed, FailedCount, RemovedIds)`. It clears `ReadOnly` attributes, retries 3× on transient locks, prunes stale `index.json` records pointing to missing files, and removes orphaned `.tmp` files older than 5 minutes.

---

## 5. Portable Bundle Format (`.zip`)

Managed by `BundleArchiveService` (`src/EzTierList.Core/Storage/BundleArchiveService.cs`).

### Archive Layout

```text
my-export.zip
├── manifest.json            # BundleManifest JSON (camelCase)
└── assets/
    ├── <sha256>.png         # Content-addressed embedded files (deduplicated; NoCompression for images)
    └── <sha256>.pdf
```

### `BundleManifest` Schema

```json
{
  "schemaVersion": 1,
  "kind": "batch",
  "exportedAtUtc": "2026-01-01T00:00:00+00:00",
  "tierList": null,
  "template": null,
  "tierLists": [ /* TierListDocument[] when kind == "batch" */ ],
  "templates": [ /* TierTemplate[] when kind == "batch" */ ],
  "assets": [
    {
      "assetId": "<sha256>",
      "originalFileName": "cover.png",
      "extension": ".png",
      "kind": "image",
      "archivePath": "assets/<sha256>.png"
    }
  ]
}
```

| `kind` | Payload Field(s) Used |
| :--- | :--- |
| `"tierList"` | `tierList` (single `TierListDocument`) |
| `"template"` | `template` (single `TierTemplate`) |
| `"batch"` | `tierLists` and/or `templates` (at least one non-empty) |

### Import Validation & Security Guarantees
1. **Path Traversal (Zip-Slip) Prevention:** `FileOps.ValidateArchivePath()` normalizes `\` to `/` and rejects empty paths, leading `/`, `:`, `\0`, `..` segments, or paths outside `manifest.json` and `assets/*`.
2. **Schema Version Check:** Rejects archives where `schemaVersion != 1`.
3. **Asset Re-hashing & Remapping:** Every entry in `manifest.assets` is streamed through `AssetStore.ImportStreamAsync()`, producing a verified local SHA-256 ID. All `iconAssetId`, `assetId`, and `coverAssetId` references are remapped; missing assets produce non-fatal `Warnings`.
4. **Non-Destructive IDs:** Every imported list and template receives a **fresh `Guid`** and current UTC timestamps.

---

## 6. Atomic File Write Strategy

Both `FileOps.WriteAtomicText` (used by `TomlConfigService.Save`) and `FileOps.WriteAtomicJsonAsync<T>` (used by repositories and `AssetStore`) share the same crash-safe write path in `src/EzTierList.Core/Storage/StorageHelpers.cs`:
1. Acquire a per-full-path `SemaphoreSlim` from `FileOps.Gates`.
2. Write serialized UTF-8 output to `<target>.<guid>.tmp`.
3. Replace the target with `File.Move(tmp, full, overwrite: true)`, retrying up to **3 times** (`30/60/90 ms` backoff) to tolerate transient Windows Defender / Explorer file locks.
4. Delete any leftover `.tmp` file in a `finally` block.

---

Next: **[Testing & Showcase Bundle](Testing-and-Example-Bundle)**
