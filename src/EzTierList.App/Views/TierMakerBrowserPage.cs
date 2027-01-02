using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Windows.System;

namespace EzTierList.App.Views;

public sealed class TierMakerBrowserPage : Page {
    private const string HomeUrl = TierMakerParser.BaseUrl + "/";
    private const string CategoriesUrl = TierMakerParser.BaseUrl + "/categories/";
    private const string WebMessageType = "ez-tiermaker-extract";

    private readonly AppServices _svc = App.Services;
    private readonly Button _backBtn, _forwardBtn, _reloadBtn, _homeBtn, _categoriesBtn, _importBtn, _openExternalBtn;
    private readonly TextBox _addressBox;
    private readonly ProgressBar _loadingBar;
    private readonly WebView2 _webView;
    private readonly Grid _initOverlay, _errorOverlay;
    private readonly TextBlock _errorText;

    private CoreWebView2? _core;
    private bool _initialized, _disposed, _isExtracting, _addressHasFocus;
    private string _currentUrl = HomeUrl;
    private string? _pendingExtractId;
    private TaskCompletionSource<string>? _pendingExtractTcs;
    private TaskCompletionSource<bool>? _pendingNavTcs;
    private CancellationTokenSource? _extractCts;

    public TierMakerBrowserPage() {
        Background = ColorHelperEx.ToBrush("#00000000");

        _backBtn = Ui.IconBtn("\uE72B", () => { if (_core is not null && _webView?.CanGoBack == true) _webView.GoBack(); }, "Back");
        _forwardBtn = Ui.IconBtn("\uE72A", () => { if (_core is not null && _webView?.CanGoForward == true) _webView.GoForward(); }, "Forward");
        _reloadBtn = Ui.IconBtn("\uE72C", () => { if (_core is not null) _webView?.Reload(); }, "Reload");
        _homeBtn = Ui.IconBtn("\uE80F", () => NavigateTo(HomeUrl), "TierMaker Home");
        _categoriesBtn = Ui.Btn("Categories", () => NavigateTo(CategoriesUrl), "Browse TierMaker categories");

        _addressBox = new TextBox { PlaceholderText = "Search TierMaker or paste a tiermaker.com URL..." };
        _addressBox.GotFocus += (_, _) => { _addressHasFocus = true; _addressBox.SelectAll(); };
        _addressBox.LostFocus += (_, _) => _addressHasFocus = false;
        _addressBox.KeyDown += (_, e) => {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            HandleAddressSubmit();
        };

        _importBtn = Ui.Btn("Import This Template", () => OnImportCurrentTemplateAsync(), accent: true);
        _importBtn.IsEnabled = false;
        _openExternalBtn = Ui.IconBtn("\uE8A7", () => {
            if (Uri.TryCreate(_currentUrl, UriKind.Absolute, out var uri))
                _ = Launcher.LaunchUriAsync(uri);
        }, "Open in external browser");

        var navBar = Ui.Grid("Auto,*,Auto", colGap: 8, items: [
            (Ui.HStack(4, _backBtn, _forwardBtn, _reloadBtn, _homeBtn, _categoriesBtn), 0, 0),
            (_addressBox, 0, 1),
            (Ui.HStack(6, _importBtn, _openExternalBtn), 0, 2)
        ]);
        navBar.Padding = new(16, 10, 16, 8);

        _loadingBar = new ProgressBar { IsIndeterminate = true, Height = 3, Visibility = Visibility.Collapsed };

        _webView = new WebView2 { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        var webHost = new Grid();
        webHost.Children.Add(_webView);

        _initOverlay = new Grid {
            Children = {
                Ui.Stack(12,
                    new ProgressRing { IsActive = true, Width = 36, Height = 36 }.Align(HorizontalAlignment.Center),
                    Ui.Text("Starting TierMaker browser...", 13, opacity: 0.72, center: true))
                    .Align(HorizontalAlignment.Center, VerticalAlignment.Center)
            }
        };
        webHost.Children.Add(_initOverlay);

        _errorText = Ui.Text("", 13, wrap: true, center: true);
        _errorOverlay = new Grid {
            Visibility = Visibility.Collapsed,
            Children = {
                Ui.Border(Ui.Stack(12,
                    Ui.Icon("\uEA39", 28).Align(HorizontalAlignment.Center, opacity: 0.75),
                    Ui.Text("Built-in browser unavailable", 16, bold: true, center: true),
                    _errorText,
                    new HyperlinkButton {
                        Content = "Download Microsoft Edge WebView2 Runtime",
                        NavigateUri = new Uri("https://developer.microsoft.com/en-us/microsoft-edge/webview2/"),
                        HorizontalAlignment = HorizontalAlignment.Center
                    }
                ), "EzCardBorderStyle", new(28)).Align(HorizontalAlignment.Center, VerticalAlignment.Center)
            }
        };
        webHost.Children.Add(_errorOverlay);

        var browserCard = Ui.Border(webHost, "EzCardBorderStyle", radius: 8);
        browserCard.Margin = new(16, 0, 16, 16);

        Content = Ui.Grid(rows: "Auto,Auto,*", items: [(navBar, 0, 0), (_loadingBar, 1, 0), (browserCard, 2, 0)]);

        SyncChrome();
        Loaded += async (_, _) => await EnsureInitializedAsync();
        Unloaded += (_, _) => Cleanup();
    }

    private async Task EnsureInitializedAsync() {
        if (_initialized || _disposed) return;
        _initialized = true;

        try {
            var userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ez-tierlist", "webview2");
            Directory.CreateDirectory(userDataDir);

            var env = await CoreWebView2Environment.CreateWithOptionsAsync("", userDataDir, new CoreWebView2EnvironmentOptions());
            await _webView.EnsureCoreWebView2Async(env);
            if (_disposed) return;

            _core = _webView.CoreWebView2;
            _core.Settings.AreDefaultContextMenusEnabled = true;
            _core.Settings.IsStatusBarEnabled = false;
            ApplyThemeToWebView();

            _svc.ConfigChanged += OnConfigChanged;
            _core.NavigationStarting += OnNavigationStarting;
            _core.NavigationCompleted += OnNavigationCompleted;
            _core.SourceChanged += OnSourceChanged;
            _core.NewWindowRequested += OnNewWindowRequested;
            _core.WebMessageReceived += OnWebMessageReceived;

            _initOverlay.Visibility = Visibility.Collapsed;
            _core.Navigate(HomeUrl);
        }
        catch (Exception ex) {
            _initOverlay.Visibility = Visibility.Collapsed;
            _errorText.Text = $"Could not initialize Microsoft Edge WebView2 ({ex.Message}).";
            _errorOverlay.Visibility = Visibility.Visible;
        }
    }

    private void OnConfigChanged(object? sender, EventArgs e) =>
        DispatcherQueue.TryEnqueue(ApplyThemeToWebView);

    private void ApplyThemeToWebView() {
        if (_core?.Profile is not { } profile) return;
        profile.PreferredColorScheme = _svc.GetRequestedTheme() switch {
            ElementTheme.Dark => CoreWebView2PreferredColorScheme.Dark,
            ElementTheme.Light => CoreWebView2PreferredColorScheme.Light,
            _ => CoreWebView2PreferredColorScheme.Auto
        };
    }

    private void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args) {
        if (!IsAllowedBrowserNavigation(args.Uri)) {
            args.Cancel = true;
            return;
        }
        _loadingBar.Visibility = Visibility.Visible;
        SyncChrome();
    }

    private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args) {
        _loadingBar.Visibility = Visibility.Collapsed;
        _currentUrl = sender.Source ?? _currentUrl;
        SyncChrome();
        _pendingNavTcs?.TrySetResult(args.IsSuccess);
    }

    private void OnSourceChanged(CoreWebView2 sender, CoreWebView2SourceChangedEventArgs args) {
        _currentUrl = sender.Source ?? _currentUrl;
        SyncChrome();
    }

    private void OnNewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args) {
        args.Handled = true;
        if (Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) && TierMakerParser.IsAllowedTierMakerUri(uri))
            sender.Navigate(uri.AbsoluteUri);
    }

    private void OnWebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args) {
        if (!Uri.TryCreate(args.Source, UriKind.Absolute, out var src) || !TierMakerParser.IsAllowedTierMakerUri(src))
            return;

        try {
            var raw = args.TryGetWebMessageAsString();
            if (string.IsNullOrWhiteSpace(raw)) return;
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("type", out var tProp) || tProp.GetString() != WebMessageType) return;
            if (!root.TryGetProperty("requestId", out var idProp) || idProp.GetString() != _pendingExtractId) return;
            _pendingExtractTcs?.TrySetResult(raw);
        }
        catch { }
    }

    private void NavigateTo(string url) {
        if (_core is null) return;
        if (TierMakerParser.ResolveUrl(url) is { } resolved)
            _core.Navigate(resolved);
    }

    private void HandleAddressSubmit() {
        var input = _addressBox.Text.Trim();
        if (input.Length == 0) { NavigateTo(HomeUrl); return; }

        var looksLikeUrl = input.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || input.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || input.StartsWith('/')
            || input.StartsWith("tiermaker.com", StringComparison.OrdinalIgnoreCase)
            || input.StartsWith("www.tiermaker.com", StringComparison.OrdinalIgnoreCase);

        if (looksLikeUrl) {
            var candidate = input.StartsWith("tiermaker.com", StringComparison.OrdinalIgnoreCase)
                || input.StartsWith("www.tiermaker.com", StringComparison.OrdinalIgnoreCase)
                ? "https://" + input
                : input;
            if (TierMakerParser.ResolveUrl(candidate) is { } resolved) {
                NavigateTo(resolved);
                return;
            }
            _svc.Notify("TierMaker URLs only", "Please enter a tiermaker.com link or a search term.", InfoBarSeverity.Warning);
            return;
        }

        NavigateTo($"{TierMakerParser.BaseUrl}/search/?q={Uri.EscapeDataString(input)}");
    }

    private void SyncChrome() {
        _backBtn.IsEnabled = _core is not null && _webView.CanGoBack;
        _forwardBtn.IsEnabled = _core is not null && _webView.CanGoForward;
        _reloadBtn.IsEnabled = _core is not null;
        _homeBtn.IsEnabled = _core is not null;
        _categoriesBtn.IsEnabled = _core is not null;
        if (!_addressHasFocus) _addressBox.Text = _currentUrl;

        var onTemplate = TierMakerParser.TryExtractSlugFromInput(_currentUrl, out _, out _);
        _importBtn.IsEnabled = _core is not null && onTemplate && !_isExtracting;
        _importBtn.Content = _isExtracting ? "Extracting..." : "Import This Template";
        ToolTipService.SetToolTip(_importBtn, onTemplate
            ? "Import this TierMaker template into EzTierList"
            : "Navigate to any TierMaker template page (/create/...) to import it");
    }

    private async Task OnImportCurrentTemplateAsync() {
        if (_core is null || _isExtracting) return;
        _isExtracting = true;
        _extractCts?.Dispose();
        _extractCts = new(TimeSpan.FromSeconds(15));
        var ct = _extractCts.Token;
        SyncChrome();

        try {
            var rawMsg = await RunExtractionAsync(ct);
            using var msgDoc = JsonDocument.Parse(rawMsg);
            var root = msgDoc.RootElement;

            if (root.TryGetProperty("redirectToCreateUrl", out var redirProp) && redirProp.ValueKind == JsonValueKind.String) {
                var createUrl = TierMakerParser.ResolveUrl(redirProp.GetString());
                if (createUrl is null) throw new InvalidDataException("Could not locate the template's /create/ page.");
                await NavigateAndWaitAsync(createUrl, ct);
                rawMsg = await RunExtractionAsync(ct);
                using var msgDoc2 = JsonDocument.Parse(rawMsg);
                await OpenPreviewFromMessageAsync(msgDoc2.RootElement);
                return;
            }

            await OpenPreviewFromMessageAsync(root);
        }
        catch (OperationCanceledException) {
            if (!_disposed)
                _svc.Notify("Extraction timed out", "The TierMaker page took too long to respond. Wait for the page to finish loading and try again.", InfoBarSeverity.Warning);
        }
        catch (Exception ex) {
            if (!_disposed)
                _svc.Notify("Could not extract template", ex.Message, InfoBarSeverity.Error);
        }
        finally {
            _isExtracting = false;
            _pendingExtractId = null;
            _pendingExtractTcs = null;
            _pendingNavTcs = null;
            if (!_disposed) SyncChrome();
        }
    }

    private async Task OpenPreviewFromMessageAsync(JsonElement msgRoot) {
        if (!msgRoot.TryGetProperty("ok", out var okProp) || !okProp.GetBoolean()) {
            var err = msgRoot.TryGetProperty("error", out var ep) ? ep.GetString() : "Extraction failed.";
            throw new InvalidDataException(err ?? "Extraction failed.");
        }
        if (!msgRoot.TryGetProperty("payload", out var payloadProp) || payloadProp.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("The TierMaker page did not return template details.");

        var details = TierMakerParser.ParseExtractedPageJson(payloadProp.GetRawText());
        if (details.ImageUrls.Count == 0)
            throw new InvalidDataException("No starter images were found on this page yet. Wait for the images to load and try again.");

        await TierMakerImportDialog.ShowPreviewAndImportAsync(XamlRoot, _svc, details);
    }

    private async Task<string> RunExtractionAsync(CancellationToken ct) {
        var reqId = Guid.NewGuid().ToString("N");
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingExtractId = reqId;
        _pendingExtractTcs = tcs;

        var script = BuildExtractScript(reqId);
        await _core!.ExecuteScriptAsync(script);
        return await tcs.Task.WaitAsync(ct);
    }

    private async Task NavigateAndWaitAsync(string url, CancellationToken ct) {
        var navTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingNavTcs = navTcs;
        _core!.Navigate(url);
        await navTcs.Task.WaitAsync(ct);
        // Allow inline scripts to initialize before extraction.
        await Task.Delay(350, ct);
    }

    private static bool IsAllowedBrowserNavigation(string? rawUrl) {
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        if (rawUrl.Equals("about:blank", StringComparison.OrdinalIgnoreCase)
            || rawUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || rawUrl.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)) {
            return true;
        }
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri)) return false;
        return TierMakerParser.IsAllowedTierMakerUri(uri)
            || uri.Host.Equals("cloudflare.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".cloudflare.com", StringComparison.OrdinalIgnoreCase);
    }

    private void Cleanup() {
        if (_disposed) return;
        _disposed = true;
        _svc.ConfigChanged -= OnConfigChanged;
        _extractCts?.Cancel();
        _extractCts?.Dispose();
        _extractCts = null;
        _pendingExtractTcs?.TrySetCanceled();
        _pendingNavTcs?.TrySetCanceled();
        if (_core is not null) {
            _core.NavigationStarting -= OnNavigationStarting;
            _core.NavigationCompleted -= OnNavigationCompleted;
            _core.SourceChanged -= OnSourceChanged;
            _core.NewWindowRequested -= OnNewWindowRequested;
            _core.WebMessageReceived -= OnWebMessageReceived;
            _core = null;
        }
        try { _webView.Close(); } catch { }
    }

    private static string BuildExtractScript(string requestId) {
        var idJson = JsonSerializer.Serialize(requestId);
        return $$"""
        (async () => {
            const requestId = {{idJson}};
            const post = (obj) => window.chrome.webview.postMessage(JSON.stringify(obj));
            try {
                if (!document.querySelector('#tier-container')) {
                    const createLink = Array.from(document.querySelectorAll('a[href*="/create/"]'))
                        .map(a => a.getAttribute('href') || '')
                        .find(h => {
                            try {
                                const u = new URL(h, location.origin);
                                return /^\/create\/[^/?#]+/.test(u.pathname);
                            } catch { return false; }
                        });
                    if (createLink) {
                        post({ type: '{{WebMessageType}}', requestId, ok: true, redirectToCreateUrl: new URL(createLink, location.origin).href });
                        return;
                    }
                    post({ type: '{{WebMessageType}}', requestId, ok: false, error: 'Navigate to a TierMaker template page (/create/...) before importing.' });
                    return;
                }

                const meta = (key) => {
                    const el = document.querySelector(`meta[property="${key}"], meta[name="${key}"]`);
                    return el ? (el.getAttribute('content') || '') : '';
                };

                const title = (document.querySelector('h1')?.textContent || '').trim();
                const ogTitle = meta('og:title');
                const description = meta('description') || meta('og:description');
                const coverImageUrl = meta('og:image');

                let category = '';
                const bcLink = document.querySelector('#breadcrumbs a[href*="/categories/"]');
                if (bcLink) category = (bcLink.textContent || '').trim();
                if (!category) {
                    for (const s of document.querySelectorAll('script[type="application/ld+json"]')) {
                        try {
                            const j = JSON.parse(s.textContent || '{}');
                            if (j['@type'] === 'BreadcrumbList' && Array.isArray(j.itemListElement)) {
                                const first = j.itemListElement.find(x => x.position === 1);
                                if (first && first.name) { category = String(first.name).trim(); break; }
                            }
                        } catch {}
                    }
                }

                const tiers = Array.from(document.querySelectorAll('#tier-container .tier-row .label-holder')).map(el => ({
                    name: (el.querySelector('.label')?.textContent || el.textContent || '').trim(),
                    color: getComputedStyle(el).backgroundColor || ''
                }));

                let hasAutoWidth = false;
                let cssW = 0, cssH = 0;
                for (const st of document.querySelectorAll('style')) {
                    const txt = st.textContent || '';
                    if (!/\.character\b/i.test(txt)) continue;
                    const rules = txt.match(/\.character\b[^{]*\{[^}]*\}/gi) || [];
                    for (const r of rules) {
                        if (/width\s*:\s*auto/i.test(r)) hasAutoWidth = true;
                        const wm = r.match(/width\s*:\s*(\d+(?:\.\d+)?)px/i);
                        const hm = r.match(/height\s*:\s*(\d+(?:\.\d+)?)px/i);
                        if (wm) cssW = parseFloat(wm[1]);
                        if (hm) cssH = parseFloat(hm[1]);
                    }
                }
                let aspectHint = 'auto';
                if (!hasAutoWidth) {
                    let w = cssW, h = cssH;
                    if (!(w > 0 && h > 0)) {
                        const sample = document.querySelector('.character');
                        if (sample) {
                            const rect = sample.getBoundingClientRect();
                            if (rect.width > 0 && rect.height > 0) { w = rect.width; h = rect.height; }
                        }
                    }
                    if (w > 0 && h > 0) {
                        const ratio = w / h;
                        if (ratio >= 0.88 && ratio <= 1.12) aspectHint = 'square';
                        else if (ratio > 1.15) aspectHint = 'landscape';
                        else if (ratio < 0.85) aspectHint = 'portrait';
                    }
                }

                let baseImagePath = (typeof window.baseTierImagePath === 'string') ? window.baseTierImagePath : '';
                let dateLastEdited = (typeof window.dateLastEdited === 'string') ? window.dateLastEdited : '';
                let slug = '';
                let variation = '';
                for (const sc of document.querySelectorAll('script:not([src])')) {
                    const t = sc.textContent || '';
                    if (!baseImagePath) {
                        const bm = t.match(/baseTierImagePath\s*=\s*["']([^"']+)["']/i);
                        if (bm) baseImagePath = bm[1];
                    }
                    if (!dateLastEdited) {
                        const dm = t.match(/dateLastEdited\s*=\s*["']([^"']*)["']/i);
                        if (dm) dateLastEdited = dm[1];
                    }
                    if (!slug) {
                        const im = t.match(/tierSystem\.initList\(\s*["'][^"']*["']\s*,\s*["']([^"']+)["'](?:\s*,\s*["']([^"']*)["'])?\s*\)/i);
                        if (im) { slug = im[1]; variation = im[2] || ''; }
                    }
                }
                if (!slug) {
                    const pm = location.pathname.match(/^\/create\/([^/?#]+)/i);
                    if (pm) slug = decodeURIComponent(pm[1]);
                }

                const domImages = [];
                const seen = new Set();
                for (const el of document.querySelectorAll('#create-image-carousel .character, #tier-container .tier .character')) {
                    let src = el.querySelector('img.draggable-filler')?.getAttribute('src') || '';
                    if (!src) {
                        const bg = el.style?.backgroundImage || getComputedStyle(el).backgroundImage || '';
                        const bm = bg.match(/url\(\s*["']?([^"')]+)["']?\s*\)/i);
                        if (bm) src = bm[1];
                    }
                    if (!src || src.startsWith('data:')) continue;
                    try {
                        const abs = new URL(src, location.origin).href;
                        if (!seen.has(abs)) { seen.add(abs); domImages.push(abs); }
                    } catch {}
                }

                let templatesV2Json = '';
                if (slug) {
                    try {
                        const apiUrl = `/api/?type=templates-v2&id=${encodeURIComponent(slug)}&lastEdited=${encodeURIComponent(dateLastEdited)}&variation=${encodeURIComponent(variation)}`;
                        const resp = await fetch(apiUrl, { credentials: 'same-origin' });
                        if (resp.ok) templatesV2Json = await resp.text();
                    } catch {}
                }

                post({
                    type: '{{WebMessageType}}',
                    requestId,
                    ok: true,
                    payload: {
                        url: location.href,
                        slug,
                        title,
                        ogTitle,
                        description,
                        category,
                        coverImageUrl,
                        baseImagePath,
                        dateLastEdited,
                        variation,
                        aspectHint,
                        tiers,
                        domImages,
                        templatesV2Json
                    }
                });
            } catch (err) {
                post({ type: '{{WebMessageType}}', requestId, ok: false, error: String(err) });
            }
        })();
        """;
    }
}
