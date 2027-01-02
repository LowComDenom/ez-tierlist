namespace EzTierList.Core.Storage;

public enum BundleKind { TierList, Template, Batch }

public sealed class BundleAssetEntry {
    public string AssetId { get; set; } = ""; public string OriginalFileName { get; set; } = "";
    public string Extension { get; set; } = ""; public AssetKind Kind { get; set; } = AssetKind.File; public string ArchivePath { get; set; } = "";
}

public sealed class BundleManifest {
    public const int CurrentSchemaVersion = 1; public const string ManifestEntryName = "manifest.json";
    public int SchemaVersion { get; set; } = CurrentSchemaVersion; public BundleKind Kind { get; set; }
    public DateTimeOffset ExportedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public TierListDocument? TierList { get; set; } public TierTemplate? Template { get; set; }
    public List<TierListDocument> TierLists { get; set; } = []; public List<TierTemplate> Templates { get; set; } = []; public List<BundleAssetEntry> Assets { get; set; } = [];
}

public sealed class BundleImportResult {
    public BundleKind Kind { get; init; } public TierListDocument? TierList { get; init; } public TierTemplate? Template { get; init; }
    public List<TierListDocument> TierLists { get; init; } = []; public List<TierTemplate> Templates { get; init; } = [];
    public int ImportedAssetCount { get; init; } public List<string> Warnings { get; init; } = [];
}

public sealed class BundleArchiveService(AssetStore assetStore) {
    private static readonly HashSet<string> PreCompressed = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".mp4", ".m4v", ".mov", ".webm", ".mp3", ".m4a", ".ogg", ".aac", ".zip", ".7z", ".rar", ".gz", ".pdf", ".woff2" };
    private readonly AssetStore _assetStore = assetStore ?? throw new ArgumentNullException(nameof(assetStore));

    public Task ExportTierListAsync(TierListDocument doc, string destZip, CancellationToken ct = default) { ArgumentNullException.ThrowIfNull(doc); var c = doc.DeepClone(); c.NormalizeIntegrity(); return ExportCoreAsync(new() { Kind = BundleKind.TierList, TierList = c }, c.GetReferencedAssetIds(), destZip, ct); }
    public Task ExportTemplateAsync(TierTemplate tpl, string destZip, CancellationToken ct = default) { ArgumentNullException.ThrowIfNull(tpl); var c = tpl.DeepClone(); return ExportCoreAsync(new() { Kind = BundleKind.Template, Template = c }, c.GetReferencedAssetIds(), destZip, ct); }
    public Task ExportBatchAsync(IEnumerable<TierListDocument>? lists, IEnumerable<TierTemplate>? tpls, string destZip, CancellationToken ct = default) {
        var (ls, ts) = ((lists ?? []).Select(d => { var c = d.DeepClone(); c.NormalizeIntegrity(); return c; }).ToList(), (tpls ?? []).Select(t => t.DeepClone()).ToList());
        if (ls.Count + ts.Count == 0) throw new ArgumentException("At least one tier list or template is required for a batch export.");
        return ExportCoreAsync(new() { Kind = BundleKind.Batch, TierLists = ls, Templates = ts }, ls.SelectMany(d => d.GetReferencedAssetIds()).Concat(ts.SelectMany(t => t.GetReferencedAssetIds())).ToHashSet(StringComparer.OrdinalIgnoreCase), destZip, ct);
    }

    public async Task<BundleImportResult> ImportBundleAsync(string sourceZip, CancellationToken ct = default) {
        if (string.IsNullOrWhiteSpace(sourceZip) || !File.Exists(sourceZip)) throw new FileNotFoundException("Bundle archive file was not found.", sourceZip);
        await using var fs = new FileStream(sourceZip, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in zip.Entries) {
            var norm = FileOps.ValidateArchivePath(e.FullName); if (norm.EndsWith('/')) continue;
            if (!norm.Equals(BundleManifest.ManifestEntryName, StringComparison.OrdinalIgnoreCase) && !norm.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"Archive contains an unexpected entry path: '{e.FullName}'.");
            entries[norm] = e;
        }
        if (!entries.TryGetValue(BundleManifest.ManifestEntryName, out var mEntry)) throw new InvalidDataException("Archive is missing required manifest.json.");
        BundleManifest manifest;
        await using (var ms = mEntry.Open()) manifest = await JsonSerializer.DeserializeAsync<BundleManifest>(ms, JsonDefaults.Options, ct) ?? throw new InvalidDataException("Archive manifest.json could not be parsed.");
        if (manifest.SchemaVersion != BundleManifest.CurrentSchemaVersion) throw new InvalidDataException($"Unsupported bundle schema version: {manifest.SchemaVersion}.");

        var (remap, warnings, importedCount) = (new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), new List<string>(), 0);
        await _assetStore.RunBatchAsync(async () => {
            foreach (var meta in manifest.Assets) {
                ct.ThrowIfCancellationRequested();
                var norm = FileOps.ValidateArchivePath(meta.ArchivePath);
                if (!norm.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"Invalid asset archive path in manifest: '{meta.ArchivePath}'.");
                if (!entries.TryGetValue(norm, out var ze)) { warnings.Add($"Missing embedded asset '{meta.OriginalFileName}' ({meta.ArchivePath})."); continue; }
                await using var es = ze.Open();
                var rec = await _assetStore.ImportStreamAsync(es, string.IsNullOrWhiteSpace(meta.OriginalFileName) ? Path.GetFileName(norm) : meta.OriginalFileName, ct);
                if (!string.IsNullOrWhiteSpace(meta.AssetId)) remap[meta.AssetId] = rec.Id;
                importedCount++;
            }
        }, ct);

        var now = DateTimeOffset.UtcNow;
        TierListDocument LoadList(TierListDocument src) { var d = src.DeepClone(); d.Id = Guid.NewGuid(); d.CreatedAtUtc = d.UpdatedAtUtc = now; d.IconAssetId = Remap(d.IconAssetId, remap, warnings, $"Tier list '{d.Title}' icon"); foreach (var i in d.Items.Values) RemapItem(i, remap, warnings); d.NormalizeIntegrity(); return d; }
        TierTemplate LoadTpl(TierTemplate src) { var t = src.DeepClone(true); t.CreatedAtUtc = t.UpdatedAtUtc = now; t.IconAssetId = Remap(t.IconAssetId, remap, warnings, $"Template '{t.Name}' icon"); foreach (var i in t.StarterItems) RemapItem(i, remap, warnings); return t; }
        return manifest.Kind switch {
            BundleKind.TierList => new() { Kind = BundleKind.TierList, TierList = LoadList(manifest.TierList ?? throw new InvalidDataException("Tier list bundle is missing 'tierList'.")), ImportedAssetCount = importedCount, Warnings = warnings },
            BundleKind.Template => new() { Kind = BundleKind.Template, Template = LoadTpl(manifest.Template ?? throw new InvalidDataException("Template bundle is missing 'template'.")), ImportedAssetCount = importedCount, Warnings = warnings },
            BundleKind.Batch => manifest.TierLists.Count + manifest.Templates.Count == 0 ? throw new InvalidDataException("Batch bundle contains no tier lists or templates.")
                : new() { Kind = BundleKind.Batch, TierLists = manifest.TierLists.Select(LoadList).ToList(), Templates = manifest.Templates.Select(LoadTpl).ToList(), ImportedAssetCount = importedCount, Warnings = warnings },
            _ => throw new InvalidDataException($"Unsupported bundle kind: '{manifest.Kind}'.")
        };
    }

    private async Task ExportCoreAsync(BundleManifest manifest, HashSet<string> ids, string destZip, CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(destZip)) throw new ArgumentException("Destination archive path cannot be empty.", nameof(destZip));
        if (Path.GetDirectoryName(Path.GetFullPath(destZip)) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var tmp = $"{destZip}.{Guid.NewGuid():N}.tmp";
        try {
            await using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create)) {
                foreach (var id in ids.OrderBy(x => x, StringComparer.Ordinal)) {
                    ct.ThrowIfCancellationRequested(); if (!_assetStore.TryGetFile(id, out var rec, out var fp)) continue;
                    var ap = $"assets/{rec.StoredFileName}";
                    await using (var src = new FileStream(fp, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true))
                    await using (var es = zip.CreateEntry(ap, PreCompressed.Contains(rec.Extension) ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open()) await src.CopyToAsync(es, ct);
                    manifest.Assets.Add(new() { AssetId = rec.Id, OriginalFileName = rec.OriginalFileName, Extension = rec.Extension, Kind = rec.Kind, ArchivePath = ap });
                }
                await using var ms = zip.CreateEntry(BundleManifest.ManifestEntryName, CompressionLevel.Optimal).Open();
                await JsonSerializer.SerializeAsync(ms, manifest, JsonDefaults.Options, ct);
            }
            File.Move(tmp, destZip, true);
        }
        catch { FileOps.TryDelete(tmp); throw; }
    }

    private string? Remap(string? id, Dictionary<string, string> remap, List<string> warnings, string ctx) {
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (remap.TryGetValue(id, out var m)) return m;
        if (_assetStore.GetAssetFilePath(id) is not null) return id;
        warnings.Add($"{ctx} references missing asset '{id}'."); return null;
    }

    private void RemapItem(TierItem item, Dictionary<string, string> remap, List<string> warnings) {
        item.AssetId = Remap(item.AssetId, remap, warnings, $"Item '{item.Label}'");
        if (!string.IsNullOrWhiteSpace(item.CoverAssetId)) item.CoverAssetId = remap.TryGetValue(item.CoverAssetId, out var c) ? c : (_assetStore.GetAssetFilePath(item.CoverAssetId) is not null ? item.CoverAssetId : null);
    }
}
