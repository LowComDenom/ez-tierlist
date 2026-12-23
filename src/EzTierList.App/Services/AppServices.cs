using EzTierList.Core.Config;
using EzTierList.Core.Storage;
using Microsoft.UI.Xaml;

namespace EzTierList.App.Services;

public sealed class AppServices
{
    public TomlConfigService ConfigService { get; }
    public AppConfig Config { get; private set; } = AppConfig.CreateDefault();
    public string DataDirectory { get; private set; } = string.Empty;
    public string? LastConfigWarning { get; private set; }
    public bool IsConfigFallback { get; private set; }

    public AssetStore AssetStore { get; private set; } = null!;
    public TierListRepository TierListRepository { get; private set; } = null!;
    public TemplateRepository TemplateRepository { get; private set; } = null!;
    public BundleArchiveService BundleService { get; private set; } = null!;

    public FilePickerService FilePicker { get; } = new();
    public ShellLauncherService ShellLauncher { get; } = new();
    public AssetVisualService AssetVisuals { get; private set; } = null!;

    public event EventHandler? ConfigChanged;
    public event EventHandler<(string Title, string Message, Microsoft.UI.Xaml.Controls.InfoBarSeverity Severity)>? NotificationRequested;

    public AppServices()
    {
        ConfigService = new TomlConfigService();
    }

    public async Task InitializeAsync()
    {
        var loadResult = ConfigService.Load();
        Config = loadResult.Config;
        LastConfigWarning = loadResult.WarningMessage;
        IsConfigFallback = loadResult.IsFallback;

        RebuildStorageServices();
        await AssetStore.InitializeAsync();
        await TemplateRepository.EnsureSeedTemplatesAsync();
    }

    public async Task ReloadConfigAsync()
    {
        var previousDataDir = DataDirectory;
        var loadResult = ConfigService.Load();
        Config = loadResult.Config;
        LastConfigWarning = loadResult.WarningMessage;
        IsConfigFallback = loadResult.IsFallback;

        var newDataDir = ConfigService.ResolveDataDirectory(Config);
        if (!string.Equals(previousDataDir, newDataDir, StringComparison.OrdinalIgnoreCase))
        {
            RebuildStorageServices();
            await AssetStore.InitializeAsync();
            await TemplateRepository.EnsureSeedTemplatesAsync();
        }

        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SaveConfig()
    {
        if (IsConfigFallback)
        {
            // Do not silently clobber a broken hand-edited config.toml on window resize / minor updates.
            return;
        }

        ConfigService.Save(Config);
        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SaveConfigAndReloadStorageIfChangedAsync()
    {
        var previousDataDir = DataDirectory;
        IsConfigFallback = false;
        LastConfigWarning = null;
        ConfigService.Save(Config);

        var newDataDir = ConfigService.ResolveDataDirectory(Config);
        if (!string.Equals(previousDataDir, newDataDir, StringComparison.OrdinalIgnoreCase))
        {
            RebuildStorageServices();
            await AssetStore.InitializeAsync();
            await TemplateRepository.EnsureSeedTemplatesAsync();
        }

        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Notify(string title, string message, Microsoft.UI.Xaml.Controls.InfoBarSeverity severity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational)
    {
        NotificationRequested?.Invoke(this, (title, message, severity));
    }

    public ElementTheme GetRequestedTheme() => Config.Appearance.Theme switch
    {
        "light" => ElementTheme.Light,
        "dark" => ElementTheme.Dark,
        _ => ElementTheme.Default
    };

    private void RebuildStorageServices()
    {
        DataDirectory = ConfigService.ResolveDataDirectory(Config);
        Directory.CreateDirectory(DataDirectory);

        AssetStore = new AssetStore(DataDirectory);
        TierListRepository = new TierListRepository(DataDirectory);
        TemplateRepository = new TemplateRepository(DataDirectory);
        BundleService = new BundleArchiveService(AssetStore);

        if (AssetVisuals is null)
        {
            AssetVisuals = new AssetVisualService(AssetStore);
        }
        else
        {
            AssetVisuals.UpdateAssetStore(AssetStore);
        }
    }
}
