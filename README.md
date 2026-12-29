*Developed using Gemini Neon Orchestrator*

# EzTierList
A Windows desktop application for creating, organizing, and sharing tier lists.

![Tier list screen](/screenshots/tier-list.png)

## Features

- **WinUI 3 UI** — Native Windows 11 styling with Mica backdrop and light/dark/system themes.
- **8 Layouts** — *Classic*, *Pyramid*, *Grid*, *Ranked List*, *Alignment Chart*, *Bracket* (4/8/16), *Spectrum*, and *Quadrant Chart*, with live layout switching.
- **Library & Batch Actions** — Card grids for **All Lists** and **Templates** with custom icons, search, 5 sort modes, and **Select** mode for batch duplicate, delete, and export.
- **Local Asset Store** — Attach images or any file via picker or drag-and-drop; stored with SHA-256 deduplication and optional custom cover thumbnails.
- **Reusable Templates** — Built-in templates for all layouts, custom template editing, and save-from-list (structure only or with starter items).
- **Portable `.zip` Bundles** — Export and import single lists, templates, or multi-item batches with schema validation and deduplicated assets.
- **TOML Configuration** — `%LocalAppData%\ez-tierlist\config.toml` with live reload and safe fallback on syntax errors.

## Quick Start

1. Build and run the app (or launch the standalone published `EzTierList.App.exe`).
2. Try importing the included showcase bundle, **`example-tierlist-export.zip`**, via **Import .zip** on the **Lists** or **Templates** page. It is a `batch` bundle exercising all 8 layouts, 2 reusable templates with starter pools, categories, custom icons, image assets (PNG & BMP), non-image attachments with extension badges, a custom PDF cover thumbnail, SHA-256 deduplication across lists/tiers/templates, item & tier aspect ratios, custom thumbnail sizes, empty-label items, optional grid tier labels, text-only items, notes, empty drop-target tiers/ranks, and unranked pool items.

## Configuration (`config.toml`)

On first launch, `ez-tierlist` creates `%LocalAppData%\ez-tierlist\config.toml`:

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
# ... A, B, C, D, F
```

You can edit `config.toml` directly in any text editor and click **Reload config.toml** in **Settings** to apply changes live.

## Portable Bundle Format (`.zip`)

Both tier lists and templates share the same archive layout:

```text
<name>.zip
├── manifest.json       # Schema-versioned JSON ("kind": "tierList" | "template" | "batch")
└── assets/
    └── <sha256><ext>   # Content-addressed files referenced by this bundle
```

Imports validate the manifest schema, enforce path-traversal protection (entries must stay within `assets/`), deduplicate embedded assets into your local `AssetStore`, and assign fresh IDs so re-importing the same bundle never overwrites existing lists or templates.

## Building & Running from Source

### Prerequisites
- Windows 10/11 (x64)
- .NET 10 SDK (or newer)
- Windows SDK `10.0.26100.0`

### Commands

```powershell
# Restore packages
dotnet restore ez-tierlist.sln

# Run core unit tests
dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj

# Build WinUI 3 app (Debug x64)
dotnet build src/EzTierList.App/EzTierList.App.csproj -c Debug -p:Platform=x64

# Publish single-file self-contained executable (Release win-x64)
dotnet publish src/EzTierList.App/EzTierList.App.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64
```

The single-file standalone executable (with all runtimes and UI resources bundled inside) is written to:
`src\EzTierList.App\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\publish\EzTierList.App.exe`

## Repository Layout

```text
ez-tierlist/
├── ez-tierlist.sln
├── example-tierlist-export.zip   # Showcase tier list bundle exercising every feature
├── src/
│   ├── EzTierList.Core/          # Pure .NET 10 domain models, TOML config, AssetStore, ZIP bundling
│   └── EzTierList.App/           # Standalone unpackaged WinUI 3 application
└── tests/
    └── EzTierList.Core.Tests/    # xUnit unit tests for Core
```
