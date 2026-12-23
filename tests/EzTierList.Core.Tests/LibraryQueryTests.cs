using EzTierList.Core.Models;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class LibraryQueryTests
{
    [Fact]
    public void FilterAndSortLists_FiltersByTitleDescriptionLayoutAndTierName()
    {
        var t0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var lists = new List<TierListSummary>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Title = "Alpha Games",
                Description = "Best indie titles",
                Layout = TierListLayout.Classic,
                ItemCount = 12,
                UpdatedAtUtc = t0.AddDays(1),
                TiersPreview = [new TierDefinition { Name = "Masterpiece" }]
            },
            new()
            {
                Id = Guid.NewGuid(),
                Title = "Zebra Bracket",
                Description = "Tournament showdown",
                Layout = TierListLayout.Bracket,
                ItemCount = 8,
                UpdatedAtUtc = t0.AddDays(3)
            },
            new()
            {
                Id = Guid.NewGuid(),
                Title = "Middle Matrix",
                Description = "Work prioritization",
                Layout = TierListLayout.QuadrantChart,
                ItemCount = 20,
                UpdatedAtUtc = t0.AddDays(2)
            }
        };

        Assert.Single(LibraryQuery.FilterAndSortLists(lists, "alpha", ListSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortLists(lists, "indie", ListSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortLists(lists, "quadrant", ListSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortLists(lists, "masterpiece", ListSortOrder.RecentlyUpdated));
        Assert.Empty(LibraryQuery.FilterAndSortLists(lists, "does-not-exist", ListSortOrder.RecentlyUpdated));

        Assert.Equal("Zebra Bracket", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.RecentlyUpdated)[0].Title);
        Assert.Equal("Alpha Games", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.NameAscending)[0].Title);
        Assert.Equal("Zebra Bracket", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.NameDescending)[0].Title);
        Assert.Equal("Middle Matrix", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.MostItems)[0].Title);
        Assert.Equal("Zebra Bracket", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.Layout)[0].Title);
    }

    [Fact]
    public void FilterAndSortTemplates_FiltersAndSortsAcrossAllModes()
    {
        var t0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var templates = new List<TierTemplate>
        {
            new()
            {
                Name = "Classic Set",
                Description = "Standard rows",
                Layout = TierListLayout.Classic,
                UpdatedAtUtc = t0.AddDays(1),
                Tiers = [new TierDefinition { Name = "S" }],
                StarterItems = [new TierItem { Label = "One" }, new TierItem { Label = "Two" }]
            },
            new()
            {
                Name = "Anime Bracket",
                Description = "Head to head",
                Layout = TierListLayout.Bracket,
                UpdatedAtUtc = t0.AddDays(3)
            },
            new()
            {
                Name = "Spectrum Scale",
                Description = "Hot takes",
                Layout = TierListLayout.Spectrum,
                UpdatedAtUtc = t0.AddDays(2),
                StarterItems = [new TierItem { Label = "Solo" }]
            }
        };

        Assert.Single(LibraryQuery.FilterAndSortTemplates(templates, "hot takes", TemplateSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortTemplates(templates, "bracket", TemplateSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortTemplates(templates, "s", TemplateSortOrder.RecentlyUpdated)
            .Where(t => t.Name == "Classic Set"));

        Assert.Equal("Anime Bracket", LibraryQuery.FilterAndSortTemplates(templates, null, TemplateSortOrder.RecentlyUpdated)[0].Name);
        Assert.Equal("Anime Bracket", LibraryQuery.FilterAndSortTemplates(templates, null, TemplateSortOrder.NameAscending)[0].Name);
        Assert.Equal("Spectrum Scale", LibraryQuery.FilterAndSortTemplates(templates, null, TemplateSortOrder.NameDescending)[0].Name);
        Assert.Equal("Anime Bracket", LibraryQuery.FilterAndSortTemplates(templates, null, TemplateSortOrder.Layout)[0].Name);
        Assert.Equal("Classic Set", LibraryQuery.FilterAndSortTemplates(templates, null, TemplateSortOrder.MostStarterItems)[0].Name);
    }
}
