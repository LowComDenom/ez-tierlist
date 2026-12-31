# EzTierList Wiki

Welcome to the **EzTierList** developer and architecture wiki.

**EzTierList** (`LowComDenom/ez-tierlist`) is a standalone, unpackaged Windows desktop application built with **.NET 10** and **WinUI 3 (Windows App SDK 2.7.2)** for creating, organizing, and sharing tier lists, rankings, matrices, brackets, and continuous charts.

---

## Key Highlights

- **Native Windows 11 UI (WinUI 3)** — Mica backdrop, custom extended title bar, Light/Dark/System themes, and per-monitor DPI awareness (`PerMonitorV2`).
- **8 Switchable Layouts** — *Classic*, *Pyramid*, *Grid*, *Ranked List*, *Alignment Chart*, *Bracket* (4/8/16 entrants), *Spectrum* (1D), and *Quadrant Chart* (2D) with non-destructive live switching.
- **Content-Addressed Local Asset Store** — Attach local images, arbitrary files (PDFs, audio, docs, etc.), or drag-and-drop images directly from a web browser; deduplicated on disk via SHA-256 with optional custom cover thumbnails.
- **Reusable Templates** — 11 built-in seed templates spanning all 8 layouts, full custom template authoring, and save-from-list (structure only or with starter item pools).
- **Portable `.zip` Bundles** — Schema-versioned archives (`tierList`, `template`, and `batch`) with Zip-Slip protection, asset deduplication, and fresh GUID assignment on import.
- **Free-Moving Canvas & PNG Export** — Smooth zooming (50%–200%), right-click panning, per-item corner drag resizing (48–320 px), Focus Mode, and auto-cropped `RenderTargetBitmap` PNG export.
- **TOML Configuration & Self-Updating** — Human-editable `%LocalAppData%\ez-tierlist\config.toml` with safe parse fallback, Start Menu `.lnk` integration, and an in-app GitHub Releases updater with SHA-256 verification.
- **Single-File Standalone Distribution** — Publishes to a single self-contained `EzTierList.App.exe` bundling .NET 10, Windows App SDK, compiled `.xbf` views, and `.pri` resources.

---

## High-Level Architecture

```mermaid
flowchart TB
    subgraph App["EzTierList.App (WinUI 3 / .NET 10 Windows)"]
        Views["Views & Controls<br/>MainWindow · ListsWorkspacePage · TemplatesPage<br/>TierListEditorControl · LayoutSurface · Dialogs"]
        VMs["ViewModels (CommunityToolkit.Mvvm)<br/>TierListEditorViewModel · ListsWorkspaceViewModel<br/>TemplatesViewModel · SettingsViewModel"]
        AppSvc["App Services<br/>AppServices · AssetVisualService<br/>FilePickerService · ShellLauncherService"]
    end

    subgraph Core["EzTierList.Core (Pure .NET 10 Library)"]
        Models["Domain Models<br/>TierListDocument · TierTemplate · LayoutOptions<br/>LayoutMetadata · LibraryQuery"]
        Config["TomlConfigService<br/>(Tomlyn)"]
        Storage["Storage & Integrations<br/>TierListRepository · TemplateRepository · AssetStore<br/>BundleArchiveService · WebImageHelper<br/>GitHubReleaseUpdater · StartMenuShortcutService"]
    end

    subgraph Disk["Local Storage & External"]
        Toml["%LocalAppData%\ez-tierlist\config.toml"]
        Data["Data Directory<br/>lists/*.json · templates/*.json · assets/"]
        Zip["Portable .zip Bundles & PNG Exports"]
        GitHub["GitHub Releases API"]
    end

    Views --> VMs
    Views --> AppSvc
    VMs --> AppSvc
    VMs --> Models
    AppSvc --> Config
    AppSvc --> Storage
    Config --> Toml
    Storage --> Data
    Storage --> Zip
    Storage --> GitHub
```