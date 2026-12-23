using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class LayoutFeaturesTests : IDisposable
{
    private readonly string _tempDir;

    public LayoutFeaturesTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ez-tierlist-layouts-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SeedTemplates_DoNotResurrectDeleted_AndRestoreRestoresMissing()
    {
        var repo = new TemplateRepository(_tempDir);
        await repo.EnsureSeedTemplatesAsync();
        var initial = await repo.ListAsync();
        Assert.Equal(11, initial.Count);

        var bracket = initial.First(t => t.Layout == TierListLayout.Bracket);
        await repo.DeleteAsync(bracket.Id);

        // Re-running startup seeding must NOT resurrect deleted built-in template.
        await repo.EnsureSeedTemplatesAsync();
        Assert.Equal(10, (await repo.ListAsync()).Count);

        // Explicit restore brings back the deleted template.
        var restored = await repo.RestoreSeedTemplatesAsync();
        Assert.Equal(1, restored);
        Assert.Equal(11, (await repo.ListAsync()).Count);
    }

    [Fact]
    public void RankedList_SwapsBetweenSlots_AndBumpsFromUnranked()
    {
        var doc = new TierListDocument
        {
            Title = "Top 3",
            Layout = TierListLayout.RankedList,
            Tiers =
            [
                new TierRow { Name = "#1", ColorHex = "#E5C07B" },
                new TierRow { Name = "#2", ColorHex = "#B8C0CC" },
                new TierRow { Name = "#3", ColorHex = "#D89A6A" }
            ]
        };

        var a = new TierItem { Label = "A" };
        var b = new TierItem { Label = "B" };
        var c = new TierItem { Label = "C" };

        doc.AddItem(a, doc.Tiers[0].Id);
        doc.AddItem(b, doc.Tiers[1].Id);
        doc.AddItem(c); // unranked

        // Swap #1 and #2
        Assert.True(doc.MoveItem(a.Id, doc.Tiers[1].Id));
        Assert.Equal([b.Id], doc.Tiers[0].ItemIds);
        Assert.Equal([a.Id], doc.Tiers[1].ItemIds);
        Assert.Contains(c.Id, doc.UnrankedItemIds);

        // Bump #1 from Unranked Pool
        Assert.True(doc.MoveItem(c.Id, doc.Tiers[0].Id));
        Assert.Equal([c.Id], doc.Tiers[0].ItemIds);
        Assert.Contains(b.Id, doc.UnrankedItemIds);
        Assert.DoesNotContain(c.Id, doc.UnrankedItemIds);
    }

    [Fact]
    public void Bracket_AdvancesToChampion_ClearsStaleDownstream_AndResizes()
    {
        var doc = new TierListDocument
        {
            Title = "Cup",
            Layout = TierListLayout.Bracket,
            LayoutOptions = new LayoutOptions { BracketSize = 4 }
        };

        var t1 = new TierItem { Label = "One" };
        var t2 = new TierItem { Label = "Two" };
        var t3 = new TierItem { Label = "Three" };
        var t4 = new TierItem { Label = "Four" };
        doc.AddItem(t1);
        doc.AddItem(t2);
        doc.AddItem(t3);
        doc.AddItem(t4);

        Assert.True(doc.SetBracketSlot("r0_s0", t1.Id));
        Assert.True(doc.SetBracketSlot("r0_s1", t2.Id));
        Assert.True(doc.SetBracketSlot("r0_s2", t3.Id));
        Assert.True(doc.SetBracketSlot("r0_s3", t4.Id));
        Assert.Empty(doc.UnrankedItemIds);

        // Duplicate placement in round 0 swaps slots cleanly.
        Assert.True(doc.SetBracketSlot("r0_s1", t1.Id));
        Assert.Equal(t1.Id, doc.BracketSlots["r0_s1"]);
        Assert.Equal(t2.Id, doc.BracketSlots["r0_s0"]);

        // Advance t1 all the way to Champion (round 2, slot 0).
        Assert.True(doc.AdvanceBracketSlot("r0_s1"));
        Assert.Equal(t1.Id, doc.BracketSlots["r1_s0"]);
        Assert.True(doc.AdvanceBracketSlot("r1_s0"));
        Assert.Equal(t1.Id, doc.BracketSlots["r2_s0"]);

        // Replacing t1 with t2 as winner of r1_s0 clears stale t1 from Champion slot.
        Assert.True(doc.AdvanceBracketSlot("r0_s0"));
        Assert.Equal(t2.Id, doc.BracketSlots["r1_s0"]);
        Assert.False(doc.BracketSlots.ContainsKey("r2_s0"));

        // Expanding to 8 retains existing valid placements.
        doc.SetBracketSize(8);
        Assert.Equal(8, doc.LayoutOptions.BracketSize);
        Assert.Equal(3, doc.GetBracketRoundCount());
        Assert.Equal(t2.Id, doc.BracketSlots["r0_s0"]);
    }

    [Fact]
    public void AlignmentChart_ResizesWithoutLosingItems()
    {
        var doc = new TierListDocument
        {
            Title = "Alignment",
            Layout = TierListLayout.AlignmentChart,
            LayoutOptions = new LayoutOptions
            {
                AlignmentColumns = ["Lawful", "Neutral", "Chaotic"],
                AlignmentRows = ["Good", "Neutral", "Evil"]
            }
        };
        doc.EnsureAlignmentDimensions();
        Assert.Equal(9, doc.Tiers.Count);

        var hero = new TierItem { Label = "Hero" };
        var villain = new TierItem { Label = "Villain" };
        doc.AddItem(hero, doc.Tiers[0].Id);
        doc.AddItem(villain, doc.Tiers[8].Id);

        // Shrink to 2x2; item from cell 8 returns to Unranked Pool, cell 0 item stays.
        doc.LayoutOptions.AlignmentColumns = ["Left", "Right"];
        doc.LayoutOptions.AlignmentRows = ["Top", "Bottom"];
        doc.EnsureAlignmentDimensions();

        Assert.Equal(4, doc.Tiers.Count);
        Assert.Contains(hero.Id, doc.Tiers[0].ItemIds);
        Assert.Contains(villain.Id, doc.UnrankedItemIds);
    }

    [Fact]
    public void SpectrumAndQuadrant_ClampPositions_AndSwitchLayoutsNonDestructively()
    {
        var doc = new TierListDocument
        {
            Title = "Switch Test",
            Layout = TierListLayout.Classic,
            Tiers = TierListDocument.CreateDefaultTiersForLayout(TierListLayout.Classic)
        };

        var i1 = new TierItem { Label = "Alpha" };
        var i2 = new TierItem { Label = "Beta" };
        var i3 = new TierItem { Label = "Gamma" };
        doc.AddItem(i1, doc.Tiers[0].Id);
        doc.AddItem(i2, doc.Tiers[0].Id);
        doc.AddItem(i3, doc.Tiers[2].Id);

        // Classic -> QuadrantChart auto-seeds positions.
        doc.SwitchLayout(TierListLayout.QuadrantChart);
        Assert.Equal(TierListLayout.QuadrantChart, doc.Layout);
        Assert.Equal(3, doc.ItemPositions.Count);
        Assert.Empty(doc.UnrankedItemIds);

        // Position clamping
        Assert.True(doc.SetItemPosition(i1.Id, 1.5, -0.4));
        Assert.Equal(1.0, doc.ItemPositions[i1.Id].X);
        Assert.Equal(0.0, doc.ItemPositions[i1.Id].Y);

        // Unplace returns item to Unranked Pool
        Assert.True(doc.UnplaceItem(i3.Id));
        Assert.Contains(i3.Id, doc.UnrankedItemIds);
        Assert.False(doc.ItemPositions.ContainsKey(i3.Id));

        // Quadrant -> RankedList preserves all items and enforces 1-per-tier.
        doc.SwitchLayout(TierListLayout.RankedList);
        Assert.Equal(TierListLayout.RankedList, doc.Layout);
        Assert.All(doc.Tiers, t => Assert.True(t.ItemIds.Count <= 1));
        Assert.Equal(3, doc.Items.Count);
        Assert.Equal(i1.Id, doc.Tiers[0].ItemIds[0]);
    }

    [Fact]
    public async Task BundleArchive_RoundTripsNewLayoutsAndOptions()
    {
        var sourceStore = new AssetStore(Path.Combine(_tempDir, "src"));
        var targetStore = new AssetStore(Path.Combine(_tempDir, "dst"));
        var sourceBundle = new BundleArchiveService(sourceStore);
        var targetBundle = new BundleArchiveService(targetStore);

        var doc = new TierListDocument
        {
            Title = "Impact vs Effort",
            Layout = TierListLayout.QuadrantChart,
            LayoutOptions = new LayoutOptions
            {
                QuadrantTopLabel = "Urgent",
                QuadrantBottomLabel = "Later",
                QuadrantLeftLabel = "Easy",
                QuadrantRightLabel = "Hard",
                QuadrantCornerLabels = ["Do Now", "Plan", "Delegate", "Drop"]
            }
        };
        var item = new TierItem { Label = "Ship Feature" };
        doc.AddItem(item);
        doc.SetItemPosition(item.Id, 0.22, 0.78);

        var zipPath = Path.Combine(_tempDir, "quadrant.zip");
        await sourceBundle.ExportTierListAsync(doc, zipPath);
        var imported = await targetBundle.ImportBundleAsync(zipPath);

        Assert.Equal(BundleKind.TierList, imported.Kind);
        Assert.NotNull(imported.TierList);
        Assert.Equal(TierListLayout.QuadrantChart, imported.TierList!.Layout);
        Assert.Equal("Urgent", imported.TierList.LayoutOptions.QuadrantTopLabel);
        Assert.Equal(["Do Now", "Plan", "Delegate", "Drop"], imported.TierList.LayoutOptions.QuadrantCornerLabels);
        var importedItemId = imported.TierList.Items.Keys.Single();
        Assert.Equal(0.22, imported.TierList.ItemPositions[importedItemId].X, 5);
        Assert.Equal(0.78, imported.TierList.ItemPositions[importedItemId].Y, 5);

        // Also round-trip a Bracket list.
        var bracketDoc = new TierListDocument
        {
            Title = "Showdown",
            Layout = TierListLayout.Bracket,
            LayoutOptions = new LayoutOptions { BracketSize = 4 }
        };
        var entrant = new TierItem { Label = "Contender A" };
        bracketDoc.AddItem(entrant);
        bracketDoc.SetBracketSlot("r0_s0", entrant.Id);
        bracketDoc.AdvanceBracketSlot("r0_s0");

        var bracketZip = Path.Combine(_tempDir, "bracket.zip");
        await sourceBundle.ExportTierListAsync(bracketDoc, bracketZip);
        var importedBracket = await targetBundle.ImportBundleAsync(bracketZip);

        Assert.Equal(TierListLayout.Bracket, importedBracket.TierList!.Layout);
        Assert.Equal(4, importedBracket.TierList.LayoutOptions.BracketSize);
        Assert.Equal(2, importedBracket.TierList.BracketSlots.Count);
        Assert.True(importedBracket.TierList.BracketSlots.ContainsKey("r1_s0"));
    }
}
