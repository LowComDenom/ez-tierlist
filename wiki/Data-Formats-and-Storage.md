# Data Formats & Storage

EzTierList stores all user data locally using human-readable TOML and JSON files alongside a content-addressed binary asset folder. All persistence operations use **atomic temp-file + move writes** with retry loops so concurrent saves or abrupt crashes cannot leave half-written files.

---

## On-Disk Directory Structure

```text
%LocalAppData%\ez-tierlist\
├── config.toml                  # Application settings (TOML, snake_case)
├── crash.log                    # Unhandled exception log (created on crash)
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

Managed by `TomlConfigService` (`src/EzTierList.Core/Config/TomlConfig.cs`) using `Tomlyn` with `JsonNamingPolicy.SnakeCaseLower`, case-insensitive property matching, and blank lines before table headers.

### Example & Schema

```toml
# ez-tierlist configuration
# Leave data_dir empty to use %LocalAppData%\ez-tierlist\data.
# theme: "system" | "light" | "dark"
# tile_size: "compact" | "medium" | "large"

[general]
data_dir = ""
confirm_delete = true
open_last_list_on_startup = true
last_opened_list_id = ""

[appearance]
theme = "system"
tile_size = "medium"
show_item_labels = true
tier_label_width = 96

[window]
width = 1280
height = 820
sidebar_expanded = true

[[default_tiers]]
name = "S"
color = "#E06C75"

[[default_tiers]]
name = "A"
color = "#E59A6B"
# ... B (#E5C07B), C (#98C379), D (#61AFEF), F (#8A8F98)
```

### Normalization & Clamping Rules (`AppConfig.Normalize()`)

| Field | Allowed Values / Bounds | Fallback |
| :--- | :--- | :--- |
| `general.data_dir` | Path string (environment variables expanded via `Environment.ExpandEnvironmentVariables`) | `""` → `<configDir>\data` |
| `appearance.theme` | `"system"`, `"light"`, `"dark"` | `"system"` |
| `appearance.tile_size` | `"compact"` (88 px), `"medium"` (124 px), `"large"` (164 px) | `"medium"` |
| `appearance.tier_label_width` | `56`–`220` px | Clamped |
| `window.width` | `400`–`7680` px | Clamped |
| `window.height` | `300`–`4320` px | Clamped |
| `default_tiers` | Entries with non-empty `name`; missing `color` defaults to `"#8A8F98"` | 6-tier S–F preset if empty |

### Safe Parse Fallback
If `config.toml` has invalid TOML syntax:
- `TomlConfigService.Load()` returns a `ConfigLoadResult` with `IsFallback = true`, `Config = AppConfig.CreateDefault()`, and a descriptive `WarningMessage`.
- **Your broken `config.toml` is never overwritten.** `AppServices.SaveConfig()` becomes a no-op while `IsConfigFallback` is `true`, and both the startup `InfoBar` and **Settings** page warn the user until the file is fixed and reloaded (or `data_dir` is explicitly changed).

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
| `layoutOptions` | `LayoutOptions` | Per-list layout parameters, aspect ratios, and thumbnail size override. |
| `createdAtUtc`, `updatedAtUtc` | `DateTimeOffset` | UTC timestamps. |
| `items` | `Dictionary<Guid, TierItem>` | Master map of all items belonging to this tier list. |
| `tiers` | `List<TierRow>` | Ordered rows/buckets used by `classic`, `pyramid`, `grid`, `rankedList`, and `alignmentChart` (flattened row-major). |
| `unrankedItemIds` | `List<Guid>` | Ordered item IDs currently in the bottom unranked tray. |
| `itemPositions` | `Dictionary<Guid, ItemPosition>` | Normalized `[0..1]` `x`/`y` coordinates for `spectrum` (`y = 0.5`) and `quadrantChart`. |
| `bracketSlots` | `Dictionary<string, Guid>` | Bracket placement keyed by `"r{round}_s{slot}"` (e.g., `"r0_s0"` through champion `"r3_s0"` for 8 entrants). |

### Nested Models

- **`TierItem`**: `id`, `label` (may be empty `""`), `notes?`, `assetId?`, `coverAssetId?` (custom thumbnail image for non-image files), `accentColor?` (hex fallback tint), `customSize?` (clamped `48`–`320` px).
- **`TierRow`**: `id`, `name`, `colorHex`, `itemIds` (`List<Guid>`).
- **`LayoutOptions`**:
  - `gridColumns` (`2`–`4`, default `3`)
  - `showGridTierLabels` (`bool`, default `false`; applies to Grid and Alignment Chart)
  - `alignmentColumns` / `alignmentRows` (`2`–`5` labels each, default 3×3 Lawful/Neutral/Chaotic × Good/Neutral/Evil)
  - `bracketSize` (`4`, `8`, or `16`, default `8`)
  - `spectrumLeftLabel` / `spectrumRightLabel` (defaults `"Overrated"` / `"Underrated"`)
  - `quadrantTopLabel`, `quadrantBottomLabel`, `quadrantLeftLabel`, `quadrantRightLabel`, `quadrantCornerLabels` (4 strings: TL, TR, BL, BR)
  - `itemAspectRatio` (`auto`, `square`, `portrait`, `poster`, `landscape`, `wide`)
  - `tierAspectRatio` (`auto`, `square`, `portrait`, `poster`, `landscape`, `wide`)
  - `itemSize` (`int?`, clamped `56`–`260` px, overrides app-wide `tile_size`)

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
- The file is stored at `assets/<sha256><normalizedExt>` (e.g., `assets/242aa252...88bc.png`).
- Identical file bytes imported multiple times (across lists, items, or templates) resolve to the same `AssetRecord.Id` (the 64-character lowercase SHA-256 hex string), avoiding duplicate disk usage.
- `AssetClassifier` marks `.png`, `.jpg`, `.jpeg`, `.webp`, `.bmp`, `.gif`, and `.ico` as `AssetKind.Image`; all other extensions are classified as `AssetKind.File`.
- Metadata is persisted in `assets/index.json` (array of `AssetRecord`: `id`, `originalFileName`, `extension`, `kind`, `sizeBytes`, `storedFileName`, `addedAtUtc`).
- **Orphan Cleanup:**
  - `DeleteAssetsAsync(ids)` removes specific unshared assets (used by **Delete list & stored items** after scanning all remaining lists and templates to ensure shared assets are preserved).
  - `CleanupOrphanedAssetsAsync(referencedIds)` deletes both unreferenced index entries and any stray non-`.tmp` files in `assets/` not referenced by any list or template.

---

## 5. Portable Bundle Format (`.zip`)

Managed by `BundleArchiveService` (`src/EzTierList.Core/Storage/BundleArchiveService.cs`).

### Archive Layout

```text
my-export.zip
├── manifest.json            # BundleManifest JSON (camelCase)
└── assets/
    ├── <sha256>.png         # Content-addressed embedded files (deduplicated)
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
1. **Path Traversal (Zip-Slip) Prevention:** `ValidatePath()` normalizes `\` to `/` and rejects any archive entry that is empty, starts with `/`, contains `:` or `\0`, contains a `..` segment, or lies outside `manifest.json` and `assets/*`.
2. **Schema Version Check:** Rejects archives where `schemaVersion != 1`.
3. **Asset Re-hashing & Remapping:** Every entry in `manifest.assets` is streamed through `AssetStore.ImportStreamAsync()`, producing a verified local SHA-256 ID. All `iconAssetId`, `assetId`, and `coverAssetId` references are remapped through the resulting table; missing assets generate non-fatal `Warnings` and are nulled rather than crashing import.
4. **Non-Destructive IDs:** Every imported list and template receives a **fresh `Guid`** and current UTC timestamps, so importing the same `.zip` multiple times never overwrites existing user data.

---

## 6. Atomic File Write Strategy

Both `TomlConfigService.Save` and `JsonDefaults.WriteAtomicAsync<T>` guarantee crash-safe, race-free writes:
1. Serialize the payload in memory.
2. Acquire a synchronization primitive (`_saveLock` for TOML; per-file-path `SemaphoreSlim` in `JsonDefaults.Gates` for JSON).
3. Write to `<target>.<guid>.tmp`.
4. Call `File.Move(tmp, target, overwrite: true)` with up to **3 retries** (`25–75 ms` backoff for TOML, `30–90 ms` for JSON) to tolerate transient Windows Defender / antivirus / Explorer file locks.
5. Delete any leftover `.tmp` file in a `finally` block.

---

Next: **[Testing & Showcase Bundle](Testing-and-Example-Bundle)**
