using System.Net;
using System.Text;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using EzTierList.Core.TierMaker;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class TierMakerTests : IDisposable {
    private static readonly byte[] PngBytesA = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03, 0x04];
    private static readonly byte[] PngBytesB = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x05, 0x06, 0x07, 0x08];
    private readonly string _tmp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ez-tm-{Guid.NewGuid():N}")).FullName;

    public void Dispose() {
        if (Directory.Exists(_tmp)) Directory.Delete(_tmp, true);
    }

    [Theory]
    [InlineData("/create/the-legend-of-zelda-3d-bosses-37534", "the-legend-of-zelda-3d-bosses-37534", null)]
    [InlineData("https://tiermaker.com/create/the-legend-of-zelda-3d-bosses-37534?sort=popular#top", "the-legend-of-zelda-3d-bosses-37534", null)]
    [InlineData("https://www.tiermaker.com/create/my-template-123/", "my-template-123", null)]
    [InlineData("https://tiermaker.com/categories/video-games/honkai-star-rail-characters-14-16187654", "honkai-star-rail-characters-14-16187654", "https://tiermaker.com/categories/video-games/honkai-star-rail-characters-14-16187654")]
    public void TryExtractSlugFromInput_AcceptsValidUrls(string input, string expectedSlug, string? expectedLanding) {
        Assert.True(TierMakerParser.TryExtractSlugFromInput(input, out var slug, out var landing));
        Assert.Equal(expectedSlug, slug);
        Assert.Equal(expectedLanding, landing);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/create")]
    [InlineData("/create/")]
    [InlineData("https://tiermaker.com/categories/video-games")]
    [InlineData("https://evil.com/create/fake-template-123")]
    [InlineData("not a url")]
    public void TryExtractSlugFromInput_RejectsInvalidOrUnsafeInputs(string input) {
        Assert.False(TierMakerParser.TryExtractSlugFromInput(input, out _, out _));
    }

    [Fact]
    public void ParseHomePage_ExtractsFeaturedCategoriesAndSections() {
        const string html = """
            <html><body>
            <h3>Featured Categories</h3>
            <div class="list-item"><a href="/categories/video-games"><div class="category-carousel-item"><img class="image lazy" data-src="/images/templates/vg.png"><div class="cat-header">Video Games</div></div></a></div>
            <div class="list-item"><a href="/categories/anime-and-manga"><div class="category-carousel-item"><img class="image lazy" data-src="/images/templates/am.jpg"><div class="cat-header">Anime &amp; Manga</div></div></a></div>
            <h3>Featured <a href='/categories/video-games'>Video Games</a> Templates</h3>
            <div class="outer-list-container"><div class="list-container">
              <div class='list-item'><a href='/create/zelda-bosses-37534'><div class='image-count-container'>50</div><div class='category-carousel-item'><img class='image' data-src='/images/templates/z.png' /><div class='cat-header'>Zelda Bosses &amp; More</div></div></a></div>
              <div class='list-item'><a href='/categories/video-games'><div class='category-carousel-item'><div class='cat-header'>See All Video Games Templates</div></div></a></div>
            </div></div>
            <h3>Featured <a href='/categories/anime-and-manga'>Anime &amp; Manga</a> Templates</h3>
            <div class="outer-list-container"><div class="list-container">
              <div class='list-item'><a href='/create/top-anime-123'><div class='image-count-container'>1,200</div><div class='category-carousel-item'><img class='image' data-src='/images/templates/a.jpg' /><div class='cat-header'>Top Anime</div></div></a></div>
            </div></div>
            </body></html>
            """;

        var home = TierMakerParser.ParseHomePage(html);
        Assert.Equal(2, home.FeaturedCategories.Count);
        Assert.Equal(("video-games", "Video Games", "https://tiermaker.com/images/templates/vg.png"), (home.FeaturedCategories[0].Slug, home.FeaturedCategories[0].Name, home.FeaturedCategories[0].ThumbnailUrl));
        Assert.Equal("Anime & Manga", home.FeaturedCategories[1].Name);

        Assert.Equal(2, home.Sections.Count);
        var vg = home.Sections[0];
        Assert.Single(vg.Templates);
        Assert.Equal(("zelda-bosses-37534", "Zelda Bosses & More", 50, "Video Games"), (vg.Templates[0].Slug, vg.Templates[0].Title, vg.Templates[0].ImageCount, vg.Templates[0].CategoryName));
        Assert.Equal(1200, home.Sections[1].Templates[0].ImageCount);
    }

    [Fact]
    public void ParseCategoriesIndex_DeduplicatesAndSortsAlphabetically() {
        const string html = """
            <div id="category-page" class="narrow">
              <div class='list-item'><a href='/categories/zelda'><div class='category-carousel-item'><img class='image lazy' data-src='/images/z.png'/><div class='cat-header'>Zelda</div></div></a></div>
              <div class='list-item'><a href='/categories/actors'><div class='category-carousel-item'><img class='image lazy' data-src='/images/a.jpg'/><div class='cat-header'>Actors &amp; Actresses</div></div></a></div>
              <div class='list-item'><a href='/categories/zelda'><div class='category-carousel-item'><img class='image lazy' data-src='/images/z2.png'/><div class='cat-header'>Zelda Duplicate</div></div></a></div>
            </div>
            """;

        var cats = TierMakerParser.ParseCategoriesIndex(html);
        Assert.Equal(2, cats.Count);
        Assert.Equal(["Actors & Actresses", "Zelda"], cats.Select(c => c.Name).ToArray());
    }

    [Fact]
    public void ParseTemplateCardsPage_HandlesCategorySearchAndEmptyPaginationQuirk() {
        const string categoryHtml = """
            <div id="category-page">
              <div class='list-item'><a href='/create'><div class='category-carousel-item'><div class='cat-header'>Create New Template</div></div></a></div>
              <div class='list-item'><a href='/create/1000-video-games-15303565'><div class='image-count-container'>1,493</div><div class='category-carousel-item'><img class='image lazy' data-src='/images/templates/15303565.png' /><div class='cat-header'>1000+ Video Games</div></div></a></div>
            </div>
            <div id="pagination"><a class="pagination" href="?page=1&sort=popular">< previous page</a><a class="pagination" href="?page=3&sort=popular">next page ></a> | <a class="pagination" href="?page=2292&sort=popular">last page</a></div>
            """;

        var catPage = TierMakerParser.ParseTemplateCardsPage(categoryHtml, currentPage: 2);
        Assert.Single(catPage.Templates);
        Assert.Equal(1493, catPage.Templates[0].ImageCount);
        Assert.Equal("https://tiermaker.com/images/templates/15303565.png", catPage.Templates[0].ThumbnailUrl);
        Assert.Equal((2, 2292, true, true), (catPage.Page, catPage.TotalPages, catPage.HasPreviousPage, catPage.HasNextPage));

        const string searchHtml = """
            <div id="category-page">
              <div class='list-item'><a href='/create/mainline-zelda-games-20102655'><div class='image-count-container'>21</div><div class='category-carousel-item' style='background-image: url(https://tiermaker.com/images/media/hero_images/2024/20102655/hero..png)'><div class='cat-header'>Mainline Zelda games</div></div></a></div>
            </div>
            <div id="pagination"><a class="pagination" href="?q=zelda&page=2">next page ></a></div>
            """;

        var searchPage = TierMakerParser.ParseTemplateCardsPage(searchHtml, currentPage: 1);
        Assert.Single(searchPage.Templates);
        Assert.Equal("https://tiermaker.com/images/media/hero_images/2024/20102655/hero..png", searchPage.Templates[0].ThumbnailUrl);
        Assert.Equal((1, false, true), (searchPage.Page, searchPage.HasPreviousPage, searchPage.HasNextPage));

        const string emptySearchHtml = """
            <div id="category-page">
              <div id="pagination"><a class="pagination" href="?q=xyzzy999&page=2">next page ></a></div>
            </div>
            """;

        var emptyPage = TierMakerParser.ParseTemplateCardsPage(emptySearchHtml, currentPage: 1);
        Assert.Empty(emptyPage.Templates);
        Assert.False(emptyPage.HasNextPage);
    }

    [Fact]
    public void ParseTemplatePage_ExtractsMetadataTiersAndAspectRatio() {
        const string squareHtml = """
            <html><head>
              <meta name="description" content="Rank the classic bosses"/>
              <meta property="og:image" content="https://tiermaker.com/images/templates/tiermaker-icon.png"/>
              <style>.character, .draggable { width: 80px; height: 80px; }</style>
            </head><body>
              <h1>The Legend of Zelda 3D Bosses Tier List Maker</h1>
              <div id="breadcrumbs"><a href="/categories/video-games">Video Games</a> / <a href="/categories/video-games/zelda-3d">Zelda</a></div>
              <div id="tier-container">
                <div class="tier-row"><div class="label-holder" contenteditable="true"><span class="label">GOD TIER</span></div></div>
                <div class="tier-row"><div class="label-holder" style="background-color:#123456" contenteditable="true"><span class="label">Mid Tier</span></div></div>
              </div>
              <div id="create-image-carousel"></div>
              <script>
                baseTierImagePath = "/images/chart/chart/the-legend-of-zelda-3d-bosses-37534";
                dateLastEdited = "2019-08-17 00:45:46";
                tierSystem.initList("", "the-legend-of-zelda-3d-bosses-37534", "");
              </script>
            </body></html>
            """;

        var details = TierMakerParser.ParseTemplatePage(squareHtml, "fallback");
        Assert.Equal("the-legend-of-zelda-3d-bosses-37534", details.Slug);
        Assert.Equal("The Legend of Zelda 3D Bosses", details.Title);
        Assert.Equal("Rank the classic bosses", details.Description);
        Assert.Equal("Video Games", details.CategoryName);
        Assert.Null(details.CoverImageUrl);
        Assert.Equal(AspectRatioPreset.Square, details.SuggestedAspectRatio);
        Assert.Equal("/images/chart/chart/the-legend-of-zelda-3d-bosses-37534", details.BaseImagePath);
        Assert.Equal("2019-08-17 00:45:46", details.DateLastEdited);
        Assert.Equal("", details.Variation);
        Assert.Equal(2, details.Tiers.Count);
        Assert.Equal(("GOD TIER", "#FF7F7F"), (details.Tiers[0].Name, details.Tiers[0].Color));
        Assert.Equal(("Mid Tier", "#123456"), (details.Tiers[1].Name, details.Tiers[1].Color));

        const string autoHtml = """
            <html><head>
              <meta property="og:image" content="https://tiermaker.com/images/templates/real-cover.png"/>
              <style>.character, .draggable { width: 80px; height: 80px; }</style>
              <style type="text/css">.character, .draggable, .draggable-filler { width: auto; height: 80px; display: inline-block; }</style>
            </head><body>
              <h1>Anime Openings Tier List Maker</h1>
              <script>
                baseTierImagePath = "/images/template_images/2022/16187654/anime-openings";
                dateLastEdited = "2026-09-02 19:27:11";
                tierSystem.initList("", "anime-openings", "3430469");
              </script>
            </body></html>
            """;

        var autoDetails = TierMakerParser.ParseTemplatePage(autoHtml, "anime-openings");
        Assert.Equal(AspectRatioPreset.Auto, autoDetails.SuggestedAspectRatio);
        Assert.Equal("https://tiermaker.com/images/templates/real-cover.png", autoDetails.CoverImageUrl);
        Assert.Equal("3430469", autoDetails.Variation);
    }

    [Fact]
    public void ParseTemplatesV2Json_SupportsStringArrayAndObjectArrayAndRejectsExternalHosts() {
        const string legacyJson = """["zelda-3d", "a.png", "b.png", "a.png"]""";
        var legacyUrls = TierMakerParser.ParseTemplatesV2Json(legacyJson, "/images/chart/chart/zelda-3d");
        Assert.Equal([
            "https://tiermaker.com/images/chart/chart/zelda-3d/a.png",
            "https://tiermaker.com/images/chart/chart/zelda-3d/b.png"
        ], legacyUrls);

        const string objectJson = """
            [
              "hsr",
              {"src":"https://tiermaker.com/images//template_images/2022/16187654/one.png","id":"1"},
              {"src":"https://evil.example/hack.png","id":"2"},
              {"src":"https://tiermaker.com/images/template_images/2022/16187654/two.png","id":"3"},
              {"src":"https://tiermaker.com/images/template_images/2022/16187654/two.png","id":"4"}
            ]
            """;
        var objUrls = TierMakerParser.ParseTemplatesV2Json(objectJson, "/images/fallback");
        Assert.Equal([
            "https://tiermaker.com/images//template_images/2022/16187654/one.png",
            "https://tiermaker.com/images/template_images/2022/16187654/two.png"
        ], objUrls);
    }

    [Fact]
    public async Task ClientAndImporter_EndToEnd_VerifiesRefererDedupOrderingFallbackPaletteAndErrors() {
        string? observedApiReferer = null;
        var handler = new StubHandler(req => {
            var url = req.RequestUri!.AbsoluteUri;
            if (url == "https://tiermaker.com/create/sample-slug-1") {
                return TextResponse("""
                    <html><head>
                      <meta name="description" content="Sample desc"/>
                      <meta property="og:image" content="https://tiermaker.com/images/templates/tiermaker-icon.png"/>
                      <style>.character { width: 80px; height: 80px; }</style>
                    </head><body>
                      <h1>Sample Pack Tier List Maker</h1>
                      <div id="breadcrumbs"><a href="/categories/games">Games</a></div>
                      <div id="tier-container">
                        <div class="tier-row"><div class="label-holder"><span class="label">Top</span></div></div>
                        <div class="tier-row"><div class="label-holder"><span class="label">Low</span></div></div>
                      </div>
                      <script>
                        baseTierImagePath = "/images/chart/chart/sample-slug-1";
                        dateLastEdited = "2025-01-01 00:00:00";
                        tierSystem.initList("", "sample-slug-1", "");
                      </script>
                    </body></html>
                    """);
            }
            if (url.StartsWith("https://tiermaker.com/api/?type=templates-v2&id=sample-slug-1", StringComparison.Ordinal)) {
                observedApiReferer = req.Headers.Referrer?.AbsoluteUri;
                return TextResponse("""["sample-slug-1","one.png","dup.png","broken-html.png","missing.png","two.png"]""", "application/json");
            }
            if (url.EndsWith("/one.png", StringComparison.Ordinal) || url.EndsWith("/dup.png", StringComparison.Ordinal))
                return ByteResponse(PngBytesA, "image/png");
            if (url.EndsWith("/two.png", StringComparison.Ordinal))
                return ByteResponse(PngBytesB, "image/png");
            if (url.EndsWith("/broken-html.png", StringComparison.Ordinal))
                return TextResponse("<!DOCTYPE html><html>error</html>", "text/html");
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        var client = new TierMakerClient(http);
        var details = await client.GetTemplateDetailsAsync("https://tiermaker.com/create/sample-slug-1");
        Assert.Equal("https://tiermaker.com/create/sample-slug-1", observedApiReferer);
        Assert.Equal(5, details.ImageUrls.Count);

        var store = new AssetStore(Path.Combine(_tmp, "data"));
        await store.InitializeAsync();
        var result = await TierMakerImporter.ImportTemplateAsync(
            client,
            store,
            details,
            new TierMakerImportOptions(UseMutedPalette: true));

        Assert.Equal(3, result.ImportedImageCount);
        Assert.Equal(2, result.FailedImageCount);
        Assert.Equal(2, result.Warnings.Count);

        var tpl = result.Template;
        Assert.Equal("Sample Pack", tpl.Name);
        Assert.Equal("Games", tpl.Category);
        Assert.Equal(AspectRatioPreset.Square, tpl.LayoutOptions.ItemAspectRatio);
        Assert.All(tpl.StarterItems, item => Assert.Equal("", item.Label));
        // First two items share identical PNG bytes and must deduplicate to the same AssetId.
        Assert.Equal(tpl.StarterItems[0].AssetId, tpl.StarterItems[1].AssetId);
        Assert.NotEqual(tpl.StarterItems[0].AssetId, tpl.StarterItems[2].AssetId);
        // Placeholder cover falls back to first imported starter item image.
        Assert.Equal(tpl.StarterItems[0].AssetId, tpl.IconAssetId);
        // Muted palette remapping applied.
        Assert.Equal(TierMakerPalettes.EzMuted[0], tpl.Tiers[0].Color);
        Assert.Equal(TierMakerPalettes.EzMuted[1], tpl.Tiers[1].Color);

        // Cancellation aborts promptly.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TierMakerImporter.ImportTemplateAsync(client, store, details, ct: cts.Token));
    }

    [Theory]
    [InlineData("#ff7f7f", "#FF7F7F")]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("rgb(255, 127, 127)", "#FF7F7F")]
    [InlineData("rgba(18, 52, 86, 1)", "#123456")]
    public void TryParseCssColorToHex_ParsesValidColors(string input, string expected) {
        Assert.True(TierMakerParser.TryParseCssColorToHex(input, out var hex));
        Assert.Equal(expected, hex);
    }

    [Theory]
    [InlineData("")]
    [InlineData("transparent")]
    [InlineData("rgba(0, 0, 0, 0)")]
    [InlineData("not-a-color")]
    public void TryParseCssColorToHex_RejectsInvalidOrTransparentColors(string input) {
        Assert.False(TierMakerParser.TryParseCssColorToHex(input, out _));
    }

    [Fact]
    public void ParseExtractedPageJson_ParsesApiAndDomFallbackAndRgbColors() {
        const string json = """
            {
              "url": "https://tiermaker.com/create/zelda-bosses-37534",
              "slug": "zelda-bosses-37534",
              "title": "Zelda Bosses Tier List Maker",
              "ogTitle": "Create a Zelda Bosses Tier List",
              "description": "Boss ranking",
              "category": "Video Games",
              "coverImageUrl": "https://tiermaker.com/images/templates/tiermaker-icon.png",
              "baseImagePath": "/images/chart/chart/zelda-bosses-37534",
              "dateLastEdited": "2019-08-17 00:45:46",
              "variation": "",
              "aspectHint": "square",
              "tiers": [
                { "name": "S", "color": "rgb(255, 127, 127)" },
                { "name": "A", "color": "rgba(0, 0, 0, 0)" }
              ],
              "domImages": [
                "https://tiermaker.com/images/chart/chart/zelda-bosses-37534/one.png",
                "https://tiermaker.com/images/chart/chart/zelda-bosses-37534/extra.png",
                "https://evil.example/tracker.png"
              ],
              "templatesV2Json": "[\"zelda-bosses-37534\",\"one.png\",\"two.png\"]"
            }
            """;

        var details = TierMakerParser.ParseExtractedPageJson(json);
        Assert.Equal("zelda-bosses-37534", details.Slug);
        Assert.Equal("Zelda Bosses", details.Title);
        Assert.Equal("Boss ranking", details.Description);
        Assert.Equal("Video Games", details.CategoryName);
        Assert.Null(details.CoverImageUrl);
        Assert.Equal(AspectRatioPreset.Square, details.SuggestedAspectRatio);
        Assert.Equal(("S", "#FF7F7F"), (details.Tiers[0].Name, details.Tiers[0].Color));
        Assert.Equal(("A", TierMakerPalettes.TierMaker[1]), (details.Tiers[1].Name, details.Tiers[1].Color));
        Assert.Equal([
            "https://tiermaker.com/images/chart/chart/zelda-bosses-37534/one.png",
            "https://tiermaker.com/images/chart/chart/zelda-bosses-37534/two.png",
            "https://tiermaker.com/images/chart/chart/zelda-bosses-37534/extra.png"
        ], details.ImageUrls);

        // Also test DOM-only fallback with { src, id } variation API format omitted.
        const string domOnlyJson = """
            {
              "url": "https://tiermaker.com/create/hsr-16187654",
              "title": "",
              "ogTitle": "Create a Honkai Star Rail Tier List",
              "aspectHint": "auto",
              "tiers": [],
              "domImages": ["https://tiermaker.com/images//template_images/2022/16187654/a.png"],
              "templatesV2Json": ""
            }
            """;
        var domDetails = TierMakerParser.ParseExtractedPageJson(domOnlyJson);
        Assert.Equal("Honkai Star Rail", domDetails.Title);
        Assert.Equal(AspectRatioPreset.Auto, domDetails.SuggestedAspectRatio);
        Assert.Equal(6, domDetails.Tiers.Count);
        Assert.Equal(["https://tiermaker.com/images//template_images/2022/16187654/a.png"], domDetails.ImageUrls);
    }

    private static HttpResponseMessage TextResponse(string content, string mediaType = "text/html") =>
        new(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, mediaType) };

    private static HttpResponseMessage ByteResponse(byte[] bytes, string mediaType) {
        var msg = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        msg.Content.Headers.ContentType = new(mediaType);
        return msg;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(responder(request));
        }
    }
}
