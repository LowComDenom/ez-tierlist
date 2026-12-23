using EzTierList.Core.Models;

namespace EzTierList.Core.Config;

public sealed class AppConfig
{
    public GeneralConfig General { get; set; } = new();
    public AppearanceConfig Appearance { get; set; } = new();
    public WindowConfig Window { get; set; } = new();
    public List<TierDefinition> DefaultTiers { get; set; } = [];

    public static AppConfig CreateDefault() => new()
    {
        General = new GeneralConfig(),
        Appearance = new AppearanceConfig(),
        Window = new WindowConfig(),
        DefaultTiers =
        [
            new TierDefinition { Name = "S", Color = "#E06C75" },
            new TierDefinition { Name = "A", Color = "#E59A6B" },
            new TierDefinition { Name = "B", Color = "#E5C07B" },
            new TierDefinition { Name = "C", Color = "#98C379" },
            new TierDefinition { Name = "D", Color = "#61AFEF" },
            new TierDefinition { Name = "F", Color = "#8A8F98" }
        ]
    };

    public void Normalize()
    {
        General ??= new GeneralConfig();
        Appearance ??= new AppearanceConfig();
        Window ??= new WindowConfig();
        DefaultTiers ??= [];

        General.DataDir ??= string.Empty;
        General.LastOpenedListId ??= string.Empty;

        Appearance.Theme = Appearance.Theme?.Trim().ToLowerInvariant() switch
        {
            "light" => "light",
            "dark" => "dark",
            _ => "system"
        };

        Appearance.TileSize = Appearance.TileSize?.Trim().ToLowerInvariant() switch
        {
            "compact" => "compact",
            "large" => "large",
            _ => "medium"
        };

        Appearance.TierLabelWidth = Math.Clamp(Appearance.TierLabelWidth, 56, 220);

        Window.Width = Math.Clamp(Window.Width, 800, 3840);
        Window.Height = Math.Clamp(Window.Height, 560, 2160);

        DefaultTiers = DefaultTiers
            .Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Name))
            .Select(t => new TierDefinition
            {
                Name = t.Name.Trim(),
                Color = string.IsNullOrWhiteSpace(t.Color) ? "#8A8F98" : t.Color.Trim()
            })
            .ToList();

        if (DefaultTiers.Count == 0)
        {
            DefaultTiers = CreateDefault().DefaultTiers;
        }
    }

    public TileSize GetTileSizeEnum() => Appearance.TileSize?.ToLowerInvariant() switch
    {
        "compact" => TileSize.Compact,
        "large" => TileSize.Large,
        _ => TileSize.Medium
    };

    public void SetTileSizeEnum(TileSize size) => Appearance.TileSize = size switch
    {
        TileSize.Compact => "compact",
        TileSize.Large => "large",
        _ => "medium"
    };
}

public sealed class GeneralConfig
{
    public string DataDir { get; set; } = string.Empty;
    public bool ConfirmDelete { get; set; } = true;
    public bool OpenLastListOnStartup { get; set; } = true;
    public string LastOpenedListId { get; set; } = string.Empty;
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
