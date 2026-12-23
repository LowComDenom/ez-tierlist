using System.Text.Json;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

public sealed class TemplateRepository
{
    private const string SeededIdsFileName = ".seeded-ids.json";
    private readonly string _templatesDirectory;
    private readonly string _seededIdsPath;

    public string TemplatesDirectory => _templatesDirectory;

    public TemplateRepository(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));
        }

        _templatesDirectory = Path.Combine(dataDirectory, "templates");
        _seededIdsPath = Path.Combine(_templatesDirectory, SeededIdsFileName);
    }

    public async Task<IReadOnlyList<TierTemplate>> ListAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(_templatesDirectory);
        var results = new List<TierTemplate>();

        foreach (var path in Directory.EnumerateFiles(_templatesDirectory, "*.json"))
        {
            if (string.Equals(Path.GetFileName(path), SeededIdsFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ct.ThrowIfCancellationRequested();
            try
            {
                var json = await File.ReadAllTextAsync(path, ct);
                var template = JsonSerializer.Deserialize<TierTemplate>(json, JsonDefaults.Options);
                if (template is not null)
                {
                    template.LayoutOptions ??= new LayoutOptions();
                    template.LayoutOptions.Normalize();
                    results.Add(template);
                }
            }
            catch
            {
                // Skip unreadable template files rather than failing the gallery.
            }
        }

        return results
            .OrderByDescending(t => t.UpdatedAtUtc)
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<TierTemplate?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var path = GetTemplatePath(id);
        if (!File.Exists(path))
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(path, ct);
        var template = JsonSerializer.Deserialize<TierTemplate>(json, JsonDefaults.Options);
        if (template is not null)
        {
            template.LayoutOptions ??= new LayoutOptions();
            template.LayoutOptions.Normalize();
        }
        return template;
    }

    public async Task SaveAsync(TierTemplate template, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        Directory.CreateDirectory(_templatesDirectory);

        template.LayoutOptions ??= new LayoutOptions();
        template.LayoutOptions.Normalize();
        template.UpdatedAtUtc = DateTimeOffset.UtcNow;

        var path = GetTemplatePath(template.Id);
        var tempPath = path + ".tmp";
        var json = JsonSerializer.Serialize(template, JsonDefaults.Options);
        await File.WriteAllTextAsync(tempPath, json, ct);
        File.Move(tempPath, path, overwrite: true);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var path = GetTemplatePath(id);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public async Task EnsureSeedTemplatesAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(_templatesDirectory);

        var seeds = CreateSeedTemplates();
        var seededIds = await LoadSeededIdsAsync(ct);

        // Legacy upgrade: if templates already exist on disk without .seeded-ids.json,
        // assume original 4 classic seeds were already offered once (so deleted ones stay deleted),
        // while still adding the 7 new layout seed templates.
        if (seededIds is null)
        {
            var hasExistingTemplates = Directory
                .EnumerateFiles(_templatesDirectory, "*.json")
                .Any(p => !string.Equals(Path.GetFileName(p), SeededIdsFileName, StringComparison.OrdinalIgnoreCase));

            seededIds = new HashSet<Guid>();
            if (hasExistingTemplates)
            {
                for (var i = 0; i < Math.Min(4, seeds.Count); i++)
                {
                    seededIds.Add(seeds[i].Id);
                }
            }
        }

        var changed = false;
        foreach (var seed in seeds)
        {
            if (seededIds.Contains(seed.Id))
            {
                continue;
            }

            if (!File.Exists(GetTemplatePath(seed.Id)))
            {
                await SaveAsync(seed, ct);
            }

            seededIds.Add(seed.Id);
            changed = true;
        }

        if (changed || !File.Exists(_seededIdsPath))
        {
            await SaveSeededIdsAsync(seededIds, ct);
        }
    }

    public async Task<int> RestoreSeedTemplatesAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(_templatesDirectory);
        var seeds = CreateSeedTemplates();
        var seededIds = await LoadSeededIdsAsync(ct) ?? new HashSet<Guid>();
        var restored = 0;

        foreach (var seed in seeds)
        {
            var path = GetTemplatePath(seed.Id);
            if (!File.Exists(path))
            {
                await SaveAsync(seed, ct);
                restored++;
            }

            seededIds.Add(seed.Id);
        }

        await SaveSeededIdsAsync(seededIds, ct);
        return restored;
    }

    public static IReadOnlyList<TierTemplate> CreateSeedTemplates()
    {
        var now = DateTimeOffset.UtcNow;
        return
        [
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000001"),
                Name = "Classic S–F",
                Description = "Balanced six-tier ranking layout with muted colors.",
                Layout = TierListLayout.Classic,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Tiers =
                [
                    new TierDefinition { Name = "S", Color = "#E06C75" },
                    new TierDefinition { Name = "A", Color = "#E59A6B" },
                    new TierDefinition { Name = "B", Color = "#E5C07B" },
                    new TierDefinition { Name = "C", Color = "#98C379" },
                    new TierDefinition { Name = "D", Color = "#61AFEF" },
                    new TierDefinition { Name = "F", Color = "#8A8F98" }
                ]
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000002"),
                Name = "Compact S–D",
                Description = "Streamlined five-tier layout without an F row.",
                Layout = TierListLayout.Classic,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Tiers =
                [
                    new TierDefinition { Name = "S", Color = "#E06C75" },
                    new TierDefinition { Name = "A", Color = "#E59A6B" },
                    new TierDefinition { Name = "B", Color = "#E5C07B" },
                    new TierDefinition { Name = "C", Color = "#98C379" },
                    new TierDefinition { Name = "D", Color = "#61AFEF" }
                ]
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000003"),
                Name = "Priority Matrix",
                Description = "Decision-focused ranking for tasks, features, or backlog items.",
                Layout = TierListLayout.Classic,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Tiers =
                [
                    new TierDefinition { Name = "Must", Color = "#D96B70" },
                    new TierDefinition { Name = "Should", Color = "#DF9B5F" },
                    new TierDefinition { Name = "Could", Color = "#6FA8DC" },
                    new TierDefinition { Name = "Skip", Color = "#8E939C" }
                ]
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000004"),
                Name = "5-Star Scale",
                Description = "Simple numeric rating from 5 down to 1.",
                Layout = TierListLayout.Classic,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Tiers =
                [
                    new TierDefinition { Name = "5 ★", Color = "#E5C07B" },
                    new TierDefinition { Name = "4 ★", Color = "#A3BE8C" },
                    new TierDefinition { Name = "3 ★", Color = "#81A1C1" },
                    new TierDefinition { Name = "2 ★", Color = "#B48EAD" },
                    new TierDefinition { Name = "1 ★", Color = "#8A8F98" }
                ]
            },
            // --- New Layout Seed Templates ---
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000005"),
                Name = "Pyramid Ranking",
                Description = "Centered pyramid narrowing from broad base to exclusive apex.",
                Layout = TierListLayout.Pyramid,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Tiers =
                [
                    new TierDefinition { Name = "Apex", Color = "#E06C75" },
                    new TierDefinition { Name = "Upper", Color = "#E59A6B" },
                    new TierDefinition { Name = "Mid", Color = "#E5C07B" },
                    new TierDefinition { Name = "Base", Color = "#61AFEF" }
                ]
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000006"),
                Name = "Category Grid",
                Description = "Multi-column card layout for compact side-by-side grouping.",
                Layout = TierListLayout.Grid,
                LayoutOptions = new LayoutOptions { GridColumns = 3 },
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Tiers =
                [
                    new TierDefinition { Name = "S", Color = "#E06C75" },
                    new TierDefinition { Name = "A", Color = "#E59A6B" },
                    new TierDefinition { Name = "B", Color = "#E5C07B" },
                    new TierDefinition { Name = "C", Color = "#98C379" },
                    new TierDefinition { Name = "D", Color = "#61AFEF" },
                    new TierDefinition { Name = "F", Color = "#8A8F98" }
                ]
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000007"),
                Name = "Top 5 Ranked List",
                Description = "One item per rank with swap and bump placement.",
                Layout = TierListLayout.RankedList,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Tiers =
                [
                    new TierDefinition { Name = "#1", Color = "#E5C07B" },
                    new TierDefinition { Name = "#2", Color = "#B8C0CC" },
                    new TierDefinition { Name = "#3", Color = "#D89A6A" },
                    new TierDefinition { Name = "#4", Color = "#61AFEF" },
                    new TierDefinition { Name = "#5", Color = "#8A8F98" }
                ]
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000008"),
                Name = "Alignment Chart (3×3)",
                Description = "Classic Lawful–Chaotic × Good–Evil matrix.",
                Layout = TierListLayout.AlignmentChart,
                LayoutOptions = new LayoutOptions
                {
                    AlignmentColumns = ["Lawful", "Neutral", "Chaotic"],
                    AlignmentRows = ["Good", "Neutral", "Evil"]
                },
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Tiers =
                [
                    new TierDefinition { Name = "Lawful Good", Color = "#98C379" },
                    new TierDefinition { Name = "Neutral Good", Color = "#81A1C1" },
                    new TierDefinition { Name = "Chaotic Good", Color = "#B48EAD" },
                    new TierDefinition { Name = "Lawful Neutral", Color = "#E5C07B" },
                    new TierDefinition { Name = "True Neutral", Color = "#8A8F98" },
                    new TierDefinition { Name = "Chaotic Neutral", Color = "#E59A6B" },
                    new TierDefinition { Name = "Lawful Evil", Color = "#61AFEF" },
                    new TierDefinition { Name = "Neutral Evil", Color = "#D97A7E" },
                    new TierDefinition { Name = "Chaotic Evil", Color = "#E06C75" }
                ]
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000009"),
                Name = "8-Team Bracket",
                Description = "Single-elimination tournament from Quarterfinals to Champion.",
                Layout = TierListLayout.Bracket,
                LayoutOptions = new LayoutOptions { BracketSize = 8 },
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000010"),
                Name = "Rating Spectrum",
                Description = "Continuous horizontal scale between two opposing poles.",
                Layout = TierListLayout.Spectrum,
                LayoutOptions = new LayoutOptions
                {
                    SpectrumLeftLabel = "Overrated",
                    SpectrumRightLabel = "Underrated"
                },
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            },
            new TierTemplate
            {
                Id = new Guid("10000000-0000-0000-0000-000000000011"),
                Name = "2×2 Quadrant Chart",
                Description = "Continuous X/Y plane for Impact vs. Effort decisions.",
                Layout = TierListLayout.QuadrantChart,
                LayoutOptions = new LayoutOptions
                {
                    QuadrantTopLabel = "High Impact",
                    QuadrantBottomLabel = "Low Impact",
                    QuadrantLeftLabel = "Low Effort",
                    QuadrantRightLabel = "High Effort",
                    QuadrantCornerLabels = ["Quick Wins", "Major Projects", "Fill-Ins", "Thankless Tasks"]
                },
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            }
        ];
    }

    private async Task<HashSet<Guid>?> LoadSeededIdsAsync(CancellationToken ct)
    {
        if (!File.Exists(_seededIdsPath))
        {
            return null;
        }

        try
        {
            var json = await File.ReadAllTextAsync(_seededIdsPath, ct);
            var ids = JsonSerializer.Deserialize<List<Guid>>(json, JsonDefaults.Options);
            return ids is null ? null : new HashSet<Guid>(ids);
        }
        catch
        {
            return null;
        }
    }

    private async Task SaveSeededIdsAsync(HashSet<Guid> ids, CancellationToken ct)
    {
        var tempPath = _seededIdsPath + ".tmp";
        var json = JsonSerializer.Serialize(ids.OrderBy(id => id).ToList(), JsonDefaults.Options);
        await File.WriteAllTextAsync(tempPath, json, ct);
        File.Move(tempPath, _seededIdsPath, overwrite: true);
    }

    private string GetTemplatePath(Guid id) => Path.Combine(_templatesDirectory, $"{id:D}.json");
}
