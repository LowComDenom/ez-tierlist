namespace EzTierList.Core.Models;

public enum TileSize { Compact, Medium, Large }
public enum AssetKind { Image, File }
public enum TierListLayout { Classic = 0, Pyramid, Grid, RankedList, AlignmentChart, Bracket, Spectrum, QuadrantChart }
public enum AspectRatioPreset { Auto, Square, Portrait, Poster, Landscape, Wide }
public enum TitleFontStyle { Normal, Bold, Italic }
public enum ListSortOrder { RecentlyUpdated, NameAscending, NameDescending, MostItems, Layout }
public enum TemplateSortOrder { RecentlyUpdated, NameAscending, NameDescending, Layout, MostStarterItems }

public static class AssetClassifier {
    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".ico" };
    public static AssetKind ClassifyExtension(string? ext) => !string.IsNullOrWhiteSpace(ext) && ImageExts.Contains(ext.StartsWith('.') ? ext : "." + ext) ? AssetKind.Image : AssetKind.File;
    public static string NormalizeExtension(string? ext) {
        if (string.IsNullOrWhiteSpace(ext)) return "";
        var s = ext.Trim().ToLowerInvariant();
        var cleaned = FileOps.StripInvalidFileChars(s.StartsWith('.') ? s : "." + s);
        return cleaned == "." ? "" : cleaned;
    }
}

public sealed class AssetRecord {
    public string Id { get; set; } = ""; public string OriginalFileName { get; set; } = ""; public string Extension { get; set; } = "";
    public AssetKind Kind { get; set; } = AssetKind.File; public long SizeBytes { get; set; }
    public string StoredFileName { get; set; } = ""; public DateTimeOffset AddedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TierItem {
    public Guid Id { get; set; } = Guid.NewGuid(); public string Label { get; set; } = ""; public string? Notes { get; set; }
    public string? AssetId { get; set; } public string? CoverAssetId { get; set; } public string? AccentColor { get; set; } public double? CustomSize { get; set; }
    public TierItem Clone(bool newId = false) { var c = (TierItem)MemberwiseClone(); if (newId) c.Id = Guid.NewGuid(); return c; }
    public void Normalize() { Label ??= ""; if (CustomSize is { } cs) CustomSize = double.IsFinite(cs) ? Math.Round(Math.Clamp(cs, 48, 320)) : null; }
}

public sealed class TierRow {
    public Guid Id { get; set; } = Guid.NewGuid(); public string Name { get; set; } = "Tier"; public string ColorHex { get; set; } = "#8A8F98"; public List<Guid> ItemIds { get; set; } = [];
    public TierRow Clone() => new() { Id = Id, Name = Name, ColorHex = ColorHex, ItemIds = [.. ItemIds] };
}

public sealed class TierDefinition {
    public string Name { get; set; } = ""; public string Color { get; set; } = "#8A8F98";
    public TierDefinition Clone() => (TierDefinition)MemberwiseClone();
}

public sealed class ItemPosition {
    public double X { get; set; } = 0.5; public double Y { get; set; } = 0.5;
    public ItemPosition Clone() => (ItemPosition)MemberwiseClone();
}

public sealed class LayoutOptions {
    public int GridColumns { get; set; } = 3; public int BracketSize { get; set; } = 8; public int? ItemSize { get; set; }
    public List<string> AlignmentColumns { get; set; } = ["Lawful", "Neutral", "Chaotic"];
    public List<string> AlignmentRows { get; set; } = ["Good", "Neutral", "Evil"];
    public string SpectrumLeftLabel { get; set; } = "Overrated"; public string SpectrumRightLabel { get; set; } = "Underrated";
    public string QuadrantTopLabel { get; set; } = "High Impact"; public string QuadrantBottomLabel { get; set; } = "Low Impact";
    public string QuadrantLeftLabel { get; set; } = "Low Effort"; public string QuadrantRightLabel { get; set; } = "High Effort";
    public List<string> QuadrantCornerLabels { get; set; } = ["Quick Wins", "Major Projects", "Fill-Ins", "Thankless Tasks"];
    public AspectRatioPreset ItemAspectRatio { get; set; } = AspectRatioPreset.Auto; public AspectRatioPreset TierAspectRatio { get; set; } = AspectRatioPreset.Auto;
    public bool ShowTierLabels { get; set; } = true; public bool ShowGridTierLabels { get; set; }
    public bool ShowAlignmentHeaders { get; set; } = true; public bool ShowBracketRoundHeaders { get; set; } = true;
    public List<string> BracketRoundHeaders { get; set; } = [];
    public bool ShowSpectrumLabels { get; set; } = true; public bool ShowQuadrantLabels { get; set; } = true;
    public bool ShowTitle { get; set; } public int TitleFontSize { get; set; } = 28;
    public string TitleFontFamily { get; set; } = ""; public string TitleColorHex { get; set; } = "";
    public TitleFontStyle TitleStyle { get; set; } = TitleFontStyle.Bold; public string SubtitleText { get; set; } = "";

    public LayoutOptions Clone() {
        var c = (LayoutOptions)MemberwiseClone();
        c.AlignmentColumns = [.. AlignmentColumns]; c.AlignmentRows = [.. AlignmentRows];
        c.QuadrantCornerLabels = [.. QuadrantCornerLabels]; c.BracketRoundHeaders = [.. BracketRoundHeaders];
        return c;
    }

    public void Normalize() {
        GridColumns = Math.Clamp(GridColumns, 2, 4); BracketSize = BracketSize <= 4 ? 4 : BracketSize <= 8 ? 8 : 16;
        if (!Enum.IsDefined(ItemAspectRatio)) ItemAspectRatio = AspectRatioPreset.Auto;
        if (!Enum.IsDefined(TierAspectRatio)) TierAspectRatio = AspectRatioPreset.Auto;
        if (ItemSize.HasValue) ItemSize = Math.Clamp(ItemSize.Value, 56, 260);
        BracketRoundHeaders = (BracketRoundHeaders ?? []).Select(s => s?.Trim() ?? "").Take(5).ToList();
        TitleFontSize = Math.Clamp(TitleFontSize, 12, 72);
        TitleFontFamily = TitleFontFamily?.Trim() ?? ""; TitleColorHex = TitleColorHex?.Trim() ?? ""; SubtitleText = SubtitleText?.Trim() ?? "";
        if (!Enum.IsDefined(TitleStyle)) TitleStyle = TitleFontStyle.Bold;
        AlignmentColumns = NormList(AlignmentColumns, ["Lawful", "Neutral", "Chaotic"], "Col");
        AlignmentRows = NormList(AlignmentRows, ["Good", "Neutral", "Evil"], "Row");
        SpectrumLeftLabel = Norm(SpectrumLeftLabel, "Low"); SpectrumRightLabel = Norm(SpectrumRightLabel, "High");
        QuadrantTopLabel = Norm(QuadrantTopLabel, "High"); QuadrantBottomLabel = Norm(QuadrantBottomLabel, "Low");
        QuadrantLeftLabel = Norm(QuadrantLeftLabel, "Left"); QuadrantRightLabel = Norm(QuadrantRightLabel, "Right");
        QuadrantCornerLabels = Enumerable.Range(0, 4).Select(i => (QuadrantCornerLabels is { } l && i < l.Count ? l[i] : "")?.Trim() ?? "").ToList();
    }

    public static List<string> GetDefaultBracketRoundHeaders(int bracketSize) =>
        (bracketSize <= 4 ? 2 : bracketSize <= 8 ? 3 : 4) is var rc ? Enumerable.Range(0, rc + 1).Select(r => DefaultRoundName(r, rc)).ToList() : [];
    public string GetBracketRoundHeader(int round, int roundCount) =>
        BracketRoundHeaders is { Count: > 0 } && round >= 0 && round < BracketRoundHeaders.Count && !string.IsNullOrWhiteSpace(BracketRoundHeaders[round])
            ? BracketRoundHeaders[round] : DefaultRoundName(round, roundCount);

    private static string DefaultRoundName(int r, int rc) => (rc - r) switch { 0 => "Champion", 1 => "Finals", 2 => "Semifinals", 3 => "Quarterfinals", _ => $"Round {r + 1}" };
    private static string Norm(string? s, string fb) => string.IsNullOrWhiteSpace(s) ? fb : s.Trim();
    private static List<string> NormList(List<string>? raw, string[] defs, string pfx) {
        var list = (raw ?? []).Select(s => s?.Trim() ?? "").Where(s => s.Length > 0).Take(5).ToList();
        if (list.Count == 0) return [.. defs];
        while (list.Count < 2) list.Add($"{pfx} {list.Count + 1}");
        return list;
    }
}

public static class LayoutMetadata {
    public static IReadOnlyList<TierListLayout> All { get; } = Enum.GetValues<TierListLayout>();
    public static IReadOnlyList<AspectRatioPreset> AspectRatios { get; } = Enum.GetValues<AspectRatioPreset>();
    public static IReadOnlyList<TitleFontStyle> TitleFontStyles { get; } = Enum.GetValues<TitleFontStyle>();
    public static readonly string[] BuiltInTitleFonts = ["", "Segoe UI", "Bahnschrift", "Arial", "Calibri", "Verdana", "Trebuchet MS", "Georgia", "Cambria", "Times New Roman", "Impact", "Consolas", "Comic Sans MS"];

    public static (double? Ratio, string Label) GetAspectRatioInfo(AspectRatioPreset p) => p switch {
        AspectRatioPreset.Auto => (null, "Auto"), AspectRatioPreset.Portrait => (0.75, "Portrait (3:4)"),
        AspectRatioPreset.Poster => (2.0 / 3.0, "Poster (2:3)"), AspectRatioPreset.Landscape => (4.0 / 3.0, "Landscape (4:3)"),
        AspectRatioPreset.Wide => (16.0 / 9.0, "Wide (16:9)"), _ => (1.0, "Square (1:1)")
    };
    public static double? GetAspectRatio(AspectRatioPreset p) => GetAspectRatioInfo(p).Ratio;
    public static string GetAspectRatioLabel(AspectRatioPreset p) => GetAspectRatioInfo(p).Label;
    public static double ResolveRatio(AspectRatioPreset p, double? naturalRatio) => GetAspectRatio(p) ?? (naturalRatio is > 0 ? Math.Clamp(naturalRatio.Value, 0.45, 2.4) : 1.0);
    public static (double Width, double Height) GetTileSize(double baseDimension, AspectRatioPreset p, double? naturalRatio = null) => GetTileSizeForHeight(baseDimension, p, naturalRatio);
    public static (double Width, double Height) GetTileSizeForHeight(double targetHeight, AspectRatioPreset p, double? naturalRatio = null, double maxWidth = double.MaxValue) {
        var r = ResolveRatio(p, naturalRatio);
        var (w, h) = (Math.Round(targetHeight * r), Math.Round(targetHeight));
        return w > maxWidth ? (Math.Round(maxWidth), Math.Max(24, Math.Round(Math.Round(maxWidth) / r))) : (w, h);
    }
    public static string GetDisplayName(TierListLayout l) => l switch { TierListLayout.RankedList => "Ranked List", TierListLayout.AlignmentChart => "Alignment Chart", TierListLayout.QuadrantChart => "Quadrant Chart", _ => l.ToString() };
    public static string GetShortBadge(TierListLayout l) => l switch { TierListLayout.RankedList => "Ranked", TierListLayout.AlignmentChart => "Alignment", TierListLayout.QuadrantChart => "Quadrant", _ => l.ToString() };
    public static bool UsesTierRows(TierListLayout l) => l is TierListLayout.Classic or TierListLayout.Pyramid or TierListLayout.Grid or TierListLayout.RankedList;
}

public static class LibraryQuery {
    public static IReadOnlyList<TierListSummary> FilterAndSortLists(IEnumerable<TierListSummary> src, string? q, ListSortOrder sort, string? category = null) =>
        FilterAndSort(src, q, category, s => (s.Title, s.Description, s.Category, s.Layout, s.UpdatedAtUtc, s.ItemCount, s.TiersPreview.Select(t => t.Name)),
            sort switch { ListSortOrder.NameAscending => 1, ListSortOrder.NameDescending => 2, ListSortOrder.MostItems => 3, ListSortOrder.Layout => 4, _ => 0 });

    public static IReadOnlyList<TierTemplate> FilterAndSortTemplates(IEnumerable<TierTemplate> src, string? q, TemplateSortOrder sort, string? category = null) =>
        FilterAndSort(src, q, category, t => (t.Name, t.Description, t.Category, t.Layout, t.UpdatedAtUtc, t.StarterItems.Count, t.Tiers.Select(d => d.Name)),
            sort switch { TemplateSortOrder.NameAscending => 1, TemplateSortOrder.NameDescending => 2, TemplateSortOrder.MostStarterItems => 3, TemplateSortOrder.Layout => 4, _ => 0 });

    private static List<T> FilterAndSort<T>(IEnumerable<T> src, string? q, string? category,
        Func<T, (string Name, string Desc, string Cat, TierListLayout Layout, DateTimeOffset Updated, int Count, IEnumerable<string> Tiers)> proj, int sortKind) {
        var (cat, n, cmp) = (category?.Trim(), q?.Trim(), StringComparer.OrdinalIgnoreCase);
        var items = src.Select(x => (Item: x, M: proj(x)));
        if (!string.IsNullOrEmpty(cat)) items = items.Where(x => x.M.Cat.Equals(cat, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(n)) items = items.Where(x => Has(x.M.Name, n) || Has(x.M.Desc, n) || Has(x.M.Cat, n) || Has(LayoutMetadata.GetDisplayName(x.M.Layout), n) || Has(LayoutMetadata.GetShortBadge(x.M.Layout), n) || x.M.Tiers.Any(t => Has(t, n)));
        return (sortKind switch {
            1 => items.OrderBy(x => x.M.Name, cmp).ThenByDescending(x => x.M.Updated),
            2 => items.OrderByDescending(x => x.M.Name, cmp).ThenByDescending(x => x.M.Updated),
            3 => items.OrderByDescending(x => x.M.Count).ThenBy(x => x.M.Name, cmp).ThenByDescending(x => x.M.Updated),
            4 => items.OrderBy(x => LayoutMetadata.GetDisplayName(x.M.Layout), cmp).ThenBy(x => x.M.Name, cmp).ThenByDescending(x => x.M.Updated),
            _ => items.OrderByDescending(x => x.M.Updated).ThenBy(x => x.M.Name, cmp)
        }).Select(x => x.Item).ToList();
        static bool Has(string? v, string needle) => !string.IsNullOrEmpty(v) && v.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }
}
