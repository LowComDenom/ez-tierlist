using System.Globalization;
using System.Text.RegularExpressions;

namespace EzTierList.Core.TierMaker;

public static partial class TierMakerParser {
    public const string BaseUrl = "https://tiermaker.com";

    [GeneratedRegex(@"<div[^>]*class\s*=\s*['""]list-item['""][^>]*>\s*<a[^>]*href\s*=\s*['""](?<href>[^'""]+)['""][^>]*>(?<body>[\s\S]*?)</a>\s*</div>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItemCardRegex();

    [GeneratedRegex(@"<div[^>]*class\s*=\s*['""]cat-header['""][^>]*>(?<text>[\s\S]*?)</div>", RegexOptions.IgnoreCase)]
    private static partial Regex CatHeaderRegex();

    [GeneratedRegex(@"<div[^>]*class\s*=\s*['""]image-count-container['""][^>]*>(?<count>[^<]+)</div>", RegexOptions.IgnoreCase)]
    private static partial Regex ImageCountRegex();

    [GeneratedRegex(@"\bdata-src\s*=\s*['""](?<url>[^'""]+)['""]", RegexOptions.IgnoreCase)]
    private static partial Regex DataSrcRegex();

    [GeneratedRegex(@"background-image\s*:\s*url\(\s*['""]?(?<url>[^'"")]+)['""]?\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex BgUrlRegex();

    [GeneratedRegex(@"<img\b[^>]*\bsrc\s*=\s*['""](?<url>[^'""]+)['""]", RegexOptions.IgnoreCase)]
    private static partial Regex ImgSrcRegex();

    [GeneratedRegex(@"<h3[^>]*>\s*Featured\s+<a[^>]*href\s*=\s*['""]/categories/(?<slug>[^/'""]+)['""][^>]*>(?<name>[^<]+)</a>\s+Templates\s*</h3>", RegexOptions.IgnoreCase)]
    private static partial Regex FeaturedSectionHeadingRegex();

    [GeneratedRegex(@"<div[^>]*id\s*=\s*['""]pagination['""][^>]*>(?<pag>[\s\S]*?)</div>", RegexOptions.IgnoreCase)]
    private static partial Regex PaginationContainerRegex();

    [GeneratedRegex(@"<a[^>]*class\s*=\s*['""][^'""]*pagination[^'""]*['""][^>]*>[\s\S]*?</a>", RegexOptions.IgnoreCase)]
    private static partial Regex PaginationLinkRegex();

    [GeneratedRegex(@"<a[^>]*href\s*=\s*['""][^'""]*[?&]page=(?<page>\d+)[^'""]*['""][^>]*>[^<]*last[^<]*</a>", RegexOptions.IgnoreCase)]
    private static partial Regex LastPageLinkRegex();

    [GeneratedRegex(@"baseTierImagePath\s*=\s*[""'](?<val>[^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex BaseImagePathRegex();

    [GeneratedRegex(@"dateLastEdited\s*=\s*[""'](?<val>[^""']*)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex DateLastEditedRegex();

    [GeneratedRegex(@"tierSystem\.initList\(\s*[""'][^""']*[""']\s*,\s*[""'](?<slug>[^""']+)[""'](?:\s*,\s*[""'](?<var>[^""']*)[""'])?\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex InitListRegex();

    [GeneratedRegex(@"<h1[^>]*>(?<text>[\s\S]*?)</h1>", RegexOptions.IgnoreCase)]
    private static partial Regex H1Regex();

    [GeneratedRegex(@"<meta[^>]+(?:name|property)\s*=\s*[""'](?<key>[^""']+)[""'][^>]+content\s*=\s*[""'](?<val>[^""']*)[""'][^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaKeyContentRegex();

    [GeneratedRegex(@"<meta[^>]+content\s*=\s*[""'](?<val>[^""']*)[""'][^>]+(?:name|property)\s*=\s*[""'](?<key>[^""']+)[""'][^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaContentKeyRegex();

    [GeneratedRegex(@"<div[^>]*id\s*=\s*[""']breadcrumbs[""'][^>]*>(?<bc>[\s\S]*?)</div>", RegexOptions.IgnoreCase)]
    private static partial Regex BreadcrumbsRegex();

    [GeneratedRegex(@"<a[^>]*href\s*=\s*[""']/categories/[^/""']+[""'][^>]*>(?<name>[^<]+)</a>", RegexOptions.IgnoreCase)]
    private static partial Regex CategoryLinkRegex();

    [GeneratedRegex(@"""position""\s*:\s*1\s*,\s*""name""\s*:\s*""(?<name>[^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex JsonLdBreadcrumbPos1Regex();

    [GeneratedRegex(@"<div[^>]*class\s*=\s*[""']label-holder[""'](?<attrs>[^>]*)>\s*<span[^>]*class\s*=\s*[""']label[""'][^>]*>(?<label>[\s\S]*?)</span>\s*</div>", RegexOptions.IgnoreCase)]
    private static partial Regex TierLabelHolderRegex();

    [GeneratedRegex(@"background(?:-color)?\s*:\s*(?<hex>#[0-9a-fA-F]{6})", RegexOptions.IgnoreCase)]
    private static partial Regex InlineBgHexRegex();

    [GeneratedRegex(@"^#(?<r>[0-9a-fA-F])(?<g>[0-9a-fA-F])(?<b>[0-9a-fA-F])$")]
    private static partial Regex ShortHexColorRegex();

    [GeneratedRegex(@"^#(?<hex>[0-9a-fA-F]{6})$")]
    private static partial Regex FullHexColorRegex();

    [GeneratedRegex(@"^rgba?\(\s*(?<r>\d+(?:\.\d+)?)\s*[,\s]\s*(?<g>\d+(?:\.\d+)?)\s*[,\s]\s*(?<b>\d+(?:\.\d+)?)(?:\s*[,/]\s*(?<a>\d*(?:\.\d+)?%?))?\s*\)$", RegexOptions.IgnoreCase)]
    private static partial Regex RgbColorRegex();

    [GeneratedRegex(@"<style[^>]*>(?<css>[\s\S]*?)</style>", RegexOptions.IgnoreCase)]
    private static partial Regex StyleBlockRegex();

    [GeneratedRegex(@"\.character\b[^{]*\{(?<body>[^}]*)\}", RegexOptions.IgnoreCase)]
    private static partial Regex CharacterRuleRegex();

    [GeneratedRegex(@"(?<prop>width|height)\s*:\s*(?<val>auto|\d+(?:\.\d+)?px)", RegexOptions.IgnoreCase)]
    private static partial Regex CssDimensionRegex();

    [GeneratedRegex(@"href\s*=\s*['""](?<href>(?:https?://(?:www\.)?tiermaker\.com)?/create/[^'""#?\s]+)['""]", RegexOptions.IgnoreCase)]
    private static partial Regex CreateHrefRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    public static bool IsAllowedTierMakerUri(Uri? uri) =>
        uri is { IsAbsoluteUri: true }
        && uri.Scheme is "https" or "http"
        && (uri.Host.Equals("tiermaker.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".tiermaker.com", StringComparison.OrdinalIgnoreCase));

    public static bool IsPlaceholderThumbnail(string? url) =>
        string.IsNullOrWhiteSpace(url)
        || url.Contains("tiermaker-icon.png", StringComparison.OrdinalIgnoreCase)
        || url.Contains("tiermaker-logo-og.png", StringComparison.OrdinalIgnoreCase);

    public static string? ResolveUrl(string? raw) {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = WebUtility.HtmlDecode(raw).Trim();
        if (s.Length == 0
            || s.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || s.Contains('\0')) {
            return null;
        }

        if (s.StartsWith("//", StringComparison.Ordinal)) s = "https:" + s;
        else if (s.StartsWith('/')) s = BaseUrl + s;

        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri) || !IsAllowedTierMakerUri(uri))
            return null;

        // Reject traversal path segments while keeping legitimate double slashes or ".." in filenames (e.g. "..png").
        var pathPart = uri.AbsolutePath;
        if (pathPart.Split('/').Any(seg => seg == "..")) return null;

        if (uri.Scheme == Uri.UriSchemeHttp) {
            var builder = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 };
            return builder.Uri.AbsoluteUri;
        }
        return uri.AbsoluteUri;
    }

    public static bool TryExtractSlugFromInput(string? input, out string slug) =>
        TryExtractSlugFromInput(input, out slug, out _);

    public static bool TryExtractSlugFromInput(string? input, out string slug, out string? categoryLandingUrl) {
        slug = "";
        categoryLandingUrl = null;
        if (string.IsNullOrWhiteSpace(input)) return false;

        var raw = WebUtility.HtmlDecode(input).Trim();
        string path;
        if (raw.StartsWith('/')) {
            var qIdx = raw.IndexOfAny(['?', '#']);
            path = qIdx >= 0 ? raw[..qIdx] : raw;
        }
        else if (raw.StartsWith("tiermaker.com/", StringComparison.OrdinalIgnoreCase)
                 || raw.StartsWith("www.tiermaker.com/", StringComparison.OrdinalIgnoreCase)) {
            if (!Uri.TryCreate("https://" + raw, UriKind.Absolute, out var prepended) || !IsAllowedTierMakerUri(prepended))
                return false;
            path = prepended.AbsolutePath;
        }
        else if (Uri.TryCreate(raw, UriKind.Absolute, out var uri)) {
            if (!IsAllowedTierMakerUri(uri)) return false;
            path = uri.AbsolutePath;
        }
        else {
            return false;
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 2 && segments[0].Equals("create", StringComparison.OrdinalIgnoreCase)) {
            var candidate = Uri.UnescapeDataString(segments[1]);
            if (IsSafeSlug(candidate)) {
                slug = candidate;
                return true;
            }
            return false;
        }

        if (segments.Length == 3 && segments[0].Equals("categories", StringComparison.OrdinalIgnoreCase)) {
            var cat = Uri.UnescapeDataString(segments[1]);
            var candidate = Uri.UnescapeDataString(segments[2]);
            if (!cat.Equals("tier-lists", StringComparison.OrdinalIgnoreCase)
                && !candidate.Equals("tier-lists", StringComparison.OrdinalIgnoreCase)
                && IsSafeSlug(cat)
                && IsSafeSlug(candidate)) {
                slug = candidate;
                categoryLandingUrl = $"{BaseUrl}/categories/{Uri.EscapeDataString(cat)}/{Uri.EscapeDataString(candidate)}";
                return true;
            }
        }

        return false;
    }

    public static string? ExtractFirstCreateSlug(string html) {
        if (string.IsNullOrWhiteSpace(html)) return null;
        foreach (Match m in CreateHrefRegex().Matches(html)) {
            if (TryExtractSlugFromInput(m.Groups["href"].Value, out var slug))
                return slug;
        }
        return null;
    }

    public static TierMakerHomePage ParseHomePage(string html) {
        if (string.IsNullOrWhiteSpace(html)) return new([], []);

        var categories = new List<TierMakerCategory>();
        var seenCats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var headings = FeaturedSectionHeadingRegex().Matches(html);
        var catScope = headings.Count > 0 ? html[..headings[0].Index] : html;
        foreach (Match m in ListItemCardRegex().Matches(catScope)) {
            var cat = TryParseCategoryCard(m.Groups["href"].Value, m.Groups["body"].Value);
            if (cat is not null && seenCats.Add(cat.Slug))
                categories.Add(cat);
        }

        var sections = new List<TierMakerFeaturedSection>();
        for (var i = 0; i < headings.Count; i++) {
            var h = headings[i];
            var catSlug = WebUtility.HtmlDecode(h.Groups["slug"].Value).Trim();
            var catName = CleanText(h.Groups["name"].Value);
            var start = h.Index + h.Length;
            var end = i + 1 < headings.Count ? headings[i + 1].Index : html.Length;
            var slice = html[start..end];

            var templates = new List<TierMakerTemplateCard>();
            var seenTpls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in ListItemCardRegex().Matches(slice)) {
                var card = TryParseTemplateCard(m.Groups["href"].Value, m.Groups["body"].Value, catName);
                if (card is not null && seenTpls.Add(card.Slug))
                    templates.Add(card);
            }

            if (templates.Count > 0)
                sections.Add(new(catSlug, catName, templates));
        }

        return new(categories, sections);
    }

    public static IReadOnlyList<TierMakerCategory> ParseCategoriesIndex(string html) {
        if (string.IsNullOrWhiteSpace(html)) return [];

        var scopeStart = html.IndexOf("id=\"category-page\"", StringComparison.OrdinalIgnoreCase);
        if (scopeStart < 0) scopeStart = html.IndexOf("id='category-page'", StringComparison.OrdinalIgnoreCase);
        var scope = scopeStart >= 0 ? html[scopeStart..] : html;

        var list = new List<TierMakerCategory>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in ListItemCardRegex().Matches(scope)) {
            var cat = TryParseCategoryCard(m.Groups["href"].Value, m.Groups["body"].Value);
            if (cat is not null && seen.Add(cat.Slug))
                list.Add(cat);
        }

        list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return list;
    }

    public static TierMakerBrowsePage ParseTemplateCardsPage(string html, int currentPage = 1) {
        currentPage = Math.Max(1, currentPage);
        if (string.IsNullOrWhiteSpace(html)) return new([], currentPage, null, false, false);

        var cards = new List<TierMakerTemplateCard>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in ListItemCardRegex().Matches(html)) {
            var card = TryParseTemplateCard(m.Groups["href"].Value, m.Groups["body"].Value, null);
            if (card is not null && seen.Add(card.Slug))
                cards.Add(card);
        }

        var pagMatch = PaginationContainerRegex().Match(html);
        var pagHtml = pagMatch.Success
            ? pagMatch.Groups["pag"].Value
            : string.Join(" ", PaginationLinkRegex().Matches(html).Select(m => m.Value));

        var hasPrev = currentPage > 1 && pagHtml.Contains("previous", StringComparison.OrdinalIgnoreCase);
        var hasNextLink = pagHtml.Contains("next", StringComparison.OrdinalIgnoreCase);
        // TierMaker emits a "next page >" link even on empty search pages.
        var hasNext = cards.Count > 0 && hasNextLink;

        int? totalPages = null;
        var lastMatch = LastPageLinkRegex().Match(pagHtml);
        if (lastMatch.Success && int.TryParse(lastMatch.Groups["page"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lp) && lp > 0)
            totalPages = lp;

        return new(cards, currentPage, totalPages, hasPrev, hasNext);
    }

    public static TierMakerTemplateDetails ParseTemplatePage(string html, string fallbackSlug) {
        html ??= "";

        var initMatch = InitListRegex().Match(html);
        var slug = initMatch.Success && IsSafeSlug(initMatch.Groups["slug"].Value.Trim())
            ? initMatch.Groups["slug"].Value.Trim()
            : fallbackSlug;
        var variation = initMatch.Success ? initMatch.Groups["var"].Value.Trim() : "";

        var baseImagePath = BaseImagePathRegex().Match(html) is { Success: true } bm
            ? bm.Groups["val"].Value.Trim()
            : $"/images/chart/chart/{slug}";

        var dateLastEdited = DateLastEditedRegex().Match(html) is { Success: true } dm
            ? dm.Groups["val"].Value.Trim()
            : "";

        var meta = ExtractMetaTags(html);

        var title = "";
        var h1Match = H1Regex().Match(html);
        if (h1Match.Success) {
            title = CleanText(h1Match.Groups["text"].Value);
            const string suffix = " Tier List Maker";
            if (title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                title = title[..^suffix.Length].Trim();
        }
        if (string.IsNullOrWhiteSpace(title) && meta.TryGetValue("og:title", out var ogTitle)) {
            title = CleanText(ogTitle);
            if (title.StartsWith("Create a ", StringComparison.OrdinalIgnoreCase))
                title = title["Create a ".Length..].Trim();
            if (title.EndsWith(" Tier List", StringComparison.OrdinalIgnoreCase))
                title = title[..^" Tier List".Length].Trim();
        }
        if (string.IsNullOrWhiteSpace(title))
            title = HumanizeSlug(slug);

        var description = meta.TryGetValue("description", out var md) && !string.IsNullOrWhiteSpace(md)
            ? CleanText(md)
            : meta.TryGetValue("og:description", out var ogd)
                ? CleanText(ogd)
                : "";

        var category = "";
        var bcMatch = BreadcrumbsRegex().Match(html);
        if (bcMatch.Success && CategoryLinkRegex().Match(bcMatch.Groups["bc"].Value) is { Success: true } clm)
            category = CleanText(clm.Groups["name"].Value);
        else if (JsonLdBreadcrumbPos1Regex().Match(html) is { Success: true } ldMatch)
            category = CleanText(ldMatch.Groups["name"].Value);

        string? coverUrl = null;
        if (meta.TryGetValue("og:image", out var ogImg) && ResolveUrl(ogImg) is { } resolvedCover && !IsPlaceholderThumbnail(resolvedCover))
            coverUrl = resolvedCover;

        var tiers = ParseTiers(html);
        var suggestedAspect = DetectAspectRatio(html);

        return new(
            Slug: slug,
            Title: title,
            Description: description,
            CategoryName: category,
            TemplateUrl: $"{BaseUrl}/create/{Uri.EscapeDataString(slug)}",
            CoverImageUrl: coverUrl,
            BaseImagePath: baseImagePath,
            DateLastEdited: dateLastEdited,
            Variation: variation,
            SuggestedAspectRatio: suggestedAspect,
            Tiers: tiers,
            ImageUrls: []);
    }

    public static IReadOnlyList<string> ParseTemplatesV2Json(string json, string baseTierImagePath) {
        if (string.IsNullOrWhiteSpace(json)) return [];

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            return [];

        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var basePath = (baseTierImagePath ?? "").Trim().TrimEnd('/');
        var startIdx = doc.RootElement[0].ValueKind == JsonValueKind.String ? 1 : 0;

        for (var i = startIdx; i < doc.RootElement.GetArrayLength(); i++) {
            var el = doc.RootElement[i];
            string? raw = el.ValueKind switch {
                JsonValueKind.String => el.GetString(),
                JsonValueKind.Object when el.TryGetProperty("src", out var srcProp) && srcProp.ValueKind == JsonValueKind.String => srcProp.GetString(),
                _ => null
            };
            if (string.IsNullOrWhiteSpace(raw)) continue;

            var trimmed = raw.Trim();
            string candidate;
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("//", StringComparison.Ordinal)
                || trimmed.StartsWith('/')) {
                candidate = trimmed;
            }
            else if (trimmed.Contains("tiermaker.com/", StringComparison.OrdinalIgnoreCase)) {
                candidate = "https://" + trimmed.TrimStart('/');
            }
            else if (!string.IsNullOrEmpty(basePath)) {
                candidate = $"{basePath}/{trimmed.TrimStart('/')}";
            }
            else {
                continue;
            }

            if (ResolveUrl(candidate) is { } resolved && seen.Add(resolved))
                results.Add(resolved);
        }

        return results;
    }

    public static bool TryParseCssColorToHex(string? cssColor, out string hex) {
        hex = "";
        if (string.IsNullOrWhiteSpace(cssColor)) return false;
        var s = cssColor.Trim();

        if (FullHexColorRegex().Match(s) is { Success: true } full) {
            hex = "#" + full.Groups["hex"].Value.ToUpperInvariant();
            return true;
        }
        if (ShortHexColorRegex().Match(s) is { Success: true } sh) {
            var (r, g, b) = (sh.Groups["r"].Value.ToUpperInvariant(), sh.Groups["g"].Value.ToUpperInvariant(), sh.Groups["b"].Value.ToUpperInvariant());
            hex = $"#{r}{r}{g}{g}{b}{b}";
            return true;
        }
        if (RgbColorRegex().Match(s) is { Success: true } rgb) {
            if (rgb.Groups["a"].Success && !string.IsNullOrWhiteSpace(rgb.Groups["a"].Value)) {
                var aRaw = rgb.Groups["a"].Value.Trim();
                var alpha = aRaw.EndsWith('%')
                    ? (double.TryParse(aRaw[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ap) ? ap / 100.0 : 1.0)
                    : (double.TryParse(aRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var av) ? av : 1.0);
                if (alpha <= 0.001) return false;
            }
            if (TryChannel(rgb.Groups["r"].Value, out var r)
                && TryChannel(rgb.Groups["g"].Value, out var g)
                && TryChannel(rgb.Groups["b"].Value, out var b)) {
                hex = $"#{r:X2}{g:X2}{b:X2}";
                return true;
            }
        }
        return false;

        static bool TryChannel(string raw, out byte value) {
            value = 0;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || !double.IsFinite(d)) return false;
            value = (byte)Math.Clamp((int)Math.Round(d), 0, 255);
            return true;
        }
    }

    public static TierMakerTemplateDetails ParseExtractedPageJson(string json) {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Extracted TierMaker page payload was empty.");

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Extracted TierMaker page payload was not a JSON object.");

        var url = GetString(root, "url");
        var rawSlug = GetString(root, "slug").Trim();
        var slug = IsSafeSlug(rawSlug)
            ? rawSlug
            : (TryExtractSlugFromInput(url, out var extractedSlug) ? extractedSlug : "");
        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidDataException("Could not determine the TierMaker template slug from the current page.");

        var title = CleanText(GetString(root, "title"));
        const string makerSuffix = " Tier List Maker";
        if (title.EndsWith(makerSuffix, StringComparison.OrdinalIgnoreCase))
            title = title[..^makerSuffix.Length].Trim();

        if (string.IsNullOrWhiteSpace(title)) {
            title = CleanText(GetString(root, "ogTitle"));
            if (title.StartsWith("Create a ", StringComparison.OrdinalIgnoreCase))
                title = title["Create a ".Length..].Trim();
            if (title.EndsWith(" Tier List", StringComparison.OrdinalIgnoreCase))
                title = title[..^" Tier List".Length].Trim();
        }
        if (string.IsNullOrWhiteSpace(title))
            title = HumanizeSlug(slug);

        var description = CleanText(GetString(root, "description"));
        var category = CleanText(GetString(root, "category"));
        var baseImagePath = GetString(root, "baseImagePath").Trim();
        if (string.IsNullOrEmpty(baseImagePath)) baseImagePath = $"/images/chart/chart/{slug}";
        var dateLastEdited = GetString(root, "dateLastEdited").Trim();
        var variation = GetString(root, "variation").Trim();

        string? coverUrl = null;
        if (ResolveUrl(GetString(root, "coverImageUrl")) is { } rc && !IsPlaceholderThumbnail(rc))
            coverUrl = rc;

        var suggestedAspect = GetString(root, "aspectHint").Trim().ToLowerInvariant() switch {
            "square" => AspectRatioPreset.Square,
            "landscape" => AspectRatioPreset.Landscape,
            "portrait" => AspectRatioPreset.Portrait,
            _ => AspectRatioPreset.Auto
        };

        var tiers = new List<TierDefinition>();
        if (root.TryGetProperty("tiers", out var tiersEl) && tiersEl.ValueKind == JsonValueKind.Array) {
            var idx = 0;
            foreach (var item in tiersEl.EnumerateArray()) {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var name = CleanText(GetString(item, "name"));
                var rawColor = GetString(item, "color");
                var hex = TryParseCssColorToHex(rawColor, out var parsedHex)
                    ? parsedHex
                    : TierMakerPalettes.TierMaker[idx % TierMakerPalettes.TierMaker.Length];
                tiers.Add(new() { Name = name, Color = hex });
                idx++;
            }
        }
        if (tiers.Count == 0) {
            string[] defaults = ["S", "A", "B", "C", "D", "F"];
            for (var i = 0; i < defaults.Length; i++)
                tiers.Add(new() { Name = defaults[i], Color = TierMakerPalettes.TierMaker[i] });
        }

        var imageUrls = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var apiJson = GetString(root, "templatesV2Json");
        if (!string.IsNullOrWhiteSpace(apiJson)) {
            try {
                foreach (var u in ParseTemplatesV2Json(apiJson, baseImagePath))
                    if (seen.Add(u)) imageUrls.Add(u);
            }
            catch { }
        }

        if (root.TryGetProperty("domImages", out var domEl) && domEl.ValueKind == JsonValueKind.Array) {
            var basePath = baseImagePath.TrimEnd('/');
            foreach (var el in domEl.EnumerateArray()) {
                if (el.ValueKind != JsonValueKind.String) continue;
                var raw = el.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                var candidate = (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    || raw.StartsWith("//", StringComparison.Ordinal)
                    || raw.StartsWith('/'))
                    ? raw
                    : $"{basePath}/{raw.TrimStart('/')}";
                if (ResolveUrl(candidate) is { } resolved && !IsPlaceholderThumbnail(resolved) && seen.Add(resolved))
                    imageUrls.Add(resolved);
            }
        }

        return new(
            Slug: slug,
            Title: title,
            Description: description,
            CategoryName: category,
            TemplateUrl: $"{BaseUrl}/create/{Uri.EscapeDataString(slug)}",
            CoverImageUrl: coverUrl,
            BaseImagePath: baseImagePath,
            DateLastEdited: dateLastEdited,
            Variation: variation,
            SuggestedAspectRatio: suggestedAspect,
            Tiers: tiers,
            ImageUrls: imageUrls);

        static string GetString(JsonElement obj, string propName) =>
            obj.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.String
                ? prop.GetString() ?? ""
                : "";
    }

    private static TierMakerCategory? TryParseCategoryCard(string rawHref, string body) {
        var href = WebUtility.HtmlDecode(rawHref).Trim();
        var qIdx = href.IndexOfAny(['?', '#']);
        if (qIdx >= 0) href = href[..qIdx];

        const string prefix = "/categories/";
        var path = href;
        if (Uri.TryCreate(href, UriKind.Absolute, out var abs)) {
            if (!IsAllowedTierMakerUri(abs)) return null;
            path = abs.AbsolutePath;
        }
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;

        var slug = path[prefix.Length..].Trim('/');
        if (slug.Length == 0 || slug.Contains('/') || !IsSafeSlug(slug)) return null;

        var name = ExtractCardTitle(body);
        if (string.IsNullOrWhiteSpace(name)) return null;

        return new(slug, name, ExtractCardThumbnail(body));
    }

    private static TierMakerTemplateCard? TryParseTemplateCard(string rawHref, string body, string? categoryName) {
        if (!TryExtractSlugFromInput(rawHref, out var slug)) return null;

        var title = ExtractCardTitle(body);
        if (string.IsNullOrWhiteSpace(title)
            || title.Equals("Create New Template", StringComparison.OrdinalIgnoreCase)
            || title.StartsWith("See All ", StringComparison.OrdinalIgnoreCase)) {
            return null;
        }

        int? count = null;
        var cm = ImageCountRegex().Match(body);
        if (cm.Success && int.TryParse(cm.Groups["count"].Value.Trim(), NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0)
            count = parsed;

        return new(slug, title, $"{BaseUrl}/create/{Uri.EscapeDataString(slug)}", ExtractCardThumbnail(body), count, categoryName);
    }

    private static string ExtractCardTitle(string body) =>
        CatHeaderRegex().Match(body) is { Success: true } m ? CleanText(m.Groups["text"].Value) : "";

    private static string? ExtractCardThumbnail(string body) {
        if (DataSrcRegex().Match(body) is { Success: true } ds && ResolveUrl(ds.Groups["url"].Value) is { } u1) return u1;
        if (BgUrlRegex().Match(body) is { Success: true } bg && ResolveUrl(bg.Groups["url"].Value) is { } u2) return u2;
        if (ImgSrcRegex().Match(body) is { Success: true } im && ResolveUrl(im.Groups["url"].Value) is { } u3) return u3;
        return null;
    }

    private static Dictionary<string, string> ExtractMetaTags(string html) {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in MetaKeyContentRegex().Matches(html))
            dict.TryAdd(m.Groups["key"].Value.Trim(), m.Groups["val"].Value);
        foreach (Match m in MetaContentKeyRegex().Matches(html))
            dict.TryAdd(m.Groups["key"].Value.Trim(), m.Groups["val"].Value);
        return dict;
    }

    private static List<TierDefinition> ParseTiers(string html) {
        var start = html.IndexOf("id=\"tier-container\"", StringComparison.OrdinalIgnoreCase);
        if (start < 0) start = html.IndexOf("id='tier-container'", StringComparison.OrdinalIgnoreCase);
        var tiers = new List<TierDefinition>();

        if (start >= 0) {
            var end = html.IndexOf("id=\"create-image-carousel\"", start, StringComparison.OrdinalIgnoreCase);
            if (end < 0) end = html.IndexOf("id=\"overlay\"", start, StringComparison.OrdinalIgnoreCase);
            var slice = end > start ? html[start..end] : html[start..];

            var idx = 0;
            foreach (Match m in TierLabelHolderRegex().Matches(slice)) {
                var label = CleanText(m.Groups["label"].Value);
                var attrs = m.Groups["attrs"].Value;
                var hex = InlineBgHexRegex().Match(attrs) is { Success: true } hm
                    ? hm.Groups["hex"].Value.ToUpperInvariant()
                    : TierMakerPalettes.TierMaker[idx % TierMakerPalettes.TierMaker.Length];
                tiers.Add(new() { Name = label, Color = hex });
                idx++;
            }
        }

        if (tiers.Count == 0) {
            string[] defaults = ["S", "A", "B", "C", "D", "F"];
            for (var i = 0; i < defaults.Length; i++)
                tiers.Add(new() { Name = defaults[i], Color = TierMakerPalettes.TierMaker[i] });
        }

        return tiers;
    }

    private static AspectRatioPreset DetectAspectRatio(string html) {
        double? lastW = null, lastH = null;
        var hasAutoWidth = false;

        foreach (Match sm in StyleBlockRegex().Matches(html)) {
            var css = sm.Groups["css"].Value;
            if (!css.Contains(".character", StringComparison.OrdinalIgnoreCase)) continue;

            foreach (Match rm in CharacterRuleRegex().Matches(css)) {
                var body = rm.Groups["body"].Value;
                foreach (Match dm in CssDimensionRegex().Matches(body)) {
                    var prop = dm.Groups["prop"].Value;
                    var val = dm.Groups["val"].Value;
                    if (prop.Equals("width", StringComparison.OrdinalIgnoreCase)) {
                        if (val.Equals("auto", StringComparison.OrdinalIgnoreCase)) hasAutoWidth = true;
                        else if (TryParsePx(val, out var px)) lastW = px;
                    }
                    else if (prop.Equals("height", StringComparison.OrdinalIgnoreCase) && TryParsePx(val, out var hpx)) {
                        lastH = hpx;
                    }
                }
            }
        }

        if (hasAutoWidth) return AspectRatioPreset.Auto;
        if (lastW is > 0 && lastH is > 0) {
            var ratio = lastW.Value / lastH.Value;
            if (ratio is >= 0.88 and <= 1.12) return AspectRatioPreset.Square;
            if (ratio > 1.15) return AspectRatioPreset.Landscape;
            if (ratio < 0.85) return AspectRatioPreset.Portrait;
        }
        return AspectRatioPreset.Auto;

        static bool TryParsePx(string val, out double px) {
            px = 0;
            return val.EndsWith("px", StringComparison.OrdinalIgnoreCase)
                && double.TryParse(val[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out px);
        }
    }

    private static bool IsSafeSlug(string slug) =>
        slug.Length is > 0 and <= 256
        && !slug.Contains('/')
        && !slug.Contains('\\')
        && !slug.Contains("..", StringComparison.Ordinal)
        && !slug.Any(char.IsControl);

    private static string HumanizeSlug(string slug) =>
        string.IsNullOrWhiteSpace(slug)
            ? "TierMaker Template"
            : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(slug.Replace('-', ' ').Replace('_', ' ').Trim());

    private static string CleanText(string? raw) {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var noTags = HtmlTagRegex().Replace(raw, " ");
        return WhitespaceRegex().Replace(WebUtility.HtmlDecode(noTags), " ").Trim();
    }
}
