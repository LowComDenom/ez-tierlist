using System.Text;
using System.Text.Json;
using EzTierList.Core.Models;
using Tomlyn;

namespace EzTierList.Core.Config;

public sealed class AppConfig
{
    public GeneralConfig General { get; set; } = new();
    public AppearanceConfig Appearance { get; set; } = new();
    public WindowConfig Window { get; set; } = new();
    public List<TierDefinition> DefaultTiers { get; set; } = [];

    public static AppConfig CreateDefault() => new()
    {
        DefaultTiers =
        [
            new() { Name = "S", Color = "#E06C75" }, new() { Name = "A", Color = "#E59A6B" },
            new() { Name = "B", Color = "#E5C07B" }, new() { Name = "C", Color = "#98C379" },
            new() { Name = "D", Color = "#61AFEF" }, new() { Name = "F", Color = "#8A8F98" }
        ]
    };

    public void Normalize()
    {
        General ??= new(); Appearance ??= new(); Window ??= new(); DefaultTiers ??= [];
        General.DataDir ??= ""; General.LastOpenedListId ??= "";
        Appearance.Theme = Appearance.Theme?.Trim().ToLowerInvariant() is "light" or "dark" ? Appearance.Theme.Trim().ToLowerInvariant() : "system";
        Appearance.TileSize = Appearance.TileSize?.Trim().ToLowerInvariant() is "compact" or "large" ? Appearance.TileSize.Trim().ToLowerInvariant() : "medium";
        Appearance.TierLabelWidth = Math.Clamp(Appearance.TierLabelWidth, 56, 220);
        Window.Width = Math.Clamp(Window.Width, 400, 7680);
        Window.Height = Math.Clamp(Window.Height, 300, 4320);
        DefaultTiers = DefaultTiers.Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Name))
            .Select(t => new TierDefinition { Name = t.Name.Trim(), Color = string.IsNullOrWhiteSpace(t.Color) ? "#8A8F98" : t.Color.Trim() }).ToList();
        if (DefaultTiers.Count == 0) DefaultTiers = CreateDefault().DefaultTiers;
    }

    public TileSize GetTileSizeEnum() => Appearance.TileSize?.ToLowerInvariant() switch
        { "compact" => TileSize.Compact, "large" => TileSize.Large, _ => TileSize.Medium };
    public void SetTileSizeEnum(TileSize size) => Appearance.TileSize = size.ToString().ToLowerInvariant();
}

public sealed class GeneralConfig
{
    public string DataDir { get; set; } = "";
    public bool ConfirmDelete { get; set; } = true;
    public bool OpenLastListOnStartup { get; set; } = true;
    public bool IncludeTitleInPngExport { get; set; }
    public string LastOpenedListId { get; set; } = "";
}

public sealed class AppearanceConfig
{
    public string Theme { get; set; } = "system";
    public string TileSize { get; set; } = "medium";
    public bool ShowItemLabels { get; set; } = true;
    public int TierLabelWidth { get; set; } = 96;
}

public sealed class WindowConfig
{
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 820;
    public bool SidebarExpanded { get; set; } = true;
}

public sealed class ConfigLoadResult
{
    public required AppConfig Config { get; init; }
    public string? WarningMessage { get; init; }
    public bool IsFallback { get; init; }
}

public sealed class TomlConfigService
{
    private const string Header =
        "# ez-tierlist configuration\n# Leave data_dir empty to use %LocalAppData%\\ez-tierlist\\data.\n# theme: \"system\" | \"light\" | \"dark\"\n# tile_size: \"compact\" | \"medium\" | \"large\"\n\n";

    private static readonly TomlSerializerOptions Opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        BlankLineBeforeTableHeaders = true
    };

    private readonly object _saveLock = new();
    public string ConfigFilePath { get; }

    public TomlConfigService(string? configFilePath = null) => ConfigFilePath = !string.IsNullOrWhiteSpace(configFilePath)
        ? Path.GetFullPath(configFilePath)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ez-tierlist", "config.toml");

    public ConfigLoadResult Load()
    {
        if (!File.Exists(ConfigFilePath))
        {
            var def = AppConfig.CreateDefault();
            Save(def);
            return new() { Config = def };
        }
        try
        {
            var parsed = TomlSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigFilePath, Encoding.UTF8), Opts);
            if (parsed is null) return Fallback("config.toml was empty or could not be parsed. Using defaults without modifying your file.");
            parsed.Normalize();
            return new() { Config = parsed };
        }
        catch (Exception ex) { return Fallback($"Failed to parse config.toml ({ex.Message}). Using defaults without modifying your file."); }
    }

    private static ConfigLoadResult Fallback(string msg) => new() { Config = AppConfig.CreateDefault(), WarningMessage = msg, IsFallback = true };

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Normalize();
        var text = Header + TomlSerializer.Serialize(config, Opts);
        if (!text.EndsWith('\n')) text += Environment.NewLine;
        lock (_saveLock)
        {
            if (Path.GetDirectoryName(ConfigFilePath) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
            var tmp = $"{ConfigFilePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                for (var attempt = 0; ; attempt++)
                {
                    try { File.Move(tmp, ConfigFilePath, overwrite: true); break; }
                    catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 3) { Thread.Sleep(25 * (attempt + 1)); }
                }
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
    }

    public string ResolveDataDirectory(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (!string.IsNullOrWhiteSpace(config.General?.DataDir))
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(config.General.DataDir.Trim()));
        return Path.Combine(Path.GetDirectoryName(ConfigFilePath) ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ez-tierlist"), "data");
    }
}
