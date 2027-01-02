namespace EzTierList.Core.TierMaker;

public static class TierMakerImporter {
    private const int MaxParallelDownloads = 6;

    public static async Task<TierMakerImportResult> ImportTemplateAsync(
        TierMakerClient client,
        AssetStore assetStore,
        TierMakerTemplateDetails details,
        TierMakerImportOptions? options = null,
        IProgress<TierMakerImportProgress>? progress = null,
        CancellationToken ct = default) {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(assetStore);
        ArgumentNullException.ThrowIfNull(details);

        options ??= new();
        var totalImages = details.ImageUrls.Count;
        var importedAssets = new AssetRecord?[totalImages];
        var warnings = new ConcurrentBag<string>();
        int completed = 0, failed = 0;
        string? coverAssetId = null;

        await assetStore.RunBatchAsync(async () => {
            if (options.IncludeCoverIcon
                && !string.IsNullOrWhiteSpace(details.CoverImageUrl)
                && !TierMakerParser.IsPlaceholderThumbnail(details.CoverImageUrl)) {
                progress?.Report(new(0, totalImages, 0, "Downloading cover image..."));
                if (await client.DownloadImageAsync(details.CoverImageUrl, details.TemplateUrl, ct) is { } coverDl) {
                    using var ms = new MemoryStream(coverDl.Bytes);
                    coverAssetId = (await assetStore.ImportStreamAsync(ms, coverDl.FileName, ct)).Id;
                }
            }

            if (totalImages > 0) {
                progress?.Report(new(0, totalImages, 0, $"Downloading images (0 / {totalImages})..."));
                await Parallel.ForEachAsync(
                    Enumerable.Range(0, totalImages),
                    new ParallelOptions { MaxDegreeOfParallelism = MaxParallelDownloads, CancellationToken = ct },
                    async (i, token) => {
                        var url = details.ImageUrls[i];
                        var dl = await client.DownloadImageAsync(url, details.TemplateUrl, token);
                        if (dl is { } img) {
                            using var ms = new MemoryStream(img.Bytes);
                            importedAssets[i] = await assetStore.ImportStreamAsync(ms, img.FileName, token);
                        }
                        else {
                            Interlocked.Increment(ref failed);
                            warnings.Add($"Failed to download image #{i + 1}: {url}");
                        }

                        var done = Interlocked.Increment(ref completed);
                        progress?.Report(new(done, totalImages, Volatile.Read(ref failed), $"Downloading images ({done} / {totalImages})..."));
                    });
            }
        }, ct);

        var starterItems = new List<TierItem>(totalImages);
        for (var i = 0; i < totalImages; i++) {
            if (importedAssets[i] is not { } rec) continue;
            starterItems.Add(new TierItem {
                Label = "",
                AssetId = rec.Id,
                AccentColor = TierMakerPalettes.EzMuted[starterItems.Count % TierMakerPalettes.EzMuted.Length]
            });
        }

        if (totalImages > 0 && starterItems.Count == 0)
            throw new InvalidOperationException("Could not download any images from this TierMaker template.");

        if (coverAssetId is null && options.IncludeCoverIcon && starterItems.Count > 0)
            coverAssetId = starterItems[0].AssetId;

        List<TierDefinition> tiers;
        if (LayoutMetadata.UsesTierRows(options.Layout)) {
            var sourceTiers = details.Tiers.Count > 0
                ? details.Tiers
                : TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Classic);
            tiers = sourceTiers.Select((t, i) => new TierDefinition {
                Name = t.Name,
                Color = options.UseMutedPalette
                    ? TierMakerPalettes.EzMuted[i % TierMakerPalettes.EzMuted.Length]
                    : t.Color
            }).ToList();
        }
        else if (options.Layout == TierListLayout.AlignmentChart) {
            tiers = TierListDocument.CreateDefaultTierDefinitions(TierListLayout.AlignmentChart);
        }
        else {
            tiers = [];
        }

        var now = DateTimeOffset.UtcNow;
        var tpl = new TierTemplate {
            Name = string.IsNullOrWhiteSpace(options.TitleOverride) ? details.Title : options.TitleOverride.Trim(),
            Description = options.DescriptionOverride is not null ? options.DescriptionOverride.Trim() : details.Description,
            Category = options.CategoryOverride is not null ? options.CategoryOverride.Trim() : details.CategoryName,
            IconAssetId = coverAssetId,
            Layout = options.Layout,
            LayoutOptions = new() { ItemAspectRatio = options.AspectRatioOverride ?? details.SuggestedAspectRatio },
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Tiers = tiers,
            StarterItems = starterItems
        };
        tpl.Normalize();

        return new(tpl, starterItems.Count, failed, warnings.ToList());
    }
}
