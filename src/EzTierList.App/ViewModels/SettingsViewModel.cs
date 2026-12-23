using CommunityToolkit.Mvvm.ComponentModel;
using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private bool _loading;

    public string ConfigFilePath => _services.ConfigService.ConfigFilePath;

    [ObservableProperty]
    public partial string EffectiveDataDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DataDirOverride { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SelectedThemeIndex { get; set; }

    [ObservableProperty]
    public partial int SelectedTileSizeIndex { get; set; } = 1;

    [ObservableProperty]
    public partial bool ShowItemLabels { get; set; } = true;

    [ObservableProperty]
    public partial double TierLabelWidth { get; set; } = 96;

    [ObservableProperty]
    public partial bool ConfirmDelete { get; set; } = true;

    [ObservableProperty]
    public partial bool OpenLastListOnStartup { get; set; } = true;

    [ObservableProperty]
    public partial string ConfigWarning { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StorageStatsText { get; set; } = string.Empty;

    public SettingsViewModel(AppServices services)
    {
        _services = services;
        LoadFromConfig();
    }

    public void LoadFromConfig()
    {
        _loading = true;
        try
        {
            var cfg = _services.Config;
            DataDirOverride = cfg.General.DataDir;
            EffectiveDataDirectory = _services.DataDirectory;
            ConfirmDelete = cfg.General.ConfirmDelete;
            OpenLastListOnStartup = cfg.General.OpenLastListOnStartup;
            ShowItemLabels = cfg.Appearance.ShowItemLabels;
            TierLabelWidth = cfg.Appearance.TierLabelWidth;
            ConfigWarning = _services.LastConfigWarning ?? string.Empty;

            SelectedThemeIndex = cfg.Appearance.Theme switch
            {
                "light" => 1,
                "dark" => 2,
                _ => 0
            };

            SelectedTileSizeIndex = cfg.GetTileSizeEnum() switch
            {
                TileSize.Compact => 0,
                TileSize.Large => 2,
                _ => 1
            };

            RefreshStorageStats();
        }
        finally
        {
            _loading = false;
        }
    }

    public void RefreshStorageStats()
    {
        var records = _services.AssetStore.ListAllRecords();
        var totalBytes = records.Sum(r => r.SizeBytes);
        var mb = totalBytes / (1024.0 * 1024.0);
        StorageStatsText = $"{records.Count} managed asset(s) · {mb:F2} MB";
    }

    partial void OnSelectedThemeIndexChanged(int value) => ApplyAndSave();
    partial void OnSelectedTileSizeIndexChanged(int value) => ApplyAndSave();
    partial void OnShowItemLabelsChanged(bool value) => ApplyAndSave();
    partial void OnTierLabelWidthChanged(double value) => ApplyAndSave();
    partial void OnConfirmDeleteChanged(bool value) => ApplyAndSave();
    partial void OnOpenLastListOnStartupChanged(bool value) => ApplyAndSave();

    public async Task ApplyDataDirAsync(string newDataDir)
    {
        DataDirOverride = newDataDir;
        _services.Config.General.DataDir = newDataDir.Trim();
        await _services.SaveConfigAndReloadStorageIfChangedAsync();
        EffectiveDataDirectory = _services.DataDirectory;
        ConfigWarning = string.Empty;
        RefreshStorageStats();
        _services.Notify("Data folder updated", $"Active data directory: {EffectiveDataDirectory}", InfoBarSeverity.Success);
    }

    public void OpenConfigFile()
    {
        if (!_services.ShellLauncher.OpenFile(ConfigFilePath, out var error) && error is not null)
        {
            _services.Notify("Cannot open config.toml", error, InfoBarSeverity.Warning);
        }
    }

    public void OpenDataFolder()
    {
        if (!_services.ShellLauncher.OpenFolder(_services.DataDirectory, out var error) && error is not null)
        {
            _services.Notify("Cannot open data folder", error, InfoBarSeverity.Warning);
        }
    }

    public async Task ReloadConfigFromDiskAsync()
    {
        await _services.ReloadConfigAsync();
        LoadFromConfig();
        if (_services.IsConfigFallback && _services.LastConfigWarning is not null)
        {
            _services.Notify("config.toml warning", _services.LastConfigWarning, InfoBarSeverity.Warning);
        }
        else
        {
            _services.Notify("Settings reloaded", "Applied latest changes from config.toml.", InfoBarSeverity.Success);
        }
    }

    public async Task CleanOrphanedAssetsAsync()
    {
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lists = await _services.TierListRepository.GetAllAsync();
        foreach (var list in lists)
        {
            referenced.UnionWith(list.GetReferencedAssetIds());
        }

        var templates = await _services.TemplateRepository.ListAsync();
        foreach (var template in templates)
        {
            referenced.UnionWith(template.GetReferencedAssetIds());
        }

        var (removedCount, bytesReclaimed) = await _services.AssetStore.CleanupOrphanedAssetsAsync(referenced);
        RefreshStorageStats();

        var mb = bytesReclaimed / (1024.0 * 1024.0);
        _services.Notify(
            "Cleanup complete",
            removedCount > 0
                ? $"Removed {removedCount} unused asset(s) ({mb:F2} MB reclaimed)."
                : "No unused assets found.",
            InfoBarSeverity.Success);
    }

    private void ApplyAndSave()
    {
        if (_loading)
        {
            return;
        }

        var cfg = _services.Config;
        cfg.General.ConfirmDelete = ConfirmDelete;
        cfg.General.OpenLastListOnStartup = OpenLastListOnStartup;
        cfg.Appearance.ShowItemLabels = ShowItemLabels;
        cfg.Appearance.TierLabelWidth = (int)Math.Round(TierLabelWidth);
        cfg.Appearance.Theme = SelectedThemeIndex switch
        {
            1 => "light",
            2 => "dark",
            _ => "system"
        };
        cfg.SetTileSizeEnum(SelectedTileSizeIndex switch
        {
            0 => TileSize.Compact,
            2 => TileSize.Large,
            _ => TileSize.Medium
        });

        _services.SaveConfig();
    }
}
