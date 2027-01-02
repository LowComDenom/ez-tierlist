using System.Globalization;
using System.Text.RegularExpressions;

namespace EzTierList.Core.WebImport;

public enum WebSourceKind { GridsFun, TierMaker }
public sealed record WebSourceDescriptor(WebSourceKind Kind, string Domain, string Description, string HomeUrl, string BrowseUrl, string SearchUrlTemplate);

public static class WebSources {
    public static readonly WebSourceDescriptor GridsFun = new(
        WebSourceKind.GridsFun, "grids.fun",
        "Tier lists, pyramids, grids, rankings, alignment charts, and compasses.",
        "https://grids.fun/", "https://grids.fun/templates", "https://grids.fun/search?q={0}");
    public static readonly WebSourceDescriptor TierMaker = new(
        WebSourceKind.TierMaker, "tiermaker.com",
        "Community tier list templates.",
        "https://tiermaker.com/", "https://tiermaker.com/categories/", "https://tiermaker.com/search/?q={0}");
    public static readonly IReadOnlyList<WebSourceDescriptor> All = [GridsFun, TierMaker];
    public static WebSourceDescriptor Get(WebSourceKind kind) => kind == WebSourceKind.GridsFun ? GridsFun : TierMaker;
}

public sealed record WebItemSeed(string Label, string? ImageUrl);
public sealed record WebTierPlacement(int TierIndex, int ItemIndex);
public sealed record WebPlanePlacement(int ItemIndex, double X, double Y);
public enum GridsFunTargetKind { Template, UserGrid }
public sealed record GridsFunTarget(GridsFunTargetKind Kind, string IdOrSlug, string? ListSlug = null, string? UserGridId = null, string? RoutePrefix = null);

public sealed record WebTemplateDetails(
    string Slug, string Title, string Description, string CategoryName, string TemplateUrl,
    string? CoverImageUrl, string BaseImagePath, string DateLastEdited, string Variation,
    AspectRatioPreset SuggestedAspectRatio, IReadOnlyList<TierDefinition> Tiers, IReadOnlyList<string> ImageUrls,
    WebSourceKind Source = WebSourceKind.TierMaker, TierListLayout? SuggestedLayout = null,
    LayoutOptions? SuggestedLayoutOptions = null, IReadOnlyList<WebItemSeed>? Items = null,
    IReadOnlyList<WebTierPlacement>? TierPlacements = null, IReadOnlyList<WebPlanePlacement>? PlanePlacements = null,
    string? CatalogNote = null) {
    public bool HasPlacements => (TierPlacements is { Count: > 0 }) || (PlanePlacements is { Count: > 0 });
    public IReadOnlyList<WebItemSeed> GetEffectiveItems() => Items ?? ImageUrls.Select(u => new WebItemSeed("", u)).ToList();
}

public sealed record WebImportOptions(
    string? TitleOverride = null, string? DescriptionOverride = null, string? CategoryOverride = null,
    TierListLayout Layout = TierListLayout.Classic, AspectRatioPreset? AspectRatioOverride = null,
    bool UseMutedPalette = false, bool IncludeCoverIcon = true, int MaxParallelDownloads = 10,
    bool IncludeItemLabels = true, bool PreservePlacements = true);

public sealed record WebImportProgress(int Completed, int Total, int Failed, string StatusMessage);
public sealed record WebImportResult(TierTemplate Template, int ImportedImageCount, int FailedImageCount, IReadOnlyList<string> Warnings, TierListDocument? ImportedDocument = null);

public static class WebImportPalettes {
    public static readonly string[] SourceDefault = ["#FF7F7F", "#FFBF7F", "#FFDF7F", "#FFFF7F", "#BFFF7F", "#7FFF7F", "#7FFFFF", "#7FBFFF", "#7F7FFF", "#FF7FFF", "#BF7FBF", "#3B3B3B", "#858585", "#CFCFCF", "#F7F7F7"];
    public static readonly string[] EzMuted = ["#E06C75", "#E59A6B", "#E5C07B", "#98C379", "#61AFEF", "#8A8F98", "#56B6C2", "#81A1C1", "#B48EAD", "#4C566A"];
}

public static partial class WebTemplateParser {
    public const string BaseUrl = "https://tiermaker.com";
    public const string HomeUrl = BaseUrl + "/", CategoriesUrl = BaseUrl + "/categories/";
    public const string GridsFunBaseUrl = "https://grids.fun", GridsFunApiBaseUrl = "https://api.grids.fun";
    private static readonly string[] DefaultTierNames = ["S", "A", "B", "C", "D", "F"];
    private static readonly HashSet<string> GridsFunTemplatePrefixes = new(StringComparer.OrdinalIgnoreCase) { "t", "tiers", "p", "a", "c", "r", "top9", "g", "b", "vs" };

    [GeneratedRegex(@"^#(?<h>[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")] private static partial Regex HexColorRx();
    [GeneratedRegex(@"^rgba?\(\s*(?<r>\d+(?:\.\d+)?)\s*[,\s]\s*(?<g>\d+(?:\.\d+)?)\s*[,\s]\s*(?<b>\d+(?:\.\d+)?)(?:\s*[,/]\s*(?<a>\d*(?:\.\d+)?%?))?\s*\)$", RegexOptions.IgnoreCase)] private static partial Regex RgbColorRx();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex TagRx();
    [GeneratedRegex(@"\s+")] private static partial Regex WsRx();

    public static bool TryDetectSource(Uri? uri, out WebSourceKind source) {
        source = WebSourceKind.TierMaker;
        if (uri is not { IsAbsoluteUri: true, Scheme: "https" or "http" }) return false;
        if (MatchHost(uri.Host, "grids.fun")) { source = WebSourceKind.GridsFun; return true; }
        if (MatchHost(uri.Host, "tiermaker.com")) { source = WebSourceKind.TierMaker; return true; }
        return false;
    }

    public static bool TryDetectSource(string? rawUrl, out WebSourceKind source) {
        source = WebSourceKind.TierMaker;
        return !string.IsNullOrWhiteSpace(rawUrl) && Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri) && TryDetectSource(uri, out source);
    }

    public static bool IsAllowedSourceUri(Uri? uri) => TryDetectSource(uri, out _);

    public static bool IsAllowedImageDownloadUri(Uri? uri, WebSourceKind source) {
        if (uri is not { IsAbsoluteUri: true, Scheme: "https" or "http" }) return false;
        if (HasTraversal(uri.AbsolutePath)) return false;
        if (source == WebSourceKind.TierMaker) return MatchHost(uri.Host, "tiermaker.com");
        if (uri.HostNameType != UriHostNameType.Dns || !uri.Host.Contains('.')) return false;
        var h = uri.Host.ToLowerInvariant();
        if (h == "localhost" || h.EndsWith(".localhost") || h.EndsWith(".local") || h.EndsWith(".internal") || h.EndsWith(".home.arpa")) return false;
        return true;
    }

    public static string? ResolveGridsFunImageUrl(string? raw) {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = WebUtility.HtmlDecode(raw).Trim();
        if (s.Length == 0 || s.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) || s.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || s.Contains('\0')) return null;
        if (s.StartsWith("//", StringComparison.Ordinal)) s = "https:" + s;
        else if (s.StartsWith('/')) s = GridsFunBaseUrl + s;
        if (HasTraversal(s)) return null;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri) || !IsAllowedImageDownloadUri(uri, WebSourceKind.GridsFun)) return null;
        return uri.AbsoluteUri;
    }

    public static bool IsPlaceholderThumbnail(string? url) =>
        string.IsNullOrWhiteSpace(url) || url.Contains("tiermaker-icon.png", StringComparison.OrdinalIgnoreCase) || url.Contains("tiermaker-logo-og.png", StringComparison.OrdinalIgnoreCase);

    public static bool TryResolveAddressInput(string? input, out string url) =>
        TryResolveAddressInput(input, WebSourceKind.TierMaker, out url);

    public static bool TryResolveAddressInput(string? input, WebSourceKind activeSource, out string url) {
        var trimmed = (input ?? "").Trim();
        var src = WebSources.Get(activeSource);
        if (trimmed.Length == 0) { url = src.HomeUrl; return true; }
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
            if (ResolveUrl(trimmed) is { } resolved) { url = resolved; return true; }
            url = ""; return false;
        }
        if (trimmed.StartsWith('/')) {
            if (ResolveUrl(src.HomeUrl.TrimEnd('/') + trimmed) is { } resolved) { url = resolved; return true; }
            url = ""; return false;
        }
        if (StartsWithHost(trimmed, "grids.fun") || StartsWithHost(trimmed, "www.grids.fun")
            || StartsWithHost(trimmed, "tiermaker.com") || StartsWithHost(trimmed, "www.tiermaker.com")) {
            if (ResolveUrl("https://" + trimmed) is { } resolved) { url = resolved; return true; }
            url = ""; return false;
        }
        url = string.Format(CultureInfo.InvariantCulture, src.SearchUrlTemplate, Uri.EscapeDataString(trimmed));
        return true;

        static bool StartsWithHost(string s, string host) =>
            s.Equals(host, StringComparison.OrdinalIgnoreCase) || s.StartsWith(host + "/", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith(host + "?", StringComparison.OrdinalIgnoreCase) || s.StartsWith(host + "#", StringComparison.OrdinalIgnoreCase);
    }

    public static string? ResolveUrl(string? raw) {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = WebUtility.HtmlDecode(raw).Trim();
        if (s.Length == 0 || s.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) || s.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || s.Contains('\0')) return null;
        if (s.StartsWith("//", StringComparison.Ordinal)) s = "https:" + s;
        else if (s.StartsWith('/')) s = BaseUrl + s;
        if (HasTraversal(s)) return null;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri) || !IsAllowedSourceUri(uri)) return null;
        return uri.Scheme == Uri.UriSchemeHttp ? new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.AbsoluteUri : uri.AbsoluteUri;
    }

    public static bool TryParseGridsFunUrl(string? rawUrl, out GridsFunTarget target) {
        target = null!;
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        var raw = WebUtility.HtmlDecode(rawUrl).Trim();
        if (raw.StartsWith("grids.fun/", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("www.grids.fun/", StringComparison.OrdinalIgnoreCase))
            raw = "https://" + raw;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || !TryDetectSource(uri, out var src) || src != WebSourceKind.GridsFun) return false;
        if (uri.Host.Equals("api.grids.fun", StringComparison.OrdinalIgnoreCase)) return false;

        var segs = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segs.Length == 3 && segs[0].Equals("u", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(Uri.UnescapeDataString(segs[2]), out var ugGuid)) {
            var id = ugGuid.ToString("D");
            target = new(GridsFunTargetKind.UserGrid, id, UserGridId: id, RoutePrefix: "u");
            return true;
        }
        if (segs.Length == 2 && GridsFunTemplatePrefixes.Contains(segs[0])) {
            var slug = Uri.UnescapeDataString(segs[1]);
            if (!IsSafeSlug(slug) || slug.Equals("templates", StringComparison.OrdinalIgnoreCase)) return false;
            var query = ParseQueryParams(uri.Query);
            string? listSlug = query.TryGetValue("list", out var ls) && IsSafeSlug(ls) ? ls : null;
            string? ugId = query.TryGetValue("ug", out var ug) && Guid.TryParse(ug, out var parsedUg) ? parsedUg.ToString("D") : null;
            target = new(ugId is not null ? GridsFunTargetKind.UserGrid : GridsFunTargetKind.Template, slug, listSlug, ugId, segs[0].ToLowerInvariant());
            return true;
        }
        return false;
    }

    public static bool IsImportableUrl(string? rawUrl, out WebSourceKind source, out bool isFilledList) {
        if (TryParseGridsFunUrl(rawUrl, out var gt)) {
            source = WebSourceKind.GridsFun;
            isFilledList = gt.Kind == GridsFunTargetKind.UserGrid || !string.IsNullOrWhiteSpace(gt.UserGridId);
            return true;
        }
        if (TryExtractSlugFromInput(rawUrl, out _)) {
            source = WebSourceKind.TierMaker; isFilledList = false; return true;
        }
        source = WebSourceKind.TierMaker; isFilledList = false; return false;
    }

    public static bool TryExtractSlugFromInput(string? input, out string slug) {
        slug = "";
        if (string.IsNullOrWhiteSpace(input)) return false;
        var raw = WebUtility.HtmlDecode(input).Trim();
        string path;
        if (raw.StartsWith('/')) { var q = raw.IndexOfAny(['?', '#']); path = q >= 0 ? raw[..q] : raw; }
        else if (raw.StartsWith("tiermaker.com/", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("www.tiermaker.com/", StringComparison.OrdinalIgnoreCase)) {
            if (!Uri.TryCreate("https://" + raw, UriKind.Absolute, out var u) || !MatchHost(u.Host, "tiermaker.com")) return false;
            path = u.AbsolutePath;
        }
        else if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && MatchHost(uri.Host, "tiermaker.com")) path = uri.AbsolutePath;
        else return false;

        var segs = path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segs.Length == 2 && segs[0].Equals("create", StringComparison.OrdinalIgnoreCase) && IsSafeSlug(Uri.UnescapeDataString(segs[1]))) {
            slug = Uri.UnescapeDataString(segs[1]); return true;
        }
        if (segs.Length == 3 && segs[0].Equals("categories", StringComparison.OrdinalIgnoreCase)) {
            var (cat, cand) = (Uri.UnescapeDataString(segs[1]), Uri.UnescapeDataString(segs[2]));
            if (!cat.Equals("tier-lists", StringComparison.OrdinalIgnoreCase) && !cand.Equals("tier-lists", StringComparison.OrdinalIgnoreCase) && IsSafeSlug(cat) && IsSafeSlug(cand)) {
                slug = cand; return true;
            }
        }
        return false;
    }

    public static bool TryParseCssColorToHex(string? cssColor, out string hex) {
        hex = "";
        if (string.IsNullOrWhiteSpace(cssColor)) return false;
        var s = cssColor.Trim();
        if (HexColorRx().Match(s) is { Success: true } hm) {
            var h = hm.Groups["h"].Value.ToUpperInvariant();
            hex = h.Length == 6 ? "#" + h : $"#{h[0]}{h[0]}{h[1]}{h[1]}{h[2]}{h[2]}";
            return true;
        }
        if (RgbColorRx().Match(s) is { Success: true } rgb) {
            if (rgb.Groups["a"].Success && !string.IsNullOrWhiteSpace(rgb.Groups["a"].Value)) {
                var a = rgb.Groups["a"].Value.Trim();
                var alpha = a.EndsWith('%')
                    ? (double.TryParse(a[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ap) ? ap / 100.0 : 1.0)
                    : (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var av) ? av : 1.0);
                if (alpha <= 0.001) return false;
            }
            if (Ch(rgb.Groups["r"].Value, out var r) && Ch(rgb.Groups["g"].Value, out var g) && Ch(rgb.Groups["b"].Value, out var b)) {
                hex = $"#{r:X2}{g:X2}{b:X2}"; return true;
            }
        }
        return false;
        static bool Ch(string raw, out byte v) { v = 0; if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || !double.IsFinite(d)) return false; v = (byte)Math.Clamp((int)Math.Round(d), 0, 255); return true; }
    }

    public static IReadOnlyList<string> ParseTemplatesV2Json(string json, string baseTierImagePath) {
        if (string.IsNullOrWhiteSpace(json)) return [];
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0) return [];
        List<string> results = []; HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        var basePath = (baseTierImagePath ?? "").Trim().TrimEnd('/');
        for (var i = doc.RootElement[0].ValueKind == JsonValueKind.String ? 1 : 0; i < doc.RootElement.GetArrayLength(); i++) {
            var el = doc.RootElement[i];
            var raw = el.ValueKind == JsonValueKind.String ? el.GetString() : el.ValueKind == JsonValueKind.Object && el.TryGetProperty("src", out var sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() : null;
            if (ResolveCandidate(raw, basePath) is { } r && seen.Add(r)) results.Add(r);
        }
        return results;
    }

    public static WebTemplateDetails ParseGridsFunTemplateJson(
        string templateJson, string pageUrl, IReadOnlyList<WebItemSeed> starterItems,
        string? categoryName = null, string? coverImageUrl = null, string? catalogNote = null) {
        if (string.IsNullOrWhiteSpace(templateJson)) throw new InvalidDataException("Template payload was empty.");
        using var doc = JsonDocument.Parse(templateJson);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Template payload was not a JSON object.");

        var slug = Str(root, "slug").Trim();
        var title = Clean(Str(root, "title"));
        if (string.IsNullOrWhiteSpace(title)) title = string.IsNullOrWhiteSpace(slug) ? "Imported Template" : TitleFromSlug(slug);
        var desc = Clean(Str(root, "description"));
        var templateType = Str(root, "templateType").Trim().ToLowerInvariant();
        var (layout, layoutOpts, tiers, _) = MapGridsFunLayout(root, templateType);
        var cover = ResolveGridsFunImageUrl(coverImageUrl);
        var imgUrls = starterItems.Select(i => i.ImageUrl).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        return new(slug, title, desc, Clean(categoryName), pageUrl, cover, "", "", "", AspectRatioPreset.Auto, tiers, imgUrls,
            WebSourceKind.GridsFun, layout, layoutOpts, starterItems, null, null, catalogNote);
    }

    public static WebTemplateDetails ParseGridsFunUserGridJson(string userGridJson, string pageUrl) {
        if (string.IsNullOrWhiteSpace(userGridJson)) throw new InvalidDataException("List payload was empty.");
        using var doc = JsonDocument.Parse(userGridJson);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("List payload was not a JSON object.");

        var slug = Str(root, "templateSlug").Trim();
        if (string.IsNullOrWhiteSpace(slug)) slug = Str(root, "id").Trim();
        var title = Clean(Str(root, "title"));
        if (string.IsNullOrWhiteSpace(title)) title = string.IsNullOrWhiteSpace(slug) ? "Imported List" : TitleFromSlug(slug);
        var desc = Clean(Str(root, "description"));
        var cover = ResolveGridsFunImageUrl(Str(root, "coverImageUrl"));
        var templateType = Str(root, "templateType").Trim().ToLowerInvariant();
        var (layout, layoutOpts, tiers, rowIdToTierIdx) = MapGridsFunLayout(root, templateType);

        // Parse sharedItems preserving slot indices (null = empty grid cell).
        List<WebItemSeed?> sharedSlots = [];
        Dictionary<string, WebItemSeed> byId = new(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("sharedItems", out var siEl) && siEl.ValueKind == JsonValueKind.Array) {
            foreach (var it in siEl.EnumerateArray()) {
                if (it.ValueKind != JsonValueKind.Object) { sharedSlots.Add(null); continue; }
                var id = Str(it, "listItemId").Trim();
                if (id.Length == 0) id = Str(it, "id").Trim();
                var name = Clean(Str(it, "name"));
                var pic = ResolveGridsFunImageUrl(Str(it, "picture"));
                var seed = new WebItemSeed(name, pic);
                sharedSlots.Add(seed);
                if (id.Length > 0 && !byId.ContainsKey(id)) byId[id] = seed;
            }
        }

        List<WebItemSeed> items = [];
        List<WebTierPlacement> tierPlacements = [];
        List<WebPlanePlacement> planePlacements = [];

        if (templateType is "tier" or "pyramid") {
            HashSet<string> seenPlacedIds = new(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("tierRows", out var trEl) && trEl.ValueKind == JsonValueKind.Array) {
                foreach (var row in trEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object)) {
                    var rowId = Str(row, "id").Trim();
                    if (!row.TryGetProperty("itemIds", out var idsEl) || idsEl.ValueKind != JsonValueKind.Array) continue;
                    var isUnplaced = rowId.Equals("pyramid-unplaced", StringComparison.OrdinalIgnoreCase);
                    var hasTier = !isUnplaced && rowIdToTierIdx.TryGetValue(rowId, out var tIdx);
                    var tierIdx = hasTier ? rowIdToTierIdx[rowId] : -1;
                    foreach (var idEl in idsEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)) {
                        var id = idEl.GetString()?.Trim() ?? "";
                        if (id.Length == 0 || !byId.TryGetValue(id, out var seed)) continue;
                        var itemIdx = items.Count;
                        items.Add(seed);
                        seenPlacedIds.Add(id);
                        if (hasTier) tierPlacements.Add(new(tierIdx, itemIdx));
                    }
                }
            }
            foreach (var (id, seed) in byId)
                if (!seenPlacedIds.Contains(id)) items.Add(seed);
        }
        else if (templateType == "compass") {
            HashSet<string> seenPlacedIds = new(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("placements", out var plEl) && plEl.ValueKind == JsonValueKind.Array) {
                foreach (var p in plEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object)) {
                    var id = Str(p, "listItemId").Trim();
                    if (id.Length == 0 || !byId.TryGetValue(id, out var seed)) continue;
                    if (!TryDouble(p, "x", out var gx) || !TryDouble(p, "y", out var gy)) continue;
                    var x = Math.Clamp((gx + 100.0) / 200.0, 0.0, 1.0);
                    var y = Math.Clamp((100.0 - gy) / 200.0, 0.0, 1.0);
                    planePlacements.Add(new(items.Count, x, y));
                    items.Add(seed);
                    seenPlacedIds.Add(id);
                }
            }
            foreach (var (id, seed) in byId)
                if (!seenPlacedIds.Contains(id)) items.Add(seed);
        }
        else if (templateType == "alignment") {
            var rawCols = Int(root, "columns", layoutOpts.AlignmentColumns.Count);
            var clampedCols = layoutOpts.AlignmentColumns.Count;
            var clampedRows = layoutOpts.AlignmentRows.Count;
            for (var i = 0; i < sharedSlots.Count; i++) {
                if (sharedSlots[i] is not { } seed) continue;
                var itemIdx = items.Count;
                items.Add(seed);
                var cols = Math.Max(1, rawCols);
                var (r, c) = (i / cols, i % cols);
                if (r < clampedRows && c < clampedCols) {
                    var tIdx = r * clampedCols + c;
                    if (tIdx < tiers.Count) tierPlacements.Add(new(tIdx, itemIdx));
                }
            }
        }
        else if (templateType is "ranking" or "top9") {
            for (var i = 0; i < sharedSlots.Count; i++) {
                if (sharedSlots[i] is not { } seed) continue;
                var itemIdx = items.Count;
                items.Add(seed);
                if (i < tiers.Count) tierPlacements.Add(new(i, itemIdx));
            }
        }
        else {
            var rawRows = Int(root, "rows", 0);
            var isGroupRows = templateType == "group" && rawRows > 0 && tiers.Count == rawRows && sharedSlots.Count > tiers.Count;
            for (var i = 0; i < sharedSlots.Count; i++) {
                if (sharedSlots[i] is not { } seed) continue;
                var itemIdx = items.Count;
                items.Add(seed);
                var tIdx = isGroupRows ? i / 4 : i;
                if (tIdx >= 0 && tIdx < tiers.Count) tierPlacements.Add(new(tIdx, itemIdx));
            }
        }

        var imgUrls = items.Select(i => i.ImageUrl).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new(slug, title, desc, "", pageUrl, cover, "", "", "", AspectRatioPreset.Auto, tiers, imgUrls,
            WebSourceKind.GridsFun, layout, layoutOpts, items, tierPlacements, planePlacements);

        static bool TryDouble(JsonElement o, string k, out double v) {
            v = 0;
            if (!o.TryGetProperty(k, out var p) || p.ValueKind != JsonValueKind.Number || !p.TryGetDouble(out v) || !double.IsFinite(v)) return false;
            return true;
        }
    }

    private static (TierListLayout Layout, LayoutOptions Options, List<TierDefinition> Tiers, Dictionary<string, int> RowIdToTierIdx) MapGridsFunLayout(JsonElement root, string templateType) {
        var opts = new LayoutOptions();
        List<TierDefinition> tiers = [];
        Dictionary<string, int> rowMap = new(StringComparer.OrdinalIgnoreCase);
        var prompts = ReadStringList(root, "prompts");
        var rows = Int(root, "rows", 1);
        var cols = Int(root, "columns", 1);

        if (templateType is "tier" or "pyramid") {
            var layout = templateType == "pyramid" ? TierListLayout.Pyramid : TierListLayout.Classic;
            if (root.TryGetProperty("tierRows", out var trEl) && trEl.ValueKind == JsonValueKind.Array) {
                foreach (var r in trEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object)) {
                    var id = Str(r, "id").Trim();
                    if (templateType == "pyramid" && id.Equals("pyramid-unplaced", StringComparison.OrdinalIgnoreCase)) continue;
                    var name = Clean(Str(r, "label"));
                    var color = TryParseCssColorToHex(Str(r, "color"), out var hx) ? hx : WebImportPalettes.EzMuted[tiers.Count % WebImportPalettes.EzMuted.Length];
                    if (id.Length > 0) rowMap[id] = tiers.Count;
                    tiers.Add(new() { Name = string.IsNullOrWhiteSpace(name) ? $"Tier {tiers.Count + 1}" : name, Color = color });
                }
            }
            if (tiers.Count == 0) tiers = TierListDocument.CreateDefaultTierDefinitions(layout);
            return (layout, opts, tiers, rowMap);
        }
        if (templateType == "alignment") {
            var cCount = Math.Clamp(cols, 2, 5);
            var rCount = Math.Clamp(rows, 2, 5);
            var colLabels = prompts.Take(cCount).Select((s, i) => string.IsNullOrWhiteSpace(s) ? $"Col {i + 1}" : s).ToList();
            var rowLabels = prompts.Skip(cols).Take(rCount).Select((s, i) => string.IsNullOrWhiteSpace(s) ? $"Row {i + 1}" : s).ToList();
            while (colLabels.Count < cCount) colLabels.Add($"Col {colLabels.Count + 1}");
            while (rowLabels.Count < rCount) rowLabels.Add($"Row {rowLabels.Count + 1}");
            opts.AlignmentColumns = colLabels; opts.AlignmentRows = rowLabels;
            opts.ShowGridTierLabels = false; opts.ShowAlignmentHeaders = true;
            opts.Normalize();
            var tmp = new TierListDocument { Layout = TierListLayout.AlignmentChart, LayoutOptions = opts.Clone() };
            tmp.EnsureAlignmentDimensions();
            return (TierListLayout.AlignmentChart, opts, tmp.Tiers.Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList(), rowMap);
        }
        if (templateType == "compass") {
            if (prompts.Count >= 1 && !string.IsNullOrWhiteSpace(prompts[0])) opts.QuadrantTopLabel = prompts[0];
            if (prompts.Count >= 2 && !string.IsNullOrWhiteSpace(prompts[1])) opts.QuadrantRightLabel = prompts[1];
            if (prompts.Count >= 3 && !string.IsNullOrWhiteSpace(prompts[2])) opts.QuadrantBottomLabel = prompts[2];
            if (prompts.Count >= 4 && !string.IsNullOrWhiteSpace(prompts[3])) opts.QuadrantLeftLabel = prompts[3];
            opts.QuadrantCornerLabels = ["", "", "", ""];
            opts.ShowQuadrantLabels = true;
            opts.Normalize();
            return (TierListLayout.QuadrantChart, opts, tiers, rowMap);
        }
        if (templateType is "ranking" or "top9") {
            var size = Int(root, "rankingSize", templateType == "top9" ? 9 : 10);
            var count = Math.Clamp(prompts.Count > 0 ? prompts.Count : size, 1, 50);
            for (var i = 0; i < count; i++) {
                var lbl = i < prompts.Count && !string.IsNullOrWhiteSpace(prompts[i]) ? prompts[i] : $"#{i + 1}";
                tiers.Add(new() { Name = lbl, Color = WebImportPalettes.EzMuted[i % WebImportPalettes.EzMuted.Length] });
            }
            return (TierListLayout.RankedList, opts, tiers, rowMap);
        }

        // prompt, group, bingo, vs, or fallback -> Grid
        opts.GridColumns = Math.Clamp(cols > 1 ? cols : 3, 2, 4);
        opts.ShowGridTierLabels = true;
        opts.Normalize();
        if (prompts.Count > 0) {
            for (var i = 0; i < prompts.Count; i++)
                tiers.Add(new() { Name = string.IsNullOrWhiteSpace(prompts[i]) ? $"#{i + 1}" : prompts[i], Color = WebImportPalettes.EzMuted[i % WebImportPalettes.EzMuted.Length] });
        }
        else {
            var n = Math.Clamp(Math.Max(1, rows) * Math.Max(1, cols), 1, 25);
            for (var i = 0; i < n; i++)
                tiers.Add(new() { Name = $"#{i + 1}", Color = WebImportPalettes.EzMuted[i % WebImportPalettes.EzMuted.Length] });
        }
        return (TierListLayout.Grid, opts, tiers, rowMap);

        static List<string> ReadStringList(JsonElement o, string k) {
            List<string> list = [];
            if (o.TryGetProperty(k, out var el) && el.ValueKind == JsonValueKind.Array)
                foreach (var it in el.EnumerateArray())
                    list.Add(it.ValueKind == JsonValueKind.String ? Clean(it.GetString()) : "");
            return list;
        }
    }

    public static WebTemplateDetails ParseExtractedPageJson(string json) {
        if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("Extracted page payload was empty.");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Extracted page payload was not a JSON object.");

        var rawSlug = Str(root, "slug").Trim();
        var slug = IsSafeSlug(rawSlug) ? rawSlug : (TryExtractSlugFromInput(Str(root, "url"), out var es) ? es : "");
        if (string.IsNullOrWhiteSpace(slug)) throw new InvalidDataException("Could not determine a template identifier from the current page.");

        var title = StripSuffix(Clean(Str(root, "title")), " Tier List Maker");
        if (string.IsNullOrWhiteSpace(title)) {
            title = StripPrefix(StripSuffix(Clean(Str(root, "ogTitle")), " Tier List"), "Create a ");
        }
        if (string.IsNullOrWhiteSpace(title)) title = TitleFromSlug(slug);

        var basePath = Str(root, "baseImagePath").Trim();
        if (string.IsNullOrEmpty(basePath)) basePath = $"/images/chart/chart/{slug}";
        var cover = ResolveUrl(Str(root, "coverImageUrl")) is { } rc && !IsPlaceholderThumbnail(rc) ? rc : null;
        var aspect = Str(root, "aspectHint").Trim().ToLowerInvariant() switch {
            "square" => AspectRatioPreset.Square, "landscape" => AspectRatioPreset.Landscape, "portrait" => AspectRatioPreset.Portrait, _ => AspectRatioPreset.Auto
        };

        List<TierDefinition> tiers = [];
        if (root.TryGetProperty("tiers", out var tEl) && tEl.ValueKind == JsonValueKind.Array)
            foreach (var it in tEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object))
                tiers.Add(new() { Name = Clean(Str(it, "name")), Color = TryParseCssColorToHex(Str(it, "color"), out var hx) ? hx : WebImportPalettes.SourceDefault[tiers.Count % WebImportPalettes.SourceDefault.Length] });
        if (tiers.Count == 0)
            tiers.AddRange(DefaultTierNames.Select((n, i) => new TierDefinition { Name = n, Color = WebImportPalettes.SourceDefault[i] }));

        List<string> images = []; HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        var apiJson = Str(root, "templatesV2Json");
        if (!string.IsNullOrWhiteSpace(apiJson))
            try { foreach (var u in ParseTemplatesV2Json(apiJson, basePath)) if (seen.Add(u)) images.Add(u); } catch { }
        if (root.TryGetProperty("domImages", out var dEl) && dEl.ValueKind == JsonValueKind.Array)
            foreach (var el in dEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String))
                if (ResolveCandidate(el.GetString(), basePath.TrimEnd('/')) is { } r && !IsPlaceholderThumbnail(r) && seen.Add(r)) images.Add(r);

        return new(slug, title, Clean(Str(root, "description")), Clean(Str(root, "category")), $"{BaseUrl}/create/{Uri.EscapeDataString(slug)}",
            cover, basePath, Str(root, "dateLastEdited").Trim(), Str(root, "variation").Trim(), aspect, tiers, images, WebSourceKind.TierMaker);

        static string StripPrefix(string v, string p) => v.StartsWith(p, StringComparison.OrdinalIgnoreCase) ? v[p.Length..].Trim() : v;
        static string StripSuffix(string v, string s) => v.EndsWith(s, StringComparison.OrdinalIgnoreCase) ? v[..^s.Length].Trim() : v;
    }

    public static string BuildExtractScript(string requestId, string msgType) => """
        (async()=>{const requestId=__REQ__,post=o=>window.chrome.webview.postMessage(JSON.stringify(o));try{
        if(!document.querySelector('#tier-container')){const l=[...document.querySelectorAll('a[href*="/create/"]')].map(a=>a.getAttribute('href')||'').find(h=>{try{return /^\/create\/[^/?#]+/.test(new URL(h,location.origin).pathname)}catch{return false}});if(l){post({type:'__MSG__',requestId,ok:true,redirectToCreateUrl:new URL(l,location.origin).href});return}post({type:'__MSG__',requestId,ok:false,error:'Navigate to a supported template page before importing.'});return}
        const meta=k=>document.querySelector(`meta[property="${k}"],meta[name="${k}"]`)?.getAttribute('content')||'';
        let category=document.querySelector('#breadcrumbs a[href*="/categories/"]')?.textContent?.trim()||'';
        if(!category)for(const s of document.querySelectorAll('script[type="application/ld+json"]'))try{const j=JSON.parse(s.textContent||'{}');if(j['@type']==='BreadcrumbList'){category=j.itemListElement?.find(x=>x.position===1)?.name?.trim()||'';if(category)break}}catch{}
        const tiers=[...document.querySelectorAll('#tier-container .tier-row .label-holder')].map(el=>({name:(el.querySelector('.label')?.textContent||el.textContent||'').trim(),color:getComputedStyle(el).backgroundColor||''}));
        let autoW=false,cw=0,ch=0;for(const st of document.querySelectorAll('style')){for(const r of (st.textContent||'').match(/\.character\b[^{]*\{[^}]*\}/gi)||[]){if(/width\s*:\s*auto/i.test(r))autoW=true;const wm=r.match(/width\s*:\s*(\d+(?:\.\d+)?)px/i),hm=r.match(/height\s*:\s*(\d+(?:\.\d+)?)px/i);if(wm)cw=+wm[1];if(hm)ch=+hm[1]}}
        let aspectHint='auto';if(!autoW){let w=cw,h=ch;if(!(w>0&&h>0)){const rc=document.querySelector('.character')?.getBoundingClientRect();if(rc&&rc.width>0&&rc.height>0){w=rc.width;h=rc.height}}if(w>0&&h>0){const q=w/h;aspectHint=q>=0.88&&q<=1.12?'square':q>1.15?'landscape':q<0.85?'portrait':'auto'}}
        let baseImagePath=typeof window.baseTierImagePath==='string'?window.baseTierImagePath:'',dateLastEdited=typeof window.dateLastEdited==='string'?window.dateLastEdited:'',slug='',variation='';
        for(const sc of document.querySelectorAll('script:not([src])')){const t=sc.textContent||'';if(!baseImagePath){const m=t.match(/baseTierImagePath\s*=\s*["']([^"']+)["']/i);if(m)baseImagePath=m[1]}if(!dateLastEdited){const m=t.match(/dateLastEdited\s*=\s*["']([^"']*)["']/i);if(m)dateLastEdited=m[1]}if(!slug){const m=t.match(/tierSystem\.initList\(\s*["'][^"']*["']\s*,\s*["']([^"']+)["'](?:\s*,\s*["']([^"']*)["'])?\s*\)/i);if(m){slug=m[1];variation=m[2]||''}}}
        if(!slug){const m=location.pathname.match(/^\/create\/([^/?#]+)/i);if(m)slug=decodeURIComponent(m[1])}
        const scanDom=()=>{const out=[],seen=new Set();for(const el of document.querySelectorAll('#create-image-carousel .character,#tier-container .tier .character')){let src=el.querySelector('img.draggable-filler')?.getAttribute('src')||'';if(!src){const bm=(el.style?.backgroundImage||getComputedStyle(el).backgroundImage||'').match(/url\(\s*["']?([^"')]+)["']?\s*\)/i);if(bm)src=bm[1]}if(!src||src.startsWith('data:'))continue;try{const u=new URL(src,location.origin).href;if(!seen.has(u)){seen.add(u);out.push(u)}}catch{}}return out};
        let templatesV2Json='';if(slug)try{const r=await fetch(`/api/?type=templates-v2&id=${encodeURIComponent(slug)}&lastEdited=${encodeURIComponent(dateLastEdited)}&variation=${encodeURIComponent(variation)}`,{credentials:'same-origin'});if(r.ok)templatesV2Json=await r.text()}catch{}
        let domImages=scanDom();for(let i=0;!templatesV2Json&&domImages.length===0&&i<5;i++){await new Promise(r=>setTimeout(r,300));domImages=scanDom()}
        post({type:'__MSG__',requestId,ok:true,payload:{url:location.href,slug,title:document.querySelector('h1')?.textContent?.trim()||'',ogTitle:meta('og:title'),description:meta('description')||meta('og:description'),category,coverImageUrl:meta('og:image'),baseImagePath,dateLastEdited,variation,aspectHint,tiers,domImages,templatesV2Json}})
        }catch(err){post({type:'__MSG__',requestId,ok:false,error:String(err)})}})();
        """.Replace("__REQ__", JsonSerializer.Serialize(requestId)).Replace("__MSG__", msgType);

    private static string? ResolveCandidate(string? raw, string basePath) {
        var t = raw?.Trim();
        if (string.IsNullOrWhiteSpace(t) || t.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return null;
        var cand = t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("//", StringComparison.Ordinal) || t.StartsWith('/') ? t
            : t.Contains("tiermaker.com/", StringComparison.OrdinalIgnoreCase) ? "https://" + t.TrimStart('/')
            : !string.IsNullOrEmpty(basePath) ? $"{basePath}/{t.TrimStart('/')}" : null;
        return ResolveUrl(cand);
    }

    private static Dictionary<string, string> ParseQueryParams(string query) {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query)) return map;
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)) {
            var eq = part.IndexOf('=');
            var k = Uri.UnescapeDataString((eq >= 0 ? part[..eq] : part).Replace('+', ' '));
            var v = eq >= 0 ? Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' ')) : "";
            if (k.Length > 0 && !map.ContainsKey(k)) map[k] = v;
        }
        return map;
    }

    private static string Str(JsonElement o, string k) => o.TryGetProperty(k, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";
    private static int Int(JsonElement o, string k, int fallback) => o.TryGetProperty(k, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v) ? v : fallback;
    private static string TitleFromSlug(string slug) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(slug.Replace('-', ' ').Replace('_', ' ').Trim());
    private static bool HasTraversal(string s) { var p = s.IndexOfAny(['?', '#']) is >= 0 and var qi ? s[..qi] : s; return p.Contains("/../", StringComparison.Ordinal) || p.EndsWith("/..", StringComparison.Ordinal); }
    private static bool IsSafeSlug(string s) => s.Length is > 0 and <= 256 && !s.Contains('/') && !s.Contains('\\') && !s.Contains("..", StringComparison.Ordinal) && !s.Any(char.IsControl);
    private static string Clean(string? raw) => string.IsNullOrWhiteSpace(raw) ? "" : WsRx().Replace(WebUtility.HtmlDecode(TagRx().Replace(raw, " ")), " ").Trim();
    internal static bool MatchHost(string host, string allowed) =>
        host.Equals(allowed, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase);
}

public static class WebAdBlocker {
    private static readonly string[] AllowedHosts = ["tiermaker.com", "cloudflare.com", "cdn.jsdelivr.net", "fonts.googleapis.com", "fonts.gstatic.com", "ajax.googleapis.com", "code.jquery.com", "unpkg.com"];
    private static readonly string[] GridsFunAllowedHosts = ["grids.fun", "cloudflare.com", "fonts.googleapis.com", "fonts.gstatic.com", "cdn.jsdelivr.net", "d3k2yw6jm6619g.cloudfront.net", "d15wp900lc4uge.cloudfront.net"];
    private static readonly string[] GridsFunBlockedHosts = [
        "adthrive.com", "cafemedia.com", "raptive.com", "googlesyndication.com", "doubleclick.net",
        "google-analytics.com", "googletagmanager.com", "googletagservices.com", "googleadservices.com",
        "fundingchoicesmessages.google.com", "plausible.io", "amazon-adsystem.com", "adnxs.com",
        "rubiconproject.com", "pubmatic.com", "openx.net", "criteo.com", "criteo.net", "casalemedia.com",
        "indexww.com", "taboola.com", "outbrain.com", "quantserve.com", "scorecardresearch.com",
        "facebook.net", "clarity.ms", "hotjar.com", "adsrvr.org", "id5-sync.com", "33across.com",
        "yieldmo.com", "sharethrough.com", "lijit.com", "tapad.com", "rlcdn.com", "liveramp.com",
        "pubnation.com", "btloader.com", "confiant-integrations.net", "geoedge.be"
    ];
    private static readonly string[] BlockedFirstPartyPaths = ["/includes/tracker.php", "/smartbanner"];

    public const string CosmeticCss =
        ".rail-banners,.header-ads-wrapper,.pn-ads,.adsbygoogle,.smartbanner,[id^=\"tm-left-gutter\"],[id^=\"tm-right-gutter\"],[id^=\"tm-anchor-\"],[id^=\"tm-video-top-right\"],#tm-mp-video-container,#tm-desktop-header,#header-spot,#footer-responsive-wide-anchor,#footer-responsive-wide,#aniBox,#ad-free-header-link,#ncmp-consent-link,#smartbanner,#ta-logos-div,#recs-container,#tm-live-recs-container,[data-pw-desk],[data-pw-mobi],ins.adsbygoogle,.adthrive-ad,.adthrive-sticky-outstream,[class*=\"adthrive\"],[id^=\"AdThrive_\"]{display:none!important}"
        + "#main-container{margin-left:auto!important;margin-right:auto!important}";

    public static bool IsAllowedNavigation(string? rawUrl) =>
        !string.IsNullOrWhiteSpace(rawUrl)
        && (rawUrl.Equals("about:blank", StringComparison.OrdinalIgnoreCase) || rawUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || rawUrl.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            || (Uri.TryCreate(rawUrl, UriKind.Absolute, out var u) && (MatchHost(u.Host, "tiermaker.com") || MatchHost(u.Host, "grids.fun") || MatchHost(u.Host, "cloudflare.com"))));

    public static bool ShouldBlockResource(string? rawUrl, string? pageUrl = null, bool isImageResource = false) {
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        if (rawUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || rawUrl.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            || rawUrl.StartsWith("about:", StringComparison.OrdinalIgnoreCase) || rawUrl.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
            || rawUrl.StartsWith("chrome-extension:", StringComparison.OrdinalIgnoreCase)) return false;
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return true;

        var onGrids = WebTemplateParser.TryDetectSource(pageUrl, out var src) && src == WebSourceKind.GridsFun;
        if (MatchHost(uri.Host, "grids.fun") && uri.AbsolutePath.Equals("/boot.js", StringComparison.OrdinalIgnoreCase)) return true;

        if (onGrids) {
            if (GridsFunBlockedHosts.Any(h => MatchHost(uri.Host, h))) return true;
            if (GridsFunAllowedHosts.Any(h => MatchHost(uri.Host, h))) return false;
            return !isImageResource || !WebTemplateParser.IsAllowedImageDownloadUri(uri, WebSourceKind.GridsFun);
        }

        if (MatchHost(uri.Host, "tiermaker.com"))
            return BlockedFirstPartyPaths.Any(p => uri.AbsolutePath.Contains(p, StringComparison.OrdinalIgnoreCase));
        return !AllowedHosts.Any(h => MatchHost(uri.Host, h));
    }

    public static string BuildCosmeticInitScript(bool enabled) =>
        $"(()=>{{const css={JsonSerializer.Serialize(CosmeticCss)},id='ez-adblock';window.__ezSetAdBlock=on=>{{let s=document.getElementById(id);if(on){{if(!s){{s=document.createElement('style');s.id=id;s.textContent=css;(document.head||document.documentElement)?.appendChild(s);}}}}else s?.remove();}};const apply=()=>window.__ezSetAdBlock({(enabled ? "true" : "false")});apply();document.addEventListener('DOMContentLoaded',apply,{{once:true}});}})();";

    private static bool MatchHost(string host, string allowed) => WebTemplateParser.MatchHost(host, allowed);
}
