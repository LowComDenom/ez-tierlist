using System.IO.Compression;
using System.Text;
using EzTierList.Core.Config;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string _tmp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ez-tl-{Guid.NewGuid():N}")).FullName;
    public void Dispose() { if (Directory.Exists(_tmp)) Directory.Delete(_tmp, true); }

    private string Sub(string name) => Directory.CreateDirectory(Path.Combine(_tmp, name)).FullName;

    [Fact]
    public void Config_CreatesRoundTripsFallbacksAndResolvesDataDir()
    {
        var path = Path.Combine(_tmp, "config.toml");
        var svc = new TomlConfigService(path);
        var initial = svc.Load();
        Assert.False(initial.IsFallback);
        Assert.Equal(("system", "medium", 6), (initial.Config.Appearance.Theme, initial.Config.Appearance.TileSize, initial.Config.DefaultTiers.Count));
        var raw = File.ReadAllText(path);
        foreach (var tok in new[] { "[general]", "[appearance]", "[editor]", "[window]", "[web]", "data_dir", "[[default_tiers]]" }) Assert.Contains(tok, raw);
        Assert.Equal(Path.Combine(_tmp, "data"), svc.ResolveDataDirectory(initial.Config));

        var cfg = AppConfig.CreateDefault();
        cfg.General = new() { DataDir = Path.Combine(_tmp, "custom"), ConfirmDelete = false, OpenLastListOnStartup = false, CheckForUpdatesOnStartup = true, LastOpenedListId = "12345678-1234-1234-1234-1234567890ab", DefaultListSort = "most_items", DefaultTemplateSort = "layout" };
        cfg.Appearance = new() { Theme = "dark", TileSize = "large", ShowItemLabels = false, TierLabelWidth = 128 };
        cfg.Editor = new() { DefaultLayout = "bracket", DefaultAspectRatio = "poster", ShowTierLabelsByDefault = false, ShowTitleByDefault = true, DefaultZoomPercent = 125, UndoHistoryDepth = 80, AutosaveDelayMs = 500 };
        cfg.Window = new() { Width = 1440, Height = 900, SidebarExpanded = false, PoolDock = "float", PoolWidth = 420, PoolHeight = 210, PoolX = 50, PoolY = 60 };
        cfg.Web = new() { AdblockEnabled = false, DefaultUseMutedPalette = true, SaveTemplateOnListImport = true, IncludeCoverIcon = false, MaxParallelDownloads = 6 };
        cfg.DefaultTiers = [new() { Name = "Top", Color = "#FF0000" }, new() { Name = "Low", Color = "#0000FF" }];
        svc.Save(cfg);
        var loaded = svc.Load().Config;
        Assert.Equal((cfg.General.DataDir, false, false, true, cfg.General.LastOpenedListId, "most_items", "layout"),
            (loaded.General.DataDir, loaded.General.ConfirmDelete, loaded.General.OpenLastListOnStartup, loaded.General.CheckForUpdatesOnStartup, loaded.General.LastOpenedListId, loaded.General.DefaultListSort, loaded.General.DefaultTemplateSort));
        Assert.Equal((ListSortOrder.MostItems, TemplateSortOrder.Layout), (loaded.GetDefaultListSortEnum(), loaded.GetDefaultTemplateSortEnum()));
        Assert.Equal(("dark", "large", false, 128), (loaded.Appearance.Theme, loaded.Appearance.TileSize, loaded.Appearance.ShowItemLabels, loaded.Appearance.TierLabelWidth));
        Assert.Equal(("bracket", "poster", false, true, 125, 80, 500),
            (loaded.Editor.DefaultLayout, loaded.Editor.DefaultAspectRatio, loaded.Editor.ShowTierLabelsByDefault, loaded.Editor.ShowTitleByDefault, loaded.Editor.DefaultZoomPercent, loaded.Editor.UndoHistoryDepth, loaded.Editor.AutosaveDelayMs));
        Assert.Equal((TierListLayout.Bracket, AspectRatioPreset.Poster), (loaded.GetDefaultLayoutEnum(), loaded.GetDefaultAspectRatioEnum()));
        Assert.Equal((1440, 900, false, "float", 420, 210, 50, 60),
            (loaded.Window.Width, loaded.Window.Height, loaded.Window.SidebarExpanded, loaded.Window.PoolDock, loaded.Window.PoolWidth, loaded.Window.PoolHeight, loaded.Window.PoolX, loaded.Window.PoolY));
        Assert.Equal((false, true, true, false, 6),
            (loaded.Web.AdblockEnabled, loaded.Web.DefaultUseMutedPalette, loaded.Web.SaveTemplateOnListImport, loaded.Web.IncludeCoverIcon, loaded.Web.MaxParallelDownloads));
        Assert.Equal(("Top", "#FF0000"), (loaded.DefaultTiers[0].Name, loaded.DefaultTiers[0].Color));
        Assert.Equal(cfg.General.DataDir, svc.ResolveDataDirectory(loaded));

        // Clamping and invalid enum fallbacks
        cfg.General.DefaultListSort = "bogus"; cfg.General.DefaultTemplateSort = "bogus";
        cfg.Editor = new() { DefaultLayout = "invalid", DefaultAspectRatio = "nope", DefaultZoomPercent = 999, UndoHistoryDepth = 2, AutosaveDelayMs = 5000 };
        cfg.Window = new() { Width = 100, Height = 50, PoolDock = "middle", PoolWidth = 10, PoolHeight = 9999, PoolX = -50, PoolY = 99999 };
        cfg.Web = new() { MaxParallelDownloads = 99 };
        cfg.DefaultTiers = [];
        cfg.Normalize();
        Assert.Equal(("recently_updated", "recently_updated"), (cfg.General.DefaultListSort, cfg.General.DefaultTemplateSort));
        Assert.Equal(("classic", "auto", 200, 10, 2000), (cfg.Editor.DefaultLayout, cfg.Editor.DefaultAspectRatio, cfg.Editor.DefaultZoomPercent, cfg.Editor.UndoHistoryDepth, cfg.Editor.AutosaveDelayMs));
        Assert.Equal((400, 300, "bottom", 240, 1600, -1, 4320), (cfg.Window.Width, cfg.Window.Height, cfg.Window.PoolDock, cfg.Window.PoolWidth, cfg.Window.PoolHeight, cfg.Window.PoolX, cfg.Window.PoolY));
        Assert.Equal(16, cfg.Web.MaxParallelDownloads);
        Assert.Equal(6, cfg.DefaultTiers.Count);

        // Legacy TOML compatibility (missing [editor], [web], and new [general] keys; ignores unknown legacy [tier_maker] table)
        const string legacy = """
            [general]
            data_dir = ""
            confirm_delete = false
            open_last_list_on_startup = true

            [appearance]
            theme = "light"
            tile_size = "compact"
            show_item_labels = true
            tier_label_width = 100

            [window]
            width = 1100
            height = 700
            sidebar_expanded = true

            [tier_maker]
            adblock_enabled = false

            [[default_tiers]]
            name = "Gold"
            color = "#FFD700"
            """;
        File.WriteAllText(path, legacy);
        var leg = svc.Load();
        Assert.False(leg.IsFallback);
        Assert.Equal((false, "recently_updated", "recently_updated"), (leg.Config.General.CheckForUpdatesOnStartup, leg.Config.General.DefaultListSort, leg.Config.General.DefaultTemplateSort));
        Assert.Equal(("classic", "auto", true, false, 100, 50, 250),
            (leg.Config.Editor.DefaultLayout, leg.Config.Editor.DefaultAspectRatio, leg.Config.Editor.ShowTierLabelsByDefault, leg.Config.Editor.ShowTitleByDefault, leg.Config.Editor.DefaultZoomPercent, leg.Config.Editor.UndoHistoryDepth, leg.Config.Editor.AutosaveDelayMs));
        Assert.Equal((true, false, false, true, 10),
            (leg.Config.Web.AdblockEnabled, leg.Config.Web.DefaultUseMutedPalette, leg.Config.Web.SaveTemplateOnListImport, leg.Config.Web.IncludeCoverIcon, leg.Config.Web.MaxParallelDownloads));
        Assert.Equal(("Gold", "#FFD700"), (leg.Config.DefaultTiers[0].Name, leg.Config.DefaultTiers[0].Color));

        cfg.Window = new() { Width = 640, Height = 480, SidebarExpanded = true };
        svc.Save(cfg);
        var smallWindow = svc.Load().Config;
        Assert.Equal((640, 480), (smallWindow.Window.Width, smallWindow.Window.Height));

        cfg.Window = new() { Width = 5120, Height = 1440, SidebarExpanded = false };
        svc.Save(cfg);
        var wideWindow = svc.Load().Config;
        Assert.Equal((5120, 1440), (wideWindow.Window.Width, wideWindow.Window.Height));

        const string broken = "[general\nbroken = == syntax";
        File.WriteAllText(path, broken);
        var fb = svc.Load();
        Assert.True(fb.IsFallback);
        Assert.NotNull(fb.WarningMessage);
        Assert.Equal(broken, File.ReadAllText(path));
    }

    [Theory]
    [InlineData(".png", AssetKind.Image)]
    [InlineData(".JPG", AssetKind.Image)]
    [InlineData(".webp", AssetKind.Image)]
    [InlineData(".pdf", AssetKind.File)]
    [InlineData(".txt", AssetKind.File)]
    [InlineData("", AssetKind.File)]
    public void AssetClassifier_ClassifiesExtensions(string ext, AssetKind expected) =>
        Assert.Equal(expected, AssetClassifier.ClassifyExtension(ext));

    [Fact]
    public async Task AssetStore_DeduplicatesAndCleansOrphans()
    {
        var (store, src) = (new AssetStore(Sub("data")), Sub("src"));
        var (a, b, keep, orphan) = (Path.Combine(src, "a.png"), Path.Combine(src, "b.png"), Path.Combine(src, "keep.txt"), Path.Combine(src, "orphan.pdf"));
        var bytes = Encoding.UTF8.GetBytes("fake-png-content");
        await File.WriteAllBytesAsync(a, bytes);
        await File.WriteAllBytesAsync(b, bytes);
        await File.WriteAllTextAsync(keep, "keep me");
        await File.WriteAllTextAsync(orphan, "remove me");

        var (ra, rb, rk, ro) = (await store.ImportFileAsync(a), await store.ImportFileAsync(b), await store.ImportFileAsync(keep), await store.ImportFileAsync(orphan));
        Assert.Equal(ra.Id, rb.Id);
        Assert.Equal(AssetKind.Image, ra.Kind);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(store.GetAssetFilePath(ra.Id)!));

        var (removed, reclaimed) = await store.CleanupOrphanedAssetsAsync(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { rk.Id });
        Assert.Equal(2, removed);
        Assert.True(reclaimed > 0);
        Assert.NotNull(store.GetAssetFilePath(rk.Id));
        Assert.Null(store.GetAssetFilePath(ro.Id));
        Assert.Single(store.ListAllRecords());
    }

    [Fact]
    public async Task Templates_SeedIdempotently_Restore_AndConvertWithIcons()
    {
        var repo = new TemplateRepository(Sub("tpl"));
        await repo.EnsureSeedTemplatesAsync();
        var seeds = await repo.ListAsync();
        Assert.Equal(11, seeds.Count);
        foreach (var l in LayoutMetadata.All) Assert.Contains(seeds, t => t.Layout == l);

        await repo.DeleteAsync(seeds.First(t => t.Layout == TierListLayout.Bracket).Id);
        await repo.EnsureSeedTemplatesAsync();
        Assert.Equal(10, (await repo.ListAsync()).Count);
        Assert.Equal(1, await repo.RestoreSeedTemplatesAsync());
        Assert.Equal(11, (await repo.ListAsync()).Count);

        var tpl = new TierTemplate
        {
            Name = "Games Kit", Description = "Top", IconAssetId = "icon-1",
            Tiers = [new() { Name = "S", Color = "#E06C75" }, new() { Name = "A", Color = "#E59A6B" }],
            StarterItems = [new() { Label = "Hollow Knight", AssetId = "a" }, new() { Label = "Celeste", AssetId = "b" }]
        };
        Assert.Contains("icon-1", tpl.GetReferencedAssetIds());
        var list = tpl.CreateTierList("My Games");
        Assert.Equal(("My Games", tpl.Id, "icon-1", 2, 2), (list.Title, list.TemplateId, list.IconAssetId, list.Items.Count, list.UnrankedItemIds.Count));
        Assert.Equal("icon-1", list.ToSummary().IconAssetId);
        Assert.Equal("icon-1", list.DeepClone().IconAssetId);
        Assert.Contains("icon-1", list.GetReferencedAssetIds());
        Assert.DoesNotContain(list.Items.Keys, id => tpl.StarterItems.Any(s => s.Id == id));

        Assert.True(list.MoveItem(list.UnrankedItemIds[0], list.Tiers[0].Id, 0));
        var sOnly = TierTemplate.FromTierList(list, "Struct", null, false);
        var withItems = TierTemplate.FromTierList(list, "Full", "kit", true);
        Assert.Empty(sOnly.StarterItems);
        Assert.Equal(("icon-1", 2, "icon-1"), (sOnly.IconAssetId, withItems.StarterItems.Count, withItems.IconAssetId));
    }

    [Fact]
    public void ClassicAndRankedOperations_WorkCorrectly()
    {
        var doc = new TierListDocument { Title = "Ops", Tiers = [new() { Name = "S" }, new() { Name = "A" }] };
        var (i1, i2, i3) = (new TierItem { Label = "1" }, new TierItem { Label = "2" }, new TierItem { Label = "3" });
        doc.AddItem(i1, doc.Tiers[0].Id); doc.AddItem(i2, doc.Tiers[0].Id); doc.AddItem(i3, doc.Tiers[1].Id);
        Assert.True(doc.MoveItem(i1.Id, doc.Tiers[0].Id, 2));
        Assert.Equal([i2.Id, i1.Id], doc.Tiers[0].ItemIds);
        var tierA = doc.Tiers[1].Id;
        Assert.True(doc.MoveTier(tierA, -1));
        Assert.Equal("A", doc.Tiers[0].Name);
        Assert.True(doc.DeleteTier(tierA));
        Assert.Contains(i3.Id, doc.UnrankedItemIds);
        doc.ResetAllItemsToUnranked();
        Assert.All(doc.Tiers, t => Assert.Empty(t.ItemIds));
        Assert.Equal(3, doc.UnrankedItemIds.Count);

        var r = new TierListDocument { Layout = TierListLayout.RankedList, Tiers = TierListDocument.CreateDefaultTiersForLayout(TierListLayout.RankedList) };
        r.AddItem(i1, r.Tiers[0].Id); r.AddItem(i2, r.Tiers[1].Id); r.AddItem(i3);
        Assert.True(r.MoveItem(i1.Id, r.Tiers[1].Id));
        Assert.Equal([i2.Id], r.Tiers[0].ItemIds);
        Assert.Equal([i1.Id], r.Tiers[1].ItemIds);
        Assert.True(r.MoveItem(i3.Id, r.Tiers[0].Id));
        Assert.Equal([i3.Id], r.Tiers[0].ItemIds);
        Assert.Contains(i2.Id, r.UnrankedItemIds);
    }

    [Fact]
    public void BracketAlignmentAndSwitching_BehaveCorrectly()
    {
        var br = new TierListDocument { Layout = TierListLayout.Bracket, LayoutOptions = new() { BracketSize = 4 } };
        var ts = Enumerable.Range(1, 4).Select(i => new TierItem { Label = $"T{i}" }).ToList();
        ts.ForEach(t => br.AddItem(t));
        for (var i = 0; i < 4; i++) Assert.True(br.SetBracketSlot($"r0_s{i}", ts[i].Id));
        Assert.Empty(br.UnrankedItemIds);
        Assert.True(br.SetBracketSlot("r0_s1", ts[0].Id));
        Assert.Equal((ts[0].Id, ts[1].Id), (br.BracketSlots["r0_s1"], br.BracketSlots["r0_s0"]));
        Assert.True(br.AdvanceBracketSlot("r0_s1"));
        Assert.True(br.AdvanceBracketSlot("r1_s0"));
        Assert.Equal(ts[0].Id, br.BracketSlots["r2_s0"]);
        Assert.True(br.AdvanceBracketSlot("r0_s0"));
        Assert.False(br.BracketSlots.ContainsKey("r2_s0"));
        br.SetBracketSize(8);
        Assert.Equal((8, 3, ts[1].Id), (br.LayoutOptions.BracketSize, br.GetBracketRoundCount(), br.BracketSlots["r0_s0"]));

        var al = new TierListDocument { Layout = TierListLayout.AlignmentChart };
        al.EnsureAlignmentDimensions();
        var (hero, vil) = (new TierItem { Label = "Hero" }, new TierItem { Label = "Villain" });
        al.AddItem(hero, al.Tiers[0].Id); al.AddItem(vil, al.Tiers[8].Id);
        al.LayoutOptions.AlignmentColumns = ["L", "R"]; al.LayoutOptions.AlignmentRows = ["T", "B"];
        al.EnsureAlignmentDimensions();
        Assert.Equal(4, al.Tiers.Count);
        Assert.Contains(hero.Id, al.Tiers[0].ItemIds);
        Assert.Contains(vil.Id, al.UnrankedItemIds);

        var sw = new TierListDocument { Tiers = TierListDocument.CreateDefaultTiersForLayout(TierListLayout.Classic) };
        var (a, b, c) = (new TierItem { Label = "A" }, new TierItem { Label = "B" }, new TierItem { Label = "C" });
        sw.AddItem(a, sw.Tiers[0].Id); sw.AddItem(b, sw.Tiers[0].Id); sw.AddItem(c, sw.Tiers[2].Id);
        sw.SwitchLayout(TierListLayout.QuadrantChart);
        Assert.Equal((3, 0), (sw.ItemPositions.Count, sw.UnrankedItemIds.Count));
        Assert.True(sw.SetItemPosition(a.Id, 1.5, -0.4));
        Assert.Equal((1.0, 0.0), (sw.ItemPositions[a.Id].X, sw.ItemPositions[a.Id].Y));
        Assert.True(sw.UnplaceItem(c.Id));
        sw.SwitchLayout(TierListLayout.RankedList);
        Assert.All(sw.Tiers, t => Assert.True(t.ItemIds.Count <= 1));
        Assert.Equal(a.Id, sw.Tiers[0].ItemIds[0]);
    }

    [Fact]
    public async Task Bundles_RoundTripAssetsIconsNewLayouts_AndRejectZipSlip()
    {
        var (srcStore, dstStore, files) = (new AssetStore(Sub("s")), new AssetStore(Sub("d")), Sub("f"));
        var (srcB, dstB) = (new BundleArchiveService(srcStore), new BundleArchiveService(dstStore));
        var (imgP, docP) = (Path.Combine(files, "c.png"), Path.Combine(files, "n.txt"));
        var (imgB, docB) = (Encoding.UTF8.GetBytes("img-bytes"), Encoding.UTF8.GetBytes("doc-bytes"));
        await File.WriteAllBytesAsync(imgP, imgB); await File.WriteAllBytesAsync(docP, docB);
        var (ir, dr) = (await srcStore.ImportFileAsync(imgP), await srcStore.ImportFileAsync(docP));

        var list = new TierListDocument { Title = "Port", IconAssetId = ir.Id, Tiers = [new() { Name = "S" }, new() { Name = "A" }] };
        list.AddItem(new() { Label = "Img", AssetId = ir.Id }, list.Tiers[0].Id);
        list.AddItem(new() { Label = "Doc", AssetId = dr.Id, CoverAssetId = ir.Id }, list.Tiers[1].Id);
        list.AddItem(new() { Label = "Txt" });
        var listZip = Path.Combine(_tmp, "list.zip");
        await srcB.ExportTierListAsync(list, listZip);
        var (imp1, imp2) = (await dstB.ImportBundleAsync(listZip), await dstB.ImportBundleAsync(listZip));
        Assert.Empty(imp1.Warnings);
        Assert.NotEqual(imp1.TierList!.Id, imp2.TierList!.Id);
        Assert.Equal(imgB, await File.ReadAllBytesAsync(dstStore.GetAssetFilePath(imp1.TierList.IconAssetId)!));
        var docItem = imp1.TierList.Items[imp1.TierList.Tiers[1].ItemIds[0]];
        Assert.Equal(docB, await File.ReadAllBytesAsync(dstStore.GetAssetFilePath(docItem.AssetId)!));
        Assert.Equal(imgB, await File.ReadAllBytesAsync(dstStore.GetAssetFilePath(docItem.CoverAssetId)!));

        var tpl = new TierTemplate { Name = "Kit", IconAssetId = ir.Id, Tiers = [new() { Name = "S" }], StarterItems = [new() { Label = "S1", AssetId = ir.Id }] };
        var tplZip = Path.Combine(_tmp, "tpl.zip");
        await srcB.ExportTemplateAsync(tpl, tplZip);
        var impTpl = await dstB.ImportBundleAsync(tplZip);
        Assert.Equal(imgB, await File.ReadAllBytesAsync(dstStore.GetAssetFilePath(impTpl.Template!.IconAssetId)!));

        var qDoc = new TierListDocument { Title = "Q", Layout = TierListLayout.QuadrantChart, LayoutOptions = new() { QuadrantTopLabel = "Urgent", QuadrantCornerLabels = ["Do", "Plan", "Del", "Drop"] } };
        var qi = new TierItem { Label = "Ship" }; qDoc.AddItem(qi); qDoc.SetItemPosition(qi.Id, 0.22, 0.78);
        var qZip = Path.Combine(_tmp, "q.zip");
        await srcB.ExportTierListAsync(qDoc, qZip);
        var impQ = (await dstB.ImportBundleAsync(qZip)).TierList!;
        Assert.Equal((TierListLayout.QuadrantChart, "Urgent", 0.22, 0.78), (impQ.Layout, impQ.LayoutOptions.QuadrantTopLabel, impQ.ItemPositions.Values.Single().X, impQ.ItemPositions.Values.Single().Y));

        var bDoc = new TierListDocument { Title = "B", Layout = TierListLayout.Bracket, LayoutOptions = new() { BracketSize = 4 } };
        var bi = new TierItem { Label = "A" }; bDoc.AddItem(bi); bDoc.SetBracketSlot("r0_s0", bi.Id); bDoc.AdvanceBracketSlot("r0_s0");
        var bZip = Path.Combine(_tmp, "b.zip");
        await srcB.ExportTierListAsync(bDoc, bZip);
        var impB = (await dstB.ImportBundleAsync(bZip)).TierList!;
        Assert.Equal((TierListLayout.Bracket, 4, 2), (impB.Layout, impB.LayoutOptions.BracketSize, impB.BracketSlots.Count));

        var badZip = Path.Combine(_tmp, "bad.zip");
        using (var z = ZipFile.Open(badZip, ZipArchiveMode.Create))
        await using (var w = new StreamWriter(z.CreateEntry("../evil.txt").Open())) await w.WriteAsync("nope");
        await Assert.ThrowsAsync<InvalidDataException>(() => dstB.ImportBundleAsync(badZip));
    }

    [Fact]
    public void LibraryQuery_FiltersAndSortsListsAndTemplates()
    {
        var t0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        List<TierListSummary> lists =
        [
            new() { Title = "Alpha Games", Description = "indie", Layout = TierListLayout.Classic, ItemCount = 12, UpdatedAtUtc = t0.AddDays(1), TiersPreview = [new() { Name = "Masterpiece" }] },
            new() { Title = "Zebra Bracket", Description = "cup", Layout = TierListLayout.Bracket, ItemCount = 8, UpdatedAtUtc = t0.AddDays(3) },
            new() { Title = "Middle Matrix", Description = "work", Layout = TierListLayout.QuadrantChart, ItemCount = 20, UpdatedAtUtc = t0.AddDays(2) }
        ];
        Assert.Single(LibraryQuery.FilterAndSortLists(lists, "alpha", ListSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortLists(lists, "indie", ListSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortLists(lists, "quadrant", ListSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortLists(lists, "masterpiece", ListSortOrder.RecentlyUpdated));
        Assert.Equal("Zebra Bracket", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.RecentlyUpdated)[0].Title);
        Assert.Equal("Alpha Games", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.NameAscending)[0].Title);
        Assert.Equal("Zebra Bracket", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.NameDescending)[0].Title);
        Assert.Equal("Middle Matrix", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.MostItems)[0].Title);
        Assert.Equal("Zebra Bracket", LibraryQuery.FilterAndSortLists(lists, null, ListSortOrder.Layout)[0].Title);

        List<TierTemplate> tpls =
        [
            new() { Name = "Classic Set", Description = "rows", Layout = TierListLayout.Classic, UpdatedAtUtc = t0.AddDays(1), Tiers = [new() { Name = "S" }], StarterItems = [new(), new()] },
            new() { Name = "Anime Bracket", Description = "h2h", Layout = TierListLayout.Bracket, UpdatedAtUtc = t0.AddDays(3) },
            new() { Name = "Spectrum Scale", Description = "hot takes", Layout = TierListLayout.Spectrum, UpdatedAtUtc = t0.AddDays(2), StarterItems = [new()] }
        ];
        Assert.Single(LibraryQuery.FilterAndSortTemplates(tpls, "hot takes", TemplateSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortTemplates(tpls, "bracket", TemplateSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortTemplates(tpls, "s", TemplateSortOrder.RecentlyUpdated), t => t.Name == "Classic Set");
        Assert.Equal("Anime Bracket", LibraryQuery.FilterAndSortTemplates(tpls, null, TemplateSortOrder.RecentlyUpdated)[0].Name);
        Assert.Equal("Anime Bracket", LibraryQuery.FilterAndSortTemplates(tpls, null, TemplateSortOrder.NameAscending)[0].Name);
        Assert.Equal("Spectrum Scale", LibraryQuery.FilterAndSortTemplates(tpls, null, TemplateSortOrder.NameDescending)[0].Name);
        Assert.Equal("Anime Bracket", LibraryQuery.FilterAndSortTemplates(tpls, null, TemplateSortOrder.Layout)[0].Name);
        Assert.Equal("Classic Set", LibraryQuery.FilterAndSortTemplates(tpls, null, TemplateSortOrder.MostStarterItems)[0].Name);
    }

    [Fact]
    public async Task Bundles_BatchExportAndImport_RoundTripsListsTemplatesAndSharedAssets()
    {
        var (srcStore, dstStore, files) = (new AssetStore(Sub("bs")), new AssetStore(Sub("bd")), Sub("bf"));
        var (srcB, dstB) = (new BundleArchiveService(srcStore), new BundleArchiveService(dstStore));
        var (imgP, docP) = (Path.Combine(files, "icon.png"), Path.Combine(files, "note.txt"));
        var (imgB, docB) = (Encoding.UTF8.GetBytes("shared-img"), Encoding.UTF8.GetBytes("shared-doc"));
        await File.WriteAllBytesAsync(imgP, imgB); await File.WriteAllBytesAsync(docP, docB);
        var (ir, dr) = (await srcStore.ImportFileAsync(imgP), await srcStore.ImportFileAsync(docP));

        var l1 = new TierListDocument { Title = "Classic Batch", IconAssetId = ir.Id, Tiers = [new() { Name = "S" }] };
        l1.AddItem(new() { Label = "Shared", AssetId = ir.Id }, l1.Tiers[0].Id);
        var l2 = new TierListDocument { Title = "Quad Batch", Layout = TierListLayout.QuadrantChart };
        var qi = new TierItem { Label = "Doc", AssetId = dr.Id, CoverAssetId = ir.Id };
        l2.AddItem(qi); l2.SetItemPosition(qi.Id, 0.3, 0.7);
        var t1 = new TierTemplate { Name = "Tpl One", IconAssetId = ir.Id, Tiers = [new() { Name = "S" }], StarterItems = [new() { Label = "S1", AssetId = ir.Id }] };
        var t2 = new TierTemplate { Name = "Tpl Two", Tiers = [new() { Name = "A" }], StarterItems = [new() { Label = "S2", AssetId = dr.Id }] };

        var batchZip = Path.Combine(_tmp, "batch.zip");
        await Assert.ThrowsAsync<ArgumentException>(() => srcB.ExportBatchAsync([], [], batchZip));
        await srcB.ExportBatchAsync([l1, l2], [t1, t2], batchZip);

        using (var z = ZipFile.OpenRead(batchZip))
            Assert.Equal(2, z.Entries.Count(e => e.FullName.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)));

        var imp1 = await dstB.ImportBundleAsync(batchZip);
        var imp2 = await dstB.ImportBundleAsync(batchZip);
        Assert.Equal((BundleKind.Batch, 0, 2, 2, 2), (imp1.Kind, imp1.Warnings.Count, imp1.TierLists.Count, imp1.Templates.Count, imp1.ImportedAssetCount));
        Assert.NotEqual(imp1.TierLists[0].Id, imp2.TierLists[0].Id);
        Assert.NotEqual(imp1.Templates[0].Id, imp2.Templates[0].Id);
        Assert.Equal(imgB, await File.ReadAllBytesAsync(dstStore.GetAssetFilePath(imp1.TierLists[0].IconAssetId)!));
        Assert.Equal((TierListLayout.QuadrantChart, 0.3, 0.7), (imp1.TierLists[1].Layout, imp1.TierLists[1].ItemPositions.Values.Single().X, imp1.TierLists[1].ItemPositions.Values.Single().Y));
        Assert.Equal(docB, await File.ReadAllBytesAsync(dstStore.GetAssetFilePath(imp1.TierLists[1].Items.Values.Single().AssetId)!));
        Assert.Equal(imgB, await File.ReadAllBytesAsync(dstStore.GetAssetFilePath(imp1.Templates[0].IconAssetId)!));
        Assert.Equal(docB, await File.ReadAllBytesAsync(dstStore.GetAssetFilePath(imp1.Templates[1].StarterItems[0].AssetId)!));
    }

    [Fact]
    public async Task ExampleBundle_ImportsCleanlyAndExercisesAllFeatures()
    {
        var exampleZip = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "example-tierlist-export.zip"));
        Assert.True(File.Exists(exampleZip), $"Expected example bundle at {exampleZip}");

        if (Environment.GetEnvironmentVariable("REGEN_EXAMPLE_BUNDLE") == "1")
            await ExampleBundleGenerator.RegenerateAsync(exampleZip);

        var exStore = new AssetStore(Sub("ex-check"));
        var ex = await new BundleArchiveService(exStore).ImportBundleAsync(exampleZip);
        Assert.Equal((BundleKind.Batch, 0, 8, 2, 11), (ex.Kind, ex.Warnings.Count, ex.TierLists.Count, ex.Templates.Count, ex.ImportedAssetCount));
        foreach (var l in LayoutMetadata.All) Assert.Contains(ex.TierLists, d => d.Layout == l);
        Assert.All(ex.TierLists, d => { Assert.False(string.IsNullOrWhiteSpace(d.Category)); Assert.NotNull(d.IconAssetId); });

        var cls = ex.TierLists.Single(d => d.Layout == TierListLayout.Classic);
        Assert.Equal((6, 13, 3), (cls.Tiers.Count, cls.Items.Count, cls.UnrankedItemIds.Count));
        Assert.Contains(cls.Tiers, t => t.ItemIds.Count == 0);
        Assert.Equal((112, AspectRatioPreset.Auto), (cls.LayoutOptions.ItemSize, cls.LayoutOptions.ItemAspectRatio));
        Assert.True(cls.LayoutOptions.ShowTitle);
        Assert.Equal((28, "Segoe UI", TitleFontStyle.Bold), (cls.LayoutOptions.TitleFontSize, cls.LayoutOptions.TitleFontFamily, cls.LayoutOptions.TitleStyle));
        Assert.False(string.IsNullOrWhiteSpace(cls.LayoutOptions.SubtitleText));
        Assert.Contains(cls.Items.Values, i => !string.IsNullOrWhiteSpace(i.CoverAssetId));
        var assetRefCounts = cls.Items.Values.Where(i => !string.IsNullOrWhiteSpace(i.AssetId))
            .GroupBy(i => i.AssetId!, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(assetRefCounts, g => g.Count() >= 2);
        Assert.Contains(cls.Items.Values, i => i.Label == "");
        var unrankedIds = cls.UnrankedItemIds.ToHashSet();
        Assert.Contains(cls.Items.Values, i => !unrankedIds.Contains(i.Id) && i.CustomSize.HasValue);
        Assert.Contains(cls.Items.Values, i => unrankedIds.Contains(i.Id) && i.CustomSize.HasValue);
        Assert.Contains(cls.Items.Values, i => string.IsNullOrWhiteSpace(i.AssetId) && !string.IsNullOrWhiteSpace(i.Notes));
        Assert.Contains(cls.Items.Values, i => string.IsNullOrWhiteSpace(i.AssetId) && string.IsNullOrWhiteSpace(i.Notes));

        var grid = ex.TierLists.Single(d => d.Layout == TierListLayout.Grid);
        Assert.True(grid.LayoutOptions.ShowGridTierLabels);
        Assert.Equal((AspectRatioPreset.Square, AspectRatioPreset.Landscape), (grid.LayoutOptions.TierAspectRatio, grid.LayoutOptions.ItemAspectRatio));
        Assert.Contains(grid.Items.Values, i => i.CustomSize.HasValue);

        var pyramid = ex.TierLists.Single(d => d.Layout == TierListLayout.Pyramid);
        Assert.Equal((AspectRatioPreset.Poster, 120), (pyramid.LayoutOptions.ItemAspectRatio, pyramid.LayoutOptions.ItemSize));
        Assert.True(pyramid.LayoutOptions.ShowTitle);
        Assert.Equal((24, "Georgia", TitleFontStyle.Italic, "#E5C07B"), (pyramid.LayoutOptions.TitleFontSize, pyramid.LayoutOptions.TitleFontFamily, pyramid.LayoutOptions.TitleStyle, pyramid.LayoutOptions.TitleColorHex));
        Assert.False(string.IsNullOrWhiteSpace(pyramid.LayoutOptions.SubtitleText));

        var ranked = ex.TierLists.Single(d => d.Layout == TierListLayout.RankedList);
        Assert.Equal(AspectRatioPreset.Wide, ranked.LayoutOptions.ItemAspectRatio);
        Assert.Contains(ranked.Tiers, t => t.ItemIds.Count == 0);

        var align = ex.TierLists.Single(d => d.Layout == TierListLayout.AlignmentChart);
        Assert.Equal((AspectRatioPreset.Square, false, 9), (align.LayoutOptions.TierAspectRatio, align.LayoutOptions.ShowGridTierLabels, align.Tiers.Count));

        var bracket = ex.TierLists.Single(d => d.Layout == TierListLayout.Bracket);
        Assert.True(bracket.BracketSlots.ContainsKey("r3_s0"));
        Assert.Equal("Opening Round", bracket.LayoutOptions.GetBracketRoundHeader(0, bracket.GetBracketRoundCount()));
        Assert.Equal("Winner", bracket.LayoutOptions.GetBracketRoundHeader(3, bracket.GetBracketRoundCount()));
        Assert.Equal(4, ex.TierLists.Single(d => d.Layout == TierListLayout.Spectrum).ItemPositions.Count);
        Assert.Equal(4, ex.TierLists.Single(d => d.Layout == TierListLayout.QuadrantChart).ItemPositions.Count);

        Assert.All(ex.Templates, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Category));
            Assert.NotNull(t.IconAssetId);
            Assert.NotEmpty(t.StarterItems);
        });
        Assert.Equal(112, ex.Templates.Single(t => t.Layout == TierListLayout.Classic).LayoutOptions.ItemSize);
        Assert.Equal(AspectRatioPreset.Square, ex.Templates.Single(t => t.Layout == TierListLayout.QuadrantChart).LayoutOptions.ItemAspectRatio);
    }

    [Fact]
    public async Task MultiTierDelete_AspectRatios_AndCategories_WorkAndRoundTrip()
    {
        // Multi-tier delete moves items from all deleted tiers to unranked
        var doc = new TierListDocument { Title = "Batch Tiers", Category = "Anime", Tiers = [new() { Name = "S" }, new() { Name = "A" }, new() { Name = "B" }, new() { Name = "C" }] };
        var (i1, i2, i3) = (new TierItem { Label = "" }, new TierItem { Label = "Keep" }, new TierItem { Label = "" });
        doc.AddItem(i1, doc.Tiers[0].Id); doc.AddItem(i2, doc.Tiers[1].Id); doc.AddItem(i3, doc.Tiers[2].Id);
        Assert.Equal(2, doc.DeleteTiers([doc.Tiers[0].Id, doc.Tiers[2].Id]));
        Assert.Equal(2, doc.Tiers.Count);
        Assert.Equal(1, doc.SetTiersColor([doc.Tiers[0].Id], "#123456"));
        Assert.Equal(0, doc.SetTiersColor([doc.Tiers[0].Id], "#123456"));
        Assert.Equal(0, doc.SetTiersColor([doc.Tiers[0].Id], "   "));
        Assert.Equal("#123456", doc.Tiers[0].ColorHex);
        Assert.Equal(2, doc.SetAllTiersColor("#ABCDEF"));
        Assert.All(doc.Tiers, t => Assert.Equal("#ABCDEF", t.ColorHex));
        Assert.Contains(i1.Id, doc.UnrankedItemIds);
        Assert.Contains(i3.Id, doc.UnrankedItemIds);
        Assert.Contains(i2.Id, doc.Tiers[0].ItemIds);
        Assert.Equal("Anime", doc.ToSummary().Category);
        Assert.Equal("Anime", doc.DeepClone().Category);

        // Aspect ratios normalize, clone, compute dimensions, and round-trip in bundles
        var (sw, sh) = LayoutMetadata.GetTileSize(92, AspectRatioPreset.Square);
        var (pw, ph) = LayoutMetadata.GetTileSize(92, AspectRatioPreset.Poster);
        var (ww, wh) = LayoutMetadata.GetTileSize(92, AspectRatioPreset.Wide);
        var (aw, ah) = LayoutMetadata.GetTileSize(92, AspectRatioPreset.Auto, 0.5);
        var (cw, ch) = LayoutMetadata.GetTileSizeForHeight(100, AspectRatioPreset.Auto, 2.0, maxWidth: 160);
        var (ew, eh) = LayoutMetadata.GetTileSize(92, AspectRatioPreset.Auto, 10.0);
        Assert.Equal((92.0, 92.0), (sw, sh));
        Assert.True(ph > pw);
        Assert.True(ww > wh);
        Assert.True(ah > aw);
        Assert.Equal((160.0, 80.0), (cw, ch));
        Assert.True(ew / eh <= 2.45);
        var opts = new LayoutOptions { ItemAspectRatio = (AspectRatioPreset)99, TierAspectRatio = (AspectRatioPreset)99, TitleFontSize = 999, TitleStyle = (TitleFontStyle)99 };
        opts.Normalize();
        Assert.Equal((AspectRatioPreset.Auto, AspectRatioPreset.Auto, 72, TitleFontStyle.Bold), (opts.ItemAspectRatio, opts.TierAspectRatio, opts.TitleFontSize, opts.TitleStyle));

        doc.LayoutOptions = new() { ItemAspectRatio = AspectRatioPreset.Poster, TierAspectRatio = AspectRatioPreset.Portrait, ItemSize = 148, ShowTierLabels = false, ShowAlignmentHeaders = false, ShowBracketRoundHeaders = false, BracketRoundHeaders = ["R1", "", "Final", "Champ"], ShowSpectrumLabels = false, ShowQuadrantLabels = false, ShowTitle = true, TitleFontSize = 32, TitleFontFamily = "Georgia", TitleColorHex = "#E5C07B", TitleStyle = TitleFontStyle.Italic, SubtitleText = "Season 1" };
        Assert.Equal(["Semifinals", "Finals", "Champion"], LayoutOptions.GetDefaultBracketRoundHeaders(4));
        Assert.Equal(["Quarterfinals", "Semifinals", "Finals", "Champion"], LayoutOptions.GetDefaultBracketRoundHeaders(8));
        Assert.Equal(5, LayoutOptions.GetDefaultBracketRoundHeaders(16).Count);
        Assert.Equal("R1", doc.LayoutOptions.GetBracketRoundHeader(0, 3));
        Assert.Equal("Semifinals", doc.LayoutOptions.GetBracketRoundHeader(1, 3));
        Assert.Equal("Champ", doc.LayoutOptions.GetBracketRoundHeader(3, 3));
        doc.Items.Values.First().CustomSize = 180;
        var clampedOpts = new LayoutOptions { ItemSize = 500 }; clampedOpts.Normalize();
        Assert.Equal(260, clampedOpts.ItemSize);
        Assert.True(clampedOpts.ShowTierLabels && clampedOpts.ShowAlignmentHeaders && clampedOpts.ShowBracketRoundHeaders && clampedOpts.ShowSpectrumLabels && clampedOpts.ShowQuadrantLabels);
        var tpl = TierTemplate.FromTierList(doc, "Anime Kit", "desc", false);
        Assert.Equal(("Anime", AspectRatioPreset.Poster, AspectRatioPreset.Portrait, 148), (tpl.Category, tpl.LayoutOptions.ItemAspectRatio, tpl.LayoutOptions.TierAspectRatio, tpl.LayoutOptions.ItemSize));
        Assert.Equal((false, false, false, false, false), (tpl.LayoutOptions.ShowTierLabels, tpl.LayoutOptions.ShowAlignmentHeaders, tpl.LayoutOptions.ShowBracketRoundHeaders, tpl.LayoutOptions.ShowSpectrumLabels, tpl.LayoutOptions.ShowQuadrantLabels));
        Assert.Equal((true, 32, "Georgia", "#E5C07B", TitleFontStyle.Italic, "Season 1"), (tpl.LayoutOptions.ShowTitle, tpl.LayoutOptions.TitleFontSize, tpl.LayoutOptions.TitleFontFamily, tpl.LayoutOptions.TitleColorHex, tpl.LayoutOptions.TitleStyle, tpl.LayoutOptions.SubtitleText));
        var fromTpl = tpl.CreateTierList("My Anime");
        Assert.Equal("Anime", fromTpl.Category);

        var store = new AssetStore(Sub("ar-cat"));
        var zip = Path.Combine(_tmp, "ar-cat.zip");
        await new BundleArchiveService(store).ExportTierListAsync(doc, zip);
        var imp = (await new BundleArchiveService(store).ImportBundleAsync(zip)).TierList!;
        Assert.Equal(("Anime", AspectRatioPreset.Poster, AspectRatioPreset.Portrait, 148), (imp.Category, imp.LayoutOptions.ItemAspectRatio, imp.LayoutOptions.TierAspectRatio, imp.LayoutOptions.ItemSize));
        Assert.Equal((false, false, false, false, false), (imp.LayoutOptions.ShowTierLabels, imp.LayoutOptions.ShowAlignmentHeaders, imp.LayoutOptions.ShowBracketRoundHeaders, imp.LayoutOptions.ShowSpectrumLabels, imp.LayoutOptions.ShowQuadrantLabels));
        Assert.Equal(["R1", "", "Final", "Champ"], imp.LayoutOptions.BracketRoundHeaders);
        Assert.Equal((true, 32, "Georgia", "#E5C07B", TitleFontStyle.Italic, "Season 1"), (imp.LayoutOptions.ShowTitle, imp.LayoutOptions.TitleFontSize, imp.LayoutOptions.TitleFontFamily, imp.LayoutOptions.TitleColorHex, imp.LayoutOptions.TitleStyle, imp.LayoutOptions.SubtitleText));
        Assert.Contains(imp.Items.Values, i => i.CustomSize == 180);

        // Category text search and exact filter for lists and templates
        List<TierListSummary> sums =
        [
            new() { Title = "Frieren", Category = "Anime" },
            new() { Title = "Zelda", Category = "Video Games" },
            new() { Title = "Tax Forms", Category = "Documents" }
        ];
        Assert.Single(LibraryQuery.FilterAndSortLists(sums, "anime", ListSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortLists(sums, null, ListSortOrder.RecentlyUpdated, "Video Games"), s => s.Title == "Zelda");
        Assert.Empty(LibraryQuery.FilterAndSortLists(sums, "zelda", ListSortOrder.RecentlyUpdated, "Documents"));

        List<TierTemplate> tpls =
        [
            new() { Name = "Seasonal", Category = "Anime" },
            new() { Name = "Receipts", Category = "Documents" }
        ];
        Assert.Single(LibraryQuery.FilterAndSortTemplates(tpls, "documents", TemplateSortOrder.RecentlyUpdated));
        Assert.Single(LibraryQuery.FilterAndSortTemplates(tpls, null, TemplateSortOrder.RecentlyUpdated, "anime"), t => t.Name == "Seasonal");
    }

    [Fact]
    public async Task CorruptedFieldsAndConcurrentSaves_AreHandledSafely()
    {
        var doc = new TierListDocument
        {
            Title = null!, Description = null!, Category = null!, Layout = (TierListLayout)99,
            Tiers = [null!, new() { Name = null!, ColorHex = "", ItemIds = null! }],
            UnrankedItemIds = null!,
            Items = new() { [Guid.NewGuid()] = null! },
            ItemPositions = new() { [Guid.NewGuid()] = null! },
            BracketSlots = null!
        };
        var item = new TierItem { Label = null!, CustomSize = double.NaN };
        var item2 = new TierItem { Label = "ok", CustomSize = -50 };
        doc.Items[item.Id] = item; doc.Items[item2.Id] = item2;
        doc.NormalizeIntegrity();
        Assert.Equal(("Untitled Tier List", "", "", TierListLayout.Classic), (doc.Title, doc.Description, doc.Category, doc.Layout));
        Assert.Single(doc.Tiers);
        Assert.Equal(("Tier", "#8A8F98"), (doc.Tiers[0].Name, doc.Tiers[0].ColorHex));
        Assert.Equal("", doc.Items[item.Id].Label);
        Assert.Null(doc.Items[item.Id].CustomSize);
        Assert.Equal(48.0, doc.Items[item2.Id].CustomSize);

        var tpl = new TierTemplate { Name = null!, Description = null!, Category = null!, Layout = (TierListLayout)99, Tiers = null!, StarterItems = [null!, new() { Label = null!, CustomSize = double.PositiveInfinity }] };
        tpl.Normalize();
        Assert.Equal(("Untitled Template", "", "", TierListLayout.Classic), (tpl.Name, tpl.Description, tpl.Category, tpl.Layout));
        Assert.Single(tpl.StarterItems);
        Assert.Null(tpl.StarterItems[0].CustomSize);

        // Concurrent saves to config.toml and the same list JSON should never collide or leave .tmp files
        var cfgDir = Sub("conc-cfg");
        var cfgSvc = new TomlConfigService(Path.Combine(cfgDir, "config.toml"));
        var cfg = AppConfig.CreateDefault();
        await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() => cfgSvc.Save(cfg))));
        Assert.Empty(Directory.GetFiles(cfgDir, "*.tmp"));
        Assert.False(cfgSvc.Load().IsFallback);

        var repoDir = Sub("conc-repo");
        var repo = new TierListRepository(repoDir);
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => repo.SaveAsync(doc))));
        Assert.Empty(Directory.GetFiles(repo.ListsDirectory, "*.tmp"));
        Assert.NotNull(await repo.GetAsync(doc.Id));
    }

    [Fact]
    public async Task AssetStore_DeleteAssets_RemovesOnlySpecifiedAssetsAndReclaimsBytes()
    {
        var store = new AssetStore(Sub("del-store"));
        var files = Sub("del-files");
        var (aPath, bPath) = (Path.Combine(files, "a.png"), Path.Combine(files, "b.png"));
        await File.WriteAllBytesAsync(aPath, Encoding.UTF8.GetBytes("asset-one-payload"));
        await File.WriteAllBytesAsync(bPath, Encoding.UTF8.GetBytes("asset-two-keep"));

        var (a, b) = (await store.ImportFileAsync(aPath), await store.ImportFileAsync(bPath));
        var aDisk = store.GetAssetFilePath(a.Id)!;
        var bDisk = store.GetAssetFilePath(b.Id)!;

        var (removed, bytes) = await store.DeleteAssetsAsync([a.Id, "non-existent"]);
        Assert.Equal(1, removed);
        Assert.Equal(a.SizeBytes, bytes);
        Assert.False(File.Exists(aDisk));
        Assert.Null(store.TryGetRecord(a.Id));
        Assert.True(File.Exists(bDisk));
        Assert.NotNull(store.TryGetRecord(b.Id));

        // Re-opening store confirms index.json was persisted without deleted asset
        var reloaded = new AssetStore(Path.GetDirectoryName(store.AssetsDirectory)!);
        await reloaded.InitializeAsync();
        Assert.Null(reloaded.TryGetRecord(a.Id));
        Assert.NotNull(reloaded.TryGetRecord(b.Id));
    }

    [Fact]
    public void SwapItems_WorksAcrossAllLayoutsAndUnrankedPool()
    {
        // Classic: within tier, across tiers, tier <-> unranked, unranked <-> unranked, and self-swap no-op
        var classic = new TierListDocument { Tiers = [new() { Name = "S" }, new() { Name = "A" }] };
        var (a, b, c, d, e) = (new TierItem { Label = "A" }, new TierItem { Label = "B" }, new TierItem { Label = "C" }, new TierItem { Label = "D" }, new TierItem { Label = "E" });
        classic.AddItem(a, classic.Tiers[0].Id); classic.AddItem(b, classic.Tiers[0].Id);
        classic.AddItem(c, classic.Tiers[1].Id);
        classic.AddItem(d); classic.AddItem(e);

        Assert.False(classic.SwapItems(a.Id, a.Id));
        Assert.True(classic.SwapItems(a.Id, b.Id));
        Assert.Equal([b.Id, a.Id], classic.Tiers[0].ItemIds);

        Assert.True(classic.SwapItems(a.Id, c.Id));
        Assert.Equal([b.Id, c.Id], classic.Tiers[0].ItemIds);
        Assert.Equal([a.Id], classic.Tiers[1].ItemIds);

        Assert.True(classic.SwapItems(c.Id, d.Id));
        Assert.Equal([b.Id, d.Id], classic.Tiers[0].ItemIds);
        Assert.Equal([c.Id, e.Id], classic.UnrankedItemIds);

        Assert.True(classic.SwapItems(c.Id, e.Id));
        Assert.Equal([e.Id, c.Id], classic.UnrankedItemIds);

        // Bracket: slot <-> slot (with explicit slot keys), slot <-> unranked, unranked <-> unranked
        var bracket = new TierListDocument { Layout = TierListLayout.Bracket, LayoutOptions = new() { BracketSize = 4 } };
        var (b1, b2, b3, b4) = (new TierItem { Label = "1" }, new TierItem { Label = "2" }, new TierItem { Label = "3" }, new TierItem { Label = "4" });
        foreach (var it in new[] { b1, b2, b3, b4 }) bracket.AddItem(it);
        bracket.SetBracketSlot("r0_s0", b1.Id);
        bracket.SetBracketSlot("r0_s1", b2.Id);
        bracket.AdvanceBracketSlot("r0_s0"); // b1 also occupies r1_s0

        Assert.True(bracket.SwapItems(b1.Id, b2.Id, "r0_s0", "r0_s1"));
        Assert.Equal(b2.Id, bracket.BracketSlots["r0_s0"]);
        Assert.Equal(b1.Id, bracket.BracketSlots["r0_s1"]);
        Assert.Equal(b1.Id, bracket.BracketSlots["r1_s0"]);

        Assert.True(bracket.SwapItems(b3.Id, b2.Id, null, "r0_s0"));
        Assert.Equal(b3.Id, bracket.BracketSlots["r0_s0"]);
        Assert.Equal([b2.Id, b4.Id], bracket.UnrankedItemIds);

        Assert.True(bracket.SwapItems(b2.Id, b4.Id));
        Assert.Equal([b4.Id, b2.Id], bracket.UnrankedItemIds);

        // Quadrant / Spectrum: placed <-> placed, placed <-> unranked, unranked <-> placed
        var quad = new TierListDocument { Layout = TierListLayout.QuadrantChart };
        var (q1, q2, q3) = (new TierItem { Label = "Q1" }, new TierItem { Label = "Q2" }, new TierItem { Label = "Q3" });
        foreach (var it in new[] { q1, q2, q3 }) quad.AddItem(it);
        quad.SetItemPosition(q1.Id, 0.2, 0.3);
        quad.SetItemPosition(q2.Id, 0.8, 0.7);

        Assert.True(quad.SwapItems(q1.Id, q2.Id));
        Assert.Equal((0.8, 0.7), (quad.ItemPositions[q1.Id].X, quad.ItemPositions[q1.Id].Y));
        Assert.Equal((0.2, 0.3), (quad.ItemPositions[q2.Id].X, quad.ItemPositions[q2.Id].Y));

        Assert.True(quad.SwapItems(q3.Id, q1.Id));
        Assert.Equal((0.8, 0.7), (quad.ItemPositions[q3.Id].X, quad.ItemPositions[q3.Id].Y));
        Assert.False(quad.ItemPositions.ContainsKey(q1.Id));
        Assert.Equal([q1.Id], quad.UnrankedItemIds);

        Assert.True(quad.SwapItems(q2.Id, q1.Id));
        Assert.Equal((0.2, 0.3), (quad.ItemPositions[q1.Id].X, quad.ItemPositions[q1.Id].Y));
        Assert.Equal([q2.Id], quad.UnrankedItemIds);
    }

    [Fact]
    public void GridTierLabelsOption_AndWebImageHelper_WorkCorrectly()
    {
        // Grid tier labels default to false and clone cleanly
        var opts = new LayoutOptions();
        Assert.False(opts.ShowGridTierLabels);
        opts.ShowGridTierLabels = true;
        Assert.True(opts.Clone().ShowGridTierLabels);

        // HTML fragment with <a href> wrapping <img src> puts the image URL ahead of the page link
        const string html = "Version:0.9\r\nSourceURL:https://example.com/gallery/index.html\r\n<!--StartFragment--><a href=\"https://example.com/page\"><img src=\"/pics/hero.png?w=600&amp;q=80\" srcset=\"//cdn.example.com/hero2x.webp 2x\"></a><!--EndFragment-->";
        var (candidates, referer) = WebImageHelper.ExtractImageCandidates(html, new Uri("https://example.com/page"), null);
        Assert.Equal("https://example.com/", referer);
        Assert.Equal("https://example.com/pics/hero.png?w=600&q=80", candidates[0]);
        Assert.Contains("https://cdn.example.com/hero2x.webp", candidates);

        // Data URI decoding & magic-byte detection
        byte[] pngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
        var dataUri = "data:image/png;base64," + Convert.ToBase64String(pngHeader);
        Assert.True(WebImageHelper.TryDecodeDataUri(dataUri, out var decoded, out var dataName));
        Assert.Equal(pngHeader, decoded);
        Assert.Equal("browser-image.png", dataName);

        Assert.Equal(".jpg", WebImageHelper.DetectImageExtension([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.Equal(".webp", WebImageHelper.DetectImageExtension("RIFF\0\0\0\0WEBP"u8));
        Assert.Equal(".gif", WebImageHelper.DetectImageExtension("GIF89a"u8));
        Assert.Null(WebImageHelper.DetectImageExtension("<!DOCTYPE html><html></html>"u8, "text/html", "https://example.com/pic.png"));
        Assert.Equal("hero.png", WebImageHelper.DeriveFileName(new Uri("https://example.com/pics/hero.png?w=600"), ".png"));
    }

    [Fact]
    public void ThumbnailSizing_EqualizesHeightAcrossAspectRatios()
    {
        const double targetH = 124;
        foreach (var preset in new[] { AspectRatioPreset.Square, AspectRatioPreset.Portrait, AspectRatioPreset.Poster, AspectRatioPreset.Landscape, AspectRatioPreset.Wide })
        {
            var (w, h) = LayoutMetadata.GetTileSize(targetH, preset);
            Assert.Equal(targetH, h);
            Assert.True(w > 0);
        }

        double[] ratios = [0.5, 0.75, 1.0, 1.5, 2.0];
        var autoWidths = new List<double>();
        foreach (var r in ratios)
        {
            var (w, h) = LayoutMetadata.GetTileSize(targetH, AspectRatioPreset.Auto, r);
            Assert.Equal(targetH, h);
            autoWidths.Add(w);
        }
        Assert.Equal(autoWidths.Order(), autoWidths);
        Assert.True(autoWidths[^1] > autoWidths[0]);
    }

    [Fact]
    public void StartMenuShortcut_CreatesReadsAndRemovesLnkFile()
    {
        var dummyExe = Path.Combine(_tmp, "ez-tierlist-dummy.exe");
        File.WriteAllBytes(dummyExe, [0x4D, 0x5A]);
        var lnkPath = Path.Combine(_tmp, "programs", "ez-tierlist.lnk");
        var svc = new StartMenuShortcutService(lnkPath);

        Assert.False(svc.Exists());
        Assert.True(svc.Create(dummyExe, _tmp, dummyExe, "ez-tierlist", out var createErr));
        Assert.Null(createErr);
        Assert.True(svc.Exists());
        Assert.Equal(dummyExe, svc.TryReadTargetPath(), ignoreCase: true);

        Assert.True(svc.Remove(out var removeErr));
        Assert.Null(removeErr);
        Assert.False(svc.Exists());
    }

    [Fact]
    public void ReleaseUpdater_ParsesVersionsAssetsChecksumsAndStagesSingleFileUpdate()
    {
        Assert.True(GitHubReleaseUpdater.IsNewerVersion("v1.4.0", "v1.4.1"));
        Assert.True(GitHubReleaseUpdater.IsNewerVersion("1.4.0+abc123", "1.5.0"));
        Assert.True(GitHubReleaseUpdater.IsNewerVersion("v1.4.0-beta.1", "v1.4.0"));
        Assert.False(GitHubReleaseUpdater.IsNewerVersion("v1.4.0", "v1.4.0"));
        Assert.False(GitHubReleaseUpdater.IsNewerVersion("v1.5.0", "v1.4.9"));
        Assert.False(GitHubReleaseUpdater.IsNewerVersion("v1.4.0", "v1.4.0-rc.1"));

        const string releaseJson = """
        {
          "tag_name": "v1.4.1",
          "html_url": "https://github.com/LowComDenom/ez-tierlist/releases/tag/v1.4.1",
          "assets": [
            { "name": "example-tierlist-export.zip", "browser_download_url": "https://github.com/LowComDenom/ez-tierlist/releases/download/v1.4.1/example-tierlist-export.zip" },
            { "name": "ez-tierlist-v1.4.1-win-x64.zip", "browser_download_url": "https://github.com/LowComDenom/ez-tierlist/releases/download/v1.4.1/ez-tierlist-v1.4.1-win-x64.zip" },
            { "name": "ez-tierlist-v1.4.1-win-x64.zip.sha256", "browser_download_url": "https://github.com/LowComDenom/ez-tierlist/releases/download/v1.4.1/ez-tierlist-v1.4.1-win-x64.zip.sha256" }
          ]
        }
        """;
        var info = GitHubReleaseUpdater.ParseLatestReleaseJson(releaseJson);
        Assert.NotNull(info);
        Assert.Equal("v1.4.1", info.VersionText);
        Assert.Equal("ez-tierlist-v1.4.1-win-x64.zip", info.AssetName);
        Assert.EndsWith(".zip.sha256", info.ChecksumUrl);

        var installDir = Sub("upd-install");
        var currentExe = Path.Combine(installDir, "EzTierList.App.exe");
        File.WriteAllBytes(currentExe, [0x4D, 0x5A, 0x00]);

        var zipPath = Path.Combine(_tmp, "release.zip");
        byte[] newPayload = [0x4D, 0x5A, 0x90, 0x00];
        using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            using var es = z.CreateEntry("EzTierList.App.exe").Open();
            es.Write(newPayload);
        }

        var goodHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(zipPath))).ToLowerInvariant();
        Assert.True(GitHubReleaseUpdater.VerifySha256(zipPath, $"{goodHash}  ez-tierlist-v1.4.1-win-x64.zip\n"));
        Assert.False(GitHubReleaseUpdater.VerifySha256(zipPath, new string('0', 64)));

        var stagedExe = GitHubReleaseUpdater.ExtractAndStageUpdate(zipPath, "ez-tierlist-v1.4.1-win-x64.zip", currentExe, out var multiDir, out var stageRoot);
        Assert.Null(multiDir);
        Assert.Equal(currentExe + ".new", stagedExe);
        Assert.Equal(newPayload, File.ReadAllBytes(stagedExe));

        var script = GitHubReleaseUpdater.BuildApplyScript(currentExe, stagedExe, multiDir, stageRoot);
        Assert.Contains("move /y", script);
        Assert.Contains("start \"\" \"%TARGET%\"", script);
        Assert.Contains("rmdir /s /q", script);
        if (Directory.Exists(stageRoot)) Directory.Delete(stageRoot, true);

        var slipZip = Path.Combine(_tmp, "slip.zip");
        using (var z = ZipFile.Open(slipZip, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry("../evil.exe").Open())) w.Write("nope");
        Assert.Throws<InvalidDataException>(() => GitHubReleaseUpdater.ExtractAndStageUpdate(slipZip, "slip.zip", currentExe, out _, out _));
    }

    [Fact]
    public async Task AssetStoreBatch_RepoCacheInvalidation_AndZipCompressionWorkCorrectly()
    {
        // Batch import writes index.json once at batch completion and persists all assets
        var dataDir = Sub("perf-data");
        var srcDir = Sub("perf-src");
        var store = new AssetStore(dataDir);
        var img1 = Path.Combine(srcDir, "one.png");
        var img2 = Path.Combine(srcDir, "two.png");
        var txt = Path.Combine(srcDir, "note.txt");
        await File.WriteAllBytesAsync(img1, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4]);
        await File.WriteAllBytesAsync(img2, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 5, 6, 7, 8]);
        await File.WriteAllTextAsync(txt, new string('A', 2048));

        AssetRecord r1 = null!, r2 = null!, r3 = null!;
        await store.RunBatchAsync(async () =>
        {
            r1 = await store.ImportFileAsync(img1);
            r2 = await store.ImportFileAsync(img2);
            r3 = await store.ImportFileAsync(txt);
        });
        var reloaded = new AssetStore(dataDir);
        await reloaded.InitializeAsync();
        Assert.Equal(3, reloaded.ListAllRecords().Count);
        Assert.NotNull(reloaded.GetAssetFilePath(r1.Id));
        Assert.NotNull(reloaded.GetAssetFilePath(r2.Id));
        Assert.NotNull(reloaded.GetAssetFilePath(r3.Id));

        // ZIP export stores pre-compressed PNGs without wasting deflate CPU while compressing text/manifest
        var doc = new TierListDocument { Title = "Compression Check", Tiers = [new() { Name = "S" }] };
        doc.AddItem(new() { Label = "Pic", AssetId = r1.Id }, doc.Tiers[0].Id);
        doc.AddItem(new() { Label = "Doc", AssetId = r3.Id }, doc.Tiers[0].Id);
        var zipPath = Path.Combine(_tmp, "comp.zip");
        await new BundleArchiveService(store).ExportTierListAsync(doc, zipPath);
        using (var z = ZipFile.OpenRead(zipPath))
        {
            var pngEntry = z.Entries.Single(e => e.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
            var txtEntry = z.Entries.Single(e => e.FullName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(pngEntry.Length, pngEntry.CompressedLength);
            Assert.True(txtEntry.CompressedLength < txtEntry.Length);
        }

        // Repository cache returns cached summaries and invalidates immediately when file changes externally
        var repo = new TierListRepository(dataDir);
        await repo.SaveAsync(doc);
        var s1 = await repo.ListSummariesAsync();
        Assert.Single(s1);
        Assert.Equal("Compression Check", s1[0].Title);

        var filePath = Path.Combine(repo.ListsDirectory, $"{doc.Id:D}.json");
        var json = (await File.ReadAllTextAsync(filePath)).Replace("Compression Check", "Externally Updated Title");
        await File.WriteAllTextAsync(filePath, json);
        File.SetLastWriteTimeUtc(filePath, DateTime.UtcNow.AddSeconds(5));
        var s2 = await repo.ListSummariesAsync();
        Assert.Single(s2);
        Assert.Equal("Externally Updated Title", s2[0].Title);
    }

    [Fact]
    public async Task UnplaceItem_NoOpWhenAlreadyUnranked_AndBatchFlushesOnCancel()
    {
        var doc = new TierListDocument { Tiers = TierListDocument.CreateDefaultTiersForLayout(TierListLayout.Classic) };
        var a = new TierItem { Label = "A" };
        var b = new TierItem { Label = "B" };
        doc.AddItem(a);
        doc.AddItem(b);
        Assert.Equal([a.Id, b.Id], doc.UnrankedItemIds);

        // Already unranked item is a no-op and keeps its position in the tray
        Assert.False(doc.UnplaceItem(a.Id));
        Assert.Equal([a.Id, b.Id], doc.UnrankedItemIds);

        // Placed item still unplaces cleanly
        Assert.True(doc.MoveItem(a.Id, doc.Tiers[0].Id));
        Assert.True(doc.UnplaceItem(a.Id));
        Assert.Contains(a.Id, doc.UnrankedItemIds);

        // RunBatchAsync flushes index.json even when cancelled mid-batch
        var dataDir = Sub("batch-cancel");
        var store = new AssetStore(dataDir);
        await store.InitializeAsync();
        using var cts = new CancellationTokenSource();
        AssetRecord? imported = null;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await store.RunBatchAsync(async () =>
            {
                await using var ms = new MemoryStream("hello"u8.ToArray());
                imported = await store.ImportStreamAsync(ms, "note.txt", cts.Token);
                cts.Cancel();
                cts.Token.ThrowIfCancellationRequested();
            }, cts.Token);
        });
        Assert.NotNull(imported);
        var freshStore = new AssetStore(dataDir);
        await freshStore.InitializeAsync();
        Assert.NotNull(freshStore.TryGetRecord(imported!.Id));
    }

    [Fact]
    public void TomlConfig_PersistsAndNormalizesUnrankedPoolLayout()
    {
        var cfgPath = Path.Combine(Sub("pool-cfg"), "config.toml");
        var svc = new TomlConfigService(cfgPath);

        // Older config without pool_* keys loads cleanly with defaults
        File.WriteAllText(cfgPath, "[window]\nwidth = 1400\nheight = 900\n");
        var loaded = svc.Load();
        Assert.False(loaded.IsFallback);
        Assert.Equal("bottom", loaded.Config.Window.PoolDock);
        Assert.Equal(360, loaded.Config.Window.PoolWidth);
        Assert.Equal(168, loaded.Config.Window.PoolHeight);
        Assert.Equal(-1, loaded.Config.Window.PoolX);
        Assert.Equal(-1, loaded.Config.Window.PoolY);

        // Custom dock/float coordinates round-trip and out-of-range values clamp
        loaded.Config.Window.PoolDock = "FLOAT";
        loaded.Config.Window.PoolWidth = 50;
        loaded.Config.Window.PoolHeight = 9999;
        loaded.Config.Window.PoolX = 120;
        loaded.Config.Window.PoolY = 85;
        svc.Save(loaded.Config);

        var reloaded = svc.Load().Config.Window;
        Assert.Equal("float", reloaded.PoolDock);
        Assert.Equal(240, reloaded.PoolWidth);
        Assert.Equal(1600, reloaded.PoolHeight);
        Assert.Equal(120, reloaded.PoolX);
        Assert.Equal(85, reloaded.PoolY);

        // Unknown dock mode normalizes to bottom
        loaded.Config.Window.PoolDock = "diagonal";
        loaded.Config.Normalize();
        Assert.Equal("bottom", loaded.Config.Window.PoolDock);
    }

    [Fact]
    public async Task AssetStore_CleanupDetailed_ClearsReadOnlyStaleIndexAndOldTempFiles()
    {
        var (store, src) = (new AssetStore(Sub("cl-data")), Sub("cl-src"));
        var (keepP, roP, staleP) = (Path.Combine(src, "keep.png"), Path.Combine(src, "ro.png"), Path.Combine(src, "stale.png"));
        await File.WriteAllBytesAsync(keepP, Encoding.UTF8.GetBytes("keep-data"));
        await File.WriteAllBytesAsync(roP, Encoding.UTF8.GetBytes("readonly-orphan"));
        await File.WriteAllBytesAsync(staleP, Encoding.UTF8.GetBytes("stale-index-entry"));

        var (keepRec, roRec, staleRec) = (await store.ImportFileAsync(keepP), await store.ImportFileAsync(roP), await store.ImportFileAsync(staleP));
        var roDisk = store.GetAssetFilePath(roRec.Id)!;
        File.SetAttributes(roDisk, FileAttributes.ReadOnly);
        File.Delete(store.GetAssetFilePath(staleRec.Id)!);

        var oldTmp = Path.Combine(store.AssetsDirectory, ".import-old.tmp");
        var freshTmp = Path.Combine(store.AssetsDirectory, ".import-fresh.tmp");
        await File.WriteAllTextAsync(oldTmp, "old");
        await File.WriteAllTextAsync(freshTmp, "fresh");
        File.SetLastWriteTimeUtc(oldTmp, DateTime.UtcNow.AddMinutes(-10));

        var (removed, reclaimed, failed, removedIds) = await store.CleanupOrphanedAssetsDetailedAsync(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { keepRec.Id });
        Assert.Equal(0, failed);
        Assert.Equal(2, removed); // ro.png + .import-old.tmp
        Assert.True(reclaimed > 0);
        Assert.Contains(roRec.Id, removedIds);
        Assert.Contains(staleRec.Id, removedIds);
        Assert.False(File.Exists(roDisk));
        Assert.False(File.Exists(oldTmp));
        Assert.True(File.Exists(freshTmp));
        Assert.NotNull(store.GetAssetFilePath(keepRec.Id));
        Assert.Single(store.ListAllRecords());
    }
}
