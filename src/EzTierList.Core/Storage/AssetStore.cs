using System.Security.Cryptography;
using System.Text.Json;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

public sealed class AssetStore
{
    private readonly string _assetsDirectory;
    private readonly string _indexPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, AssetRecord> _index = new(StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

    public string AssetsDirectory => _assetsDirectory;

    public AssetStore(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));
        }

        _assetsDirectory = Path.Combine(dataDirectory, "assets");
        _indexPath = Path.Combine(_assetsDirectory, "index.json");
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            EnsureLoadedCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AssetRecord> ImportFileAsync(string sourceFilePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
        {
            throw new FileNotFoundException("Source asset file was not found.", sourceFilePath);
        }

        var originalFileName = Path.GetFileName(sourceFilePath);
        await using var stream = new FileStream(sourceFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return await ImportStreamAsync(stream, originalFileName, ct);
    }

    public async Task<AssetRecord> ImportStreamAsync(
        Stream stream,
        string originalFileName,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var safeOriginalName = string.IsNullOrWhiteSpace(originalFileName)
            ? "asset"
            : Path.GetFileName(originalFileName);
        var extension = AssetClassifier.NormalizeExtension(Path.GetExtension(safeOriginalName));

        Directory.CreateDirectory(_assetsDirectory);
        var tempPath = Path.Combine(_assetsDirectory, $".import-{Guid.NewGuid():N}.tmp");

        string hashHex;
        long totalBytes = 0;

        try
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var tempFile = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(buffer, ct)) > 0)
                {
                    hasher.AppendData(buffer, 0, read);
                    await tempFile.WriteAsync(buffer.AsMemory(0, read), ct);
                    totalBytes += read;
                }
            }

            hashHex = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
            var storedFileName = $"{hashHex}{extension}";
            var destinationPath = Path.Combine(_assetsDirectory, storedFileName);

            await _gate.WaitAsync(ct);
            try
            {
                EnsureLoadedCore();

                if (_index.TryGetValue(hashHex, out var existing) &&
                    File.Exists(Path.Combine(_assetsDirectory, existing.StoredFileName)))
                {
                    TryDeleteFile(tempPath);
                    return existing;
                }

                if (File.Exists(destinationPath))
                {
                    TryDeleteFile(tempPath);
                }
                else
                {
                    File.Move(tempPath, destinationPath, overwrite: true);
                }

                var record = new AssetRecord
                {
                    Id = hashHex,
                    OriginalFileName = safeOriginalName,
                    Extension = extension,
                    Kind = AssetClassifier.ClassifyExtension(extension),
                    SizeBytes = totalBytes,
                    StoredFileName = storedFileName,
                    AddedAtUtc = DateTimeOffset.UtcNow
                };

                _index[hashHex] = record;
                await SaveIndexCoreAsync(ct);
                return record;
            }
            finally
            {
                _gate.Release();
            }
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    public AssetRecord? TryGetRecord(string? assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId))
        {
            return null;
        }

        _gate.Wait();
        try
        {
            EnsureLoadedCore();
            return _index.GetValueOrDefault(assetId);
        }
        finally
        {
            _gate.Release();
        }
    }

    public string? GetAssetFilePath(string? assetId)
    {
        var record = TryGetRecord(assetId);
        if (record is null)
        {
            return null;
        }

        var fullPath = Path.Combine(_assetsDirectory, record.StoredFileName);
        return File.Exists(fullPath) ? fullPath : null;
    }

    public IReadOnlyList<AssetRecord> ListAllRecords()
    {
        _gate.Wait();
        try
        {
            EnsureLoadedCore();
            return _index.Values.OrderBy(r => r.OriginalFileName, StringComparer.OrdinalIgnoreCase).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(int RemovedCount, long BytesReclaimed)> CleanupOrphanedAssetsAsync(
        ISet<string> referencedAssetIds,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(referencedAssetIds);

        var referenced = new HashSet<string>(referencedAssetIds, StringComparer.OrdinalIgnoreCase);

        await _gate.WaitAsync(ct);
        try
        {
            EnsureLoadedCore();

            var removedCount = 0;
            long bytesReclaimed = 0;

            var orphanedIds = _index.Keys.Where(id => !referenced.Contains(id)).ToList();
            var keepFiles = _index
                .Where(kvp => referenced.Contains(kvp.Key))
                .Select(kvp => kvp.Value.StoredFileName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var id in orphanedIds)
            {
                var record = _index[id];
                var filePath = Path.Combine(_assetsDirectory, record.StoredFileName);
                if (File.Exists(filePath))
                {
                    try
                    {
                        var info = new FileInfo(filePath);
                        var len = info.Length;
                        info.Delete();
                        bytesReclaimed += len;
                        removedCount++;
                    }
                    catch
                    {
                        // Skip files locked by an external app.
                        continue;
                    }
                }

                _index.Remove(id);
            }

            // Also remove stray files not tracked in index.json.
            if (Directory.Exists(_assetsDirectory))
            {
                foreach (var filePath in Directory.EnumerateFiles(_assetsDirectory))
                {
                    var fileName = Path.GetFileName(filePath);
                    if (string.Equals(fileName, "index.json", StringComparison.OrdinalIgnoreCase) ||
                        fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                        keepFiles.Contains(fileName))
                    {
                        continue;
                    }

                    try
                    {
                        var info = new FileInfo(filePath);
                        var len = info.Length;
                        info.Delete();
                        bytesReclaimed += len;
                        removedCount++;
                    }
                    catch
                    {
                        // Ignore locked files.
                    }
                }
            }

            await SaveIndexCoreAsync(ct);
            return (removedCount, bytesReclaimed);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void EnsureLoadedCore()
    {
        if (_loaded)
        {
            return;
        }

        Directory.CreateDirectory(_assetsDirectory);
        _index = new Dictionary<string, AssetRecord>(StringComparer.OrdinalIgnoreCase);

        if (File.Exists(_indexPath))
        {
            try
            {
                var json = File.ReadAllText(_indexPath);
                var records = JsonSerializer.Deserialize<List<AssetRecord>>(json, JsonDefaults.Options);
                if (records is not null)
                {
                    foreach (var record in records)
                    {
                        if (!string.IsNullOrWhiteSpace(record.Id))
                        {
                            _index[record.Id] = record;
                        }
                    }
                }
            }
            catch
            {
                // If index is corrupt, start with an empty index without crashing the app.
                _index = new Dictionary<string, AssetRecord>(StringComparer.OrdinalIgnoreCase);
            }
        }

        _loaded = true;
    }

    private async Task SaveIndexCoreAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(_assetsDirectory);
        var tempPath = _indexPath + ".tmp";
        var json = JsonSerializer.Serialize(_index.Values.OrderBy(r => r.Id, StringComparer.Ordinal).ToList(), JsonDefaults.Options);
        await File.WriteAllTextAsync(tempPath, json, ct);
        File.Move(tempPath, _indexPath, overwrite: true);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
