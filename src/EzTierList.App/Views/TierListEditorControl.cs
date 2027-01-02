using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace EzTierList.App.Views;

public sealed class TierListEditorControl : UserControl {
    private readonly ListsWorkspaceViewModel _workspace;
    private readonly TierListEditorViewModel _vm;
    private readonly Func<Func<Task>, Task> _runSafe;
    private readonly LayoutSurface _surface = new();
    private readonly Grid _unrankedHost = new(), _headerBar;
    private readonly Border _tierSelBar, _unrankedTray;
    private readonly Button _exitFocusBtn;

    public TierListEditorControl(ListsWorkspaceViewModel workspace, Func<Func<Task>, Task> runSafe) {
        _workspace = workspace; _vm = workspace.Editor; _runSafe = runSafe; var syncing = false;

        var clearIconItem = Ui.MenuItem("Clear icon", null, () => { _ = _vm.MutateAsync(d => { if (string.IsNullOrWhiteSpace(d.IconAssetId)) return false; d.IconAssetId = null; d.Touch(); return true; }, true); });
        var (iconPh, iconImg) = (Ui.Icon("\uE8FD", 28).Align(opacity: 0.65), new Image { Stretch = Stretch.UniformToFill });
        var iconWrap = Ui.Border(iconImg, radius: 9);
        var iconBtn = new Button {
            Width = 80, Height = 80, Padding = new(0), CornerRadius = new(10),
            Content = new Grid { Width = 78, Height = 78, Children = { iconPh, iconWrap } },
            Flyout = Ui.Menu(Ui.MenuItem("Choose custom icon...", null, async () => { if (await App.Services.FilePicker.PickImageAsync() is { } f) await _vm.SetIconFromFileAsync(f.Path); }), clearIconItem)
        };
        ToolTipService.SetToolTip(iconBtn, "Click to set or clear list icon");

        TextBox InlineBox(string styleKey, string ph, double maxW, Action<string> onEdit) {
            var tb = Ui.Box(ph: ph, onChanged: v => { if (!syncing) onEdit(v); }).Align(HorizontalAlignment.Left);
            tb.Style = Ui.Styled(styleKey); tb.MaxWidth = maxW; return tb;
        }
        var titleBox = InlineBox("EzInlineTitleBoxStyle", "Tier list title", 460, _vm.SetTitle);
        var descBox = InlineBox("EzInlineDescriptionBoxStyle", "Add a description...", 460, _vm.SetDescription);
        var catBox = InlineBox("EzInlineCategoryBoxStyle", "Category (e.g. Anime, Games, Documents)...", 320, _vm.SetCategory);
        var leftHeader = Ui.Grid("Auto,*", colGap: 10, items: [(iconBtn, 0, 0), (Ui.Stack(0, titleBox, descBox, catBox).Align(v: VerticalAlignment.Center), 0, 1)]).Align(v: VerticalAlignment.Center);

        Button DropBtn(string lbl, Action<Button>? onClick, string tip, bool accent = false, MenuFlyout? flyout = null) {
            var c = Ui.HStack(6, Ui.Text(lbl).Align(v: VerticalAlignment.Center), Ui.Icon("\uE70D", 10).Align(v: VerticalAlignment.Center));
            var b = Ui.Btn(c, tip: tip, accent: accent); if (flyout is not null) b.Flyout = flyout; if (onClick is not null) b.Click += (_, _) => onClick(b); return b;
        }

        var (undoBtn, redoBtn) = (Ui.IconBtn("\uE7A7", () => { _ = _vm.UndoAsync(); }, "Undo (Ctrl+Z)"), Ui.IconBtn("\uE7A6", () => { _ = _vm.RedoAsync(); }, "Redo (Ctrl+Y)"));
        var zoomResetBtn = Ui.Btn("100%", _vm.ResetZoom, "Reset zoom (Ctrl+0)", pad: new(6, 6, 6, 6)); zoomResetBtn.MinWidth = 46; zoomResetBtn.FontSize = 12;
        var zoomGroup = Ui.HStack(2, Ui.IconBtn("\uE738", _vm.ZoomOut, "Zoom out (Ctrl+-)", 12, new(6, 6, 6, 6)), zoomResetBtn, Ui.IconBtn("\uE710", _vm.ZoomIn, "Zoom in (Ctrl++)", 12, new(6, 6, 6, 6)));
        var (tiersBtn, itemsBtn, layoutBtn) = (DropBtn("Tiers", ShowTiersMenu, "Tier actions & options"), DropBtn("Items", ShowItemsMenu, "Item actions & thumbnail sizing"), Ui.IconBtn("\uE9E9", tip: "Layout, title & display options"));
        layoutBtn.Click += (_, _) => ShowLayoutOptions(layoutBtn);

        var saveBtn = DropBtn("Save", null, "Export .zip, save as PNG, or save as template", true, Ui.Menu(
            Ui.MenuItem("Export as .zip...", "\uEDE1", async () => { if (_vm.Document is { } d && await App.Services.FilePicker.PickZipToSaveAsync(d.Title) is { } f) await _workspace.ExportByIdAsync(d.Id, f.Path); }),
            Ui.MenuItem("Save as PNG...", "\uEB9F", () => { _ = ExportPngAsync(); }),
            Ui.MenuItem("Save as Template...", "\uE8F1", async () => { if (_vm.Document is { } d && await Dialogs.ShowSaveAsTemplateAsync(XamlRoot, d.Title, d.Description, d.Category, d.Items.Count) is { } r) await _workspace.SaveAsTemplateAsync(r.Name, r.Description, r.IncludeItems, r.Category); })));

        var moreBtn = Ui.IconBtn("\uE712", tip: "More list actions");
        moreBtn.Flyout = Ui.Menu(
            Ui.MenuItem("Duplicate list", null, () => { if (_vm.Document is { } d) _ = _runSafe(() => _workspace.DuplicateByIdAsync(d.Id)); }), new MenuFlyoutSeparator(),
            Ui.MenuItem("Delete list", null, async () => { if (_vm.Document is { } d && await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete tier list?", $"Remove \"{d.Title}\"?")) await _runSafe(() => _workspace.DeleteByIdAsync(d.Id)); }),
            Ui.MenuItem("Delete list & stored items", null, async () => { if (_vm.Document is { } d && await UiHelpers.ConfirmDeleteListWithAssetsAsync(XamlRoot, d.Title)) await _runSafe(() => _workspace.DeleteByIdWithAssetsAsync(d.Id)); }));

        var toolbar = Ui.HStack(5, undoBtn, redoBtn, zoomGroup, Ui.IconBtn("\uE740", () => App.Services.SetFocusMode(true), "Focus mode (hide everything except tier list)"), tiersBtn, itemsBtn, layoutBtn, saveBtn, moreBtn).Align(v: VerticalAlignment.Center);
        _headerBar = Ui.Grid("*,Auto", colGap: 10, items: [(leftHeader, 0, 0), (toolbar, 0, 1)]);

        var selSummary = Ui.Text("", 14, bold: true).Align(v: VerticalAlignment.Center);
        var clearSelBtn = Ui.Btn("Clear", _vm.ClearTierSelection);
        var colorSelBtn = Ui.Btn("Change Color...", async () => { if (_vm.HasSelectedTiers && await Dialogs.ShowTierColorPickerAsync(XamlRoot, $"Change color for {_vm.SelectedTierCount} selected tier(s)", _vm.Tiers.FirstOrDefault(t => _vm.IsTierSelected(t.Id))?.ColorHex) is { } hex) await _vm.SetSelectedTiersColorAsync(hex); });
        var delSelBtn = Ui.Btn("Delete Selected", async () => { if (_vm.HasSelectedTiers && await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete selected tiers?", $"Delete {_vm.SelectedTierCount} selected tier(s)? Their items will move to the Unranked Pool (undoable with Ctrl+Z).")) await _vm.DeleteSelectedTiersAsync(); });
        _tierSelBar = Ui.Border(new Grid {
            Children = { Ui.HStack(8, selSummary, Ui.Btn("Select All", _vm.SelectAllTiers), clearSelBtn), Ui.HStack(8, colorSelBtn, delSelBtn, Ui.Btn("Done", () => _vm.IsTierSelectionMode = false, accent: true)).Align(HorizontalAlignment.Right) }
        }, "EzSecondaryCardBorderStyle", new(12, 8, 12, 8));

        var emptyUnranked = Ui.Text("No unranked items. Add files, create a text item, or drag items here.", 12, opacity: 0.52, center: true).Align(v: VerticalAlignment.Center);
        var trayBtns = Ui.HStack(6,
            Ui.Btn("+ Text Item", async () => { if (await Dialogs.ShowAddTextItemAsync(XamlRoot) is { } r) await _vm.AddTextItemAsync(r.Label, r.Notes); }),
            Ui.Btn("+ Add Files", async () => { var fs = await App.Services.FilePicker.PickFilesAsync(); if (fs.Count > 0) await _vm.AddFilesAsync(fs.Select(f => f.Path)); }, accent: true)).Align(HorizontalAlignment.Right);
        _unrankedTray = Ui.Border(Ui.Stack(8,
            new Grid { Children = { Ui.Text("Drop images or files anywhere here", 12, opacity: 0.55).Align(v: VerticalAlignment.Center), trayBtns } },
            new Grid { MinHeight = 88, MaxHeight = 180, Children = { emptyUnranked, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _unrankedHost } } }),
            "EzCardBorderStyle", new(12, 10, 12, 10));
        UiHelpers.AttachDrop(_unrankedTray, "Move to unranked", id => _vm.MutateAsync(d => d.UnplaceItem(id)), ps => _vm.AddFilesAsync(ps), p => _vm.AddBrowserDropAsync(p));

        _exitFocusBtn = Ui.Btn(Ui.HStack(6, Ui.Icon("\uE73F", 12), Ui.Text("Exit Focus", 12)), () => App.Services.SetFocusMode(false), "Exit Focus Mode (Esc)")
            .Align(HorizontalAlignment.Right, VerticalAlignment.Top, new(10), 0.72);
        _exitFocusBtn.Visibility = Visibility.Collapsed;

        _surface.EditItemRequested += (_, item) => _ = EditItemAsync(item); _surface.Bind(_vm); _vm.LayoutSurfaceInvalidated += RenderUnranked;
        var root = Ui.Grid(rows: "Auto,Auto,*,Auto", rowGap: 10, items: [(_headerBar, 0, 0), (_tierSelBar, 1, 0), (_surface, 2, 0), (_unrankedTray, 3, 0), (_exitFocusBtn, 0, 0)]);
        Grid.SetRowSpan(_exitFocusBtn, 4); Content = root;

        foreach (var (k, m, ign, act) in new (VirtualKey, VirtualKeyModifiers, bool, Action)[] {
            (VirtualKey.Z, VirtualKeyModifiers.Control, true, () => { _ = _vm.UndoAsync(); }), (VirtualKey.Y, VirtualKeyModifiers.Control, true, () => { _ = _vm.RedoAsync(); }),
            (VirtualKey.Add, VirtualKeyModifiers.Control, true, _vm.ZoomIn), ((VirtualKey)187, VirtualKeyModifiers.Control, true, _vm.ZoomIn),
            (VirtualKey.Subtract, VirtualKeyModifiers.Control, true, _vm.ZoomOut), ((VirtualKey)189, VirtualKeyModifiers.Control, true, _vm.ZoomOut),
            (VirtualKey.Number0, VirtualKeyModifiers.Control, true, _vm.ResetZoom), (VirtualKey.NumberPad0, VirtualKeyModifiers.Control, true, _vm.ResetZoom),
            (VirtualKey.Escape, VirtualKeyModifiers.None, false, () => { if (App.Services.IsFocusMode) App.Services.SetFocusMode(false); else if (_vm.IsTierSelectionMode) _vm.IsTierSelectionMode = false; })
        }) {
            var ka = new KeyboardAccelerator { Key = k, Modifiers = m };
            ka.Invoked += (_, a) => { if (ign && XamlRoot is not null && FocusManager.GetFocusedElement(XamlRoot) is TextBox) return; a.Handled = true; act(); };
            KeyboardAccelerators.Add(ka);
        }

        void Sync() {
            syncing = true;
            try { var d = _vm.Document; if (titleBox.Text != (d?.Title ?? "")) titleBox.Text = d?.Title ?? ""; if (descBox.Text != (d?.Description ?? "")) descBox.Text = d?.Description ?? ""; if (catBox.Text != (d?.Category ?? "")) catBox.Text = d?.Category ?? ""; }
            finally { syncing = false; }
            iconImg.Source = _vm.IconImage; iconWrap.Visibility = Ui.Vis(_vm.HasIcon); iconPh.Visibility = Ui.Vis(!_vm.HasIcon); clearIconItem.IsEnabled = _vm.HasIcon;
            undoBtn.IsEnabled = _vm.CanUndo; redoBtn.IsEnabled = _vm.CanRedo; zoomResetBtn.Content = _vm.ZoomPercentText;
            tiersBtn.Visibility = Ui.Vis(_vm.SupportsTiersMenu); _tierSelBar.Visibility = Ui.Vis(!App.Services.IsFocusMode && _vm.IsTierSelectionMode);
            selSummary.Text = _vm.SelectedTierSummaryText; clearSelBtn.IsEnabled = colorSelBtn.IsEnabled = delSelBtn.IsEnabled = _vm.HasSelectedTiers;
            emptyUnranked.Visibility = Ui.Vis(!_vm.HasUnrankedItems);
        }
        void SyncFocus(object? s, bool on) {
            if (on) _vm.IsTierSelectionMode = false;
            _headerBar.Visibility = _unrankedTray.Visibility = Ui.Vis(!on); _tierSelBar.Visibility = Ui.Vis(!on && _vm.IsTierSelectionMode); _exitFocusBtn.Visibility = Ui.Vis(on);
        }

        _vm.StateChanged += Sync;
        Loaded += (_, _) => { App.Services.FocusModeChanged += SyncFocus; SyncFocus(null, App.Services.IsFocusMode); Sync(); };
        Unloaded += (_, _) => App.Services.FocusModeChanged -= SyncFocus;
        Sync(); RenderUnranked();
    }

    private void RenderUnranked() {
        _unrankedHost.Children.Clear();
        if (_vm.Document is not { UnrankedItemIds.Count: > 0 } doc) return;
        var ar = doc.LayoutOptions.ItemAspectRatio;
        _unrankedHost.Children.Add(UiHelpers.BuildWrappingGrid(doc.UnrankedItemIds
            .Select(id => _vm.ItemViewModels.TryGetValue(id, out var ivm) ? ivm : null).Where(x => x is not null)
            .Select(it => { var (tw, th) = LayoutMetadata.GetTileSize(it!.Model.CustomSize ?? _vm.EffectiveTileDimension, ar, it.NaturalAspectRatio); return UiHelpers.BuildTile(it, tw, th, _vm.ShowItemLabels, _vm, i => _ = EditItemAsync(i)); })));
    }

    private async Task EditItemAsync(TierItemViewModel item) {
        if (await Dialogs.ShowEditItemAsync(XamlRoot, App.Services, item.Model) is { } r) await _vm.UpdateItemAsync(item.Id, r.Label, r.Notes, r.AssetId, r.CoverAssetId);
    }

    private async Task ExportPngAsync() {
        if (_vm.Document is null || await App.Services.FilePicker.PickPngToSaveAsync(_vm.Document.Title) is not { } f) return;
        try { await _surface.SaveAsPngAsync(f.Path); App.Services.Notify("PNG saved", $"Saved image to {Path.GetFileName(f.Path)}.", InfoBarSeverity.Success); }
        catch (Exception ex) { App.Services.Notify("PNG export failed", ex.Message, InfoBarSeverity.Error); }
    }

    private void ShowTiersMenu(Button anchor) {
        if (_vm.Document is not { } doc) return;
        Flyout? flyout = null; var panel = new StackPanel { Spacing = 8, Width = 240 }; Button? selBtn = null, colorAllBtn = null;
        if (_vm.SupportsAddTier) {
            selBtn = Ui.Btn("Select Multiple Tiers", () => { flyout?.Hide(); _vm.IsTierSelectionMode = true; }, stretch: true); selBtn.IsEnabled = _vm.SupportsTierSelection;
            panel.Children.Add(Ui.Btn(_vm.AddTierButtonLabel, async () => { await _vm.AddTierAsync(); selBtn.IsEnabled = _vm.SupportsTierSelection; if (colorAllBtn is not null) colorAllBtn.IsEnabled = _vm.Tiers.Count > 0; }, stretch: true));
            panel.Children.Add(selBtn);
        }
        panel.Children.Add(UiHelpers.BuildAspectRatioCombo("Tier aspect ratio", doc.LayoutOptions.TierAspectRatio, true, _ => { }, a => _ = _vm.UpdateLayoutOptionsAsync(a), (o, p) => o.TierAspectRatio = p));
        var gridLabels = doc.Layout is TierListLayout.Grid or TierListLayout.AlignmentChart;
        panel.Children.Add(Ui.Toggle("Show tier labels", gridLabels ? doc.LayoutOptions.ShowGridTierLabels : doc.LayoutOptions.ShowTierLabels, on => _ = _vm.UpdateLayoutOptionsAsync(o => { if (gridLabels) o.ShowGridTierLabels = on; else o.ShowTierLabels = on; })));
        colorAllBtn = Ui.Btn("Change all tier colors...", async () => {
            flyout?.Hide();
            if (_vm.Document is { Tiers.Count: > 0 } cur && await Dialogs.ShowTierColorPickerAsync(XamlRoot, "Change color for all tiers", cur.Tiers[0].ColorHex) is { } hex) await _vm.MutateAsync(d => d.SetAllTiersColor(hex) > 0);
        }, stretch: true);
        colorAllBtn.IsEnabled = doc.Tiers.Count > 0; panel.Children.Add(colorAllBtn); flyout = Ui.ShowFlyout(anchor, panel);
    }

    private void ShowItemsMenu(Button anchor) {
        if (_vm.Document is not { } doc) return;
        Flyout? flyout = null; var panel = new StackPanel { Spacing = 8, Width = 270 };
        UiHelpers.AddThumbnailSizeControls(panel, doc.LayoutOptions, true, a => _ = _vm.UpdateLayoutOptionsAsync(a), _vm.TileDimension);
        panel.Children.Add(UiHelpers.BuildAspectRatioCombo("Item thumbnail aspect ratio", doc.LayoutOptions.ItemAspectRatio, true, _ => { }, a => _ = _vm.UpdateLayoutOptionsAsync(a), (o, p) => o.ItemAspectRatio = p));
        var resetAll = Ui.Btn("Reset All Items", () => { flyout?.Hide(); _ = _vm.MutateAsync(d => { d.ResetAllItemsToUnranked(); return true; }); }, "Move all ranked items back to unranked", stretch: true); resetAll.IsEnabled = _vm.HasPlacedItems;
        var resetSizes = Ui.Btn("Reset Sizes", () => { flyout?.Hide(); _ = _vm.ResetAllThumbnailSizesAsync(); }, "Reset all manually resized thumbnails to default", stretch: true); resetSizes.IsEnabled = _vm.HasCustomSizedItems;
        panel.Children.Add(resetAll); panel.Children.Add(resetSizes); flyout = Ui.ShowFlyout(anchor, panel);
    }

    private void ShowLayoutOptions(Button anchor) {
        if (_vm.Document is not { } doc) return;
        Flyout? flyout = null; var (layoutCombo, host) = (UiHelpers.BuildLayoutCombo("Layout", (int)doc.Layout), new StackPanel { Spacing = 8 });
        void Rebuild() {
            host.Children.Clear(); if (_vm.Document is not { } cur) return;
            var ed = UiHelpers.BuildLayoutOptionsEditor(cur.Layout, cur.LayoutOptions, true, a => _ = _vm.UpdateLayoutOptionsAsync(a), _vm.TileDimension, async () => {
                flyout?.Hide();
                if (await Dialogs.ShowTierColorPickerAsync(XamlRoot, "Choose title color", string.IsNullOrWhiteSpace(cur.LayoutOptions.TitleColorHex) ? null : cur.LayoutOptions.TitleColorHex) is { } hex)
                    await _vm.UpdateLayoutOptionsAsync(o => o.TitleColorHex = hex);
            }, false);
            foreach (var c in ed.Children.ToList()) { ed.Children.Remove(c); host.Children.Add(c); }
            if (cur.Layout == TierListLayout.Bracket) host.Children.Add(Ui.Btn("Clear bracket to unranked", () => { flyout?.Hide(); _ = _vm.MutateAsync(d => { d.ResetAllItemsToUnranked(); return true; }); }, stretch: true));
        }
        layoutCombo.SelectionChanged += async (_, _) => { var next = LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)]; if (_vm.Layout != next) await App.Services.RunSafeAsync(async () => { await _vm.SwitchLayoutAsync(next); Rebuild(); }); };
        Rebuild(); var panel = Ui.Stack(8, layoutCombo, host); panel.Width = 280;
        flyout = Ui.ShowFlyout(anchor, new ScrollViewer { MaxHeight = 560, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(0, 0, 8, 0), Content = panel });
    }
}
