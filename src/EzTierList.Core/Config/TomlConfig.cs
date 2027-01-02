using Tomlyn;

namespace EzTierList.Core.Config;

public sealed class AppConfig {
    public GeneralConfig General { get; set; } = new(); public AppearanceConfig Appearance { get; set; } = new();
    public EditorConfig Editor { get; set; } = new(); public WindowConfig Window { get; set; } = new();
    public TierMakerConfig TierMaker { get; set; } = new(); public List<TierDefinition> DefaultTiers { get; set; } = [];

    public static AppConfig CreateDefault() => new() { DefaultTiers = TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Classic) };

    public TileSize GetTileSizeEnum() => Appearance.TileSize?.Trim().ToLowerInvariant() switch { "compact" => TileSize.Compact, "large" => TileSize.Large, _ => TileSize.Medium };
    public void SetTileSizeEnum(TileSize size) => Appearance.TileSize = size.ToString().ToLowerInvariant();

    public TierListLayout GetDefaultLayoutEnum() => Editor.DefaultLayout?.Trim().ToLowerInvariant() switch {
        "pyramid" => TierListLayout.Pyramid, "grid" => TierListLayout.Grid, "ranked_list" => TierListLayout.RankedList,
        "alignment_chart" => TierListLayout.AlignmentChart, "bracket" => TierListLayout.Bracket,
        "spectrum" => TierListLayout.Spectrum, "quadrant_chart" => TierListLayout.QuadrantChart, _ => TierListLayout.Classic
    };
    public void SetDefaultLayoutEnum(TierListLayout layout) => Editor.DefaultLayout = layout switch {
        TierListLayout.Pyramid => "pyramid", TierListLayout.Grid => "grid", TierListLayout.RankedList => "ranked_list",
        TierListLayout.AlignmentChart => "alignment_chart", TierListLayout.Bracket => "bracket",
        TierListLayout.Spectrum => "spectrum", TierListLayout.QuadrantChart => "quadrant_chart", _ => "classic"
    };

    public AspectRatioPreset GetDefaultAspectRatioEnum() => Editor.DefaultAspectRatio?.Trim().ToLowerInvariant() switch {
        "square" => AspectRatioPreset.Square, "portrait" => AspectRatioPreset.Portrait, "poster" => AspectRatioPreset.Poster,
        "landscape" => AspectRatioPreset.Landscape, "wide" => AspectRatioPreset.Wide, _ => AspectRatioPreset.Auto
    };
    public void SetDefaultAspectRatioEnum(AspectRatioPreset preset) => Editor.DefaultAspectRatio = preset switch {
        AspectRatioPreset.Square => "square", AspectRatioPreset.Portrait => "portrait", AspectRatioPreset.Poster => "poster",
        AspectRatioPreset.Landscape => "landscape", AspectRatioPreset.Wide => "wide", _ => "auto"
    };

    public ListSortOrder GetDefaultListSortEnum() => General.DefaultListSort?.Trim().ToLowerInvariant() switch {
        "name_asc" => ListSortOrder.NameAscending, "name_desc" => ListSortOrder.NameDescending,
        "most_items" => ListSortOrder.MostItems, "layout" => ListSortOrder.Layout, _ => ListSortOrder.RecentlyUpdated
    };
    public void SetDefaultListSortEnum(ListSortOrder order) => General.DefaultListSort = order switch {
        ListSortOrder.NameAscending => "name_asc", ListSortOrder.NameDescending => "name_desc",
        ListSortOrder.MostItems => "most_items", ListSortOrder.Layout => "layout", _ => "recently_updated"
    };

    public TemplateSortOrder GetDefaultTemplateSortEnum() => General.DefaultTemplateSort?.Trim().ToLowerInvariant() switch {
        "name_asc" => TemplateSortOrder.NameAscending, "name_desc" => TemplateSortOrder.NameDescending,
        "layout" => TemplateSortOrder.Layout, "most_starter_items" => TemplateSortOrder.MostStarterItems, _ => TemplateSortOrder.RecentlyUpdated
    };
    public void SetDefaultTemplateSortEnum(TemplateSortOrder order) => General.DefaultTemplateSort = order switch {
        TemplateSortOrder.NameAscending => "name_asc", TemplateSortOrder.NameDescending => "name_desc",
        TemplateSortOrder.Layout => "layout", TemplateSortOrder.MostStarterItems => "most_starter_items", _ => "recently_updated"
    };

    public void Normalize() {
        General ??= new(); Appearance ??= new(); Editor ??= new(); Window ??= new(); TierMaker ??= new(); DefaultTiers ??= [];
        General.DataDir ??= ""; General.LastOpenedListId ??= "";
        SetDefaultListSortEnum(GetDefaultListSortEnum());
        SetDefaultTemplateSortEnum(GetDefaultTemplateSortEnum());
        Appearance.Theme = Appearance.Theme?.Trim().ToLowerInvariant() is ("light" or "dark") and var th ? th : "system";
        Appearance.TileSize = Appearance.TileSize?.Trim().ToLowerInvariant() is ("compact" or "large") and var ts ? ts : "medium";
        Appearance.TierLabelWidth = Math.Clamp(Appearance.TierLabelWidth, 56, 220);
        SetDefaultLayoutEnum(GetDefaultLayoutEnum());
        SetDefaultAspectRatioEnum(GetDefaultAspectRatioEnum());
        Editor.DefaultZoomPercent = Math.Clamp(Editor.DefaultZoomPercent, 50, 200);
        Editor.UndoHistoryDepth = Math.Clamp(Editor.UndoHistoryDepth, 10, 200);
        Editor.AutosaveDelayMs = Math.Clamp(Editor.AutosaveDelayMs, 100, 2000);
        Window.Width = Math.Clamp(Window.Width, 400, 7680); Window.Height = Math.Clamp(Window.Height, 300, 4320);
        Window.PoolDock = Window.PoolDock?.Trim().ToLowerInvariant() is ("bottom" or "top" or "left" or "right" or "float") and var pd ? pd : "bottom";
        Window.PoolWidth = Math.Clamp(Window.PoolWidth, 240, 2400); Window.PoolHeight = Math.Clamp(Window.PoolHeight, 112, 1600);
        Window.PoolX = Window.PoolX < 0 ? -1 : Math.Clamp(Window.PoolX, 0, 7680);
        Window.PoolY = Window.PoolY < 0 ? -1 : Math.Clamp(Window.PoolY, 0, 4320);
        TierMaker.MaxParallelDownloads = Math.Clamp(TierMaker.MaxParallelDownloads, 1, 16);
        DefaultTiers = DefaultTiers.Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Name)).Select(t => new TierDefinition { Name = t.Name.Trim(), Color = string.IsNullOrWhiteSpace(t.Color) ? "#8A8F98" : t.Color.Trim() }).ToList();
        if (DefaultTiers.Count == 0) DefaultTiers = CreateDefault().DefaultTiers;
    }
}

public sealed class GeneralConfig {
    public string DataDir { get; set; } = ""; public bool ConfirmDelete { get; set; } = true;
    public bool OpenLastListOnStartup { get; set; } = true; public bool CheckForUpdatesOnStartup { get; set; } = false;
    public string LastOpenedListId { get; set; } = "";
    public string DefaultListSort { get; set; } = "recently_updated"; public string DefaultTemplateSort { get; set; } = "recently_updated";
}
public sealed class AppearanceConfig { public string Theme { get; set; } = "system"; public string TileSize { get; set; } = "medium"; public bool ShowItemLabels { get; set; } = true; public int TierLabelWidth { get; set; } = 96; }
public sealed class EditorConfig {
    public string DefaultLayout { get; set; } = "classic"; public string DefaultAspectRatio { get; set; } = "auto";
    public bool ShowTierLabelsByDefault { get; set; } = true; public bool ShowTitleByDefault { get; set; } = false;
    public int DefaultZoomPercent { get; set; } = 100; public int UndoHistoryDepth { get; set; } = 50; public int AutosaveDelayMs { get; set; } = 250;
}
public sealed class WindowConfig {
    public int Width { get; set; } = 1280; public int Height { get; set; } = 820; public bool SidebarExpanded { get; set; } = true;
    public string PoolDock { get; set; } = "bottom"; public int PoolWidth { get; set; } = 360; public int PoolHeight { get; set; } = 168;
    public int PoolX { get; set; } = -1; public int PoolY { get; set; } = -1;
}
public sealed class TierMakerConfig {
    public bool AdblockEnabled { get; set; } = true; public bool DefaultUseMutedPalette { get; set; } = false;
    public bool SaveTemplateOnListImport { get; set; } = false; public bool IncludeCoverIcon { get; set; } = true;
    public int MaxParallelDownloads { get; set; } = 10;
}
public sealed class ConfigLoadResult { public required AppConfig Config { get; init; } public string? WarningMessage { get; init; } public bool IsFallback { get; init; } }

public sealed class TomlConfigService(string? configFilePath = null) {
    private const string Header =
        "# ez-tierlist configuration\n" +
        "# Leave data_dir empty to use %LocalAppData%\\ez-tierlist\\data.\n" +
        "# theme: \"system\" | \"light\" | \"dark\"\n" +
        "# tile_size: \"compact\" | \"medium\" | \"large\"\n" +
        "# default_layout: \"classic\" | \"pyramid\" | \"grid\" | \"ranked_list\" | \"alignment_chart\" | \"bracket\" | \"spectrum\" | \"quadrant_chart\"\n" +
        "# default_aspect_ratio: \"auto\" | \"square\" | \"portrait\" | \"poster\" | \"landscape\" | \"wide\"\n" +
        "# default_list_sort: \"recently_updated\" | \"name_asc\" | \"name_desc\" | \"most_items\" | \"layout\"\n" +
        "# default_template_sort: \"recently_updated\" | \"name_asc\" | \"name_desc\" | \"layout\" | \"most_starter_items\"\n" +
        "# pool_dock: \"bottom\" | \"top\" | \"left\" | \"right\" | \"float\" (pool_x / pool_y = -1 for auto)\n\n";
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
