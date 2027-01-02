*Developed using Gemini Neon Orchestrator*

# EzTierList

A Windows desktop application for creating, organizing, and sharing tier lists.

![Tier list screen](/screenshots/tier-list.png)

## Quick Start

1. Build and run the app (or grab the latest release).
2. Import **`example-tierlist-export.zip`** via **Import .zip** on **Lists** or **Templates**, or browse and import community templates in-app via the **TierMaker** tab.

## Configuration (`config.toml`)

On first launch, `ez-tierlist` creates `%LocalAppData%\ez-tierlist\config.toml`. Every preference—appearance, editor defaults, default tiers, window and unranked pool layout, TierMaker options, and behavior—has full parity between **Settings** and `config.toml`. Edit the file directly and click **Reload config.toml** in **Settings** to apply changes live.

## Building & Running from Source

### Prerequisites

- Windows 10/11 (x64)
- .NET 10 SDK (or newer)
- Windows SDK `10.0.26100.0`
- Microsoft Edge WebView2 Runtime (built into Windows 11; used by the in-app TierMaker browser)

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
├── wiki/                         # Documentation source synced to the GitHub Wiki
├── src/
│   ├── EzTierList.Core/          # Pure .NET 10 models, TOML config, AssetStore, ZIP bundling, TierMaker
│   └── EzTierList.App/           # Standalone unpackaged WinUI 3 + WebView2 application
└── tests/
    └── EzTierList.Core.Tests/    # xUnit unit tests for Core
```

**Check [the wiki](https://github.com/LowComDenom/ez-tierlist/wiki) for more info.**
