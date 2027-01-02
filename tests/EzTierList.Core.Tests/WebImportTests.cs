using System.Net;
using System.Text;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using EzTierList.Core.WebImport;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class WebImportTests : IDisposable {
    private static readonly byte[] PngA = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] PngB = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 5, 6, 7, 8];
    private readonly string _tmp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ez-wi-{Guid.NewGuid():N}")).FullName;
    public void Dispose() { if (Directory.Exists(_tmp)) Directory.Delete(_tmp, true); }

    [Theory]
    [InlineData("/create/zelda-3d-37534", "zelda-3d-37534")]
    [InlineData("https://tiermaker.com/create/zelda-3d-37534?sort=popular#top", "zelda-3d-37534")]
    [InlineData("https://www.tiermaker.com/create/my-template-123/", "my-template-123")]
    [InlineData("https://tiermaker.com/categories/video-games/hsr-16187654", "hsr-16187654")]
    public void TryExtractSlugFromInput_Valid(string input, string expected) {
        Assert.True(WebTemplateParser.TryExtractSlugFromInput(input, out var slug));
        Assert.Equal(expected, slug);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/create")]
    [InlineData("/create/")]
    [InlineData("https://tiermaker.com/categories/video-games")]
    [InlineData("https://evil.com/create/fake-123")]
    [InlineData("not a url")]
    public void TryExtractSlugFromInput_InvalidOrUnsafe(string input) =>
        Assert.False(WebTemplateParser.TryExtractSlugFromInput(input, out _));

    [Fact]
    public void TryResolveAddressInput_HandlesBlankSearchBareAndUnsupportedUrls() {
        Assert.True(WebTemplateParser.TryResolveAddressInput("  ", out var home));
        Assert.Equal(WebTemplateParser.HomeUrl, home);
        Assert.True(WebTemplateParser.TryResolveAddressInput("hollow knight", out var search));
        Assert.Equal($"{WebTemplateParser.BaseUrl}/search/?q=hollow%20knight", search);
        Assert.True(WebTemplateParser.TryResolveAddressInput("tiermaker.com/create/abc-1", out var bare));
        Assert.Equal("https://tiermaker.com/create/abc-1", bare);
        Assert.True(WebTemplateParser.TryResolveAddressInput("http://tiermaker.com/categories/", out var full));
        Assert.Equal("https://tiermaker.com/categories/", full);
        Assert.False(WebTemplateParser.TryResolveAddressInput("https://example.com/foo", out _));
    }

    [Theory]
    [InlineData("http://tiermaker.com/images//a/b..png", "https://tiermaker.com/images//a/b..png")]
    [InlineData("//tiermaker.com/images/x.png", "https://tiermaker.com/images/x.png")]
    [InlineData("/images/y.png", "https://tiermaker.com/images/y.png")]
    [InlineData("https://tiermaker.com/images/../secret.png", null)]
    [InlineData("https://evil.example/a.png", null)]
    [InlineData("javascript:alert(1)", null)]
    public void ResolveUrl_ValidatesHostSchemeAndTraversal(string raw, string? expected) =>
        Assert.Equal(expected, WebTemplateParser.ResolveUrl(raw));

    [Theory]
    [InlineData("#ff7f7f", "#FF7F7F")]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("rgb(255, 127, 127)", "#FF7F7F")]
    [InlineData("rgba(18, 52, 86, 1)", "#123456")]
    public void TryParseCssColorToHex_Valid(string input, string expected) {
        Assert.True(WebTemplateParser.TryParseCssColorToHex(input, out var hex));
        Assert.Equal(expected, hex);
    }

    [Theory]
    [InlineData("")]
    [InlineData("transparent")]
    [InlineData("rgba(0, 0, 0, 0)")]
    [InlineData("not-a-color")]
    public void TryParseCssColorToHex_Invalid(string input) =>
        Assert.False(WebTemplateParser.TryParseCssColorToHex(input, out _));

    [Fact]
    public void ParseTemplatesV2AndExtractedPageJson_HandlesBothFormatsFallbackAndFiltering() {
        Assert.Equal(["https://tiermaker.com/images/chart/chart/z/a.png", "https://tiermaker.com/images/chart/chart/z/b.png"],
            WebTemplateParser.ParseTemplatesV2Json("""["z","a.png","b.png","a.png"]""", "/images/chart/chart/z"));
        Assert.Equal(["https://tiermaker.com/images//template_images/1.png", "https://tiermaker.com/images/template_images/2.png"],
            WebTemplateParser.ParseTemplatesV2Json("""["hsr",{"src":"https://tiermaker.com/images//template_images/1.png","id":"1"},{"src":"https://evil.example/x.png","id":"2"},{"src":"https://tiermaker.com/images/template_images/2.png","id":"3"}]""", "/images/fb"));

        const string json = """
            {"url":"https://tiermaker.com/create/zelda-37534","slug":"zelda-37534","title":"Zelda Bosses Tier List Maker","description":"Bosses","category":"Video Games",
             "coverImageUrl":"https://tiermaker.com/images/templates/tiermaker-icon.png","baseImagePath":"/images/chart/chart/zelda-37534","aspectHint":"square",
             "tiers":[{"name":"S","color":"rgb(255, 127, 127)"},{"name":"A","color":"rgba(0, 0, 0, 0)"}],
             "domImages":["https://tiermaker.com/images/chart/chart/zelda-37534/one.png","https://tiermaker.com/images/chart/chart/zelda-37534/extra.png","https://evil.example/t.png"],
             "templatesV2Json":"[\"zelda-37534\",\"one.png\",\"two.png\"]"}
            """;
        var d = WebTemplateParser.ParseExtractedPageJson(json);
        Assert.Equal(("zelda-37534", "Zelda Bosses", "Bosses", "Video Games", AspectRatioPreset.Square), (d.Slug, d.Title, d.Description, d.CategoryName, d.SuggestedAspectRatio));
        Assert.Null(d.CoverImageUrl);
        Assert.Equal([("S", "#FF7F7F"), ("A", WebImportPalettes.SourceDefault[1])], d.Tiers.Select(t => (t.Name, t.Color)).ToArray());
        Assert.Equal(["https://tiermaker.com/images/chart/chart/zelda-37534/one.png", "https://tiermaker.com/images/chart/chart/zelda-37534/two.png", "https://tiermaker.com/images/chart/chart/zelda-37534/extra.png"], d.ImageUrls);

        var domOnly = WebTemplateParser.ParseExtractedPageJson("""{"url":"https://tiermaker.com/create/hsr-1","ogTitle":"Create a Honkai Star Rail Tier List","aspectHint":"auto","tiers":[],"domImages":["https://tiermaker.com/images//a.png"],"templatesV2Json":""}""");
        Assert.Equal(("Honkai Star Rail", AspectRatioPreset.Auto, 6), (domOnly.Title, domOnly.SuggestedAspectRatio, domOnly.Tiers.Count));
        Assert.Equal(["https://tiermaker.com/images//a.png"], domOnly.ImageUrls);
    }

    [Theory]
    [InlineData("https://tiermaker.com/create/zelda-37534", false)]
    [InlineData("https://tiermaker.com/cdn-cgi/challenge-platform/scripts/jsd/main.js", false)]
    [InlineData("https://tiermaker.com/api/?type=templates-v2&id=x", false)]
    [InlineData("https://tiermaker.com/images/templates/a.png", false)]
    [InlineData("https://challenges.cloudflare.com/turnstile/v0/api.js", false)]
    [InlineData("https://cdn.jsdelivr.net/npm/vanilla-lazyload@11.0.6/dist/lazyload.min.js", false)]
    [InlineData("https://fonts.googleapis.com/css2?family=Inter", false)]
    [InlineData("data:image/png;base64,AAAA", false)]
    [InlineData("blob:https://tiermaker.com/123", false)]
    [InlineData("https://tiermaker.com/includes/tracker.php?id=x", true)]
    [InlineData("https://tiermaker.com/css/vendor/smartbanner.css", true)]
    [InlineData("https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js", true)]
    [InlineData("https://scripts.pubnation.com/tags/abc.js", true)]
    [InlineData("https://mowgoats.com/build/index.js", true)]
    [InlineData("https://www.googletagmanager.com/gtag/js?id=G-1", true)]
    [InlineData("https://fundingchoicesmessages.google.com/i/pub-1", true)]
    [InlineData("https://mojirater.com/includes/emojiPlugin.js", true)]
    [InlineData("https://pay.rev.cat/abc/", true)]
    [InlineData("https://triviacreator.com/images/logo.png", true)]
    public void AdBlocker_ShouldBlockResource_AllowlistAndFirstPartyTrackers(string url, bool expectBlocked) =>
        Assert.Equal(expectBlocked, WebAdBlocker.ShouldBlockResource(url));

    [Fact]
    public void AdBlocker_IsAllowedNavigation_AndCosmeticScript() {
        Assert.True(WebAdBlocker.IsAllowedNavigation("https://tiermaker.com/categories/"));
        Assert.True(WebAdBlocker.IsAllowedNavigation("https://challenges.cloudflare.com/turnstile"));
        Assert.True(WebAdBlocker.IsAllowedNavigation("about:blank"));
        Assert.False(WebAdBlocker.IsAllowedNavigation("https://pagead2.googlesyndication.com/click"));
        Assert.Contains("__ezSetAdBlock(true)", WebAdBlocker.BuildCosmeticInitScript(true));
        Assert.Contains("__ezSetAdBlock(false)", WebAdBlocker.BuildCosmeticInitScript(false));
    }

    [Fact]
    public async Task ClientAndImporter_CachesPreviewBytesDedupsPreservesOrderAndHandlesPartialFailures() {
        var hits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        using var http = new HttpClient(new StubHandler(req => {
            var u = req.RequestUri!.AbsoluteUri;
            lock (hits) hits[u] = hits.GetValueOrDefault(u) + 1;
            if (u.EndsWith("/one.png", StringComparison.Ordinal) || u.EndsWith("/dup.png", StringComparison.Ordinal)) return ByteResp(PngA, "image/png");
            if (u.EndsWith("/two.png", StringComparison.Ordinal)) return ByteResp(PngB, "image/png");
            if (u.EndsWith("/html.png", StringComparison.Ordinal)) return new(HttpStatusCode.OK) { Content = new StringContent("<html>err</html>", Encoding.UTF8, "text/html") };
            return new(HttpStatusCode.NotFound);
        }));

        var client = new WebImportClient(http);
        const string oneUrl = "https://tiermaker.com/images/t/one.png";
        Assert.NotNull(await client.DownloadImageAsync(oneUrl, "https://tiermaker.com/create/t", cacheBytes: true));
        Assert.Equal(1, hits[oneUrl]);

        var details = new WebTemplateDetails("t", "Sample", "Desc", "Games", "https://tiermaker.com/create/t", null, "/images/t", "", "", AspectRatioPreset.Square,
            [new() { Name = "Top", Color = "#FF7F7F" }, new() { Name = "Low", Color = "#FFBF7F" }],
            [oneUrl, "https://tiermaker.com/images/t/dup.png", "https://tiermaker.com/images/t/html.png", "https://tiermaker.com/images/t/missing.png", "https://tiermaker.com/images/t/two.png"]);

        var store = new AssetStore(Path.Combine(_tmp, "data")); await store.InitializeAsync();
        var res = await WebTemplateImporter.ImportTemplateAsync(client, store, details, new(UseMutedPalette: true, MaxParallelDownloads: 0));
        Assert.Equal(1, hits[oneUrl]); // Cached preview bytes reused without re-downloading.
        Assert.Equal((3, 2, 2), (res.ImportedImageCount, res.FailedImageCount, res.Warnings.Count));
        Assert.All(res.Template.StarterItems, i => Assert.Equal("", i.Label));
        Assert.Equal(res.Template.StarterItems[0].AssetId, res.Template.StarterItems[1].AssetId);
        Assert.NotEqual(res.Template.StarterItems[0].AssetId, res.Template.StarterItems[2].AssetId);
        Assert.Equal(res.Template.StarterItems[0].AssetId, res.Template.IconAssetId);
        Assert.Equal([WebImportPalettes.EzMuted[0], WebImportPalettes.EzMuted[1]], res.Template.Tiers.Select(t => t.Color).ToArray());

        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WebTemplateImporter.ImportTemplateAsync(client, store, details, ct: cts.Token));
    }

    [Theory]
    [InlineData("https://grids.fun/t/about-me-youtubers-dn1ye?list=youtube-creators", GridsFunTargetKind.Template, "about-me-youtubers-dn1ye", "youtube-creators", null)]
    [InlineData("https://grids.fun/tiers/smash-or-pass-deadlock-3bpu4", GridsFunTargetKind.Template, "smash-or-pass-deadlock-3bpu4", null, null)]
    [InlineData("https://grids.fun/p/danganronpa-favourites-snhc2", GridsFunTargetKind.Template, "danganronpa-favourites-snhc2", null, null)]
    [InlineData("https://grids.fun/a/video-game-likeness-6ja84", GridsFunTargetKind.Template, "video-game-likeness-6ja84", null, null)]
    [InlineData("https://grids.fun/c/mental-stability-spectrum-fmw1g", GridsFunTargetKind.Template, "mental-stability-spectrum-fmw1g", null, null)]
    [InlineData("https://grids.fun/r/top-50-anime-4sv54", GridsFunTargetKind.Template, "top-50-anime-4sv54", null, null)]
    [InlineData("https://grids.fun/top9/top-9-games-sia2t", GridsFunTargetKind.Template, "top-9-games-sia2t", null, null)]
    [InlineData("https://grids.fun/g/sample-group-1", GridsFunTargetKind.Template, "sample-group-1", null, null)]
    [InlineData("https://grids.fun/b/sample-bingo-1", GridsFunTargetKind.Template, "sample-bingo-1", null, null)]
    [InlineData("https://grids.fun/vs/sample-vs-1", GridsFunTargetKind.Template, "sample-vs-1", null, null)]
    [InlineData("https://grids.fun/u/civil_newt_312/4f81e558-ad0f-4565-a9ca-7882d008fe76", GridsFunTargetKind.UserGrid, "4f81e558-ad0f-4565-a9ca-7882d008fe76", null, "4f81e558-ad0f-4565-a9ca-7882d008fe76")]
    [InlineData("https://grids.fun/t/silver-palace-about-me-z8yn8?ug=4f81e558-ad0f-4565-a9ca-7882d008fe76", GridsFunTargetKind.UserGrid, "silver-palace-about-me-z8yn8", null, "4f81e558-ad0f-4565-a9ca-7882d008fe76")]
    public void CatalogSource_TryParseUrl_RecognizesAllRoutes(string url, GridsFunTargetKind kind, string idOrSlug, string? listSlug, string? ugId) {
        Assert.True(WebTemplateParser.TryParseGridsFunUrl(url, out var target));
        Assert.Equal((kind, idOrSlug, listSlug, ugId), (target.Kind, target.IdOrSlug, target.ListSlug, target.UserGridId));
        Assert.True(WebTemplateParser.IsImportableUrl(url, out var src, out var isFilled));
        Assert.Equal(WebSourceKind.GridsFun, src);
        Assert.Equal(kind == GridsFunTargetKind.UserGrid, isFilled);
    }

    [Theory]
    [InlineData("https://grids.fun/tiers/templates")]
    [InlineData("https://grids.fun/p/templates")]
    [InlineData("https://grids.fun/top9/templates")]
    [InlineData("https://grids.fun/category/anime")]
    [InlineData("https://grids.fun/")]
    [InlineData("https://api.grids.fun/templates/foo")]
    [InlineData("https://evil.example/t/foo")]
    public void CatalogSource_TryParseUrl_RejectsIndexAndUnsafePages(string url) =>
        Assert.False(WebTemplateParser.TryParseGridsFunUrl(url, out _));

    [Fact]
    public void CatalogSource_TryResolveAddressInput_RoutesSearchAndBareDomains() {
        Assert.True(WebTemplateParser.TryResolveAddressInput("", WebSourceKind.GridsFun, out var home));
        Assert.Equal("https://grids.fun/", home);
        Assert.True(WebTemplateParser.TryResolveAddressInput("hollow knight", WebSourceKind.GridsFun, out var search));
        Assert.Equal("https://grids.fun/search?q=hollow%20knight", search);
        Assert.True(WebTemplateParser.TryResolveAddressInput("grids.fun/tiers/foo-1", WebSourceKind.TierMaker, out var bare));
        Assert.Equal("https://grids.fun/tiers/foo-1", bare);
        Assert.True(WebTemplateParser.TryResolveAddressInput("https://tiermaker.com/create/zelda-1", WebSourceKind.GridsFun, out var cross));
        Assert.Equal("https://tiermaker.com/create/zelda-1", cross);
        Assert.True(WebTemplateParser.TryResolveAddressInput("/t/abc-1", WebSourceKind.GridsFun, out var rel));
        Assert.Equal("https://grids.fun/t/abc-1", rel);
        Assert.False(WebTemplateParser.TryResolveAddressInput("https://unsupported.example/x", WebSourceKind.GridsFun, out _));
    }

    [Fact]
    public void CatalogSource_ParseTemplateAndUserGrid_MapsLayoutsTiersAxesCompassAndPlacements() {
        // Pyramid template excludes pyramid-unplaced
        const string pyrTpl = """{"slug":"dangan-1","title":"Danganronpa","templateType":"pyramid","tierRows":[{"id":"pyramid-1","label":"Fav","color":"#e57368"},{"id":"pyramid-2","label":"Like","color":"#65b6e8"},{"id":"pyramid-unplaced","label":"Unplaced","color":"#868e96"}]}""";
        var pt = WebTemplateParser.ParseGridsFunTemplateJson(pyrTpl, "https://grids.fun/p/dangan-1", []);
        Assert.Equal(TierListLayout.Pyramid, pt.SuggestedLayout);
        Assert.Equal(["Fav", "Like"], pt.Tiers.Select(t => t.Name).ToArray());

        // Filled tier user-grid preserves placements and keeps unplaced sharedItems
        const string tierUg = """
            {"id":"ug-1","templateSlug":"t-1","title":"Filled Tier","templateType":"tier",
             "tierRows":[{"id":"r1","label":"S","color":"#e57368","itemIds":["i1"]},{"id":"r2","label":"A","color":"#65b6e8","itemIds":["i2"]}],
             "sharedItems":[{"listItemId":"i1","name":"One","picture":"https://d3k2yw6jm6619g.cloudfront.net/1.png"},{"listItemId":"i2","name":"Two","picture":"https://images.igdb.com/2.jpg"},{"listItemId":"i3","name":"Three","picture":"https://images.igdb.com/3.jpg"}]}
            """;
        var tu = WebTemplateParser.ParseGridsFunUserGridJson(tierUg, "https://grids.fun/u/bob/00000000-0000-0000-0000-000000000001");
        Assert.Equal(TierListLayout.Classic, tu.SuggestedLayout);
        Assert.True(tu.HasPlacements);
        Assert.Equal(3, tu.Items!.Count);
        Assert.Equal([(0, 0), (1, 1)], tu.TierPlacements!.Select(p => (p.TierIndex, p.ItemIndex)).ToArray());

        // Alignment user-grid splits column and row prompts and maps cells
        const string alignUg = """
            {"id":"ug-2","templateSlug":"a-1","title":"Align","templateType":"alignment","rows":2,"columns":2,
             "prompts":["Good","Bad","High","Low"],
             "sharedItems":[{"listItemId":"i1","name":"A","picture":"https://images.igdb.com/a.jpg"},null,null,{"listItemId":"i2","name":"B","picture":"https://images.igdb.com/b.jpg"}]}
            """;
        var au = WebTemplateParser.ParseGridsFunUserGridJson(alignUg, "https://grids.fun/u/bob/00000000-0000-0000-0000-000000000002");
        Assert.Equal(TierListLayout.AlignmentChart, au.SuggestedLayout);
        Assert.Equal(["Good", "Bad"], au.SuggestedLayoutOptions!.AlignmentColumns);
        Assert.Equal(["High", "Low"], au.SuggestedLayoutOptions.AlignmentRows);
        Assert.Equal([(0, 0), (3, 1)], au.TierPlacements!.Select(p => (p.TierIndex, p.ItemIndex)).ToArray());

        // Compass user-grid maps clockwise prompt order [top, right, bottom, left] and flips Y
        const string compUg = """
            {"id":"ug-3","templateSlug":"c-1","title":"Compass","templateType":"compass",
             "prompts":["Top","Right","Bottom","Left"],
             "placements":[{"listItemId":"i1","x":-100,"y":100},{"listItemId":"i2","x":100,"y":-100}],
             "sharedItems":[{"listItemId":"i1","name":"TL","picture":"https://images.igdb.com/tl.jpg"},{"listItemId":"i2","name":"BR","picture":"https://images.igdb.com/br.jpg"}]}
            """;
        var cu = WebTemplateParser.ParseGridsFunUserGridJson(compUg, "https://grids.fun/u/bob/00000000-0000-0000-0000-000000000003");
        Assert.Equal(TierListLayout.QuadrantChart, cu.SuggestedLayout);
        Assert.Equal(("Top", "Right", "Bottom", "Left"), (cu.SuggestedLayoutOptions!.QuadrantTopLabel, cu.SuggestedLayoutOptions.QuadrantRightLabel, cu.SuggestedLayoutOptions.QuadrantBottomLabel, cu.SuggestedLayoutOptions.QuadrantLeftLabel));
        Assert.Equal((0.0, 0.0), (cu.PlanePlacements![0].X, cu.PlanePlacements[0].Y));
        Assert.Equal((1.0, 1.0), (cu.PlanePlacements[1].X, cu.PlanePlacements[1].Y));

        // Ranking / Top 9 and Prompt grid allowing duplicate item across cells
        const string rankUg = """
            {"id":"ug-4","templateSlug":"r-1","title":"Top 9","templateType":"ranking","rankingSize":9,"rows":3,"columns":3,
             "prompts":["1","2","3","4","5","6","7","8","9"],
             "sharedItems":[{"listItemId":"i1","name":"First","picture":"https://images.igdb.com/f.jpg"},{"listItemId":"i2","name":"Second","picture":"https://images.igdb.com/s.jpg"}]}
            """;
        var ru = WebTemplateParser.ParseGridsFunUserGridJson(rankUg, "https://grids.fun/u/bob/00000000-0000-0000-0000-000000000004");
        Assert.Equal(TierListLayout.RankedList, ru.SuggestedLayout);
        Assert.Equal(9, ru.Tiers.Count);
        Assert.Equal([(0, 0), (1, 1)], ru.TierPlacements!.Select(p => (p.TierIndex, p.ItemIndex)).ToArray());

        const string promptUg = """
            {"id":"ug-5","templateSlug":"p-1","title":"About Me","templateType":"prompt","rows":1,"columns":2,
             "prompts":["Fav","Also Fav"],
             "sharedItems":[{"listItemId":"i1","name":"Dup","picture":"https://images.igdb.com/d.jpg"},{"listItemId":"i1","name":"Dup","picture":"https://images.igdb.com/d.jpg"}]}
            """;
        var pru = WebTemplateParser.ParseGridsFunUserGridJson(promptUg, "https://grids.fun/u/bob/00000000-0000-0000-0000-000000000005");
        Assert.Equal(TierListLayout.Grid, pru.SuggestedLayout);
        Assert.Equal(2, pru.Items!.Count);
        Assert.Equal([(0, 0), (1, 1)], pru.TierPlacements!.Select(p => (p.TierIndex, p.ItemIndex)).ToArray());
    }

    [Fact]
    public async Task CatalogSource_FetchAndImport_PaginatesCapsCatalogPreservesPlacementsAndGuardsSsrf() {
        var imgHits = 0;
        using var http = new HttpClient(new StubHandler(req => {
            var u = req.RequestUri!.AbsoluteUri;
            if (u.Contains("/templates/custom-tpl", StringComparison.Ordinal))
                return JsonResp("""{"slug":"custom-tpl","title":"Custom Tier","templateType":"tier","defaultListSlug":"my-list","tierRows":[{"id":"s","label":"S","color":"#e57368"}]}""");
            if (u.Contains("/items/lists?selected=my-list", StringComparison.Ordinal))
                return JsonResp("""{"lists":[{"slug":"my-list","name":"My List","isSearch":false,"itemCount":2,"snapshot":[{"picture":"https://d3k2yw6jm6619g.cloudfront.net/a.png"}]}]}""");
            if (u.Contains("/items?paginate=true&list=my-list&limit=100&cursor=p2", StringComparison.Ordinal))
                return JsonResp("""{"items":[{"id":"i2","name":"Item 2","picture":"https://images.igdb.com/b.png"}],"nextCursor":null}""");
            if (u.Contains("/items?paginate=true&list=my-list&limit=100", StringComparison.Ordinal))
                return JsonResp("""{"items":[{"id":"i1","name":"Item 1","picture":"https://d3k2yw6jm6619g.cloudfront.net/a.png"}],"nextCursor":"p2"}""");
            if (u.Contains("/templates/catalog-tpl", StringComparison.Ordinal))
                return JsonResp("""{"slug":"catalog-tpl","title":"Catalog","templateType":"tier","defaultListSlug":"games","tierRows":[{"id":"s","label":"S","color":"#e57368"}]}""");
            if (u.Contains("/items/lists?selected=games", StringComparison.Ordinal))
                return JsonResp("""{"lists":[{"slug":"games","name":"Games","isSearch":true,"itemCount":50000,"snapshot":[]}]}""");
            if (u.Contains("/items?paginate=true&list=games&limit=60", StringComparison.Ordinal))
                return JsonResp("""{"items":[{"id":"g1","name":"Game 1","picture":"https://images.igdb.com/g1.png"}],"nextCursor":"more"}""");
            if (u.Contains("/templates/empty-tpl", StringComparison.Ordinal))
                return JsonResp("""{"slug":"empty-tpl","title":"Empty Prompts","templateType":"prompt","rows":1,"columns":2,"prompts":["P1","P2"],"defaultListSlug":null}""");
            if (u.Contains("/user-grids/11111111-1111-1111-1111-111111111111", StringComparison.Ordinal))
                return JsonResp("""{"id":"11111111-1111-1111-1111-111111111111","title":"Filled","templateType":"tier","tierRows":[{"id":"s","label":"S","color":"#e57368","itemIds":["i1"]}],"sharedItems":[{"listItemId":"i1","name":"Alpha","picture":"https://d3k2yw6jm6619g.cloudfront.net/a.png"},{"listItemId":"i2","name":"Beta","picture":"https://images.igdb.com/b.png"}]}""");
            if (u.StartsWith("https://d3k2yw6jm6619g.cloudfront.net/", StringComparison.Ordinal) || u.StartsWith("https://images.igdb.com/", StringComparison.Ordinal)) {
                Interlocked.Increment(ref imgHits);
                return ByteResp(PngA, "image/png");
            }
            return new(HttpStatusCode.NotFound);
        }));

        var client = new WebImportClient(http);
        // Custom list follows nextCursor
        var custom = await client.FetchGridsFunDetailsAsync("https://grids.fun/tiers/custom-tpl");
        Assert.Equal(("Custom Tier", "My List", 2, null), (custom.Title, custom.CategoryName, custom.Items!.Count, custom.CatalogNote));

        // Search catalog fetches single capped page and sets CatalogNote
        var cat = await client.FetchGridsFunDetailsAsync("https://grids.fun/tiers/catalog-tpl");
        Assert.Single(cat.Items!);
        Assert.NotNull(cat.CatalogNote);
        Assert.Contains("50,000", cat.CatalogNote);

        // Structure-only 0-item template imports cleanly
        var empty = await client.FetchGridsFunDetailsAsync("https://grids.fun/t/empty-tpl");
        Assert.Empty(empty.Items!);
        var store = new AssetStore(Path.Combine(_tmp, "gf-data")); await store.InitializeAsync();
        var emptyRes = await WebTemplateImporter.ImportTemplateAsync(client, store, empty, new(Layout: TierListLayout.Grid));
        Assert.Equal(2, emptyRes.Template.Tiers.Count);

        // Filled user-grid preserves placements in ImportedDocument and labels when enabled
        var filled = await client.FetchGridsFunDetailsAsync("https://grids.fun/u/bob/11111111-1111-1111-1111-111111111111");
        var filledRes = await WebTemplateImporter.ImportTemplateAsync(client, store, filled, new(Layout: TierListLayout.Classic, IncludeItemLabels: true, PreservePlacements: true));
        Assert.NotNull(filledRes.ImportedDocument);
        Assert.Single(filledRes.ImportedDocument!.Tiers[0].ItemIds);
        Assert.Single(filledRes.ImportedDocument.UnrankedItemIds);
        Assert.Equal("Alpha", filledRes.ImportedDocument.Items[filledRes.ImportedDocument.Tiers[0].ItemIds[0]].Label);

        // SSRF guards reject loopback and IP literals
        Assert.Null(WebTemplateParser.ResolveGridsFunImageUrl("http://127.0.0.1/secret.png"));
        Assert.Null(WebTemplateParser.ResolveGridsFunImageUrl("https://localhost/a.png"));
        Assert.Null(WebTemplateParser.ResolveGridsFunImageUrl("http://169.254.169.254/latest/meta-data/"));
        Assert.Null(await client.DownloadImageAsync("http://127.0.0.1/secret.png", "https://grids.fun/"));
    }

    [Fact]
    public async Task CatalogSource_FetchDetails_IgnoresMismatchedListMetadata() {
        using var http = new HttpClient(new StubHandler(req => {
            var u = req.RequestUri!.AbsoluteUri;
            if (u.Contains("/templates/unlisted-tpl", StringComparison.Ordinal))
                return JsonResp("""{"slug":"unlisted-tpl","title":"Unlisted Custom","templateType":"tier","defaultListSlug":"unlisted-slug","tierRows":[{"id":"s","label":"S","color":"#e57368"}]}""");
            if (u.Contains("/items/lists?selected=unlisted-slug", StringComparison.Ordinal))
                return JsonResp("""{"lists":[{"slug":"anime","name":"Anime","isSearch":true,"itemCount":29899,"snapshot":[{"picture":"https://d3k2yw6jm6619g.cloudfront.net/wrong.png"}]}]}""");
            if (u.Contains("/items?paginate=true&list=unlisted-slug&limit=100&cursor=p2", StringComparison.Ordinal))
                return JsonResp("""{"items":[{"id":"u2","name":"Item 2","picture":"https://images.igdb.com/u2.png"}],"nextCursor":null}""");
            if (u.Contains("/items?paginate=true&list=unlisted-slug&limit=100", StringComparison.Ordinal))
                return JsonResp("""{"items":[{"id":"u1","name":"Item 1","picture":"https://d3k2yw6jm6619g.cloudfront.net/u1.png"}],"nextCursor":"p2"}""");
            return new(HttpStatusCode.NotFound);
        }));

        var client = new WebImportClient(http);
        var details = await client.FetchGridsFunDetailsAsync("https://grids.fun/tiers/unlisted-tpl");
        Assert.Equal("", details.CategoryName);
        Assert.Null(details.CoverImageUrl);
        Assert.Null(details.CatalogNote);
        Assert.Equal(2, details.Items!.Count);
    }

    [Theory]
    [InlineData("https://grids.fun/boot.js", "https://grids.fun/", false, true)]
    [InlineData("https://scripts.adthrive.com/tags.js", "https://grids.fun/", false, true)]
    [InlineData("https://www.googletagmanager.com/gtag/js?id=G-1", "https://grids.fun/", false, true)]
    [InlineData("https://plausible.io/js/script.tagged-events.js", "https://grids.fun/", false, true)]
    [InlineData("https://api.grids.fun/templates/foo", "https://grids.fun/t/foo", false, false)]
    [InlineData("https://d3k2yw6jm6619g.cloudfront.net/list-items/a.png", "https://grids.fun/t/foo", true, false)]
    [InlineData("https://images.igdb.com/igdb/image/upload/t_cover_big/co2lbd.jpg", "https://grids.fun/t/foo", true, false)]
    [InlineData("https://cdn.myanimelist.net/images/anime/1.jpg", "https://grids.fun/t/foo", true, false)]
    [InlineData("https://unknown-tracker.example/beacon.js", "https://grids.fun/t/foo", false, true)]
    public void AdBlocker_CatalogSource_BlocksAdsAndTrackersWhileAllowingApiAndCatalogImages(string url, string pageUrl, bool isImage, bool expectBlocked) =>
        Assert.Equal(expectBlocked, WebAdBlocker.ShouldBlockResource(url, pageUrl, isImage));

    private static HttpResponseMessage JsonResp(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage ByteResp(byte[] b, string mt) { var m = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) }; m.Content.Headers.ContentType = new(mt); return m; }
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(fn(req)); }
    }
}
