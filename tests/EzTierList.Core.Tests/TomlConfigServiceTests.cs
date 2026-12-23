using EzTierList.Core.Config;
using EzTierList.Core.Models;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class TomlConfigServiceTests : IDisposable
{
    private readonly string _tempDir;

    public TomlConfigServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ez-tierlist-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void Load_WhenMissing_CreatesDefaultCommentedConfig()
    {
        var configPath = Path.Combine(_tempDir, "config.toml");
        var service = new TomlConfigService(configPath);

        var result = service.Load();

        Assert.False(result.IsFallback);
        Assert.Null(result.WarningMessage);
        Assert.True(File.Exists(configPath));
        Assert.Equal("system", result.Config.Appearance.Theme);
        Assert.Equal("medium", result.Config.Appearance.TileSize);
        Assert.Equal(6, result.Config.DefaultTiers.Count);

        var text = File.ReadAllText(configPath);
        Assert.Contains("[general]", text);
        Assert.Contains("[appearance]", text);
        Assert.Contains("[window]", text);
        Assert.Contains("data_dir", text);
        Assert.Contains("[[default_tiers]]", text);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsAllSettings()
    {
        var configPath = Path.Combine(_tempDir, "config.toml");
        var service = new TomlConfigService(configPath);

        var config = AppConfig.CreateDefault();
        config.General.DataDir = @"C:\Custom\TierLists";
        config.General.ConfirmDelete = false;
        config.General.OpenLastListOnStartup = false;
        config.General.LastOpenedListId = "12345678-1234-1234-1234-1234567890ab";
        config.Appearance.Theme = "dark";
        config.Appearance.TileSize = "large";
        config.Appearance.ShowItemLabels = false;
        config.Appearance.TierLabelWidth = 128;
        config.Window.Width = 1440;
        config.Window.Height = 900;
        config.Window.SidebarExpanded = false;
        config.DefaultTiers =
        [
            new TierDefinition { Name = "Top", Color = "#FF0000" },
            new TierDefinition { Name = "Low", Color = "#0000FF" }
        ];

        service.Save(config);
        var loaded = service.Load();

        Assert.False(loaded.IsFallback);
        Assert.Equal(@"C:\Custom\TierLists", loaded.Config.General.DataDir);
        Assert.False(loaded.Config.General.ConfirmDelete);
        Assert.False(loaded.Config.General.OpenLastListOnStartup);
        Assert.Equal("12345678-1234-1234-1234-1234567890ab", loaded.Config.General.LastOpenedListId);
        Assert.Equal("dark", loaded.Config.Appearance.Theme);
        Assert.Equal("large", loaded.Config.Appearance.TileSize);
        Assert.False(loaded.Config.Appearance.ShowItemLabels);
        Assert.Equal(128, loaded.Config.Appearance.TierLabelWidth);
        Assert.Equal(1440, loaded.Config.Window.Width);
        Assert.Equal(900, loaded.Config.Window.Height);
        Assert.False(loaded.Config.Window.SidebarExpanded);
        Assert.Equal(2, loaded.Config.DefaultTiers.Count);
        Assert.Equal("Top", loaded.Config.DefaultTiers[0].Name);
        Assert.Equal("#FF0000", loaded.Config.DefaultTiers[0].Color);
    }

    [Fact]
    public void Load_WhenMalformed_ReturnsFallbackWithoutOverwritingFile()
    {
        var configPath = Path.Combine(_tempDir, "config.toml");
        const string brokenToml = "[general\nbroken = == syntax";
        File.WriteAllText(configPath, brokenToml);

        var service = new TomlConfigService(configPath);
        var result = service.Load();

        Assert.True(result.IsFallback);
        Assert.NotNull(result.WarningMessage);
        Assert.Equal(brokenToml, File.ReadAllText(configPath));
    }

    [Fact]
    public void ResolveDataDirectory_UsesDefaultOrExpandedCustomPath()
    {
        var configPath = Path.Combine(_tempDir, "config.toml");
        var service = new TomlConfigService(configPath);
        var config = AppConfig.CreateDefault();

        var defaultDir = service.ResolveDataDirectory(config);
        Assert.Equal(Path.Combine(_tempDir, "data"), defaultDir);

        var customDir = Path.Combine(_tempDir, "my-custom-data");
        config.General.DataDir = customDir;
        Assert.Equal(customDir, service.ResolveDataDirectory(config));
    }
}
