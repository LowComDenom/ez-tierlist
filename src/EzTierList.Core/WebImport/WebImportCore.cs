using System.Globalization;
using System.Text.RegularExpressions;

namespace EzTierList.Core.WebImport;

public sealed record WebTemplateDetails(
    string Slug, string Title, string Description, string CategoryName, string TemplateUrl,
    string? CoverImageUrl, string BaseImagePath, string DateLastEdited, string Variation,
    AspectRatioPreset SuggestedAspectRatio, IReadOnlyList<TierDefinition> Tiers, IReadOnlyList<string> ImageUrls);

public sealed record WebImportOptions(
    string? TitleOverride = null, string? DescriptionOverride = null, string? CategoryOverride = null,
    TierListLayout Layout = TierListLayout.Classic, AspectRatioPreset? AspectRatioOverride = null,
    bool UseMutedPalette = false, bool IncludeCoverIcon = true, int MaxParallelDownloads = 10);

public sealed record WebImportProgress(int Completed, int Total, int Failed, string StatusMessage);
public sealed record WebImportResult(TierTemplate Template, int ImportedImageCount, int FailedImageCount, IReadOnlyList<string> Warnings);

public static class WebImportPalettes {
    public static readonly string[] SourceDefault = ["#FF7F7F", "#FFBF7F", "#FFDF7F", "#FFFF7F", "#BFFF7F", "#7FFF7F", "#7FFFFF", "#7FBFFF", "#7F7FFF", "#FF7FFF", "#BF7FBF", "#3B3B3B", "#858585", "#CFCFCF", "#F7F7F7"];
    public static readonly string[] EzMuted = ["#E06C75", "#E59A6B", "#E5C07B", "#98C379", "#61AFEF", "#8A8F98", "#56B6C2", "#81A1C1", "#B48EAD", "#4C566A"];
}

public static partial class WebTemplateParser {
    public const string BaseUrl = "https://tiermaker.com";
    public const string HomeUrl = BaseUrl + "/", CategoriesUrl = BaseUrl + "/categories/";
    private static readonly string[] DefaultTierNames = ["S", "A", "B", "C", "D", "F"];

    [GeneratedRegex(@"^#(?<h>[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")] private static partial Regex HexColorRx();
    [GeneratedRegex(@"^rgba?\(\s*(?<r>\d+(?:\.\d+)?)\s*[,\s]\s*(?<g>\d+(?:\.\d+)?)\s*[,\s]\s*(?<b>\d+(?:\.\d+)?)(?:\s*[,/]\s*(?<a>\d*(?:\.\d+)?%?))?\s*\)$", RegexOptions.IgnoreCase)] private static partial Regex RgbColorRx();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex TagRx();
    [GeneratedRegex(@"\s+")] private static partial Regex WsRx();

    public static bool IsAllowedSourceUri(Uri? uri) =>
        uri is { IsAbsoluteUri: true, Scheme: "https" or "http" }
        && (uri.Host.Equals("tiermaker.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".tiermaker.com", StringComparison.OrdinalIgnoreCase));

    public static bool IsPlaceholderThumbnail(string? url) =>
        string.IsNullOrWhiteSpace(url) || url.Contains("tiermaker-icon.png", StringComparison.OrdinalIgnoreCase) || url.Contains("tiermaker-logo-og.png", StringComparison.OrdinalIgnoreCase);

    public static bool TryResolveAddressInput(string? input, out string url) {
        var trimmed = (input ?? "").Trim();
        if (trimmed.Length == 0) { url = HomeUrl; return true; }
        var isUrl = trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith('/') || trimmed.StartsWith("tiermaker.com", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("www.tiermaker.com", StringComparison.OrdinalIgnoreCase);
        if (!isUrl) { url = $"{BaseUrl}/search/?q={Uri.EscapeDataString(trimmed)}"; return true; }
        var cand = trimmed.StartsWith("tiermaker.com", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("www.tiermaker.com", StringComparison.OrdinalIgnoreCase) ? "https://" + trimmed : trimmed;
        if (ResolveUrl(cand) is { } resolved) { url = resolved; return true; }
        url = ""; return false;
    }

    public static string? ResolveUrl(string? raw) {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = WebUtility.HtmlDecode(raw).Trim();
        if (s.Length == 0 || s.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) || s.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || s.Contains('\0')) return null;
        if (s.StartsWith("//", StringComparison.Ordinal)) s = "https:" + s;
        else if (s.StartsWith('/')) s = BaseUrl + s;
        var pathPart = s.IndexOfAny(['?', '#']) is >= 0 and var qi ? s[..qi] : s;
        if (pathPart.Contains("/../", StringComparison.Ordinal) || pathPart.EndsWith("/..", StringComparison.Ordinal)) return null;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri) || !IsAllowedSourceUri(uri)) return null;
        return uri.Scheme == Uri.UriSchemeHttp ? new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.AbsoluteUri : uri.AbsoluteUri;
    }

    public static bool TryExtractSlugFromInput(string? input, out string slug) {
        slug = "";
        if (string.IsNullOrWhiteSpace(input)) return false;
        var raw = WebUtility.HtmlDecode(input).Trim();
        string path;
        if (raw.StartsWith('/')) { var q = raw.IndexOfAny(['?', '#']); path = q >= 0 ? raw[..q] : raw; }
        else if (raw.StartsWith("tiermaker.com/", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("www.tiermaker.com/", StringComparison.OrdinalIgnoreCase)) {
            if (!Uri.TryCreate("https://" + raw, UriKind.Absolute, out var u) || !IsAllowedSourceUri(u)) return false;
            path = u.AbsolutePath;
        }
        else if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && IsAllowedSourceUri(uri)) path = uri.AbsolutePath;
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
        if (string.IsNullOrWhiteSpace(title)) title = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(slug.Replace('-', ' ').Replace('_', ' ').Trim());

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
            cover, basePath, Str(root, "dateLastEdited").Trim(), Str(root, "variation").Trim(), aspect, tiers, images);

        static string Str(JsonElement o, string k) => o.TryGetProperty(k, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";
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

    private static bool IsSafeSlug(string s) => s.Length is > 0 and <= 256 && !s.Contains('/') && !s.Contains('\\') && !s.Contains("..", StringComparison.Ordinal) && !s.Any(char.IsControl);
    private static string Clean(string? raw) => string.IsNullOrWhiteSpace(raw) ? "" : WsRx().Replace(WebUtility.HtmlDecode(TagRx().Replace(raw, " ")), " ").Trim();
}

public static class WebAdBlocker {
    private static readonly string[] AllowedHosts = ["tiermaker.com", "cloudflare.com", "cdn.jsdelivr.net", "fonts.googleapis.com", "fonts.gstatic.com", "ajax.googleapis.com", "code.jquery.com", "unpkg.com"];
    private static readonly string[] BlockedFirstPartyPaths = ["/includes/tracker.php", "/smartbanner"];

    public const string CosmeticCss =
        ".rail-banners,.header-ads-wrapper,.pn-ads,.adsbygoogle,.smartbanner,[id^=\"tm-left-gutter\"],[id^=\"tm-right-gutter\"],[id^=\"tm-anchor-\"],[id^=\"tm-video-top-right\"],#tm-mp-video-container,#tm-desktop-header,#header-spot,#footer-responsive-wide-anchor,#footer-responsive-wide,#aniBox,#ad-free-header-link,#ncmp-consent-link,#smartbanner,#ta-logos-div,#recs-container,#tm-live-recs-container,[data-pw-desk],[data-pw-mobi],ins.adsbygoogle{display:none!important}"
        + "#main-container{margin-left:auto!important;margin-right:auto!important}";

    public static bool IsAllowedNavigation(string? rawUrl) =>
        !string.IsNullOrWhiteSpace(rawUrl)
        && (rawUrl.Equals("about:blank", StringComparison.OrdinalIgnoreCase) || rawUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || rawUrl.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            || (Uri.TryCreate(rawUrl, UriKind.Absolute, out var u) && (MatchHost(u.Host, "tiermaker.com") || MatchHost(u.Host, "cloudflare.com"))));

    public static bool ShouldBlockResource(string? rawUrl) {
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        if (rawUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || rawUrl.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            || rawUrl.StartsWith("about:", StringComparison.OrdinalIgnoreCase) || rawUrl.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
            || rawUrl.StartsWith("chrome-extension:", StringComparison.OrdinalIgnoreCase)) return false;
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return true;
        if (MatchHost(uri.Host, "tiermaker.com"))
            return BlockedFirstPartyPaths.Any(p => uri.AbsolutePath.Contains(p, StringComparison.OrdinalIgnoreCase));
        return !AllowedHosts.Any(h => MatchHost(uri.Host, h));
    }

    public static string BuildCosmeticInitScript(bool enabled) =>
        $"(()=>{{const css={JsonSerializer.Serialize(CosmeticCss)},id='ez-adblock';window.__ezSetAdBlock=on=>{{let s=document.getElementById(id);if(on){{if(!s){{s=document.createElement('style');s.id=id;s.textContent=css;(document.head||document.documentElement)?.appendChild(s);}}}}else s?.remove();}};const apply=()=>window.__ezSetAdBlock({(enabled ? "true" : "false")});apply();document.addEventListener('DOMContentLoaded',apply,{{once:true}});}})();";

    private static bool MatchHost(string host, string allowed) =>
        host.Equals(allowed, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase);
}
