# Build & Release Setup

This page documents prerequisites, NuGet dependencies, MSBuild/WinUI 3 single-file bundling details, local developer commands, and the GitHub Actions release pipeline.

---

## Prerequisites

- **Operating System:** Windows 10 (version 2004 / build `10.0.19041.0` or later) or Windows 11, **x64**
- **.NET SDK:** **.NET 10 SDK** (`10.0.x` or newer)
- **Windows SDK:** `10.0.26100.0` (bundled with .NET 10 Windows workloads / Visual Studio 2022+ Windows Desktop workload)
- **Optional:** Visual Studio 2022 (17.12+) or VS Code with C# Dev Kit

---

## Dependencies & Target Frameworks

| Project | Target Framework | Packages |
| :--- | :--- | :--- |
| **`EzTierList.Core`** | `net10.0` | `Tomlyn` (`2.11.6`) |
| **`EzTierList.App`** | `net10.0-windows10.0.26100.0`<br/>Min platform: `10.0.19041.0` | `CommunityToolkit.Mvvm` (`8.4.2`)<br/>`Microsoft.WindowsAppSDK` (`2.7.2`) |
| **`EzTierList.Core.Tests`** | `net10.0` | `Microsoft.NET.Test.Sdk` (`18.13.0`)<br/>`xunit` (`2.9.3`)<br/>`xunit.runner.visualstudio` (`4.0.2`) |

All three projects enable `<Nullable>enable</Nullable>` and `<ImplicitUsings>enable</ImplicitUsings>`.

---

## WinUI 3 Unpackaged Single-File Build Configuration

`src/EzTierList.App/EzTierList.App.csproj` is carefully configured to produce a **single, zero-dependency, unpackaged Windows executable (`EzTierList.App.exe`)** without requiring MSIX installation or a pre-installed .NET / Windows App SDK runtime.

### Key MSBuild Properties

| Property | Value | Purpose |
| :--- | :--- | :--- |
| `OutputType` | `WinExe` | Suppresses the console window on launch. |
| `Version` | `1.5.2` | Default assembly/informational version (overridden by `-p:Version=$version` in CI). |
| `Platforms` / `RuntimeIdentifier` | `x64` / `win-x64` | Targets 64-bit Windows exclusively. |
| `UseWinUI` | `true` | Enables WinUI 3 XAML compiler (`.xaml` → `.xbf`) and WinRT projections. |
| `WindowsPackageType` | `None` | Runs as an unpackaged desktop app (no MSIX package identity required). |
| `EnableMsixTooling` | `true` | Generates the compiled `.pri` resource index (`EzTierList.App.pri`) and includes it in publish output. |
| `SelfContained` | `true` | Bundles the .NET 10 runtime into the published output. |
| `WindowsAppSDKSelfContained` | `true` | Bundles the Windows App SDK 2.7.2 native runtime (`Microsoft.ui.xaml.dll`, etc.) rather than relying on the machine-wide Windows App Runtime. |
| `PublishSingleFile` | `true` | Packs managed assemblies and bundled content into a single `EzTierList.App.exe`. |
| `IncludeAllContentForSelfExtract` | `true` | Embeds native DLLs, `.pri`, `.xbf`, and content assets so they self-extract on first run. Required by Windows App SDK 2.x for native DLL side-by-side (SxS) redirection. |
| `EnableCompressionInSingleFile` | `true` | Compresses embedded entries inside the single-file bundle to minimize download size. |
| `PublishTrimmed` | `false` | Disables IL trimming (WinUI 3 / reflection-based serialization and WinRT interop are incompatible with trimming here). |
| `NoWarn` | `$(NoWarn);NETSDK1244` | Suppresses the .NET SDK warning about `IncludeAllContentForSelfExtract`, which is intentionally required by Windows App SDK 2.x. |
| `ApplicationIcon` | `Assets\AppIcon.ico` | Embeds the app icon in the Win32 PE header; both `AppIcon.ico` and `AppIcon.png` are also marked `<Content CopyToOutputDirectory="PreserveNewest" />`. |

### Custom MSBuild Target: `IncludeWinUIResourcesInPublish`

Unpackaged single-file WinUI 3 publishes can omit compiled `.xbf` XAML binaries unless they are explicitly added to `ResolvedFileToPublish`. `EzTierList.App.csproj` solves this with a custom target:

```xml
<!-- Ensure compiled .xbf files are included before single-file bundling (EnableMsixTooling already includes .pri) -->
<Target Name="IncludeWinUIResourcesInPublish"
        AfterTargets="ComputeResolvedFilesToPublishList"
        BeforeTargets="_HandleFileConflictsForPublish">
  <ItemGroup>
    <_WinUIXbf Include="$(OutDir)**\*.xbf" Exclude="$(OutDir)publish\**\*.xbf;$(PublishDir)**\*.xbf" />
    <ResolvedFileToPublish Include="@(_WinUIXbf)">
      <RelativePath>%(RecursiveDir)%(Filename)%(Extension)</RelativePath>
      <CopyToPublishDirectory>PreserveNewest</CopyToPublishDirectory>
    </ResolvedFileToPublish>
  </ItemGroup>
</Target>
```

- Runs **after** `ComputeResolvedFilesToPublishList` and **before** `_HandleFileConflictsForPublish`.
- Collects every compiled `.xbf` under `$(OutDir)` (excluding `publish/` folders to prevent recursive self-inclusion) and preserves relative subdirectories (`Views/*.xbf`, `Styles/*.xbf`, `App.xbf`).

### Application Manifest (`src/EzTierList.App/app.manifest`)

- Declares Windows 10 / Windows 11 OS compatibility (`{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}`).
- Enables high-DPI crispness via `<dpiAware>true/PM</dpiAware>` and `<dpiAwareness>PerMonitorV2, PerMonitor</dpiAwareness>`.

---

## Local Development Commands

Run these commands from the repository root in PowerShell:

```powershell
# 1. Restore NuGet packages for the entire solution
dotnet restore ez-tierlist.sln

# 2. Run all Core unit tests
dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj

# 3. Build the WinUI 3 desktop app (Debug x64)
dotnet build src/EzTierList.App/EzTierList.App.csproj -c Debug -p:Platform=x64

# 4. Run the Debug build directly
.\src\EzTierList.App\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\EzTierList.App.exe

# 5. Publish the standalone single-file executable (Release win-x64)
dotnet publish src/EzTierList.App/EzTierList.App.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:Platform=x64 `
  -p:DebugType=none `
  -p:DebugSymbols=false
```

By default, the published executable is written to:

```text
src\EzTierList.App\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\publish\EzTierList.App.exe
```

### Regenerating `example-tierlist-export.zip`

The showcase bundle at the repo root can be regenerated programmatically during a test run by setting `REGEN_EXAMPLE_BUNDLE=1`:

```powershell
$env:REGEN_EXAMPLE_BUNDLE = "1"
dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj --filter ExampleBundle_ImportsCleanlyAndExercisesAllFeatures
Remove-Item Env:REGEN_EXAMPLE_BUNDLE
```

---

## CI/CD Release Pipeline (`.github/workflows/release.yml`)

Pushing a version tag matching `v*` (e.g., `v1.5.2`) or `[0-9]*.*` triggers the **Release** workflow on `windows-latest` with `contents: write` permissions.

```mermaid
flowchart LR
    Tag["Git Push Tag<br/>(v* or 0-9*.*)"] --> Checkout["Checkout & Setup .NET 10"]
    Checkout --> Test["dotnet restore &<br/>dotnet test (Release)"]
    Test --> Publish["dotnet publish<br/>Single-file win-x64<br/>-p:Version=tag"]
    Publish --> Verify["Bundle Integrity Checks<br/>1. Exactly 1 .exe<br/>2. Tail scan for .pri/.xbf/.ico/WinUI DLL"]
    Verify --> Package["Compress-Archive (.zip)<br/>+ SHA-256 (.sha256)"]
    Package --> GHRelease["gh release create / upload<br/>+ example-tierlist-export.zip"]
```

### Step-by-Step Breakdown

1. **Checkout & Setup .NET 10** — Uses `actions/checkout@v7` and `actions/setup-dotnet@v6` (`10.0.x`).
2. **Restore & Test** — Runs `dotnet restore ez-tierlist.sln` followed by `dotnet test tests/EzTierList.Core.Tests/EzTierList.Core.Tests.csproj -c Release --no-restore`. Release fails immediately if any test fails.
3. **Publish Standalone App (`win-x64`)** — Strips any leading `v` from `${{ github.ref_name }}` and passes `-p:Version=$version -p:DebugType=none -p:DebugSymbols=false -o publish/ez-tierlist`.
4. **Single-File Bundle Verification** — Before packaging, the workflow executes two automated guardrails:
   - Verifies that `publish/ez-tierlist` contains **exactly 1 file** named `EzTierList.App.exe` (ensuring no stray loose DLLs or `.pdb` files leaked out of the bundle).
   - Scans the last 512 KB (the single-file bundle manifest tail) of `EzTierList.App.exe` to confirm that all critical WinUI 3 entries are embedded:
     - `EzTierList.App.pri`
     - `App.xbf`
     - `AppIcon.ico`
     - `Microsoft.ui.xaml.dll`
5. **Package Release Zip & Checksum** — Creates:
   - `ez-tierlist-<tag>-win-x64.zip`
   - `ez-tierlist-<tag>-win-x64.zip.sha256` (lowercase hex SHA-256 + two spaces + filename, matching standard `sha256sum` format expected by `GitHubReleaseUpdater.VerifySha256`)
6. **Create or Update GitHub Release** — Uses `gh release view` to check whether a release already exists for the tag:
   - If it exists, uploads all three assets with `--clobber`.
   - Otherwise, runs `gh release create` with `--title $tag --generate-notes`, attaching:
     - `ez-tierlist-<tag>-win-x64.zip`
     - `ez-tierlist-<tag>-win-x64.zip.sha256`
     - `example-tierlist-export.zip`

### Alignment with the In-App Updater

`GitHubReleaseUpdater` in `EzTierList.Core` relies directly on this release asset naming convention:
- Queries `https://api.github.com/repos/LowComDenom/ez-tierlist/releases/latest`.
- Prefers the asset ending with `-win-x64.zip` (falling back to `-win-x64.exe`).
- Looks for a companion checksum asset named `<assetName>.sha256` and verifies the downloaded zip's SHA-256 digest before extracting and staging the update.

---

## Wiki Sync Workflow (`.github/workflows/sync-wiki.yml`)

Documentation lives in the repository under `wiki/` and is automatically mirrored to `https://github.com/LowComDenom/ez-tierlist.wiki.git` via `.github/workflows/sync-wiki.yml`:

- **Triggers:** Pushes to `main` touching `wiki/**` or `.github/workflows/sync-wiki.yml`, plus manual runs via `workflow_dispatch`.
- **Behavior:** Runs on `ubuntu-latest` with `contents: write` and non-cancelling `sync-wiki` concurrency, clones the `.wiki.git` repository using `GITHUB_TOKEN`, mirrors `wiki/` with `rsync -av --delete --exclude='.git'`, and commits/pushes only when changes are detected.
- **One-Time GitHub Prerequisite:** Wikis must be enabled in repository Settings and initialized with at least one placeholder page before the first workflow run so GitHub provisions the `.wiki.git` remote.

---

Next: **[Core Library (`EzTierList.Core`)](Core-Library-Source-Code)**
