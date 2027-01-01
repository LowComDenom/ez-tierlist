using System.Runtime.InteropServices.WindowsRuntime;
using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.System;
using Windows.UI.Core;

namespace EzTierList.App.Views;

public sealed class LayoutSurface : ContentControl
{
    private readonly Grid _viewport;
    private readonly RectangleGeometry _viewportClip = new();
    private readonly Canvas _canvasHost = new();
    private readonly Border _exportContainer;
    private readonly CompositeTransform _transform = new();
    private readonly Grid _host = new();
    private UIElement? _layoutBody;
    private TierListEditorViewModel? _vm;
    private Guid? _lastDocId;
    private bool _syncingZoom;
    private Guid? _dragId;
    private FrameworkElement? _dragEl;
    private double _dragX, _dragY, _dragW, _dragH;
    private Point _planeDragStart;
    private bool _planeDragMoved;
    private Border? _swapHoverTile;
    private Guid? _swapHoverId;
    private bool _isPanning, _panMoved;
    private Point _panStartPt;
    private double _panStartTx, _panStartTy;

    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public LayoutSurface()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        _exportContainer = new Border
        {
            Style = UiHelpers.Styled("EzExportSurfaceBorderStyle"),
            Padding = new(16),
            RenderTransform = _transform
        };

        _canvasHost.Children.Add(_exportContainer);
        _viewport = new Grid
        {
            Background = ColorHelperEx.ToBrush("#00000000"),
            Clip = _viewportClip,
            Children = { _canvasHost }
        };
        _viewport.SizeChanged += (_, e) =>
        {
            _viewportClip.Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height);
            SyncContainerBounds();
            if (_vm?.Document?.Layout == TierListLayout.Pyramid) Render();
        };

        AddHandler(PointerPressedEvent, new PointerEventHandler(OnSurfacePointerPressed), handledEventsToo: true);
        AddHandler(PointerMovedEvent, new PointerEventHandler(OnSurfacePointerMoved), handledEventsToo: true);
        AddHandler(PointerReleasedEvent, new PointerEventHandler(OnSurfacePointerEnded), handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, new PointerEventHandler(OnSurfacePointerEnded), handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, new PointerEventHandler(OnSurfacePointerWheel), handledEventsToo: true);
        AddHandler(RightTappedEvent, new RightTappedEventHandler(OnSurfaceRightTapped), handledEventsToo: true);

        Content = _viewport;
    }

    private void OnSurfacePointerPressed(object s, PointerRoutedEventArgs e)
    {
        var cur = e.GetCurrentPoint(_viewport);
        if (!cur.Properties.IsRightButtonPressed || !IsEmptySpace(e.OriginalSource as DependencyObject)) return;
        _panStartPt = cur.Position;
        _panStartTx = _transform.TranslateX;
        _panStartTy = _transform.TranslateY;
        _isPanning = true;
        _panMoved = false;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeAll);
        CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnSurfacePointerMoved(object s, PointerRoutedEventArgs e)
    {
        if (!_isPanning) return;
        var cur = e.GetCurrentPoint(_viewport);
        if (!cur.Properties.IsRightButtonPressed) { EndPan(); return; }
        var dx = cur.Position.X - _panStartPt.X;
        var dy = cur.Position.Y - _panStartPt.Y;
        if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3) _panMoved = true;
        _transform.TranslateX = _panStartTx + dx;
        _transform.TranslateY = _panStartTy + dy;
        e.Handled = true;
    }

    private void OnSurfacePointerEnded(object s, PointerRoutedEventArgs e)
    {
        if (!_isPanning) return;
        EndPan();
        e.Handled = true;
    }

    private void OnSurfaceRightTapped(object s, RightTappedRoutedEventArgs e)
    {
        if (_panMoved) { e.Handled = true; _panMoved = false; }
    }

    private void EndPan()
    {
        _isPanning = false;
        ProtectedCursor = null;
        ReleasePointerCaptures();
    }

    private void OnSurfacePointerWheel(object s, PointerRoutedEventArgs e)
    {
        if (_vm?.Document is null) return;
        var cur = e.GetCurrentPoint(_viewport);
        var delta = cur.Properties.MouseWheelDelta;
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);

        if (ctrl)
        {
            var newZoom = Math.Round(Math.Clamp(_transform.ScaleX + (delta > 0 ? 0.12 : -0.12), 0.5, 2.0), 2);
            if (Math.Abs(newZoom - _transform.ScaleX) > 0.001)
            {
                var factor = newZoom / _transform.ScaleX;
                _transform.TranslateX = cur.Position.X - (cur.Position.X - _transform.TranslateX) * factor;
                _transform.TranslateY = cur.Position.Y - (cur.Position.Y - _transform.TranslateY) * factor;
                _transform.ScaleX = _transform.ScaleY = newZoom;
                _syncingZoom = true;
                try { _vm.SetZoom(newZoom); }
                finally { _syncingZoom = false; }
            }
        }
        else if (shift) _transform.TranslateX += delta * 0.65;
        else _transform.TranslateY += delta * 0.65;

        e.Handled = true;
    }

    private bool IsEmptySpace(DependencyObject? src)
    {
        for (var cur = src; cur is not null && cur != _exportContainer && cur != _viewport && cur != _canvasHost; cur = VisualTreeHelper.GetParent(cur))
        {
            if (cur is ButtonBase or TextBox or ComboBox or CheckBox or ScrollBar or Thumb) return false;
            if (cur is FrameworkElement { ContextFlyout: not null }) return false;
        }
        return true;
    }

    public void Bind(TierListEditorViewModel vm)
    {
        if (_vm is not null)
        {
            _vm.LayoutSurfaceInvalidated -= OnInvalidated;
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.ViewResetRequested -= OnViewReset;
        }
        _vm = vm;
        _vm.LayoutSurfaceInvalidated += OnInvalidated;
        _vm.PropertyChanged += OnVmPropertyChanged;
        _vm.ViewResetRequested += OnViewReset;
        _lastDocId = _vm.Document?.Id;
        ResetTransform();
        Render();
    }

    private void OnInvalidated(object? s, EventArgs e)
    {
        if (_vm?.Document?.Id != _lastDocId) { _lastDocId = _vm?.Document?.Id; ResetTransform(); }
        Render();
    }

    private void OnViewReset(object? s, EventArgs e) => ResetTransform();

    private void ResetTransform()
    {
        _transform.ScaleX = _transform.ScaleY = 1.0;
        _transform.TranslateX = _transform.TranslateY = 0;
        if (_vm is not null && Math.Abs(_vm.ZoomLevel - 1.0) > 0.005)
        {
            _syncingZoom = true;
            try { _vm.SetZoom(1.0); }
            finally { _syncingZoom = false; }
        }
    }

    private void OnVmPropertyChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TierListEditorViewModel.ZoomLevel) || _vm is null || _syncingZoom) return;
        var target = Math.Clamp(_vm.ZoomLevel, 0.5, 2.0);
        if (Math.Abs(_transform.ScaleX - target) < 0.005) return;
        var cx = _viewport.ActualWidth / 2;
        var cy = _viewport.ActualHeight / 2;
        var factor = target / _transform.ScaleX;
        _transform.TranslateX = cx - (cx - _transform.TranslateX) * factor;
        _transform.TranslateY = cy - (cy - _transform.TranslateY) * factor;
        _transform.ScaleX = _transform.ScaleY = target;
    }

    private void SyncContainerBounds()
    {
        var vw = Math.Max(420, _viewport.ActualWidth - 16);
        var vh = Math.Max(440, _viewport.ActualHeight - 16);
        var layout = _vm?.Document?.Layout ?? TierListLayout.Classic;
        switch (layout)
        {
            case TierListLayout.Classic:
            case TierListLayout.Grid:
                _exportContainer.Width = vw; _exportContainer.MinWidth = 0;
                _exportContainer.Height = double.NaN; _exportContainer.MinHeight = 0;
                break;
            case TierListLayout.AlignmentChart:
                _exportContainer.Width = double.NaN; _exportContainer.MinWidth = vw;
                _exportContainer.Height = double.NaN; _exportContainer.MinHeight = 0;
                break;
            case TierListLayout.Spectrum:
            case TierListLayout.QuadrantChart:
                _exportContainer.Width = vw; _exportContainer.MinWidth = 0;
                _exportContainer.Height = vh; _exportContainer.MinHeight = 0;
                break;
            default: // RankedList, Pyramid, Bracket hug exact content size with zero empty space
                _exportContainer.Width = double.NaN; _exportContainer.MinWidth = 0;
                _exportContainer.Height = double.NaN; _exportContainer.MinHeight = 0;
                break;
        }
    }

    public async Task SaveAsPngAsync(string filePath)
    {
        if (_exportContainer.ActualWidth <= 0 || _exportContainer.ActualHeight <= 0)
            throw new InvalidOperationException("There is no rendered tier list to export.");

        var (psx, psy, ptx, pty) = (_transform.ScaleX, _transform.ScaleY, _transform.TranslateX, _transform.TranslateY);
        var (prevWidth, prevMinW) = (_exportContainer.Width, _exportContainer.MinWidth);
        var prevClip = _viewport.Clip;
        var savedCardWidths = new List<(Border Card, double Width)>();
        try
        {
            _viewport.Clip = null;
            _transform.ScaleX = _transform.ScaleY = 1.0;
            _transform.TranslateX = _transform.TranslateY = 0;
            _exportContainer.UpdateLayout();

            if (_vm?.Document?.Layout == TierListLayout.Classic)
            {
                double maxRightX = 0;
                WalkWrapTiles(_exportContainer, tile =>
                {
                    if (tile.ActualWidth <= 0) return;
                    var rx = tile.TransformToVisual(_exportContainer).TransformPoint(new Point(tile.ActualWidth, 0)).X;
                    if (rx > maxRightX) maxRightX = rx;
                });
                var minLabelW = _vm.Document.LayoutOptions.ShowTierLabels ? _vm.TierLabelWidth : 0;
                var targetW = maxRightX > 0
                    ? Math.Min(_exportContainer.ActualWidth, Math.Ceiling(Math.Max(maxRightX + 26, minLabelW + 160)))
                    : Math.Min(_exportContainer.ActualWidth, Math.Max(360, minLabelW + 240));
                _exportContainer.Width = targetW;
                _exportContainer.MinWidth = 0;
                _exportContainer.UpdateLayout();
            }
            else if (_vm?.Document?.Layout == TierListLayout.RankedList && _layoutBody is StackPanel rStack)
            {
                double maxItemW = 0;
                var cards = rStack.Children.OfType<Border>().ToList();
                foreach (var c in cards)
                    if (c.Child is Grid cg && cg.Children.OfType<Grid>().FirstOrDefault() is { } sg && sg.Children.FirstOrDefault() is StackPanel sp && sp.ActualWidth > maxItemW)
                        maxItemW = sp.ActualWidth;
                var badgeW = _vm.Document.LayoutOptions.ShowTierLabels ? 82 : 0;
                var targetW = Math.Clamp(Math.Ceiling(maxItemW > 0 ? maxItemW + badgeW + 44 : 420), 260, 760);
                foreach (var c in cards) { savedCardWidths.Add((c, c.Width)); c.Width = targetW; }
                _exportContainer.UpdateLayout();
            }
            await Task.Delay(50);

            var maxSide = Math.Max(_exportContainer.ActualWidth, _exportContainer.ActualHeight);
            var scale = maxSide > 4096 ? 4096.0 / maxSide : 1.0;
            var rtb = new RenderTargetBitmap();
            if (scale < 1.0)
                await rtb.RenderAsync(_exportContainer, (int)Math.Round(_exportContainer.ActualWidth * scale), (int)Math.Round(_exportContainer.ActualHeight * scale));
            else
                await rtb.RenderAsync(_exportContainer);

            var pixels = (await rtb.GetPixelsAsync()).ToArray();
            await using var fs = File.Open(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            using var ras = fs.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)rtb.PixelWidth, (uint)rtb.PixelHeight, 96, 96, pixels);
            await encoder.FlushAsync();
        }
        finally
        {
            foreach (var (card, w) in savedCardWidths) card.Width = w;
            _exportContainer.Width = prevWidth; _exportContainer.MinWidth = prevMinW;
            _transform.ScaleX = psx; _transform.ScaleY = psy;
            _transform.TranslateX = ptx; _transform.TranslateY = pty;
            _viewport.Clip = prevClip;
            _exportContainer.UpdateLayout();
        }
    }

    private static void WalkWrapTiles(DependencyObject root, Action<FrameworkElement> visit)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is EzWrapPanel wp)
            {
                foreach (var el in wp.Children.OfType<FrameworkElement>()) visit(el);
            }
            else WalkWrapTiles(child, visit);
        }
    }

    public void Render()
    {
        if (_vm?.Document is not { } doc) { _layoutBody = null; _exportContainer.Child = null; return; }
        SyncContainerBounds();
        var body = doc.Layout switch
        {
            TierListLayout.Classic => RenderRows(doc, pyramid: false),
            TierListLayout.Pyramid => RenderRows(doc, pyramid: true),
            TierListLayout.Grid => RenderGrid(doc),
            TierListLayout.RankedList => RenderRanked(doc),
            TierListLayout.AlignmentChart => RenderAlignment(doc),
            TierListLayout.Bracket => RenderBracket(doc),
            TierListLayout.Spectrum => RenderPlane(doc, is2D: false),
            TierListLayout.QuadrantChart => RenderPlane(doc, is2D: true),
            _ => _host
        };
        _layoutBody = body;

        if (BuildTitleHeader(doc) is { } header)
        {
            var wrapper = new Grid();
            wrapper.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            wrapper.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            wrapper.Children.Add(header);
            if (body is FrameworkElement fe) Grid.SetRow(fe, 1);
            wrapper.Children.Add(body);
            _exportContainer.Child = wrapper;
        }
        else
        {
            _exportContainer.Child = body;
        }
    }

    private static FrameworkElement? BuildTitleHeader(TierListDocument doc)
    {
        var opts = doc.LayoutOptions;
        if (!opts.ShowTitle) return null;
        var hasTitle = !string.IsNullOrWhiteSpace(doc.Title);
        var hasSub = !string.IsNullOrWhiteSpace(opts.SubtitleText);
        if (!hasTitle && !hasSub) return null;

        var font = string.IsNullOrWhiteSpace(opts.TitleFontFamily) ? null : new FontFamily(opts.TitleFontFamily);
        var fg = string.IsNullOrWhiteSpace(opts.TitleColorHex) ? null : ColorHelperEx.ToBrush(opts.TitleColorHex);
        var weight = opts.TitleStyle == TitleFontStyle.Bold ? FontWeights.Bold : FontWeights.Normal;
        var style = opts.TitleStyle == TitleFontStyle.Italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal;

        var header = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(0, 0, 0, 14),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        if (hasTitle)
        {
            var tb = new TextBlock
            {
                Text = doc.Title.Trim(),
                FontSize = Math.Clamp(opts.TitleFontSize, 12, 72),
                FontWeight = weight,
                FontStyle = style,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            if (font is not null) tb.FontFamily = font;
            if (fg is not null) tb.Foreground = fg;
            header.Children.Add(tb);
        }

        if (hasSub)
        {
            var sub = new TextBlock
            {
                Text = opts.SubtitleText.Trim(),
                FontSize = Math.Max(11, Math.Round(Math.Clamp(opts.TitleFontSize, 12, 72) * 0.52)),
                FontWeight = FontWeights.Normal,
                FontStyle = style,
                Opacity = 0.72,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            if (font is not null) sub.FontFamily = font;
            if (fg is not null) sub.Foreground = fg;
            header.Children.Add(sub);
        }

        return header;
    }

    private UIElement RenderRows(TierListDocument doc, bool pyramid)
    {
        var stack = new StackPanel { Spacing = pyramid ? 8 : 6 };
        var avail = Math.Max(420, _viewport.ActualWidth - 48);
        var tierRatio = LayoutMetadata.GetTierAspectRatio(doc.LayoutOptions.TierAspectRatio);
        var itemAr = doc.LayoutOptions.ItemAspectRatio;
        var showLabel = doc.LayoutOptions.ShowTierLabels;
        var selecting = _vm!.IsTierSelectionMode;
        var count = _vm.Tiers.Count;

        for (var i = 0; i < count; i++)
        {
            var tier = _vm.Tiers[i];
            var selected = selecting && _vm.IsTierSelected(tier.Id);
            var cardW = pyramid ? Math.Clamp(avail * (count <= 1 ? 1.0 : 0.44 + 0.56 * i / (count - 1)), 280, avail) : double.NaN;
            var baseH = pyramid ? (doc.LayoutOptions.ItemSize ?? Math.Min(_vm.TileDimension, 112)) : _vm.EffectiveTileDimension;
            var pyramidPad = showLabel ? 44 : 12;
            var minH = pyramid
                ? (tierRatio.HasValue ? Math.Clamp(Math.Round(cardW / tierRatio.Value), 72, 360) : Math.Max(72.0, baseH + pyramidPad))
                : (tierRatio.HasValue ? Math.Clamp(Math.Round(tier.LabelWidth / tierRatio.Value), 64, 320) : Math.Max(68.0, baseH + 12));
            var targetH = doc.LayoutOptions.ItemSize ?? (tierRatio.HasValue ? Math.Max(48, minH - (pyramid ? pyramidPad : 12)) : baseH);

            var card = new Border { Style = UiHelpers.Styled(selected ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle"), MinHeight = minH };
            if (pyramid) { card.Width = cardW; card.HorizontalAlignment = HorizontalAlignment.Center; }
            if (selecting) card.Tapped += (_, _) => _vm.ToggleTierSelection(tier.Id);
            else UiHelpers.AttachDrop(card, $"Place in {tier.Name}", id => _vm.MoveItemAsync(id, tier.Id), ps => _vm.AddFilesAsync(ps, tier.Id), p => _vm.AddBrowserDropAsync(p, tier.Id));

            var g = new Grid();
            var tiles = tier.Items.Select(it =>
            {
                var (tw, th) = LayoutMetadata.GetTileSizeForHeight(it.Model.CustomSize ?? targetH, itemAr, it.NaturalAspectRatio);
                return UiHelpers.BuildTile(it, tw, th, _vm.ShowItemLabels, _vm, x => EditItemRequested?.Invoke(this, x), nativeDrag: !selecting);
            }).ToList();

            var body = new Grid { Padding = new(8, 6, 8, 6), MinHeight = pyramid ? Math.Max(56, minH - (showLabel ? 34 : 0)) : minH, IsHitTestVisible = !selecting };
            if (tiles.Count > 0)
            {
                var ic = UiHelpers.BuildWrappingGrid(tiles, centerLines: pyramid);
                ic.VerticalAlignment = VerticalAlignment.Center;
                body.Children.Add(ic);
            }
            else if (pyramid)
                body.Children.Add(new TextBlock { Text = "Drop items here", FontSize = 11, Opacity = 0.45, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });

            if (showLabel)
            {
                var badge = new Button
                {
                    Background = ColorHelperEx.ToBrush(tier.ColorHex), Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
                    BorderThickness = new(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                    Content = BuildTierHeaderContent(tier.Name, pyramid ? 14 : 16, selecting, selected)
                };
                ToolTipService.SetToolTip(badge, selecting ? "Click to select/deselect tier" : "Click to edit tier");
                badge.Click += (_, _) => { if (selecting) _vm.ToggleTierSelection(tier.Id); else UiHelpers.ShowTierEditFlyout(badge, _vm, tier); };

                if (pyramid)
                {
                    g.RowDefinitions.Add(new() { Height = GridLength.Auto }); g.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
                    badge.HorizontalAlignment = HorizontalAlignment.Stretch; badge.Padding = new(10, 5, 10, 5); badge.CornerRadius = new(7, 7, 0, 0);
                    g.Children.Add(badge); Grid.SetRow(body, 1); g.Children.Add(body);
                }
                else
                {
                    g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
                    badge.Width = tier.LabelWidth; badge.MinHeight = minH; badge.VerticalAlignment = VerticalAlignment.Stretch; badge.CornerRadius = new(7, 0, 0, 7);
                    g.Children.Add(badge); Grid.SetColumn(body, 1); g.Children.Add(body);
                }
            }
            else
            {
                g.Children.Add(body);
                if (selecting)
                    g.Children.Add(new CheckBox { IsChecked = selected, MinWidth = 0, Padding = new(0), Margin = new(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
            }
            card.Child = g;
            stack.Children.Add(card);
        }
        return stack;
    }

    private UIElement RenderGrid(TierListDocument doc)
    {
        var cols = Math.Clamp(doc.LayoutOptions.GridColumns, 2, 4);
        var tierRatio = LayoutMetadata.GetTierAspectRatio(doc.LayoutOptions.TierAspectRatio);
        var availW = Math.Max(420, _viewport.ActualWidth - 48);
        var estCardW = Math.Max(160, (availW - (cols - 1) * 10) / cols);
        var initMinH = tierRatio.HasValue ? Math.Clamp(Math.Round(estCardW / tierRatio.Value), 96, 600) : 160;

        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        for (var c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        for (var r = 0; r < (int)Math.Ceiling(_vm!.Tiers.Count / (double)cols); r++) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });

        var baseDim = doc.LayoutOptions.ItemSize ?? Math.Min(_vm!.TileDimension, 124);
        for (var i = 0; i < _vm!.Tiers.Count; i++)
        {
            var card = BuildBucketCard(doc, _vm.Tiers[i], initMinH, estCardW, baseDim, allowReorder: true, tierRatio);
            Grid.SetRow(card, i / cols); Grid.SetColumn(card, i % cols); grid.Children.Add(card);
        }
        return grid;
    }

    private UIElement RenderRanked(TierListDocument doc)
    {
        var stack = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Left };
        var tierRatio = LayoutMetadata.GetTierAspectRatio(doc.LayoutOptions.TierAspectRatio);
        var defaultItemH = doc.LayoutOptions.ItemSize ?? (tierRatio.HasValue ? Math.Clamp(Math.Round(82 / tierRatio.Value) - 12, 56, 228) : _vm!.TileDimension);
        var minH = tierRatio.HasValue ? Math.Clamp(Math.Round(82 / tierRatio.Value), 64, 240) : Math.Max(68.0, defaultItemH + 12);
        var showLabel = doc.LayoutOptions.ShowTierLabels;
        var selecting = _vm!.IsTierSelectionMode;

        foreach (var tier in _vm.Tiers)
        {
            var occ = tier.Items.FirstOrDefault();
            var selected = selecting && _vm.IsTierSelected(tier.Id);
            var card = new Border { Width = 760, MinHeight = minH, Style = UiHelpers.Styled(selected ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle") };
            if (selecting) card.Tapped += (_, _) => _vm.ToggleTierSelection(tier.Id);
            else UiHelpers.AttachDrop(card, occ is null ? $"Place in {tier.Name}" : $"Swap / place in {tier.Name}",
                id => occ is not null ? (id == occ.Id ? Task.CompletedTask : _vm.SwapItemsAsync(id, occ.Id)) : _vm.MoveItemAsync(id, tier.Id),
                ps => _vm.AddFilesAsync(new[] { ps[0] }, tier.Id),
                p => _vm.AddBrowserDropAsync(p, tier.Id));

            var g = new Grid();
            if (showLabel)
            {
                g.ColumnDefinitions.Add(new() { Width = new(82) }); g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
                var badge = new Button
                {
                    Width = 82, MinHeight = minH - 2, VerticalAlignment = VerticalAlignment.Stretch, BorderThickness = new(0), CornerRadius = new(7, 0, 0, 7),
                    Background = ColorHelperEx.ToBrush(tier.ColorHex), Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
                    Content = BuildTierHeaderContent(tier.Name, 18, selecting, selected)
                };
                badge.Click += (_, _) => { if (selecting) _vm.ToggleTierSelection(tier.Id); else UiHelpers.ShowTierEditFlyout(badge, _vm, tier); };
                g.Children.Add(badge);
            }

            var slot = new Grid { Padding = new(12, 6, 12, 6), IsHitTestVisible = !selecting };
            if (occ is null)
                slot.Children.Add(new TextBlock { Text = $"Drop one item for {tier.Name} (dragging between ranks swaps)", FontSize = 12, Opacity = 0.48, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            else
            {
                var isTextOnly = occ.Thumbnail is null && !occ.HasAttachedFile;
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = ColorHelperEx.ToBrush("#00000000") };

                if (isTextOnly && !occ.HasNotes)
                {
                    if (occ.HasLabel)
                        row.Children.Add(new TextBlock { Text = occ.DisplayLabel, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 520 });
                    else
                        row.Children.Add(new Border { Width = 48, Height = 32, CornerRadius = new(5), Background = ColorHelperEx.ToBrush(occ.AccentColorHex), Opacity = 0.25 });
                }
                else
                {
                    var itemH = occ.Model.CustomSize ?? defaultItemH;
                    var (tw, th) = LayoutMetadata.GetTileSizeForHeight(itemH, doc.LayoutOptions.ItemAspectRatio, occ.NaturalAspectRatio, maxWidth: 560);
                    var tb = new Grid { Width = tw, Height = th };
                    var tbBorder = new Border { Style = UiHelpers.Styled("EzSubtlePillBorderStyle") };
                    if (occ.Thumbnail is not null) tbBorder.Child = new Image { Source = occ.Thumbnail, Stretch = Stretch.UniformToFill };
                    else if (isTextOnly)
                    {
                        tbBorder.Background = ColorHelperEx.ToBrush(occ.AccentColorHex); tbBorder.Opacity = 0.24;
                        tb.Children.Add(tbBorder);
                        tb.Children.Add(new TextBlock { Text = occ.Notes, FontSize = 13, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(8, 6, 8, 6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                        tbBorder = null!;
                    }
                    else { tbBorder.Background = ColorHelperEx.ToBrush(occ.AccentColorHex); tbBorder.Opacity = 0.85; tbBorder.Child = new FontIcon { Glyph = "\uE8A5", FontSize = 20, Foreground = ColorHelperEx.GetContrastBrush(occ.AccentColorHex) }; }
                    if (tbBorder is not null) tb.Children.Add(tbBorder);
                    if (!selecting) UiHelpers.AttachResizeGrip(tb, row, row, true, null, null, tw, th, h => _ = _vm.SetItemCustomSizeAsync(occ.Id, h));
                    row.Children.Add(tb);

                    var titleText = occ.HasLabel ? occ.DisplayLabel : (occ.Thumbnail is null && occ.HasAttachedFile ? occ.AssetRecord?.OriginalFileName : null);
                    var showNotesBeside = !isTextOnly && occ.HasNotes;
                    if (!string.IsNullOrWhiteSpace(titleText) || showNotesBeside)
                    {
                        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, MaxWidth = 360 };
                        if (!string.IsNullOrWhiteSpace(titleText)) info.Children.Add(new TextBlock { Text = titleText, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                        if (showNotesBeside) info.Children.Add(new TextBlock { Text = occ.Notes, FontSize = 12, Opacity = 0.7, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap });
                        row.Children.Add(info);
                    }
                }

                if (!string.IsNullOrWhiteSpace(occ.ExtensionBadge))
                    row.Children.Add(new Border { Style = UiHelpers.Styled("EzSmallBadgeBorderStyle"), Padding = new(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = occ.ExtensionBadge, FontSize = 10, FontWeight = FontWeights.SemiBold } });

                if (!selecting) UiHelpers.StartDrag(row, occ);
                ToolTipService.SetToolTip(row, occ.TooltipText);
                row.DoubleTapped += (_, _) => { if (occ.HasAttachedFile) _vm.OpenItemFile(occ); else EditItemRequested?.Invoke(this, occ); };
                var menu = new MenuFlyout(); App.Services.ApplyTheme(menu);
                menu.Items.Add(UiHelpers.MenuItem("Edit item...", "\uE70F", () => EditItemRequested?.Invoke(this, occ)));
                if (occ.Model.CustomSize.HasValue)
                    menu.Items.Add(UiHelpers.MenuItem("Reset thumbnail size", "\uE777", () => _ = _vm.SetItemCustomSizeAsync(occ.Id, null)));
                menu.Items.Add(UiHelpers.MenuItem("Open file", "\uE8E5", () => _vm.OpenItemFile(occ), occ.HasAttachedFile));
                menu.Items.Add(UiHelpers.MenuItem("Show in Explorer", "\uE838", () => _vm.RevealItemFile(occ), occ.HasAttachedFile));
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(UiHelpers.MenuItem("Move to unranked", "\uE74B", () => _ = _vm.MoveItemAsync(occ.Id, null)));
                menu.Items.Add(UiHelpers.MenuItem("Remove", "\uE74D", () => _ = _vm.RemoveItemAsync(occ.Id)));
                row.ContextFlyout = menu;
                slot.Children.Add(row);
            }
            if (showLabel) Grid.SetColumn(slot, 1);
            g.Children.Add(slot);
            if (selecting && !showLabel)
                g.Children.Add(new CheckBox { IsChecked = selected, MinWidth = 0, Padding = new(0), Margin = new(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
            card.Child = g; stack.Children.Add(card);
        }
        return stack;
    }

    private UIElement RenderAlignment(TierListDocument doc)
    {
        var (cols, rows) = (doc.LayoutOptions.AlignmentColumns, doc.LayoutOptions.AlignmentRows);
        var showHeaders = doc.LayoutOptions.ShowAlignmentHeaders;
        var tierRatio = LayoutMetadata.GetTierAspectRatio(doc.LayoutOptions.TierAspectRatio);
        var availW = Math.Max(420, _viewport.ActualWidth - (showHeaders ? 150 : 48));
        var estCardW = Math.Max(170, availW / Math.Max(1, cols.Count));
        var initMinH = tierRatio.HasValue ? Math.Clamp(Math.Round(estCardW / tierRatio.Value), 96, 600) : 132;

        var g = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        if (showHeaders) g.ColumnDefinitions.Add(new() { Width = new(96) });
        for (var c = 0; c < cols.Count; c++) g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 170 });
        if (showHeaders) g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        for (var r = 0; r < rows.Count; r++) g.RowDefinitions.Add(new() { Height = GridLength.Auto, MinHeight = initMinH });

        var offset = showHeaders ? 1 : 0;
        if (showHeaders)
        {
            for (var c = 0; c < cols.Count; c++)
            {
                var h = new Border { Style = UiHelpers.Styled("EzSubtlePillBorderStyle"), Padding = new(8, 6, 8, 6), Child = new TextBlock { Text = cols[c], FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center } };
                Grid.SetColumn(h, c + 1); g.Children.Add(h);
            }
        }
        for (var r = 0; r < rows.Count; r++)
        {
            if (showHeaders)
            {
                var rh = new Border { Style = UiHelpers.Styled("EzSubtlePillBorderStyle"), Padding = new(8, 6, 8, 6), Child = new TextBlock { Text = rows[r], FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center } };
                Grid.SetRow(rh, r + 1); g.Children.Add(rh);
            }
            for (var c = 0; c < cols.Count; c++)
            {
                var idx = r * cols.Count + c;
                if (idx >= _vm!.Tiers.Count) continue;
                var cell = BuildBucketCard(doc, _vm.Tiers[idx], initMinH, estCardW, doc.LayoutOptions.ItemSize ?? Math.Min(_vm.TileDimension, 100), allowReorder: false, tierRatio);
                Grid.SetRow(cell, r + offset); Grid.SetColumn(cell, c + offset); g.Children.Add(cell);
            }
        }
        return g;
    }

    private Border BuildBucketCard(TierListDocument doc, TierRowViewModel tier, double minH, double estCardW, double baseDim, bool allowReorder, double? tierRatio)
    {
        var selecting = allowReorder && _vm!.IsTierSelectionMode;
        var selected = selecting && _vm!.IsTierSelected(tier.Id);
        var showLabel = doc.LayoutOptions.ShowGridTierLabels;
        var card = new Border { MinHeight = minH, Style = UiHelpers.Styled(selected ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle") };
        if (tierRatio.HasValue)
            card.SizeChanged += (_, e) => { if (e.NewSize.Width > 40) card.MinHeight = Math.Clamp(Math.Round(e.NewSize.Width / tierRatio.Value), 96, 600); };

        if (selecting) card.Tapped += (_, _) => _vm!.ToggleTierSelection(tier.Id);
        else UiHelpers.AttachDrop(card, "Place here", id => _vm!.MoveItemAsync(id, tier.Id), ps => _vm!.AddFilesAsync(ps, tier.Id), p => _vm!.AddBrowserDropAsync(p, tier.Id));

        var inner = new Grid();
        if (showLabel)
        {
            inner.RowDefinitions.Add(new() { Height = GridLength.Auto });
            inner.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
            var badge = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new(10, 5, 10, 5), BorderThickness = new(0), CornerRadius = new(7, 7, 0, 0),
                Background = ColorHelperEx.ToBrush(tier.ColorHex), Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = BuildTierHeaderContent(tier.Name, 13, selecting, selected)
            };
            ToolTipService.SetToolTip(badge, selecting ? "Click to select/deselect tier" : "Click to edit tier");
            badge.Click += (_, _) => { if (selecting) _vm!.ToggleTierSelection(tier.Id); else UiHelpers.ShowTierEditFlyout(badge, _vm!, tier, allowReorder); };
            inner.Children.Add(badge);
        }

        var itemAr = doc.LayoutOptions.ItemAspectRatio;
        var single = tier.Items.Count == 1;
        var bodyPadOffset = showLabel ? 54 : 20;
        var body = new Grid { Padding = new(8), IsHitTestVisible = !selecting };
        var tiles = tier.Items.Select(it =>
        {
            var (tw, th) = it.Model.CustomSize.HasValue
                ? LayoutMetadata.GetTileSizeForHeight(it.Model.CustomSize.Value, itemAr, it.NaturalAspectRatio, maxWidth: Math.Max(baseDim, estCardW - 20))
                : (single && tierRatio.HasValue && !doc.LayoutOptions.ItemSize.HasValue)
                    ? LayoutMetadata.GetTileSizeForHeight(Math.Max(baseDim, minH - bodyPadOffset - (_vm!.ShowItemLabels && it.HasLabel ? 20 : 0)), itemAr, it.NaturalAspectRatio, maxWidth: Math.Max(baseDim, estCardW - 20))
                    : LayoutMetadata.GetTileSizeForHeight(baseDim, itemAr, it.NaturalAspectRatio, maxWidth: Math.Max(baseDim, estCardW - 20));
            return UiHelpers.BuildTile(it, tw, th, _vm!.ShowItemLabels, _vm, i => EditItemRequested?.Invoke(this, i), nativeDrag: !selecting);
        }).ToList();

        if (tiles.Count == 0)
            body.Children.Add(new TextBlock { Text = "Drop here", FontSize = 11, Opacity = 0.42, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        else
        {
            var ic = UiHelpers.BuildWrappingGrid(tiles, centerLines: true);
            ic.VerticalAlignment = VerticalAlignment.Center;
            body.Children.Add(ic);
        }
        if (showLabel) Grid.SetRow(body, 1);
        inner.Children.Add(body);
        if (selecting && !showLabel)
            inner.Children.Add(new CheckBox { IsChecked = selected, MinWidth = 0, Padding = new(0), Margin = new(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
        card.Child = inner;
        return card;
    }

    private UIElement RenderBracket(TierListDocument doc)
    {
        var rc = doc.GetBracketRoundCount();
        var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, VerticalAlignment = VerticalAlignment.Top };
        for (var r = 0; r <= rc; r++)
        {
            var isChamp = r == rc;
            var rem = rc - r;
            var col = new StackPanel { Width = isChamp ? 220 : 210, Spacing = 10 };
            if (doc.LayoutOptions.ShowBracketRoundHeaders)
                col.Children.Add(new TextBlock { Text = doc.LayoutOptions.GetBracketRoundHeader(r, rc), FontSize = 12, FontWeight = FontWeights.SemiBold, Opacity = isChamp ? 0.95 : 0.7, HorizontalAlignment = HorizontalAlignment.Center });
            var area = new Grid { MinHeight = Math.Max(220, (1 << rc) * 62) };
            var matches = isChamp ? 1 : Math.Max(1, (1 << rem) / 2);
            for (var m = 0; m < matches; m++) area.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });

            if (isChamp)
            {
                var c = BuildBracketSlot(doc, TierListDocument.MakeBracketSlotKey(r, 0), true);
                c.VerticalAlignment = VerticalAlignment.Center; area.Children.Add(c);
            }
            else
            {
                for (var m = 0; m < matches; m++)
                {
                    var mc = new Border { Style = UiHelpers.Styled("EzSecondaryCardBorderStyle"), Padding = new(6), Margin = new(0, 6, 0, 6), VerticalAlignment = VerticalAlignment.Center, Child = new StackPanel { Spacing = 4, Children = { BuildBracketSlot(doc, TierListDocument.MakeBracketSlotKey(r, m * 2), false), BuildBracketSlot(doc, TierListDocument.MakeBracketSlotKey(r, m * 2 + 1), false) } } };
                    Grid.SetRow(mc, m); area.Children.Add(mc);
                }
            }
            col.Children.Add(area); stack.Children.Add(col);
        }
        return stack;
    }

    private Border BuildBracketSlot(TierListDocument doc, string key, bool isChamp)
    {
        var occ = doc.BracketSlots.TryGetValue(key, out var id) && _vm!.ItemViewModels.TryGetValue(id, out var ivm) ? ivm : null;
        var b = new Border { MinHeight = isChamp ? 76 : 48, Padding = new(8, 6, 8, 6), Style = UiHelpers.Styled(isChamp ? "EzBracketChampionBorderStyle" : "EzCardBorderStyle"), CornerRadius = new(6) };
        UiHelpers.AttachDrop(b, occ is not null ? "Swap entrants" : (isChamp ? "Crown champion" : "Place entrant"),
            (d, srcSlot) => occ is not null ? (d == occ.Id ? Task.CompletedTask : _vm!.SwapItemsAsync(d, occ.Id, srcSlot, key)) : _vm!.SetBracketSlotAsync(key, d),
            ps => _vm!.AddFilesAsync(ps, bracketSlot: key),
            p => _vm!.AddBrowserDropAsync(p, bracketSlot: key));

        if (occ is null)
        {
            var es = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (isChamp) es.Children.Add(new FontIcon { Glyph = "\uE734", FontSize = 14, Foreground = ColorHelperEx.ToBrush("#E5C07B") });
            es.Children.Add(new TextBlock { Text = isChamp ? "Champion" : "Empty slot", FontSize = 11, Opacity = 0.45 });
            b.Child = es; return b;
        }

        var isTextOnly = occ.Thumbnail is null && !occ.HasAttachedFile;
        var labelOnly = isTextOnly && !occ.HasNotes;
        var slotH = doc.LayoutOptions.ItemSize.HasValue
            ? Math.Clamp(Math.Round(doc.LayoutOptions.ItemSize.Value * (isChamp ? 0.55 : 0.36)), 28, isChamp ? 120 : 84)
            : (isChamp ? 60 : 38);
        var (tw, th) = LayoutMetadata.GetTileSizeForHeight(slotH, doc.LayoutOptions.ItemAspectRatio, occ.NaturalAspectRatio, maxWidth: Math.Round(slotH * 1.75));
        var row = new Grid { ColumnSpacing = labelOnly ? 0 : 8 };
        row.ColumnDefinitions.Add(new() { Width = new(labelOnly ? 0 : tw) }); row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        if (!labelOnly)
        {
            var thb = new Grid { Width = tw, Height = th, VerticalAlignment = VerticalAlignment.Center };
            var thbBg = new Border { CornerRadius = new(5), Background = occ.Thumbnail is null ? ColorHelperEx.ToBrush(occ.AccentColorHex) : null };
            if (occ.Thumbnail is not null) thbBg.Child = new Image { Source = occ.Thumbnail, Stretch = Stretch.UniformToFill };
            else if (isTextOnly) { thbBg.Opacity = 0.24; thb.Children.Add(thbBg); thb.Children.Add(new TextBlock { Text = occ.Notes, FontSize = 9, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }); thbBg = null!; }
            else { thbBg.Opacity = 0.85; thbBg.Child = new FontIcon { Glyph = isChamp ? "\uE734" : "\uE8A5", FontSize = 14, Foreground = ColorHelperEx.GetContrastBrush(occ.AccentColorHex) }; }
            if (thbBg is not null) thb.Children.Add(thbBg);
            row.Children.Add(thb);
        }
        var labelText = occ.HasLabel ? occ.DisplayLabel : (occ.Thumbnail is null && occ.HasAttachedFile ? occ.AssetRecord?.OriginalFileName : null);
        if (!string.IsNullOrWhiteSpace(labelText))
        {
            var lbl = new TextBlock { Text = labelText, FontSize = isChamp ? 14 : 12, FontWeight = isChamp ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(lbl, 1); row.Children.Add(lbl);
        }
        if (!isChamp) { var adv = new Button { Padding = new(6, 4, 6, 4), Content = new FontIcon { Glyph = "\uE72A", FontSize = 11 } }; ToolTipService.SetToolTip(adv, "Advance winner"); adv.Click += async (_, _) => await _vm!.AdvanceBracketSlotAsync(key); Grid.SetColumn(adv, 2); row.Children.Add(adv); }
        else { var tr = new FontIcon { Glyph = "\uE734", FontSize = 16, Foreground = ColorHelperEx.ToBrush("#E5C07B"), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(tr, 2); row.Children.Add(tr); }

        b.Child = row; ToolTipService.SetToolTip(b, occ.TooltipText); UiHelpers.StartDrag(b, occ, key);
        b.DoubleTapped += (_, e) => { e.Handled = true; if (occ.HasAttachedFile) _vm!.OpenItemFile(occ); else EditItemRequested?.Invoke(this, occ); };
        var menu = new MenuFlyout(); App.Services.ApplyTheme(menu);
        if (!isChamp) { menu.Items.Add(UiHelpers.MenuItem("Advance winner", "\uE72A", () => _ = _vm!.AdvanceBracketSlotAsync(key))); menu.Items.Add(new MenuFlyoutSeparator()); }
        menu.Items.Add(UiHelpers.MenuItem("Edit item...", "\uE70F", () => EditItemRequested?.Invoke(this, occ)));
        menu.Items.Add(UiHelpers.MenuItem("Open file", "\uE8E5", () => _vm!.OpenItemFile(occ), occ.HasAttachedFile));
        menu.Items.Add(UiHelpers.MenuItem("Clear slot", "\uE74B", () => _ = _vm!.ClearBracketSlotAsync(key)));
        menu.Items.Add(UiHelpers.MenuItem("Remove item", "\uE74D", () => _ = _vm!.RemoveItemAsync(occ.Id)));
        b.ContextFlyout = menu;
        return b;
    }

    private UIElement RenderPlane(TierListDocument doc, bool is2D)
    {
        var opts = doc.LayoutOptions;
        var card = new Border { Style = UiHelpers.Styled("EzCardBorderStyle"), Padding = new(is2D ? 16 : 20), MinHeight = is2D ? 440 : 320 };
        var canvas = new Canvas { Background = ColorHelperEx.ToBrush("#00000000") };
        var plane = new Grid();
        var baseDim = doc.LayoutOptions.ItemSize ?? (is2D ? Math.Clamp(_vm!.TileDimension * 0.85, 76, 116) : Math.Clamp(_vm!.TileDimension, 84, 128));
        var labelH = _vm!.ShowItemLabels ? 18 : 0;

        Border Pill(string text, bool wrap = false) => new()
        {
            Style = UiHelpers.Styled("EzSubtlePillBorderStyle"), Padding = new(wrap ? 8 : 10, 4, wrap ? 8 : 10, 4),
            Child = new TextBlock { Text = text, FontSize = is2D ? 12 : 13, FontWeight = FontWeights.SemiBold, MaxWidth = wrap ? 92 : double.PositiveInfinity, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextAlignment = TextAlignment.Center }
        };

        var placedTiles = new List<(Guid Id, Border Tile)>();

        void ClearSwapHover()
        {
            if (_swapHoverTile is not null) { _swapHoverTile.Opacity = 1.0; _swapHoverTile = null; }
            _swapHoverId = null;
        }

        void WireCanvas()
        {
            ClearSwapHover();
            placedTiles.Clear();
            canvas.Children.Clear();
            var (w, h) = (plane.ActualWidth, plane.ActualHeight);
            if (w < 80 || h < 80) return;
            var placed = doc.ItemPositions.Where(k => _vm.ItemViewModels.ContainsKey(k.Key)).OrderBy(k => k.Value.X).ToList();

            if (!is2D)
            {
                var axisY = h - 22;
                var line = new Rectangle { Width = w, Height = 3, RadiusX = 2, RadiusY = 2, Style = UiHelpers.Styled("EzAxisTickRectStyle"), Opacity = 0.45, IsHitTestVisible = false };
                Canvas.SetTop(line, axisY); canvas.Children.Add(line);
                for (var i = 0; i <= 4; i++)
                {
                    var tk = new Rectangle { Width = 2, Height = i % 2 == 0 ? 14 : 8, Style = UiHelpers.Styled("EzAxisTickRectStyle"), Opacity = i == 2 ? 0.55 : 0.3, IsHitTestVisible = false };
                    Canvas.SetLeft(tk, i * w / 4 - 1); Canvas.SetTop(tk, axisY - (i % 2 == 0 ? 5 : 2)); canvas.Children.Add(tk);
                }
                for (var i = 0; i < placed.Count; i++)
                {
                    var (id, pos) = placed[i];
                    var ivm = _vm.ItemViewModels[id];
                    var (tw, th) = LayoutMetadata.GetTileSize(ivm.Model.CustomSize ?? baseDim, opts.ItemAspectRatio, ivm.NaturalAspectRatio);
                    var cx = Math.Clamp(pos.X, 0, 1) * Math.Max(1, w - tw) + tw / 2;
                    var top = Math.Max(6, axisY - th - 34 - (i % 2) * (th + 28));
                    var stem = new Rectangle { Width = 2, Height = Math.Max(6, axisY - top - 4), Style = UiHelpers.Styled("EzAxisStemRectStyle"), Opacity = 0.55, IsHitTestVisible = false };
                    Canvas.SetLeft(stem, cx - 1); Canvas.SetTop(stem, top + 4); canvas.Children.Add(stem);
                    var dot = new Ellipse { Width = 8, Height = 8, Style = UiHelpers.Styled("EzAccentDotEllipseStyle"), IsHitTestVisible = false };
                    Canvas.SetLeft(dot, cx - 4); Canvas.SetTop(dot, axisY - 2); canvas.Children.Add(dot);
                    PlaceTile(id, pos, tw, th, cx - tw / 2, top);
                }
            }
            else
            {
                foreach (var (id, pos) in placed)
                {
                    var ivm = _vm.ItemViewModels[id];
                    var (tw, th) = LayoutMetadata.GetTileSize(ivm.Model.CustomSize ?? baseDim, opts.ItemAspectRatio, ivm.NaturalAspectRatio);
                    var itemLh = (_vm.ShowItemLabels && ivm.HasLabel) ? 18 : 0;
                    PlaceTile(id, pos, tw, th, Math.Clamp(pos.X, 0, 1) * Math.Max(1, w - tw), Math.Clamp(pos.Y, 0, 1) * Math.Max(1, h - th - itemLh));
                }
            }

            void PlaceTile(Guid id, ItemPosition pos, double tw, double th, double left, double top)
            {
                var tile = UiHelpers.BuildTile(_vm.ItemViewModels[id], tw, th, _vm.ShowItemLabels, _vm, it => EditItemRequested?.Invoke(this, it), nativeDrag: false);
                tile.PointerPressed += (_, a) =>
                {
                    if (!a.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) return;
                    _dragId = id; _dragEl = tile; _dragX = pos.X; _dragY = pos.Y; _dragW = tw; _dragH = th;
                    _planeDragStart = a.GetCurrentPoint(canvas).Position;
                    _planeDragMoved = false;
                    Canvas.SetZIndex(tile, 100);
                    canvas.CapturePointer(a.Pointer); a.Handled = true;
                };
                Canvas.SetLeft(tile, left); Canvas.SetTop(tile, top); canvas.Children.Add(tile);
                placedTiles.Add((id, tile));
            }
        }

        canvas.PointerMoved += (_, a) =>
        {
            if (_dragId is null || _dragEl is null) return;
            var pt = a.GetCurrentPoint(canvas).Position;
            if (!_planeDragMoved && Math.Abs(pt.X - _planeDragStart.X) <= 3 && Math.Abs(pt.Y - _planeDragStart.Y) <= 3) return;
            _planeDragMoved = true;

            var uw = Math.Max(1, plane.ActualWidth - _dragW);
            var uh = Math.Max(1, plane.ActualHeight - _dragH - labelH);
            _dragX = Math.Clamp((pt.X - _dragW / 2) / uw, 0, 1);
            _dragY = is2D ? Math.Clamp((pt.Y - _dragH / 2) / uh, 0, 1) : 0.5;
            Canvas.SetLeft(_dragEl, _dragX * uw);
            if (is2D) Canvas.SetTop(_dragEl, _dragY * uh);

            (Guid Id, Border Tile)? hit = null;
            for (var i = placedTiles.Count - 1; i >= 0; i--)
            {
                var cand = placedTiles[i];
                if (cand.Id == _dragId) continue;
                var cl = Canvas.GetLeft(cand.Tile); var ct = Canvas.GetTop(cand.Tile);
                var cw = cand.Tile.ActualWidth > 0 ? cand.Tile.ActualWidth : cand.Tile.Width;
                var ch = cand.Tile.ActualHeight > 0 ? cand.Tile.ActualHeight : cand.Tile.Height;
                if (pt.X >= cl && pt.X <= cl + cw && pt.Y >= ct && pt.Y <= ct + ch) { hit = cand; break; }
            }
            if (hit?.Tile != _swapHoverTile)
            {
                ClearSwapHover();
                if (hit is { } h) { _swapHoverTile = h.Tile; _swapHoverId = h.Id; _swapHoverTile.Opacity = 0.65; }
            }
        };
        canvas.PointerReleased += async (_, a) =>
        {
            if (_dragId is not { } id) return;
            var (x, y) = (_dragX, _dragY);
            var moved = _planeDragMoved;
            var hoverTarget = _swapHoverId;
            if (_dragEl is not null) Canvas.SetZIndex(_dragEl, 0);
            ClearSwapHover();
            _dragId = null; _dragEl = null; _planeDragMoved = false; canvas.ReleasePointerCaptures();
            if (!moved) return;

            if (hoverTarget is { } swapId) { await _vm.SwapItemsAsync(id, swapId); return; }

            if (XamlRoot?.Content is UIElement rootEl)
            {
                var rootPt = a.GetCurrentPoint(null).Position;
                foreach (var el in VisualTreeHelper.FindElementsInHostCoordinates(rootPt, rootEl))
                    if (el is FrameworkElement { Tag: TileDropTag tag } && tag.ItemId != id)
                    { await _vm.SwapItemsAsync(id, tag.ItemId); return; }
            }

            await _vm.SetItemPositionAsync(id, x, y);
        };
        canvas.PointerCaptureLost += (_, _) =>
        {
            if (_dragEl is not null) Canvas.SetZIndex(_dragEl, 0);
            ClearSwapHover();
            _dragId = null; _dragEl = null; _planeDragMoved = false;
        };

        if (is2D)
        {
            var pb = new Border { Style = UiHelpers.Styled("EzTileBorderStyle"), CornerRadius = new(8) };
            if (opts.ShowQuadrantLabels)
            {
                var corners = new (HorizontalAlignment H, VerticalAlignment V, int I)[] { (HorizontalAlignment.Left, VerticalAlignment.Top, 0), (HorizontalAlignment.Right, VerticalAlignment.Top, 1), (HorizontalAlignment.Left, VerticalAlignment.Bottom, 2), (HorizontalAlignment.Right, VerticalAlignment.Bottom, 3) };
                foreach (var (h, v, i) in corners)
                    plane.Children.Add(new TextBlock { Text = opts.QuadrantCornerLabels.ElementAtOrDefault(i) ?? "", Margin = new(12, 10, 12, 10), FontSize = 12, FontWeight = FontWeights.SemiBold, Opacity = 0.38, HorizontalAlignment = h, VerticalAlignment = v, IsHitTestVisible = false });
            }
            plane.Children.Add(new Rectangle { Height = 2, Style = UiHelpers.Styled("EzAxisTickRectStyle"), Opacity = 0.32, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false });
            plane.Children.Add(new Rectangle { Width = 2, Style = UiHelpers.Styled("EzAxisTickRectStyle"), Opacity = 0.32, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false });
            plane.Children.Add(canvas);
            pb.Child = plane;

            if (opts.ShowQuadrantLabels)
            {
                var outer = new Grid { RowSpacing = 8, ColumnSpacing = 8 };
                outer.RowDefinitions.Add(new() { Height = GridLength.Auto }); outer.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) }); outer.RowDefinitions.Add(new() { Height = GridLength.Auto });
                outer.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); outer.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); outer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                var top = Pill(opts.QuadrantTopLabel); top.HorizontalAlignment = HorizontalAlignment.Center; Grid.SetColumn(top, 1); outer.Children.Add(top);
                var bot = Pill(opts.QuadrantBottomLabel); bot.HorizontalAlignment = HorizontalAlignment.Center; Grid.SetRow(bot, 2); Grid.SetColumn(bot, 1); outer.Children.Add(bot);
                var lft = Pill(opts.QuadrantLeftLabel, true); lft.VerticalAlignment = VerticalAlignment.Center; Grid.SetRow(lft, 1); outer.Children.Add(lft);
                var rgt = Pill(opts.QuadrantRightLabel, true); rgt.VerticalAlignment = VerticalAlignment.Center; Grid.SetRow(rgt, 1); Grid.SetColumn(rgt, 2); outer.Children.Add(rgt);
                Grid.SetRow(pb, 1); Grid.SetColumn(pb, 1); outer.Children.Add(pb);
                card.Child = outer;
            }
            else
            {
                card.Child = pb;
            }
        }
        else
        {
            plane.Children.Add(canvas);
            if (opts.ShowSpectrumLabels)
            {
                var g = new Grid { RowSpacing = 8 };
                g.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) }); g.RowDefinitions.Add(new() { Height = GridLength.Auto });
                g.Children.Add(plane);
                var labels = new Grid();
                var lp = Pill(opts.SpectrumLeftLabel); lp.HorizontalAlignment = HorizontalAlignment.Left;
                var rp = Pill(opts.SpectrumRightLabel); rp.HorizontalAlignment = HorizontalAlignment.Right;
                labels.Children.Add(lp);
                labels.Children.Add(new TextBlock { Text = "Drag items along the scale or drop from the Unranked Pool", FontSize = 11, Opacity = 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                labels.Children.Add(rp);
                Grid.SetRow(labels, 1); g.Children.Add(labels);
                card.Child = g;
            }
            else
            {
                card.Child = plane;
            }
        }

        plane.Loaded += (_, _) => WireCanvas();
        plane.SizeChanged += (_, _) => WireCanvas();
        card.AllowDrop = true;
        card.DragOver += (_, e) => UiHelpers.HandleDragOver(e, is2D ? "Place on quadrant chart" : "Place on spectrum");
        card.Drop += async (_, e) =>
        {
            e.Handled = true;
            var pt = e.GetPosition(canvas);
            var nx = Math.Clamp((pt.X - baseDim / 2) / Math.Max(1, plane.ActualWidth - baseDim), 0, 1);
            var ny = is2D ? Math.Clamp((pt.Y - baseDim / 2) / Math.Max(1, plane.ActualHeight - baseDim - labelH), 0, 1) : 0.5;
            if (UiHelpers.TryGetDroppedItemId(e.DataView, out var id)) { await _vm.SetItemPositionAsync(id, nx, ny); return; }
            List<string> ps = [];
            BrowserDropPayload? payload = null;
            var def = e.GetDeferral();
            try
            {
                if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
                {
                    try { ps = (await e.DataView.GetStorageItemsAsync()).OfType<Windows.Storage.StorageFile>().Select(f => f.Path).ToList(); }
                    catch { }
                }
                if (ps.Count == 0 && UiHelpers.CanAcceptBrowserImage(e.DataView))
                    payload = await UiHelpers.ExtractBrowserDropAsync(e.DataView);
            }
            finally { def.Complete(); }
            if (ps.Count > 0) await _vm.AddFilesAsync(ps, pos: (nx, ny));
            else if (payload is not null) await _vm.AddBrowserDropAsync(payload, pos: (nx, ny));
        };
        return card;
    }

    private static UIElement BuildTierHeaderContent(string name, double fontSize, bool selecting, bool selected)
    {
        var txt = new TextBlock { Text = name, FontSize = fontSize, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (!selecting) return txt;
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { new CheckBox { IsChecked = selected, MinWidth = 0, Padding = new(0), IsHitTestVisible = false }, txt } };
    }
}
