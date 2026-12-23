using System.IO.Compression;
using System.Text.Json;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

public enum BundleKind { TierList, Template, Batch }

public sealed class BundleAssetEntry
{
    public string AssetId { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
    public string Extension { get; set; } = "";
    public AssetKind Kind { get; set; } = AssetKind.File;
    public string ArchivePath { get; set; } = "";
}

public sealed class BundleManifest
{
    public const int CurrentSchemaVersion = 1;
    public const string ManifestEntryName = "manifest.json";
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public BundleKind Kind { get; set; }
    public DateTimeOffset ExportedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public TierListDocument? TierList { get; set; }
    public TierTemplate? Template { get; set; }
    public List<TierListDocument> TierLists { get; set; } = [];
    public List<TierTemplate> Templates { get; set; } = [];
    public List<BundleAssetEntry> Assets { get; set; } = [];
}

public sealed class BundleImportResult
{
    public BundleKind Kind { get; init; }
    public TierListDocument? TierList { get; init; }
    public TierTemplate? Template { get; init; }
    public List<TierListDocument> TierLists { get; init; } = [];
    public List<TierTemplate> Templates { get; init; } = [];
    public int ImportedAssetCount { get; init; }
    public List<string> Warnings { get; init; } = [];
}

public sealed class BundleArchiveService(AssetStore assetStore)
{
    private readonly AssetStore _assetStore = assetStore ?? throw new ArgumentNullException(nameof(assetStore));

    public Task ExportTierListAsync(TierListDocument doc, string destZip, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var cloned = doc.DeepClone();
        cloned.NormalizeIntegrity();
        return ExportCoreAsync(new() { Kind = BundleKind.TierList, TierList = cloned }, cloned.GetReferencedAssetIds(), destZip, ct);
    }

    public Task ExportTemplateAsync(TierTemplate tpl, string destZip, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tpl);
        var cloned = tpl.DeepClone();
        return ExportCoreAsync(new() { Kind = BundleKind.Template, Template = cloned }, cloned.GetReferencedAssetIds(), destZip, ct);
    }

    public Task ExportBatchAsync(IEnumerable<TierListDocument>? lists, IEnumerable<TierTemplate>? templates, string destZip, CancellationToken ct = default)
    {
        var clonedLists = (lists ?? []).Select(d => { var c = d.DeepClone(); c.NormalizeIntegrity(); return c; }).ToList();
        var clonedTemplates = (templates ?? []).Select(t => t.DeepClone()).ToList();
        if (clonedLists.Count == 0 && clonedTemplates.Count == 0)
            throw new ArgumentException("At least one tier list or template is required for a batch export.");
        var assetIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in clonedLists) assetIds.UnionWith(d.GetReferencedAssetIds());
        foreach (var t in clonedTemplates) assetIds.UnionWith(t.GetReferencedAssetIds());
        return ExportCoreAsync(new() { Kind = BundleKind.Batch, TierLists = clonedLists, Templates = clonedTemplates }, assetIds, destZip, ct);
    }

    public async Task<BundleImportResult> ImportBundleAsync(string sourceZip, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sourceZip) || !File.Exists(sourceZip))
            throw new FileNotFoundException("Bundle archive file was not found.", sourceZip);

        await using var fs = new FileStream(sourceZip, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var norm = ValidatePath(entry.FullName);
            if (norm.EndsWith('/')) continue;
            if (!norm.Equals(BundleManifest.ManifestEntryName, StringComparison.OrdinalIgnoreCase) && !norm.StartsWith("assets/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Archive contains an unexpected entry path: '{entry.FullName}'.");
            entries[norm] = entry;
        }

        if (!entries.TryGetValue(BundleManifest.ManifestEntryName, out var manifestEntry))
            throw new InvalidDataException("Archive is missing required manifest.json.");

        BundleManifest manifest;
        await using (var ms = manifestEntry.Open())
            manifest = await JsonSerializer.DeserializeAsync<BundleManifest>(ms, JsonDefaults.Options, ct)
                ?? throw new InvalidDataException("Archive manifest.json could not be parsed.");

        if (manifest.SchemaVersion != BundleManifest.CurrentSchemaVersion)
            throw new InvalidDataException($"Unsupported bundle schema version: {manifest.SchemaVersion}.");

        var remap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var importedCount = 0;

        foreach (var meta in manifest.Assets)
        {
            ct.ThrowIfCancellationRequested();
            var norm = ValidatePath(meta.ArchivePath);
            if (!norm.StartsWith("assets/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Invalid asset archive path in manifest: '{meta.ArchivePath}'.");
            if (!entries.TryGetValue(norm, out var ze))
            { warnings.Add($"Missing embedded asset '{meta.OriginalFileName}' ({meta.ArchivePath})."); continue; }
            await using var es = ze.Open();
            var rec = await _assetStore.ImportStreamAsync(es, string.IsNullOrWhiteSpace(meta.OriginalFileName) ? Path.GetFileName(norm) : meta.OriginalFileName, ct);
            if (!string.IsNullOrWhiteSpace(meta.AssetId)) remap[meta.AssetId] = rec.Id;
            importedCount++;
        }

        var now = DateTimeOffset.UtcNow;
        if (manifest.Kind == BundleKind.TierList)
        {
            var doc = ImportList(manifest.TierList ?? throw new InvalidDataException("Tier list bundle is missing 'tierList'."), remap, warnings, now);
            return new() { Kind = BundleKind.TierList, TierList = doc, ImportedAssetCount = importedCount, Warnings = warnings };
        }
        if (manifest.Kind == BundleKind.Template)
        {
            var tpl = ImportTemplate(manifest.Template ?? throw new InvalidDataException("Template bundle is missing 'template'."), remap, warnings, now);
            return new() { Kind = BundleKind.Template, Template = tpl, ImportedAssetCount = importedCount, Warnings = warnings };
        }
        if (manifest.Kind == BundleKind.Batch)
        {
            var lists = manifest.TierLists.Select(d => ImportList(d, remap, warnings, now)).ToList();
            var tpls = manifest.Templates.Select(t => ImportTemplate(t, remap, warnings, now)).ToList();
            if (lists.Count == 0 && tpls.Count == 0)
                throw new InvalidDataException("Batch bundle contains no tier lists or templates.");
            return new() { Kind = BundleKind.Batch, TierLists = lists, Templates = tpls, ImportedAssetCount = importedCount, Warnings = warnings };
        }
        throw new InvalidDataException($"Unsupported bundle kind: '{manifest.Kind}'.");
    }

    private TierListDocument ImportList(TierListDocument src, Dictionary<string, string> remap, List<string> warnings, DateTimeOffset now)
    {
        var doc = src.DeepClone();
        doc.Id = Guid.NewGuid(); doc.CreatedAtUtc = doc.UpdatedAtUtc = now;
        doc.IconAssetId = Remap(doc.IconAssetId, remap, warnings, $"Tier list '{doc.Title}' icon");
        foreach (var item in doc.Items.Values) RemapItem(item, remap, warnings);
        doc.NormalizeIntegrity();
        return doc;
    }

    private TierTemplate ImportTemplate(TierTemplate src, Dictionary<string, string> remap, List<string> warnings, DateTimeOffset now)
    {
        var tpl = src.DeepClone(true);
        tpl.CreatedAtUtc = tpl.UpdatedAtUtc = now;
        tpl.IconAssetId = Remap(tpl.IconAssetId, remap, warnings, $"Template '{tpl.Name}' icon");
        foreach (var item in tpl.StarterItems) RemapItem(item, remap, warnings);
        return tpl;
    }

    private async Task ExportCoreAsync(BundleManifest manifest, HashSet<string> ids, string destZip, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(destZip)) throw new ArgumentException("Destination archive path cannot be empty.", nameof(destZip));
        if (Path.GetDirectoryName(Path.GetFullPath(destZip)) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var tmp = destZip + ".tmp";
        try
        {
            await using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var id in ids.OrderBy(x => x, StringComparer.Ordinal))
                {
                    ct.ThrowIfCancellationRequested();
                    if (_assetStore.TryGetRecord(id) is not { } rec || _assetStore.GetAssetFilePath(id) is not { } fp) continue;
                    var ap = $"assets/{rec.StoredFileName}";
                    await using (var src = new FileStream(fp, FileMode.Open, FileAccess.Read, FileShare.Read))
                    await using (var es = zip.CreateEntry(ap, CompressionLevel.Optimal).Open())
                        await src.CopyToAsync(es, ct);
                    manifest.Assets.Add(new() { AssetId = rec.Id, OriginalFileName = rec.OriginalFileName, Extension = rec.Extension, Kind = rec.Kind, ArchivePath = ap });
                }
                await using var ms = zip.CreateEntry(BundleManifest.ManifestEntryName, CompressionLevel.Optimal).Open();
                await JsonSerializer.SerializeAsync(ms, manifest, JsonDefaults.Options, ct);
            }
            File.Move(tmp, destZip, overwrite: true);
        }
        catch { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } throw; }
    }

    private string? Remap(string? id, Dictionary<string, string> remap, List<string> warnings, string ctx)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (remap.TryGetValue(id, out var mapped)) return mapped;
        if (_assetStore.GetAssetFilePath(id) is not null) return id;
        warnings.Add($"{ctx} references missing asset '{id}'.");
        return null;
    }

    private void RemapItem(TierItem item, Dictionary<string, string> remap, List<string> warnings)
    {
        item.AssetId = Remap(item.AssetId, remap, warnings, $"Item '{item.Label}'");
        if (!string.IsNullOrWhiteSpace(item.CoverAssetId))
            item.CoverAssetId = remap.TryGetValue(item.CoverAssetId, out var c) ? c : (_assetStore.GetAssetFilePath(item.CoverAssetId) is not null ? item.CoverAssetId : null);
    }

    private static string ValidatePath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) throw new InvalidDataException("Archive contains an empty entry path.");
        var norm = raw.Replace('\\', '/');
        if (norm.StartsWith('/') || norm.Contains(':') || norm.Contains('\0') || norm.Split('/').Contains(".."))
            throw new InvalidDataException($"Archive contains an unsafe entry path: '{raw}'.");
        return norm;
    }
}
