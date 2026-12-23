namespace EzTierList.Core.Models;

public enum TileSize { Compact, Medium, Large }
public enum AssetKind { Image, File }
public enum TierListLayout { Classic = 0, Pyramid, Grid, RankedList, AlignmentChart, Bracket, Spectrum, QuadrantChart }
public enum ListSortOrder { RecentlyUpdated, NameAscending, NameDescending, MostItems, Layout }
public enum TemplateSortOrder { RecentlyUpdated, NameAscending, NameDescending, Layout, MostStarterItems }

public static class AssetClassifier
{
    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".ico" };

    public static AssetKind ClassifyExtension(string? ext) =>
        !string.IsNullOrWhiteSpace(ext) && ImageExts.Contains(ext.StartsWith('.') ? ext : "." + ext)
            ? AssetKind.Image : AssetKind.File;

    public static string NormalizeExtension(string? ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return string.Empty;
        var s = ext.Trim().ToLowerInvariant();
        if (!s.StartsWith('.')) s = "." + s;
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(s.Where(c => !invalid.Contains(c) && c != '/' && c != '\\').ToArray());
        return cleaned == "." ? string.Empty : cleaned;
    }
}

public sealed class AssetRecord
{
    public string Id { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
    public string Extension { get; set; } = "";
    public AssetKind Kind { get; set; } = AssetKind.File;
    public long SizeBytes { get; set; }
    public string StoredFileName { get; set; } = "";
    public DateTimeOffset AddedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TierItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Label { get; set; } = "";
    public string? Notes { get; set; }
    public string? AssetId { get; set; }
    public string? CoverAssetId { get; set; }
    public string? AccentColor { get; set; }

    public TierItem Clone(bool newId = false) => new()
    {
        Id = newId ? Guid.NewGuid() : Id, Label = Label, Notes = Notes,
        AssetId = AssetId, CoverAssetId = CoverAssetId, AccentColor = AccentColor
    };
}

public sealed class TierRow
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Tier";
    public string ColorHex { get; set; } = "#8A8F98";
    public List<Guid> ItemIds { get; set; } = [];
    public TierRow Clone() => new() { Id = Id, Name = Name, ColorHex = ColorHex, ItemIds = [.. ItemIds] };
}

public sealed class TierDefinition
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#8A8F98";
    public TierDefinition Clone() => new() { Name = Name, Color = Color };
}

public sealed class ItemPosition
{
    public double X { get; set; } = 0.5;
    public double Y { get; set; } = 0.5;
    public ItemPosition Clone() => new() { X = X, Y = Y };
}

public sealed class LayoutOptions
{
    public int GridColumns { get; set; } = 3;
    public List<string> AlignmentColumns { get; set; } = ["Lawful", "Neutral", "Chaotic"];
    public List<string> AlignmentRows { get; set; } = ["Good", "Neutral", "Evil"];
    public int BracketSize { get; set; } = 8;
    public string SpectrumLeftLabel { get; set; } = "Overrated";
    public string SpectrumRightLabel { get; set; } = "Underrated";
    public string QuadrantTopLabel { get; set; } = "High Impact";
    public string QuadrantBottomLabel { get; set; } = "Low Impact";
    public string QuadrantLeftLabel { get; set; } = "Low Effort";
    public string QuadrantRightLabel { get; set; } = "High Effort";
    public List<string> QuadrantCornerLabels { get; set; } = ["Quick Wins", "Major Projects", "Fill-Ins", "Thankless Tasks"];

    public LayoutOptions Clone() => new()
    {
        GridColumns = GridColumns, AlignmentColumns = [.. AlignmentColumns], AlignmentRows = [.. AlignmentRows],
        BracketSize = BracketSize, SpectrumLeftLabel = SpectrumLeftLabel, SpectrumRightLabel = SpectrumRightLabel,
        QuadrantTopLabel = QuadrantTopLabel, QuadrantBottomLabel = QuadrantBottomLabel,
        QuadrantLeftLabel = QuadrantLeftLabel, QuadrantRightLabel = QuadrantRightLabel,
        QuadrantCornerLabels = [.. QuadrantCornerLabels]
    };

    public void Normalize()
    {
        GridColumns = Math.Clamp(GridColumns, 2, 4);
        BracketSize = BracketSize <= 4 ? 4 : BracketSize <= 8 ? 8 : 16;
        AlignmentColumns = NormList(AlignmentColumns, ["Lawful", "Neutral", "Chaotic"], "Col");
        AlignmentRows = NormList(AlignmentRows, ["Good", "Neutral", "Evil"], "Row");
        SpectrumLeftLabel = string.IsNullOrWhiteSpace(SpectrumLeftLabel) ? "Low" : SpectrumLeftLabel.Trim();
        SpectrumRightLabel = string.IsNullOrWhiteSpace(SpectrumRightLabel) ? "High" : SpectrumRightLabel.Trim();
        QuadrantTopLabel = string.IsNullOrWhiteSpace(QuadrantTopLabel) ? "High" : QuadrantTopLabel.Trim();
        QuadrantBottomLabel = string.IsNullOrWhiteSpace(QuadrantBottomLabel) ? "Low" : QuadrantBottomLabel.Trim();
        QuadrantLeftLabel = string.IsNullOrWhiteSpace(QuadrantLeftLabel) ? "Left" : QuadrantLeftLabel.Trim();
        QuadrantRightLabel = string.IsNullOrWhiteSpace(QuadrantRightLabel) ? "Right" : QuadrantRightLabel.Trim();
        QuadrantCornerLabels ??= [];
        while (QuadrantCornerLabels.Count < 4) QuadrantCornerLabels.Add("");
        if (QuadrantCornerLabels.Count > 4) QuadrantCornerLabels = QuadrantCornerLabels.Take(4).ToList();
        for (var i = 0; i < 4; i++) QuadrantCornerLabels[i] = QuadrantCornerLabels[i]?.Trim() ?? "";
    }

    private static List<string> NormList(List<string>? raw, string[] defs, string prefix)
    {
        var list = (raw ?? []).Select(s => s?.Trim() ?? "").Where(s => s.Length > 0).Take(5).ToList();
        if (list.Count == 0) return [.. defs];
        while (list.Count < 2) list.Add($"{prefix} {list.Count + 1}");
        return list;
    }
}

public static class LayoutMetadata
{
    public static IReadOnlyList<TierListLayout> All { get; } = Enum.GetValues<TierListLayout>();

    public static string GetDisplayName(TierListLayout l) => l switch
    {
        TierListLayout.RankedList => "Ranked List",
        TierListLayout.AlignmentChart => "Alignment Chart",
        TierListLayout.QuadrantChart => "Quadrant Chart",
        _ => l.ToString()
    };

    public static string GetShortBadge(TierListLayout l) => l switch
    {
        TierListLayout.RankedList => "Ranked",
        TierListLayout.AlignmentChart => "Alignment",
        TierListLayout.QuadrantChart => "Quadrant",
        _ => l.ToString()
    };

    public static string GetDescription(TierListLayout l) => l switch
    {
        TierListLayout.Classic => "Horizontal tier rows with flexible item wrapping.",
        TierListLayout.Pyramid => "Centered tiers that taper from a narrow apex to a wide base.",
        TierListLayout.Grid => "Multi-column bucket cards arranged in a balanced grid.",
        TierListLayout.RankedList => "One item per rank with swap and bump placement.",
        TierListLayout.AlignmentChart => "Row-by-column matrix with customizable axis headers.",
        TierListLayout.Bracket => "Single-elimination tournament bracket (4, 8, or 16 entrants).",
        TierListLayout.Spectrum => "Continuous 1D horizontal axis between two opposing poles.",
        TierListLayout.QuadrantChart => "Continuous 2D plane with customizable axis and corner labels.",
        _ => ""
    };

    public static bool UsesTierRows(TierListLayout l) =>
        l is TierListLayout.Classic or TierListLayout.Pyramid or TierListLayout.Grid or TierListLayout.RankedList;
}

public static class LibraryQuery
{
    public static IReadOnlyList<TierListSummary> FilterAndSortLists(IEnumerable<TierListSummary> src, string? q, ListSortOrder sort)
    {
        var n = q?.Trim();
        var f = string.IsNullOrEmpty(n) ? src : src.Where(s =>
            Has(s.Title, n) || Has(s.Description, n) || Has(LayoutMetadata.GetDisplayName(s.Layout), n) ||
            Has(LayoutMetadata.GetShortBadge(s.Layout), n) || s.TiersPreview.Any(t => Has(t.Name, n)));
        return (sort switch
        {
            ListSortOrder.NameAscending => f.OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ThenByDescending(s => s.UpdatedAtUtc),
            ListSortOrder.NameDescending => f.OrderByDescending(s => s.Title, StringComparer.OrdinalIgnoreCase).ThenByDescending(s => s.UpdatedAtUtc),
            ListSortOrder.MostItems => f.OrderByDescending(s => s.ItemCount).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ThenByDescending(s => s.UpdatedAtUtc),
            ListSortOrder.Layout => f.OrderBy(s => LayoutMetadata.GetDisplayName(s.Layout), StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ThenByDescending(s => s.UpdatedAtUtc),
            _ => f.OrderByDescending(s => s.UpdatedAtUtc).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
        }).ToList();
    }

    public static IReadOnlyList<TierTemplate> FilterAndSortTemplates(IEnumerable<TierTemplate> src, string? q, TemplateSortOrder sort)
    {
        var n = q?.Trim();
        var f = string.IsNullOrEmpty(n) ? src : src.Where(t =>
            Has(t.Name, n) || Has(t.Description, n) || Has(LayoutMetadata.GetDisplayName(t.Layout), n) ||
            Has(LayoutMetadata.GetShortBadge(t.Layout), n) || t.Tiers.Any(d => Has(d.Name, n)));
        return (sort switch
        {
            TemplateSortOrder.NameAscending => f.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(t => t.UpdatedAtUtc),
            TemplateSortOrder.NameDescending => f.OrderByDescending(t => t.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(t => t.UpdatedAtUtc),
            TemplateSortOrder.Layout => f.OrderBy(t => LayoutMetadata.GetDisplayName(t.Layout), StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(t => t.UpdatedAtUtc),
            TemplateSortOrder.MostStarterItems => f.OrderByDescending(t => t.StarterItems.Count).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(t => t.UpdatedAtUtc),
            _ => f.OrderByDescending(t => t.UpdatedAtUtc).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
        }).ToList();
    }

    private static bool Has(string? v, string n) => !string.IsNullOrEmpty(v) && v.Contains(n, StringComparison.OrdinalIgnoreCase);
}
