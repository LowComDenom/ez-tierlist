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

    private static HttpResponseMessage ByteResp(byte[] b, string mt) { var m = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) }; m.Content.Headers.ContentType = new(mt); return m; }
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(fn(req)); }
    }
}
