using System.Text.RegularExpressions;

namespace EzTierList.Core.Storage;

public static partial class WebImageHelper {
    private const long MaxDownloadBytes = 25 * 1024 * 1024;
    private static readonly HttpClient Http = HttpOps.CreateClient(TimeSpan.FromSeconds(20), "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36", "image/webp,image/png,image/jpeg,image/gif,image/*,*/*;q=0.8");

    [GeneratedRegex(@"^SourceURL:(?<url>\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)] private static partial Regex SourceUrlRegex();
    [GeneratedRegex(@"<img\b[^>]*?\bsrc\s*=\s*(?:""(?<src>[^""]+)""|'(?<src>[^']+)'|(?<src>[^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex ImgSrcRegex();
    [GeneratedRegex(@"<img\b[^>]*?\bsrcset\s*=\s*(?:""(?<ss>[^""]+)""|'(?<ss>[^']+)')", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex ImgSrcSetRegex();
    [GeneratedRegex(@"^data:(?<mime>image/[a-z0-9.+-]+)(?:;[^,]*)?;base64,(?<data>.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex DataUriRegex();
    [GeneratedRegex(@"[?&](?:format|fm|ext)=(?<ext>png|jpe?g|webp|gif|bmp|ico)\b", RegexOptions.IgnoreCase)] private static partial Regex QueryFormatRegex();

    public static (List<string> Candidates, string? RefererOrigin) ExtractImageCandidates(string? html, Uri? webLink, string? text) {
        var (list, seen) = (new List<string>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase)); Uri? baseUri = null;
        void Add(string? raw) {
            if (string.IsNullOrWhiteSpace(raw) || WebUtility.HtmlDecode(raw).Trim() is not { Length: > 0 } s) return;
            if (s.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) { if (seen.Add(s)) list.Add(s); return; }
            if (s.StartsWith("//", StringComparison.Ordinal)) s = "https:" + s;
            if (Uri.TryCreate(s, UriKind.Absolute, out var abs) && abs.Scheme is "http" or "https" && seen.Add(abs.AbsoluteUri)) list.Add(abs.AbsoluteUri);
            else if (baseUri is not null && Uri.TryCreate(baseUri, s, out var res) && res.Scheme is "http" or "https" && seen.Add(res.AbsoluteUri)) list.Add(res.AbsoluteUri);
        }
        if (!string.IsNullOrWhiteSpace(html)) {
            if (SourceUrlRegex().Match(html) is { Success: true } m0 && Uri.TryCreate(m0.Groups["url"].Value.Trim(), UriKind.Absolute, out var pb) && pb.Scheme is "http" or "https") baseUri = pb;
            foreach (Match m in ImgSrcRegex().Matches(html)) Add(m.Groups["src"].Value);
            foreach (Match m in ImgSrcSetRegex().Matches(html)) if (m.Groups["ss"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() is { } first) Add(first.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault());
        }
        if (webLink is { IsAbsoluteUri: true, Scheme: "http" or "https" }) Add(webLink.AbsoluteUri);
        if (text?.Trim() is { Length: > 0 } t && (t.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) || t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase))) Add(t);
        return (list, baseUri is not null ? $"{baseUri.Scheme}://{baseUri.Authority}/" : null);
    }

    public static bool TryDecodeDataUri(string uri, out byte[] bytes, out string fileName) {
        bytes = []; fileName = "";
        if (string.IsNullOrWhiteSpace(uri) || DataUriRegex().Match(uri.Trim()) is not { Success: true } m) return false;
        try {
            var raw = Convert.FromBase64String(m.Groups["data"].Value.Trim());
            if (raw.Length is 0 or > (int)MaxDownloadBytes || DetectImageExtension(raw, m.Groups["mime"].Value) is not { } ext) return false;
            bytes = raw; fileName = $"browser-image{ext}"; return true;
        }
        catch { return false; }
    }

    public static string? DetectImageExtension(ReadOnlySpan<byte> data, string? contentType = null, string? urlOrFileName = null) {
        var byMagic = data switch {
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => ".png", [0xFF, 0xD8, 0xFF, ..] => ".jpg",
            [0x47, 0x49, 0x46, 0x38, ..] => ".gif", [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => ".webp",
            [0x42, 0x4D, ..] => ".bmp", [0x00, 0x00, 0x01, 0x00, ..] => ".ico", _ => null
        };
        if (byMagic is not null) return byMagic;
        var i = 0; while (i < data.Length && i < 64 && data[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') i++;
        if (i >= data.Length || data[i] == (byte)'<') return null;
        if (!string.IsNullOrWhiteSpace(contentType)) {
            var mime = contentType.Split(';')[0].Trim().ToLowerInvariant();
            if ((mime switch { "image/png" => ".png", "image/jpeg" or "image/jpg" or "image/pjpeg" => ".jpg", "image/webp" => ".webp", "image/gif" => ".gif", "image/bmp" or "image/x-ms-bmp" => ".bmp", "image/x-icon" or "image/vnd.microsoft.icon" => ".ico", _ => null }) is { } byMime) return byMime;
            if (!mime.StartsWith("application/octet-stream", StringComparison.Ordinal)) return null;
        }
        if (!string.IsNullOrWhiteSpace(urlOrFileName)) {
            var ext = AssetClassifier.NormalizeExtension(Path.GetExtension(Uri.TryCreate(urlOrFileName, UriKind.Absolute, out var u) ? u.AbsolutePath : urlOrFileName));
            if (AssetClassifier.ClassifyExtension(ext) == AssetKind.Image) return ext;
            if (QueryFormatRegex().Match(urlOrFileName) is { Success: true } qm && AssetClassifier.NormalizeExtension(qm.Groups["ext"].Value) is var qe && AssetClassifier.ClassifyExtension(qe) == AssetKind.Image) return qe == ".jpeg" ? ".jpg" : qe;
        }
        return null;
    }

    public static async Task<(byte[] Bytes, string FileName)?> DownloadImageAsync(IEnumerable<string> candidates, string? referer = null, CancellationToken ct = default) {
        foreach (var c in candidates) {
            if (TryDecodeDataUri(c, out var db, out var dn)) return (db, dn);
            if (!Uri.TryCreate(c, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) continue;
            if ((await TryFetchAsync(uri, null, ct) ?? (!string.IsNullOrWhiteSpace(referer) ? await TryFetchAsync(uri, referer, ct) : null)) is { } dl) return dl;
        }
        return null;
    }

    private static async Task<(byte[] Bytes, string FileName)?> TryFetchAsync(Uri uri, string? referer, CancellationToken ct) {
        try {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var refUri)) req.Headers.Referrer = refUri;
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentLength is > MaxDownloadBytes) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream(resp.Content.Headers.ContentLength is > 0 and <= MaxDownloadBytes ? (int)resp.Content.Headers.ContentLength.Value : 0);
            if (await HttpOps.CopyBoundedAsync(stream, ms, MaxDownloadBytes, ct, false) <= 0) return null;
            var bytes = ms.ToArray();
            return DetectImageExtension(bytes, resp.Content.Headers.ContentType?.MediaType, uri.AbsoluteUri) is { } ext ? (bytes, DeriveFileName(uri, ext)) : null;
        }
        catch { return null; }
    }

    public static string DeriveFileName(Uri uri, string ext) =>
        FileOps.SanitizeFileName(Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(uri.AbsolutePath)), "browser-image", 64) +
        (AssetClassifier.NormalizeExtension(ext) is { Length: > 0 } e ? e : ".png");
}
