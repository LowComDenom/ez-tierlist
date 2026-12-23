using System.Text.Json;
using EzTierList.Core.Models;

namespace EzTierList.Core.Storage;

public sealed class TierListRepository
{
    private readonly string _listsDirectory;

    public string ListsDirectory => _listsDirectory;

    public TierListRepository(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));
        }

        _listsDirectory = Path.Combine(dataDirectory, "lists");
    }

    public async Task<IReadOnlyList<TierListSummary>> ListSummariesAsync(CancellationToken ct = default)
    {
        var docs = await GetAllAsync(ct);
        return docs
            .Select(d => d.ToSummary())
            .OrderByDescending(s => s.UpdatedAtUtc)
            .ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<TierListDocument>> GetAllAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(_listsDirectory);
        var results = new List<TierListDocument>();

        foreach (var path in Directory.EnumerateFiles(_listsDirectory, "*.json"))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var json = await File.ReadAllTextAsync(path, ct);
                var doc = JsonSerializer.Deserialize<TierListDocument>(json, JsonDefaults.Options);
                if (doc is not null)
                {
                    doc.NormalizeIntegrity();
                    results.Add(doc);
                }
            }
            catch
            {
                // Skip unreadable list files rather than failing the whole library.
            }
        }

        return results.OrderByDescending(d => d.UpdatedAtUtc).ToList();
    }

    public async Task<TierListDocument?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var path = GetListPath(id);
        if (!File.Exists(path))
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(path, ct);
        var doc = JsonSerializer.Deserialize<TierListDocument>(json, JsonDefaults.Options);
        doc?.NormalizeIntegrity();
        return doc;
    }

    public async Task SaveAsync(TierListDocument doc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(doc);
        Directory.CreateDirectory(_listsDirectory);

        doc.NormalizeIntegrity();
        doc.Touch();

        var path = GetListPath(doc.Id);
        var tempPath = path + ".tmp";
        var json = JsonSerializer.Serialize(doc, JsonDefaults.Options);
        await File.WriteAllTextAsync(tempPath, json, ct);
        File.Move(tempPath, path, overwrite: true);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var path = GetListPath(id);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string GetListPath(Guid id) => Path.Combine(_listsDirectory, $"{id:D}.json");
}
