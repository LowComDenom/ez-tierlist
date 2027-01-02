namespace EzTierList.Core.TierMaker;

public sealed class TierMakerClient {
    private const long MaxHtmlBytes = 5 * 1024 * 1024;
    private const long MaxImageBytes = 25 * 1024 * 1024;
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _cacheGate = new(1, 1);
    private TierMakerHomePage? _cachedHome;
    private IReadOnlyList<TierMakerCategory>? _cachedCategories;

    public TierMakerClient() : this(HttpOps.CreateClient(
        TimeSpan.FromSeconds(25),
        UserAgent,
        "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8")) { }

    public TierMakerClient(HttpClient httpClient) {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public async Task<TierMakerHomePage> GetHomePageAsync(bool forceRefresh = false, CancellationToken ct = default) {
        if (!forceRefresh && _cachedHome is { } hit) return hit;
        await _cacheGate.WaitAsync(ct);
        try {
            if (!forceRefresh && _cachedHome is { } hit2) return hit2;
            var html = await GetStringAsync($"{TierMakerParser.BaseUrl}/", null, "text/html,application/xhtml+xml,*/*;q=0.8", ct);
            return _cachedHome = TierMakerParser.ParseHomePage(html);
        }
        finally {
            _cacheGate.Release();
        }
    }

    public async Task<IReadOnlyList<TierMakerCategory>> GetCategoriesAsync(bool forceRefresh = false, CancellationToken ct = default) {
        if (!forceRefresh && _cachedCategories is { } hit) return hit;
        await _cacheGate.WaitAsync(ct);
        try {
            if (!forceRefresh && _cachedCategories is { } hit2) return hit2;
            var html = await GetStringAsync($"{TierMakerParser.BaseUrl}/categories/", $"{TierMakerParser.BaseUrl}/", "text/html,application/xhtml+xml,*/*;q=0.8", ct);
            return _cachedCategories = TierMakerParser.ParseCategoriesIndex(html);
        }
        finally {
            _cacheGate.Release();
        }
    }

    public async Task<TierMakerBrowsePage> GetCategoryTemplatesAsync(string categorySlug, int page = 1, TierMakerSort sort = TierMakerSort.Popular, CancellationToken ct = default) {
        if (string.IsNullOrWhiteSpace(categorySlug)) throw new ArgumentException("Category slug cannot be empty.", nameof(categorySlug));
        var safePage = Math.Max(1, page);
        var sortParam = sort switch {
            TierMakerSort.Recent => "recent",
            TierMakerSort.Alphabetical => "alphabetical",
            _ => "popular"
        };
        var url = $"{TierMakerParser.BaseUrl}/categories/{Uri.EscapeDataString(categorySlug.Trim())}?page={safePage}&sort={sortParam}";
        var html = await GetStringAsync(url, $"{TierMakerParser.BaseUrl}/categories/", "text/html,application/xhtml+xml,*/*;q=0.8", ct);
        return TierMakerParser.ParseTemplateCardsPage(html, safePage);
    }

    public async Task<TierMakerBrowsePage> SearchTemplatesAsync(string query, int page = 1, TierMakerSort sort = TierMakerSort.Popular, CancellationToken ct = default) {
        var trimmed = query?.Trim() ?? "";
        if (trimmed.Length == 0) return new([], 1, null, false, false);
        var safePage = Math.Max(1, page);
        var sortParam = sort == TierMakerSort.Recent ? "recent" : "popular";
        var url = $"{TierMakerParser.BaseUrl}/search/?q={Uri.EscapeDataString(trimmed)}&sort={sortParam}&page={safePage}";
        var html = await GetStringAsync(url, $"{TierMakerParser.BaseUrl}/", "text/html,application/xhtml+xml,*/*;q=0.8", ct);
        return TierMakerParser.ParseTemplateCardsPage(html, safePage);
    }

    public async Task<TierMakerTemplateDetails> GetTemplateDetailsAsync(string slugOrUrl, CancellationToken ct = default) {
        if (string.IsNullOrWhiteSpace(slugOrUrl))
            throw new ArgumentException("Template URL or slug cannot be empty.", nameof(slugOrUrl));

        string slug;
        string? categoryLandingUrl = null;
        var trimmed = slugOrUrl.Trim();
        if (trimmed.Contains("://", StringComparison.Ordinal) || trimmed.Contains('/')) {
            if (!TierMakerParser.TryExtractSlugFromInput(trimmed, out slug, out categoryLandingUrl))
                throw new InvalidDataException("Please enter a valid tiermaker.com template URL (e.g. https://tiermaker.com/create/...).");
        }
        else {
            slug = trimmed;
        }

        var createUrl = $"{TierMakerParser.BaseUrl}/create/{Uri.EscapeDataString(slug)}";
        string html;
        var (status, body) = await TryGetStringAsync(createUrl, $"{TierMakerParser.BaseUrl}/", "text/html,application/xhtml+xml,*/*;q=0.8", ct);
        if (status == HttpStatusCode.NotFound && !string.IsNullOrWhiteSpace(categoryLandingUrl)) {
            var landingHtml = await GetStringAsync(categoryLandingUrl, $"{TierMakerParser.BaseUrl}/categories/", "text/html,application/xhtml+xml,*/*;q=0.8", ct);
            var realSlug = TierMakerParser.ExtractFirstCreateSlug(landingHtml)
                ?? throw new InvalidDataException("Could not find a TierMaker template at that URL.");
            slug = realSlug;
            createUrl = $"{TierMakerParser.BaseUrl}/create/{Uri.EscapeDataString(slug)}";
            html = await GetStringAsync(createUrl, categoryLandingUrl, "text/html,application/xhtml+xml,*/*;q=0.8", ct);
        }
        else {
            EnsureSuccess(status, createUrl);
            html = body;
        }

        var details = TierMakerParser.ParseTemplatePage(html, slug);
        // TierMaker requires a same-origin Referer header on /api/?type=templates-v2 or Cloudflare returns 403.
        var apiUrl = $"{TierMakerParser.BaseUrl}/api/?type=templates-v2&id={Uri.EscapeDataString(details.Slug)}&lastEdited={Uri.EscapeDataString(details.DateLastEdited)}&variation={Uri.EscapeDataString(details.Variation)}";
        var apiJson = await GetStringAsync(apiUrl, details.TemplateUrl, "application/json, */*;q=0.8", ct);
        var images = TierMakerParser.ParseTemplatesV2Json(apiJson, details.BaseImagePath);

        return details with { ImageUrls = images };
    }

    public async Task<(byte[] Bytes, string FileName)?> DownloadImageAsync(string imageUrl, string? refererUrl = null, CancellationToken ct = default) {
        if (TierMakerParser.ResolveUrl(imageUrl) is not { } resolved || !Uri.TryCreate(resolved, UriKind.Absolute, out var uri) || !TierMakerParser.IsAllowedTierMakerUri(uri))
            return null;

        var referer = TierMakerParser.ResolveUrl(refererUrl) ?? $"{TierMakerParser.BaseUrl}/";
        for (var attempt = 0; attempt < 2; attempt++) {
            ct.ThrowIfCancellationRequested();
            try {
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                req.Headers.Accept.ParseAdd("image/webp,image/png,image/jpeg,image/gif,image/*,*/*;q=0.8");
                if (Uri.TryCreate(referer, UriKind.Absolute, out var refUri))
                    req.Headers.Referrer = refUri;

                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                if ((resp.StatusCode == HttpStatusCode.TooManyRequests || (int)resp.StatusCode >= 500) && attempt == 0) {
                    await Task.Delay(300, ct);
                    continue;
                }
                if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentLength is > MaxImageBytes)
                    return null;

                await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                using var ms = new MemoryStream(resp.Content.Headers.ContentLength is > 0 and <= MaxImageBytes ? (int)resp.Content.Headers.ContentLength.Value : 0);
                if (await HttpOps.CopyBoundedAsync(stream, ms, MaxImageBytes, ct, throwOnExceed: false) <= 0)
                    return null;

                var bytes = ms.ToArray();
                return WebImageHelper.DetectImageExtension(bytes, resp.Content.Headers.ContentType?.MediaType, uri.AbsoluteUri) is { } ext
                    ? (bytes, WebImageHelper.DeriveFileName(uri, ext))
                    : null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) {
                throw;
            }
            catch {
                if (attempt == 1) return null;
            }
        }
        return null;
    }

    private async Task<string> GetStringAsync(string url, string? referer, string accept, CancellationToken ct) {
        var (status, body) = await TryGetStringAsync(url, referer, accept, ct);
        EnsureSuccess(status, url);
        return body;
    }

    private async Task<(HttpStatusCode Status, string Body)> TryGetStringAsync(string url, string? referer, string accept, CancellationToken ct) {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !TierMakerParser.IsAllowedTierMakerUri(uri))
            throw new InvalidOperationException($"Refusing to request non-TierMaker URL: '{url}'.");

        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.Accept.ParseAdd(accept);
        if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var refUri) && TierMakerParser.IsAllowedTierMakerUri(refUri))
            req.Headers.Referrer = refUri;

        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
            return (resp.StatusCode, "");

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        await HttpOps.CopyBoundedAsync(stream, ms, MaxHtmlBytes, ct);
        return (resp.StatusCode, Encoding.UTF8.GetString(ms.ToArray()));
    }

    private static void EnsureSuccess(HttpStatusCode status, string url) {
        if ((int)status is >= 200 and < 300) return;
        throw status switch {
            HttpStatusCode.NotFound => new InvalidOperationException("That TierMaker template or page was not found (404)."),
            HttpStatusCode.Forbidden => new InvalidOperationException("TierMaker temporarily blocked the request (403). Please try again shortly."),
            HttpStatusCode.TooManyRequests => new InvalidOperationException("TierMaker rate limit reached (429). Please wait a moment and try again."),
            _ => new HttpRequestException($"TierMaker returned HTTP {(int)status} for {url}.", null, status)
        };
    }
}
