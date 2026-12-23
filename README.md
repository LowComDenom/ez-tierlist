*Developed using Gemini Neon Orchestrator*

# ez-tierlist

A Windows desktop application for creating, organizing, saving, and sharing tier lists.

![Tier list screen](/screenshots/tier-list.png)

## Features

- **Minimalist WinUI 3 Interface** — Native Windows 11 styling with Mica backdrop, extended title bar, light/dark/system theme support, and custom application icon.
- **All Lists Grid & Interactive Editor** — Switch seamlessly between a card-based **All Lists** overview grid (showing tier color previews, descriptions, counts, and timestamps) and the full drag-and-drop tier list editor with 50-step Undo/Redo (`Ctrl+Z` / `Ctrl+Y`).
- **Managed Local Asset Library** — Attach images (`.png`, `.jpg`, `.jpeg`, `.webp`, `.bmp`, `.gif`, `.ico`) or arbitrary files (`.pdf`, `.md`, `.toml`, `.txt`, `.csv`, etc.) via file picker or drag-and-drop from Windows Explorer. Assets are copied into a **SHA-256 deduplicated** local store so moving or deleting original files never breaks a list. Double-click any tile with an attached file to open it in its default Windows app, and optionally assign custom cover images to non-image files.
- **Reusable Templates** — Built-in minimalist seeds (*Classic S–F*, *Compact S–D*, *Priority Matrix*, *5-Star Scale*) plus full custom template creation and editing. Save any tier list as a template (tier structure only, or including items as an unranked starter pool).
- **Portable `.zip` Export & Import** — Export and import both tier lists and templates as self-contained `.zip` bundles containing a schema-versioned `manifest.json` and an `assets/` folder with only the referenced files.
- **TOML Configuration** — Human-editable configuration stored at `%LocalAppData%\ez-tierlist\config.toml`, with in-app **Open** and **Reload** controls and safe fallback if a hand-edited file contains syntax errors.

## Quick Start

1. Build and run the app (or launch the standalone published `EzTierList.App.exe`).
2. Try importing the included showcase bundle, **`example-tierlist-export.zip`**, via **Import .zip** on the **Lists** or **Templates** page. It exercises image assets (PNG & BMP), non-image attachments with extension badges, a custom PDF cover thumbnail, SHA-256 deduplication across tiers, text-only items, notes, an empty drop-target tier, and unranked pool items.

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
├── manifest.json       # Schema-versioned JSON ("kind": "tierList" | "template")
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

# Publish standalone self-contained executable (Release win-x64)
dotnet publish src/EzTierList.App/EzTierList.App.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64
```

The standalone executable is written to:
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
