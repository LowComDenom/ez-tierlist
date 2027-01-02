namespace EzTierList.App.Views;

public sealed class ListsWorkspacePage : Page {
    private bool _suppress;
    public ListsWorkspaceViewModel ViewModel { get; } = new(App.Services);

    public ListsWorkspacePage(Guid? initialListId = null) {
        Background = ColorHelperEx.ToBrush("#00000000");
        var switcher = new ComboBox { MinWidth = 240, MaxWidth = 360, PlaceholderText = "Select a tier list..." };
        switcher.SelectionChanged += async (_, _) => {
            if (_suppress || switcher.SelectedItem is not ComboBoxItem { Tag: TierListSummary sum } || ViewModel.Editor.Document?.Id == sum.Id) return;
            await App.Services.RunSafeAsync(async () => { await ViewModel.Editor.SaveNowAsync(); await ViewModel.OpenListAsync(sum.Id); }, "Could not open list");
        };
        var gridHdr = Ui.Text("", 20, bold: true).Align(v: VerticalAlignment.Center, margin: new(4, 0, 8, 0));
        var allBtn = Ui.Btn("All Lists", async () => {
            App.Services.SetFocusMode(false); await ViewModel.Editor.SaveNowAsync();
            await RunSafe(() => ViewModel.LoadLibraryAsync(preserveSelection: true)); ViewModel.SetGridView(true);
        });
        var backBtn = Ui.Btn("Back to Editor", () => ViewModel.SetGridView(false));

        async Task OnNew() {
            if (await Dialogs.ShowNewListAsync(XamlRoot, await App.Services.TemplateRepository.ListAsync()) is not { } r) return;
            await RunSafe(() => r.Template is not null ? ViewModel.CreateFromTemplateAsync(r.Template, r.Title, r.Description, r.Category) : ViewModel.CreateBlankListAsync(r.Title, r.Description, r.BlankLayout, r.Category));
        }
        async Task OnImport() { if (await App.Services.FilePicker.PickZipToOpenAsync() is { } f) await RunSafe(() => ViewModel.ImportBundleAsync(f.Path)); }

        var header = Ui.Grid("Auto,Auto,*,Auto", colGap: 8, items: [
            (switcher, 0, 0), (gridHdr, 0, 0), (allBtn, 0, 1), (backBtn, 0, 1),
            (Ui.HStack(8, Ui.Btn("Import .zip", () => { _ = OnImport(); }), Ui.Btn("+ New List", () => { _ = OnNew(); }, accent: true)), 0, 3)
        ]);

        var emptyStack = Ui.Stack(12,
            Ui.Icon("\uE8FD", 32).Align(HorizontalAlignment.Center, opacity: 0.7),
            Ui.Text("No tier lists yet", 18, bold: true, center: true),
            Ui.Text("Create a fresh tier list, start from a template, or import a .zip bundle.", 13, opacity: 0.68, wrap: true, center: true),
            Ui.HStack(8, Ui.Btn("Create Tier List", () => { _ = OnNew(); }, accent: true), Ui.Btn("Import .zip", () => { _ = OnImport(); })).Align(HorizontalAlignment.Center)
        ).Align(HorizontalAlignment.Center);
        emptyStack.MaxWidth = 360;
        var emptyCard = Ui.Border(emptyStack, "EzCardBorderStyle", new(36)).Align(HorizontalAlignment.Center, VerticalAlignment.Center);

        var browser = LibraryBrowserControl.Create(() => ViewModel.Lists, new LibraryBrowserConfig<TierListSummary>(
            232, "Search lists, categories, layouts, or tiers...", "No tier lists match your search.",
            ["Recently updated", "Name (A–Z)", "Name (Z–A)", "Most items", "Layout"],
            "Delete selected tier lists?", n => $"Remove {n} selected tier list(s)? Unused assets can be cleaned up later in Settings.",
            s => s.Id, s => s.Category, LibraryCardData.FromList,
            (src, q, sort, cat) => LibraryQuery.FilterAndSortLists(src, q, sort is >= 0 and <= 4 ? (ListSortOrder)sort : ListSortOrder.RecentlyUpdated, cat),
            sel => sel.Count == 1 ? sel[0].Title : $"tier-lists-batch-{sel.Count}",
            OnPrimary: async x => { await ViewModel.OpenListAsync(x.Id); ViewModel.SetGridView(false); },
            OnEdit: null, OnDuplicate: x => ViewModel.DuplicateByIdAsync(x.Id),
            OnExport: async x => { if (await App.Services.FilePicker.PickZipToSaveAsync(x.Title) is { } f) await ViewModel.ExportByIdAsync(x.Id, f.Path); },
            OnDelete: async x => { if (await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete tier list?", $"Remove \"{x.Title}\"? Unused assets can be cleaned up later in Settings.")) await ViewModel.DeleteByIdAsync(x.Id); },
            OnBatchDuplicate: sel => ViewModel.DuplicateManyAsync(sel.Select(s => s.Id).ToList()),
            OnBatchExport: (sel, zip) => ViewModel.ExportManyAsync(sel.Select(s => s.Id).ToList(), zip),
            OnBatchDelete: sel => ViewModel.DeleteManyAsync(sel.Select(s => s.Id).ToList()),
            OnDeleteWithAssets: async x => { if (await UiHelpers.ConfirmDeleteListWithAssetsAsync(XamlRoot, x.Title)) await ViewModel.DeleteByIdWithAssetsAsync(x.Id); },
            WrapAction: RunSafe,
            InitialSortIndex: (int)App.Services.Config.GetDefaultListSortEnum()));
        browser.FilterChanged += (vis, tot, filtered) => gridHdr.Text = filtered ? $"All Lists ({vis} of {tot})" : $"All Lists ({tot})";

        var editor = new TierListEditorControl(ViewModel, RunSafe);
        var root = Ui.Grid(rows: "Auto,*", rowGap: 12, items: [(header, 0, 0), (new Grid { Children = { emptyCard, browser, editor } }, 1, 0)]);
        root.Padding = new(20, 12, 20, 16); Content = root;

        void Sync() {
            _suppress = true;
            try {
                if (switcher.Items.Count != ViewModel.Lists.Count || !ViewModel.Lists.Select((s, i) => (s, i)).All(p => switcher.Items[p.i] is ComboBoxItem { Tag: TierListSummary x } ci && x.Id == p.s.Id && Equals(ci.Content, p.s.Title))) {
                    switcher.Items.Clear(); foreach (var s in ViewModel.Lists) switcher.Items.Add(new ComboBoxItem { Content = s.Title, Tag = s });
                }
                var idx = ViewModel.Lists.FindIndex(x => x.Id == ViewModel.SelectedSummary?.Id); if (switcher.SelectedIndex != idx) switcher.SelectedIndex = idx;
            }
            finally { _suppress = false; }
            switcher.Visibility = allBtn.Visibility = editor.Visibility = Ui.Vis(ViewModel.ShowEditorView);
            gridHdr.Visibility = backBtn.Visibility = browser.Visibility = Ui.Vis(ViewModel.ShowGridView);
            backBtn.IsEnabled = ViewModel.CanSwitchToEditor; emptyCard.Visibility = Ui.Vis(ViewModel.IsEmpty);
            if (ViewModel.ShowGridView) browser.Refresh(); else browser.ExitSelectionMode();
        }
        void ApplyFocus(object? s, bool on) { header.Visibility = Ui.Vis(!on); root.Padding = on ? new(8, 4, 8, 8) : new(20, 12, 20, 16); }

        ViewModel.StateChanged += Sync;
        Loaded += async (_, _) => {
            App.Services.FocusModeChanged += ApplyFocus; ApplyFocus(null, App.Services.IsFocusMode); Sync();
            await RunSafe(async () => { await ViewModel.LoadLibraryAsync(initialListId); if (initialListId.HasValue) ViewModel.SetGridView(false); initialListId = null; });
        };
        Unloaded += (_, _) => { App.Services.FocusModeChanged -= ApplyFocus; _ = ViewModel.Editor.FlushPendingSaveAsync(); ViewModel.Editor.Dispose(); };
        Sync();
    }

    private async Task RunSafe(Func<Task> action) { _suppress = true; try { await App.Services.RunSafeAsync(action); } finally { _suppress = false; } }
    public void FlushPendingSaveSync() => ViewModel.Editor.FlushPendingSaveSync();
    public Task OpenListAsync(Guid id) => RunSafe(async () => { await ViewModel.LoadLibraryAsync(id); ViewModel.SetGridView(false); });
}
