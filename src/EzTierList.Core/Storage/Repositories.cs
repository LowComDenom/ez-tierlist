namespace EzTierList.Core.Storage;

public abstract class JsonEntityRepository<T>(string dataDir, string subFolder) where T : class {
    private readonly ConcurrentDictionary<string, (DateTime Mtime, long Len, T Value)> _cache = new(StringComparer.OrdinalIgnoreCase);
    protected string DirectoryPath { get; } = string.IsNullOrWhiteSpace(dataDir) ? throw new ArgumentException("Data directory cannot be empty.", nameof(dataDir)) : Path.Combine(dataDir, subFolder);

    protected string GetPath(Guid id) => Path.Combine(DirectoryPath, $"{id:D}.json");
    protected abstract void Normalize(T entity);
    protected abstract T CloneEntity(T entity);

    public async Task<T?> GetAsync(Guid id, CancellationToken ct = default) {
        var path = GetPath(id);
        if (!File.Exists(path)) { _cache.TryRemove(path, out _); return null; }
        if (await ReadAsync(path, ct) is not { } entity) return null;
        var fi = new FileInfo(path); _cache[path] = (fi.LastWriteTimeUtc, fi.Length, CloneEntity(entity)); return entity;
    }

    protected async Task<List<T>> LoadAllCachedAsync(bool clone, string? skipFile, CancellationToken ct) {
        Directory.CreateDirectory(DirectoryPath);
        var paths = Directory.EnumerateFiles(DirectoryPath, "*.json").Where(p => skipFile is null || !Path.GetFileName(p).Equals(skipFile, StringComparison.OrdinalIgnoreCase)).ToList();
        var active = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        foreach (var k in _cache.Keys) if (!active.Contains(k)) _cache.TryRemove(k, out _);
        var bag = new ConcurrentBag<T>();
        await Parallel.ForEachAsync(paths, ct, async (path, token) => {
            try {
                var fi = new FileInfo(path); if (!fi.Exists) return;
                if (_cache.TryGetValue(path, out var hit) && hit.Mtime == fi.LastWriteTimeUtc && hit.Len == fi.Length) { bag.Add(clone ? CloneEntity(hit.Value) : hit.Value); return; }
                if (await ReadAsync(path, token) is { } loaded) { _cache[path] = (fi.LastWriteTimeUtc, fi.Length, loaded); bag.Add(clone ? CloneEntity(loaded) : loaded); }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        });
        return bag.ToList();
    }

    protected async Task SaveEntityAsync(Guid id, T entity, CancellationToken ct) {
        var path = GetPath(id); await FileOps.WriteAtomicJsonAsync(path, entity, ct);
        var fi = new FileInfo(path); if (fi.Exists) _cache[path] = (fi.LastWriteTimeUtc, fi.Length, CloneEntity(entity));
    }

    public Task DeleteAsync(Guid id, CancellationToken ct = default) { ct.ThrowIfCancellationRequested(); var path = GetPath(id); _cache.TryRemove(path, out _); if (File.Exists(path)) File.Delete(path); return Task.CompletedTask; }

    private async Task<T?> ReadAsync(string path, CancellationToken ct) {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        var entity = await JsonSerializer.DeserializeAsync<T>(fs, JsonDefaults.Options, ct);
        if (entity is not null) Normalize(entity); return entity;
    }
}

public sealed class TierListRepository(string dataDirectory) : JsonEntityRepository<TierListDocument>(dataDirectory, "lists") {
    public string ListsDirectory => DirectoryPath;
    protected override void Normalize(TierListDocument doc) => doc.NormalizeIntegrity();
    protected override TierListDocument CloneEntity(TierListDocument doc) => doc.DeepClone();
    public async Task<IReadOnlyList<TierListSummary>> ListSummariesAsync(CancellationToken ct = default) => (await LoadAllCachedAsync(false, null, ct)).Select(d => d.ToSummary()).OrderByDescending(s => s.UpdatedAtUtc).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();
    public async Task<IReadOnlyList<TierListDocument>> GetAllAsync(CancellationToken ct = default) => (await LoadAllCachedAsync(true, null, ct)).OrderByDescending(d => d.UpdatedAtUtc).ToList();
    public Task SaveAsync(TierListDocument doc, CancellationToken ct = default) { ArgumentNullException.ThrowIfNull(doc); doc.NormalizeIntegrity(); doc.Touch(); return SaveEntityAsync(doc.Id, doc, ct); }
}

public sealed class TemplateRepository(string dataDirectory) : JsonEntityRepository<TierTemplate>(dataDirectory, "templates") {
    private const string SeededFile = ".seeded-ids.json";
    private readonly string _seededPath = Path.Combine(dataDirectory, "templates", SeededFile);
    public string TemplatesDirectory => DirectoryPath;
    protected override void Normalize(TierTemplate tpl) => tpl.Normalize();
    protected override TierTemplate CloneEntity(TierTemplate tpl) => tpl.DeepClone();
    public async Task<IReadOnlyList<TierTemplate>> ListAsync(CancellationToken ct = default) => (await LoadAllCachedAsync(true, SeededFile, ct)).OrderByDescending(t => t.UpdatedAtUtc).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    public Task SaveAsync(TierTemplate tpl, CancellationToken ct = default) { ArgumentNullException.ThrowIfNull(tpl); tpl.Normalize(); tpl.UpdatedAtUtc = DateTimeOffset.UtcNow; return SaveEntityAsync(tpl.Id, tpl, ct); }
    public Task EnsureSeedTemplatesAsync(CancellationToken ct = default) => SeedCoreAsync(false, ct);
    public Task<int> RestoreSeedTemplatesAsync(CancellationToken ct = default) => SeedCoreAsync(true, ct);

    private async Task<int> SeedCoreAsync(bool restoreAll, CancellationToken ct) {
        Directory.CreateDirectory(TemplatesDirectory);
        var (seeds, seeded) = (CreateSeedTemplates(), await LoadSeededAsync(ct));
        if (seeded is null) {
            seeded = [];
            if (!restoreAll && Directory.EnumerateFiles(TemplatesDirectory, "*.json").Any(p => !Path.GetFileName(p).Equals(SeededFile, StringComparison.OrdinalIgnoreCase)))
                for (var i = 0; i < Math.Min(4, seeds.Count); i++) seeded.Add(seeds[i].Id);
        }
        int saved = 0; bool changed = false;
        foreach (var s in seeds.Where(s => restoreAll || !seeded.Contains(s.Id))) { if (!File.Exists(GetPath(s.Id))) { await SaveAsync(s, ct); saved++; } if (seeded.Add(s.Id)) changed = true; }
        if (restoreAll || changed || !File.Exists(_seededPath)) await FileOps.WriteAtomicJsonAsync(_seededPath, seeded.OrderBy(x => x).ToList(), ct);
        return saved;
    }

    public static IReadOnlyList<TierTemplate> CreateSeedTemplates() {
        static List<TierDefinition> Defs(params (string N, string C)[] d) => d.Select(x => new TierDefinition { Name = x.N, Color = x.C }).ToList();
        static TierTemplate Seed(int n, string name, string desc, string cat, TierListLayout layout, LayoutOptions? opts = null, List<TierDefinition>? tiers = null) =>
            new() { Id = new Guid($"10000000-0000-0000-0000-{n:D12}"), Name = name, Description = desc, Category = cat, Layout = layout, LayoutOptions = opts ?? new(), Tiers = tiers ?? [] };
        var sf = TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Classic);
        return [
            Seed(1, "Classic S–F", "Balanced six-tier ranking layout with muted colors.", "General", TierListLayout.Classic, tiers: sf),
            Seed(2, "Compact S–D", "Streamlined five-tier layout without an F row.", "General", TierListLayout.Classic, tiers: sf.Take(5).Select(t => t.Clone()).ToList()),
            Seed(3, "Priority Matrix", "Decision-focused ranking for tasks, features, or backlog items.", "Productivity", TierListLayout.Classic, tiers: Defs(("Must", "#D96B70"), ("Should", "#DF9B5F"), ("Could", "#6FA8DC"), ("Skip", "#8E939C"))),
            Seed(4, "5-Star Scale", "Simple numeric rating from 5 down to 1.", "General", TierListLayout.Classic, tiers: Defs(("5 ★", "#E5C07B"), ("4 ★", "#A3BE8C"), ("3 ★", "#81A1C1"), ("2 ★", "#B48EAD"), ("1 ★", "#8A8F98"))),
            Seed(5, "Pyramid Ranking", "Centered pyramid narrowing from broad base to exclusive apex.", "General", TierListLayout.Pyramid, tiers: TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Pyramid)),
            Seed(6, "Category Grid", "Multi-column card layout for compact side-by-side grouping.", "General", TierListLayout.Grid, new() { GridColumns = 3 }, sf.Select(t => t.Clone()).ToList()),
            Seed(7, "Top 5 Ranked List", "One item per rank with swap and bump placement.", "General", TierListLayout.RankedList, tiers: TierListDocument.CreateDefaultTierDefinitions(TierListLayout.RankedList)),
            Seed(8, "Alignment Chart (3×3)", "Classic Lawful–Chaotic × Good–Evil matrix.", "General", TierListLayout.AlignmentChart, tiers: TierListDocument.CreateDefaultTierDefinitions(TierListLayout.AlignmentChart)),
            Seed(9, "8-Team Bracket", "Single-elimination tournament from Quarterfinals to Champion.", "Tournament", TierListLayout.Bracket, new() { BracketSize = 8 }),
            Seed(10, "Rating Spectrum", "Continuous horizontal scale between two opposing poles.", "General", TierListLayout.Spectrum),
            Seed(11, "2×2 Quadrant Chart", "Continuous X/Y plane for Impact vs. Effort decisions.", "Productivity", TierListLayout.QuadrantChart)
        ];
    }

    private async Task<HashSet<Guid>?> LoadSeededAsync(CancellationToken ct) {
        if (!File.Exists(_seededPath)) return null;
        try { await using var fs = new FileStream(_seededPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true); return await JsonSerializer.DeserializeAsync<List<Guid>>(fs, JsonDefaults.Options, ct) is { } ids ? [.. ids] : null; }
        catch { return null; }
    }
}
