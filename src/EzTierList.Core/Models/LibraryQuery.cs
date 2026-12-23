namespace EzTierList.Core.Models;

public enum ListSortOrder
{
    RecentlyUpdated = 0,
    NameAscending = 1,
    NameDescending = 2,
    MostItems = 3,
    Layout = 4
}

public enum TemplateSortOrder
{
    RecentlyUpdated = 0,
    NameAscending = 1,
    NameDescending = 2,
    Layout = 3,
    MostStarterItems = 4
}

public static class LibraryQuery
{
    public static IReadOnlyList<TierListSummary> FilterAndSortLists(
        IEnumerable<TierListSummary> source,
        string? query,
        ListSortOrder sort)
    {
        ArgumentNullException.ThrowIfNull(source);

        var needle = query?.Trim();
        var filtered = string.IsNullOrEmpty(needle)
            ? source
            : source.Where(s => MatchesList(s, needle));

        return sort switch
        {
            ListSortOrder.NameAscending => filtered
                .OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(s => s.UpdatedAtUtc)
                .ToList(),
            ListSortOrder.NameDescending => filtered
                .OrderByDescending(s => s.Title, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(s => s.UpdatedAtUtc)
                .ToList(),
            ListSortOrder.MostItems => filtered
                .OrderByDescending(s => s.ItemCount)
                .ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(s => s.UpdatedAtUtc)
                .ToList(),
            ListSortOrder.Layout => filtered
                .OrderBy(s => LayoutMetadata.GetDisplayName(s.Layout), StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(s => s.UpdatedAtUtc)
                .ToList(),
            _ => filtered
                .OrderByDescending(s => s.UpdatedAtUtc)
                .ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
    }

    public static IReadOnlyList<TierTemplate> FilterAndSortTemplates(
        IEnumerable<TierTemplate> source,
        string? query,
        TemplateSortOrder sort)
    {
        ArgumentNullException.ThrowIfNull(source);

        var needle = query?.Trim();
        var filtered = string.IsNullOrEmpty(needle)
            ? source
            : source.Where(t => MatchesTemplate(t, needle));

        return sort switch
        {
            TemplateSortOrder.NameAscending => filtered
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(t => t.UpdatedAtUtc)
                .ToList(),
            TemplateSortOrder.NameDescending => filtered
                .OrderByDescending(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(t => t.UpdatedAtUtc)
                .ToList(),
            TemplateSortOrder.Layout => filtered
                .OrderBy(t => LayoutMetadata.GetDisplayName(t.Layout), StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(t => t.UpdatedAtUtc)
                .ToList(),
            TemplateSortOrder.MostStarterItems => filtered
                .OrderByDescending(t => t.StarterItems.Count)
                .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(t => t.UpdatedAtUtc)
                .ToList(),
            _ => filtered
                .OrderByDescending(t => t.UpdatedAtUtc)
                .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
    }

    private static bool MatchesList(TierListSummary summary, string needle) =>
        ContainsIgnoreCase(summary.Title, needle) ||
        ContainsIgnoreCase(summary.Description, needle) ||
        ContainsIgnoreCase(LayoutMetadata.GetDisplayName(summary.Layout), needle) ||
        ContainsIgnoreCase(LayoutMetadata.GetShortBadge(summary.Layout), needle) ||
        summary.TiersPreview.Any(t => ContainsIgnoreCase(t.Name, needle));

    private static bool MatchesTemplate(TierTemplate template, string needle) =>
        ContainsIgnoreCase(template.Name, needle) ||
        ContainsIgnoreCase(template.Description, needle) ||
        ContainsIgnoreCase(LayoutMetadata.GetDisplayName(template.Layout), needle) ||
        ContainsIgnoreCase(LayoutMetadata.GetShortBadge(template.Layout), needle) ||
        template.Tiers.Any(t => ContainsIgnoreCase(t.Name, needle));

    private static bool ContainsIgnoreCase(string? value, string needle) =>
        !string.IsNullOrEmpty(value) &&
        value.Contains(needle, StringComparison.OrdinalIgnoreCase);
}
