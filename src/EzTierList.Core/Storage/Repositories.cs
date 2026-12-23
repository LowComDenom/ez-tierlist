using System.Text.Json;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

public sealed class TierListRepository
{
    public string ListsDirectory { get; }

    public TierListRepository(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));
        ListsDirectory = Path.Combine(dataDirectory, "lists");
    }

    public async Task<IReadOnlyList<TierListSummary>> ListSummariesAsync(CancellationToken ct = default) =>
        (await GetAllAsync(ct)).Select(d => d.ToSummary())
            .OrderByDescending(s => s.UpdatedAtUtc).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();

    public async Task<IReadOnlyList<TierListDocument>> GetAllAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(ListsDirectory);
        var list = new List<TierListDocument>();
        foreach (var path in Directory.EnumerateFiles(ListsDirectory, "*.json"))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (JsonSerializer.Deserialize<TierListDocument>(await File.ReadAllTextAsync(path, ct), JsonDefaults.Options) is { } doc)
                { doc.NormalizeIntegrity(); list.Add(doc); }
            }
            catch { }
        }
        return list.OrderByDescending(d => d.UpdatedAtUtc).ToList();
    }

    public async Task<TierListDocument?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var path = Path.Combine(ListsDirectory, $"{id:D}.json");
        if (!File.Exists(path)) return null;
        var doc = JsonSerializer.Deserialize<TierListDocument>(await File.ReadAllTextAsync(path, ct), JsonDefaults.Options);
        doc?.NormalizeIntegrity();
        return doc;
    }

    public Task SaveAsync(TierListDocument doc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(doc);
        doc.NormalizeIntegrity(); doc.Touch();
        return JsonDefaults.WriteAtomicAsync(Path.Combine(ListsDirectory, $"{doc.Id:D}.json"), doc, ct);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var path = Path.Combine(ListsDirectory, $"{id:D}.json");
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }
}

public sealed class TemplateRepository
{
    private const string SeededFile = ".seeded-ids.json";
    private readonly string _seededPath;
    public string TemplatesDirectory { get; }

    public TemplateRepository(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));
        TemplatesDirectory = Path.Combine(dataDirectory, "templates");
        _seededPath = Path.Combine(TemplatesDirectory, SeededFile);
    }

    public async Task<IReadOnlyList<TierTemplate>> ListAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(TemplatesDirectory);
        var list = new List<TierTemplate>();
        foreach (var path in Directory.EnumerateFiles(TemplatesDirectory, "*.json"))
        {
            if (Path.GetFileName(path).Equals(SeededFile, StringComparison.OrdinalIgnoreCase)) continue;
            ct.ThrowIfCancellationRequested();
            try
            {
                if (JsonSerializer.Deserialize<TierTemplate>(await File.ReadAllTextAsync(path, ct), JsonDefaults.Options) is { } t)
                { (t.LayoutOptions ??= new()).Normalize(); list.Add(t); }
            }
            catch { }
        }
        return list.OrderByDescending(t => t.UpdatedAtUtc).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<TierTemplate?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var path = GetPath(id);
        if (!File.Exists(path)) return null;
        var t = JsonSerializer.Deserialize<TierTemplate>(await File.ReadAllTextAsync(path, ct), JsonDefaults.Options);
        if (t is not null) (t.LayoutOptions ??= new()).Normalize();
        return t;
    }

    public Task SaveAsync(TierTemplate template, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        (template.LayoutOptions ??= new()).Normalize();
        template.UpdatedAtUtc = DateTimeOffset.UtcNow;
        return JsonDefaults.WriteAtomicAsync(GetPath(template.Id), template, ct);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var path = GetPath(id);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public async Task EnsureSeedTemplatesAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(TemplatesDirectory);
        var seeds = CreateSeedTemplates();
        var seeded = await LoadSeededAsync(ct);
        if (seeded is null)
        {
            seeded = [];
            if (Directory.EnumerateFiles(TemplatesDirectory, "*.json").Any(p => !Path.GetFileName(p).Equals(SeededFile, StringComparison.OrdinalIgnoreCase)))
                for (var i = 0; i < Math.Min(4, seeds.Count); i++) seeded.Add(seeds[i].Id);
        }
        var changed = false;
        foreach (var s in seeds.Where(s => !seeded.Contains(s.Id)))
        {
            if (!File.Exists(GetPath(s.Id))) await SaveAsync(s, ct);
            seeded.Add(s.Id); changed = true;
        }
        if (changed || !File.Exists(_seededPath)) await JsonDefaults.WriteAtomicAsync(_seededPath, seeded.OrderBy(x => x).ToList(), ct);
    }

    public async Task<int> RestoreSeedTemplatesAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(TemplatesDirectory);
        var seeded = await LoadSeededAsync(ct) ?? [];
        var restored = 0;
        foreach (var s in CreateSeedTemplates())
        {
            if (!File.Exists(GetPath(s.Id))) { await SaveAsync(s, ct); restored++; }
            seeded.Add(s.Id);
        }
        await JsonDefaults.WriteAtomicAsync(_seededPath, seeded.OrderBy(x => x).ToList(), ct);
        return restored;
    }

    public static IReadOnlyList<TierTemplate> CreateSeedTemplates()
    {
        static TierDefinition[] Defs(params (string N, string C)[] d) => d.Select(x => new TierDefinition { Name = x.N, Color = x.C }).ToArray();
        static TierTemplate Seed(int n, string name, string desc, string category, TierListLayout layout, LayoutOptions? opts, params TierDefinition[] tiers) => new()
        {
            Id = new Guid($"10000000-0000-0000-0000-{n:D12}"), Name = name, Description = desc, Category = category,
            Layout = layout, LayoutOptions = opts ?? new(), Tiers = [.. tiers]
        };

        var sf = Defs(("S", "#E06C75"), ("A", "#E59A6B"), ("B", "#E5C07B"), ("C", "#98C379"), ("D", "#61AFEF"), ("F", "#8A8F98"));
        return
        [
            Seed(1, "Classic S–F", "Balanced six-tier ranking layout with muted colors.", "General", TierListLayout.Classic, null, sf),
            Seed(2, "Compact S–D", "Streamlined five-tier layout without an F row.", "General", TierListLayout.Classic, null, sf[..5]),
            Seed(3, "Priority Matrix", "Decision-focused ranking for tasks, features, or backlog items.", "Productivity", TierListLayout.Classic, null,
                Defs(("Must", "#D96B70"), ("Should", "#DF9B5F"), ("Could", "#6FA8DC"), ("Skip", "#8E939C"))),
            Seed(4, "5-Star Scale", "Simple numeric rating from 5 down to 1.", "General", TierListLayout.Classic, null,
                Defs(("5 ★", "#E5C07B"), ("4 ★", "#A3BE8C"), ("3 ★", "#81A1C1"), ("2 ★", "#B48EAD"), ("1 ★", "#8A8F98"))),
            Seed(5, "Pyramid Ranking", "Centered pyramid narrowing from broad base to exclusive apex.", "General", TierListLayout.Pyramid, null,
                Defs(("Apex", "#E06C75"), ("Upper", "#E59A6B"), ("Mid", "#E5C07B"), ("Base", "#61AFEF"))),
            Seed(6, "Category Grid", "Multi-column card layout for compact side-by-side grouping.", "General", TierListLayout.Grid, new() { GridColumns = 3 }, sf),
            Seed(7, "Top 5 Ranked List", "One item per rank with swap and bump placement.", "General", TierListLayout.RankedList, null,
                Defs(("#1", "#E5C07B"), ("#2", "#B8C0CC"), ("#3", "#D89A6A"), ("#4", "#61AFEF"), ("#5", "#8A8F98"))),
            Seed(8, "Alignment Chart (3×3)", "Classic Lawful–Chaotic × Good–Evil matrix.", "General", TierListLayout.AlignmentChart, new(),
                Defs(("Lawful Good", "#98C379"), ("Neutral Good", "#81A1C1"), ("Chaotic Good", "#B48EAD"),
                     ("Lawful Neutral", "#E5C07B"), ("True Neutral", "#8A8F98"), ("Chaotic Neutral", "#E59A6B"),
                     ("Lawful Evil", "#61AFEF"), ("Neutral Evil", "#D97A7E"), ("Chaotic Evil", "#E06C75"))),
            Seed(9, "8-Team Bracket", "Single-elimination tournament from Quarterfinals to Champion.", "Tournament", TierListLayout.Bracket, new() { BracketSize = 8 }),
            Seed(10, "Rating Spectrum", "Continuous horizontal scale between two opposing poles.", "General", TierListLayout.Spectrum, new()),
            Seed(11, "2×2 Quadrant Chart", "Continuous X/Y plane for Impact vs. Effort decisions.", "Productivity", TierListLayout.QuadrantChart, new())
        ];
    }

    private async Task<HashSet<Guid>?> LoadSeededAsync(CancellationToken ct)
    {
        if (!File.Exists(_seededPath)) return null;
        try { return JsonSerializer.Deserialize<List<Guid>>(await File.ReadAllTextAsync(_seededPath, ct), JsonDefaults.Options) is { } ids ? [.. ids] : null; }
        catch { return null; }
    }

    private string GetPath(Guid id) => Path.Combine(TemplatesDirectory, $"{id:D}.json");
}
