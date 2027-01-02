# Repository Overview

This page maps out the `ez-tierlist` repository layout, Visual Studio solution structure, architectural boundaries, and runtime file locations.

---

## Directory & File Tree

```text
ez-tierlist/
├── .github/
│   └── workflows/
│       ├── release.yml                      # GitHub Actions CI/CD: test, single-file publish, verify, release
│       └── sync-wiki.yml                    # GitHub Actions: mirrors wiki/ to the GitHub Wiki repo on push to main
├── .gitignore                               # Standard Visual Studio / .NET ignore rules
├── README.md                                # Concise user-facing overview, quick start, build commands
├── ez-tierlist.sln                          # Visual Studio solution (src/ and tests/ folders)
├── example-tierlist-export.zip              # Showcase batch bundle exercising all 8 layouts & features
├── screenshots/
│   └── tier-list.png                        # README screenshot
├── wiki/                                    # Source-of-truth Markdown pages synced to the GitHub Wiki
├── src/
│   ├── EzTierList.Core/                     # Pure .NET 10 class library (platform-agnostic domain + storage)
│   │   ├── EzTierList.Core.csproj
│   │   ├── GlobalUsings.cs
│   │   ├── Config/
│   │   │   └── TomlConfig.cs                # AppConfig (6 sections + enum helpers) & TomlConfigService (Tomlyn)
│   │   ├── Models/
│   │   │   ├── Models.cs                    # Enums, AssetClassifier, TierItem, TierRow, LayoutOptions, LayoutMetadata, LibraryQuery
│   │   │   ├── TierListDocument.cs          # Root tier list aggregate, mutations, layout switching, integrity repair
│   │   │   └── TierTemplate.cs              # Reusable template model & conversion to/from TierListDocument
│   │   ├── Storage/
│   │   │   ├── AssetStore.cs                # SHA-256 deduplicated asset store, batched flushes, detailed orphan cleanup
│   │   │   ├── BundleArchiveService.cs      # Portable .zip export/import (tierList, template, batch) + Zip-Slip guard
│   │   │   ├── GitHubReleaseUpdater.cs      # GitHub Releases API check, SHA-256 check, staged .cmd self-updater
│   │   │   ├── Repositories.cs              # TierListRepository (cached summaries) & TemplateRepository (11 seeds)
│   │   │   ├── StartMenuShortcutService.cs  # Windows COM IShellLinkW Start Menu .lnk management
│   │   │   ├── StorageHelpers.cs            # JsonDefaults, FileOps (atomic writes/path guards), HttpOps (HTTP/2 client)
│   │   │   └── WebImageHelper.cs            # Browser drag/drop HTML/srcset/data-URI parser & image downloader
│   │   └── WebImport/
│   │       ├── WebImportCore.cs             # WebTemplateParser, WebAdBlocker, WebImportPalettes, records
│   │       └── WebImportService.cs          # WebImportClient (HTTP/2 + byte cache) & WebTemplateImporter (parallel import)
│   └── EzTierList.App/                      # Unpackaged WinUI 3 desktop application (.NET 10 Windows)
│       ├── EzTierList.App.csproj            # Single-file self-contained WinUI 3 project + custom .xbf target
│       ├── GlobalUsings.cs
│       ├── app.manifest                     # Win10/11 compatibility & PerMonitorV2 DPI awareness
│       ├── App.xaml / App.xaml.cs           # Resource dictionaries, global crash logging, startup lifecycle & update check
│       ├── Assets/
│       │   ├── AppIcon.ico                  # Win32 executable & AppWindow icon
│       │   └── AppIcon.png                  # Titlebar & About card icon
│       ├── Services/
│       │   └── Services.cs                  # AppServices, ColorHelperEx, ShellLauncherService, FilePickerService,
│       │                                    # BitmapDecodeHelper, AssetVisualService, RemoteImageCache
│       ├── Styles/
│       │   └── MinimalStyles.xaml           # ThemeResource card, tile, pill, badge, pool & inline TextBox styles
│       ├── ViewModels/
│       │   ├── EditorViewModel.cs           # UndoRedoStack<T>, TierItemViewModel, TierListEditorViewModel
│       │   └── LibraryViewModels.cs         # LibraryCardData, ListsWorkspaceViewModel, BundleImportHelper
│       └── Views/
│           ├── MainWindow.xaml(.cs)         # Mica shell, custom titlebar, NavigationView, InfoBar, window sizing
│           ├── ListsWorkspacePage.cs        # All Lists card grid + active TierListEditorControl host
│           ├── TemplatesPage.cs             # Templates card grid, search/filter/sort, batch & delete-with-assets
│           ├── WebBrowserPage.cs            # Embedded WebView2 browser, allowlist ad blocker, live page extraction
│           ├── WebImportDialog.cs           # Template preview, palette/layout options, parallel import progress dialog
│           ├── SettingsPage.cs              # Full-parity Settings UI across 8 cards (incl. inline Default Tiers editor)
│           ├── FaqPage.cs                   # Searchable F.A.Q. accordions and Controls & Shortcuts reference
│           ├── TierListEditorControl.cs     # Header, toolbar, zoom/focus/tier-select bars, movable/resizable pool
│           ├── LayoutSurface.cs             # Zoom/pan canvas, all 8 layout renderers, titles/headers, PNG export
│           ├── LibraryBrowserControl.cs     # Generic reusable card browser (search, category, sort, batch actions)
│           ├── Dialogs.cs                   # ContentDialog builders (New List, Save Template, Item/Template/Color)
│           └── UiHelpers.cs                 # EzWrapPanel, Debouncer, Ui.* fluent builders, drag/drop, resize grip, tiles
└── tests/
    └── EzTierList.Core.Tests/               # xUnit unit test project targeting net10.0
        ├── EzTierList.Core.Tests.csproj
        ├── CoreTests.cs                     # 22 xUnit test methods (27 cases) covering Core models/storage/config
        ├── WebImportTests.cs                # 16 xUnit test methods (78 cases) covering multi-source import, ad blocker & fetcher
        └── ExampleBundleGenerator.cs        # Utility invoked via REGEN_EXAMPLE_BUNDLE=1 to update example-tierlist-export.zip
```

---

## Solution Structure (`ez-tierlist.sln`)

`ez-tierlist.sln` organizes three projects under two virtual solution folders (`src` and `tests`):

| Project | Target Framework | Output Type | References |
| :--- | :--- | :--- | :--- |
| `EzTierList.Core` | `net10.0` | Class Library | `Tomlyn` |
| `EzTierList.App` | `net10.0-windows10.0.26100.0` | `WinExe` (x64) | `EzTierList.Core`, `CommunityToolkit.Mvvm`, `Microsoft.WindowsAppSDK` |
| `EzTierList.Core.Tests` | `net10.0` | Test Library | `EzTierList.Core`, `xUnit`, `Microsoft.NET.Test.Sdk` |

Notice how platform configurations are mapped in the solution file:
- `EzTierList.Core` and `EzTierList.Core.Tests` always compile as `Any CPU` under both `Any CPU` and `x64` solution platforms.
- `EzTierList.App` always compiles as `x64` (`<Platforms>x64</Platforms>`, `<RuntimeIdentifier>win-x64</RuntimeIdentifier>`), even when the solution platform is `Any CPU`.

---

## Architectural Design

### 1. Strict Core / UI Separation
All domain logic, layout conversion math, file persistence, TOML config management, SHA-256 asset storage, `.zip` archiving, browser image downloading, external web import/ad-blocking, Start Menu COM interop, and GitHub release updating live in **`EzTierList.Core`**.

Because `EzTierList.Core` targets plain `net10.0` with **zero WinUI / WinRT references**, the entire business logic layer can be unit-tested quickly via standard `dotnet test` (105 test cases) without spinning up a WinUI dispatcher or MSIX package.

### 2. Service Hub (`AppServices`)
`EzTierList.App` uses a lightweight, static root service container (`App.Services`, an instance of `AppServices`) instead of a heavy DI container. It owns:
- `TomlConfigService`, the active `AppConfig`, `AppVersion`, and `ResetConfigToDefaults()`
- Storage singletons (`AssetStore`, `TierListRepository`, `TemplateRepository`, `BundleArchiveService`) that hot-swap cleanly whenever `data_dir` changes
- `GetReferencedAssetBreakdownAsync()` returning `(ListRefs, TemplateRefs, AllRefs)` for asset diagnostics and orphan cleanup
- External web import helpers (`WebImportClient` and `RemoteImageCache`)
- UI integration helpers (`FilePickerService`, `ShellLauncherService`, `StartMenuShortcutService`, `GitHubReleaseUpdater`, `AssetVisualService`)
- Application-wide events (`ConfigChanged`, `ConfigReloaded`, `NotificationRequested`, `FocusModeChanged`)

### 3. Minimal XAML Shell + Code-First WinUI 3 UI
Only three XAML files remain in the app: `App.xaml`, `MainWindow.xaml`, and `Styles/MinimalStyles.xaml`. Every page, editor surface, library browser, and modal dialog is constructed directly in C# using the concise `Ui.*` fluent builder helpers in `UiHelpers.cs` and plain C# events in the ViewModels. This keeps source size compact, eliminates XAML/converter boilerplate and `DataTemplateSelector` complexity, and makes pointer capture, hit testing, and custom panel wrapping (`EzWrapPanel`) direct and predictable.

### 4. Snapshot-Based Undo/Redo & Debounced Auto-Save
In `TierListEditorViewModel`, nearly every state change flows through `MutateAsync(Func<TierListDocument, bool> change)`:

```mermaid
sequenceDiagram
    participant UI as View / LayoutSurface
    participant VM as TierListEditorViewModel
    participant Doc as TierListDocument
    participant Hist as UndoRedoStack (10–200, default 50)
    participant Repo as TierListRepository

    UI->>VM: User action (move, swap, edit, switch layout...)
    VM->>Doc: DeepClone() snapshot
    VM->>Doc: Apply mutation (returns true if changed)
    VM->>Hist: Push(pre-mutation snapshot)
    VM->>VM: RebuildAsync() (sync ViewModels & load thumbnails)
    VM-->>UI: LayoutSurfaceInvalidated -> Re-render
    VM->>Repo: ScheduleSave() (100–2000 ms, default 250 ms)
    Repo->>Repo: NormalizeIntegrity() + WriteAtomicJsonAsync()
    VM-->>UI: DocumentSaved -> Update ListsWorkspaceViewModel summary
```

---

## Runtime File Locations

When running on Windows, EzTierList reads and writes the following locations:

| Purpose | Default Path | Notes |
| :--- | :--- | :--- |
| **Configuration** | `%LocalAppData%\ez-tierlist\config.toml` | Created with defaults on first launch; never overwritten if a parse error occurs. |
| **WebView2 Profile** | `%LocalAppData%\ez-tierlist\webview2\` | Persistent browser profile used by the in-app **Web** tab. |
| **Crash Log** | `%LocalAppData%\ez-tierlist\crash.log` | Appends unhandled XAML, `AppDomain`, and unobserved `Task` exceptions with timestamps and HRESULTs. |
| **Data Directory** | `%LocalAppData%\ez-tierlist\data\` | Configurable via `general.data_dir` in `config.toml` (supports environment variables like `%OneDrive%\ez-tierlist`). |
| **Tier Lists** | `<data_dir>\lists\<guid>.json` | One pretty-printed camelCase JSON file per tier list. |
| **Templates** | `<data_dir>\templates\<guid>.json` | One JSON file per template, plus `.seeded-ids.json` tracking built-in seed state. |
| **Managed Assets** | `<data_dir>\assets\<sha256><ext>` | Content-addressed files indexed by `<data_dir>\assets\index.json`. |
| **Start Menu Shortcut** | `%AppData%\Microsoft\Windows\Start Menu\Programs\ez-tierlist.lnk` | Optional; toggled from **Settings → About**. |
| **Updater Temp Files** | `%TEMP%\ez-tierlist-{dl,update,apply}-<guid>` | Temporary download/staging directories and `.cmd` apply script, self-cleaned after update. |

---

Next: **[Build & Release Setup](Build-and-Release-Setup)**
