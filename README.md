*Developed using Gemini Neon Orchestrator*

# EzTierList

A Windows desktop application for creating, organizing, and sharing tier lists.

![Tier list screen](/screenshots/tier-list.png)

## Quick Start

1. Build and run the app (or grab the latest release).
2. Try importing the included showcase bundle, **`example-tierlist-export.zip`**, via **Import .zip** on the **Lists** or **Templates** page. It is a `batch` bundle exercising all features of the app.

## Configuration (`config.toml`)

On first launch, `ez-tierlist` creates `%LocalAppData%\ez-tierlist\config.toml`:

You can edit `config.toml` directly in any text editor and click **Reload config.toml** in **Settings** to apply changes live.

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

**Check the wiki for more info.**