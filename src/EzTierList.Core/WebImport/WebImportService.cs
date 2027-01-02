namespace EzTierList.Core.WebImport;

public sealed class WebImportClient(HttpClient httpClient) {
    private const long MaxImageBytes = 25 * 1024 * 1024, MaxCachedImageBytes = 2 * 1024 * 1024, MaxApiBytes = 10 * 1024 * 1024;
    private const int MaxByteCacheEntries = 64, CatalogLimit = 60, CustomListPageSize = 100, CustomListMaxPages = 5;
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private readonly HttpClient _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly ConcurrentDictionary<string, (byte[] Bytes, string FileName)> _byteCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<string> _byteOrder = new();

    public WebImportClient() : this(HttpOps.CreateClient(TimeSpan.FromSeconds(25), UserAgent, "image/webp,image/png,image/jpeg,image/gif,image/*,*/*;q=0.8")) { }

    public async Task<(byte[] Bytes, string FileName)?> DownloadImageAsync(string imageUrl, string? refererUrl = null, bool cacheBytes = false, CancellationToken ct = default) {
        var source = WebTemplateParser.TryDetectSource(refererUrl, out var detected) ? detected : WebSourceKind.TierMaker;
        var resolved = source == WebSourceKind.GridsFun ? WebTemplateParser.ResolveGridsFunImageUrl(imageUrl) : WebTemplateParser.ResolveUrl(imageUrl);
        if (resolved is null || !Uri.TryCreate(resolved, UriKind.Absolute, out var uri) || !WebTemplateParser.IsAllowedImageDownloadUri(uri, source))
            return null;
        if (_byteCache.TryGetValue(resolved, out var cached)) return cached;

        var referer = source == WebSourceKind.GridsFun ? WebSources.GridsFun.HomeUrl : (WebTemplateParser.ResolveUrl(refererUrl) ?? WebTemplateParser.HomeUrl);
        var sendReferer = source == WebSourceKind.TierMaker || (Uri.TryCreate(referer, UriKind.Absolute, out var rChk) && uri.Host.Equals(rChk.Host, StringComparison.OrdinalIgnoreCase));

        for (var attempt = 0; attempt < 2; attempt++) {
            ct.ThrowIfCancellationRequested();
            try {
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                if (sendReferer && Uri.TryCreate(referer, UriKind.Absolute, out var refUri)) req.Headers.Referrer = refUri;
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

    public async Task<WebTemplateDetails> FetchGridsFunDetailsAsync(string pageUrl, CancellationToken ct = default) {
        if (!WebTemplateParser.TryParseGridsFunUrl(pageUrl, out var target))
            throw new InvalidDataException("The current page is not a supported template or list URL.");

        if (!string.IsNullOrWhiteSpace(target.UserGridId)) {
            var ugJson = await GetApiJsonAsync($"{WebTemplateParser.GridsFunApiBaseUrl}/user-grids/{Uri.EscapeDataString(target.UserGridId)}", ct);
            return WebTemplateParser.ParseGridsFunUserGridJson(ugJson, pageUrl);
        }

        var tplJson = await GetApiJsonAsync($"{WebTemplateParser.GridsFunApiBaseUrl}/templates/{Uri.EscapeDataString(target.IdOrSlug)}", ct);
        string? defaultListSlug = target.ListSlug;
        using (var tplDoc = JsonDocument.Parse(tplJson)) {
            if (string.IsNullOrWhiteSpace(defaultListSlug) && tplDoc.RootElement.TryGetProperty("defaultListSlug", out var dl) && dl.ValueKind == JsonValueKind.String)
                defaultListSlug = dl.GetString()?.Trim();
        }

        List<WebItemSeed> starterItems = [];
        string? categoryName = null, coverUrl = null, catalogNote = null;
        if (!string.IsNullOrWhiteSpace(defaultListSlug)) {
            bool isSearch = false; int totalItemCount = 0;
            try {
                var metaJson = await GetApiJsonAsync($"{WebTemplateParser.GridsFunApiBaseUrl}/items/lists?selected={Uri.EscapeDataString(defaultListSlug)}&limit=1", ct);
                using var metaDoc = JsonDocument.Parse(metaJson);
                if (metaDoc.RootElement.TryGetProperty("lists", out var listsEl) && listsEl.ValueKind == JsonValueKind.Array && listsEl.GetArrayLength() > 0) {
                    var first = listsEl[0];
                    if (first.TryGetProperty("slug", out var slugEl) && slugEl.ValueKind == JsonValueKind.String
                        && string.Equals(slugEl.GetString()?.Trim(), defaultListSlug, StringComparison.OrdinalIgnoreCase)) {
                        if (first.TryGetProperty("isSearch", out var isEl) && isEl.ValueKind is JsonValueKind.True or JsonValueKind.False) isSearch = isEl.GetBoolean();
                        if (first.TryGetProperty("itemCount", out var icEl) && icEl.ValueKind == JsonValueKind.Number) icEl.TryGetInt32(out totalItemCount);
                        if (first.TryGetProperty("name", out var nmEl) && nmEl.ValueKind == JsonValueKind.String) categoryName = nmEl.GetString()?.Trim();
                        if (first.TryGetProperty("snapshot", out var snEl) && snEl.ValueKind == JsonValueKind.Array && snEl.GetArrayLength() > 0
                            && snEl[0].ValueKind == JsonValueKind.Object && snEl[0].TryGetProperty("picture", out var pEl) && pEl.ValueKind == JsonValueKind.String)
                            coverUrl = pEl.GetString();
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { /* Best-effort list metadata */ }

            HashSet<string> seenKeys = new(StringComparer.OrdinalIgnoreCase);
            if (isSearch) {
                var pageJson = await GetApiJsonAsync($"{WebTemplateParser.GridsFunApiBaseUrl}/items?paginate=true&list={Uri.EscapeDataString(defaultListSlug)}&limit={CatalogLimit}", ct);
                AppendItems(pageJson, starterItems, seenKeys, out _);
                if (totalItemCount > starterItems.Count)
                    catalogNote = $"Showing top {starterItems.Count} popular items from a {totalItemCount:N0}-item catalog.";
            }
            else {
                string? cursor = null;
                var maxItems = CustomListPageSize * CustomListMaxPages;
                for (var page = 0; page < CustomListMaxPages; page++) {
                    var url = $"{WebTemplateParser.GridsFunApiBaseUrl}/items?paginate=true&list={Uri.EscapeDataString(defaultListSlug)}&limit={CustomListPageSize}"
                        + (string.IsNullOrWhiteSpace(cursor) ? "" : $"&cursor={Uri.EscapeDataString(cursor)}");
                    var pageJson = await GetApiJsonAsync(url, ct);
                    AppendItems(pageJson, starterItems, seenKeys, out var nextCursor);
                    if (string.IsNullOrWhiteSpace(nextCursor) || starterItems.Count >= maxItems) {
                        if (!string.IsNullOrWhiteSpace(nextCursor) && starterItems.Count >= maxItems)
                            catalogNote = $"Showing first {starterItems.Count} items" + (totalItemCount > starterItems.Count ? $" of {totalItemCount:N0}." : ".");
                        break;
                    }
                    cursor = nextCursor;
                }
            }
        }

        return WebTemplateParser.ParseGridsFunTemplateJson(tplJson, pageUrl, starterItems, categoryName, coverUrl, catalogNote);

        static void AppendItems(string json, List<WebItemSeed> targetList, HashSet<string> seen, out string? nextCursor) {
            nextCursor = null;
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            if (doc.RootElement.TryGetProperty("nextCursor", out var nc) && nc.ValueKind == JsonValueKind.String) nextCursor = nc.GetString();
            if (!doc.RootElement.TryGetProperty("items", out var arr) || arr.ValueKind != JsonValueKind.Array) return;
            foreach (var it in arr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object)) {
                var id = it.TryGetProperty("id", out var ie) && ie.ValueKind == JsonValueKind.String ? ie.GetString()?.Trim() ?? "" : "";
                var name = it.TryGetProperty("name", out var ne) && ne.ValueKind == JsonValueKind.String ? ne.GetString()?.Trim() ?? "" : "";
                var pic = it.TryGetProperty("picture", out var pe) && pe.ValueKind == JsonValueKind.String ? WebTemplateParser.ResolveGridsFunImageUrl(pe.GetString()) : null;
                if (string.IsNullOrWhiteSpace(pic) && string.IsNullOrWhiteSpace(name)) continue;
                var key = !string.IsNullOrEmpty(id) ? $"id:{id}" : !string.IsNullOrEmpty(pic) ? $"url:{pic}" : $"name:{name}";
                if (seen.Add(key)) targetList.Add(new(name, pic));
            }
        }
    }

    private async Task<string> GetApiJsonAsync(string url, CancellationToken ct) {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Accept.Clear();
        req.Headers.Accept.ParseAdd("application/json");
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"Source API returned HTTP {(int)resp.StatusCode}.");
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        if (await HttpOps.CopyBoundedAsync(stream, ms, MaxApiBytes, ct, throwOnExceed: true) < 0)
            throw new InvalidDataException("Source API response exceeded the maximum allowed size.");
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}

public static class WebTemplateImporter {
    public static async Task<WebImportResult> ImportTemplateAsync(
        WebImportClient client, AssetStore assetStore, WebTemplateDetails details,
        WebImportOptions? options = null, IProgress<WebImportProgress>? progress = null, CancellationToken ct = default) {
        ArgumentNullException.ThrowIfNull(client); ArgumentNullException.ThrowIfNull(assetStore); ArgumentNullException.ThrowIfNull(details);
        options ??= new();
        var effectiveItems = details.GetEffectiveItems();
        var uniqueUrls = effectiveItems.Select(i => i.ImageUrl).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var total = uniqueUrls.Count;
        var downloaded = new ConcurrentDictionary<string, AssetRecord?>(StringComparer.OrdinalIgnoreCase);
        var warnings = new ConcurrentBag<string>();
        int completed = 0, failed = 0; string? coverId = null;

        await assetStore.RunBatchAsync(async () => {
            if (options.IncludeCoverIcon && !WebTemplateParser.IsPlaceholderThumbnail(details.CoverImageUrl)) {
                progress?.Report(new(0, total, 0, "Downloading cover image..."));
                if (await client.DownloadImageAsync(details.CoverImageUrl!, details.TemplateUrl, ct: ct) is { } cov) {
                    using var ms = new MemoryStream(cov.Bytes, false);
                    coverId = (await assetStore.ImportStreamAsync(ms, cov.FileName, ct)).Id;
                }
            }
            if (total > 0) {
                progress?.Report(new(0, total, 0, $"Downloading images (0 / {total})..."));
                await Parallel.ForEachAsync(Enumerable.Range(0, total), new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(options.MaxParallelDownloads, 1, 16), CancellationToken = ct }, async (i, token) => {
                    var url = uniqueUrls[i];
                    if (await client.DownloadImageAsync(url, details.TemplateUrl, ct: token) is { } img) {
                        using var ms = new MemoryStream(img.Bytes, false);
                        downloaded[url] = await assetStore.ImportStreamAsync(ms, img.FileName, token);
                    }
                    else { downloaded[url] = null; Interlocked.Increment(ref failed); warnings.Add($"Failed to download image: {url}"); }
                    var done = Interlocked.Increment(ref completed);
                    progress?.Report(new(done, total, Volatile.Read(ref failed), $"Downloading images ({done} / {total})..."));
                });
            }
        }, ct);

        List<TierItem> items = new(effectiveItems.Count);
        var seedToItemIndex = new int[effectiveItems.Count];
        Array.Fill(seedToItemIndex, -1);
        int importedImageItems = 0;
        for (var i = 0; i < effectiveItems.Count; i++) {
            var seed = effectiveItems[i];
            AssetRecord? rec = !string.IsNullOrWhiteSpace(seed.ImageUrl) ? downloaded.GetValueOrDefault(seed.ImageUrl) : null;
            var label = options.IncludeItemLabels ? seed.Label : "";
            if (rec is not null) {
                seedToItemIndex[i] = items.Count;
                items.Add(new() { Label = label, AssetId = rec.Id, AccentColor = WebImportPalettes.EzMuted[items.Count % WebImportPalettes.EzMuted.Length] });
                importedImageItems++;
            }
            else if (!string.IsNullOrWhiteSpace(seed.Label) && string.IsNullOrWhiteSpace(seed.ImageUrl)) {
                seedToItemIndex[i] = items.Count;
                items.Add(new() { Label = label, Notes = seed.Label, AccentColor = WebImportPalettes.EzMuted[items.Count % WebImportPalettes.EzMuted.Length] });
            }
        }
        if (total > 0 && importedImageItems == 0 && items.Count == 0)
            throw new InvalidOperationException("Could not download any images from this template.");
        if (coverId is null && options.IncludeCoverIcon && items.FirstOrDefault(it => !string.IsNullOrWhiteSpace(it.AssetId)) is { } firstImg)
            coverId = firstImg.AssetId;

        var srcTiers = details.Tiers.Count > 0 ? details.Tiers : TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Classic);
        var tiers = LayoutMetadata.UsesTierRows(options.Layout)
            ? srcTiers.Select((t, i) => new TierDefinition { Name = t.Name, Color = options.UseMutedPalette ? WebImportPalettes.EzMuted[i % WebImportPalettes.EzMuted.Length] : t.Color }).ToList()
            : options.Layout == TierListLayout.AlignmentChart
                ? (details.SuggestedLayout == TierListLayout.AlignmentChart && details.Tiers.Count > 0
                    ? details.Tiers.Select((t, i) => new TierDefinition { Name = t.Name, Color = options.UseMutedPalette ? WebImportPalettes.EzMuted[i % WebImportPalettes.EzMuted.Length] : t.Color }).ToList()
                    : TierListDocument.CreateDefaultTierDefinitions(TierListLayout.AlignmentChart))
                : [];

        var layoutOpts = options.Layout == details.SuggestedLayout && details.SuggestedLayoutOptions is not null
            ? details.SuggestedLayoutOptions.Clone()
            : new LayoutOptions();
        layoutOpts.ItemAspectRatio = options.AspectRatioOverride ?? details.SuggestedAspectRatio;
        layoutOpts.Normalize();

        var now = DateTimeOffset.UtcNow;
        var tpl = new TierTemplate {
            Name = string.IsNullOrWhiteSpace(options.TitleOverride) ? details.Title : options.TitleOverride.Trim(),
            Description = options.DescriptionOverride is not null ? options.DescriptionOverride.Trim() : details.Description,
            Category = options.CategoryOverride is not null ? options.CategoryOverride.Trim() : details.CategoryName,
            IconAssetId = coverId, Layout = options.Layout, LayoutOptions = layoutOpts,
            CreatedAtUtc = now, UpdatedAtUtc = now, Tiers = tiers, StarterItems = items
        };
        tpl.Normalize();

        TierListDocument? importedDoc = null;
        if (options.PreservePlacements && details.HasPlacements && options.Layout == details.SuggestedLayout)
            importedDoc = BuildTierListDocument(tpl, details, seedToItemIndex);

        return new(tpl, importedImageItems, failed, warnings.ToList(), importedDoc);
    }

    public static TierListDocument BuildTierListDocument(TierTemplate tpl, WebTemplateDetails details, IReadOnlyList<int> seedToItemIndex) {
        var doc = tpl.CreateTierList(tpl.Name);
        if (doc.UnrankedItemIds.Count == tpl.StarterItems.Count) {
            var itemIdByIdx = doc.UnrankedItemIds.ToList();
            if (details.TierPlacements is { Count: > 0 } tps) {
                HashSet<Guid> placed = [];
                foreach (var tp in tps) {
                    if (tp.TierIndex < 0 || tp.TierIndex >= doc.Tiers.Count) continue;
                    if (tp.ItemIndex < 0 || tp.ItemIndex >= seedToItemIndex.Count) continue;
                    var mapped = seedToItemIndex[tp.ItemIndex];
                    if (mapped < 0 || mapped >= itemIdByIdx.Count) continue;
                    var itemId = itemIdByIdx[mapped];
                    if (placed.Add(itemId)) doc.Tiers[tp.TierIndex].ItemIds.Add(itemId);
                }
                doc.UnrankedItemIds.RemoveAll(placed.Contains);
            }
            if (details.PlanePlacements is { Count: > 0 } pps) {
                foreach (var pp in pps) {
                    if (pp.ItemIndex < 0 || pp.ItemIndex >= seedToItemIndex.Count) continue;
                    var mapped = seedToItemIndex[pp.ItemIndex];
                    if (mapped < 0 || mapped >= itemIdByIdx.Count) continue;
                    doc.SetItemPosition(itemIdByIdx[mapped], pp.X, pp.Y);
                }
            }
        }
        doc.NormalizeIntegrity();
        return doc;
    }
}
