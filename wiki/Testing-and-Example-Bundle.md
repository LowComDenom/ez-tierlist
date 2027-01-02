# Testing & Showcase Bundle

All automated tests live in `tests/EzTierList.Core.Tests/` using **xUnit 2.9.3** on **.NET 10**. Because `EzTierList.Core` has zero UI dependencies, every storage, model, bundling, config, web import, and updater behavior is tested directly on disk using isolated temporary directories and stubbed HTTP handlers.

---

## Test Suite Architecture

Both `CoreTests` (`CoreTests.cs`) and `WebImportTests` (`WebImportTests.cs`) implement `IDisposable`:
- On construction, each test creates a unique sandbox directory under `%TEMP%\ez-tl-<guid>` / `%TEMP%\ez-wi-<guid>`.
- `Dispose()` recursively deletes the temporary folder after each test completes.

### Running the Tests

```powershell
# Run the full test suite (106 test cases)
dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj

# Run in Release mode (matches GitHub Actions CI)
dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj -c Release
```

---

## Test Inventory

The test suite contains **39 test methods** (**106 test cases** total):
- `CoreTests.cs`: **22 test methods** (21 `[Fact]` + 1 `[Theory]` × 6 = **27 cases**)
- `WebImportTests.cs`: **17 test methods** (9 `[Fact]` + 8 `[Theory]` = **79 cases**)

### `CoreTests.cs` (22 methods / 27 cases)

| Test Method | What It Verifies |
| :--- | :--- |
| `Config_CreatesRoundTripsFallbacksAndResolvesDataDir` | Default `config.toml` creation with all 6 sections (`[general]`, `[appearance]`, `[editor]`, `[window]`, `[web]`, `[[default_tiers]]`), full round-trip serialization including enum helpers, clamping/invalid-enum fallbacks, legacy `config.toml` backward compatibility (missing `[editor]`, `[web]`, and newer keys; unknown legacy tables ignored), `data_dir` resolution, and non-destructive fallback on syntax errors. |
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
| `AssetStoreBatch_RepoCacheInvalidation_AndZipCompressionWorkCorrectly` | `RunBatchAsync` deferred `index.json` persistence, `NoCompression` for PNGs vs. deflate compression for text entries in `.zip` exports, and `TierListRepository` summary cache invalidation on external file edits. |
| `UnplaceItem_NoOpWhenAlreadyUnranked_AndBatchFlushesOnCancel` | Verifies `UnplaceItem` returns `false` without reordering when already unranked, and confirms `RunBatchAsync` still flushes `index.json` when cancelled mid-batch. |
| `TomlConfig_PersistsAndNormalizesUnrankedPoolLayout` | Backward-compatible defaults when `pool_*` keys are missing, round-trip persistence and clamping for `pool_dock`, `pool_width`, `pool_height`, `pool_x`, and `pool_y`, and unknown dock fallback to `"bottom"`. |
| `AssetStore_CleanupDetailed_ClearsReadOnlyStaleIndexAndOldTempFiles` | Verifies `CleanupOrphanedAssetsDetailedAsync` removes read-only orphaned files, prunes stale `index.json` entries missing on disk, deletes `.tmp` files older than 5 minutes while preserving fresh `.tmp` files, and returns accurate `RemovedIds` and reclaimed bytes. |

### `WebImportTests.cs` (17 methods / 79 cases)

| Test Method | What It Verifies |
| :--- | :--- |
| `TryExtractSlugFromInput_Valid` (`[Theory]` × 4) | Extracts template identifiers from supported URL patterns, query/fragment URLs, and `www.` subdomain. |
| `TryExtractSlugFromInput_InvalidOrUnsafe` (`[Theory]` × 6) | Rejects empty input, incomplete paths, external hosts, and non-URLs. |
| `TryResolveAddressInput_HandlesBlankSearchBareAndUnsupportedUrls` | Handles blank input (home), search keywords, bare hosts, `http://` upgrade, and rejects unsupported URLs. |
| `ResolveUrl_ValidatesHostSchemeAndTraversal` (`[Theory]` × 6) | Upgrades `http://` and protocol-relative URLs to `https://`, resolves relative paths, rejects `/../` traversal, untrusted hosts, and `javascript:` URIs. |
| `TryParseCssColorToHex_Valid` (`[Theory]` × 4) | Parses `#RRGGBB`, `#RGB`, `rgb(...)`, and opaque `rgba(...)`. |
| `TryParseCssColorToHex_Invalid` (`[Theory]` × 4) | Rejects empty strings, `transparent`, zero-alpha `rgba(...)`, and invalid text. |
| `ParseTemplatesV2AndExtractedPageJson_HandlesBothFormatsFallbackAndFiltering` | Both string-array and `{ src }` JSON formats, title/ogTitle fallback, placeholder cover filtering, untrusted host filtering, tier color fallback, and DOM-only extraction. |
| `AdBlocker_ShouldBlockResource_AllowlistAndFirstPartyTrackers` (`[Theory]` × 19) | Allows supported source, challenge/CDN/font hosts, `data:`, and `blob:`; blocks first-party tracker paths and third-party ad/analytics networks. |
| `AdBlocker_IsAllowedNavigation_AndCosmeticScript` | Top-level navigation allowlist and `__ezSetAdBlock(true/false)` init script generation. |
| `ClientAndImporter_CachesPreviewBytesDedupsPreservesOrderAndHandlesPartialFailures` | Preview byte cache reuse, SHA-256 deduplication across items, empty default labels, HTML/404 partial-failure tolerance, `UseMutedPalette`, `MaxParallelDownloads: 0` clamping to `1`, and cancellation handling. |
| `CatalogSource_TryParseUrl_RecognizesAllRoutes` (`[Theory]` × 12) | Recognizes template and filled user-list routes including query parameters (`?list=`, `?ug=`). |
| `CatalogSource_TryParseUrl_RejectsIndexAndUnsafePages` (`[Theory]` × 7) | Rejects browse/index pages, category routes, API host URLs, and external origins. |
| `CatalogSource_TryResolveAddressInput_RoutesSearchAndBareDomains` | Multi-source search routing, bare domains, relative paths, and cross-source URL acceptance. |
| `CatalogSource_ParseTemplateAndUserGrid_MapsLayoutsTiersAxesCompassAndPlacements` | Maps Classic, Pyramid (excluding unplaced row), Alignment Chart, Quadrant Chart (with axis flip), Ranked List, and Grid with duplicate cell items. |
| `CatalogSource_FetchAndImport_PaginatesCapsCatalogPreservesPlacementsAndGuardsSsrf` | Verifies cursor pagination, catalog cap + `CatalogNote`, structure-only imports, filled-list placement preservation in `ImportedDocument`, and SSRF blocking. |
| `CatalogSource_FetchDetails_IgnoresMismatchedListMetadata` | Ensures mismatched list metadata from the catalog endpoint does not override custom list pagination, category, cover image, or catalog note. |
| `AdBlocker_CatalogSource_BlocksAdsAndTrackersWhileAllowingApiAndCatalogImages` (`[Theory]` × 9) | Blocks ad-boot scripts/trackers while allowing API requests and catalog image CDNs. |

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
  - *Classic*: 6 tiers (including an empty drop-target tier), 13 items, 3 unranked items, custom `CustomSize` on both placed (`148 px`) and unranked (`132 px`) items, styled title & subtitle (`Segoe UI`, Bold, `28 px`), an image item with an empty label (`""`), a deduplicated asset shared across items, a text-only item with notes, and a text-only label-only item without notes.
  - *Pyramid*: `Poster` (2:3) aspect ratio, `120 px` size, styled title & subtitle (`Georgia`, Italic, `24 px`, `#E5C07B`).
  - *Grid*: 3 columns, `ShowGridTierLabels = true`, `Square` tier aspect ratio, `Landscape` item aspect ratio, and a custom-sized item (`136 px`).
  - *RankedList*: `Wide` (16:9) item aspect ratio and an empty rank slot.
  - *AlignmentChart*: 9 cells, `Square` tier aspect ratio, `ShowGridTierLabels = false`.
  - *Bracket*: Populated through Champion (`r3_s0`) with custom round headers (`Opening Round`, `Semifinals`, `Grand Final`, `Winner`).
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
