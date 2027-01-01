using System.Runtime.InteropServices.WindowsRuntime;
using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace EzTierList.App.Views;

public sealed class EzWrapPanel : Panel
{
    public double HorizontalSpacing { get; set; } = 6;
    public double VerticalSpacing { get; set; } = 6;
    public bool CenterLines { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var maxW = double.IsInfinity(availableSize.Width) || double.IsNaN(availableSize.Width) ? double.MaxValue : availableSize.Width;
        double x = 0, y = 0, lineH = 0, totalW = 0;
        var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);

        foreach (var child in Children)
        {
            child.Measure(inf);
            var sz = child.DesiredSize;
            if (x > 0 && x + sz.Width > maxW)
            {
                totalW = Math.Max(totalW, x - HorizontalSpacing);
                x = 0; y += lineH + VerticalSpacing; lineH = 0;
            }
            x += sz.Width + HorizontalSpacing;
            lineH = Math.Max(lineH, sz.Height);
        }
        if (x > 0) totalW = Math.Max(totalW, x - HorizontalSpacing);
        return new Size(Math.Min(totalW, maxW), y + lineH);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var maxW = finalSize.Width > 0 ? finalSize.Width : double.MaxValue;
        var lines = new List<(List<UIElement> Items, double Width, double Height)>();
        var cur = new List<UIElement>();
        double x = 0, lineH = 0;

        foreach (var child in Children)
        {
            var sz = child.DesiredSize;
            if (cur.Count > 0 && x + sz.Width > maxW)
            {
                lines.Add((cur, x - HorizontalSpacing, lineH));
                cur = []; x = 0; lineH = 0;
            }
            cur.Add(child);
            x += sz.Width + HorizontalSpacing;
            lineH = Math.Max(lineH, sz.Height);
        }
        if (cur.Count > 0) lines.Add((cur, x - HorizontalSpacing, lineH));

        double y = 0;
        foreach (var (items, lw, lh) in lines)
        {
            var ox = CenterLines ? Math.Max(0, (finalSize.Width - lw) / 2) : 0;
            foreach (var child in items)
            {
                var sz = child.DesiredSize;
                child.Arrange(new Rect(ox, y + (lh - sz.Height) / 2, sz.Width, sz.Height));
                ox += sz.Width + HorizontalSpacing;
            }
            y += lh + VerticalSpacing;
        }
        return finalSize;
    }
}

public sealed record TileDropTag(Guid ItemId);
public sealed record BrowserDropPayload(string? Html, Uri? WebLink, string? Text, byte[]? BitmapBytes);

public static class UiHelpers
{
    public const string DragItemIdKey = "EzTierItemId";
    public const string DragBracketSlotKey = "EzDragBracketSlot";
    public static Style? Styled(string key) => Application.Current.Resources[key] as Style;

    public static bool TryGetDroppedItemId(DataPackageView dv, out Guid id)
    {
        id = Guid.Empty;
        return dv.Properties.TryGetValue(DragItemIdKey, out var raw) && raw is string s && Guid.TryParse(s, out id);
    }

    public static bool TryGetDroppedBracketSlot(DataPackageView dv, out string? slot)
    {
        slot = null;
        if (dv.Properties.TryGetValue(DragBracketSlotKey, out var raw) && raw is string s && !string.IsNullOrWhiteSpace(s))
        { slot = s; return true; }
        return false;
    }

    public static bool CanAcceptBrowserImage(DataPackageView dv) =>
        dv.Contains(StandardDataFormats.Bitmap) ||
        dv.Contains(StandardDataFormats.Html) ||
        dv.Contains(StandardDataFormats.WebLink) ||
        dv.Contains(StandardDataFormats.Text);

    public static void HandleDragOver(DragEventArgs e, string moveCaption = "Move here", bool allowBrowserImage = true)
    {
        if (e.DataView.Properties.ContainsKey(DragItemIdKey)) { e.AcceptedOperation = DataPackageOperation.Move; e.DragUIOverride.Caption = moveCaption; e.Handled = true; }
        else if (e.DataView.Contains(StandardDataFormats.StorageItems)) { e.AcceptedOperation = DataPackageOperation.Copy; e.DragUIOverride.Caption = "Attach file(s)"; e.Handled = true; }
        else if (allowBrowserImage && CanAcceptBrowserImage(e.DataView)) { e.AcceptedOperation = DataPackageOperation.Copy; e.DragUIOverride.Caption = "Add image"; e.Handled = true; }
    }

    public static async Task<BrowserDropPayload?> ExtractBrowserDropAsync(DataPackageView dv)
    {
        string? html = null, text = null;
        Uri? webLink = null;
        byte[]? bitmapBytes = null;

        if (dv.Contains(StandardDataFormats.Html))
        {
            try { html = await dv.GetHtmlFormatAsync(); } catch { }
        }
        if (dv.Contains(StandardDataFormats.WebLink))
        {
            try { webLink = await dv.GetWebLinkAsync(); } catch { }
        }
        if (dv.Contains(StandardDataFormats.Text))
        {
            try { text = await dv.GetTextAsync(); } catch { }
        }
        if (dv.Contains(StandardDataFormats.Bitmap))
        {
            try
            {
                var bmpRef = await dv.GetBitmapAsync();
                using var stream = await bmpRef.OpenReadAsync();
                bitmapBytes = await ReadBitmapStreamAsImageBytesAsync(stream);
            }
            catch { }
        }

        if (html is null && webLink is null && text is null && bitmapBytes is null) return null;
        return new BrowserDropPayload(html, webLink, text, bitmapBytes);
    }

    private static async Task<byte[]?> ReadBitmapStreamAsImageBytesAsync(IRandomAccessStream stream)
    {
        if (stream.Size == 0 || stream.Size > 25 * 1024 * 1024) return null;
        stream.Seek(0);
        var raw = new byte[stream.Size];
        using (var reader = new DataReader(stream.GetInputStreamAt(0)))
        {
            await reader.LoadAsync((uint)raw.Length);
            reader.ReadBytes(raw);
        }
        if (WebImageHelper.DetectImageExtension(raw) is not null) return raw;

        try
        {
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var soft = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            using var outStream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, outStream);
            encoder.SetSoftwareBitmap(soft);
            await encoder.FlushAsync();
            outStream.Seek(0);
            var png = new byte[outStream.Size];
            using var outReader = new DataReader(outStream.GetInputStreamAt(0));
            await outReader.LoadAsync((uint)png.Length);
            outReader.ReadBytes(png);
            return png;
        }
        catch { return null; }
    }

    public static void AttachDrop(UIElement target, string moveCaption, Func<Guid, Task> onItem, Func<List<string>, Task> onFiles, Func<BrowserDropPayload, Task>? onBrowserDrop = null) =>
        AttachDrop(target, moveCaption, (id, _) => onItem(id), onFiles, onBrowserDrop);

    public static void AttachDrop(UIElement target, string moveCaption, Func<Guid, string?, Task> onItem, Func<List<string>, Task> onFiles, Func<BrowserDropPayload, Task>? onBrowserDrop = null)
    {
        target.AllowDrop = true;
        target.DragOver += (_, e) => HandleDragOver(e, moveCaption, allowBrowserImage: onBrowserDrop is not null);
        target.Drop += async (_, e) =>
        {
            e.Handled = true;
            if (TryGetDroppedItemId(e.DataView, out var id))
            {
                TryGetDroppedBracketSlot(e.DataView, out var slot);
                await onItem(id, slot);
                return;
            }
            List<string> paths = [];
            BrowserDropPayload? payload = null;
            var def = e.GetDeferral();
            try
            {
                if (e.DataView.Contains(StandardDataFormats.StorageItems))
                {
                    try { paths = (await e.DataView.GetStorageItemsAsync()).OfType<StorageFile>().Select(f => f.Path).ToList(); }
                    catch { }
                }
                if (paths.Count == 0 && onBrowserDrop is not null && CanAcceptBrowserImage(e.DataView))
                    payload = await ExtractBrowserDropAsync(e.DataView);
            }
            finally { def.Complete(); }
            if (paths.Count > 0) await onFiles(paths);
            else if (payload is not null && onBrowserDrop is not null) await onBrowserDrop(payload);
        };
    }

    public static void AttachItemSwapDrop(FrameworkElement target, Guid targetItemId, TierListEditorViewModel vm)
    {
        target.AllowDrop = true;
        target.DragOver += (_, e) =>
        {
            if (!TryGetDroppedItemId(e.DataView, out var srcId)) return;
            e.Handled = true;
            if (srcId == targetItemId) { e.AcceptedOperation = DataPackageOperation.None; return; }
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = "Swap items";
            target.Opacity = 0.65;
        };
        target.DragLeave += (_, _) => target.Opacity = 1.0;
        target.Drop += async (_, e) =>
        {
            target.Opacity = 1.0;
            if (!TryGetDroppedItemId(e.DataView, out var srcId)) return;
            e.Handled = true;
            if (srcId == targetItemId) return;
            TryGetDroppedBracketSlot(e.DataView, out var srcSlot);
            await vm.SwapItemsAsync(srcId, targetItemId, srcSlot);
        };
    }

    public static void StartDrag(UIElement el, TierItemViewModel item, string? bracketSlot = null)
    {
        el.CanDrag = true;
        el.DragStarting += (_, a) =>
        {
            a.Data.RequestedOperation = DataPackageOperation.Move;
            a.Data.Properties[DragItemIdKey] = item.Id.ToString("D");
            if (!string.IsNullOrWhiteSpace(bracketSlot)) a.Data.Properties[DragBracketSlotKey] = bracketSlot;
        };
    }

    public static MenuFlyoutItem MenuItem(string text, string glyph, Action onClick, bool enabled = true)
    {
        var mi = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
        mi.Click += (_, _) => onClick();
        return mi;
    }

    public static void AttachResizeGrip(Grid visualContainer, FrameworkElement hoverHost, FrameworkElement dragOwner, bool nativeDrag,
        Border? widthTarget, RowDefinition? heightRow, double origW, double origH, Action<double> onCommit)
    {
        var grip = new Border
        {
            Width = 16, Height = 16, CornerRadius = new(4, 0, 5, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Background = ColorHelperEx.ToBrush("#B818181B"), Opacity = 0,
            Child = new FontIcon { Glyph = "\uE740", FontSize = 9, Foreground = ColorHelperEx.ToBrush("#FFFFFF"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        ToolTipService.SetToolTip(grip, "Drag to resize thumbnail");
        visualContainer.Children.Add(grip);

        var resizing = false;
        var startPt = new Point();
        var curH = origH;
        var ratio = origW / Math.Max(1, origH);

        hoverHost.PointerEntered += (_, _) => grip.Opacity = 0.85;
        hoverHost.PointerExited += (_, _) => { if (!resizing) grip.Opacity = 0; };
        grip.PointerEntered += (_, _) => { if (nativeDrag) dragOwner.CanDrag = false; grip.Opacity = 1; };
        grip.PointerExited += (_, _) => { if (!resizing && nativeDrag) dragOwner.CanDrag = true; };
        grip.PointerPressed += (_, a) =>
        {
            if (!a.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            resizing = true;
            curH = origH;
            startPt = a.GetCurrentPoint(dragOwner.XamlRoot?.Content).Position;
            dragOwner.CanDrag = false;
            grip.CapturePointer(a.Pointer);
            a.Handled = true;
        };
        grip.PointerMoved += (_, a) =>
        {
            if (!resizing) return;
            var pt = a.GetCurrentPoint(dragOwner.XamlRoot?.Content).Position;
            var dx = pt.X - startPt.X;
            var dy = pt.Y - startPt.Y;
            var delta = Math.Abs(dy) >= Math.Abs(dx) ? dy : dx / Math.Max(0.45, ratio);
            curH = Math.Clamp(Math.Round(origH + delta), 48, 320);
            var curW = Math.Round(curH * ratio);
            visualContainer.Width = curW; visualContainer.Height = curH;
            if (widthTarget is not null) widthTarget.Width = curW;
            if (heightRow is not null) heightRow.Height = new GridLength(curH);
            a.Handled = true;
        };
        void End(object s, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs a)
        {
            if (!resizing) return;
            resizing = false; grip.Opacity = 0; grip.ReleasePointerCaptures();
            if (nativeDrag) dragOwner.CanDrag = true;
            a.Handled = true;
            if (Math.Abs(curH - origH) >= 2) onCommit(curH);
        }
        grip.PointerReleased += End;
        grip.PointerCaptureLost += End;
    }

    public static Border BuildTile(TierItemViewModel item, double tileW, double tileH, bool showLabel, TierListEditorViewModel vm,
        Action<TierItemViewModel> onEdit, bool nativeDrag = true, string? extraText = null, Action<TierItemViewModel>? extraAction = null)
    {
        var isTextOnly = item.Thumbnail is null && !item.HasAttachedFile;
        Border border;

        if (isTextOnly && !item.HasNotes)
        {
            // No attachment, no cover, no notes: render only the label as a clean pill
            border = new Border { Style = Styled("EzTileBorderStyle"), MinWidth = 48, MaxWidth = Math.Max(tileW, 180), VerticalAlignment = VerticalAlignment.Center };
            var pill = new Grid { MinHeight = 36 };
            pill.Children.Add(new Border { CornerRadius = new(5), Background = ColorHelperEx.ToBrush(item.AccentColorHex), Opacity = 0.22 });
            if (item.HasLabel)
                pill.Children.Add(new TextBlock { Text = item.DisplayLabel, FontSize = 13, FontWeight = FontWeights.Medium, Padding = new(12, 8, 12, 8), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            border.Child = pill;
        }
        else
        {
            border = new Border { Width = tileW, Style = Styled("EzTileBorderStyle") };
            var grid = new Grid();
            var visualRow = new RowDefinition { Height = new(tileH) };
            grid.RowDefinitions.Add(visualRow);
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto });

            var visual = new Grid { Width = tileW, Height = tileH };
            if (item.Thumbnail is null)
            {
                visual.Children.Add(new Border { CornerRadius = new(5), Background = ColorHelperEx.ToBrush(item.AccentColorHex), Opacity = 0.24 });
                if (item.HasAttachedFile)
                    visual.Children.Add(new FontIcon { Glyph = "\uE8A5", FontSize = Math.Max(16, Math.Min(tileW, tileH) * 0.28), Opacity = 0.85, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                else
                    visual.Children.Add(new TextBlock { Text = item.Notes, FontSize = Math.Min(tileW, tileH) < 84 ? 11 : 13, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(8, 6, 8, 6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            }
            else visual.Children.Add(new Image { Source = item.Thumbnail, Stretch = Stretch.UniformToFill });

            if (!string.IsNullOrWhiteSpace(item.ExtensionBadge))
                visual.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(3), Padding = new(4, 1, 4, 1), CornerRadius = new(4), Background = ColorHelperEx.ToBrush("#CC18181B"), Child = new TextBlock { Text = item.ExtensionBadge, FontSize = 9, FontWeight = FontWeights.SemiBold, Foreground = ColorHelperEx.ToBrush("#FFFFFF") } });

            grid.Children.Add(visual);
            if (showLabel && item.HasLabel)
            {
                var lbl = new TextBlock { Text = item.DisplayLabel, FontSize = 11, Padding = new(4, 2, 4, 3), TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, HorizontalAlignment = HorizontalAlignment.Center };
                Grid.SetRow(lbl, 1); grid.Children.Add(lbl);
            }
            border.Child = grid;
            if (!vm.IsTierSelectionMode)
                AttachResizeGrip(visual, border, border, nativeDrag, border, visualRow, tileW, tileH, h => _ = vm.SetItemCustomSizeAsync(item.Id, h));
        }

        border.Tag = new TileDropTag(item.Id);
        ToolTipService.SetToolTip(border, item.TooltipText);
        if (nativeDrag) StartDrag(border, item);
        if (!vm.IsTierSelectionMode) AttachItemSwapDrop(border, item.Id, vm);
        border.DoubleTapped += (_, e) => { e.Handled = true; if (item.HasAttachedFile) vm.OpenItemFile(item); else onEdit(item); };

        var menu = new MenuFlyout(); App.Services.ApplyTheme(menu);
        if (extraText is not null && extraAction is not null) { menu.Items.Add(MenuItem(extraText, "\uE72A", () => extraAction(item))); menu.Items.Add(new MenuFlyoutSeparator()); }
        menu.Items.Add(MenuItem("Edit item...", "\uE70F", () => onEdit(item)));
        if (item.Model.CustomSize.HasValue)
            menu.Items.Add(MenuItem("Reset thumbnail size", "\uE777", () => _ = vm.SetItemCustomSizeAsync(item.Id, null)));
        menu.Items.Add(MenuItem("Open file", "\uE8E5", () => vm.OpenItemFile(item), item.HasAttachedFile));
        menu.Items.Add(MenuItem("Show in Explorer", "\uE838", () => vm.RevealItemFile(item), item.HasAttachedFile));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem("Move to unranked", "\uE74B", () => _ = vm.UnplaceItemAsync(item.Id)));
        menu.Items.Add(MenuItem("Remove", "\uE74D", () => _ = vm.RemoveItemAsync(item.Id)));
        border.ContextFlyout = menu;
        return border;
    }

    public static EzWrapPanel BuildWrappingGrid(IEnumerable<UIElement> tiles, bool centerLines = false)
    {
        var panel = new EzWrapPanel { CenterLines = centerLines };
        foreach (var t in tiles) panel.Children.Add(t);
        return panel;
    }

    public static void ShowTierEditFlyout(FrameworkElement anchor, TierListEditorViewModel vm, TierRowViewModel tier, bool allowReorder = true)
    {
        var nameBox = new TextBox { Header = "Label", Text = tier.Name };
        var picker = new ColorPicker { Color = ColorHelperEx.ParseHex(tier.ColorHex), IsAlphaEnabled = false, IsMoreButtonVisible = false, IsColorChannelTextInputVisible = false, IsHexInputVisible = true };
        var panel = new StackPanel { Spacing = 10, Width = 280 };
        var flyout = new Flyout { Content = panel };
        App.Services.ApplyTheme(flyout);

        var undoPushed = false;
        void LiveUpdate()
        {
            var hex = ColorHelperEx.ToHex(picker.Color);
            var displayName = string.IsNullOrWhiteSpace(nameBox.Text) ? tier.Name : nameBox.Text.Trim();
            if (anchor is Button b)
            {
                b.Background = ColorHelperEx.ToBrush(hex);
                b.Foreground = ColorHelperEx.GetContrastBrush(hex);
                if (b.Content is TextBlock tb) tb.Text = displayName;
            }
            if (vm.UpdateTier(tier.Id, nameBox.Text, hex, invalidateSurface: false, pushUndo: !undoPushed))
                undoPushed = true;
        }
        nameBox.TextChanged += (_, _) => LiveUpdate();
        picker.ColorChanged += (_, _) => LiveUpdate();

        panel.Children.Add(nameBox); panel.Children.Add(picker);

        if (allowReorder)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var up = new Button { Content = "Move Up" }; up.Click += async (_, _) => { flyout.Hide(); await vm.MoveTierAsync(tier.Id, -1); };
            var dn = new Button { Content = "Move Down" }; dn.Click += async (_, _) => { flyout.Hide(); await vm.MoveTierAsync(tier.Id, 1); };
            row.Children.Add(up); row.Children.Add(dn); panel.Children.Add(row);
        }

        var dRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var clr = new Button { Content = "Clear" }; clr.Click += async (_, _) => { flyout.Hide(); await vm.ClearTierAsync(tier.Id); };
        dRow.Children.Add(clr);
        if (allowReorder) { var del = new Button { Content = "Delete Tier" }; del.Click += async (_, _) => { flyout.Hide(); await vm.DeleteTierAsync(tier.Id); }; dRow.Children.Add(del); }
        panel.Children.Add(dRow);
        flyout.ShowAt(anchor);
    }

    public static void AddThumbnailSizeControls(StackPanel panel, LayoutOptions opts, bool liveApply, Action<Action<LayoutOptions>>? apply, double defaultTileSize = 124)
    {
        var sizeLbl = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Text = opts.ItemSize.HasValue ? $"Thumbnail size: {opts.ItemSize.Value} px" : $"Thumbnail size: Default ({defaultTileSize:0} px)" };
        var resetBtn = new Button { Content = "Reset", Padding = new(8, 2, 8, 2), FontSize = 11, IsEnabled = opts.ItemSize.HasValue, HorizontalAlignment = HorizontalAlignment.Right };
        var slider = new Slider { Minimum = 56, Maximum = 260, StepFrequency = 4, Value = opts.ItemSize ?? defaultTileSize };
        var suppressing = false;
        CancellationTokenSource? debounceCts = null;
        slider.ValueChanged += (_, a) =>
        {
            if (suppressing) return;
            var px = (int)Math.Round(a.NewValue);
            sizeLbl.Text = $"Thumbnail size: {px} px";
            resetBtn.IsEnabled = true;
            if (!liveApply) { opts.ItemSize = px; return; }
            debounceCts?.Cancel();
            var cts = debounceCts = new CancellationTokenSource();
            _ = Task.Run(async () =>
            {
                try { await Task.Delay(160, cts.Token); panel.DispatcherQueue?.TryEnqueue(() => apply?.Invoke(o => o.ItemSize = px)); }
                catch (OperationCanceledException) { }
            }, cts.Token);
        };
        resetBtn.Click += (_, _) =>
        {
            debounceCts?.Cancel();
            suppressing = true;
            slider.Value = defaultTileSize;
            sizeLbl.Text = $"Thumbnail size: Default ({defaultTileSize:0} px)";
            resetBtn.IsEnabled = false;
            suppressing = false;
            if (liveApply) apply?.Invoke(o => o.ItemSize = null); else opts.ItemSize = null;
        };
        panel.Children.Add(new Grid { Children = { sizeLbl, resetBtn } });
        panel.Children.Add(slider);
    }

    public static ComboBox BuildItemAspectRatioCombo(LayoutOptions opts, bool liveApply, Action<Action<LayoutOptions>>? apply)
    {
        var itemAr = new ComboBox { Header = "Item thumbnail aspect ratio", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var p in LayoutMetadata.ItemAspectRatios) itemAr.Items.Add(new ComboBoxItem { Content = LayoutMetadata.GetAspectRatioLabel(p), Tag = p });
        itemAr.SelectedIndex = Math.Max(0, LayoutMetadata.ItemAspectRatios.ToList().IndexOf(opts.ItemAspectRatio));
        itemAr.SelectionChanged += (_, _) => { if (itemAr.SelectedItem is ComboBoxItem { Tag: AspectRatioPreset ap }) { if (liveApply) apply?.Invoke(o => o.ItemAspectRatio = ap); else opts.ItemAspectRatio = ap; } };
        return itemAr;
    }

    public static ComboBox BuildTierAspectRatioCombo(LayoutOptions opts, bool liveApply, Action<Action<LayoutOptions>>? apply)
    {
        var tierAr = new ComboBox { Header = "Tier aspect ratio", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var p in LayoutMetadata.TierAspectRatios) tierAr.Items.Add(new ComboBoxItem { Content = LayoutMetadata.GetTierAspectRatioLabel(p), Tag = p });
        tierAr.SelectedIndex = Math.Max(0, LayoutMetadata.TierAspectRatios.ToList().IndexOf(opts.TierAspectRatio));
        tierAr.SelectionChanged += (_, _) => { if (tierAr.SelectedItem is ComboBoxItem { Tag: TierAspectRatioPreset tp }) { if (liveApply) apply?.Invoke(o => o.TierAspectRatio = tp); else opts.TierAspectRatio = tp; } };
        return tierAr;
    }

    public static StackPanel BuildLayoutOptionsEditor(TierListLayout layout, LayoutOptions opts, bool liveApply, Action<Action<LayoutOptions>>? apply = null, Action? close = null, double defaultTileSize = 124, Action? onPickCustomTitleColor = null, bool includeItemAndTierSizing = true)
    {
        var panel = new StackPanel { Spacing = 8 };

        if (includeItemAndTierSizing)
        {
            AddThumbnailSizeControls(panel, opts, liveApply, apply, defaultTileSize);
            panel.Children.Add(BuildItemAspectRatioCombo(opts, liveApply, apply));
            if (LayoutMetadata.UsesTierRows(layout) || layout == TierListLayout.AlignmentChart)
                panel.Children.Add(BuildTierAspectRatioCombo(opts, liveApply, apply));
        }

        // Per-list Title & Subtitle rendering options
        var showTitleSw = new ToggleSwitch { Header = "Show title & subtitle", OffContent = "Off", OnContent = "On", IsOn = opts.ShowTitle };
        var titlePanel = new StackPanel { Spacing = 8, Visibility = opts.ShowTitle ? Visibility.Visible : Visibility.Collapsed };
        showTitleSw.Toggled += (_, _) =>
        {
            var on = showTitleSw.IsOn;
            titlePanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (liveApply) apply?.Invoke(o => o.ShowTitle = on); else opts.ShowTitle = on;
        };
        panel.Children.Add(showTitleSw);

        var subBox = new TextBox { Header = "Subtitle", PlaceholderText = "Optional subtitle...", Text = opts.SubtitleText ?? "" };
        CancellationTokenSource? subCts = null;
        subBox.TextChanged += (_, _) =>
        {
            var txt = subBox.Text;
            if (!liveApply) { opts.SubtitleText = txt; return; }
            subCts?.Cancel();
            var cts = subCts = new CancellationTokenSource();
            _ = Task.Run(async () =>
            {
                try { await Task.Delay(250, cts.Token); panel.DispatcherQueue?.TryEnqueue(() => apply?.Invoke(o => o.SubtitleText = txt)); }
                catch (OperationCanceledException) { }
            }, cts.Token);
        };
        titlePanel.Children.Add(subBox);

        var titleSizeLbl = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Text = $"Title size: {opts.TitleFontSize} px" };
        var titleSizeSlider = new Slider { Minimum = 12, Maximum = 72, StepFrequency = 2, Value = Math.Clamp(opts.TitleFontSize, 12, 72) };
        CancellationTokenSource? titleSizeCts = null;
        titleSizeSlider.ValueChanged += (_, a) =>
        {
            var px = (int)Math.Round(a.NewValue);
            titleSizeLbl.Text = $"Title size: {px} px";
            if (!liveApply) { opts.TitleFontSize = px; return; }
            titleSizeCts?.Cancel();
            var cts = titleSizeCts = new CancellationTokenSource();
            _ = Task.Run(async () =>
            {
                try { await Task.Delay(160, cts.Token); panel.DispatcherQueue?.TryEnqueue(() => apply?.Invoke(o => o.TitleFontSize = px)); }
                catch (OperationCanceledException) { }
            }, cts.Token);
        };
        titlePanel.Children.Add(titleSizeLbl);
        titlePanel.Children.Add(titleSizeSlider);

        var fontCombo = new ComboBox { Header = "Font", HorizontalAlignment = HorizontalAlignment.Stretch };
        var fontList = LayoutMetadata.BuiltInTitleFonts.ToList();
        var curFont = opts.TitleFontFamily?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(curFont) && !fontList.Any(f => string.Equals(f, curFont, StringComparison.OrdinalIgnoreCase)))
            fontList.Add(curFont);
        foreach (var f in fontList)
        {
            var item = new ComboBoxItem { Content = string.IsNullOrEmpty(f) ? "Default" : f, Tag = f };
            if (!string.IsNullOrEmpty(f)) item.FontFamily = new FontFamily(f);
            fontCombo.Items.Add(item);
        }
        fontCombo.SelectedIndex = Math.Max(0, fontList.FindIndex(f => string.Equals(f, curFont, StringComparison.OrdinalIgnoreCase)));
        fontCombo.SelectionChanged += (_, _) =>
        {
            if (fontCombo.SelectedItem is ComboBoxItem { Tag: string f })
            { if (liveApply) apply?.Invoke(o => o.TitleFontFamily = f); else opts.TitleFontFamily = f; }
        };
        titlePanel.Children.Add(fontCombo);

        var styleCombo = new ComboBox { Header = "Style", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var st in LayoutMetadata.TitleFontStyles)
            styleCombo.Items.Add(new ComboBoxItem { Content = st.ToString(), Tag = st });
        styleCombo.SelectedIndex = Math.Max(0, LayoutMetadata.TitleFontStyles.ToList().IndexOf(opts.TitleStyle));
        styleCombo.SelectionChanged += (_, _) =>
        {
            if (styleCombo.SelectedItem is ComboBoxItem { Tag: TitleFontStyle st })
            { if (liveApply) apply?.Invoke(o => o.TitleStyle = st); else opts.TitleStyle = st; }
        };
        titlePanel.Children.Add(styleCombo);

        var colorLbl = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Text = "Title color" };
        var colorResetBtn = new Button { Content = "Reset", Padding = new(8, 2, 8, 2), FontSize = 11, IsEnabled = !string.IsNullOrWhiteSpace(opts.TitleColorHex), HorizontalAlignment = HorizontalAlignment.Right };
        var colorHexBox = new TextBox { PlaceholderText = "Default (theme)", Text = opts.TitleColorHex ?? "" };
        var suppressingColor = false;
        CancellationTokenSource? colorCts = null;

        void ApplyTitleColor(string hex, bool updateBox)
        {
            colorResetBtn.IsEnabled = !string.IsNullOrWhiteSpace(hex);
            if (updateBox)
            {
                suppressingColor = true;
                colorHexBox.Text = hex;
                suppressingColor = false;
            }
            if (liveApply) apply?.Invoke(o => o.TitleColorHex = hex); else opts.TitleColorHex = hex;
        }

        colorResetBtn.Click += (_, _) => { colorCts?.Cancel(); ApplyTitleColor("", updateBox: true); };
        colorHexBox.TextChanged += (_, _) =>
        {
            if (suppressingColor) return;
            var raw = colorHexBox.Text.Trim();
            string? normalized = null;
            if (raw.Length == 0) normalized = "";
            else
            {
                var bare = raw.StartsWith('#') ? raw[1..] : raw;
                if (bare.Length == 6 && bare.All(Uri.IsHexDigit)) normalized = "#" + bare.ToUpperInvariant();
            }
            if (normalized is null) return;
            colorResetBtn.IsEnabled = normalized.Length > 0;
            if (!liveApply) { opts.TitleColorHex = normalized; return; }
            colorCts?.Cancel();
            var cts = colorCts = new CancellationTokenSource();
            var targetHex = normalized;
            _ = Task.Run(async () =>
            {
                try { await Task.Delay(200, cts.Token); panel.DispatcherQueue?.TryEnqueue(() => apply?.Invoke(o => o.TitleColorHex = targetHex)); }
                catch (OperationCanceledException) { }
            }, cts.Token);
        };

        var swatches = new EzWrapPanel { HorizontalSpacing = 4, VerticalSpacing = 4 };
        foreach (var hex in new[] { "#FFFFFF", "#18181B" }.Concat(ColorHelperEx.MinimalPalette))
        {
            var localHex = hex;
            var swBtn = new Button { Width = 22, Height = 22, Padding = new(0), CornerRadius = new(4), Background = ColorHelperEx.ToBrush(localHex) };
            ToolTipService.SetToolTip(swBtn, localHex);
            swBtn.Click += (_, _) => { colorCts?.Cancel(); ApplyTitleColor(localHex, updateBox: true); };
            swatches.Children.Add(swBtn);
        }

        var colorInputRow = new Grid { ColumnSpacing = 6 };
        colorInputRow.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        colorInputRow.Children.Add(colorHexBox);
        if (onPickCustomTitleColor is not null)
        {
            colorInputRow.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            var pickBtn = new Button { Content = "Picker..." };
            pickBtn.Click += (_, _) => onPickCustomTitleColor();
            Grid.SetColumn(pickBtn, 1);
            colorInputRow.Children.Add(pickBtn);
        }

        titlePanel.Children.Add(new Grid { Children = { colorLbl, colorResetBtn } });
        titlePanel.Children.Add(swatches);
        titlePanel.Children.Add(colorInputRow);
        panel.Children.Add(titlePanel);

        switch (layout)
        {
            case TierListLayout.Classic:
            case TierListLayout.Pyramid:
            case TierListLayout.RankedList:
                AddToggle(panel, "Show tier labels", opts.ShowTierLabels, v => { if (liveApply) apply?.Invoke(o => o.ShowTierLabels = v); else opts.ShowTierLabels = v; });
                break;
            case TierListLayout.Grid:
                var gc = new ComboBox { Header = "Grid columns", HorizontalAlignment = HorizontalAlignment.Stretch };
                foreach (var n in new[] { 2, 3, 4 }) gc.Items.Add(new ComboBoxItem { Content = $"{n} columns", Tag = n });
                gc.SelectedIndex = Math.Clamp(opts.GridColumns - 2, 0, 2);
                gc.SelectionChanged += (_, _) => { if (gc.SelectedItem is ComboBoxItem { Tag: int c }) { if (liveApply) apply?.Invoke(o => o.GridColumns = c); else opts.GridColumns = c; } };
                panel.Children.Add(gc);
                AddToggle(panel, "Show tier labels", opts.ShowGridTierLabels, v => { if (liveApply) apply?.Invoke(o => o.ShowGridTierLabels = v); else opts.ShowGridTierLabels = v; });
                break;
            case TierListLayout.AlignmentChart:
                AddToggle(panel, "Show tier labels", opts.ShowGridTierLabels, v => { if (liveApply) apply?.Invoke(o => o.ShowGridTierLabels = v); else opts.ShowGridTierLabels = v; });
                AddToggle(panel, "Show column & row headers", opts.ShowAlignmentHeaders, v => { if (liveApply) apply?.Invoke(o => o.ShowAlignmentHeaders = v); else opts.ShowAlignmentHeaders = v; });
                AddLiveTextOpt(panel, "Column headers (comma-separated)", string.Join(", ", opts.AlignmentColumns), v => opts.AlignmentColumns = SplitList(v, true), liveApply, v => apply?.Invoke(o => o.AlignmentColumns = SplitList(v, true)), delayMs: 350);
                AddLiveTextOpt(panel, "Row headers (comma-separated)", string.Join(", ", opts.AlignmentRows), v => opts.AlignmentRows = SplitList(v, true), liveApply, v => apply?.Invoke(o => o.AlignmentRows = SplitList(v, true)), delayMs: 350);
                break;
            case TierListLayout.Bracket:
                var bc = new ComboBox { Header = "Bracket size", HorizontalAlignment = HorizontalAlignment.Stretch };
                foreach (var n in new[] { 4, 8, 16 }) bc.Items.Add(new ComboBoxItem { Content = $"{n} entrants", Tag = n });
                bc.SelectedIndex = opts.BracketSize <= 4 ? 0 : opts.BracketSize <= 8 ? 1 : 2;
                var roundHdrPanel = new StackPanel { Spacing = 8, Visibility = opts.ShowBracketRoundHeaders ? Visibility.Visible : Visibility.Collapsed };
                var initHeaders = opts.BracketRoundHeaders.Count > 0 ? opts.BracketRoundHeaders : LayoutOptions.GetDefaultBracketRoundHeaders(opts.BracketSize);
                var suppressingHdrs = false;
                var rhBox = AddLiveTextOpt(roundHdrPanel, "Round headers (comma-separated)", string.Join(", ", initHeaders),
                    v => { if (!suppressingHdrs) opts.BracketRoundHeaders = SplitList(v, false); },
                    liveApply,
                    v => { if (!suppressingHdrs) apply?.Invoke(o => o.BracketRoundHeaders = SplitList(v, false)); },
                    delayMs: 220,
                    placeholder: "e.g. Quarterfinals, Semifinals, Finals, Champion");
                bc.SelectionChanged += (_, _) =>
                {
                    if (bc.SelectedItem is ComboBoxItem { Tag: int s })
                    {
                        if (liveApply) apply?.Invoke(o => o.BracketSize = s); else opts.BracketSize = s;
                        if (opts.BracketRoundHeaders.Count == 0)
                        {
                            suppressingHdrs = true;
                            rhBox.Text = string.Join(", ", LayoutOptions.GetDefaultBracketRoundHeaders(s));
                            suppressingHdrs = false;
                        }
                    }
                };
                panel.Children.Add(bc);
                AddToggle(panel, "Show round headers", opts.ShowBracketRoundHeaders, v =>
                {
                    roundHdrPanel.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
                    if (liveApply) apply?.Invoke(o => o.ShowBracketRoundHeaders = v); else opts.ShowBracketRoundHeaders = v;
                });
                panel.Children.Add(roundHdrPanel);
                break;
            case TierListLayout.Spectrum:
                var specLabelsPanel = new StackPanel { Spacing = 8, Visibility = opts.ShowSpectrumLabels ? Visibility.Visible : Visibility.Collapsed };
                AddToggle(panel, "Show labels", opts.ShowSpectrumLabels, v =>
                {
                    specLabelsPanel.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
                    if (liveApply) apply?.Invoke(o => o.ShowSpectrumLabels = v); else opts.ShowSpectrumLabels = v;
                });
                AddLiveTextOpt(specLabelsPanel, "Left label", opts.SpectrumLeftLabel, v => opts.SpectrumLeftLabel = v, liveApply, v => apply?.Invoke(o => o.SpectrumLeftLabel = v));
                AddLiveTextOpt(specLabelsPanel, "Right label", opts.SpectrumRightLabel, v => opts.SpectrumRightLabel = v, liveApply, v => apply?.Invoke(o => o.SpectrumRightLabel = v));
                panel.Children.Add(specLabelsPanel);
                break;
            case TierListLayout.QuadrantChart:
                var quadLabelsPanel = new StackPanel { Spacing = 8, Visibility = opts.ShowQuadrantLabels ? Visibility.Visible : Visibility.Collapsed };
                AddToggle(panel, "Show labels", opts.ShowQuadrantLabels, v =>
                {
                    quadLabelsPanel.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
                    if (liveApply) apply?.Invoke(o => o.ShowQuadrantLabels = v); else opts.ShowQuadrantLabels = v;
                });
                AddLiveTextOpt(quadLabelsPanel, "Top axis label", opts.QuadrantTopLabel, v => opts.QuadrantTopLabel = v, liveApply, v => apply?.Invoke(o => o.QuadrantTopLabel = v));
                AddLiveTextOpt(quadLabelsPanel, "Bottom axis label", opts.QuadrantBottomLabel, v => opts.QuadrantBottomLabel = v, liveApply, v => apply?.Invoke(o => o.QuadrantBottomLabel = v));
                AddLiveTextOpt(quadLabelsPanel, "Left axis label", opts.QuadrantLeftLabel, v => opts.QuadrantLeftLabel = v, liveApply, v => apply?.Invoke(o => o.QuadrantLeftLabel = v));
                AddLiveTextOpt(quadLabelsPanel, "Right axis label", opts.QuadrantRightLabel, v => opts.QuadrantRightLabel = v, liveApply, v => apply?.Invoke(o => o.QuadrantRightLabel = v));
                AddLiveTextOpt(quadLabelsPanel, "Corner labels (TL, TR, BL, BR)", string.Join(", ", opts.QuadrantCornerLabels), v => opts.QuadrantCornerLabels = SplitList(v, false), liveApply, v => apply?.Invoke(o => o.QuadrantCornerLabels = SplitList(v, false)));
                panel.Children.Add(quadLabelsPanel);
                break;
        }
        return panel;

        static List<string> SplitList(string txt, bool dropEmpty) => txt.Split(',', (dropEmpty ? StringSplitOptions.RemoveEmptyEntries : StringSplitOptions.None) | StringSplitOptions.TrimEntries).ToList();
        static TextBox AddLiveTextOpt(StackPanel p, string hdr, string val, Action<string> onEdit, bool live, Action<string>? onLive, int delayMs = 220, string? placeholder = null)
        {
            var tb = new TextBox { Header = hdr, Text = val };
            if (!string.IsNullOrEmpty(placeholder)) tb.PlaceholderText = placeholder;
            CancellationTokenSource? cts = null;
            tb.TextChanged += (_, _) =>
            {
                var txt = tb.Text;
                if (!live) { onEdit(txt); return; }
                cts?.Cancel();
                var localCts = cts = new CancellationTokenSource();
                _ = Task.Run(async () =>
                {
                    try { await Task.Delay(delayMs, localCts.Token); p.DispatcherQueue?.TryEnqueue(() => onLive?.Invoke(txt)); }
                    catch (OperationCanceledException) { }
                }, localCts.Token);
            };
            p.Children.Add(tb);
            return tb;
        }
        static void AddToggle(StackPanel p, string hdr, bool initial, Action<bool> onChanged)
        {
            var sw = new ToggleSwitch { Header = hdr, OffContent = "Off", OnContent = "On", IsOn = initial };
            sw.Toggled += (_, _) => onChanged(sw.IsOn);
            p.Children.Add(sw);
        }
    }

    public static async Task<bool> ConfirmDeleteAsync(XamlRoot root, string title, string message)
    {
        if (!App.Services.Config.General.ConfirmDelete) return true;
        var dlg = new ContentDialog { Title = title, Content = message, PrimaryButtonText = "Delete", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close, XamlRoot = root };
        App.Services.ApplyTheme(dlg);
        return await dlg.ShowAsync() == ContentDialogResult.Primary;
    }

    public static ComboBox BuildLayoutCombo(string? header = null, int selectedIndex = 0)
    {
        var cb = new ComboBox { Header = header, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var l in LayoutMetadata.All) cb.Items.Add(LayoutMetadata.GetDisplayName(l));
        cb.SelectedIndex = Math.Clamp(selectedIndex, 0, LayoutMetadata.All.Count - 1);
        return cb;
    }
}
