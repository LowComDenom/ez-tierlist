namespace EzTierList.Core.TierMaker;

public sealed class TierMakerClient(HttpClient httpClient) {
    private const long MaxImageBytes = 25 * 1024 * 1024, MaxCachedImageBytes = 2 * 1024 * 1024;
    private const int MaxByteCacheEntries = 32;
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private readonly HttpClient _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly ConcurrentDictionary<string, (byte[] Bytes, string FileName)> _byteCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<string> _byteOrder = new();

    public TierMakerClient() : this(HttpOps.CreateClient(TimeSpan.FromSeconds(25), UserAgent, "image/webp,image/png,image/jpeg,image/gif,image/*,*/*;q=0.8")) { }

    public async Task<(byte[] Bytes, string FileName)?> DownloadImageAsync(string imageUrl, string? refererUrl = null, bool cacheBytes = false, CancellationToken ct = default) {
        if (TierMakerParser.ResolveUrl(imageUrl) is not { } resolved || !Uri.TryCreate(resolved, UriKind.Absolute, out var uri) || !TierMakerParser.IsAllowedTierMakerUri(uri))
            return null;
        if (_byteCache.TryGetValue(resolved, out var cached)) return cached;

        var referer = TierMakerParser.ResolveUrl(refererUrl) ?? $"{TierMakerParser.BaseUrl}/";
        for (var attempt = 0; attempt < 2; attempt++) {
            ct.ThrowIfCancellationRequested();
            try {
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                if (Uri.TryCreate(referer, UriKind.Absolute, out var refUri)) req.Headers.Referrer = refUri;
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                if ((resp.StatusCode == HttpStatusCode.TooManyRequests || (int)resp.StatusCode >= 500) && attempt == 0) { await Task.Delay(300, ct); continue; }
                if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentLength is > MaxImageBytes) return null;

                await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                using var ms = new MemoryStream(resp.Content.Headers.ContentLength is > 0 and <= MaxImageBytes ? (int)resp.Content.Headers.ContentLength.Value : 0);
                if (await HttpOps.CopyBoundedAsync(stream, ms, MaxImageBytes, ct, throwOnExceed: false) <= 0) return null;

                var bytes = ms.ToArray();
                if (WebImageHelper.DetectImageExtension(bytes, resp.Content.Headers.ContentType?.MediaType, uri.AbsoluteUri) is not { } ext) return null;
                var result = (bytes, WebImageHelper.DeriveFileName(uri, ext));
                if (cacheBytes && bytes.Length <= MaxCachedImageBytes && _byteCache.TryAdd(resolved, result)) {
                    _byteOrder.Enqueue(resolved);
                    while (_byteCache.Count > MaxByteCacheEntries && _byteOrder.TryDequeue(out var old)) _byteCache.TryRemove(old, out _);
                }
                return result;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { if (attempt == 1) return null; }
        }
        return null;
    }
}

public static class TierMakerImporter {
    private const int MaxParallelDownloads = 10;

    public static async Task<TierMakerImportResult> ImportTemplateAsync(
        TierMakerClient client, AssetStore assetStore, TierMakerTemplateDetails details,
        TierMakerImportOptions? options = null, IProgress<TierMakerImportProgress>? progress = null, CancellationToken ct = default) {
        ArgumentNullException.ThrowIfNull(client); ArgumentNullException.ThrowIfNull(assetStore); ArgumentNullException.ThrowIfNull(details);
        options ??= new();
        var (total, imported, warnings) = (details.ImageUrls.Count, new AssetRecord?[details.ImageUrls.Count], new ConcurrentBag<string>());
        int completed = 0, failed = 0; string? coverId = null;

        await assetStore.RunBatchAsync(async () => {
            if (options.IncludeCoverIcon && !TierMakerParser.IsPlaceholderThumbnail(details.CoverImageUrl)) {
                progress?.Report(new(0, total, 0, "Downloading cover image..."));
                if (await client.DownloadImageAsync(details.CoverImageUrl!, details.TemplateUrl, ct: ct) is { } cov) {
                    using var ms = new MemoryStream(cov.Bytes, false);
                    coverId = (await assetStore.ImportStreamAsync(ms, cov.FileName, ct)).Id;
                }
            }
            if (total > 0) {
                progress?.Report(new(0, total, 0, $"Downloading images (0 / {total})..."));
                await Parallel.ForEachAsync(Enumerable.Range(0, total), new ParallelOptions { MaxDegreeOfParallelism = MaxParallelDownloads, CancellationToken = ct }, async (i, token) => {
                    var url = details.ImageUrls[i];
                    if (await client.DownloadImageAsync(url, details.TemplateUrl, ct: token) is { } img) {
                        using var ms = new MemoryStream(img.Bytes, false);
                        imported[i] = await assetStore.ImportStreamAsync(ms, img.FileName, token);
                    }
                    else { Interlocked.Increment(ref failed); warnings.Add($"Failed to download image #{i + 1}: {url}"); }
                    var done = Interlocked.Increment(ref completed);
                    progress?.Report(new(done, total, Volatile.Read(ref failed), $"Downloading images ({done} / {total})..."));
                });
            }
        }, ct);

        List<TierItem> items = new(total);
        foreach (var rec in imported)
            if (rec is not null) items.Add(new() { Label = "", AssetId = rec.Id, AccentColor = TierMakerPalettes.EzMuted[items.Count % TierMakerPalettes.EzMuted.Length] });
        if (total > 0 && items.Count == 0) throw new InvalidOperationException("Could not download any images from this TierMaker template.");
        if (coverId is null && options.IncludeCoverIcon && items.Count > 0) coverId = items[0].AssetId;

        var srcTiers = details.Tiers.Count > 0 ? details.Tiers : TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Classic);
        var tiers = LayoutMetadata.UsesTierRows(options.Layout)
            ? srcTiers.Select((t, i) => new TierDefinition { Name = t.Name, Color = options.UseMutedPalette ? TierMakerPalettes.EzMuted[i % TierMakerPalettes.EzMuted.Length] : t.Color }).ToList()
            : options.Layout == TierListLayout.AlignmentChart ? TierListDocument.CreateDefaultTierDefinitions(TierListLayout.AlignmentChart) : [];

        var now = DateTimeOffset.UtcNow;
        var tpl = new TierTemplate {
            Name = string.IsNullOrWhiteSpace(options.TitleOverride) ? details.Title : options.TitleOverride.Trim(),
            Description = options.DescriptionOverride is not null ? options.DescriptionOverride.Trim() : details.Description,
            Category = options.CategoryOverride is not null ? options.CategoryOverride.Trim() : details.CategoryName,
            IconAssetId = coverId, Layout = options.Layout, LayoutOptions = new() { ItemAspectRatio = options.AspectRatioOverride ?? details.SuggestedAspectRatio },
            CreatedAtUtc = now, UpdatedAtUtc = now, Tiers = tiers, StarterItems = items
        };
        tpl.Normalize();
        return new(tpl, items.Count, failed, warnings.ToList());
    }
}
