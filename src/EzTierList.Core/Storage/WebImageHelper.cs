using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

public static partial class WebImageHelper
{
    private const long MaxDownloadBytes = 25 * 1024 * 1024;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        client.DefaultRequestHeaders.Accept.ParseAdd("image/webp,image/png,image/jpeg,image/gif,image/*,*/*;q=0.8");
        return client;
    }

    [GeneratedRegex(@"^SourceURL:(?<url>\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex SourceUrlRegex();

    [GeneratedRegex(@"<img\b[^>]*?\bsrc\s*=\s*(?:""(?<src>[^""]+)""|'(?<src>[^']+)'|(?<src>[^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ImgSrcRegex();

    [GeneratedRegex(@"<img\b[^>]*?\bsrcset\s*=\s*(?:""(?<ss>[^""]+)""|'(?<ss>[^']+)')", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ImgSrcSetRegex();

    [GeneratedRegex(@"^data:(?<mime>image/[a-z0-9.+-]+)(?:;[^,]*)?;base64,(?<data>.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex DataUriRegex();

    [GeneratedRegex(@"[?&](?:format|fm|ext)=(?<ext>png|jpe?g|webp|gif|bmp|ico)\b", RegexOptions.IgnoreCase)]
    private static partial Regex QueryFormatRegex();

    public static (List<string> Candidates, string? RefererOrigin) ExtractImageCandidates(string? html, Uri? webLink, string? text)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Uri? baseUri = null;

        void Add(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            var s = WebUtility.HtmlDecode(raw).Trim();
            if (s.Length == 0) return;

            if (s.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                if (seen.Add(s)) list.Add(s);
                return;
            }
            if (s.StartsWith("//", StringComparison.Ordinal)) s = "https:" + s;

            if (Uri.TryCreate(s, UriKind.Absolute, out var abs) && abs.Scheme is "http" or "https")
            {
                if (seen.Add(abs.AbsoluteUri)) list.Add(abs.AbsoluteUri);
            }
            else if (baseUri is not null && Uri.TryCreate(baseUri, s, out var resolved) && resolved.Scheme is "http" or "https")
            {
                if (seen.Add(resolved.AbsoluteUri)) list.Add(resolved.AbsoluteUri);
            }
        }

        if (!string.IsNullOrWhiteSpace(html))
        {
            var srcMatch = SourceUrlRegex().Match(html);
            if (srcMatch.Success && Uri.TryCreate(srcMatch.Groups["url"].Value.Trim(), UriKind.Absolute, out var parsedBase) && parsedBase.Scheme is "http" or "https")
                baseUri = parsedBase;

            foreach (Match m in ImgSrcRegex().Matches(html))
                Add(m.Groups["src"].Value);

            foreach (Match m in ImgSrcSetRegex().Matches(html))
            {
                var first = m.Groups["ss"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(first))
                    Add(first.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault());
            }
        }

        if (webLink is not null && webLink.IsAbsoluteUri && webLink.Scheme is "http" or "https")
            Add(webLink.AbsoluteUri);

        if (!string.IsNullOrWhiteSpace(text))
        {
            var trimmed = text.Trim();
            if (trimmed.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                Add(trimmed);
        }

        var referer = baseUri is not null ? $"{baseUri.Scheme}://{baseUri.Authority}/" : null;
        return (list, referer);
    }

    public static bool TryDecodeDataUri(string uri, out byte[] bytes, out string fileName)
    {
        bytes = [];
        fileName = "";
        if (string.IsNullOrWhiteSpace(uri)) return false;
        var m = DataUriRegex().Match(uri.Trim());
        if (!m.Success) return false;
        try
        {
            var raw = Convert.FromBase64String(m.Groups["data"].Value.Trim());
            if (raw.Length == 0 || raw.Length > MaxDownloadBytes) return false;
            var ext = DetectImageExtension(raw, m.Groups["mime"].Value);
            if (ext is null) return false;
            bytes = raw;
            fileName = $"browser-image{ext}";
            return true;
        }
        catch { return false; }
    }

    public static string? DetectImageExtension(ReadOnlySpan<byte> data, string? contentType = null, string? urlOrFileName = null)
    {
        // Sniff magic bytes first so missing/wrong extensions never break classification
        if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
            data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A) return ".png";
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return ".jpg";
        if (data.Length >= 4 && data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x38) return ".gif";
        if (data.Length >= 12 && data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46 &&
            data[8] == 0x57 && data[9] == 0x45 && data[10] == 0x42 && data[11] == 0x50) return ".webp";
        if (data.Length >= 2 && data[0] == 0x42 && data[1] == 0x4D) return ".bmp";
        if (data.Length >= 4 && data[0] == 0x00 && data[1] == 0x00 && data[2] == 0x01 && data[3] == 0x00) return ".ico";

        // Reject obvious HTML/text payloads even if URL looked like an image
        if (LooksLikeHtmlOrText(data)) return null;

        if (!string.IsNullOrWhiteSpace(contentType))
        {
            var mime = contentType.Split(';')[0].Trim().ToLowerInvariant();
            var byMime = mime switch
            {
                "image/png" => ".png",
                "image/jpeg" or "image/jpg" or "image/pjpeg" => ".jpg",
                "image/webp" => ".webp",
                "image/gif" => ".gif",
                "image/bmp" or "image/x-ms-bmp" => ".bmp",
                "image/x-icon" or "image/vnd.microsoft.icon" => ".ico",
                _ => null
            };
            if (byMime is not null) return byMime;
            if (!mime.StartsWith("application/octet-stream", StringComparison.Ordinal)) return null;
        }

        if (!string.IsNullOrWhiteSpace(urlOrFileName))
        {
            var pathPart = Uri.TryCreate(urlOrFileName, UriKind.Absolute, out var u) ? u.AbsolutePath : urlOrFileName;
            var ext = AssetClassifier.NormalizeExtension(Path.GetExtension(pathPart));
            if (AssetClassifier.ClassifyExtension(ext) == AssetKind.Image) return ext;
            var qm = QueryFormatRegex().Match(urlOrFileName);
            if (qm.Success)
            {
                var qExt = AssetClassifier.NormalizeExtension(qm.Groups["ext"].Value);
                if (AssetClassifier.ClassifyExtension(qExt) == AssetKind.Image) return qExt == ".jpeg" ? ".jpg" : qExt;
            }
        }
        return null;
    }

    public static async Task<(byte[] Bytes, string FileName)?> DownloadImageAsync(IEnumerable<string> candidates, string? refererOrigin = null, CancellationToken ct = default)
    {
        foreach (var candidate in candidates)
        {
            if (TryDecodeDataUri(candidate, out var dataBytes, out var dataName))
                return (dataBytes, dataName);

            if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                continue;

            var downloaded = await TryFetchAsync(uri, null, ct);
            if (downloaded is null && !string.IsNullOrWhiteSpace(refererOrigin))
                downloaded = await TryFetchAsync(uri, refererOrigin, ct);
            if (downloaded is not null) return downloaded;
        }
        return null;
    }

    private static async Task<(byte[] Bytes, string FileName)?> TryFetchAsync(Uri uri, string? referer, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var refUri))
                req.Headers.Referrer = refUri;

            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode) return null;
            if (resp.Content.Headers.ContentLength is > MaxDownloadBytes) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            var buf = new byte[65536];
            int read;
            while ((read = await stream.ReadAsync(buf, ct)) > 0)
            {
                if (ms.Length + read > MaxDownloadBytes) return null;
                ms.Write(buf, 0, read);
            }

            var bytes = ms.ToArray();
            if (bytes.Length == 0) return null;

            var contentType = resp.Content.Headers.ContentType?.MediaType;
            var ext = DetectImageExtension(bytes, contentType, uri.AbsoluteUri);
            if (ext is null) return null;

            var name = DeriveFileName(uri, ext);
            return (bytes, name);
        }
        catch { return null; }
    }

    public static string DeriveFileName(Uri uri, string extension)
    {
        var ext = AssetClassifier.NormalizeExtension(extension);
        if (string.IsNullOrEmpty(ext)) ext = ".png";
        var raw = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(uri.AbsolutePath));
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string((raw ?? "").Trim().Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim('-', '.', ' ');
        if (string.IsNullOrWhiteSpace(clean)) clean = "browser-image";
        if (clean.Length > 64) clean = clean[..64];
        return clean + ext;
    }

    private static bool LooksLikeHtmlOrText(ReadOnlySpan<byte> data)
    {
        var i = 0;
        while (i < data.Length && i < 64 && (data[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')) i++;
        if (i >= data.Length) return true;
        if (data[i] == (byte)'<') return true;
        return false;
    }
}
