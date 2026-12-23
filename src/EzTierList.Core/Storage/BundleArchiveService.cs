using System.IO.Compression;
using System.Text.Json;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

public enum BundleKind
{
    TierList,
    Template
}

public sealed class BundleAssetEntry
{
    public string AssetId { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public AssetKind Kind { get; set; } = AssetKind.File;
    public string ArchivePath { get; set; } = string.Empty;
}

public sealed class BundleManifest
{
    public const int CurrentSchemaVersion = 1;
    public const string ManifestEntryName = "manifest.json";

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public BundleKind Kind { get; set; } = BundleKind.TierList;
    public DateTimeOffset ExportedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public TierListDocument? TierList { get; set; }
    public TierTemplate? Template { get; set; }
    public List<BundleAssetEntry> Assets { get; set; } = [];
}

public sealed class BundleImportResult
{
    public BundleKind Kind { get; init; }
    public TierListDocument? TierList { get; init; }
    public TierTemplate? Template { get; init; }
    public int ImportedAssetCount { get; init; }
    public List<string> Warnings { get; init; } = [];
}

public sealed class BundleArchiveService
{
    private readonly AssetStore _assetStore;

    public BundleArchiveService(AssetStore assetStore)
    {
        _assetStore = assetStore ?? throw new ArgumentNullException(nameof(assetStore));
    }

    public Task ExportTierListAsync(
        TierListDocument doc,
        string destinationZipPath,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var cloned = doc.DeepClone();
        cloned.NormalizeIntegrity();

        var manifest = new BundleManifest
        {
            SchemaVersion = BundleManifest.CurrentSchemaVersion,
            Kind = BundleKind.TierList,
            ExportedAtUtc = DateTimeOffset.UtcNow,
            TierList = cloned
        };

        return ExportBundleCoreAsync(manifest, cloned.GetReferencedAssetIds(), destinationZipPath, ct);
    }

    public Task ExportTemplateAsync(
        TierTemplate template,
        string destinationZipPath,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        var cloned = template.DeepClone(newId: false);

        var manifest = new BundleManifest
        {
            SchemaVersion = BundleManifest.CurrentSchemaVersion,
            Kind = BundleKind.Template,
            ExportedAtUtc = DateTimeOffset.UtcNow,
            Template = cloned
        };

        return ExportBundleCoreAsync(manifest, cloned.GetReferencedAssetIds(), destinationZipPath, ct);
    }

    public async Task<BundleImportResult> ImportBundleAsync(
        string sourceZipPath,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sourceZipPath) || !File.Exists(sourceZipPath))
        {
            throw new FileNotFoundException("Bundle archive file was not found.", sourceZipPath);
        }

        await using var fileStream = new FileStream(sourceZipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read, leaveOpen: false);

        // Validate every entry path inside the zip against traversal / Zip Slip attacks.
        var entryLookup = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var normalized = ValidateAndNormalizeArchivePath(entry.FullName);
            if (normalized.EndsWith('/'))
            {
                continue;
            }

            if (!string.Equals(normalized, BundleManifest.ManifestEntryName, StringComparison.OrdinalIgnoreCase) &&
                !normalized.StartsWith("assets/", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Archive contains an unexpected entry path: '{entry.FullName}'.");
            }

            entryLookup[normalized] = entry;
        }

        if (!entryLookup.TryGetValue(BundleManifest.ManifestEntryName, out var manifestEntry))
        {
            throw new InvalidDataException("Archive is missing required manifest.json.");
        }

        BundleManifest? manifest;
        await using (var manifestStream = manifestEntry.Open())
        {
            manifest = await JsonSerializer.DeserializeAsync<BundleManifest>(manifestStream, JsonDefaults.Options, ct);
        }

        if (manifest is null)
        {
            throw new InvalidDataException("Archive manifest.json could not be parsed.");
        }

        if (manifest.SchemaVersion != BundleManifest.CurrentSchemaVersion)
        {
            throw new InvalidDataException($"Unsupported bundle schema version: {manifest.SchemaVersion}.");
        }

        var idRemap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var importedAssetCount = 0;

        foreach (var assetMeta in manifest.Assets)
        {
            ct.ThrowIfCancellationRequested();
            var normalizedAssetPath = ValidateAndNormalizeArchivePath(assetMeta.ArchivePath);
            if (!normalizedAssetPath.StartsWith("assets/", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Invalid asset archive path in manifest: '{assetMeta.ArchivePath}'.");
            }

            if (!entryLookup.TryGetValue(normalizedAssetPath, out var zipAssetEntry))
            {
                warnings.Add($"Missing embedded asset '{assetMeta.OriginalFileName}' ({assetMeta.ArchivePath}).");
                continue;
            }

            var originalName = string.IsNullOrWhiteSpace(assetMeta.OriginalFileName)
                ? Path.GetFileName(normalizedAssetPath)
                : assetMeta.OriginalFileName;

            await using var entryStream = zipAssetEntry.Open();
            var importedRecord = await _assetStore.ImportStreamAsync(entryStream, originalName, ct);
            if (!string.IsNullOrWhiteSpace(assetMeta.AssetId))
            {
                idRemap[assetMeta.AssetId] = importedRecord.Id;
            }

            importedAssetCount++;
        }

        var now = DateTimeOffset.UtcNow;

        if (manifest.Kind == BundleKind.TierList)
        {
            if (manifest.TierList is null)
            {
                throw new InvalidDataException("Tier list bundle is missing the 'tierList' payload.");
            }

            var importedDoc = manifest.TierList.DeepClone();
            importedDoc.Id = Guid.NewGuid();
            importedDoc.CreatedAtUtc = now;
            importedDoc.UpdatedAtUtc = now;
            importedDoc.IconAssetId = RemapSingleAssetId(importedDoc.IconAssetId, idRemap, warnings, $"Tier list '{importedDoc.Title}' icon");

            foreach (var item in importedDoc.Items.Values)
            {
                RemapItemAssets(item, idRemap, warnings);
            }

            importedDoc.NormalizeIntegrity();

            return new BundleImportResult
            {
                Kind = BundleKind.TierList,
                TierList = importedDoc,
                ImportedAssetCount = importedAssetCount,
                Warnings = warnings
            };
        }

        if (manifest.Kind == BundleKind.Template)
        {
            if (manifest.Template is null)
            {
                throw new InvalidDataException("Template bundle is missing the 'template' payload.");
            }

            var importedTemplate = manifest.Template.DeepClone(newId: true);
            importedTemplate.CreatedAtUtc = now;
            importedTemplate.UpdatedAtUtc = now;
            importedTemplate.IconAssetId = RemapSingleAssetId(importedTemplate.IconAssetId, idRemap, warnings, $"Template '{importedTemplate.Name}' icon");

            foreach (var item in importedTemplate.StarterItems)
            {
                RemapItemAssets(item, idRemap, warnings);
            }

            return new BundleImportResult
            {
                Kind = BundleKind.Template,
                Template = importedTemplate,
                ImportedAssetCount = importedAssetCount,
                Warnings = warnings
            };
        }

        throw new InvalidDataException($"Unsupported bundle kind: '{manifest.Kind}'.");
    }

    private async Task ExportBundleCoreAsync(
        BundleManifest manifest,
        HashSet<string> referencedAssetIds,
        string destinationZipPath,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(destinationZipPath))
        {
            throw new ArgumentException("Destination archive path cannot be empty.", nameof(destinationZipPath));
        }

        var destinationDir = Path.GetDirectoryName(Path.GetFullPath(destinationZipPath));
        if (!string.IsNullOrWhiteSpace(destinationDir))
        {
            Directory.CreateDirectory(destinationDir);
        }

        var tempZipPath = destinationZipPath + ".tmp";

        try
        {
            await using (var zipFileStream = new FileStream(tempZipPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(zipFileStream, ZipArchiveMode.Create, leaveOpen: false))
            {
                foreach (var assetId in referencedAssetIds.OrderBy(id => id, StringComparer.Ordinal))
                {
                    ct.ThrowIfCancellationRequested();
                    var record = _assetStore.TryGetRecord(assetId);
                    var filePath = _assetStore.GetAssetFilePath(assetId);
                    if (record is null || filePath is null)
                    {
                        continue;
                    }

                    var archivePath = $"assets/{record.StoredFileName}";
                    var entry = archive.CreateEntry(archivePath, CompressionLevel.Optimal);
                    await using (var sourceStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    await using (var entryStream = entry.Open())
                    {
                        await sourceStream.CopyToAsync(entryStream, ct);
                    }

                    manifest.Assets.Add(new BundleAssetEntry
                    {
                        AssetId = record.Id,
                        OriginalFileName = record.OriginalFileName,
                        Extension = record.Extension,
                        Kind = record.Kind,
                        ArchivePath = archivePath
                    });
                }

                var manifestEntry = archive.CreateEntry(BundleManifest.ManifestEntryName, CompressionLevel.Optimal);
                await using var manifestStream = manifestEntry.Open();
                await JsonSerializer.SerializeAsync(manifestStream, manifest, JsonDefaults.Options, ct);
            }

            File.Move(tempZipPath, destinationZipPath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempZipPath))
                {
                    File.Delete(tempZipPath);
                }
            }
            catch
            {
                // Best-effort cleanup.
            }

            throw;
        }
    }

    private string? RemapSingleAssetId(
        string? assetId,
        Dictionary<string, string> idRemap,
        List<string> warnings,
        string contextLabel)
    {
        if (string.IsNullOrWhiteSpace(assetId))
        {
            return null;
        }

        if (idRemap.TryGetValue(assetId, out var mappedId))
        {
            return mappedId;
        }

        if (_assetStore.GetAssetFilePath(assetId) is null)
        {
            warnings.Add($"{contextLabel} references missing asset '{assetId}'.");
            return null;
        }

        return assetId;
    }

    private void RemapItemAssets(
        TierItem item,
        Dictionary<string, string> idRemap,
        List<string> warnings)
    {
        if (!string.IsNullOrWhiteSpace(item.AssetId))
        {
            if (idRemap.TryGetValue(item.AssetId, out var mappedId))
            {
                item.AssetId = mappedId;
            }
            else if (_assetStore.GetAssetFilePath(item.AssetId) is null)
            {
                warnings.Add($"Item '{item.Label}' references missing asset '{item.AssetId}'.");
                item.AssetId = null;
            }
        }

        if (!string.IsNullOrWhiteSpace(item.CoverAssetId))
        {
            if (idRemap.TryGetValue(item.CoverAssetId, out var mappedCoverId))
            {
                item.CoverAssetId = mappedCoverId;
            }
            else if (_assetStore.GetAssetFilePath(item.CoverAssetId) is null)
            {
                item.CoverAssetId = null;
            }
        }
    }

    private static string ValidateAndNormalizeArchivePath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            throw new InvalidDataException("Archive contains an empty entry path.");
        }

        var normalized = rawPath.Replace('\\', '/');

        if (normalized.StartsWith('/') || normalized.Contains(':') || normalized.Contains('\0'))
        {
            throw new InvalidDataException($"Archive contains an unsafe entry path: '{rawPath}'.");
        }

        var segments = normalized.Split('/');
        foreach (var segment in segments)
        {
            if (segment == "..")
            {
                throw new InvalidDataException($"Archive contains a path traversal sequence: '{rawPath}'.");
            }
        }

        return normalized;
    }
}
