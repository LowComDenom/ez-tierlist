namespace EzTierList.App.Views;

public sealed record LibraryBrowserConfig<T>(
    double CardHeight, string SearchPlaceholder, string EmptySearchText, string[] SortLabels,
    string BatchDeleteTitle, Func<int, string> BatchDeleteDetail,
    Func<T, Guid> GetId, Func<T, string> GetCategory, Func<T, LibraryCardData> ToCard,
    Func<IEnumerable<T>, string?, int, string?, IReadOnlyList<T>> FilterAndSort, Func<List<T>, string> BatchExportName,
    Func<T, Task> OnPrimary, Func<T, Task>? OnEdit, Func<T, Task> OnDuplicate, Func<T, Task> OnExport, Func<T, Task> OnDelete,
    Func<List<T>, Task> OnBatchDuplicate, Func<List<T>, string, Task> OnBatchExport, Func<List<T>, Task> OnBatchDelete,
    Func<T, Task>? OnDeleteWithAssets = null, Func<Func<Task>, Task>? WrapAction = null, string DeleteWithAssetsLabel = "Delete list & stored items", int InitialSortIndex = 0);

public sealed class LibraryBrowserControl : UserControl {
    private const string AllCategories = "All categories";
    private Action<bool>? _setSelecting;
    private Action? _refresh;
    public event Action<int, int, bool>? FilterChanged;
    public void ExitSelectionMode() => _setSelecting?.Invoke(false);
    public void Refresh() => _refresh?.Invoke();

    public static LibraryBrowserControl Create<T>(Func<IReadOnlyList<T>> getSource, LibraryBrowserConfig<T> cfg) {
        var c = new LibraryBrowserControl(); c.Init(getSource, cfg); return c;
    }

    private void Init<T>(Func<IReadOnlyList<T>> getSource, LibraryBrowserConfig<T> cfg) {
        Task Run(Func<Task> fn) => App.Services.RunSafeAsync(() => cfg.WrapAction is not null ? cfg.WrapAction(fn) : fn());
        HashSet<Guid> selectedIds = []; List<T> visible = []; Dictionary<Guid, Action<bool>> cardUpdaters = [];
        bool isSelecting = false, updatingCats = false; string searchQuery = "", selectedCat = AllCategories; var sortIndex = Math.Clamp(cfg.InitialSortIndex, 0, Math.Max(0, cfg.SortLabels.Length - 1));

        var (searchBox, catCombo, clearBtn, sortCombo) = (new TextBox { Width = 280, PlaceholderText = cfg.SearchPlaceholder }, new ComboBox { Width = 164 }, Ui.Btn("Clear"), new ComboBox { Width = 176 });
        foreach (var lbl in cfg.SortLabels) sortCombo.Items.Add(lbl); sortCombo.SelectedIndex = sortIndex;

        var (selectBtn, doneBtn, selectAllBtn, clearSelBtn) = (Ui.Btn("Select"), Ui.Btn("Done"), Ui.Btn("Select All"), Ui.Btn("Clear"));
        var (dupSelBtn, expSelBtn, delSelBtn) = (Ui.Btn("Duplicate"), Ui.Btn("Export .zip", accent: true), Ui.Btn("Delete"));
        var selSummary = Ui.Text("", 14, bold: true).Align(v: VerticalAlignment.Center);
        var selBar = Ui.Border(new Grid {
            Children = { Ui.HStack(8, selSummary, selectAllBtn, clearSelBtn), Ui.HStack(8, dupSelBtn, expSelBtn, delSelBtn).Align(HorizontalAlignment.Right) }
        }, "EzSecondaryCardBorderStyle", new(12, 8, 12, 8));

        var clearEmptyBtn = Ui.Btn("Clear search").Align(HorizontalAlignment.Center);
        var noMatches = Ui.Stack(10, Ui.Text(cfg.EmptySearchText, 14, opacity: 0.68, center: true), clearEmptyBtn).Align(HorizontalAlignment.Center, VerticalAlignment.Center);

        var gridView = new GridView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false };
        var itemStyle = new Style(typeof(GridViewItem));
        foreach (var (dp, val) in new (DependencyProperty, object)[] { (MarginProperty, new Thickness(0, 0, 12, 12)), (PaddingProperty, new Thickness(0)), (HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch), (VerticalContentAlignmentProperty, VerticalAlignment.Stretch) }) itemStyle.Setters.Add(new Setter(dp, val));
        gridView.ItemContainerStyle = itemStyle;

        List<T> OrderedSelected() {
            var list = visible.Where(x => selectedIds.Contains(cfg.GetId(x))).ToList();
            var seen = list.Select(cfg.GetId).ToHashSet();
            foreach (var x in getSource()) if (selectedIds.Contains(cfg.GetId(x)) && seen.Add(cfg.GetId(x))) list.Add(x);
            return list;
        }
        void SyncSelectionUi() {
            var has = selectedIds.Count > 0;
            selectBtn.Visibility = Ui.Vis(getSource().Count > 0 && !isSelecting);
            doneBtn.Visibility = selBar.Visibility = Ui.Vis(isSelecting);
            selSummary.Text = $"{selectedIds.Count} selected";
            clearSelBtn.IsEnabled = dupSelBtn.IsEnabled = expSelBtn.IsEnabled = delSelBtn.IsEnabled = has;
        }
        void RenderCards() {
            cardUpdaters.Clear();
            gridView.ItemsSource = visible.Select(item => {
                var id = cfg.GetId(item);
                return BuildCard(cfg.ToCard(item), item, cfg, isSelecting, selectedIds.Contains(id), () => {
                    var sel = selectedIds.Add(id); if (!sel) selectedIds.Remove(id);
                    if (cardUpdaters.TryGetValue(id, out var u)) u(sel); SyncSelectionUi();
                }, u => cardUpdaters[id] = u, Run);
            }).ToList();
        }
        void ApplyFilter() {
            var src = getSource(); var hasFilter = !string.IsNullOrWhiteSpace(searchQuery) || selectedCat != AllCategories;
            visible = cfg.FilterAndSort(src, searchQuery, sortIndex, selectedCat == AllCategories ? null : selectedCat).ToList();
            clearBtn.Visibility = Ui.Vis(hasFilter); noMatches.Visibility = Ui.Vis(src.Count > 0 && visible.Count == 0 && hasFilter);
            RenderCards(); SyncSelectionUi(); FilterChanged?.Invoke(visible.Count, src.Count, hasFilter);
        }
        void ClearSearch() { searchQuery = ""; selectedCat = AllCategories; searchBox.Text = ""; catCombo.SelectedItem = AllCategories; ApplyFilter(); }
        void SetSelecting(bool on) { if (isSelecting == on) return; isSelecting = on; if (!on) selectedIds.Clear(); RenderCards(); SyncSelectionUi(); }
        void RefreshAll() {
            var src = getSource(); selectedIds.IntersectWith(src.Select(cfg.GetId)); if (src.Count == 0) isSelecting = false;
            updatingCats = true;
            try {
                var prev = selectedCat;
                List<string> cats = [AllCategories, .. src.Select(cfg.GetCategory).Where(c => !string.IsNullOrWhiteSpace(c))
                    .Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase)];
                catCombo.ItemsSource = cats; selectedCat = cats.FirstOrDefault(c => c.Equals(prev, StringComparison.OrdinalIgnoreCase)) ?? AllCategories;
                catCombo.SelectedItem = selectedCat;
            }
            finally { updatingCats = false; }
            ApplyFilter();
        }

        searchBox.TextChanged += (_, _) => { searchQuery = searchBox.Text; ApplyFilter(); };
        catCombo.SelectionChanged += (_, _) => { if (!updatingCats) { selectedCat = catCombo.SelectedItem as string ?? AllCategories; ApplyFilter(); } };
        sortCombo.SelectionChanged += (_, _) => { if (sortCombo.SelectedIndex >= 0) { sortIndex = sortCombo.SelectedIndex; ApplyFilter(); } };
        clearBtn.Click += (_, _) => ClearSearch(); clearEmptyBtn.Click += (_, _) => ClearSearch();
        selectBtn.Click += (_, _) => SetSelecting(true); doneBtn.Click += (_, _) => SetSelecting(false);
        selectAllBtn.Click += (_, _) => {
            foreach (var x in visible) { var id = cfg.GetId(x); selectedIds.Add(id); if (cardUpdaters.TryGetValue(id, out var u)) u(true); }
            SyncSelectionUi();
        };
        clearSelBtn.Click += (_, _) => { selectedIds.Clear(); foreach (var u in cardUpdaters.Values) u(false); SyncSelectionUi(); };
        dupSelBtn.Click += async (_, _) => { var sel = OrderedSelected(); if (sel.Count == 0) return; isSelecting = false; selectedIds.Clear(); await Run(() => cfg.OnBatchDuplicate(sel)); };
        expSelBtn.Click += async (_, _) => await Run(async () => {
            var sel = OrderedSelected(); if (sel.Count == 0 || await App.Services.FilePicker.PickZipToSaveAsync(cfg.BatchExportName(sel)) is not { } f) return;
            isSelecting = false; selectedIds.Clear(); await cfg.OnBatchExport(sel, f.Path); RenderCards(); SyncSelectionUi();
        });
        delSelBtn.Click += async (_, _) => await Run(async () => {
            var sel = OrderedSelected(); if (sel.Count == 0 || !await UiHelpers.ConfirmDeleteAsync(XamlRoot, cfg.BatchDeleteTitle, cfg.BatchDeleteDetail(sel.Count))) return;
            isSelecting = false; selectedIds.Clear(); await cfg.OnBatchDelete(sel);
        });

        _setSelecting = SetSelecting; _refresh = RefreshAll;
        var filterRow = new Grid { Children = { Ui.HStack(8, searchBox, catCombo, clearBtn, sortCombo), Ui.HStack(8, selectBtn, doneBtn).Align(HorizontalAlignment.Right) } };
        Content = Ui.Grid(rows: "Auto,*", rowGap: 12, items: [(Ui.Stack(8, filterRow, selBar), 0, 0), (new Grid { Children = { noMatches, gridView } }, 1, 0)]);
        RefreshAll();
    }

    private static Border BuildCard<T>(LibraryCardData d, T item, LibraryBrowserConfig<T> cfg, bool isSelecting,
        bool isSelected, Action onToggle, Action<Action<bool>> registerUpdater, Func<Func<Task>, Task> run) {
        var border = Ui.Border(style: isSelecting && isSelected ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle",
            pad: new(isSelecting && isSelected ? 13 : 14), w: 336, h: cfg.CardHeight);
        CheckBox? chk = isSelecting ? new CheckBox { IsChecked = isSelected, MinWidth = 0, Padding = new(0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false } : null;
        registerUpdater(sel => {
            border.Style = Ui.Styled(sel ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle");
            border.Padding = new(sel ? 13 : 14); if (chk is not null) chk.IsChecked = sel;
        });

        var strip = Ui.HStack(3);
        foreach (var t in d.Tiers) {
            var chipTxt = Ui.Text(t.Name, 11, bold: true, center: true).Align(HorizontalAlignment.Center, VerticalAlignment.Center);
            chipTxt.Foreground = ColorHelperEx.GetContrastBrush(t.Color);
            var chip = Ui.Border(chipTxt, pad: new(6, 0, 6, 0), radius: 4, bg: ColorHelperEx.ToBrush(t.Color), h: 22); chip.MinWidth = 28;
            strip.Children.Add(chip);
        }
        var stripScroll = new ScrollViewer {
            HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, IsHitTestVisible = !isSelecting, Content = strip
        };

        var badges = Ui.HStack(4).Align(v: VerticalAlignment.Center);
        if (!string.IsNullOrWhiteSpace(d.Category)) {
            var catTxt = Ui.Text(d.Category, 10, opacity: 0.78, trim: true); catTxt.MaxWidth = 88;
            var cb = Ui.Border(catTxt, "EzSmallBadgeBorderStyle", new(6, 2, 6, 2)).Align(v: VerticalAlignment.Center); cb.BorderThickness = new(1);
            badges.Children.Add(cb);
        }
        var lb = Ui.Border(Ui.Text(d.LayoutBadge, 10, bold: true, opacity: 0.82), "EzSmallBadgeBorderStyle", new(7, 2, 7, 2)).Align(v: VerticalAlignment.Center);
        lb.BorderThickness = new(1); badges.Children.Add(lb);
        var top = chk is not null ? Ui.Grid("Auto,*,Auto", colGap: 6, items: [(chk, 0, 0), (stripScroll, 0, 1), (badges, 0, 2)])
            : Ui.Grid("*,Auto", colGap: 6, items: [(stripScroll, 0, 0), (badges, 0, 1)]);

        var iconImg = new Image { Stretch = Stretch.UniformToFill };
        var iconBox = Ui.Border(iconImg, "EzTileBorderStyle", radius: 10, w: 76, h: 76).Align(v: VerticalAlignment.Center);
        iconBox.Visibility = Visibility.Collapsed;
        if (!string.IsNullOrWhiteSpace(d.IconAssetId)) _ = LoadCardIconAsync(d.IconAssetId, iconImg, iconBox);

        var info = Ui.Stack(2, Ui.Text(d.Title, 15, bold: true, trim: true)).Align(v: VerticalAlignment.Center);
        if (!string.IsNullOrWhiteSpace(d.Description)) {
            var desc = Ui.Text(d.Description, 12, opacity: 0.72, wrap: true, maxLines: 2, trim: true);
            ToolTipService.SetToolTip(desc, d.Description); info.Children.Add(desc);
        }
        info.Children.Add(Ui.Text(d.MetaText, 11, opacity: 0.62).Align(margin: new(0, 4, 0, 0)));
        if (!string.IsNullOrWhiteSpace(d.SubMetaText)) info.Children.Add(Ui.Text(d.SubMetaText, 11, opacity: 0.5));
        var mid = Ui.Grid("Auto,*", colGap: 14, items: [(iconBox, 0, 0), (info, 0, 1)]);

        var menu = new MenuFlyout();
        if (cfg.OnEdit is not null) menu.Items.Add(Ui.MenuItem("Edit", "\uE70F", () => { _ = run(() => cfg.OnEdit(item)); }));
        menu.Items.Add(Ui.MenuItem("Duplicate", "\uE8C8", () => { _ = run(() => cfg.OnDuplicate(item)); }));
        menu.Items.Add(Ui.MenuItem("Export .zip", "\uEDE1", () => { _ = run(() => cfg.OnExport(item)); }));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Ui.MenuItem("Delete", "\uE74D", () => { _ = run(() => cfg.OnDelete(item)); }));
        if (cfg.OnDeleteWithAssets is not null) menu.Items.Add(Ui.MenuItem(cfg.DeleteWithAssetsLabel, "\uE74D", () => { _ = run(() => cfg.OnDeleteWithAssets(item)); }));
        App.Services.ApplyTheme(menu);

        var more = Ui.IconBtn("\uE712", tip: "More actions", iconSize: 14, pad: new(8, 6, 8, 6)); more.Flyout = menu;
        var actGrid = Ui.Grid("*,Auto", colGap: 6, items: [(Ui.Btn(d.PrimaryText, () => { _ = run(() => cfg.OnPrimary(item)); }, accent: true, stretch: true), 0, 0), (more, 0, 1)]);
        actGrid.Opacity = isSelecting ? 0.35 : 1.0; actGrid.IsHitTestVisible = !isSelecting;
        if (isSelecting) border.Tapped += (_, _) => onToggle();
        border.Child = Ui.Grid(rows: "Auto,*,Auto", rowGap: 10, items: [(top, 0, 0), (mid, 1, 0), (actGrid, 2, 0)]);
        return border;
    }

    private static async Task LoadCardIconAsync(string id, Image img, Border box) { if (await App.Services.AssetVisuals.GetThumbnailAsync(id) is { } src) { img.Source = src; box.Visibility = Visibility.Visible; } }
}
