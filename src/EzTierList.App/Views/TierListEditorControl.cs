using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace EzTierList.App.Views;

public sealed class TierListEditorControl : UserControl {
    private sealed class CursorBox : Grid {
        public CursorBox(InputSystemCursorShape shape) => ProtectedCursor = InputSystemCursor.Create(shape);
    }

    private readonly ListsWorkspaceViewModel _workspace;
    private readonly TierListEditorViewModel _vm;
    private readonly Func<Func<Task>, Task> _runSafe;
    private readonly LayoutSurface _surface = new();
    private readonly Grid _unrankedHost = new(), _headerBar, _workArea, _dockGrid, _dockSlot = new(), _floatFrame = new();
    private readonly Canvas _floatCanvas = new();
    private readonly Border _tierSelBar, _unrankedTray, _dockPreview;
    private readonly Button _exitFocusBtn;

    private string _poolDock;
    private double _poolW, _poolH, _poolX, _poolY;
    private bool _movingPool, _poolMoved;
    private Point _moveStartPt, _moveGrabOffset;
    private string? _hoverDock;
    private bool _resizingPool;
    private int _rzDx, _rzDy;
    private Point _rzStartPt;
    private double _rzOrigW, _rzOrigH, _rzOrigX, _rzOrigY;
    private int _lastUnrankedHash;

    public TierListEditorControl(ListsWorkspaceViewModel workspace, Func<Func<Task>, Task> runSafe) {
        _workspace = workspace; _vm = workspace.Editor; _runSafe = runSafe; var syncing = false;
        var winCfg = App.Services.Config.Window;
        (_poolDock, _poolW, _poolH, _poolX, _poolY) = (winCfg.PoolDock, winCfg.PoolWidth, winCfg.PoolHeight, winCfg.PoolX, winCfg.PoolY);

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

        // Movable + resizable Unranked Pool
        var emptyUnranked = Ui.Text("No unranked items. Add files, create a text item, or drag items here.", 12, opacity: 0.52, wrap: true, center: true).Align(HorizontalAlignment.Center, VerticalAlignment.Center, new(8));
        var dockBtn = Ui.IconBtn("\uE8A7", tip: "Move / dock unranked pool", iconSize: 12, pad: new(6, 5, 6, 5));
        dockBtn.Flyout = Ui.Menu(
            Ui.MenuItem("Dock bottom", "\uE74B", () => SetPoolDock("bottom", true)),
            Ui.MenuItem("Dock top", "\uE74A", () => SetPoolDock("top", true)),
            Ui.MenuItem("Dock left", "\uE72B", () => SetPoolDock("left", true)),
            Ui.MenuItem("Dock right", "\uE72A", () => SetPoolDock("right", true)),
            new MenuFlyoutSeparator(),
            Ui.MenuItem("Float freely", "\uE8A7", () => SetPoolDock("float", true)));

        var dragHandle = new CursorBox(InputSystemCursorShape.SizeAll) {
            Background = ColorHelperEx.ToBrush("#00000000"), VerticalAlignment = VerticalAlignment.Stretch,
            Children = { Ui.Grid("Auto,*", colGap: 6, items: [
                (Ui.Icon("\uE784", 12).Align(v: VerticalAlignment.Center, opacity: 0.55), 0, 0),
                (Ui.Text("Unranked · Drop files here", 12, opacity: 0.58, trim: true).Align(v: VerticalAlignment.Center), 0, 1)
            ]) }
        };
        ToolTipService.SetToolTip(dragHandle, "Drag to move or dock • Double-click to reset to bottom");
        dragHandle.DoubleTapped += (_, e) => { e.Handled = true; SetPoolDock("bottom", true); };

        var trayBtns = Ui.HStack(6,
            Ui.Btn("+ Text", async () => { if (await Dialogs.ShowAddTextItemAsync(XamlRoot) is { } r) await _vm.AddTextItemAsync(r.Label, r.Notes); }, "Add a text item", pad: new(8, 4, 8, 4)),
            Ui.Btn("+ Files", async () => { var fs = await App.Services.FilePicker.PickFilesAsync(); if (fs.Count > 0) await _vm.AddFilesAsync(fs.Select(f => f.Path)); }, "Add images or files", accent: true, pad: new(8, 4, 8, 4)),
            dockBtn).Align(HorizontalAlignment.Right, VerticalAlignment.Center);

        var trayHeader = Ui.Grid("*,Auto", colGap: 8, items: [(dragHandle, 0, 0), (trayBtns, 0, 1)]);
        var trayBody = new Grid { Children = { emptyUnranked, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _unrankedHost } } };
        _unrankedTray = Ui.Border(Ui.Grid(rows: "Auto,*", rowGap: 8, items: [(trayHeader, 0, 0), (trayBody, 1, 0)]), "EzCardBorderStyle", new(12, 8, 12, 10));
        UiHelpers.AttachDrop(_unrankedTray, "Move to unranked", id => _vm.MutateAsync(d => d.UnplaceItem(id)), ps => _vm.AddFilesAsync(ps), p => _vm.AddBrowserDropAsync(p));

        _dockPreview = Ui.Border(style: "EzDockPreviewBorderStyle");
        _dockPreview.IsHitTestVisible = false; _dockPreview.Visibility = Visibility.Collapsed;
        _dockGrid = Ui.Grid("Auto,*,Auto", "Auto,*,Auto", items: [(_surface, 1, 1)]);
        _workArea = new Grid { Children = { _dockGrid, _dockPreview, _floatCanvas } };

        WirePoolMove(dragHandle);
        _workArea.SizeChanged += (_, _) => ClampPoolLayout();
        ApplyPoolLayout();

        _exitFocusBtn = Ui.Btn(Ui.HStack(6, Ui.Icon("\uE73F", 12), Ui.Text("Exit Focus", 12)), () => App.Services.SetFocusMode(false), "Exit Focus Mode (Esc)")
            .Align(HorizontalAlignment.Right, VerticalAlignment.Top, new(10), 0.72);
        _exitFocusBtn.Visibility = Visibility.Collapsed;

        _surface.EditItemRequested += (_, item) => _ = EditItemAsync(item); _surface.Bind(_vm); _vm.LayoutSurfaceInvalidated += RenderUnranked;
        var root = Ui.Grid(rows: "Auto,Auto,*", rowGap: 10, items: [(_headerBar, 0, 0), (_tierSelBar, 1, 0), (_workArea, 2, 0), (_exitFocusBtn, 0, 0)]);
        Grid.SetRowSpan(_exitFocusBtn, 3); Content = root;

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
            _headerBar.Visibility = Ui.Vis(!on);
            _dockSlot.Visibility = Ui.Vis(!on && _poolDock != "float");
            _floatCanvas.Visibility = Ui.Vis(!on && _poolDock == "float");
            _tierSelBar.Visibility = Ui.Vis(!on && _vm.IsTierSelectionMode);
            _exitFocusBtn.Visibility = Ui.Vis(on);
        }

        _vm.StateChanged += Sync;
        void OnConfigChanged(object? s, EventArgs e) => DispatcherQueue.TryEnqueue(SyncPoolFromConfig);
        Loaded += (_, _) => { App.Services.FocusModeChanged += SyncFocus; App.Services.ConfigChanged += OnConfigChanged; SyncFocus(null, App.Services.IsFocusMode); SyncPoolFromConfig(); Sync(); };
        Unloaded += (_, _) => { App.Services.FocusModeChanged -= SyncFocus; App.Services.ConfigChanged -= OnConfigChanged; };
        Sync(); RenderUnranked();
    }

    private void SyncPoolFromConfig() {
        if (_movingPool || _resizingPool) return;
        var w = App.Services.Config.Window;
        if (_poolDock == w.PoolDock && Math.Abs(_poolW - w.PoolWidth) < 0.5 && Math.Abs(_poolH - w.PoolHeight) < 0.5 && Math.Abs(_poolX - w.PoolX) < 0.5 && Math.Abs(_poolY - w.PoolY) < 0.5) return;
        (_poolDock, _poolW, _poolH, _poolX, _poolY) = (w.PoolDock, w.PoolWidth, w.PoolHeight, w.PoolX, w.PoolY);
        ApplyPoolLayout();
    }

    private void SetPoolDock(string dock, bool persist) {
        _poolDock = dock;
        if (dock == "float" && (_poolX < 0 || _poolY < 0)) {
            var (aw, ah) = (_workArea.ActualWidth, _workArea.ActualHeight);
            _poolW = Math.Clamp(_poolW, 280, Math.Max(280, aw * 0.65)); _poolH = Math.Clamp(_poolH, 140, Math.Max(140, ah * 0.55));
            _poolX = Math.Max(12, aw - _poolW - 16); _poolY = Math.Max(12, ah - _poolH - 16);
        }
        ApplyPoolLayout(); if (persist) SavePoolState();
    }

    private void ApplyPoolLayout() {
        _dockGrid.Children.Remove(_dockSlot); _dockSlot.Children.Clear(); _dockSlot.RowDefinitions.Clear(); _dockSlot.ColumnDefinitions.Clear();
        _floatCanvas.Children.Clear(); _floatFrame.Children.Clear();
        _unrankedTray.Width = _unrankedTray.Height = _dockSlot.Width = _dockSlot.Height = double.NaN;
        var focus = App.Services.IsFocusMode;
        if (_poolDock == "float") {
            _unrankedTray.Style = Ui.Styled("EzFloatingPoolBorderStyle"); _floatFrame.Children.Add(_unrankedTray);
            AddFloatResize(InputSystemCursorShape.SizeWestEast, -1, 0, HorizontalAlignment.Left, VerticalAlignment.Stretch, 6, double.NaN);
            AddFloatResize(InputSystemCursorShape.SizeWestEast, 1, 0, HorizontalAlignment.Right, VerticalAlignment.Stretch, 6, double.NaN);
            AddFloatResize(InputSystemCursorShape.SizeNorthSouth, 0, -1, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 6);
            AddFloatResize(InputSystemCursorShape.SizeNorthSouth, 0, 1, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 6);
            AddFloatResize(InputSystemCursorShape.SizeNorthwestSoutheast, 1, 1, HorizontalAlignment.Right, VerticalAlignment.Bottom, 16, 16).Children.Add(Ui.Icon("\uE740", 9).Align(HorizontalAlignment.Right, VerticalAlignment.Bottom, new(0, 0, 3, 3), 0.5));
            _floatCanvas.Children.Add(_floatFrame); _dockSlot.Visibility = Visibility.Collapsed; _floatCanvas.Visibility = Ui.Vis(!focus); ClampPoolLayout(); return;
        }
        _unrankedTray.Style = Ui.Styled("EzCardBorderStyle");
        var horiz = _poolDock is "bottom" or "top";
        var grip = MakeSplitter(horiz, _poolDock switch { "bottom" => (0, -1), "top" => (0, 1), "left" => (1, 0), _ => (-1, 0) });
        if (horiz) {
            var isBot = _poolDock == "bottom";
            _dockSlot.RowDefinitions.Add(new() { Height = isBot ? GridLength.Auto : new(1, GridUnitType.Star) }); _dockSlot.RowDefinitions.Add(new() { Height = isBot ? new(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetRow(grip, isBot ? 0 : 1); Grid.SetRow(_unrankedTray, isBot ? 1 : 0);
            Grid.SetRow(_dockSlot, isBot ? 2 : 0); Grid.SetColumn(_dockSlot, 0); Grid.SetRowSpan(_dockSlot, 1); Grid.SetColumnSpan(_dockSlot, 3);
        }
        else {
            var isRight = _poolDock == "right";
            _dockSlot.ColumnDefinitions.Add(new() { Width = isRight ? GridLength.Auto : new(1, GridUnitType.Star) }); _dockSlot.ColumnDefinitions.Add(new() { Width = isRight ? new(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetColumn(grip, isRight ? 0 : 1); Grid.SetColumn(_unrankedTray, isRight ? 1 : 0);
            Grid.SetRow(_dockSlot, 0); Grid.SetColumn(_dockSlot, isRight ? 2 : 0); Grid.SetRowSpan(_dockSlot, 3); Grid.SetColumnSpan(_dockSlot, 1);
        }
        _dockSlot.Children.Add(grip); _dockSlot.Children.Add(_unrankedTray); _dockGrid.Children.Add(_dockSlot);
        _dockSlot.Visibility = Ui.Vis(!focus); _floatCanvas.Visibility = Visibility.Collapsed; ClampPoolLayout();
    }

    private CursorBox MakeSplitter(bool horiz, (int Dx, int Dy) dir) {
        var pill = Ui.Border(style: "EzSubtlePillBorderStyle", radius: 2, w: horiz ? 44 : 4, h: horiz ? 4 : 44).Align(HorizontalAlignment.Center, VerticalAlignment.Center, opacity: 0.65);
        var bar = new CursorBox(horiz ? InputSystemCursorShape.SizeNorthSouth : InputSystemCursorShape.SizeWestEast) { Background = ColorHelperEx.ToBrush("#00000000"), Height = horiz ? 10 : double.NaN, Width = horiz ? double.NaN : 10, Children = { pill } };
        ToolTipService.SetToolTip(bar, "Drag to resize unranked pool");
        bar.PointerEntered += (_, _) => pill.Opacity = 1; bar.PointerExited += (_, _) => { if (!_resizingPool) pill.Opacity = 0.65; };
        WireResize(bar, dir.Dx, dir.Dy); return bar;
    }

    private CursorBox AddFloatResize(InputSystemCursorShape shape, int dx, int dy, HorizontalAlignment h, VerticalAlignment v, double w, double ht) {
        var box = new CursorBox(shape) { Background = ColorHelperEx.ToBrush("#00000000"), HorizontalAlignment = h, VerticalAlignment = v, Width = w, Height = ht };
        WireResize(box, dx, dy); _floatFrame.Children.Add(box); return box;
    }

    private void WirePoolMove(UIElement handle) {
        handle.PointerPressed += (_, e) => {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
            _movingPool = true; _poolMoved = false; _hoverDock = null; _moveStartPt = e.GetCurrentPoint(_workArea).Position; _moveGrabOffset = e.GetCurrentPoint(_unrankedTray).Position;
            _workArea.CapturePointer(e.Pointer); e.Handled = true;
        };
        _workArea.PointerMoved += (_, e) => {
            var pt = e.GetCurrentPoint(_workArea).Position;
            if (_movingPool) {
                if (!e.GetCurrentPoint(_workArea).Properties.IsLeftButtonPressed) { EndMove(); return; }
                if (!_poolMoved && Math.Abs(pt.X - _moveStartPt.X) <= 6 && Math.Abs(pt.Y - _moveStartPt.Y) <= 6) return;
                _poolMoved = true;
                if (_poolDock != "float") {
                    _poolW = Math.Clamp(_poolDock is "left" or "right" ? _poolW : Math.Min(_workArea.ActualWidth * 0.55, 520), 280, Math.Max(280, _workArea.ActualWidth - 24));
                    _poolH = Math.Clamp(_poolDock is "bottom" or "top" ? _poolH : 220, 140, Math.Max(140, _workArea.ActualHeight - 24));
                    _moveGrabOffset = new(Math.Min(_moveGrabOffset.X, _poolW * 0.5), Math.Min(_moveGrabOffset.Y, 22)); _poolDock = "float"; ApplyPoolLayout();
                }
                _poolX = pt.X - _moveGrabOffset.X; _poolY = pt.Y - _moveGrabOffset.Y; ClampPoolLayout(); UpdateDockPreview(pt); e.Handled = true;
            }
            else if (_resizingPool) {
                if (!e.GetCurrentPoint(_workArea).Properties.IsLeftButtonPressed) { EndResize(); return; }
                var (dx, dy, aw, ah) = (pt.X - _rzStartPt.X, pt.Y - _rzStartPt.Y, Math.Max(320, _workArea.ActualWidth), Math.Max(240, _workArea.ActualHeight));
                if (_poolDock == "float") {
                    if (_rzDx > 0) _poolW = Math.Clamp(_rzOrigW + dx, 260, Math.Max(260, aw - _rzOrigX));
                    else if (_rzDx < 0) { var nw = Math.Clamp(_rzOrigW - dx, 260, _rzOrigX + _rzOrigW); _poolX = _rzOrigX + _rzOrigW - nw; _poolW = nw; }
                    if (_rzDy > 0) _poolH = Math.Clamp(_rzOrigH + dy, 128, Math.Max(128, ah - _rzOrigY));
                    else if (_rzDy < 0) { var nh = Math.Clamp(_rzOrigH - dy, 128, _rzOrigY + _rzOrigH); _poolY = _rzOrigY + _rzOrigH - nh; _poolH = nh; }
                }
                else { if (_rzDx != 0) _poolW = Math.Clamp(_rzOrigW + dx * _rzDx, 240, Math.Max(240, aw * 0.65)); if (_rzDy != 0) _poolH = Math.Clamp(_rzOrigH + dy * _rzDy, 112, Math.Max(112, ah * 0.7)); }
                ClampPoolLayout(); e.Handled = true;
            }
        };
        _workArea.PointerReleased += (_, e) => { if (_movingPool) { EndMove(); e.Handled = true; } else if (_resizingPool) { EndResize(); e.Handled = true; } };
        _workArea.PointerCaptureLost += (_, _) => { if (_movingPool) EndMove(); else if (_resizingPool) EndResize(); };
    }

    private void WireResize(UIElement h, int dx, int dy) => h.PointerPressed += (_, e) => {
        if (!e.GetCurrentPoint(h).Properties.IsLeftButtonPressed) return;
        _resizingPool = true; _rzDx = dx; _rzDy = dy; _rzStartPt = e.GetCurrentPoint(_workArea).Position; (_rzOrigW, _rzOrigH, _rzOrigX, _rzOrigY) = (_poolW, _poolH, _poolX, _poolY);
        _workArea.CapturePointer(e.Pointer); e.Handled = true;
    };

    private void UpdateDockPreview(Point pt) {
        var (aw, ah) = (_workArea.ActualWidth, _workArea.ActualHeight);
        _hoverDock = pt.Y >= ah - 26 ? "bottom" : pt.Y <= 26 ? "top" : pt.X <= 26 ? "left" : pt.X >= aw - 26 ? "right" : null;
        if (_hoverDock is null) { _dockPreview.Visibility = Visibility.Collapsed; return; }
        _dockPreview.Visibility = Visibility.Visible;
        _dockPreview.HorizontalAlignment = _hoverDock switch { "left" => HorizontalAlignment.Left, "right" => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch };
        _dockPreview.VerticalAlignment = _hoverDock switch { "top" => VerticalAlignment.Top, "bottom" => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch };
        _dockPreview.Width = _hoverDock is "left" or "right" ? Math.Clamp(_poolW, 240, Math.Max(240, aw * 0.45)) : double.NaN;
        _dockPreview.Height = _hoverDock is "top" or "bottom" ? Math.Clamp(_poolH, 112, Math.Max(112, ah * 0.45)) : double.NaN;
    }

    private void EndMove() {
        var (snap, moved) = (_hoverDock, _poolMoved); _movingPool = _poolMoved = false; _hoverDock = null; _dockPreview.Visibility = Visibility.Collapsed; _workArea.ReleasePointerCaptures();
        if (!moved) return; if (snap is not null) { _poolDock = snap; ApplyPoolLayout(); } SavePoolState();
    }
    private void EndResize() { _resizingPool = false; _workArea.ReleasePointerCaptures(); SavePoolState(); }

    private void ClampPoolLayout() {
        var (aw, ah) = (_workArea.ActualWidth, _workArea.ActualHeight);
        if (_poolDock == "float") {
            if (aw > 60 && ah > 60) {
                _poolW = Math.Clamp(_poolW, 260, Math.Max(260, aw)); _poolH = Math.Clamp(_poolH, 128, Math.Max(128, ah));
                if (_poolX < 0 || _poolY < 0) { _poolX = Math.Max(12, aw - _poolW - 16); _poolY = Math.Max(12, ah - _poolH - 16); }
                _poolX = Math.Clamp(_poolX, 0, Math.Max(0, aw - _poolW)); _poolY = Math.Clamp(_poolY, 0, Math.Max(0, ah - _poolH));
            }
            _floatFrame.Width = _poolW; _floatFrame.Height = _poolH; Canvas.SetLeft(_floatFrame, Math.Max(0, _poolX)); Canvas.SetTop(_floatFrame, Math.Max(0, _poolY));
        }
        else if (_poolDock is "bottom" or "top") { if (ah > 120) _poolH = Math.Clamp(_poolH, 112, Math.Max(112, ah * 0.7)); _dockSlot.Height = _poolH; }
        else { if (aw > 260) _poolW = Math.Clamp(_poolW, 240, Math.Max(240, aw * 0.65)); _dockSlot.Width = _poolW; }
    }

    private void SavePoolState() { var w = App.Services.Config.Window; w.PoolDock = _poolDock; w.PoolWidth = (int)Math.Round(_poolW); w.PoolHeight = (int)Math.Round(_poolH); w.PoolX = (int)Math.Round(_poolX); w.PoolY = (int)Math.Round(_poolY); App.Services.SaveConfig(); }

    private void RenderUnranked() {
        if (_vm.Document is not { UnrankedItemIds.Count: > 0 } doc) { _unrankedHost.Children.Clear(); _lastUnrankedHash = 0; return; }
        var ar = doc.LayoutOptions.ItemAspectRatio;
        var hc = new HashCode(); hc.Add(doc.Id); hc.Add(doc.UnrankedItemIds.Count); hc.Add(_vm.EffectiveTileDimension); hc.Add(ar); hc.Add(_vm.ShowItemLabels); hc.Add(_vm.IsTierSelectionMode);
        List<TierItemViewModel> list = new(doc.UnrankedItemIds.Count);
        foreach (var id in doc.UnrankedItemIds)
            if (_vm.ItemViewModels.TryGetValue(id, out var ivm)) {
                list.Add(ivm); hc.Add(ivm.Id); hc.Add(ivm.Model.Label); hc.Add(ivm.Model.Notes); hc.Add(ivm.Model.AssetId); hc.Add(ivm.Model.CoverAssetId); hc.Add(ivm.Model.CustomSize); hc.Add(ivm.Model.AccentColor); hc.Add(ivm.Thumbnail?.GetHashCode() ?? 0);
            }
        var hash = hc.ToHashCode();
        if (_unrankedHost.Children.Count > 0 && hash == _lastUnrankedHash) return;
        _lastUnrankedHash = hash; _unrankedHost.Children.Clear();
        _unrankedHost.Children.Add(UiHelpers.BuildWrappingGrid(list.Select(it => { var (tw, th) = LayoutMetadata.GetTileSize(it.Model.CustomSize ?? _vm.EffectiveTileDimension, ar, it.NaturalAspectRatio); return UiHelpers.BuildTile(it, tw, th, _vm.ShowItemLabels, _vm, i => _ = EditItemAsync(i)); })));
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
