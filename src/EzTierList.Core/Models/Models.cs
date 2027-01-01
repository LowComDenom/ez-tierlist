namespace EzTierList.Core.Models;

public enum TileSize { Compact, Medium, Large }
public enum AssetKind { Image, File }
public enum TierListLayout { Classic = 0, Pyramid, Grid, RankedList, AlignmentChart, Bracket, Spectrum, QuadrantChart }
public enum AspectRatioPreset { Auto, Square, Portrait, Poster, Landscape, Wide }
public enum TierAspectRatioPreset { Auto, Square, Portrait, Poster, Landscape, Wide }
public enum TitleFontStyle { Normal, Bold, Italic }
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
    public double? CustomSize { get; set; }

    public TierItem Clone(bool newId = false) => new()
    {
        Id = newId ? Guid.NewGuid() : Id, Label = Label, Notes = Notes,
        AssetId = AssetId, CoverAssetId = CoverAssetId, AccentColor = AccentColor,
        CustomSize = CustomSize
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
    public AspectRatioPreset ItemAspectRatio { get; set; } = AspectRatioPreset.Auto;
    public TierAspectRatioPreset TierAspectRatio { get; set; } = TierAspectRatioPreset.Auto;
    public int? ItemSize { get; set; }
    public bool ShowTierLabels { get; set; } = true;
    public bool ShowGridTierLabels { get; set; }
    public bool ShowAlignmentHeaders { get; set; } = true;
    public bool ShowBracketRoundHeaders { get; set; } = true;
    public List<string> BracketRoundHeaders { get; set; } = [];
    public bool ShowSpectrumLabels { get; set; } = true;
    public bool ShowQuadrantLabels { get; set; } = true;
    public bool ShowTitle { get; set; }
    public int TitleFontSize { get; set; } = 28;
    public string TitleFontFamily { get; set; } = "";
    public string TitleColorHex { get; set; } = "";
    public TitleFontStyle TitleStyle { get; set; } = TitleFontStyle.Bold;
    public string SubtitleText { get; set; } = "";

    public LayoutOptions Clone() => new()
    {
        GridColumns = GridColumns, AlignmentColumns = [.. AlignmentColumns], AlignmentRows = [.. AlignmentRows],
        BracketSize = BracketSize, SpectrumLeftLabel = SpectrumLeftLabel, SpectrumRightLabel = SpectrumRightLabel,
        QuadrantTopLabel = QuadrantTopLabel, QuadrantBottomLabel = QuadrantBottomLabel,
        QuadrantLeftLabel = QuadrantLeftLabel, QuadrantRightLabel = QuadrantRightLabel,
        QuadrantCornerLabels = [.. QuadrantCornerLabels],
        ItemAspectRatio = ItemAspectRatio, TierAspectRatio = TierAspectRatio, ItemSize = ItemSize,
        ShowTierLabels = ShowTierLabels, ShowGridTierLabels = ShowGridTierLabels,
        ShowAlignmentHeaders = ShowAlignmentHeaders,
        ShowBracketRoundHeaders = ShowBracketRoundHeaders, BracketRoundHeaders = [.. BracketRoundHeaders],
        ShowSpectrumLabels = ShowSpectrumLabels, ShowQuadrantLabels = ShowQuadrantLabels,
        ShowTitle = ShowTitle, TitleFontSize = TitleFontSize, TitleFontFamily = TitleFontFamily,
        TitleColorHex = TitleColorHex, TitleStyle = TitleStyle, SubtitleText = SubtitleText
    };

    public void Normalize()
    {
        GridColumns = Math.Clamp(GridColumns, 2, 4);
        BracketSize = BracketSize <= 4 ? 4 : BracketSize <= 8 ? 8 : 16;
        if (!Enum.IsDefined(ItemAspectRatio)) ItemAspectRatio = AspectRatioPreset.Auto;
        if (!Enum.IsDefined(TierAspectRatio)) TierAspectRatio = TierAspectRatioPreset.Auto;
        if (ItemSize.HasValue) ItemSize = Math.Clamp(ItemSize.Value, 56, 260);
        BracketRoundHeaders = (BracketRoundHeaders ?? []).Select(s => s?.Trim() ?? "").Take(5).ToList();
        TitleFontSize = Math.Clamp(TitleFontSize, 12, 72);
        TitleFontFamily = TitleFontFamily?.Trim() ?? "";
        TitleColorHex = TitleColorHex?.Trim() ?? "";
        if (!Enum.IsDefined(TitleStyle)) TitleStyle = TitleFontStyle.Bold;
        SubtitleText = SubtitleText?.Trim() ?? "";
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

    public static List<string> GetDefaultBracketRoundHeaders(int bracketSize)
    {
        var rc = bracketSize <= 4 ? 2 : bracketSize <= 8 ? 3 : 4;
        var list = new List<string>(rc + 1);
        for (var r = 0; r <= rc; r++)
        {
            var rem = rc - r;
            list.Add(rem switch { 0 => "Champion", 1 => "Finals", 2 => "Semifinals", 3 => "Quarterfinals", _ => $"Round {r + 1}" });
        }
        return list;
    }

    public string GetBracketRoundHeader(int round, int roundCount)
    {
        if (BracketRoundHeaders is { Count: > 0 } && round >= 0 && round < BracketRoundHeaders.Count && !string.IsNullOrWhiteSpace(BracketRoundHeaders[round]))
            return BracketRoundHeaders[round];
        var rem = roundCount - round;
        return rem switch { 0 => "Champion", 1 => "Finals", 2 => "Semifinals", 3 => "Quarterfinals", _ => $"Round {round + 1}" };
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
    public static IReadOnlyList<AspectRatioPreset> ItemAspectRatios { get; } = Enum.GetValues<AspectRatioPreset>();
    public static IReadOnlyList<TierAspectRatioPreset> TierAspectRatios { get; } = Enum.GetValues<TierAspectRatioPreset>();
    public static IReadOnlyList<TitleFontStyle> TitleFontStyles { get; } = Enum.GetValues<TitleFontStyle>();
    public static readonly string[] BuiltInTitleFonts =
        ["", "Segoe UI", "Bahnschrift", "Arial", "Calibri", "Verdana", "Trebuchet MS", "Georgia", "Cambria", "Times New Roman", "Impact", "Consolas", "Comic Sans MS"];

    public static double? GetAspectRatio(AspectRatioPreset p) => p switch
    {
        AspectRatioPreset.Auto => null,
        AspectRatioPreset.Portrait => 0.75,
        AspectRatioPreset.Poster => 2.0 / 3.0,
        AspectRatioPreset.Landscape => 4.0 / 3.0,
        AspectRatioPreset.Wide => 16.0 / 9.0,
        _ => 1.0
    };

    public static double? GetTierAspectRatio(TierAspectRatioPreset p) => p switch
    {
        TierAspectRatioPreset.Auto => null,
        TierAspectRatioPreset.Portrait => 0.75,
        TierAspectRatioPreset.Poster => 2.0 / 3.0,
        TierAspectRatioPreset.Landscape => 4.0 / 3.0,
        TierAspectRatioPreset.Wide => 16.0 / 9.0,
        _ => 1.0
    };

    public static string GetAspectRatioLabel(AspectRatioPreset p) => p switch
    {
        AspectRatioPreset.Auto => "Auto",
        AspectRatioPreset.Portrait => "Portrait (3:4)",
        AspectRatioPreset.Poster => "Poster (2:3)",
        AspectRatioPreset.Landscape => "Landscape (4:3)",
        AspectRatioPreset.Wide => "Wide (16:9)",
        _ => "Square (1:1)"
    };

    public static string GetTierAspectRatioLabel(TierAspectRatioPreset p) => p switch
    {
        TierAspectRatioPreset.Auto => "Auto",
        TierAspectRatioPreset.Portrait => "Portrait (3:4)",
        TierAspectRatioPreset.Poster => "Poster (2:3)",
        TierAspectRatioPreset.Landscape => "Landscape (4:3)",
        TierAspectRatioPreset.Wide => "Wide (16:9)",
        _ => "Square (1:1)"
    };

    public static double ResolveRatio(AspectRatioPreset p, double? naturalRatio) =>
        GetAspectRatio(p) ?? (naturalRatio is > 0 ? Math.Clamp(naturalRatio.Value, 0.45, 2.4) : 1.0);

    public static (double Width, double Height) GetTileSize(double baseDimension, AspectRatioPreset p, double? naturalRatio = null) =>
        GetTileSizeForHeight(baseDimension, p, naturalRatio);

    public static (double Width, double Height) GetTileSizeForHeight(double targetHeight, AspectRatioPreset p, double? naturalRatio = null, double maxWidth = double.MaxValue)
    {
        var r = ResolveRatio(p, naturalRatio);
        var w = Math.Round(targetHeight * r);
        var h = Math.Round(targetHeight);
        if (w > maxWidth)
        {
            w = Math.Round(maxWidth);
            h = Math.Max(24, Math.Round(w / r));
        }
        return (w, h);
    }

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
    public static IReadOnlyList<TierListSummary> FilterAndSortLists(IEnumerable<TierListSummary> src, string? q, ListSortOrder sort, string? category = null)
    {
        var cat = category?.Trim();
        var n = q?.Trim();
        var f = string.IsNullOrEmpty(cat) ? src : src.Where(s => s.Category.Equals(cat, StringComparison.OrdinalIgnoreCase));
        f = string.IsNullOrEmpty(n) ? f : f.Where(s =>
            Has(s.Title, n) || Has(s.Description, n) || Has(s.Category, n) || Has(LayoutMetadata.GetDisplayName(s.Layout), n) ||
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

    public static IReadOnlyList<TierTemplate> FilterAndSortTemplates(IEnumerable<TierTemplate> src, string? q, TemplateSortOrder sort, string? category = null)
    {
        var cat = category?.Trim();
        var n = q?.Trim();
        var f = string.IsNullOrEmpty(cat) ? src : src.Where(t => t.Category.Equals(cat, StringComparison.OrdinalIgnoreCase));
        f = string.IsNullOrEmpty(n) ? f : f.Where(t =>
            Has(t.Name, n) || Has(t.Description, n) || Has(t.Category, n) || Has(LayoutMetadata.GetDisplayName(t.Layout), n) ||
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
