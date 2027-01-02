namespace EzTierList.Core.Storage;

public sealed class AssetStore {
    private readonly string _indexPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<string, AssetRecord> _index = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _loaded, _indexDirty;
    private int _batchDepth;
    public string AssetsDirectory { get; }

    public AssetStore(string dataDir) {
        if (string.IsNullOrWhiteSpace(dataDir)) throw new ArgumentException("Data directory cannot be empty.", nameof(dataDir));
        AssetsDirectory = Path.Combine(dataDir, "assets"); _indexPath = Path.Combine(AssetsDirectory, "index.json");
    }

    public async Task InitializeAsync(CancellationToken ct = default) { if (_loaded) return; await _gate.WaitAsync(ct); try { EnsureLoadedLocked(); } finally { _gate.Release(); } }
    public async Task RunBatchAsync(Func<Task> action, CancellationToken ct = default) { Interlocked.Increment(ref _batchDepth); try { await action(); } finally { if (Interlocked.Decrement(ref _batchDepth) == 0 && _indexDirty) await FlushIndexAsync(CancellationToken.None); } }
    public async Task FlushIndexAsync(CancellationToken ct = default) { await _gate.WaitAsync(ct); try { EnsureLoadedLocked(); if (_indexDirty) await SaveIndexLockedAsync(ct); } finally { _gate.Release(); } }

    public async Task<AssetRecord> ImportFileAsync(string srcPath, CancellationToken ct = default) {
        if (string.IsNullOrWhiteSpace(srcPath) || !File.Exists(srcPath)) throw new FileNotFoundException("Source asset file was not found.", srcPath);
        await using var fs = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        return await ImportStreamAsync(fs, Path.GetFileName(srcPath), ct);
    }

    public async Task<AssetRecord> ImportStreamAsync(Stream stream, string originalFileName, CancellationToken ct = default) {
        ArgumentNullException.ThrowIfNull(stream);
        var safeName = string.IsNullOrWhiteSpace(originalFileName) ? "asset" : Path.GetFileName(originalFileName);
        var ext = AssetClassifier.NormalizeExtension(Path.GetExtension(safeName));
        Directory.CreateDirectory(AssetsDirectory);
        var (tmp, buf) = (Path.Combine(AssetsDirectory, $".import-{Guid.NewGuid():N}.tmp"), ArrayPool<byte>.Shared.Rent(81920));
        try {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0; int read;
            await using (var tf = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                while ((read = await stream.ReadAsync(buf, ct)) > 0) { hasher.AppendData(buf, 0, read); await tf.WriteAsync(buf.AsMemory(0, read), ct); total += read; }
            var (hash, stored) = (Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant(), "");
            stored = hash + ext;
            await _gate.WaitAsync(ct);
            try {
                EnsureLoadedLocked();
                if (_index.TryGetValue(hash, out var existing) && File.Exists(Path.Combine(AssetsDirectory, existing.StoredFileName))) return existing;
                var dest = Path.Combine(AssetsDirectory, stored); if (!File.Exists(dest)) File.Move(tmp, dest, true);
                var rec = new AssetRecord { Id = hash, OriginalFileName = safeName, Extension = ext, Kind = AssetClassifier.ClassifyExtension(ext), SizeBytes = total, StoredFileName = stored };
                _index[hash] = rec;
                if (Volatile.Read(ref _batchDepth) > 0) _indexDirty = true; else await SaveIndexLockedAsync(ct);
                return rec;
            }
            finally { _gate.Release(); }
        }
        finally { ArrayPool<byte>.Shared.Return(buf); FileOps.TryDelete(tmp); }
    }

    public AssetRecord? TryGetRecord(string? id) { if (string.IsNullOrWhiteSpace(id)) return null; EnsureLoaded(); return _index.GetValueOrDefault(id); }
    public string? GetAssetFilePath(string? id) => TryGetFile(id, out _, out var p) ? p : null;
    public IReadOnlyList<AssetRecord> ListAllRecords() { EnsureLoaded(); return _index.Values.OrderBy(r => r.OriginalFileName, StringComparer.OrdinalIgnoreCase).ToList(); }
    public bool TryGetFile(string? id, out AssetRecord record, out string fullPath) {
        record = null!; fullPath = "";
        if (TryGetRecord(id) is not { } rec) return false;
        var path = Path.Combine(AssetsDirectory, rec.StoredFileName);
        if (!File.Exists(path)) return false;
        record = rec; fullPath = path; return true;
    }

    public Task<(int RemovedCount, long BytesReclaimed)> DeleteAssetsAsync(IEnumerable<string> ids, CancellationToken ct = default) =>
        new HashSet<string>(ids.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase) is { Count: > 0 } t ? DeleteCoreAsync(t.Contains, null, ct) : Task.FromResult((0, 0L));
    public Task<(int RemovedCount, long BytesReclaimed)> CleanupOrphanedAssetsAsync(ISet<string> refs, CancellationToken ct = default) =>
        new HashSet<string>(refs, StringComparer.OrdinalIgnoreCase) is var r ? DeleteCoreAsync(id => !r.Contains(id), r, ct) : Task.FromResult((0, 0L));

    private async Task<(int RemovedCount, long BytesReclaimed)> DeleteCoreAsync(Func<string, bool> shouldRemove, HashSet<string>? keepRefs, CancellationToken ct) {
        await _gate.WaitAsync(ct);
        try {
            EnsureLoadedLocked(); int removed = 0; long reclaimed = 0;
            bool DelDisk(string fp) { if (!File.Exists(fp)) return true; try { var fi = new FileInfo(fp); var len = fi.Length; fi.Delete(); reclaimed += len; removed++; return true; } catch { return false; } }
            foreach (var id in _index.Keys.Where(shouldRemove).ToList()) if (_index.TryGetValue(id, out var rec) && DelDisk(Path.Combine(AssetsDirectory, rec.StoredFileName))) _index.TryRemove(id, out _);
            if (keepRefs is not null && Directory.Exists(AssetsDirectory)) {
                var keep = _index.Where(k => keepRefs.Contains(k.Key)).Select(k => k.Value.StoredFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var fp in Directory.EnumerateFiles(AssetsDirectory)) { var fn = Path.GetFileName(fp); if (!fn.Equals("index.json", StringComparison.OrdinalIgnoreCase) && !fn.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && !keep.Contains(fn)) DelDisk(fp); }
            }
            await SaveIndexLockedAsync(ct); return (removed, reclaimed);
        }
        finally { _gate.Release(); }
    }

    private async Task SaveIndexLockedAsync(CancellationToken ct) { await FileOps.WriteAtomicJsonAsync(_indexPath, _index.Values.OrderBy(r => r.Id, StringComparer.Ordinal).ToList(), ct); _indexDirty = false; }
    private void EnsureLoaded() { if (_loaded) return; _gate.Wait(); try { EnsureLoadedLocked(); } finally { _gate.Release(); } }
    private void EnsureLoadedLocked() {
        if (_loaded) return; Directory.CreateDirectory(AssetsDirectory); _index.Clear();
        if (File.Exists(_indexPath)) try { using var fs = File.OpenRead(_indexPath); foreach (var r in JsonSerializer.Deserialize<List<AssetRecord>>(fs, JsonDefaults.Options) ?? []) if (!string.IsNullOrWhiteSpace(r.Id)) _index[r.Id] = r; } catch { _index.Clear(); }
        _loaded = true;
    }
}
