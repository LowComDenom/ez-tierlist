using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class TemplateAndListTests : IDisposable
{
    private readonly string _dataDir;

    public TemplateAndListTests()
    {
        _dataDir = Path.Combine(Path.GetTempPath(), $"ez-tierlist-tpl-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dataDir))
        {
            Directory.Delete(_dataDir, recursive: true);
        }
    }

    [Fact]
    public async Task EnsureSeedTemplatesAsync_SeedsBuiltInTemplatesOnce()
    {
        var repo = new TemplateRepository(_dataDir);
        await repo.EnsureSeedTemplatesAsync();
        var templates = await repo.ListAsync();

        Assert.Equal(11, templates.Count);
        Assert.Contains(templates, t => t.Name == "Classic S–F");
        Assert.Contains(templates, t => t.Name == "Priority Matrix");
        Assert.Contains(templates, t => t.Layout == TierListLayout.Pyramid);
        Assert.Contains(templates, t => t.Layout == TierListLayout.Grid);
        Assert.Contains(templates, t => t.Layout == TierListLayout.RankedList);
        Assert.Contains(templates, t => t.Layout == TierListLayout.AlignmentChart);
        Assert.Contains(templates, t => t.Layout == TierListLayout.Bracket);
        Assert.Contains(templates, t => t.Layout == TierListLayout.Spectrum);
        Assert.Contains(templates, t => t.Layout == TierListLayout.QuadrantChart);

        await repo.EnsureSeedTemplatesAsync();
        Assert.Equal(11, (await repo.ListAsync()).Count);
    }

    [Fact]
    public void CreateTierListAndFromTierList_HandleStructureAndStarterItems()
    {
        var template = new TierTemplate
        {
            Name = "Games Kit",
            Description = "Top games",
            IconAssetId = "tpl-icon-hash",
            Tiers =
            [
                new TierDefinition { Name = "S", Color = "#E06C75" },
                new TierDefinition { Name = "A", Color = "#E59A6B" }
            ],
            StarterItems =
            [
                new TierItem { Label = "Hollow Knight", AssetId = "abc" },
                new TierItem { Label = "Celeste", AssetId = "def" }
            ]
        };

        Assert.Contains("tpl-icon-hash", template.GetReferencedAssetIds());

        var list = template.CreateTierList("My 2026 Games");

        Assert.Equal("My 2026 Games", list.Title);
        Assert.Equal(template.Id, list.TemplateId);
        Assert.Equal("tpl-icon-hash", list.IconAssetId);
        Assert.Equal("tpl-icon-hash", list.ToSummary().IconAssetId);
        Assert.Equal("tpl-icon-hash", list.DeepClone().IconAssetId);
        Assert.Contains("tpl-icon-hash", list.GetReferencedAssetIds());
        Assert.Equal(2, list.Tiers.Count);
        Assert.Equal(2, list.Items.Count);
        Assert.Equal(2, list.UnrankedItemIds.Count);
        Assert.DoesNotContain(list.Items.Keys, id => template.StarterItems.Any(s => s.Id == id));

        // Rank first item into tier S
        var firstId = list.UnrankedItemIds[0];
        Assert.True(list.MoveItem(firstId, list.Tiers[0].Id, 0));
        Assert.Single(list.Tiers[0].ItemIds);
        Assert.Single(list.UnrankedItemIds);

        // Save back as structure-only template
        var structureOnly = TierTemplate.FromTierList(list, "Structure Only", "No items", includeItems: false);
        Assert.Equal(2, structureOnly.Tiers.Count);
        Assert.Empty(structureOnly.StarterItems);
        Assert.Equal("tpl-icon-hash", structureOnly.IconAssetId);

        // Save back with items included
        var withItems = TierTemplate.FromTierList(list, "With Items", "Includes kit", includeItems: true);
        Assert.Equal(2, withItems.Tiers.Count);
        Assert.Equal(2, withItems.StarterItems.Count);
        Assert.Equal("tpl-icon-hash", withItems.IconAssetId);
        Assert.Contains(withItems.StarterItems, i => i.Label == "Hollow Knight");
        Assert.Contains(withItems.StarterItems, i => i.Label == "Celeste");
    }

    [Fact]
    public void TierListDocument_MovesReordersDeletesAndResetsProperly()
    {
        var doc = new TierListDocument
        {
            Title = "Ops Test",
            Tiers =
            [
                new TierRow { Name = "S", ColorHex = "#E06C75" },
                new TierRow { Name = "A", ColorHex = "#E59A6B" }
            ]
        };

        var i1 = new TierItem { Label = "One" };
        var i2 = new TierItem { Label = "Two" };
        var i3 = new TierItem { Label = "Three" };
        doc.AddItem(i1, doc.Tiers[0].Id);
        doc.AddItem(i2, doc.Tiers[0].Id);
        doc.AddItem(i3, doc.Tiers[1].Id);

        // Reorder within tier S (move i1 after i2)
        Assert.True(doc.MoveItem(i1.Id, doc.Tiers[0].Id, 2));
        Assert.Equal([i2.Id, i1.Id], doc.Tiers[0].ItemIds);

        // Move tier A up above S
        var tierAId = doc.Tiers[1].Id;
        Assert.True(doc.MoveTier(tierAId, -1));
        Assert.Equal("A", doc.Tiers[0].Name);

        // Delete tier A returns its items to unranked
        Assert.True(doc.DeleteTier(tierAId));
        Assert.Contains(i3.Id, doc.UnrankedItemIds);

        // Reset all returns remaining ranked items to unranked
        doc.ResetAllItemsToUnranked();
        Assert.All(doc.Tiers, t => Assert.Empty(t.ItemIds));
        Assert.Equal(3, doc.UnrankedItemIds.Count);
    }
}
