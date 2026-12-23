using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

internal static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

    public static async Task WriteAtomicAsync<T>(string path, T value, CancellationToken ct)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var json = JsonSerializer.Serialize(value, Options);
        var gate = Gates.GetOrAdd(full, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        var tmp = $"{full}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(tmp, json, ct);
            for (var attempt = 0; ; attempt++)
            {
                try { File.Move(tmp, full, overwrite: true); break; }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 3) { await Task.Delay(30 * (attempt + 1), ct); }
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            gate.Release();
        }
    }
}

public sealed class AssetStore
{
    private readonly string _indexPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, AssetRecord> _index = new(StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

    public string AssetsDirectory { get; }

    public AssetStore(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));
        AssetsDirectory = Path.Combine(dataDirectory, "assets");
        _indexPath = Path.Combine(AssetsDirectory, "index.json");
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try { EnsureLoaded(); } finally { _gate.Release(); }
    }

    public async Task<AssetRecord> ImportFileAsync(string sourceFilePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            throw new FileNotFoundException("Source asset file was not found.", sourceFilePath);
        await using var fs = new FileStream(sourceFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return await ImportStreamAsync(fs, Path.GetFileName(sourceFilePath), ct);
    }

    public async Task<AssetRecord> ImportStreamAsync(Stream stream, string originalFileName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var safeName = string.IsNullOrWhiteSpace(originalFileName) ? "asset" : Path.GetFileName(originalFileName);
        var ext = AssetClassifier.NormalizeExtension(Path.GetExtension(safeName));
        Directory.CreateDirectory(AssetsDirectory);
        var tmp = Path.Combine(AssetsDirectory, $".import-{Guid.NewGuid():N}.tmp");

        try
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            await using (var tf = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buf = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(buf, ct)) > 0)
                {
                    hasher.AppendData(buf, 0, read);
                    await tf.WriteAsync(buf.AsMemory(0, read), ct);
                    total += read;
                }
            }

            var hash = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
            var stored = hash + ext;
            var dest = Path.Combine(AssetsDirectory, stored);

            await _gate.WaitAsync(ct);
            try
            {
                EnsureLoaded();
                if (_index.TryGetValue(hash, out var existing) && File.Exists(Path.Combine(AssetsDirectory, existing.StoredFileName)))
                    return existing;
                if (!File.Exists(dest)) File.Move(tmp, dest, overwrite: true);

                var rec = new AssetRecord
                {
                    Id = hash, OriginalFileName = safeName, Extension = ext,
                    Kind = AssetClassifier.ClassifyExtension(ext), SizeBytes = total, StoredFileName = stored
                };
                _index[hash] = rec;
                await JsonDefaults.WriteAtomicAsync(_indexPath, _index.Values.OrderBy(r => r.Id, StringComparer.Ordinal).ToList(), ct);
                return rec;
            }
            finally { _gate.Release(); }
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
    }

    public AssetRecord? TryGetRecord(string? assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId)) return null;
        _gate.Wait();
        try { EnsureLoaded(); return _index.GetValueOrDefault(assetId); } finally { _gate.Release(); }
    }

    public string? GetAssetFilePath(string? assetId)
    {
        if (TryGetRecord(assetId) is not { } rec) return null;
        var full = Path.Combine(AssetsDirectory, rec.StoredFileName);
        return File.Exists(full) ? full : null;
    }

    public IReadOnlyList<AssetRecord> ListAllRecords()
    {
        _gate.Wait();
        try { EnsureLoaded(); return _index.Values.OrderBy(r => r.OriginalFileName, StringComparer.OrdinalIgnoreCase).ToList(); }
        finally { _gate.Release(); }
    }

    public async Task<(int RemovedCount, long BytesReclaimed)> DeleteAssetsAsync(IEnumerable<string> assetIds, CancellationToken ct = default)
    {
        var targets = new HashSet<string>(assetIds.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase);
        if (targets.Count == 0) return (0, 0);
        await _gate.WaitAsync(ct);
        try
        {
            EnsureLoaded();
            int removed = 0; long reclaimed = 0;
            foreach (var id in targets)
            {
                if (!_index.TryGetValue(id, out var rec)) continue;
                var fp = Path.Combine(AssetsDirectory, rec.StoredFileName);
                if (File.Exists(fp))
                {
                    try { var info = new FileInfo(fp); var len = info.Length; info.Delete(); reclaimed += len; removed++; }
                    catch { continue; }
                }
                _index.Remove(id);
            }
            await JsonDefaults.WriteAtomicAsync(_indexPath, _index.Values.OrderBy(r => r.Id, StringComparer.Ordinal).ToList(), ct);
            return (removed, reclaimed);
        }
        finally { _gate.Release(); }
    }

    public async Task<(int RemovedCount, long BytesReclaimed)> CleanupOrphanedAssetsAsync(ISet<string> referencedAssetIds, CancellationToken ct = default)
    {
        var refs = new HashSet<string>(referencedAssetIds, StringComparer.OrdinalIgnoreCase);
        await _gate.WaitAsync(ct);
        try
        {
            EnsureLoaded();
            int removed = 0; long reclaimed = 0;
            var keep = _index.Where(k => refs.Contains(k.Key)).Select(k => k.Value.StoredFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var id in _index.Keys.Where(id => !refs.Contains(id)).ToList())
            {
                var fp = Path.Combine(AssetsDirectory, _index[id].StoredFileName);
                if (File.Exists(fp))
                {
                    try { var info = new FileInfo(fp); var len = info.Length; info.Delete(); reclaimed += len; removed++; }
                    catch { continue; }
                }
                _index.Remove(id);
            }
            if (Directory.Exists(AssetsDirectory))
            {
                foreach (var fp in Directory.EnumerateFiles(AssetsDirectory))
                {
                    var fn = Path.GetFileName(fp);
                    if (fn.Equals("index.json", StringComparison.OrdinalIgnoreCase) || fn.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || keep.Contains(fn)) continue;
                    try { var info = new FileInfo(fp); var len = info.Length; info.Delete(); reclaimed += len; removed++; } catch { }
                }
            }
            await JsonDefaults.WriteAtomicAsync(_indexPath, _index.Values.OrderBy(r => r.Id, StringComparer.Ordinal).ToList(), ct);
            return (removed, reclaimed);
        }
        finally { _gate.Release(); }
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        Directory.CreateDirectory(AssetsDirectory);
        _index = new(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(_indexPath))
        {
            try
            {
                foreach (var r in JsonSerializer.Deserialize<List<AssetRecord>>(File.ReadAllText(_indexPath), JsonDefaults.Options) ?? [])
                    if (!string.IsNullOrWhiteSpace(r.Id)) _index[r.Id] = r;
            }
            catch { _index = new(StringComparer.OrdinalIgnoreCase); }
        }
        _loaded = true;
    }
}
