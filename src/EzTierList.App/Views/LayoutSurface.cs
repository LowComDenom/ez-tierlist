using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.System;
using Windows.UI.Core;

namespace EzTierList.App.Views;

public sealed class LayoutSurface : ContentControl {
    private readonly Grid _viewport; private readonly RectangleGeometry _viewportClip = new(); private readonly Canvas _canvasHost = new();
    private readonly Border _exportContainer; private readonly CompositeTransform _transform = new(); private readonly Debouncer _pyramidResize = new(35);
    private UIElement? _layoutBody; private TierListEditorViewModel? _vm; private Guid? _lastDocId, _dragId, _swapHoverId;
    private FrameworkElement? _dragEl; private Border? _swapHoverTile;
    private double _dragX, _dragY, _dragW, _dragH, _panStartTx, _panStartTy; private Point _planeDragStart, _panStartPt;
    private bool _syncingZoom, _planeDragMoved, _isPanning, _panMoved;

    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public LayoutSurface() {
        HorizontalContentAlignment = HorizontalAlignment.Stretch; VerticalContentAlignment = VerticalAlignment.Stretch;
        _exportContainer = Ui.Border(style: "EzExportSurfaceBorderStyle", pad: new(16)); _exportContainer.RenderTransform = _transform;
        _canvasHost.Children.Add(_exportContainer);
        _viewport = new Grid { Background = ColorHelperEx.ToBrush("#00000000"), Clip = _viewportClip, Children = { _canvasHost } };
        _viewport.SizeChanged += (_, e) => {
            _viewportClip.Rect = new(0, 0, e.NewSize.Width, e.NewSize.Height); SyncContainerBounds();
            if (_vm?.Document?.Layout == TierListLayout.Pyramid) _pyramidResize.Run(Render);
        };
        AddHandler(PointerPressedEvent, new PointerEventHandler(OnPointerPressed), true); AddHandler(PointerMovedEvent, new PointerEventHandler(OnPointerMoved), true);
        AddHandler(PointerReleasedEvent, new PointerEventHandler(OnPointerEnded), true); AddHandler(PointerCaptureLostEvent, new PointerEventHandler(OnPointerEnded), true);
        AddHandler(PointerWheelChangedEvent, new PointerEventHandler(OnPointerWheel), true);
        AddHandler(RightTappedEvent, new RightTappedEventHandler((_, e) => { if (_panMoved) { e.Handled = true; _panMoved = false; } }), true);
        Content = _viewport;
    }

    private void OnPointerPressed(object s, PointerRoutedEventArgs e) {
        var cur = e.GetCurrentPoint(_viewport); if (!cur.Properties.IsRightButtonPressed || !IsEmptySpace(e.OriginalSource as DependencyObject)) return;
        _panStartPt = cur.Position; _panStartTx = _transform.TranslateX; _panStartTy = _transform.TranslateY; _isPanning = true; _panMoved = false;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeAll); CapturePointer(e.Pointer); e.Handled = true;
    }
    private void OnPointerMoved(object s, PointerRoutedEventArgs e) {
        if (!_isPanning) return; var cur = e.GetCurrentPoint(_viewport); if (!cur.Properties.IsRightButtonPressed) { EndPan(); return; }
        var (dx, dy) = (cur.Position.X - _panStartPt.X, cur.Position.Y - _panStartPt.Y); if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3) _panMoved = true;
        _transform.TranslateX = _panStartTx + dx; _transform.TranslateY = _panStartTy + dy; e.Handled = true;
    }
    private void OnPointerEnded(object s, PointerRoutedEventArgs e) { if (!_isPanning) return; EndPan(); e.Handled = true; }
    private void EndPan() { _isPanning = false; ProtectedCursor = null; ReleasePointerCaptures(); }

    private void OnPointerWheel(object s, PointerRoutedEventArgs e) {
        if (_vm?.Document is null) return; var cur = e.GetCurrentPoint(_viewport); var d = cur.Properties.MouseWheelDelta;
        if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down))
            ApplyZoom(Math.Round(Math.Clamp(_transform.ScaleX + (d > 0 ? 0.12 : -0.12), 0.5, 2.0), 2), cur.Position.X, cur.Position.Y, true);
        else if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down)) _transform.TranslateX += d * 0.65;
        else _transform.TranslateY += d * 0.65;
        e.Handled = true;
    }

    private void ApplyZoom(double z, double px, double py, bool syncVm) {
        if (Math.Abs(z - _transform.ScaleX) <= 0.001) return; var f = z / _transform.ScaleX;
        _transform.TranslateX = px - (px - _transform.TranslateX) * f; _transform.TranslateY = py - (py - _transform.TranslateY) * f; _transform.ScaleX = _transform.ScaleY = z;
        if (syncVm && _vm is not null) { _syncingZoom = true; try { _vm.SetZoom(z); } finally { _syncingZoom = false; } }
    }

    private bool IsEmptySpace(DependencyObject? src) {
        for (var c = src; c is not null && c != _exportContainer && c != _viewport && c != _canvasHost; c = VisualTreeHelper.GetParent(c))
            if (c is ButtonBase or TextBox or ComboBox or CheckBox or ScrollBar or Thumb || c is FrameworkElement { ContextFlyout: not null } or FrameworkElement { Tag: TileDropTag }) return false;
        return true;
    }

    public void Bind(TierListEditorViewModel vm) {
        if (_vm is not null) { _vm.LayoutSurfaceInvalidated -= OnInvalidated; _vm.ZoomChanged -= OnVmZoom; _vm.ViewResetRequested -= ResetTransform; }
        _vm = vm; _vm.LayoutSurfaceInvalidated += OnInvalidated; _vm.ZoomChanged += OnVmZoom; _vm.ViewResetRequested += ResetTransform;
        _lastDocId = _vm.Document?.Id; ResetTransform(); Render();
    }
    private void OnInvalidated() { if (_vm?.Document?.Id != _lastDocId) { _lastDocId = _vm?.Document?.Id; ResetTransform(); } Render(); }
    private void OnVmZoom() { if (_vm is not null && !_syncingZoom) ApplyZoom(Math.Clamp(_vm.ZoomLevel, 0.5, 2.0), _viewport.ActualWidth / 2, _viewport.ActualHeight / 2, false); }
    private void ResetTransform() {
        var dz = _vm?.DefaultZoomLevel ?? 1.0;
        _transform.ScaleX = _transform.ScaleY = dz; _transform.TranslateX = _transform.TranslateY = 0;
        if (_vm is not null && Math.Abs(_vm.ZoomLevel - dz) > 0.005) { _syncingZoom = true; try { _vm.SetZoom(dz); } finally { _syncingZoom = false; } }
    }

    private void SyncContainerBounds() {
        var (vw, vh) = (Math.Max(420, _viewport.ActualWidth - 16), Math.Max(440, _viewport.ActualHeight - 16));
        var (w, minW, h) = (_vm?.Document?.Layout ?? TierListLayout.Classic) switch {
            TierListLayout.Classic or TierListLayout.Grid => (vw, 0.0, double.NaN), TierListLayout.AlignmentChart => (double.NaN, vw, double.NaN),
            TierListLayout.Spectrum or TierListLayout.QuadrantChart => (vw, 0.0, vh), _ => (double.NaN, 0.0, double.NaN)
        };
        _exportContainer.Width = w; _exportContainer.MinWidth = minW; _exportContainer.Height = h; _exportContainer.MinHeight = 0;
    }

    public async Task SaveAsPngAsync(string filePath) {
        if (_exportContainer.ActualWidth <= 0 || _exportContainer.ActualHeight <= 0) throw new InvalidOperationException("There is no rendered tier list to export.");
        var (psx, psy, ptx, pty, pw, pmw, pClip) = (_transform.ScaleX, _transform.ScaleY, _transform.TranslateX, _transform.TranslateY, _exportContainer.Width, _exportContainer.MinWidth, _viewport.Clip);
        List<(Border Card, double Width)> savedWidths = [];
        try {
            _viewport.Clip = null; _transform.ScaleX = _transform.ScaleY = 1.0; _transform.TranslateX = _transform.TranslateY = 0; _exportContainer.UpdateLayout();
            if (_vm?.Document?.Layout == TierListLayout.Classic) {
                double maxX = 0;
                WalkWrapTiles(_exportContainer, t => { if (t.ActualWidth > 0) maxX = Math.Max(maxX, t.TransformToVisual(_exportContainer).TransformPoint(new(t.ActualWidth, 0)).X); });
                var minLW = _vm.Document.LayoutOptions.ShowTierLabels ? _vm.TierLabelWidth : 0;
                _exportContainer.Width = maxX > 0 ? Math.Min(_exportContainer.ActualWidth, Math.Ceiling(Math.Max(maxX + 26, minLW + 160))) : Math.Min(_exportContainer.ActualWidth, Math.Max(360, minLW + 240));
                _exportContainer.MinWidth = 0; _exportContainer.UpdateLayout();
            }
            else if (_vm?.Document?.Layout == TierListLayout.RankedList && _layoutBody is StackPanel rStack) {
                double maxW = 0; var cards = rStack.Children.OfType<Border>().ToList();
                foreach (var c in cards) if (c.Child is Grid cg && cg.Children.OfType<Grid>().FirstOrDefault()?.Children.FirstOrDefault() is StackPanel sp) maxW = Math.Max(maxW, sp.ActualWidth);
                var targetW = Math.Clamp(Math.Ceiling(maxW > 0 ? maxW + (_vm.Document.LayoutOptions.ShowTierLabels ? 82 : 0) + 44 : 420), 260, 760);
                foreach (var c in cards) { savedWidths.Add((c, c.Width)); c.Width = targetW; }
                _exportContainer.UpdateLayout();
            }
            await Task.Delay(50);
            var scale = Math.Max(_exportContainer.ActualWidth, _exportContainer.ActualHeight) is > 4096 and var ms ? 4096.0 / ms : 1.0;
            var rtb = new RenderTargetBitmap();
            if (scale < 1.0) await rtb.RenderAsync(_exportContainer, (int)Math.Round(_exportContainer.ActualWidth * scale), (int)Math.Round(_exportContainer.ActualHeight * scale));
            else await rtb.RenderAsync(_exportContainer);
            var pixels = (await rtb.GetPixelsAsync()).ToArray();
            await using var fs = File.Open(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            using var ras = fs.AsRandomAccessStream();
            var enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
            enc.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)rtb.PixelWidth, (uint)rtb.PixelHeight, 96, 96, pixels);
            await enc.FlushAsync();
        }
        finally {
            foreach (var (c, w) in savedWidths) c.Width = w;
            _exportContainer.Width = pw; _exportContainer.MinWidth = pmw;
            _transform.ScaleX = psx; _transform.ScaleY = psy; _transform.TranslateX = ptx; _transform.TranslateY = pty;
            _viewport.Clip = pClip; _exportContainer.UpdateLayout();
        }
    }

    private static void WalkWrapTiles(DependencyObject root, Action<FrameworkElement> visit) {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var c = VisualTreeHelper.GetChild(root, i); if (c is EzWrapPanel wp) foreach (var el in wp.Children.OfType<FrameworkElement>()) visit(el); else WalkWrapTiles(c, visit); }
    }

    public void Render() {
        if (_vm?.Document is not { } doc) { _layoutBody = null; _exportContainer.Child = null; return; }
        SyncContainerBounds();
        _layoutBody = doc.Layout switch {
            TierListLayout.Classic => RenderRows(doc, false), TierListLayout.Pyramid => RenderRows(doc, true),
            TierListLayout.Grid => RenderGrid(doc), TierListLayout.RankedList => RenderRanked(doc),
            TierListLayout.AlignmentChart => RenderAlignment(doc), TierListLayout.Bracket => RenderBracket(doc),
            TierListLayout.Spectrum => RenderPlane(doc, false), TierListLayout.QuadrantChart => RenderPlane(doc, true), _ => new Grid()
        };
        _exportContainer.Child = BuildTitleHeader(doc) is { } hdr ? Ui.Grid(rows: "Auto,*", items: [(hdr, 0, 0), (_layoutBody, 1, 0)]) : _layoutBody;
    }

    private static FrameworkElement? BuildTitleHeader(TierListDocument doc) {
        var o = doc.LayoutOptions;
        if (!o.ShowTitle || (string.IsNullOrWhiteSpace(doc.Title) && string.IsNullOrWhiteSpace(o.SubtitleText))) return null;
        var font = string.IsNullOrWhiteSpace(o.TitleFontFamily) ? null : new FontFamily(o.TitleFontFamily);
        var fg = string.IsNullOrWhiteSpace(o.TitleColorHex) ? null : ColorHelperEx.ToBrush(o.TitleColorHex);
        var style = o.TitleStyle == TitleFontStyle.Italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal;
        var sz = Math.Clamp(o.TitleFontSize, 12, 72);
        var hdr = Ui.Stack(4).Align(HorizontalAlignment.Stretch, margin: new(0, 0, 0, 14));
        TextBlock Make(string t, double s, Windows.UI.Text.FontWeight wt, double op) {
            var tb = Ui.Text(t.Trim(), s, opacity: op, wrap: true, center: true); tb.FontWeight = wt; tb.FontStyle = style;
            if (font is not null) tb.FontFamily = font; if (fg is not null) tb.Foreground = fg; return tb;
        }
        if (!string.IsNullOrWhiteSpace(doc.Title)) hdr.Children.Add(Make(doc.Title, sz, o.TitleStyle == TitleFontStyle.Bold ? FontWeights.Bold : FontWeights.Normal, 1));
        if (!string.IsNullOrWhiteSpace(o.SubtitleText)) hdr.Children.Add(Make(o.SubtitleText, Math.Max(11, Math.Round(sz * 0.52)), FontWeights.Normal, 0.72));
        return hdr;
    }

    private IEnumerable<TierItemViewModel> ItemsIn(TierRow tier) =>
        tier.ItemIds.Select(id => _vm!.ItemViewModels.TryGetValue(id, out var ivm) ? ivm : null).Where(x => x is not null)!;

    private UIElement RenderRows(TierListDocument doc, bool pyramid) {
        var (stack, avail) = (new StackPanel { Spacing = pyramid ? 8 : 6 }, Math.Max(420, _viewport.ActualWidth - 48));
        var (tierRatio, showLabel, count) = (LayoutMetadata.GetAspectRatio(doc.LayoutOptions.TierAspectRatio), doc.LayoutOptions.ShowTierLabels, doc.Tiers.Count);
        for (var i = 0; i < count; i++) {
            var cardW = pyramid ? Math.Clamp(avail * (count <= 1 ? 1.0 : 0.44 + 0.56 * i / (count - 1)), 280, avail) : double.NaN;
            var (baseH, pad) = (pyramid ? (doc.LayoutOptions.ItemSize ?? Math.Min(_vm!.TileDimension, 112)) : _vm!.EffectiveTileDimension, showLabel ? 44 : 12);
            var minH = pyramid ? (tierRatio.HasValue ? Math.Clamp(Math.Round(cardW / tierRatio.Value), 72, 360) : Math.Max(72.0, baseH + pad))
                : (tierRatio.HasValue ? Math.Clamp(Math.Round(_vm!.TierLabelWidth / tierRatio.Value), 64, 320) : Math.Max(68.0, baseH + 12));
            var itemH = doc.LayoutOptions.ItemSize ?? (tierRatio.HasValue ? Math.Max(48, minH - (pyramid ? pad : 12)) : baseH);
            var card = BuildTierCard(doc, doc.Tiers[i], minH, itemH, showLabel, pyramid, pyramid, pyramid ? 14 : 16, pyramid ? "Drop items here" : null, true, null);
            if (pyramid) { card.Width = cardW; card.HorizontalAlignment = HorizontalAlignment.Center; }
            stack.Children.Add(card);
        }
        return stack;
    }

    private UIElement RenderGrid(TierListDocument doc) {
        var (cols, tierRatio) = (Math.Clamp(doc.LayoutOptions.GridColumns, 2, 4), LayoutMetadata.GetAspectRatio(doc.LayoutOptions.TierAspectRatio));
        var estW = Math.Max(160, (Math.Max(420, _viewport.ActualWidth - 48) - (cols - 1) * 10) / cols);
        var (initMinH, baseDim, g) = (tierRatio.HasValue ? Math.Clamp(Math.Round(estW / tierRatio.Value), 96, 600) : 160, doc.LayoutOptions.ItemSize ?? Math.Min(_vm!.TileDimension, 124), new Grid { ColumnSpacing = 10, RowSpacing = 10 });
        for (var c = 0; c < cols; c++) g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        for (var r = 0; r < (int)Math.Ceiling(doc.Tiers.Count / (double)cols); r++) g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        for (var i = 0; i < doc.Tiers.Count; i++) {
            var card = BuildTierCard(doc, doc.Tiers[i], initMinH, baseDim, doc.LayoutOptions.ShowGridTierLabels, true, true, 13, "Drop here", true, tierRatio, Math.Max(baseDim, estW - 20));
            Grid.SetRow(card, i / cols); Grid.SetColumn(card, i % cols); g.Children.Add(card);
        }
        return g;
    }

    private UIElement RenderAlignment(TierListDocument doc) {
        var (cols, rows, showH) = (doc.LayoutOptions.AlignmentColumns, doc.LayoutOptions.AlignmentRows, doc.LayoutOptions.ShowAlignmentHeaders);
        var tierRatio = LayoutMetadata.GetAspectRatio(doc.LayoutOptions.TierAspectRatio);
        var estW = Math.Max(170, Math.Max(420, _viewport.ActualWidth - (showH ? 150 : 48)) / Math.Max(1, cols.Count));
        var (initMinH, baseDim, off, g) = (tierRatio.HasValue ? Math.Clamp(Math.Round(estW / tierRatio.Value), 96, 600) : 132, doc.LayoutOptions.ItemSize ?? Math.Min(_vm!.TileDimension, 100), showH ? 1 : 0, new Grid { ColumnSpacing = 6, RowSpacing = 6 });
        if (showH) g.ColumnDefinitions.Add(new() { Width = new(96) });
        for (var c = 0; c < cols.Count; c++) g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 170 });
        if (showH) g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        for (var r = 0; r < rows.Count; r++) g.RowDefinitions.Add(new() { Height = GridLength.Auto, MinHeight = initMinH });
        if (showH) for (var c = 0; c < cols.Count; c++) { var h = Ui.Border(Ui.Text(cols[c], 13, bold: true, center: true), "EzSubtlePillBorderStyle", new(8, 6, 8, 6)); Grid.SetColumn(h, c + 1); g.Children.Add(h); }
        for (var r = 0; r < rows.Count; r++) {
            if (showH) { var rh = Ui.Border(Ui.Text(rows[r], 13, bold: true, wrap: true, center: true).Align(v: VerticalAlignment.Center), "EzSubtlePillBorderStyle", new(8, 6, 8, 6)); Grid.SetRow(rh, r + 1); g.Children.Add(rh); }
            for (var c = 0; c < cols.Count; c++) {
                var idx = r * cols.Count + c; if (idx >= doc.Tiers.Count) continue;
                var cell = BuildTierCard(doc, doc.Tiers[idx], initMinH, baseDim, doc.LayoutOptions.ShowGridTierLabels, true, true, 13, "Drop here", false, tierRatio, Math.Max(baseDim, estW - 20));
                Grid.SetRow(cell, r + off); Grid.SetColumn(cell, c + off); g.Children.Add(cell);
            }
        }
        return g;
    }

    private Border BuildTierCard(TierListDocument doc, TierRow tier, double minH, double baseDim, bool showLabel,
        bool topBadge, bool centerTiles, double badgeSize, string? emptyHint, bool allowReorder, double? tierRatio, double maxTileW = double.MaxValue) {
        var selecting = allowReorder && _vm!.IsTierSelectionMode;
        var selected = selecting && _vm!.IsTierSelected(tier.Id);
        var card = Ui.Border(style: selected ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle"); card.MinHeight = minH;
        if (tierRatio.HasValue) card.SizeChanged += (_, e) => { if (e.NewSize.Width > 40) card.MinHeight = Math.Clamp(Math.Round(e.NewSize.Width / tierRatio.Value), 96, 600); };
        if (selecting) card.Tapped += (_, _) => _vm!.ToggleTierSelection(tier.Id);
        else UiHelpers.AttachDrop(card, $"Place in {tier.Name}", id => _vm!.MutateAsync(d => d.MoveItem(id, tier.Id)), ps => _vm!.AddFilesAsync(ps, tier.Id), p => _vm!.AddBrowserDropAsync(p, tier.Id));

        var (items, padOff) = (ItemsIn(tier).ToList(), showLabel ? 54 : 20);
        var tiles = items.Select(it => {
            var h = it.Model.CustomSize ?? (items.Count == 1 && tierRatio.HasValue && !doc.LayoutOptions.ItemSize.HasValue ? Math.Max(baseDim, minH - padOff - (_vm!.ShowItemLabels && it.HasLabel ? 20 : 0)) : baseDim);
            var (tw, th) = LayoutMetadata.GetTileSizeForHeight(h, doc.LayoutOptions.ItemAspectRatio, it.NaturalAspectRatio, maxTileW);
            return UiHelpers.BuildTile(it, tw, th, _vm!.ShowItemLabels, _vm, x => EditItemRequested?.Invoke(this, x), !selecting);
        }).ToList();

        var body = new Grid { Padding = topBadge ? new(8) : new(8, 6, 8, 6), MinHeight = topBadge ? Math.Max(56, minH - (showLabel ? 34 : 0)) : minH, IsHitTestVisible = !selecting };
        if (tiles.Count > 0) body.Children.Add(UiHelpers.BuildWrappingGrid(tiles, centerTiles).Align(v: VerticalAlignment.Center));
        else if (emptyHint is not null) body.Children.Add(Ui.Text(emptyHint, 11, opacity: 0.44, center: true).Align(v: VerticalAlignment.Center));

        if (showLabel) {
            var badge = BuildTierBadge(tier, badgeSize, selecting, selected, allowReorder, topBadge);
            if (!topBadge) { badge.Width = _vm!.TierLabelWidth; badge.MinHeight = minH; }
            card.Child = topBadge ? Ui.Grid(rows: "Auto,*", items: [(badge, 0, 0), (body, 1, 0)]) : Ui.Grid(cols: "Auto,*", items: [(badge, 0, 0), (body, 0, 1)]);
        }
        else { var inner = new Grid { Children = { body } }; if (selecting) inner.Children.Add(SelectionOverlay(selected)); card.Child = inner; }
        return card;
    }

    private UIElement RenderRanked(TierListDocument doc) {
        var stack = Ui.Stack(6).Align(HorizontalAlignment.Left);
        var (tierRatio, showLabel, selecting) = (LayoutMetadata.GetAspectRatio(doc.LayoutOptions.TierAspectRatio), doc.LayoutOptions.ShowTierLabels, _vm!.IsTierSelectionMode);
        var defaultH = doc.LayoutOptions.ItemSize ?? (tierRatio.HasValue ? Math.Clamp(Math.Round(82 / tierRatio.Value) - 12, 56, 228) : _vm.TileDimension);
        var minH = tierRatio.HasValue ? Math.Clamp(Math.Round(82 / tierRatio.Value), 64, 240) : Math.Max(68.0, defaultH + 12);

        foreach (var tier in doc.Tiers) {
            var (occ, selected) = (ItemsIn(tier).FirstOrDefault(), selecting && _vm.IsTierSelected(tier.Id));
            var card = Ui.Border(style: selected ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle", w: 760); card.MinHeight = minH;
            if (selecting) card.Tapped += (_, _) => _vm.ToggleTierSelection(tier.Id);
            else UiHelpers.AttachDrop(card, occ is null ? $"Place in {tier.Name}" : $"Swap / place in {tier.Name}",
                id => occ is not null ? (id == occ.Id ? Task.CompletedTask : _vm.MutateAsync(d => d.SwapItems(id, occ.Id))) : _vm.MutateAsync(d => d.MoveItem(id, tier.Id)),
                ps => _vm.AddFilesAsync((string[])[ps[0]], tier.Id), p => _vm.AddBrowserDropAsync(p, tier.Id));

            var slot = new Grid { Padding = new(12, 6, 12, 6), IsHitTestVisible = !selecting };
            if (occ is null) slot.Children.Add(Ui.Text($"Drop one item for {tier.Name} (dragging between ranks swaps)", 12, opacity: 0.48, center: true).Align(v: VerticalAlignment.Center));
            else {
                var isTextOnly = occ.Thumbnail is null && !occ.HasAttachedFile;
                var row = Ui.HStack(12).Align(HorizontalAlignment.Center, VerticalAlignment.Center); row.Background = ColorHelperEx.ToBrush("#00000000");
                if (isTextOnly && !occ.HasNotes) {
                    if (occ.HasLabel) { var lbl = Ui.Text(occ.DisplayLabel, 15, bold: true, trim: true).Align(v: VerticalAlignment.Center); lbl.MaxWidth = 520; row.Children.Add(lbl); }
                    else row.Children.Add(Ui.Border(radius: 5, bg: ColorHelperEx.ToBrush(occ.AccentColorHex), w: 48, h: 32).Align(opacity: 0.25));
                }
                else {
                    var (tw, th) = LayoutMetadata.GetTileSizeForHeight(occ.Model.CustomSize ?? defaultH, doc.LayoutOptions.ItemAspectRatio, occ.NaturalAspectRatio, 560);
                    var tb = UiHelpers.BuildItemVisual(occ, tw, th, false, 20, 13, contrastFileIcon: true);
                    if (!selecting) UiHelpers.AttachResizeGrip(tb, row, row, true, null, null, tw, th, h => _ = _vm.SetItemCustomSizeAsync(occ.Id, h));
                    row.Children.Add(tb);
                    if (!string.IsNullOrWhiteSpace(occ.DisplayTitleOrFileName) || (!isTextOnly && occ.HasNotes)) {
                        var info = Ui.Stack(2).Align(v: VerticalAlignment.Center); info.MaxWidth = 360;
                        if (!string.IsNullOrWhiteSpace(occ.DisplayTitleOrFileName)) info.Children.Add(Ui.Text(occ.DisplayTitleOrFileName, 15, bold: true, trim: true));
                        if (!isTextOnly && occ.HasNotes) info.Children.Add(Ui.Text(occ.Notes, 12, opacity: 0.7, wrap: true, maxLines: 2, trim: true));
                        row.Children.Add(info);
                    }
                }
                if (!string.IsNullOrWhiteSpace(occ.ExtensionBadge))
                    row.Children.Add(Ui.Border(Ui.Text(occ.ExtensionBadge, 10, bold: true), "EzSmallBadgeBorderStyle", new(6, 2, 6, 2)).Align(v: VerticalAlignment.Center));
                UiHelpers.AttachItemInteractions(row, occ, _vm, x => EditItemRequested?.Invoke(this, x), !selecting, allowSwapDrop: false, onUnplace: () => { _ = _vm.MutateAsync(d => d.MoveItem(occ.Id, null)); });
                slot.Children.Add(row);
            }
            if (showLabel) { var b = BuildTierBadge(tier, 18, selecting, selected, true, false); b.Width = 82; b.MinHeight = minH - 2; card.Child = Ui.Grid("82,*", items: [(b, 0, 0), (slot, 0, 1)]); }
            else { var g = new Grid { Children = { slot } }; if (selecting) g.Children.Add(SelectionOverlay(selected)); card.Child = g; }
            stack.Children.Add(card);
        }
        return stack;
    }

    private UIElement RenderBracket(TierListDocument doc) {
        var (rc, stack) = (doc.GetBracketRoundCount(), Ui.HStack(24).Align(v: VerticalAlignment.Top));
        for (var r = 0; r <= rc; r++) {
            var (isChamp, rem) = (r == rc, rc - r);
            var col = new StackPanel { Width = isChamp ? 220 : 210, Spacing = 10 };
            if (doc.LayoutOptions.ShowBracketRoundHeaders) col.Children.Add(Ui.Text(doc.LayoutOptions.GetBracketRoundHeader(r, rc), 12, bold: true, opacity: isChamp ? 0.95 : 0.7, center: true));
            var (area, matches) = (new Grid { MinHeight = Math.Max(220, (1 << rc) * 62) }, isChamp ? 1 : Math.Max(1, (1 << rem) / 2));
            for (var m = 0; m < matches; m++) area.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
            if (isChamp) area.Children.Add(BuildBracketSlot(doc, TierListDocument.MakeBracketSlotKey(r, 0), true).Align(v: VerticalAlignment.Center));
            else for (var m = 0; m < matches; m++) {
                var mc = Ui.Border(Ui.Stack(4, BuildBracketSlot(doc, TierListDocument.MakeBracketSlotKey(r, m * 2), false), BuildBracketSlot(doc, TierListDocument.MakeBracketSlotKey(r, m * 2 + 1), false)),
                    "EzSecondaryCardBorderStyle", new(6)).Align(v: VerticalAlignment.Center, margin: new(0, 6, 0, 6));
                Grid.SetRow(mc, m); area.Children.Add(mc);
            }
            col.Children.Add(area); stack.Children.Add(col);
        }
        return stack;
    }

    private Border BuildBracketSlot(TierListDocument doc, string key, bool isChamp) {
        var occ = doc.BracketSlots.TryGetValue(key, out var id) && _vm!.ItemViewModels.TryGetValue(id, out var ivm) ? ivm : null;
        var b = Ui.Border(style: isChamp ? "EzBracketChampionBorderStyle" : "EzCardBorderStyle", pad: new(8, 6, 8, 6), radius: 6); b.MinHeight = isChamp ? 76 : 48;
        UiHelpers.AttachDrop(b, occ is not null ? "Swap entrants" : (isChamp ? "Crown champion" : "Place entrant"),
            (d, sl) => occ is not null ? (d == occ.Id ? Task.CompletedTask : _vm!.MutateAsync(x => x.SwapItems(d, occ.Id, sl, key))) : _vm!.MutateAsync(x => x.SetBracketSlot(key, d)),
            ps => _vm!.AddFilesAsync(ps, bracketSlot: key), p => _vm!.AddBrowserDropAsync(p, bracketSlot: key));
        if (occ is null) {
            var es = Ui.HStack(6).Align(HorizontalAlignment.Center, VerticalAlignment.Center);
            if (isChamp) es.Children.Add(Ui.Icon("\uE734", 14, ColorHelperEx.ToBrush("#E5C07B")));
            es.Children.Add(Ui.Text(isChamp ? "Champion" : "Empty slot", 11, opacity: 0.45));
            b.Child = es; return b;
        }
        var labelOnly = occ.Thumbnail is null && !occ.HasAttachedFile && !occ.HasNotes;
        var slotH = doc.LayoutOptions.ItemSize.HasValue ? Math.Clamp(Math.Round(doc.LayoutOptions.ItemSize.Value * (isChamp ? 0.55 : 0.36)), 28, isChamp ? 120 : 84) : (isChamp ? 60 : 38);
        var (tw, th) = LayoutMetadata.GetTileSizeForHeight(slotH, doc.LayoutOptions.ItemAspectRatio, occ.NaturalAspectRatio, Math.Round(slotH * 1.75));
        var row = Ui.Grid($"{(labelOnly ? 0 : tw)},*,Auto", colGap: labelOnly ? 0 : 8);
        if (!labelOnly) row.Children.Add(UiHelpers.BuildItemVisual(occ, tw, th, false, 14, 9, isChamp ? "\uE734" : "\uE8A5", true, 2).Align(v: VerticalAlignment.Center));
        if (!string.IsNullOrWhiteSpace(occ.DisplayTitleOrFileName)) {
            var lbl = Ui.Text(occ.DisplayTitleOrFileName, isChamp ? 14 : 12, bold: isChamp, trim: true).Align(v: VerticalAlignment.Center);
            Grid.SetColumn(lbl, 1); row.Children.Add(lbl);
        }
        FrameworkElement right = isChamp ? Ui.Icon("\uE734", 16, ColorHelperEx.ToBrush("#E5C07B")).Align(v: VerticalAlignment.Center)
            : Ui.IconBtn("\uE72A", () => { _ = _vm!.MutateAsync(x => x.AdvanceBracketSlot(key)); }, "Advance winner", 11, new(6, 4, 6, 4));
        Grid.SetColumn(right, 2); row.Children.Add(right); b.Child = row;
        UiHelpers.AttachItemInteractions(b, occ, _vm!, x => EditItemRequested?.Invoke(this, x), allowSwapDrop: false, bracketSlot: key, showExplorer: false, allowResizeReset: false,
            unplaceLabel: "Clear slot", onUnplace: () => { _ = _vm!.MutateAsync(x => x.ClearBracketSlot(key)); },
            extraText: isChamp ? null : "Advance winner", extraAction: isChamp ? null : () => { _ = _vm!.MutateAsync(x => x.AdvanceBracketSlot(key)); });
        return b;
    }

    private UIElement RenderPlane(TierListDocument doc, bool is2D) {
        var (opts, canvas, plane) = (doc.LayoutOptions, new Canvas { Background = ColorHelperEx.ToBrush("#00000000") }, new Grid());
        var card = Ui.Border(style: "EzCardBorderStyle", pad: new(is2D ? 16 : 20)); card.MinHeight = is2D ? 440 : 320;
        var baseDim = opts.ItemSize ?? (is2D ? Math.Clamp(_vm!.TileDimension * 0.85, 76, 116) : Math.Clamp(_vm!.TileDimension, 84, 128));
        var (labelH, placedTiles) = (_vm!.ShowItemLabels ? 18 : 0, new List<(Guid Id, Border Tile)>());
        Border Pill(string t, bool w = false) {
            var tb = Ui.Text(t, is2D ? 12 : 13, bold: true, wrap: w, center: true); if (w) tb.MaxWidth = 92;
            return Ui.Border(tb, "EzSubtlePillBorderStyle", new(w ? 8 : 10, 4, w ? 8 : 10, 4));
        }
        static Rectangle AxisRect(double w, double h, double op, string style = "EzAxisTickRectStyle") {
            var r = new Rectangle { Style = Ui.Styled(style), Opacity = op, IsHitTestVisible = false };
            if (w > 0) r.Width = w; if (h > 0) r.Height = h; return r;
        }
        void ClearHover() { if (_swapHoverTile is not null) { _swapHoverTile.Opacity = 1.0; _swapHoverTile = null; } _swapHoverId = null; }

        void WireCanvas() {
            ClearHover(); placedTiles.Clear(); canvas.Children.Clear();
            var (w, h) = (plane.ActualWidth, plane.ActualHeight); if (w < 80 || h < 80) return;
            var placed = doc.ItemPositions.Where(k => _vm.ItemViewModels.ContainsKey(k.Key)).OrderBy(k => k.Value.X).ToList();
            void Add(UIElement el, double l, double t) { Canvas.SetLeft(el, l); Canvas.SetTop(el, t); canvas.Children.Add(el); }
            void Place(Guid id, ItemPosition pos, double tw, double th, double l, double t) {
                var tile = UiHelpers.BuildTile(_vm.ItemViewModels[id], tw, th, _vm.ShowItemLabels, _vm, it => EditItemRequested?.Invoke(this, it), false);
                tile.PointerPressed += (_, a) => {
                    if (!a.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) return;
                    _dragId = id; _dragEl = tile; _dragX = pos.X; _dragY = pos.Y; _dragW = tw; _dragH = th;
                    _planeDragStart = a.GetCurrentPoint(canvas).Position; _planeDragMoved = false;
                    Canvas.SetZIndex(tile, 100); canvas.CapturePointer(a.Pointer); a.Handled = true;
                };
                Add(tile, l, t); placedTiles.Add((id, tile));
            }
            if (!is2D) {
                var axisY = h - 22;
                var line = AxisRect(w, 3, 0.45); line.RadiusX = line.RadiusY = 2; Add(line, 0, axisY);
                for (var i = 0; i <= 4; i++) Add(AxisRect(2, i % 2 == 0 ? 14 : 8, i == 2 ? 0.55 : 0.3), i * w / 4 - 1, axisY - (i % 2 == 0 ? 5 : 2));
                for (var i = 0; i < placed.Count; i++) {
                    var ((id, pos), ivm) = (placed[i], _vm.ItemViewModels[placed[i].Key]);
                    var (tw, th) = LayoutMetadata.GetTileSize(ivm.Model.CustomSize ?? baseDim, opts.ItemAspectRatio, ivm.NaturalAspectRatio);
                    var (cx, top) = (Math.Clamp(pos.X, 0, 1) * Math.Max(1, w - tw) + tw / 2, Math.Max(6, axisY - th - 34 - (i % 2) * (th + 28)));
                    Add(AxisRect(2, Math.Max(6, axisY - top - 4), 0.55, "EzAxisStemRectStyle"), cx - 1, top + 4);
                    Add(new Ellipse { Width = 8, Height = 8, Style = Ui.Styled("EzAccentDotEllipseStyle"), IsHitTestVisible = false }, cx - 4, axisY - 2);
                    Place(id, pos, tw, th, cx - tw / 2, top);
                }
            }
            else foreach (var (id, pos) in placed) {
                var ivm = _vm.ItemViewModels[id]; var (tw, th) = LayoutMetadata.GetTileSize(ivm.Model.CustomSize ?? baseDim, opts.ItemAspectRatio, ivm.NaturalAspectRatio);
                Place(id, pos, tw, th, Math.Clamp(pos.X, 0, 1) * Math.Max(1, w - tw), Math.Clamp(pos.Y, 0, 1) * Math.Max(1, h - th - (_vm.ShowItemLabels && ivm.HasLabel ? 18 : 0)));
            }
        }

        canvas.PointerMoved += (_, a) => {
            if (_dragId is null || _dragEl is null) return; var pt = a.GetCurrentPoint(canvas).Position;
            if (!_planeDragMoved && Math.Abs(pt.X - _planeDragStart.X) <= 3 && Math.Abs(pt.Y - _planeDragStart.Y) <= 3) return;
            _planeDragMoved = true; var (uw, uh) = (Math.Max(1, plane.ActualWidth - _dragW), Math.Max(1, plane.ActualHeight - _dragH - labelH));
            _dragX = Math.Clamp((pt.X - _dragW / 2) / uw, 0, 1); _dragY = is2D ? Math.Clamp((pt.Y - _dragH / 2) / uh, 0, 1) : 0.5;
            Canvas.SetLeft(_dragEl, _dragX * uw); if (is2D) Canvas.SetTop(_dragEl, _dragY * uh);
            var hit = placedTiles.LastOrDefault(c => c.Id != _dragId
                && pt.X >= Canvas.GetLeft(c.Tile) && pt.X <= Canvas.GetLeft(c.Tile) + (c.Tile.ActualWidth > 0 ? c.Tile.ActualWidth : c.Tile.Width)
                && pt.Y >= Canvas.GetTop(c.Tile) && pt.Y <= Canvas.GetTop(c.Tile) + (c.Tile.ActualHeight > 0 ? c.Tile.ActualHeight : c.Tile.Height));
            if (hit.Tile != _swapHoverTile) { ClearHover(); if (hit.Tile is not null) { _swapHoverTile = hit.Tile; _swapHoverId = hit.Id; _swapHoverTile.Opacity = 0.65; } }
        };
        canvas.PointerReleased += async (_, a) => {
            if (_dragId is not { } id) return; var (x, y, moved, hover) = (_dragX, _dragY, _planeDragMoved, _swapHoverId);
            if (_dragEl is not null) Canvas.SetZIndex(_dragEl, 0); ClearHover(); _dragId = null; _dragEl = null; _planeDragMoved = false; canvas.ReleasePointerCaptures();
            if (!moved) return; if (hover is { } swapId) { await _vm.MutateAsync(d => d.SwapItems(id, swapId)); return; }
            if (XamlRoot?.Content is UIElement rootEl)
                foreach (var el in VisualTreeHelper.FindElementsInHostCoordinates(a.GetCurrentPoint(null).Position, rootEl))
                    if (el is FrameworkElement { Tag: TileDropTag tag } && tag.ItemId != id) { await _vm.MutateAsync(d => d.SwapItems(id, tag.ItemId)); return; }
            await _vm.MutateAsync(d => d.SetItemPosition(id, x, y));
        };
        canvas.PointerCaptureLost += (_, _) => { if (_dragEl is not null) Canvas.SetZIndex(_dragEl, 0); ClearHover(); _dragId = null; _dragEl = null; _planeDragMoved = false; };

        if (is2D) {
            var pb = Ui.Border(plane, "EzTileBorderStyle", radius: 8);
            if (opts.ShowQuadrantLabels)
                foreach (var (h, v, i) in new[] { (HorizontalAlignment.Left, VerticalAlignment.Top, 0), (HorizontalAlignment.Right, VerticalAlignment.Top, 1), (HorizontalAlignment.Left, VerticalAlignment.Bottom, 2), (HorizontalAlignment.Right, VerticalAlignment.Bottom, 3) }) {
                    var cl = Ui.Text(opts.QuadrantCornerLabels.ElementAtOrDefault(i) ?? "", 12, bold: true, opacity: 0.38).Align(h, v, new(12, 10, 12, 10));
                    cl.IsHitTestVisible = false; plane.Children.Add(cl);
                }
            plane.Children.Add(AxisRect(0, 2, 0.32).Align(v: VerticalAlignment.Center));
            plane.Children.Add(AxisRect(2, 0, 0.32).Align(HorizontalAlignment.Center));
            plane.Children.Add(canvas);
            card.Child = opts.ShowQuadrantLabels
                ? Ui.Grid("Auto,*,Auto", "Auto,*,Auto", 8, 8, (Pill(opts.QuadrantTopLabel).Align(HorizontalAlignment.Center), 0, 1), (Pill(opts.QuadrantBottomLabel).Align(HorizontalAlignment.Center), 2, 1),
                    (Pill(opts.QuadrantLeftLabel, true).Align(v: VerticalAlignment.Center), 1, 0), (Pill(opts.QuadrantRightLabel, true).Align(v: VerticalAlignment.Center), 1, 2), (pb, 1, 1))
                : pb;
        }
        else {
            plane.Children.Add(canvas);
            card.Child = opts.ShowSpectrumLabels
                ? Ui.Grid(rows: "*,Auto", rowGap: 8, items: [(plane, 0, 0), (new Grid { Children = { Pill(opts.SpectrumLeftLabel).Align(HorizontalAlignment.Left), Ui.Text("Drag items along the scale or drop from the Unranked Pool", 11, opacity: 0.5, center: true).Align(v: VerticalAlignment.Center), Pill(opts.SpectrumRightLabel).Align(HorizontalAlignment.Right) } }, 1, 0)])
                : plane;
        }
        plane.Loaded += (_, _) => WireCanvas(); plane.SizeChanged += (_, _) => WireCanvas();
        (double X, double Y) NormPt(Point pt) => (Math.Clamp((pt.X - baseDim / 2) / Math.Max(1, plane.ActualWidth - baseDim), 0, 1), is2D ? Math.Clamp((pt.Y - baseDim / 2) / Math.Max(1, plane.ActualHeight - baseDim - labelH), 0, 1) : 0.5);
        UiHelpers.AttachDropWithPoint(card, canvas, is2D ? "Place on quadrant chart" : "Place on spectrum",
            (id, _, pt) => { var (nx, ny) = NormPt(pt); return _vm.MutateAsync(d => d.SetItemPosition(id, nx, ny)); },
            (ps, pt) => _vm.AddFilesAsync(ps, pos: NormPt(pt)), (p, pt) => _vm.AddBrowserDropAsync(p, pos: NormPt(pt)));
        return card;
    }

    private Button BuildTierBadge(TierRow tier, double fontSize, bool selecting, bool selected, bool allowReorder, bool topBadge) {
        var txt = Ui.Text(tier.Name, fontSize, bold: true, wrap: true, center: true).Align(v: VerticalAlignment.Center);
        object content = selecting ? Ui.HStack(6, new CheckBox { IsChecked = selected, MinWidth = 0, Padding = new(0), IsHitTestVisible = false }, txt).Align(HorizontalAlignment.Center, VerticalAlignment.Center) : txt;
        var badge = new Button {
            Background = ColorHelperEx.ToBrush(tier.ColorHex), Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex), BorderThickness = new(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = content, CornerRadius = topBadge ? new(7, 7, 0, 0) : new(7, 0, 0, 7)
        };
        if (topBadge) { badge.HorizontalAlignment = HorizontalAlignment.Stretch; badge.Padding = new(10, 5, 10, 5); } else badge.VerticalAlignment = VerticalAlignment.Stretch;
        ToolTipService.SetToolTip(badge, selecting ? "Click to select/deselect tier" : "Click to edit tier");
        badge.Click += (_, _) => { if (selecting) _vm!.ToggleTierSelection(tier.Id); else UiHelpers.ShowTierEditFlyout(badge, _vm!, tier, allowReorder); };
        return badge;
    }

    private static CheckBox SelectionOverlay(bool sel) => new() { IsChecked = sel, MinWidth = 0, Padding = new(0), Margin = new(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
}
