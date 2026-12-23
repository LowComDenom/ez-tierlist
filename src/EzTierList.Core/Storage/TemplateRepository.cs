using System.Text.Json;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

public sealed class TemplateRepository
{
    private readonly string _templatesDirectory;

    public string TemplatesDirectory => _templatesDirectory;

    public TemplateRepository(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));
        }

        _templatesDirectory = Path.Combine(dataDirectory, "templates");
    }

    public async Task<IReadOnlyList<TierTemplate>> ListAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(_templatesDirectory);
        var results = new List<TierTemplate>();

        foreach (var path in Directory.EnumerateFiles(_templatesDirectory, "*.json"))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var json = await File.ReadAllTextAsync(path, ct);
                var template = JsonSerializer.Deserialize<TierTemplate>(json, JsonDefaults.Options);
                if (template is not null)
                {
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
        return JsonSerializer.Deserialize<TierTemplate>(json, JsonDefaults.Options);
    }

    public async Task SaveAsync(TierTemplate template, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        Directory.CreateDirectory(_templatesDirectory);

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
        if (Directory.EnumerateFiles(_templatesDirectory, "*.json").Any())
        {
            return;
        }

        foreach (var seed in CreateSeedTemplates())
        {
            await SaveAsync(seed, ct);
        }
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
            }
        ];
    }

    private string GetTemplatePath(Guid id) => Path.Combine(_templatesDirectory, $"{id:D}.json");
}
