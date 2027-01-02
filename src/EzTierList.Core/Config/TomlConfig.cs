using Tomlyn;

namespace EzTierList.Core.Config;

public sealed class AppConfig {
    public GeneralConfig General { get; set; } = new(); public AppearanceConfig Appearance { get; set; } = new();
    public WindowConfig Window { get; set; } = new(); public List<TierDefinition> DefaultTiers { get; set; } = [];

    public static AppConfig CreateDefault() => new() { DefaultTiers = TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Classic) };
    public TileSize GetTileSizeEnum() => Appearance.TileSize?.ToLowerInvariant() switch { "compact" => TileSize.Compact, "large" => TileSize.Large, _ => TileSize.Medium };
    public void SetTileSizeEnum(TileSize size) => Appearance.TileSize = size.ToString().ToLowerInvariant();

    public void Normalize() {
        General ??= new(); Appearance ??= new(); Window ??= new(); DefaultTiers ??= [];
        General.DataDir ??= ""; General.LastOpenedListId ??= "";
        Appearance.Theme = Appearance.Theme?.Trim().ToLowerInvariant() is ("light" or "dark") and var th ? th : "system";
        Appearance.TileSize = Appearance.TileSize?.Trim().ToLowerInvariant() is ("compact" or "large") and var ts ? ts : "medium";
        Appearance.TierLabelWidth = Math.Clamp(Appearance.TierLabelWidth, 56, 220);
        Window.Width = Math.Clamp(Window.Width, 400, 7680); Window.Height = Math.Clamp(Window.Height, 300, 4320);
        Window.PoolDock = Window.PoolDock?.Trim().ToLowerInvariant() is ("bottom" or "top" or "left" or "right" or "float") and var pd ? pd : "bottom";
        Window.PoolWidth = Math.Clamp(Window.PoolWidth, 240, 2400); Window.PoolHeight = Math.Clamp(Window.PoolHeight, 112, 1600);
        DefaultTiers = DefaultTiers.Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Name)).Select(t => new TierDefinition { Name = t.Name.Trim(), Color = string.IsNullOrWhiteSpace(t.Color) ? "#8A8F98" : t.Color.Trim() }).ToList();
        if (DefaultTiers.Count == 0) DefaultTiers = CreateDefault().DefaultTiers;
    }
}

public sealed class GeneralConfig { public string DataDir { get; set; } = ""; public bool ConfirmDelete { get; set; } = true; public bool OpenLastListOnStartup { get; set; } = true; public string LastOpenedListId { get; set; } = ""; }
public sealed class AppearanceConfig { public string Theme { get; set; } = "system"; public string TileSize { get; set; } = "medium"; public bool ShowItemLabels { get; set; } = true; public int TierLabelWidth { get; set; } = 96; }
public sealed class WindowConfig {
    public int Width { get; set; } = 1280; public int Height { get; set; } = 820; public bool SidebarExpanded { get; set; } = true;
    public string PoolDock { get; set; } = "bottom"; public int PoolWidth { get; set; } = 360; public int PoolHeight { get; set; } = 168;
    public int PoolX { get; set; } = -1; public int PoolY { get; set; } = -1;
}
public sealed class ConfigLoadResult { public required AppConfig Config { get; init; } public string? WarningMessage { get; init; } public bool IsFallback { get; init; } }

public sealed class TomlConfigService(string? configFilePath = null) {
    private const string Header = "# ez-tierlist configuration\n# Leave data_dir empty to use %LocalAppData%\\ez-tierlist\\data.\n# theme: \"system\" | \"light\" | \"dark\"\n# tile_size: \"compact\" | \"medium\" | \"large\"\n\n";
    private static readonly TomlSerializerOptions Opts = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, PropertyNameCaseInsensitive = true, BlankLineBeforeTableHeaders = true };
    public string ConfigFilePath { get; } = !string.IsNullOrWhiteSpace(configFilePath) ? Path.GetFullPath(configFilePath) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ez-tierlist", "config.toml");

    public ConfigLoadResult Load() {
        if (!File.Exists(ConfigFilePath)) { var def = AppConfig.CreateDefault(); Save(def); return new() { Config = def }; }
        try {
            var parsed = TomlSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigFilePath, Encoding.UTF8), Opts);
            if (parsed is null) return Fallback("config.toml was empty or could not be parsed. Using defaults without modifying your file.");
            parsed.Normalize(); return new() { Config = parsed };
        }
        catch (Exception ex) { return Fallback($"Failed to parse config.toml ({ex.Message}). Using defaults without modifying your file."); }
    }

    public void Save(AppConfig config) {
        ArgumentNullException.ThrowIfNull(config); config.Normalize();
        var text = Header + TomlSerializer.Serialize(config, Opts);
        FileOps.WriteAtomicText(ConfigFilePath, text.EndsWith('\n') ? text : text + Environment.NewLine);
    }

    public string ResolveDataDirectory(AppConfig config) {
        ArgumentNullException.ThrowIfNull(config);
        return !string.IsNullOrWhiteSpace(config.General?.DataDir)
            ? Path.GetFullPath(Environment.ExpandEnvironmentVariables(config.General.DataDir.Trim()))
            : Path.Combine(Path.GetDirectoryName(ConfigFilePath) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ez-tierlist"), "data");
    }
    private static ConfigLoadResult Fallback(string msg) => new() { Config = AppConfig.CreateDefault(), WarningMessage = msg, IsFallback = true };
}
