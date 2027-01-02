using Windows.System;

namespace EzTierList.App.Views;

public sealed class TierMakerBrowserPage : Page {
    private enum BrowseMode { Featured, Categories, CategoryTemplates, Search }

    private static readonly TierMakerSort[] CategorySorts = [TierMakerSort.Popular, TierMakerSort.Recent, TierMakerSort.Alphabetical];
    private static readonly TierMakerSort[] SearchSorts = [TierMakerSort.Popular, TierMakerSort.Recent];

    private readonly AppServices _svc = App.Services;
    private readonly Button _featuredBtn, _categoriesBtn, _searchBtn, _clearBtn, _backBtn, _prevBtn, _nextBtn;
    private readonly TextBox _searchBox, _catFilterBox;
    private readonly ComboBox _sortCombo;
    private readonly Grid _contextRow, _paginationRow, _loadingOverlay, _errorOverlay, _emptyOverlay;
    private readonly TextBlock _contextLabel, _pageLabel, _loadingText, _errorText, _emptyText;
    private readonly ScrollViewer _featuredScroll;
    private readonly StackPanel _featuredHost;
    private readonly Grid _categoriesPanel, _templatesPanel;
    private readonly GridView _categoriesGrid, _templatesGrid;

    private BrowseMode _mode = BrowseMode.Featured;
    private TierMakerCategory? _activeCategory;
    private string _activeQuery = "";
    private int _currentPage = 1;
    private TierMakerSort _sort = TierMakerSort.Popular;
    private IReadOnlyList<TierMakerCategory> _allCategories = [];
    private CancellationTokenSource? _loadCts;
    private int _loadGen;
    private bool _suppressSort;
    private Action? _retryAction;

    public TierMakerBrowserPage() {
        Background = ColorHelperEx.ToBrush("#00000000");

        var importUrlBtn = Ui.Btn("Import URL...", async () => {
            if (await TierMakerImportDialog.ShowUrlPromptAsync(XamlRoot) is { } url)
                await TierMakerImportDialog.ShowPreviewAndImportAsync(XamlRoot, _svc, url);
        });
        var refreshBtn = Ui.IconBtn("\uE72C", () => ReloadCurrent(forceRefresh: true), "Refresh");
        var header = new Grid {
            Children = {
                Ui.Stack(2, Ui.Text("TierMaker", 24, bold: true), Ui.Text("Browse, search, and import templates from tiermaker.com.", 13, opacity: 0.68)),
                Ui.HStack(8, importUrlBtn, refreshBtn).Align(HorizontalAlignment.Right, VerticalAlignment.Center)
            }
        };

        _featuredBtn = Ui.Btn("Featured", () => { _ = LoadFeaturedAsync(); });
        _categoriesBtn = Ui.Btn("Categories", () => { _ = LoadCategoriesAsync(); });
        _searchBox = new TextBox { Width = 320, PlaceholderText = "Search TierMaker or paste a template URL..." };
        _searchBox.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) { e.Handled = true; _ = SubmitSearchOrUrlAsync(); } };
        _searchBtn = Ui.Btn("Search", () => { _ = SubmitSearchOrUrlAsync(); });
        _clearBtn = Ui.Btn("Clear", () => { _searchBox.Text = ""; _ = LoadFeaturedAsync(); });
        _sortCombo = new ComboBox { Width = 148 };
        _sortCombo.SelectionChanged += (_, _) => {
            if (_suppressSort || _sortCombo.SelectedItem is not ComboBoxItem { Tag: TierMakerSort s }) return;
            _sort = s;
            _currentPage = 1;
            if (_mode == BrowseMode.CategoryTemplates && _activeCategory is { } cat) _ = LoadCategoryTemplatesAsync(cat, 1, _sort);
            else if (_mode == BrowseMode.Search && !string.IsNullOrWhiteSpace(_activeQuery)) _ = LoadSearchAsync(_activeQuery, 1, _sort);
        };

        var toolbar = new Grid {
            Children = {
                Ui.HStack(8, _featuredBtn, _categoriesBtn, _searchBox, _searchBtn, _clearBtn),
                _sortCombo.Align(HorizontalAlignment.Right, VerticalAlignment.Center)
            }
        };

        _backBtn = Ui.Btn("← Back", () => {
            if (_mode == BrowseMode.CategoryTemplates) _ = LoadCategoriesAsync();
            else _ = LoadFeaturedAsync();
        });
        _contextLabel = Ui.Text("", 14, bold: true).Align(v: VerticalAlignment.Center);
        _contextRow = Ui.Grid("Auto,*", colGap: 10, items: [(_backBtn, 0, 0), (_contextLabel, 0, 1)]);

        _featuredHost = new StackPanel { Spacing = 20, Padding = new(0, 0, 10, 12) };
        _featuredScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _featuredHost };

        _catFilterBox = new TextBox { Width = 280, PlaceholderText = "Filter categories..." };
        _catFilterBox.TextChanged += (_, _) => RenderCategories();
        _categoriesGrid = CreateGridView();
        _categoriesPanel = Ui.Grid(rows: "Auto,*", rowGap: 12, items: [(_catFilterBox.Align(HorizontalAlignment.Left), 0, 0), (_categoriesGrid, 1, 0)]);

        _templatesGrid = CreateGridView();
        _prevBtn = Ui.Btn("← Previous", () => ChangePage(-1));
        _pageLabel = Ui.Text("Page 1", 13, opacity: 0.78).Align(v: VerticalAlignment.Center);
        _nextBtn = Ui.Btn("Next →", () => ChangePage(1));
        _paginationRow = new Grid {
            Children = { Ui.HStack(12, _prevBtn, _pageLabel, _nextBtn).Align(HorizontalAlignment.Center) }
        };
        _templatesPanel = Ui.Grid(rows: "*,Auto", rowGap: 12, items: [(_templatesGrid, 0, 0), (_paginationRow, 1, 0)]);

        _loadingText = Ui.Text("Loading...", 13, opacity: 0.72, center: true);
        _loadingOverlay = new Grid {
            Children = { Ui.Stack(12, new ProgressRing { IsActive = true, Width = 36, Height = 36 }.Align(HorizontalAlignment.Center), _loadingText)
                .Align(HorizontalAlignment.Center, VerticalAlignment.Center) }
        };

        _errorText = Ui.Text("", 13, wrap: true, center: true);
        _errorOverlay = new Grid {
            Children = { Ui.Border(Ui.Stack(12,
                Ui.Icon("\uEA39", 28).Align(HorizontalAlignment.Center, opacity: 0.75),
                Ui.Text("Could not load TierMaker", 16, bold: true, center: true),
                _errorText,
                Ui.Btn("Retry", () => _retryAction?.Invoke(), accent: true).Align(HorizontalAlignment.Center)
            ), "EzCardBorderStyle", new(28)).Align(HorizontalAlignment.Center, VerticalAlignment.Center) }
        };

        _emptyText = Ui.Text("No templates found.", 14, opacity: 0.68, center: true);
        _emptyOverlay = new Grid {
            Children = { Ui.Stack(10, _emptyText, Ui.Btn("Back to Featured", () => { _ = LoadFeaturedAsync(); }).Align(HorizontalAlignment.Center))
                .Align(HorizontalAlignment.Center, VerticalAlignment.Center) }
        };

        var contentHost = new Grid {
            Children = { _featuredScroll, _categoriesPanel, _templatesPanel, _loadingOverlay, _errorOverlay, _emptyOverlay }
        };

        var root = Ui.Grid(rows: "Auto,Auto,Auto,*", rowGap: 14, items: [(header, 0, 0), (toolbar, 1, 0), (_contextRow, 2, 0), (contentHost, 3, 0)]);
        root.Padding = new(24, 18, 24, 24);
        Content = root;

        SyncChrome();
        Loaded += (_, _) => { if (_featuredHost.Children.Count == 0 && _allCategories.Count == 0) _ = LoadFeaturedAsync(); };
        Unloaded += (_, _) => CancelPending();
    }

    private CancellationToken BeginLoad(out int gen, string loadingMsg, Action retry) {
        CancelPending();
        _loadCts = new();
        gen = ++_loadGen;
        _retryAction = retry;
        _loadingText.Text = loadingMsg;
        _loadingOverlay.Visibility = Visibility.Visible;
        _errorOverlay.Visibility = Visibility.Collapsed;
        _emptyOverlay.Visibility = Visibility.Collapsed;
        _featuredScroll.Visibility = _categoriesPanel.Visibility = _templatesPanel.Visibility = Visibility.Collapsed;
        return _loadCts.Token;
    }

    private void CancelPending() {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
    }

    private bool IsCurrent(int gen, CancellationToken ct) => gen == _loadGen && !ct.IsCancellationRequested;

    private void SyncChrome() {
        _featuredBtn.Style = Ui.Styled(_mode == BrowseMode.Featured ? "AccentButtonStyle" : "DefaultButtonStyle");
        _categoriesBtn.Style = Ui.Styled(_mode == BrowseMode.Categories ? "AccentButtonStyle" : "DefaultButtonStyle");
        _clearBtn.Visibility = Ui.Vis(_mode is BrowseMode.CategoryTemplates or BrowseMode.Search);
        _contextRow.Visibility = Ui.Vis(_mode is BrowseMode.CategoryTemplates or BrowseMode.Search);

        var showSort = _mode is BrowseMode.CategoryTemplates or BrowseMode.Search;
        _sortCombo.Visibility = Ui.Vis(showSort);
        if (showSort) {
            var options = _mode == BrowseMode.CategoryTemplates ? CategorySorts : SearchSorts;
            if (!options.Contains(_sort)) _sort = TierMakerSort.Popular;
            _suppressSort = true;
            try {
                _sortCombo.Items.Clear();
                var selIdx = 0;
                for (var i = 0; i < options.Length; i++) {
                    _sortCombo.Items.Add(new ComboBoxItem { Content = options[i].ToString(), Tag = options[i] });
                    if (options[i] == _sort) selIdx = i;
                }
                _sortCombo.SelectedIndex = selIdx;
            }
            finally { _suppressSort = false; }
        }
    }

    private void ReloadCurrent(bool forceRefresh) {
        switch (_mode) {
            case BrowseMode.Featured: _ = LoadFeaturedAsync(forceRefresh); break;
            case BrowseMode.Categories: _ = LoadCategoriesAsync(forceRefresh); break;
            case BrowseMode.CategoryTemplates when _activeCategory is { } c: _ = LoadCategoryTemplatesAsync(c, _currentPage, _sort); break;
            case BrowseMode.Search when !string.IsNullOrWhiteSpace(_activeQuery): _ = LoadSearchAsync(_activeQuery, _currentPage, _sort); break;
        }
    }

    private void ChangePage(int delta) {
        var next = Math.Max(1, _currentPage + delta);
        if (next == _currentPage) return;
        if (_mode == BrowseMode.CategoryTemplates && _activeCategory is { } cat) _ = LoadCategoryTemplatesAsync(cat, next, _sort);
        else if (_mode == BrowseMode.Search && !string.IsNullOrWhiteSpace(_activeQuery)) _ = LoadSearchAsync(_activeQuery, next, _sort);
    }

    private async Task SubmitSearchOrUrlAsync() {
        var input = _searchBox.Text.Trim();
        if (input.Length == 0) { await LoadFeaturedAsync(); return; }

        if (TierMakerParser.TryExtractSlugFromInput(input, out _)) {
            await TierMakerImportDialog.ShowPreviewAndImportAsync(XamlRoot, _svc, input);
            return;
        }

        _sort = TierMakerSort.Popular;
        await LoadSearchAsync(input, 1, _sort);
    }

    private async Task LoadFeaturedAsync(bool forceRefresh = false) {
        _mode = BrowseMode.Featured;
        _activeCategory = null;
        _activeQuery = "";
        SyncChrome();

        var ct = BeginLoad(out var gen, "Loading featured templates from TierMaker...", () => { _ = LoadFeaturedAsync(true); });
        try {
            var home = await _svc.TierMaker.GetHomePageAsync(forceRefresh, ct);
            if (!IsCurrent(gen, ct)) return;

            _featuredHost.Children.Clear();
            if (home.FeaturedCategories.Count > 0) {
                var pills = new EzWrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
                foreach (var cat in home.FeaturedCategories) {
                    var local = cat;
                    pills.Children.Add(Ui.Btn(local.Name, () => { _sort = TierMakerSort.Popular; _ = LoadCategoryTemplatesAsync(local, 1, _sort); }, pad: new(12, 5, 12, 5)));
                }
                _featuredHost.Children.Add(Ui.Stack(8, Ui.Text("Featured Categories", 15, bold: true), pills));
            }

            foreach (var section in home.Sections) {
                var localCat = new TierMakerCategory(section.CategorySlug, section.CategoryName, null);
                var seeAll = Ui.Btn("See all →", () => { _sort = TierMakerSort.Popular; _ = LoadCategoryTemplatesAsync(localCat, 1, _sort); }, pad: new(10, 4, 10, 4))
                    .Align(HorizontalAlignment.Right, VerticalAlignment.Center);
                var secHdr = new Grid { Children = { Ui.Text(section.CategoryName, 16, bold: true).Align(v: VerticalAlignment.Center), seeAll } };
                var wrap = new EzWrapPanel { HorizontalSpacing = 12, VerticalSpacing = 12 };
                foreach (var card in section.Templates) wrap.Children.Add(BuildTemplateCard(card, ct));
                _featuredHost.Children.Add(Ui.Stack(10, secHdr, wrap));
            }

            _loadingOverlay.Visibility = Visibility.Collapsed;
            if (home.FeaturedCategories.Count == 0 && home.Sections.Count == 0) {
                _emptyText.Text = "No featured templates were found.";
                _emptyOverlay.Visibility = Visibility.Visible;
            }
            else {
                _featuredScroll.Visibility = Visibility.Visible;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) {
            if (!IsCurrent(gen, ct)) return;
            ShowError(ex.Message);
        }
    }

    private async Task LoadCategoriesAsync(bool forceRefresh = false) {
        _mode = BrowseMode.Categories;
        _activeCategory = null;
        SyncChrome();

        var ct = BeginLoad(out var gen, "Loading TierMaker categories...", () => { _ = LoadCategoriesAsync(true); });
        try {
            _allCategories = await _svc.TierMaker.GetCategoriesAsync(forceRefresh, ct);
            if (!IsCurrent(gen, ct)) return;

            _catFilterBox.PlaceholderText = $"Filter {_allCategories.Count} categories...";
            _loadingOverlay.Visibility = Visibility.Collapsed;
            _categoriesPanel.Visibility = Visibility.Visible;
            RenderCategories();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) {
            if (!IsCurrent(gen, ct)) return;
            ShowError(ex.Message);
        }
    }

    private void RenderCategories() {
        var q = _catFilterBox.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _allCategories
            : _allCategories.Where(c => c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Slug.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        var ct = _loadCts?.Token ?? CancellationToken.None;
        _categoriesGrid.ItemsSource = filtered.Select(c => BuildCategoryCard(c, ct)).ToList();
    }

    private async Task LoadCategoryTemplatesAsync(TierMakerCategory cat, int page, TierMakerSort sort) {
        _mode = BrowseMode.CategoryTemplates;
        _activeCategory = cat;
        _currentPage = Math.Max(1, page);
        _sort = sort;
        _contextLabel.Text = $"Category: {cat.Name}";
        SyncChrome();

        var ct = BeginLoad(out var gen, $"Loading {cat.Name} templates...", () => { _ = LoadCategoryTemplatesAsync(cat, _currentPage, _sort); });
        try {
            var res = await _svc.TierMaker.GetCategoryTemplatesAsync(cat.Slug, _currentPage, _sort, ct);
            if (!IsCurrent(gen, ct)) return;
            ShowBrowseResult(res, $"Category: {cat.Name}", $"No templates found in \"{cat.Name}\".", ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) {
            if (!IsCurrent(gen, ct)) return;
            ShowError(ex.Message);
        }
    }

    private async Task LoadSearchAsync(string query, int page, TierMakerSort sort) {
        _mode = BrowseMode.Search;
        _activeQuery = query;
        _activeCategory = null;
        _currentPage = Math.Max(1, page);
        _sort = sort;
        _contextLabel.Text = $"Search: \"{query}\"";
        SyncChrome();

        var ct = BeginLoad(out var gen, $"Searching TierMaker for \"{query}\"...", () => { _ = LoadSearchAsync(query, _currentPage, _sort); });
        try {
            var res = await _svc.TierMaker.SearchTemplatesAsync(query, _currentPage, _sort, ct);
            if (!IsCurrent(gen, ct)) return;
            ShowBrowseResult(res, $"Search: \"{query}\"", $"No templates matched \"{query}\".", ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) {
            if (!IsCurrent(gen, ct)) return;
            ShowError(ex.Message);
        }
    }

    private void ShowBrowseResult(TierMakerBrowsePage res, string label, string emptyMsg, CancellationToken ct) {
        _loadingOverlay.Visibility = Visibility.Collapsed;
        _contextLabel.Text = res.Templates.Count > 0 ? $"{label} · {res.Templates.Count} on this page" : label;

        if (res.Templates.Count == 0) {
            _emptyText.Text = emptyMsg;
            _emptyOverlay.Visibility = Visibility.Visible;
            return;
        }

        _templatesGrid.ItemsSource = res.Templates.Select(card => BuildTemplateCard(card, ct)).ToList();
        _prevBtn.IsEnabled = res.HasPreviousPage;
        _nextBtn.IsEnabled = res.HasNextPage;
        _pageLabel.Text = res.TotalPages is > 0 ? $"Page {res.Page} of {res.TotalPages:N0}" : $"Page {res.Page}";
        _paginationRow.Visibility = Ui.Vis(res.HasPreviousPage || res.HasNextPage || res.Page > 1);
        _templatesPanel.Visibility = Visibility.Visible;
    }

    private void ShowError(string message) {
        _loadingOverlay.Visibility = Visibility.Collapsed;
        _errorText.Text = message;
        _errorOverlay.Visibility = Visibility.Visible;
    }

    private Border BuildTemplateCard(TierMakerTemplateCard card, CancellationToken ct) {
        var img = new Image { Stretch = Stretch.UniformToFill };
        var ph = Ui.Icon("\uEB9F", 24).Align(HorizontalAlignment.Center, VerticalAlignment.Center, opacity: 0.35);
        var banner = new Grid { Height = 128, Children = { ph, img } };
        if (!TierMakerParser.IsPlaceholderThumbnail(card.ThumbnailUrl))
            _ = LoadThumbAsync(card.ThumbnailUrl, 360, TierMakerParser.BaseUrl, img, ph, ct);

        if (card.ImageCount is { } cnt) {
            var badgeTxt = Ui.Text($"{cnt:N0} imgs", 10, bold: true);
            badgeTxt.Foreground = ColorHelperEx.ToBrush("#FFFFFF");
            banner.Children.Add(Ui.Border(badgeTxt, pad: new(6, 2, 6, 2), radius: 4, bg: ColorHelperEx.ToBrush("#CC18181B"))
                .Align(HorizontalAlignment.Right, VerticalAlignment.Top, new(6)));
        }

        var bannerBox = Ui.Border(banner, "EzSecondaryCardBorderStyle", radius: 6);
        bannerBox.Clip = new RectangleGeometry { Rect = new(0, 0, 256, 128) };

        var title = Ui.Text(card.Title, 13, bold: true, wrap: true, maxLines: 2, trim: true);
        ToolTipService.SetToolTip(title, card.Title);

        var importBtn = Ui.Btn("Preview & Import", () => TierMakerImportDialog.ShowPreviewAndImportAsync(XamlRoot, _svc, card.TemplateUrl, card), accent: true, stretch: true);
        var openBtn = Ui.IconBtn("\uE8A7", () => {
            if (Uri.TryCreate(card.TemplateUrl, UriKind.Absolute, out var uri))
                _ = Launcher.LaunchUriAsync(uri);
        }, "Open on tiermaker.com", iconSize: 13, pad: new(8, 6, 8, 6));

        var actions = Ui.Grid("*,Auto", colGap: 6, items: [(importBtn, 0, 0), (openBtn, 0, 1)]);
        return Ui.Border(Ui.Grid(rows: "Auto,*,Auto", rowGap: 8, items: [(bannerBox, 0, 0), (title, 1, 0), (actions, 2, 0)]),
            "EzCardBorderStyle", pad: new(12), w: 280, h: 236);
    }

    private Border BuildCategoryCard(TierMakerCategory cat, CancellationToken ct) {
        var img = new Image { Stretch = Stretch.UniformToFill };
        var ph = Ui.Icon("\uE8F1", 22).Align(HorizontalAlignment.Center, VerticalAlignment.Center, opacity: 0.35);
        var banner = new Grid { Height = 96, Children = { ph, img } };
        if (!TierMakerParser.IsPlaceholderThumbnail(cat.ThumbnailUrl))
            _ = LoadThumbAsync(cat.ThumbnailUrl, 300, $"{TierMakerParser.BaseUrl}/categories/", img, ph, ct);

        var bannerBox = Ui.Border(banner, "EzSecondaryCardBorderStyle", radius: 6);
        bannerBox.Clip = new RectangleGeometry { Rect = new(0, 0, 186, 96) };

        var name = Ui.Text(cat.Name, 13, bold: true, wrap: true, maxLines: 2, trim: true, center: true)
            .Align(HorizontalAlignment.Center, VerticalAlignment.Center);
        var card = Ui.Border(Ui.Grid(rows: "Auto,*", rowGap: 8, items: [(bannerBox, 0, 0), (name, 1, 0)]),
            "EzCardBorderStyle", pad: new(11), w: 210, h: 158);
        card.Tapped += (_, _) => { _sort = TierMakerSort.Popular; _ = LoadCategoryTemplatesAsync(cat, 1, _sort); };
        ToolTipService.SetToolTip(card, $"Browse {cat.Name}");
        return card;
    }

    private async Task LoadThumbAsync(string? url, int decodeWidth, string referer, Image img, UIElement placeholder, CancellationToken ct) {
        if (await _svc.RemoteImages.GetThumbnailAsync(url, decodeWidth, referer, ct) is { } src && !ct.IsCancellationRequested) {
            img.Source = src;
            placeholder.Visibility = Visibility.Collapsed;
        }
    }

    private static GridView CreateGridView() {
        var gv = new GridView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false };
        var itemStyle = new Style(typeof(GridViewItem));
        foreach (var (dp, val) in new (DependencyProperty, object)[] {
            (MarginProperty, new Thickness(0, 0, 12, 12)),
            (PaddingProperty, new Thickness(0)),
            (HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
            (VerticalContentAlignmentProperty, VerticalAlignment.Stretch)
        }) itemStyle.Setters.Add(new Setter(dp, val));
        gv.ItemContainerStyle = itemStyle;
        return gv;
    }
}
