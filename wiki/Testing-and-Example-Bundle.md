# Testing & Showcase Bundle

All automated tests live in `tests/EzTierList.Core.Tests/` using **xUnit 2.9.3** on **.NET 10**. Because `EzTierList.Core` has zero UI dependencies, every storage, model, bundling, config, and updater behavior is tested directly on disk using isolated temporary directories.

---

## Test Suite Architecture (`CoreTests.cs`)

`CoreTests` implements `IDisposable`:
- On construction, each test creates a fresh unique sandbox directory under `%TEMP%\ez-tl-<guid>`.
- `Sub(name)` creates named subdirectories inside that sandbox (for separate source/destination asset stores, repos, etc.).
- `Dispose()` recursively deletes the temporary folder after each test completes.

### Running the Tests

```powershell
# Run the full test suite
dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj

# Run in Release mode (matches GitHub Actions CI)
dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj -c Release
```

---

## Test Inventory

`tests/EzTierList.Core.Tests/CoreTests.cs` contains **18 test methods** (17 `[Fact]` tests + 1 `[Theory]` with 6 `[InlineData]` cases = **23 test cases** total):

| Test Method | What It Verifies |
| :--- | :--- |
| `Config_CreatesRoundTripsFallbacksAndResolvesDataDir` | Default `config.toml` creation, TOML section/key presence, full round-trip of all sections including small (`640×480`) and ultrawide (`5120×1440`) window sizes, `data_dir` resolution, and non-destructive fallback when `config.toml` contains syntax errors. |
| `AssetClassifier_ClassifiesExtensions` (`[Theory]` × 6) | Extension classification for `.png`, `.JPG`, `.webp` (`AssetKind.Image`) and `.pdf`, `.txt`, `""` (`AssetKind.File`). |
| `AssetStore_DeduplicatesAndCleansOrphans` | SHA-256 deduplication of identical files imported under different names, byte-exact storage retrieval, and `CleanupOrphanedAssetsAsync` removing unreferenced assets while reporting reclaimed bytes. |
| `Templates_SeedIdempotently_Restore_AndConvertWithIcons` | All 11 built-in seed templates covering all 8 layouts, idempotent seeding (deleted seed stays deleted on re-seed), `RestoreSeedTemplatesAsync`, template-to-list conversion with fresh item GUIDs and preserved icons, and `FromTierList` (structure-only vs. with starter items). |
| `ClassicAndRankedOperations_WorkCorrectly` | Item reordering inside tiers, tier reordering (`MoveTier`), tier deletion returning items to unranked, `ResetAllItemsToUnranked`, and `RankedList` swap & bump rules. |
| `BracketAlignmentAndSwitching_BehaveCorrectly` | Bracket round-0 seeding/swapping, advancing winners (`AdvanceBracketSlot`), downstream invalidation when an earlier round changes, resizing 4 → 8 entrants; Alignment Chart shrinking from 3×3 to 2×2 returning overflow items to unranked; layout switching `Classic → QuadrantChart → RankedList` with coordinate clamping and single-item rank enforcement. |
| `Bundles_RoundTripAssetsIconsNewLayouts_AndRejectZipSlip` | Single-list and single-template `.zip` round-trips preserving images, attached files, custom covers, icons, QuadrantChart coordinates, and Bracket slots; fresh ID assignment on repeated imports; Zip-Slip rejection (`../evil.txt` throws `InvalidDataException`). |
| `LibraryQuery_FiltersAndSortsListsAndTemplates` | Substring search across title/name, description, layout name/badge, and tier names, plus all 5 sort modes for both `ListSortOrder` and `TemplateSortOrder`. |
| `Bundles_BatchExportAndImport_RoundTripsListsTemplatesAndSharedAssets` | `ExportBatchAsync` empty-input guard, deduplication of shared assets across multiple lists and templates inside `assets/`, and lossless batch import with fresh IDs. |
| `ExampleBundle_ImportsCleanlyAndExercisesAllFeatures` | Validates the committed `example-tierlist-export.zip` at the repository root (see below), and optionally regenerates it when `REGEN_EXAMPLE_BUNDLE=1`. |
| `MultiTierDelete_AspectRatios_AndCategories_WorkAndRoundTrip` | `DeleteTiers` batch deletion, `LayoutMetadata.GetTileSize` / `GetTileSizeForHeight` aspect-ratio math and clamping, invalid enum normalization, `ItemSize`/`CustomSize` persistence across templates and `.zip` bundles, and category search/filter queries. |
| `CorruptedFieldsAndConcurrentSaves_AreHandledSafely` | `NormalizeIntegrity()` and `TierTemplate.Normalize()` resilience against null fields, invalid enums, `NaN`/`Infinity`/negative `CustomSize`; 10 concurrent parallel writes each to `TomlConfigService.Save` and `TierListRepository.SaveAsync` leaving zero `.tmp` files and valid persisted state. |
| `AssetStore_DeleteAssets_RemovesOnlySpecifiedAssetsAndReclaimsBytes` | Targeted `DeleteAssetsAsync` deleting only requested IDs, ignoring missing IDs, persisting updated `index.json`, and surviving store reload. |
| `SwapItems_WorksAcrossAllLayoutsAndUnrankedPool` | `SwapItems` across Classic (within tier, cross-tier, tier↔unranked, unranked↔unranked, self-swap no-op), Bracket (explicit slot keys preserving multi-round presence, slot↔unranked, unranked↔unranked), and QuadrantChart/Spectrum (placed↔placed, placed↔unranked). |
| `GridTierLabelsOption_AndWebImageHelper_WorkCorrectly` | `ShowGridTierLabels` default/clone behavior; `WebImageHelper.ExtractImageCandidates` (CF_HTML `SourceURL`, `<img src>` priority over `<a href>`, `srcset` protocol-relative resolution, `Referer` extraction), base64 `data:` URI decoding, magic-byte sniffing (PNG/JPEG/WebP/GIF), HTML payload rejection, and filename derivation. |
| `ThumbnailSizing_EqualizesHeightAcrossAspectRatios` | Confirms `LayoutMetadata.GetTileSize` maintains identical pixel heights across all 5 fixed presets and across `Auto` natural aspect ratios `[0.5..2.0]` while scaling widths monotonically. |
| `StartMenuShortcut_CreatesReadsAndRemovesLnkFile` | End-to-end COM creation, `TryReadTargetPath()` round-trip verification, and deletion of a real `.lnk` file in `%TEMP%`. |
| `ReleaseUpdater_ParsesVersionsAssetsChecksumsAndStagesSingleFileUpdate` | SemVer comparison (including `+metadata` and `-prerelease`), GitHub Releases JSON parsing (`-win-x64.zip` + `.sha256` pairing), SHA-256 verification, single-file `.new` staging, generated `.cmd` script assertions, and Zip-Slip rejection on malicious release archives. |

---

## Showcase Bundle (`example-tierlist-export.zip` & `ExampleBundleGenerator.cs`)

The repository ships with **`example-tierlist-export.zip`** at the root (also attached automatically to every GitHub Release by `.github/workflows/release.yml`).

### What It Contains
Verified on every test run by `ExampleBundle_ImportsCleanlyAndExercisesAllFeatures`:
- **Bundle Kind:** `batch` (`0` warnings on import)
- **8 Tier Lists** — one for every `TierListLayout` (`Classic`, `Pyramid`, `Grid`, `RankedList`, `AlignmentChart`, `Bracket`, `Spectrum`, `QuadrantChart`), each with a non-empty `Category` and custom `IconAssetId`.
- **2 Reusable Templates** — `Classic` (*Creative*, `ItemSize = 112`) and `QuadrantChart` (*Productivity*, `ItemAspectRatio = Square`), both with categories, custom icons, and starter item pools.
- **11 Deduplicated Assets** — PNG and BMP images, non-image file attachments (e.g., PDF with a custom cover thumbnail), and shared assets referenced across multiple items/lists/templates.
- **Edge-Case Feature Coverage:**
  - *Classic*: 6 tiers (including an empty drop-target tier), 13 items, 3 unranked items, custom `CustomSize` on both placed (`148 px`) and unranked (`132 px`) items, an image item with an empty label (`""`), a deduplicated asset shared across items, a text-only item with notes, and a text-only label-only item without notes.
  - *Pyramid*: `Poster` (2:3) aspect ratio, `120 px` size.
  - *Grid*: 3 columns, `ShowGridTierLabels = true`, `Square` tier aspect ratio, `Landscape` item aspect ratio, and a custom-sized item (`136 px`).
  - *RankedList*: `Wide` (16:9) item aspect ratio and an empty rank slot.
  - *AlignmentChart*: 9 cells, `Square` tier aspect ratio, `ShowGridTierLabels = false`.
  - *Bracket*: Populated through Champion (`r3_s0`).
  - *Spectrum* & *QuadrantChart*: 4 placed items each with continuous coordinates.

### Regenerating the Showcase Bundle
`tests/EzTierList.Core.Tests/ExampleBundleGenerator.cs` imports the existing `example-tierlist-export.zip` into a temporary `AssetStore`, applies programmatic metadata/layout/item updates (preserving all embedded binary assets), and re-exports it atomically via `BundleArchiveService.ExportBatchAsync`.

To regenerate the bundle after adding a new feature to `TierListDocument` or `LayoutOptions`:

```powershell
$env:REGEN_EXAMPLE_BUNDLE = "1"
dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj --filter ExampleBundle_ImportsCleanlyAndExercisesAllFeatures
Remove-Item Env:REGEN_EXAMPLE_BUNDLE
```

---

Return to **[Home](Home)**
