using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace EzTierList.App.Views;

public sealed class LayoutSurface : ContentControl
{
    private TierListEditorViewModel? _vm;
    private Guid? _dragId;
    private FrameworkElement? _dragEl;
    private double _dragX, _dragY, _dragSize;
    private readonly FrameworkElement _host = new Grid();

    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public LayoutSurface()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        SizeChanged += (_, _) => { if (_vm?.Document?.Layout == TierListLayout.Pyramid) Render(); };
    }

    public void Bind(TierListEditorViewModel vm)
    {
        if (_vm is not null) _vm.LayoutSurfaceInvalidated -= OnInvalidated;
        _vm = vm;
        _vm.LayoutSurfaceInvalidated += OnInvalidated;
        Render();
    }

    private void OnInvalidated(object? s, EventArgs e) => Render();

    public void Render()
    {
        if (_vm?.Document is not { } doc) { Content = null; return; }
        Content = doc.Layout switch
        {
            TierListLayout.Classic => RenderRows(doc, pyramid: false),
            TierListLayout.Pyramid => RenderRows(doc, pyramid: true),
            TierListLayout.Grid => RenderGrid(doc),
            TierListLayout.RankedList => RenderRanked(),
            TierListLayout.AlignmentChart => RenderAlignment(doc),
            TierListLayout.Bracket => RenderBracket(doc),
            TierListLayout.Spectrum => RenderSpectrum(doc),
            TierListLayout.QuadrantChart => RenderQuadrant(doc),
            _ => _host
        };
    }

    private UIElement RenderRows(TierListDocument doc, bool pyramid)
    {
        var stack = new StackPanel { Spacing = pyramid ? 8 : 6 };
        var avail = Math.Max(420, ActualWidth - 16);
        var tileSize = pyramid ? Math.Min(_vm!.TileDimension, 84) : _vm!.TileDimension;
        var count = _vm.Tiers.Count;

        for (var i = 0; i < count; i++)
        {
            var tier = _vm.Tiers[i];
            var card = new Border { Style = UiHelpers.Styled("EzCardBorderStyle"), MinHeight = pyramid ? 84 : 88 };
            if (pyramid)
            {
                card.Width = Math.Clamp(avail * (count <= 1 ? 1.0 : 0.44 + 0.56 * i / (count - 1)), 280, avail);
                card.HorizontalAlignment = HorizontalAlignment.Center;
            }
            UiHelpers.AttachDrop(card, $"Place in {tier.Name}", id => _vm.MoveItemAsync(id, tier.Id), ps => _vm.AddFilesAsync(ps, tier.Id));

            var g = new Grid();
            var badge = new Button
            {
                Background = ColorHelperEx.ToBrush(tier.ColorHex), Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
                BorderThickness = new(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new TextBlock { Text = tier.Name, FontSize = pyramid ? 14 : 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }
            };
            ToolTipService.SetToolTip(badge, "Click to edit tier");
            badge.Click += (_, _) => UiHelpers.ShowTierEditFlyout(badge, _vm, tier);

            var tiles = tier.Items.Select(it => UiHelpers.BuildTile(it, tileSize, _vm.ShowItemLabels, _vm, i => EditItemRequested?.Invoke(this, i))).ToList();
            var body = new Grid { Padding = new(8, 6, 8, 6), MinHeight = pyramid ? 64 : 88 };
            if (tiles.Count > 0) { var ic = UiHelpers.BuildWrappingGrid(tiles); if (pyramid) ic.HorizontalAlignment = HorizontalAlignment.Center; body.Children.Add(ic); }
            else if (pyramid) body.Children.Add(new TextBlock { Text = "Drop items here", FontSize = 11, Opacity = 0.45, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });

            if (pyramid)
            {
                g.RowDefinitions.Add(new() { Height = GridLength.Auto }); g.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
                badge.HorizontalAlignment = HorizontalAlignment.Stretch; badge.Padding = new(10, 5, 10, 5); badge.CornerRadius = new(7, 7, 0, 0);
                g.Children.Add(badge); Grid.SetRow(body, 1); g.Children.Add(body);
            }
            else
            {
                g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
                badge.Width = tier.LabelWidth; badge.MinHeight = 88; badge.VerticalAlignment = VerticalAlignment.Stretch; badge.CornerRadius = new(7, 0, 0, 7);
                g.Children.Add(badge); Grid.SetColumn(body, 1); g.Children.Add(body);
            }
            card.Child = g;
            stack.Children.Add(card);
        }
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(0, 0, 4, 0), Content = stack };
    }

    private UIElement RenderGrid(TierListDocument doc)
    {
        var cols = Math.Clamp(doc.LayoutOptions.GridColumns, 2, 4);
        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        for (var c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        for (var r = 0; r < (int)Math.Ceiling(_vm!.Tiers.Count / (double)cols); r++) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });

        for (var i = 0; i < _vm.Tiers.Count; i++)
        {
            var card = BuildBucketCard(_vm.Tiers[i], 160, Math.Min(_vm.TileDimension, 88), true, showCount: true);
            Grid.SetRow(card, i / cols); Grid.SetColumn(card, i % cols); grid.Children.Add(card);
        }
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(0, 0, 4, 0), Content = grid };
    }

    private UIElement RenderRanked()
    {
        var stack = new StackPanel { Spacing = 6, MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var tier in _vm!.Tiers)
        {
            var occ = tier.Items.FirstOrDefault();
            var card = new Border { MinWidth = 480, Width = 760, MinHeight = 76, Style = UiHelpers.Styled("EzCardBorderStyle") };
            UiHelpers.AttachDrop(card, occ is null ? $"Place in {tier.Name}" : $"Swap / place in {tier.Name}",
                id => _vm.MoveItemAsync(id, tier.Id), ps => _vm.AddFilesAsync(new[] { ps[0] }, tier.Id));

            var g = new Grid();
            g.ColumnDefinitions.Add(new() { Width = new(82) }); g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            var badge = new Button
            {
                Width = 82, MinHeight = 74, VerticalAlignment = VerticalAlignment.Stretch, BorderThickness = new(0), CornerRadius = new(7, 0, 0, 7),
                Background = ColorHelperEx.ToBrush(tier.ColorHex), Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
                Content = new TextBlock { Text = tier.Name, FontSize = 18, FontWeight = FontWeights.SemiBold }
            };
            badge.Click += (_, _) => UiHelpers.ShowTierEditFlyout(badge, _vm, tier);
            g.Children.Add(badge);

            var slot = new Grid { Padding = new(12, 8, 12, 8) };
            if (occ is null) slot.Children.Add(new TextBlock { Text = $"Drop one item for {tier.Name} (dragging between ranks swaps)", FontSize = 12, Opacity = 0.48, VerticalAlignment = VerticalAlignment.Center });
            else
            {
                var row = new Grid { ColumnSpacing = 12, Background = ColorHelperEx.ToBrush("#00000000") };
                row.ColumnDefinitions.Add(new() { Width = new(56) }); row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                var tb = new Border { Width = 56, Height = 56, Style = UiHelpers.Styled("EzSubtlePillBorderStyle") };
                if (occ.Thumbnail is not null) tb.Child = new Image { Source = occ.Thumbnail, Stretch = Stretch.UniformToFill };
                else { tb.Background = ColorHelperEx.ToBrush(occ.AccentColorHex); tb.Opacity = 0.85; tb.Child = new FontIcon { Glyph = occ.HasAttachedFile ? "\uE8A5" : "\uE8D2", FontSize = 20, Foreground = ColorHelperEx.GetContrastBrush(occ.AccentColorHex) }; }
                row.Children.Add(tb);

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { new TextBlock { Text = occ.DisplayLabel, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis } } };
                if (!string.IsNullOrWhiteSpace(occ.Notes)) info.Children.Add(new TextBlock { Text = occ.Notes, FontSize = 12, Opacity = 0.7, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap });
                Grid.SetColumn(info, 1); row.Children.Add(info);

                if (!string.IsNullOrWhiteSpace(occ.ExtensionBadge))
                {
                    var eb = new Border { Style = UiHelpers.Styled("EzSmallBadgeBorderStyle"), Padding = new(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = occ.ExtensionBadge, FontSize = 10, FontWeight = FontWeights.SemiBold } };
                    Grid.SetColumn(eb, 2); row.Children.Add(eb);
                }

                UiHelpers.StartDrag(row, occ); ToolTipService.SetToolTip(row, occ.TooltipText);
                row.DoubleTapped += (_, _) => { if (occ.HasAttachedFile) _vm.OpenItemFile(occ); else EditItemRequested?.Invoke(this, occ); };
                var menu = new MenuFlyout(); App.Services.ApplyTheme(menu);
                menu.Items.Add(UiHelpers.MenuItem("Edit item...", "\uE70F", () => EditItemRequested?.Invoke(this, occ)));
                menu.Items.Add(UiHelpers.MenuItem("Open file", "\uE8E5", () => _vm.OpenItemFile(occ), occ.HasAttachedFile));
                menu.Items.Add(UiHelpers.MenuItem("Show in Explorer", "\uE838", () => _vm.RevealItemFile(occ), occ.HasAttachedFile));
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(UiHelpers.MenuItem("Move to unranked", "\uE74B", () => _ = _vm.MoveItemAsync(occ.Id, null)));
                menu.Items.Add(UiHelpers.MenuItem("Remove", "\uE74D", () => _ = _vm.RemoveItemAsync(occ.Id)));
                row.ContextFlyout = menu;
                slot.Children.Add(row);
            }
            Grid.SetColumn(slot, 1); g.Children.Add(slot); card.Child = g; stack.Children.Add(card);
        }
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(0, 0, 4, 0), Content = stack };
    }

    private UIElement RenderAlignment(TierListDocument doc)
    {
        var (cols, rows) = (doc.LayoutOptions.AlignmentColumns, doc.LayoutOptions.AlignmentRows);
        var g = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        g.ColumnDefinitions.Add(new() { Width = new(96) });
        for (var c = 0; c < cols.Count; c++) g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 170 });
        g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        for (var r = 0; r < rows.Count; r++) g.RowDefinitions.Add(new() { Height = GridLength.Auto, MinHeight = 132 });

        for (var c = 0; c < cols.Count; c++)
        {
            var h = new Border { Style = UiHelpers.Styled("EzSubtlePillBorderStyle"), Padding = new(8, 6, 8, 6), Child = new TextBlock { Text = cols[c], FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center } };
            Grid.SetColumn(h, c + 1); g.Children.Add(h);
        }
        for (var r = 0; r < rows.Count; r++)
        {
            var rh = new Border { Style = UiHelpers.Styled("EzSubtlePillBorderStyle"), Padding = new(8, 6, 8, 6), Child = new TextBlock { Text = rows[r], FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center } };
            Grid.SetRow(rh, r + 1); g.Children.Add(rh);
            for (var c = 0; c < cols.Count; c++)
            {
                var idx = r * cols.Count + c;
                if (idx >= _vm!.Tiers.Count) continue;
                var cell = BuildBucketCard(_vm.Tiers[idx], 132, Math.Min(_vm.TileDimension, 74), false, showCount: false);
                Grid.SetRow(cell, r + 1); Grid.SetColumn(cell, c + 1); g.Children.Add(cell);
            }
        }
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(0, 0, 4, 0), Content = g };
    }

    private Border BuildBucketCard(TierRowViewModel tier, double minH, double tileSize, bool allowReorder, bool showCount)
    {
        var card = new Border { MinHeight = minH, Style = UiHelpers.Styled("EzCardBorderStyle") };
        UiHelpers.AttachDrop(card, $"Place in {tier.Name}", id => _vm!.MoveItemAsync(id, tier.Id), ps => _vm!.AddFilesAsync(ps, tier.Id));
        var inner = new Grid();
        inner.RowDefinitions.Add(new() { Height = GridLength.Auto }); inner.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });

        var hdr = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, BorderThickness = new(0),
            Padding = new(showCount ? 12 : 6, showCount ? 8 : 4, showCount ? 12 : 6, showCount ? 8 : 4), CornerRadius = new(7, 7, 0, 0),
            Background = ColorHelperEx.ToBrush(tier.ColorHex), Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
            Content = showCount
                ? new Grid { Children = { new TextBlock { Text = tier.Name, FontSize = 15, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = tier.Items.Count.ToString(), FontSize = 12, Opacity = 0.85, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center } } }
                : new TextBlock { Text = tier.Name, FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }
        };
        hdr.Click += (_, _) => UiHelpers.ShowTierEditFlyout(hdr, _vm!, tier, allowReorder);
        inner.Children.Add(hdr);

        var body = new Grid { Padding = new(showCount ? 10 : 6) };
        var tiles = tier.Items.Select(it => UiHelpers.BuildTile(it, tileSize, _vm!.ShowItemLabels, _vm, i => EditItemRequested?.Invoke(this, i))).ToList();
        body.Children.Add(tiles.Count == 0
            ? new TextBlock { Text = "Drop here", FontSize = 11, Opacity = 0.42, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            : UiHelpers.BuildWrappingGrid(tiles));
        Grid.SetRow(body, 1); inner.Children.Add(body); card.Child = inner;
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
            col.Children.Add(new TextBlock { Text = rem switch { 0 => "Champion", 1 => "Finals", 2 => "Semifinals", 3 => "Quarterfinals", _ => $"Round {r + 1}" }, FontSize = 12, FontWeight = FontWeights.SemiBold, Opacity = isChamp ? 0.95 : 0.7, HorizontalAlignment = HorizontalAlignment.Center });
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
        return new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(0, 0, 4, 8), Content = stack };
    }

    private Border BuildBracketSlot(TierListDocument doc, string key, bool isChamp)
    {
        var occ = doc.BracketSlots.TryGetValue(key, out var id) && _vm!.ItemViewModels.TryGetValue(id, out var ivm) ? ivm : null;
        var b = new Border { MinHeight = isChamp ? 76 : 48, Padding = new(8, 6, 8, 6), Style = UiHelpers.Styled(isChamp ? "EzBracketChampionBorderStyle" : "EzCardBorderStyle"), CornerRadius = new(6) };
        UiHelpers.AttachDrop(b, isChamp ? "Crown champion" : "Place entrant", d => _vm!.SetBracketSlotAsync(key, d), ps => _vm!.AddFilesAsync(ps, bracketSlot: key));

        if (occ is null)
        {
            var es = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (isChamp) es.Children.Add(new FontIcon { Glyph = "\uE734", FontSize = 14, Foreground = ColorHelperEx.ToBrush("#E5C07B") });
            es.Children.Add(new TextBlock { Text = isChamp ? "Champion" : "Empty slot", FontSize = 11, Opacity = 0.45 });
            b.Child = es; return b;
        }

        var ts = isChamp ? 40 : 32;
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new() { Width = new(ts) }); row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var th = new Border { Width = ts, Height = ts, CornerRadius = new(5), Background = occ.Thumbnail is null ? ColorHelperEx.ToBrush(occ.AccentColorHex) : null };
        if (occ.Thumbnail is not null) th.Child = new Image { Source = occ.Thumbnail, Stretch = Stretch.UniformToFill };
        else { th.Opacity = 0.85; th.Child = new FontIcon { Glyph = isChamp ? "\uE734" : (occ.HasAttachedFile ? "\uE8A5" : "\uE8D2"), FontSize = 14, Foreground = ColorHelperEx.GetContrastBrush(occ.AccentColorHex) }; }
        row.Children.Add(th);
        var lbl = new TextBlock { Text = occ.DisplayLabel, FontSize = isChamp ? 14 : 12, FontWeight = isChamp ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(lbl, 1); row.Children.Add(lbl);
        if (!isChamp) { var adv = new Button { Padding = new(6, 4, 6, 4), Content = new FontIcon { Glyph = "\uE72A", FontSize = 11 } }; ToolTipService.SetToolTip(adv, "Advance winner"); adv.Click += async (_, _) => await _vm!.AdvanceBracketSlotAsync(key); Grid.SetColumn(adv, 2); row.Children.Add(adv); }
        else { var tr = new FontIcon { Glyph = "\uE734", FontSize = 16, Foreground = ColorHelperEx.ToBrush("#E5C07B"), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(tr, 2); row.Children.Add(tr); }

        b.Child = row; ToolTipService.SetToolTip(b, occ.TooltipText); UiHelpers.StartDrag(b, occ);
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

    private UIElement RenderSpectrum(TierListDocument doc) => RenderPlane(doc, is2D: false);
    private UIElement RenderQuadrant(TierListDocument doc) => RenderPlane(doc, is2D: true);

    private UIElement RenderPlane(TierListDocument doc, bool is2D)
    {
        var opts = doc.LayoutOptions;
        var card = new Border { Style = UiHelpers.Styled("EzCardBorderStyle"), Padding = new(is2D ? 16 : 20), MinHeight = is2D ? 440 : 320 };
        var canvas = new Canvas { Background = ColorHelperEx.ToBrush("#00000000") };
        var plane = new Grid();
        var size = is2D ? Math.Clamp(_vm!.TileDimension * 0.85, 56, 82) : Math.Clamp(_vm!.TileDimension, 58, 86);
        var labelH = _vm.ShowItemLabels ? 18 : 0;

        Border Pill(string text, bool wrap = false) => new()
        {
            Style = UiHelpers.Styled("EzSubtlePillBorderStyle"), Padding = new(wrap ? 8 : 10, 4, wrap ? 8 : 10, 4),
            Child = new TextBlock { Text = text, FontSize = is2D ? 12 : 13, FontWeight = FontWeights.SemiBold, MaxWidth = wrap ? 92 : double.PositiveInfinity, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextAlignment = TextAlignment.Center }
        };

        void WireCanvas()
        {
            canvas.Children.Clear();
            var (w, h) = (plane.ActualWidth, plane.ActualHeight);
            if (w < 80 || h < 80) return;
            var usableW = Math.Max(1, w - size);
            var usableH = Math.Max(1, h - size - labelH);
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
                    var cx = Math.Clamp(pos.X, 0, 1) * usableW + size / 2;
                    var top = Math.Max(6, axisY - size - 34 - (i % 2) * (size + 28));
                    var stem = new Rectangle { Width = 2, Height = Math.Max(6, axisY - top - 4), Style = UiHelpers.Styled("EzAxisStemRectStyle"), Opacity = 0.55, IsHitTestVisible = false };
                    Canvas.SetLeft(stem, cx - 1); Canvas.SetTop(stem, top + 4); canvas.Children.Add(stem);
                    var dot = new Ellipse { Width = 8, Height = 8, Style = UiHelpers.Styled("EzAccentDotEllipseStyle"), IsHitTestVisible = false };
                    Canvas.SetLeft(dot, cx - 4); Canvas.SetTop(dot, axisY - 2); canvas.Children.Add(dot);
                    PlaceTile(id, pos, cx - size / 2, top);
                }
            }
            else
            {
                foreach (var (id, pos) in placed)
                    PlaceTile(id, pos, Math.Clamp(pos.X, 0, 1) * usableW, Math.Clamp(pos.Y, 0, 1) * usableH);
            }

            void PlaceTile(Guid id, ItemPosition pos, double left, double top)
            {
                var tile = UiHelpers.BuildTile(_vm.ItemViewModels[id], size, _vm.ShowItemLabels, _vm, it => EditItemRequested?.Invoke(this, it), nativeDrag: false);
                tile.PointerPressed += (_, a) =>
                {
                    if (!a.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) return;
                    _dragId = id; _dragEl = tile; _dragX = pos.X; _dragY = pos.Y; _dragSize = size;
                    canvas.CapturePointer(a.Pointer); a.Handled = true;
                };
                Canvas.SetLeft(tile, left); Canvas.SetTop(tile, top); canvas.Children.Add(tile);
            }
        }

        canvas.PointerMoved += (_, a) =>
        {
            if (_dragId is null || _dragEl is null) return;
            var pt = a.GetCurrentPoint(canvas).Position;
            var uw = Math.Max(1, plane.ActualWidth - _dragSize);
            var uh = Math.Max(1, plane.ActualHeight - _dragSize - labelH);
            _dragX = Math.Clamp((pt.X - _dragSize / 2) / uw, 0, 1);
            _dragY = is2D ? Math.Clamp((pt.Y - _dragSize / 2) / uh, 0, 1) : 0.5;
            Canvas.SetLeft(_dragEl, _dragX * uw);
            if (is2D) Canvas.SetTop(_dragEl, _dragY * uh);
        };
        canvas.PointerReleased += async (_, _) =>
        {
            if (_dragId is not { } id) return;
            var (x, y) = (_dragX, _dragY); _dragId = null; _dragEl = null; canvas.ReleasePointerCaptures();
            await _vm.SetItemPositionAsync(id, x, y);
        };
        canvas.PointerCaptureLost += (_, _) => { _dragId = null; _dragEl = null; };

        if (is2D)
        {
            plane.Style = null;
            var pb = new Border { Style = UiHelpers.Styled("EzTileBorderStyle"), CornerRadius = new(8) };
            var corners = new (HorizontalAlignment H, VerticalAlignment V, int I)[] { (HorizontalAlignment.Left, VerticalAlignment.Top, 0), (HorizontalAlignment.Right, VerticalAlignment.Top, 1), (HorizontalAlignment.Left, VerticalAlignment.Bottom, 2), (HorizontalAlignment.Right, VerticalAlignment.Bottom, 3) };
            foreach (var (h, v, i) in corners)
                plane.Children.Add(new TextBlock { Text = opts.QuadrantCornerLabels.ElementAtOrDefault(i) ?? "", Margin = new(12, 10, 12, 10), FontSize = 12, FontWeight = FontWeights.SemiBold, Opacity = 0.38, HorizontalAlignment = h, VerticalAlignment = v, IsHitTestVisible = false });
            plane.Children.Add(new Rectangle { Height = 2, Style = UiHelpers.Styled("EzAxisTickRectStyle"), Opacity = 0.32, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false });
            plane.Children.Add(new Rectangle { Width = 2, Style = UiHelpers.Styled("EzAxisTickRectStyle"), Opacity = 0.32, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false });
            plane.Children.Add(canvas);
            pb.Child = plane;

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
            plane.Children.Add(canvas);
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

        plane.Loaded += (_, _) => WireCanvas();
        plane.SizeChanged += (_, _) => WireCanvas();
        card.AllowDrop = true;
        card.DragOver += (_, e) => UiHelpers.HandleDragOver(e, is2D ? "Place on quadrant chart" : "Place on spectrum");
        card.Drop += async (_, e) =>
        {
            e.Handled = true;
            var pt = e.GetPosition(canvas);
            var nx = Math.Clamp((pt.X - size / 2) / Math.Max(1, plane.ActualWidth - size), 0, 1);
            var ny = is2D ? Math.Clamp((pt.Y - size / 2) / Math.Max(1, plane.ActualHeight - size - labelH), 0, 1) : 0.5;
            if (UiHelpers.TryGetDroppedItemId(e.DataView, out var id)) { await _vm.SetItemPositionAsync(id, nx, ny); return; }
            var def = e.GetDeferral();
            try { var ps = (await e.DataView.GetStorageItemsAsync()).OfType<Windows.Storage.StorageFile>().Select(f => f.Path).ToList(); if (ps.Count > 0) await _vm.AddFilesAsync(ps, pos: (nx, ny)); }
            finally { def.Complete(); }
        };
        return card;
    }
}
