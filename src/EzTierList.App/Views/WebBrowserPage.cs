using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Windows.System;
using Windows.UI;

namespace EzTierList.App.Views;

public sealed class WebBrowserPage : Page, IDisposable {
    private const string MsgType = "ez-web-extract";
    private readonly AppServices _svc = App.Services;
    private readonly Button _backBtn, _fwdBtn, _reloadBtn, _homeBtn, _browseBtn, _adBlockBtn, _importBtn, _openExtBtn;
    private readonly ComboBox _sourceCombo;
    private readonly TextBlock _adCountTxt = Ui.Text("", 11, opacity: 0.85).Align(v: VerticalAlignment.Center), _errTxt = Ui.Text("", 13, wrap: true, center: true);
    private readonly TextBox _addressBox = new() { PlaceholderText = "Search templates or paste a supported URL..." };
    private readonly ProgressBar _loadingBar = new() { IsIndeterminate = true, Height = 3, Visibility = Visibility.Collapsed };
    private readonly WebView2 _webView = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, DefaultBackgroundColor = Color.FromArgb(0, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Grid _startPage, _initOverlay, _errOverlay;

    private CoreWebView2? _core;
    private Task<bool>? _initTask;
    private string? _cosmeticScriptId;
    private bool _disposed, _isExtracting, _isRedirecting, _addressFocused, _adBlockOn, _onStartPage = true, _syncingSource;
    private int _blockedCount, _navSeq;
    private WebSourceKind _activeSource = WebSourceKind.GridsFun;
    private string _currentUrl = "";
    private string? _pendingExtractId;
    private TaskCompletionSource<string>? _pendingExtractTcs;
    private TaskCompletionSource<bool>? _pendingNavTcs;
    private CancellationTokenSource? _extractCts;

    public WebBrowserPage() {
        Background = ColorHelperEx.ToBrush("#00000000");
        _adBlockOn = _svc.Config.Web.AdblockEnabled;
        _svc.ConfigChanged += OnConfigChanged;
        _backBtn = Ui.IconBtn("\uE72B", () => { if (_core is not null && !_onStartPage && _webView.CanGoBack) _webView.GoBack(); }, "Back");
        _fwdBtn = Ui.IconBtn("\uE72A", () => { if (_core is not null && !_onStartPage && _webView.CanGoForward) _webView.GoForward(); }, "Forward");
        _reloadBtn = Ui.IconBtn("\uE72C", () => { if (_core is not null && !_onStartPage) _webView.Reload(); }, "Reload");
        _homeBtn = Ui.IconBtn("\uE80F", ShowStartPage, "Start page");
        _browseBtn = Ui.Btn("Browse", () => { _ = NavigateExternalAsync(WebSources.Get(_activeSource).BrowseUrl); }, "Browse templates on selected source");

        _sourceCombo = new ComboBox { Width = 148 };
        _sourceCombo.Items.Add("Start page");
        foreach (var src in WebSources.All) _sourceCombo.Items.Add(src.Domain);
        _sourceCombo.SelectedIndex = 0;
        _sourceCombo.SelectionChanged += (_, _) => {
            if (_syncingSource) return;
            var idx = _sourceCombo.SelectedIndex;
            if (idx <= 0) { ShowStartPage(); return; }
            var picked = WebSources.All[Math.Clamp(idx - 1, 0, WebSources.All.Count - 1)];
            _activeSource = picked.Kind;
            _ = NavigateExternalAsync(picked.HomeUrl);
        };

        _adBlockBtn = Ui.Btn(Ui.HStack(5, Ui.Icon("\uEA18", 13), _adCountTxt), ToggleAdBlock, pad: new(8, 5, 8, 5));
        _importBtn = Ui.Btn("Import This Template", OnImportAsync, accent: true);
        _openExtBtn = Ui.IconBtn("\uE8A7", () => { if (Uri.TryCreate(_currentUrl, UriKind.Absolute, out var u)) _ = Launcher.LaunchUriAsync(u); }, "Open in external browser");

        _addressBox.GotFocus += (_, _) => { _addressFocused = true; _addressBox.SelectAll(); };
        _addressBox.LostFocus += (_, _) => _addressFocused = false;
        _addressBox.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) { e.Handled = true; SubmitAddress(); } };

        var navBar = Ui.Grid("Auto,*,Auto", colGap: 8, items: [
            (Ui.HStack(4, _backBtn, _fwdBtn, _reloadBtn, _homeBtn, _sourceCombo, _browseBtn), 0, 0),
            (_addressBox, 0, 1),
            (Ui.HStack(6, _adBlockBtn, _importBtn, _openExtBtn), 0, 2)
        ]);
        navBar.Padding = new(16, 10, 16, 8);

        // Start Page with supported source cards
        var sourceCards = new Grid { ColumnSpacing = 14 };
        for (var i = 0; i < WebSources.All.Count; i++) {
            sourceCards.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            var src = WebSources.All[i];
            var cardContent = Ui.Grid(rows: "Auto,*,Auto", rowGap: 10, items: [
                (Ui.HStack(8, Ui.Icon("\uE774", 16).Align(v: VerticalAlignment.Center, opacity: 0.78), Ui.Text(src.Domain, 16, bold: true).Align(v: VerticalAlignment.Center)), 0, 0),
                (Ui.Text(src.Description, 13, opacity: 0.72, wrap: true), 1, 0),
                (Ui.Btn("Open", () => { _activeSource = src.Kind; _ = NavigateExternalAsync(src.HomeUrl); }, accent: true, stretch: true), 2, 0)
            ]);
            var srcCard = Ui.Border(cardContent, "EzSecondaryCardBorderStyle", new(18));
            srcCard.MinHeight = 148;
            Grid.SetColumn(srcCard, i);
            sourceCards.Children.Add(srcCard);
        }
        var startStack = Ui.Stack(18,
            Ui.Stack(6,
                Ui.Icon("\uE774", 32).Align(HorizontalAlignment.Center, opacity: 0.72),
                Ui.Text("Import from Web", 22, bold: true, center: true),
                Ui.Text("Choose an external source to browse, or paste a supported URL in the address bar.", 13, opacity: 0.68, wrap: true, center: true)),
            sourceCards);
        startStack.MaxWidth = 600;
        _startPage = new Grid { Padding = new(28), Children = { startStack.Align(HorizontalAlignment.Center, VerticalAlignment.Center) } };

        _initOverlay = new Grid {
            Visibility = Visibility.Collapsed,
            Children = { Ui.Stack(12, new ProgressRing { IsActive = true, Width = 36, Height = 36 }.Align(HorizontalAlignment.Center), Ui.Text("Starting built-in browser...", 13, opacity: 0.72, center: true)).Align(HorizontalAlignment.Center, VerticalAlignment.Center) }
        };
        _errOverlay = new Grid {
            Visibility = Visibility.Collapsed,
            Children = { Ui.Border(Ui.Stack(12, Ui.Icon("\uEA39", 28).Align(HorizontalAlignment.Center, opacity: 0.75), Ui.Text("Built-in browser unavailable", 16, bold: true, center: true), _errTxt,
                new HyperlinkButton { Content = "Download Microsoft Edge WebView2 Runtime", NavigateUri = new Uri("https://developer.microsoft.com/en-us/microsoft-edge/webview2/"), HorizontalAlignment = HorizontalAlignment.Center }), "EzCardBorderStyle", new(28)).Align(HorizontalAlignment.Center, VerticalAlignment.Center) }
        };

        var card = Ui.Border(new Grid { Children = { _webView, _startPage, _initOverlay, _errOverlay } }, "EzCardBorderStyle", radius: 8);
        card.Margin = new(16, 0, 16, 16);
        Content = Ui.Grid(rows: "Auto,Auto,*", items: [(navBar, 0, 0), (_loadingBar, 1, 0), (card, 2, 0)]);

        SyncChrome();
        Unloaded += (_, _) => { _extractCts?.Cancel(); _pendingExtractTcs?.TrySetCanceled(); _pendingNavTcs?.TrySetCanceled(); };
    }

    private void ShowStartPage() {
        _navSeq++;
        _onStartPage = true; _currentUrl = ""; _blockedCount = 0;
        _webView.Visibility = Visibility.Collapsed;
        _errOverlay.Visibility = Visibility.Collapsed;
        _initOverlay.Visibility = Visibility.Collapsed;
        _startPage.Visibility = Visibility.Visible;
        _loadingBar.Visibility = Visibility.Collapsed;
        SyncChrome();
    }

    private Task<bool> EnsureInitializedAsync() {
        if (_core is not null) return Task.FromResult(true);
        if (_disposed) return Task.FromResult(false);
        return _initTask ??= InitCoreAsync();
    }

    private async Task<bool> InitCoreAsync() {
        _startPage.Visibility = Visibility.Collapsed;
        _errOverlay.Visibility = Visibility.Collapsed;
        _initOverlay.Visibility = Visibility.Visible;
        try {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ez-tierlist", "webview2");
            Directory.CreateDirectory(dir);
            var env = await CoreWebView2Environment.CreateWithOptionsAsync("", dir, new CoreWebView2EnvironmentOptions { EnableTrackingPrevention = true });
            await _webView.EnsureCoreWebView2Async(env);
            if (_disposed) { try { _webView.Close(); } catch { } return false; }

            _core = _webView.CoreWebView2;
            _core.Settings.AreDefaultContextMenusEnabled = true;
            _core.Settings.IsStatusBarEnabled = false;
            ApplyTheme();
            _core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            _cosmeticScriptId = await _core.AddScriptToExecuteOnDocumentCreatedAsync(WebAdBlocker.BuildCosmeticInitScript(_adBlockOn));

            _core.WebResourceRequested += OnWebResourceRequested;
            _core.NavigationStarting += OnNavStarting;
            _core.NavigationCompleted += OnNavCompleted;
            _core.SourceChanged += OnSourceChanged;
            _core.HistoryChanged += OnHistoryChanged;
            _core.NewWindowRequested += OnNewWindowRequested;
            _core.WebMessageReceived += OnWebMessage;

            _initOverlay.Visibility = Visibility.Collapsed;
            return true;
        }
        catch (Exception ex) {
            _initTask = null;
            _initOverlay.Visibility = Visibility.Collapsed;
            _errTxt.Text = $"Could not initialize Microsoft Edge WebView2 ({ex.Message}).";
            if (!_disposed && !_onStartPage) _errOverlay.Visibility = Visibility.Visible;
            return false;
        }
    }

    private void OnSourceChanged(CoreWebView2 s, CoreWebView2SourceChangedEventArgs e) { if (!_onStartPage) { _currentUrl = s.Source ?? _currentUrl; SyncChrome(); } }
    private void OnHistoryChanged(CoreWebView2 s, object e) { if (!_onStartPage) { _currentUrl = s.Source ?? _currentUrl; SyncChrome(); } }
    private void OnNewWindowRequested(CoreWebView2 s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && WebTemplateParser.IsAllowedSourceUri(u)) s.Navigate(u.AbsoluteUri); }

    private void OnConfigChanged(object? s, EventArgs e) => DispatcherQueue.TryEnqueue(() => {
        ApplyTheme();
        var want = _svc.Config.Web.AdblockEnabled;
        if (_adBlockOn != want) _ = ApplyAdBlockStateAsync(want, persist: false);
    });
    private void ApplyTheme() {
        if (_core?.Profile is { } p) p.PreferredColorScheme = _svc.GetRequestedTheme() switch { ElementTheme.Dark => CoreWebView2PreferredColorScheme.Dark, ElementTheme.Light => CoreWebView2PreferredColorScheme.Light, _ => CoreWebView2PreferredColorScheme.Auto };
    }

    private void OnWebResourceRequested(CoreWebView2 s, CoreWebView2WebResourceRequestedEventArgs e) {
        if (!_adBlockOn || _core is null) return;
        var pageUrl = !string.IsNullOrWhiteSpace(_currentUrl) ? _currentUrl : _core.Source;
        var isImage = e.ResourceContext == CoreWebView2WebResourceContext.Image;
        if (!WebAdBlocker.ShouldBlockResource(e.Request.Uri, pageUrl, isImage)) return;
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
            if (!_onStartPage) _webView.Reload();
        }
    }

    private void OnNavStarting(CoreWebView2 s, CoreWebView2NavigationStartingEventArgs e) {
        if (!WebAdBlocker.IsAllowedNavigation(e.Uri)) { e.Cancel = true; return; }
        if (!_isRedirecting) _pendingExtractTcs?.TrySetCanceled();
        _blockedCount = 0; _currentUrl = e.Uri ?? _currentUrl; _loadingBar.Visibility = Visibility.Visible; SyncChrome();
    }

    private void OnNavCompleted(CoreWebView2 s, CoreWebView2NavigationCompletedEventArgs e) {
        _loadingBar.Visibility = Visibility.Collapsed;
        if (!_onStartPage) _currentUrl = s.Source ?? _currentUrl;
        SyncChrome();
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

    private async Task NavigateExternalAsync(string url) {
        if (WebTemplateParser.ResolveUrl(url) is not { } resolved) return;
        if (WebTemplateParser.TryDetectSource(resolved, out var src)) _activeSource = src;
        var seq = ++_navSeq;
        _onStartPage = false; _currentUrl = resolved; _blockedCount = 0;
        _startPage.Visibility = Visibility.Collapsed;
        _errOverlay.Visibility = Visibility.Collapsed;
        SyncChrome();
        if (!await EnsureInitializedAsync() || _core is null || _disposed || _onStartPage || seq != _navSeq) return;
        _webView.Visibility = Visibility.Visible;
        _core.Navigate(resolved);
        SyncChrome();
    }

    private void SubmitAddress() {
        var raw = _addressBox.Text;
        if (string.IsNullOrWhiteSpace(raw)) { ShowStartPage(); return; }
        if (WebTemplateParser.TryResolveAddressInput(raw, _activeSource, out var url)) _ = NavigateExternalAsync(url);
        else _svc.Notify("Unsupported URL", "Please enter a supported template site link or a search term.", InfoBarSeverity.Warning);
    }

    private void SyncChrome() {
        var ready = _core is not null && !_onStartPage;
        _backBtn.IsEnabled = ready && _webView.CanGoBack; _fwdBtn.IsEnabled = ready && _webView.CanGoForward;
        _reloadBtn.IsEnabled = _openExtBtn.IsEnabled = ready;
        _browseBtn.IsEnabled = !_onStartPage;
        _adBlockBtn.IsEnabled = true;
        _adBlockBtn.Opacity = _adBlockOn ? 1.0 : 0.55;
        _adCountTxt.Text = _adBlockOn && _blockedCount > 0 ? _blockedCount.ToString() : "";
        _adCountTxt.Visibility = Ui.Vis(_adBlockOn && _blockedCount > 0);
        ToolTipService.SetToolTip(_adBlockBtn, _adBlockOn ? $"Ad blocker ON ({_blockedCount} blocked on this page) — click to disable" : "Ad blocker OFF — click to enable");

        if (!_onStartPage && WebTemplateParser.TryDetectSource(_currentUrl, out var src)) _activeSource = src;
        _syncingSource = true;
        try {
            var targetIdx = _onStartPage ? 0 : 1 + GetSourceIndex(_activeSource);
            if (_sourceCombo.SelectedIndex != targetIdx) _sourceCombo.SelectedIndex = targetIdx;
        }
        finally { _syncingSource = false; }

        if (!_addressFocused) _addressBox.Text = _onStartPage ? "" : _currentUrl;
        var isFilledList = false;
        var importable = !_onStartPage && WebTemplateParser.IsImportableUrl(_currentUrl, out _, out isFilledList);
        _importBtn.IsEnabled = ready && importable && !_isExtracting;
        _importBtn.Content = _isExtracting ? "Extracting..." : (isFilledList ? "Import This List" : "Import This Template");
        ToolTipService.SetToolTip(_importBtn, importable ? (isFilledList ? "Import this filled list into EzTierList" : "Import this template into EzTierList") : "Navigate to a template or list page to import it");
    }

    private async Task OnImportAsync() {
        if (_core is null || _onStartPage || _isExtracting) return;
        if (!WebTemplateParser.IsImportableUrl(_currentUrl, out var importSrc, out _)) return;
        _isExtracting = true; _extractCts?.Dispose(); _extractCts = new(TimeSpan.FromSeconds(25));
        var ct = _extractCts.Token; SyncChrome();
        try {
            if (importSrc == WebSourceKind.GridsFun) {
                var details = await _svc.WebImport.FetchGridsFunDetailsAsync(_currentUrl, ct);
                if (_disposed || XamlRoot is null || ct.IsCancellationRequested) return;
                await WebImportDialog.ShowPreviewAndImportAsync(XamlRoot, _svc, details);
                return;
            }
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
                await OpenPreviewAsync(d2.RootElement, ct); return;
            }
            await OpenPreviewAsync(root, ct);
        }
        catch (OperationCanceledException) { if (!_disposed) _svc.Notify("Extraction cancelled", "Wait for the page to finish loading and try again.", InfoBarSeverity.Warning); }
        catch (Exception ex) { if (!_disposed) _svc.Notify("Could not extract template", ex.Message, InfoBarSeverity.Error); }
        finally { _isExtracting = _isRedirecting = false; _pendingExtractId = null; _pendingExtractTcs = null; _pendingNavTcs = null; if (!_disposed) SyncChrome(); }
    }

    private async Task OpenPreviewAsync(JsonElement msg, CancellationToken ct) {
        if (!msg.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) throw new InvalidDataException(msg.TryGetProperty("error", out var ep) ? ep.GetString() ?? "Extraction failed." : "Extraction failed.");
        if (!msg.TryGetProperty("payload", out var pl) || pl.ValueKind != JsonValueKind.Object) throw new InvalidDataException("The page did not return template details.");
        var details = WebTemplateParser.ParseExtractedPageJson(pl.GetRawText());
        if (details.ImageUrls.Count == 0) throw new InvalidDataException("No starter images were found on this page yet. Wait for the images to load and try again.");
        if (_disposed || XamlRoot is null || ct.IsCancellationRequested) return;
        await WebImportDialog.ShowPreviewAndImportAsync(XamlRoot, _svc, details);
    }

    private static int GetSourceIndex(WebSourceKind kind) {
        for (var i = 0; i < WebSources.All.Count; i++)
            if (WebSources.All[i].Kind == kind) return i;
        return 0;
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
            _core.SourceChanged -= OnSourceChanged;
            _core.HistoryChanged -= OnHistoryChanged;
            _core.NewWindowRequested -= OnNewWindowRequested;
            _core.WebMessageReceived -= OnWebMessage;
            _core = null;
        }
        try { _webView.Close(); } catch { }
    }
}
