namespace EzTierList.Core.Models;

public enum TierListLayout
{
    Classic = 0,
    Pyramid = 1,
    Grid = 2,
    RankedList = 3,
    AlignmentChart = 4,
    Bracket = 5,
    Spectrum = 6,
    QuadrantChart = 7
}

public static class LayoutMetadata
{
    public static IReadOnlyList<TierListLayout> All { get; } =
    [
        TierListLayout.Classic,
        TierListLayout.Pyramid,
        TierListLayout.Grid,
        TierListLayout.RankedList,
        TierListLayout.AlignmentChart,
        TierListLayout.Bracket,
        TierListLayout.Spectrum,
        TierListLayout.QuadrantChart
    ];

    public static string GetDisplayName(TierListLayout layout) => layout switch
    {
        TierListLayout.Classic => "Classic",
        TierListLayout.Pyramid => "Pyramid",
        TierListLayout.Grid => "Grid",
        TierListLayout.RankedList => "Ranked List",
        TierListLayout.AlignmentChart => "Alignment Chart",
        TierListLayout.Bracket => "Bracket",
        TierListLayout.Spectrum => "Spectrum",
        TierListLayout.QuadrantChart => "Quadrant Chart",
        _ => layout.ToString()
    };

    public static string GetShortBadge(TierListLayout layout) => layout switch
    {
        TierListLayout.Classic => "Classic",
        TierListLayout.Pyramid => "Pyramid",
        TierListLayout.Grid => "Grid",
        TierListLayout.RankedList => "Ranked",
        TierListLayout.AlignmentChart => "Alignment",
        TierListLayout.Bracket => "Bracket",
        TierListLayout.Spectrum => "Spectrum",
        TierListLayout.QuadrantChart => "Quadrant",
        _ => layout.ToString()
    };

    public static string GetDescription(TierListLayout layout) => layout switch
    {
        TierListLayout.Classic => "Horizontal tier rows with flexible item wrapping.",
        TierListLayout.Pyramid => "Centered tiers that taper from a narrow apex to a wide base.",
        TierListLayout.Grid => "Multi-column bucket cards arranged in a balanced grid.",
        TierListLayout.RankedList => "One item per rank with swap and bump placement.",
        TierListLayout.AlignmentChart => "Row-by-column matrix with customizable axis headers.",
        TierListLayout.Bracket => "Single-elimination tournament bracket (4, 8, or 16 entrants).",
        TierListLayout.Spectrum => "Continuous 1D horizontal axis between two opposing poles.",
        TierListLayout.QuadrantChart => "Continuous 2D plane with customizable axis and corner labels.",
        _ => string.Empty
    };

    public static bool UsesTierRows(TierListLayout layout) => layout is
        TierListLayout.Classic or
        TierListLayout.Pyramid or
        TierListLayout.Grid or
        TierListLayout.RankedList;
}
