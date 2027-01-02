# EzTierList Wiki

Welcome to the **EzTierList** developer and architecture wiki.

**EzTierList** (`LowComDenom/ez-tierlist`) is a standalone, unpackaged Windows desktop application built with **.NET 10** and **WinUI 3 (Windows App SDK 2.7.2)** for creating, organizing, and sharing tier lists, rankings, matrices, brackets, and continuous charts.

---

## Key Highlights

- **Native Windows 11 UI (WinUI 3)** — Mica backdrop, custom extended title bar, Light/Dark/System themes, and per-monitor DPI awareness (`PerMonitorV2`).
- **8 Switchable Layouts** — *Classic*, *Pyramid*, *Grid*, *Ranked List*, *Alignment Chart*, *Bracket* (4/8/16 entrants), *Spectrum* (1D), and *Quadrant Chart* (2D) with non-destructive live switching, per-list styled title/subtitle headers, customizable bracket round headers, and label/header visibility toggles.
- **In-App TierMaker Browser & Importer** — Embedded WebView2 browser with a toggleable first-party allowlist network and cosmetic ad blocker, live DOM + `/api/?type=templates-v2` extraction, preview dialog, muted palette option, and parallel image downloads.
- **Content-Addressed Local Asset Store** — Attach local images, arbitrary files (PDFs, audio, docs, etc.), or drag-and-drop images directly from a web browser; deduplicated on disk via SHA-256 with optional custom cover thumbnails, batched index flushes, list/template/unused stats breakdown, and **"Delete list/template & stored items"**.
- **Reusable Templates** — 11 built-in seed templates spanning all 8 layouts, full custom template authoring, and save-from-list (structure only or with starter item pools).
- **Portable `.zip` Bundles** — Schema-versioned archives (`tierList`, `template`, and `batch`) with Zip-Slip protection, smart compression (`NoCompression` for already-compressed images), asset deduplication, and fresh GUID assignment on import.
- **Free-Moving Canvas & PNG Export** — Smooth zooming (50%–200% with configurable default zoom), right-click panning, per-item corner drag resizing (48–320 px), movable/resizable snap-docked or floating Unranked Pool, Focus Mode, and auto-cropped `RenderTargetBitmap` PNG export with optional title/subtitle.
- **TOML Configuration & Self-Updating** — Full two-way parity between **Settings** and `%LocalAppData%\ez-tierlist\config.toml` (including `[editor]`, `[window]`, `[tier_maker]`, and inline `[[default_tiers]]`) with live reload and safe parse fallback, optional startup update check, Start Menu `.lnk` integration, and an in-app SHA-256 verified GitHub Releases updater.
- **Single-File Standalone Distribution** — Publishes to a single self-contained `EzTierList.App.exe` bundling .NET 10, Windows App SDK, compiled `.xbf` views, and `.pri` resources.

---

## High-Level Architecture

```mermaid
flowchart TB
    subgraph App["EzTierList.App (WinUI 3 / .NET 10 Windows)"]
        Views["Views & Controls<br/>MainWindow · ListsWorkspacePage · TemplatesPage<br/>TierMakerBrowserPage · SettingsPage · FaqPage<br/>TierListEditorControl · LayoutSurface<br/>LibraryBrowserControl · Dialogs"]
        VMs["ViewModels (Plain C# Events)<br/>TierListEditorViewModel · ListsWorkspaceViewModel<br/>UndoRedoStack&lt;T&gt;"]
        AppSvc["App Services<br/>AppServices · AssetVisualService · RemoteImageCache<br/>FilePickerService · ShellLauncherService"]
    end

    subgraph Core["EzTierList.Core (Pure .NET 10 Library)"]
        Models["Domain Models<br/>TierListDocument · TierTemplate · LayoutOptions<br/>LayoutMetadata · LibraryQuery"]
        Config["TomlConfigService<br/>(Tomlyn)"]
        Storage["Storage & Integrations<br/>TierListRepository · TemplateRepository · AssetStore<br/>BundleArchiveService · StorageHelpers · WebImageHelper<br/>GitHubReleaseUpdater · StartMenuShortcutService"]
        TierMaker["TierMaker Integration<br/>TierMakerParser · TierMakerAdBlocker<br/>TierMakerClient · TierMakerImporter"]
    end

    subgraph Disk["Local Storage & External"]
        Toml["%LocalAppData%\ez-tierlist\config.toml"]
        WebView["%LocalAppData%\ez-tierlist\webview2\"]
        Data["Data Directory<br/>lists/*.json · templates/*.json · assets/"]
        Zip["Portable .zip Bundles & PNG Exports"]
        GitHub["GitHub Releases API"]
        TM["TierMaker (tiermaker.com)"]
    end

    Views --> VMs
    Views --> AppSvc
    Views --> WebView
    WebView --> TM
    VMs --> AppSvc
    VMs --> Models
    AppSvc --> Config
    AppSvc --> Storage
    AppSvc --> TierMaker
    Config --> Toml
    Storage --> Data
    Storage --> Zip
    Storage --> GitHub
    TierMaker --> TM
```
