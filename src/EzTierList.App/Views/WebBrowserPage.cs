using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Windows.System;
using Windows.UI;

namespace EzTierList.App.Views;

public sealed class WebBrowserPage : Page, IDisposable {
    private const string MsgType = "ez-web-extract";
    private readonly AppServices _svc = App.Services;
    private readonly Button _backBtn, _fwdBtn, _reloadBtn, _homeBtn, _catsBtn, _adBlockBtn, _importBtn;
    private readonly TextBlock _adCountTxt = Ui.Text("", 11, opacity: 0.85).Align(v: VerticalAlignment.Center), _errTxt = Ui.Text("", 13, wrap: true, center: true);
    private readonly TextBox _addressBox = new() { PlaceholderText = "Search templates or paste a supported URL..." };
    private readonly ProgressBar _loadingBar = new() { IsIndeterminate = true, Height = 3, Visibility = Visibility.Collapsed };
    private readonly WebView2 _webView = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, DefaultBackgroundColor = Color.FromArgb(0, 0, 0, 0) };
    private readonly Grid _initOverlay, _errOverlay;

    private CoreWebView2? _core;
    private string? _cosmeticScriptId;
    private bool _initStarted, _disposed, _isExtracting, _isRedirecting, _addressFocused, _adBlockOn;
    private int _blockedCount;
    private string _currentUrl = WebTemplateParser.HomeUrl;
    private string? _pendingExtractId;
    private TaskCompletionSource<string>? _pendingExtractTcs;
    private TaskCompletionSource<bool>? _pendingNavTcs;
    private CancellationTokenSource? _extractCts;

    public WebBrowserPage() {
        Background = ColorHelperEx.ToBrush("#00000000");
        _adBlockOn = _svc.Config.Web.AdblockEnabled;
        _backBtn = Ui.IconBtn("\uE72B", () => { if (_core is not null && _webView.CanGoBack) _webView.GoBack(); }, "Back");
        _fwdBtn = Ui.IconBtn("\uE72A", () => { if (_core is not null && _webView.CanGoForward) _webView.GoForward(); }, "Forward");
        _reloadBtn = Ui.IconBtn("\uE72C", () => { if (_core is not null) _webView.Reload(); }, "Reload");
        _homeBtn = Ui.IconBtn("\uE80F", () => NavigateTo(WebTemplateParser.HomeUrl), "Home");
        _catsBtn = Ui.Btn("Categories", () => NavigateTo(WebTemplateParser.CategoriesUrl), "Browse categories");
        _adBlockBtn = Ui.Btn(Ui.HStack(5, Ui.Icon("\uEA18", 13), _adCountTxt), ToggleAdBlock, pad: new(8, 5, 8, 5));
        _importBtn = Ui.Btn("Import This Template", OnImportAsync, accent: true);
        var openExt = Ui.IconBtn("\uE8A7", () => { if (Uri.TryCreate(_currentUrl, UriKind.Absolute, out var u)) _ = Launcher.LaunchUriAsync(u); }, "Open in external browser");

        _addressBox.GotFocus += (_, _) => { _addressFocused = true; _addressBox.SelectAll(); };
        _addressBox.LostFocus += (_, _) => _addressFocused = false;
        _addressBox.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) { e.Handled = true; SubmitAddress(); } };

        var navBar = Ui.Grid("Auto,*,Auto", colGap: 8, items: [
            (Ui.HStack(4, _backBtn, _fwdBtn, _reloadBtn, _homeBtn, _catsBtn), 0, 0),
            (_addressBox, 0, 1),
            (Ui.HStack(6, _adBlockBtn, _importBtn, openExt), 0, 2)
        ]);
        navBar.Padding = new(16, 10, 16, 8);

        _initOverlay = new Grid { Children = { Ui.Stack(12, new ProgressRing { IsActive = true, Width = 36, Height = 36 }.Align(HorizontalAlignment.Center), Ui.Text("Starting built-in browser...", 13, opacity: 0.72, center: true)).Align(HorizontalAlignment.Center, VerticalAlignment.Center) } };
        _errOverlay = new Grid {
            Visibility = Visibility.Collapsed,
            Children = { Ui.Border(Ui.Stack(12, Ui.Icon("\uEA39", 28).Align(HorizontalAlignment.Center, opacity: 0.75), Ui.Text("Built-in browser unavailable", 16, bold: true, center: true), _errTxt,
                new HyperlinkButton { Content = "Download Microsoft Edge WebView2 Runtime", NavigateUri = new Uri("https://developer.microsoft.com/en-us/microsoft-edge/webview2/"), HorizontalAlignment = HorizontalAlignment.Center }), "EzCardBorderStyle", new(28)).Align(HorizontalAlignment.Center, VerticalAlignment.Center) }
        };

        var card = Ui.Border(new Grid { Children = { _webView, _initOverlay, _errOverlay } }, "EzCardBorderStyle", radius: 8);
        card.Margin = new(16, 0, 16, 16);
        Content = Ui.Grid(rows: "Auto,Auto,*", items: [(navBar, 0, 0), (_loadingBar, 1, 0), (card, 2, 0)]);

        SyncChrome();
        Loaded += async (_, _) => await InitAsync();
        Unloaded += (_, _) => { _extractCts?.Cancel(); _pendingExtractTcs?.TrySetCanceled(); _pendingNavTcs?.TrySetCanceled(); };
    }

    private async Task InitAsync() {
        if (_initStarted || _disposed) return;
        _initStarted = true;
        try {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ez-tierlist", "webview2");
            Directory.CreateDirectory(dir);
            var env = await CoreWebView2Environment.CreateWithOptionsAsync("", dir, new CoreWebView2EnvironmentOptions { EnableTrackingPrevention = true });
            await _webView.EnsureCoreWebView2Async(env);
            if (_disposed) { try { _webView.Close(); } catch { } return; }

            _core = _webView.CoreWebView2;
            _core.Settings.AreDefaultContextMenusEnabled = true;
            _core.Settings.IsStatusBarEnabled = false;
            ApplyTheme();
            _core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            _cosmeticScriptId = await _core.AddScriptToExecuteOnDocumentCreatedAsync(WebAdBlocker.BuildCosmeticInitScript(_adBlockOn));

            _svc.ConfigChanged += OnConfigChanged;
            _core.WebResourceRequested += OnWebResourceRequested;
            _core.NavigationStarting += OnNavStarting;
            _core.NavigationCompleted += OnNavCompleted;
            _core.SourceChanged += (s, _) => { _currentUrl = s.Source ?? _currentUrl; SyncChrome(); };
            _core.NewWindowRequested += (s, e) => { e.Handled = true; if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && WebTemplateParser.IsAllowedSourceUri(u)) s.Navigate(u.AbsoluteUri); };
            _core.WebMessageReceived += OnWebMessage;

            _initOverlay.Visibility = Visibility.Collapsed;
            _core.Navigate(WebTemplateParser.HomeUrl);
        }
        catch (Exception ex) {
            _initOverlay.Visibility = Visibility.Collapsed;
            _errTxt.Text = $"Could not initialize Microsoft Edge WebView2 ({ex.Message}).";
            _errOverlay.Visibility = Visibility.Visible;
        }
    }

    private void OnConfigChanged(object? s, EventArgs e) => DispatcherQueue.TryEnqueue(() => {
        ApplyTheme();
        var want = _svc.Config.Web.AdblockEnabled;
        if (_adBlockOn != want) _ = ApplyAdBlockStateAsync(want, persist: false);
    });
    private void ApplyTheme() {
        if (_core?.Profile is { } p) p.PreferredColorScheme = _svc.GetRequestedTheme() switch { ElementTheme.Dark => CoreWebView2PreferredColorScheme.Dark, ElementTheme.Light => CoreWebView2PreferredColorScheme.Light, _ => CoreWebView2PreferredColorScheme.Auto };
    }

    private void OnWebResourceRequested(CoreWebView2 s, CoreWebView2WebResourceRequestedEventArgs e) {
        if (!_adBlockOn || _core is null || !WebAdBlocker.ShouldBlockResource(e.Request.Uri)) return;
        e.Response = _core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "Content-Type: text/plain");
        _blockedCount++;
        _adCountTxt.Text = _blockedCount > 0 ? _blockedCount.ToString() : "";
        _adCountTxt.Visibility = Ui.Vis(_blockedCount > 0);
    }

    private void ToggleAdBlock() => _ = ApplyAdBlockStateAsync(!_adBlockOn, persist: true);

    private async Task ApplyAdBlockStateAsync(bool on, bool persist) {
        _adBlockOn = on; _blockedCount = 0; SyncChrome();
        if (persist) { _svc.Config.Web.AdblockEnabled = on; _svc.SaveConfig(); }
        if (_core is not null && !_disposed) {
            if (_cosmeticScriptId is not null) { try { _core.RemoveScriptToExecuteOnDocumentCreated(_cosmeticScriptId); } catch { } _cosmeticScriptId = null; }
            try { _cosmeticScriptId = await _core.AddScriptToExecuteOnDocumentCreatedAsync(WebAdBlocker.BuildCosmeticInitScript(on)); } catch { }
            try { await _core.ExecuteScriptAsync($"window.__ezSetAdBlock?.({(on ? "true" : "false")})"); } catch { }
            _webView.Reload();
        }
    }

    private void OnNavStarting(CoreWebView2 s, CoreWebView2NavigationStartingEventArgs e) {
        if (!WebAdBlocker.IsAllowedNavigation(e.Uri)) { e.Cancel = true; return; }
        if (!_isRedirecting) _pendingExtractTcs?.TrySetCanceled();
        _blockedCount = 0; _loadingBar.Visibility = Visibility.Visible; SyncChrome();
    }

    private void OnNavCompleted(CoreWebView2 s, CoreWebView2NavigationCompletedEventArgs e) {
        _loadingBar.Visibility = Visibility.Collapsed; _currentUrl = s.Source ?? _currentUrl; SyncChrome();
        _pendingNavTcs?.TrySetResult(e.IsSuccess);
    }

    private void OnWebMessage(CoreWebView2 s, CoreWebView2WebMessageReceivedEventArgs e) {
        if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var src) || !WebTemplateParser.IsAllowedSourceUri(src)) return;
        try {
            var raw = e.TryGetWebMessageAsString();
            if (string.IsNullOrWhiteSpace(raw)) return;
            using var doc = JsonDocument.Parse(raw);
            var r = doc.RootElement;
            if (r.ValueKind == JsonValueKind.Object && r.TryGetProperty("type", out var tp) && tp.GetString() == MsgType && r.TryGetProperty("requestId", out var ip) && ip.GetString() == _pendingExtractId)
                _pendingExtractTcs?.TrySetResult(raw);
        }
        catch { }
    }

    private void NavigateTo(string url) { if (_core is not null && WebTemplateParser.ResolveUrl(url) is { } r) _core.Navigate(r); }

    private void SubmitAddress() {
        if (WebTemplateParser.TryResolveAddressInput(_addressBox.Text, out var url)) NavigateTo(url);
        else _svc.Notify("Unsupported URL", "Please enter a supported template site link or a search term.", InfoBarSeverity.Warning);
    }

    private void SyncChrome() {
        var ready = _core is not null;
        _backBtn.IsEnabled = ready && _webView.CanGoBack; _fwdBtn.IsEnabled = ready && _webView.CanGoForward;
        _reloadBtn.IsEnabled = _homeBtn.IsEnabled = _catsBtn.IsEnabled = _adBlockBtn.IsEnabled = ready;
        _adBlockBtn.Opacity = _adBlockOn ? 1.0 : 0.55;
        _adCountTxt.Text = _adBlockOn && _blockedCount > 0 ? _blockedCount.ToString() : "";
        _adCountTxt.Visibility = Ui.Vis(_adBlockOn && _blockedCount > 0);
        ToolTipService.SetToolTip(_adBlockBtn, _adBlockOn ? $"Ad blocker ON ({_blockedCount} blocked on this page) — click to disable" : "Ad blocker OFF — click to enable");
        if (!_addressFocused) _addressBox.Text = _currentUrl;
        var onTpl = WebTemplateParser.TryExtractSlugFromInput(_currentUrl, out _);
        _importBtn.IsEnabled = ready && onTpl && !_isExtracting;
        _importBtn.Content = _isExtracting ? "Extracting..." : "Import This Template";
        ToolTipService.SetToolTip(_importBtn, onTpl ? "Import this template into EzTierList" : "Navigate to a template page to import it");
    }

    private async Task OnImportAsync() {
        if (_core is null || _isExtracting) return;
        _isExtracting = true; _extractCts?.Dispose(); _extractCts = new(TimeSpan.FromSeconds(15));
        var ct = _extractCts.Token; SyncChrome();
        try {
            using var d1 = JsonDocument.Parse(await RunExtractAsync(ct));
            var root = d1.RootElement;
            if (root.TryGetProperty("redirectToCreateUrl", out var rp) && rp.ValueKind == JsonValueKind.String) {
                var createUrl = WebTemplateParser.ResolveUrl(rp.GetString()) ?? throw new InvalidDataException("Could not locate a supported template page.");
                var navTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _isRedirecting = true; _pendingNavTcs = navTcs; _core.Navigate(createUrl);
                bool ok; try { ok = await navTcs.Task.WaitAsync(ct); } finally { _isRedirecting = false; }
                if (!ok) throw new InvalidOperationException("Failed to load the template page.");
                await Task.Delay(350, ct);
                using var d2 = JsonDocument.Parse(await RunExtractAsync(ct));
                await OpenPreviewAsync(d2.RootElement); return;
            }
            await OpenPreviewAsync(root);
        }
        catch (OperationCanceledException) { if (!_disposed) _svc.Notify("Extraction cancelled", "Wait for the page to finish loading and try again.", InfoBarSeverity.Warning); }
        catch (Exception ex) { if (!_disposed) _svc.Notify("Could not extract template", ex.Message, InfoBarSeverity.Error); }
        finally { _isExtracting = _isRedirecting = false; _pendingExtractId = null; _pendingExtractTcs = null; _pendingNavTcs = null; if (!_disposed) SyncChrome(); }
    }

    private async Task OpenPreviewAsync(JsonElement msg) {
        if (!msg.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) throw new InvalidDataException(msg.TryGetProperty("error", out var ep) ? ep.GetString() ?? "Extraction failed." : "Extraction failed.");
        if (!msg.TryGetProperty("payload", out var pl) || pl.ValueKind != JsonValueKind.Object) throw new InvalidDataException("The page did not return template details.");
        var details = WebTemplateParser.ParseExtractedPageJson(pl.GetRawText());
        if (details.ImageUrls.Count == 0) throw new InvalidDataException("No starter images were found on this page yet. Wait for the images to load and try again.");
        await WebImportDialog.ShowPreviewAndImportAsync(XamlRoot, _svc, details);
    }

    private async Task<string> RunExtractAsync(CancellationToken ct) {
        var reqId = Guid.NewGuid().ToString("N");
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingExtractId = reqId; _pendingExtractTcs = tcs;
        await _core!.ExecuteScriptAsync(WebTemplateParser.BuildExtractScript(reqId, MsgType));
        return await tcs.Task.WaitAsync(ct);
    }

    public void Dispose() {
        if (_disposed) return; _disposed = true;
        _svc.ConfigChanged -= OnConfigChanged;
        _extractCts?.Cancel(); _extractCts?.Dispose(); _extractCts = null;
        _pendingExtractTcs?.TrySetCanceled(); _pendingNavTcs?.TrySetCanceled();
        if (_core is not null) {
            _core.WebResourceRequested -= OnWebResourceRequested;
            _core.NavigationStarting -= OnNavStarting;
            _core.NavigationCompleted -= OnNavCompleted;
            _core.WebMessageReceived -= OnWebMessage;
            _core = null;
        }
        try { _webView.Close(); } catch { }
    }
}
