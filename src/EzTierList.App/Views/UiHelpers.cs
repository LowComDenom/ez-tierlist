using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace EzTierList.App.Views;

public sealed class EzWrapPanel : Panel {
    public double HorizontalSpacing { get; set; } = 6; public double VerticalSpacing { get; set; } = 6; public bool CenterLines { get; set; }

    protected override Size MeasureOverride(Size availableSize) {
        var maxW = double.IsInfinity(availableSize.Width) || double.IsNaN(availableSize.Width) ? double.MaxValue : availableSize.Width;
        double x = 0, y = 0, lineH = 0, totalW = 0;
        var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
        foreach (var c in Children) {
            c.Measure(inf); var sz = c.DesiredSize;
            if (x > 0 && x + sz.Width > maxW) { totalW = Math.Max(totalW, x - HorizontalSpacing); x = 0; y += lineH + VerticalSpacing; lineH = 0; }
            x += sz.Width + HorizontalSpacing; lineH = Math.Max(lineH, sz.Height);
        }
        return new(Math.Min(x > 0 ? Math.Max(totalW, x - HorizontalSpacing) : totalW, maxW), y + lineH);
    }

    protected override Size ArrangeOverride(Size finalSize) {
        var maxW = finalSize.Width > 0 ? finalSize.Width : double.MaxValue;
        double y = 0, x = 0, lineH = 0; var start = 0;
        void Flush(int end, double lw, double lh) {
            var ox = CenterLines ? Math.Max(0, (finalSize.Width - lw) / 2) : 0;
            for (var i = start; i < end; i++) {
                var sz = Children[i].DesiredSize;
                Children[i].Arrange(new(ox, y + (lh - sz.Height) / 2, sz.Width, sz.Height));
                ox += sz.Width + HorizontalSpacing;
            }
            y += lh + VerticalSpacing;
        }
        for (var i = 0; i < Children.Count; i++) {
            var sz = Children[i].DesiredSize;
            if (i > start && x + sz.Width > maxW) { Flush(i, x - HorizontalSpacing, lineH); start = i; x = 0; lineH = 0; }
            x += sz.Width + HorizontalSpacing; lineH = Math.Max(lineH, sz.Height);
        }
        if (start < Children.Count) Flush(Children.Count, x - HorizontalSpacing, lineH);
        return finalSize;
    }
}

public sealed class Debouncer(int delayMs) {
    private readonly DispatcherQueue? _queue = DispatcherQueue.GetForCurrentThread();
    private DispatcherQueueTimer? _timer; private Action? _pending;

    public void Run(Action action) {
        if (_queue is null) { action(); return; }
        _pending = action;
        if (_timer is null) {
            _timer = _queue.CreateTimer(); _timer.Interval = TimeSpan.FromMilliseconds(delayMs); _timer.IsRepeating = false;
            _timer.Tick += (_, _) => { var a = _pending; _pending = null; a?.Invoke(); };
        }
        _timer.Stop(); _timer.Start();
    }
    public void Cancel() { _timer?.Stop(); _pending = null; }
}

public static class Ui {
    public static Style? Styled(string key) => Application.Current.Resources.TryGetValue(key, out var v) ? v as Style : null;
    public static Visibility Vis(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

    public static T Align<T>(this T el, HorizontalAlignment? h = null, VerticalAlignment? v = null, Thickness? margin = null, double? opacity = null) where T : FrameworkElement {
        if (h is { } ha) el.HorizontalAlignment = ha; if (v is { } va) el.VerticalAlignment = va;
        if (margin is { } m) el.Margin = m; if (opacity is { } o) el.Opacity = o;
        return el;
    }

    public static StackPanel Stack(double gap = 8, params UIElement[] items) => MakeStack(Orientation.Vertical, gap, items);
    public static StackPanel HStack(double gap = 8, params UIElement[] items) => MakeStack(Orientation.Horizontal, gap, items);
    private static StackPanel MakeStack(Orientation o, double gap, UIElement[] items) { var p = new StackPanel { Orientation = o, Spacing = gap }; foreach (var e in items) p.Children.Add(e); return p; }

    public static Border Border(UIElement? child = null, string? style = null, Thickness? pad = null, double? radius = null, Brush? bg = null, double? w = null, double? h = null) {
        var b = new Border { Child = child };
        if (style is not null) b.Style = Styled(style); if (pad is { } p) b.Padding = p;
        if (radius is { } r) b.CornerRadius = new(r); if (bg is not null) b.Background = bg;
        if (w is { } width) b.Width = width; if (h is { } height) b.Height = height;
        return b;
    }

    public static TextBox Box(string? hdr = null, string? text = null, string? ph = null, double height = 0, Action<string>? onChanged = null) {
        var tb = new TextBox { Header = hdr, Text = text ?? "", PlaceholderText = ph ?? "" };
        if (height > 0) { tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.Wrap; tb.Height = height; }
        if (onChanged is not null) tb.TextChanged += (_, _) => onChanged(tb.Text);
        return tb;
    }

    public static Grid Grid(string? cols = null, string? rows = null, double colGap = 0, double rowGap = 0, params (UIElement El, int Row, int Col)[] items) {
        var g = new Grid { ColumnSpacing = colGap, RowSpacing = rowGap };
        if (cols is not null) foreach (var t in cols.Split(',')) g.ColumnDefinitions.Add(new() { Width = ParseLen(t) });
        if (rows is not null) foreach (var t in rows.Split(',')) g.RowDefinitions.Add(new() { Height = ParseLen(t) });
        foreach (var (el, r, c) in items) {
            if (r > 0 && el is FrameworkElement fr) Microsoft.UI.Xaml.Controls.Grid.SetRow(fr, r);
            if (c > 0 && el is FrameworkElement fc) Microsoft.UI.Xaml.Controls.Grid.SetColumn(fc, c);
            g.Children.Add(el);
        }
        return g;
        static GridLength ParseLen(string t) => t.Trim() switch { "*" => new(1, GridUnitType.Star), "Auto" or "auto" => GridLength.Auto, var s when double.TryParse(s, out var px) => new(px), _ => GridLength.Auto };
    }

    public static TextBlock Text(string text, double size = 14, bool bold = false, double opacity = 1, bool wrap = false, bool center = false, int maxLines = 0, bool trim = false) {
        var tb = new TextBlock {
            Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Opacity = opacity,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            TextAlignment = center ? TextAlignment.Center : TextAlignment.Left, TextTrimming = trim ? TextTrimming.CharacterEllipsis : TextTrimming.None
        };
        if (maxLines > 0) tb.MaxLines = maxLines; return tb;
    }

    public static FontIcon Icon(string glyph, double size = 14, Brush? fg = null) { var ic = new FontIcon { Glyph = glyph, FontSize = size }; if (fg is not null) ic.Foreground = fg; return ic; }
    public static Button IconBtn(string glyph, Action? onClick = null, string? tip = null, double iconSize = 13, Thickness? pad = null) => Btn(Icon(glyph, iconSize), onClick, tip, pad: pad ?? new Thickness(7, 6, 7, 6));
    public static ColorPicker ColorPicker(string? hex) => new() { Color = ColorHelperEx.ParseHex(hex), IsAlphaEnabled = false, IsMoreButtonVisible = false, IsColorChannelTextInputVisible = false, IsHexInputVisible = true };
    public static MenuFlyout Menu(params MenuFlyoutItemBase[] items) { var m = new MenuFlyout(); foreach (var i in items) m.Items.Add(i); App.Services.ApplyTheme(m); return m; }
    public static Flyout ShowFlyout(FrameworkElement anchor, UIElement content) { var f = new Flyout { Content = content }; App.Services.ApplyTheme(f); f.ShowAt(anchor); return f; }
    public static ToggleSwitch Toggle(string? hdr, bool isOn, Action<bool> onChanged) { var sw = new ToggleSwitch { Header = hdr, OffContent = "Off", OnContent = "On", IsOn = isOn }; sw.Toggled += (_, _) => onChanged(sw.IsOn); return sw; }
    public static MenuFlyoutItem MenuItem(string text, string? glyph, Action onClick, bool enabled = true) { var mi = new MenuFlyoutItem { Text = text, IsEnabled = enabled }; if (glyph is not null) mi.Icon = new FontIcon { Glyph = glyph }; mi.Click += (_, _) => onClick(); return mi; }
    public static MenuFlyoutItem MenuItem(string text, string? glyph, Func<Task> onClick, bool enabled = true) => MenuItem(text, glyph, () => { _ = App.Services.RunSafeAsync(onClick); }, enabled);

    public static Button Btn(object content, Action? onClick = null, string? tip = null, bool accent = false, bool stretch = false, Thickness? pad = null) {
        var b = new Button { Content = content };
        if (accent) b.Style = Styled("AccentButtonStyle"); if (stretch) b.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (pad is { } p) b.Padding = p; if (tip is not null) ToolTipService.SetToolTip(b, tip); if (onClick is not null) b.Click += (_, _) => onClick();
        return b;
    }
    public static Button Btn(object content, Func<Task> onClick, string? tip = null, bool accent = false, bool stretch = false, Thickness? pad = null) =>
        Btn(content, () => { _ = App.Services.RunSafeAsync(onClick); }, tip, accent, stretch, pad);

    public static ComboBox Combo<T>(string? hdr, IReadOnlyList<T> items, T sel, Func<T, string> lbl, Action<T> onChanged, Action<ComboBoxItem, T>? styleItem = null) {
        var (cb, idx) = (new ComboBox { Header = hdr, HorizontalAlignment = HorizontalAlignment.Stretch }, 0);
        for (var i = 0; i < items.Count; i++) { var ci = new ComboBoxItem { Content = lbl(items[i]), Tag = items[i] }; styleItem?.Invoke(ci, items[i]); cb.Items.Add(ci); if (EqualityComparer<T>.Default.Equals(items[i], sel)) idx = i; }
        cb.SelectedIndex = idx; cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is ComboBoxItem { Tag: T v }) onChanged(v); }; return cb;
    }

    public static EzWrapPanel Swatches(IEnumerable<string> hexes, double size, double gap, Action<string> onPick) {
        var p = new EzWrapPanel { HorizontalSpacing = gap, VerticalSpacing = gap };
        foreach (var h in hexes) { var local = h; var b = new Button { Width = size, Height = size, Padding = new(0), CornerRadius = new(4), Background = ColorHelperEx.ToBrush(local) }; ToolTipService.SetToolTip(b, local); b.Click += (_, _) => onPick(local); p.Children.Add(b); }
        return p;
    }
}

public sealed record TileDropTag(Guid ItemId);
public sealed record BrowserDropPayload(string? Html, Uri? WebLink, string? Text, byte[]? BitmapBytes);

public static class UiHelpers {
    public const string DragItemIdKey = "EzTierItemId", DragBracketSlotKey = "EzDragBracketSlot";
    public static bool TryGetDroppedItemId(DataPackageView dv, out Guid id) { id = Guid.Empty; return dv.Properties.TryGetValue(DragItemIdKey, out var r) && r is string s && Guid.TryParse(s, out id); }
    public static bool TryGetDroppedBracketSlot(DataPackageView dv, out string? slot) => (slot = dv.Properties.TryGetValue(DragBracketSlotKey, out var r) && r is string s && !string.IsNullOrWhiteSpace(s) ? s : null) is not null;
    public static bool CanAcceptBrowserImage(DataPackageView dv) => dv.Contains(StandardDataFormats.Bitmap) || dv.Contains(StandardDataFormats.Html) || dv.Contains(StandardDataFormats.WebLink) || dv.Contains(StandardDataFormats.Text);

    public static void HandleDragOver(DragEventArgs e, string caption = "Move here", bool allowBrowser = true) {
        if (e.DataView.Properties.ContainsKey(DragItemIdKey)) { e.AcceptedOperation = DataPackageOperation.Move; e.DragUIOverride.Caption = caption; e.Handled = true; }
        else if (e.DataView.Contains(StandardDataFormats.StorageItems)) { e.AcceptedOperation = DataPackageOperation.Copy; e.DragUIOverride.Caption = "Attach file(s)"; e.Handled = true; }
        else if (allowBrowser && CanAcceptBrowserImage(e.DataView)) { e.AcceptedOperation = DataPackageOperation.Copy; e.DragUIOverride.Caption = "Add image"; e.Handled = true; }
    }

    public static async Task<BrowserDropPayload?> ExtractBrowserDropAsync(DataPackageView dv) {
        string? html = null, text = null; Uri? link = null; byte[]? bmp = null;
        if (dv.Contains(StandardDataFormats.Html)) try { html = await dv.GetHtmlFormatAsync(); } catch { }
        if (dv.Contains(StandardDataFormats.WebLink)) try { link = await dv.GetWebLinkAsync(); } catch { }
        if (dv.Contains(StandardDataFormats.Text)) try { text = await dv.GetTextAsync(); } catch { }
        if (dv.Contains(StandardDataFormats.Bitmap)) try { using var st = await (await dv.GetBitmapAsync()).OpenReadAsync(); bmp = await ReadBitmapAsync(st); } catch { }
        return html is null && link is null && text is null && bmp is null ? null : new(html, link, text, bmp);

        static async Task<byte[]?> ReadBitmapAsync(IRandomAccessStream s) {
            if (s.Size == 0 || s.Size > 25 * 1024 * 1024) return null;
            var raw = await ReadAllAsync(s);
            if (WebImageHelper.DetectImageExtension(raw) is not null) return raw;
            try {
                s.Seek(0);
                var soft = await (await BitmapDecoder.CreateAsync(s)).GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                using var outSt = new InMemoryRandomAccessStream();
                var enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, outSt);
                enc.SetSoftwareBitmap(soft); await enc.FlushAsync(); return await ReadAllAsync(outSt);
            }
            catch { return null; }
        }
        static async Task<byte[]> ReadAllAsync(IRandomAccessStream s) {
            s.Seek(0); var b = new byte[s.Size]; using var rd = new DataReader(s.GetInputStreamAt(0));
            await rd.LoadAsync((uint)b.Length); rd.ReadBytes(b); return b;
        }
    }

    public static void AttachDrop(UIElement t, string cap, Func<Guid, Task> onItem, Func<List<string>, Task> onFiles, Func<BrowserDropPayload, Task>? onBr = null) =>
        AttachDropWithPoint(t, null, cap, (id, _, _) => onItem(id), (ps, _) => onFiles(ps), onBr is null ? null : (p, _) => onBr(p));

    public static void AttachDrop(UIElement t, string cap, Func<Guid, string?, Task> onItem, Func<List<string>, Task> onFiles, Func<BrowserDropPayload, Task>? onBr = null) =>
        AttachDropWithPoint(t, null, cap, (id, sl, _) => onItem(id, sl), (ps, _) => onFiles(ps), onBr is null ? null : (p, _) => onBr(p));

    public static void AttachDropWithPoint(UIElement target, UIElement? rel, string caption,
        Func<Guid, string?, Point, Task> onItem, Func<List<string>, Point, Task> onFiles, Func<BrowserDropPayload, Point, Task>? onBrowser = null) {
        target.AllowDrop = true;
        target.DragOver += (_, e) => HandleDragOver(e, caption, onBrowser is not null);
        target.Drop += async (_, e) => {
            e.Handled = true; var pt = e.GetPosition(rel ?? target);
            if (TryGetDroppedItemId(e.DataView, out var id)) { TryGetDroppedBracketSlot(e.DataView, out var slot); await App.Services.RunSafeAsync(() => onItem(id, slot, pt), "Drop failed"); return; }
            List<string> paths = []; BrowserDropPayload? payload = null; var def = e.GetDeferral();
            try {
                if (e.DataView.Contains(StandardDataFormats.StorageItems))
                    try { paths = (await e.DataView.GetStorageItemsAsync()).OfType<StorageFile>().Select(f => f.Path).ToList(); } catch { }
                if (paths.Count == 0 && onBrowser is not null && CanAcceptBrowserImage(e.DataView)) payload = await ExtractBrowserDropAsync(e.DataView);
            }
            finally { def.Complete(); }
            if (paths.Count > 0) await App.Services.RunSafeAsync(() => onFiles(paths, pt), "Drop failed");
            else if (payload is not null && onBrowser is not null) await App.Services.RunSafeAsync(() => onBrowser(payload, pt), "Drop failed");
        };
    }

    public static void AttachItemSwapDrop(FrameworkElement target, Guid targetId, TierListEditorViewModel vm) {
        target.AllowDrop = true;
        target.DragOver += (_, e) => {
            if (!TryGetDroppedItemId(e.DataView, out var src)) return;
            e.Handled = true; if (src == targetId) { e.AcceptedOperation = DataPackageOperation.None; return; }
            e.AcceptedOperation = DataPackageOperation.Move; e.DragUIOverride.Caption = "Swap items"; target.Opacity = 0.65;
        };
        target.DragLeave += (_, _) => target.Opacity = 1.0;
        target.Drop += async (_, e) => {
            target.Opacity = 1.0; if (!TryGetDroppedItemId(e.DataView, out var src)) return;
            e.Handled = true; if (src == targetId) return;
            TryGetDroppedBracketSlot(e.DataView, out var sl); await App.Services.RunSafeAsync(() => vm.MutateAsync(d => d.SwapItems(src, targetId, sl)), "Swap failed");
        };
    }

    public static void StartDrag(UIElement el, TierItemViewModel item, string? bracketSlot = null) {
        el.CanDrag = true;
        el.DragStarting += (_, a) => {
            a.Data.RequestedOperation = DataPackageOperation.Move; a.Data.Properties[DragItemIdKey] = item.Id.ToString("D");
            if (!string.IsNullOrWhiteSpace(bracketSlot)) a.Data.Properties[DragBracketSlotKey] = bracketSlot;
        };
    }

    public static Grid BuildItemVisual(TierItemViewModel item, double w, double h, bool showExtBadge, double iconSize,
        double notesSize, string fileGlyph = "\uE8A5", bool contrastFileIcon = false, int notesMaxLines = 0) {
        var vis = new Grid { Width = w, Height = h };
        if (item.Thumbnail is not null)
            vis.Children.Add(Ui.Border(new Image { Source = item.Thumbnail, Stretch = Stretch.UniformToFill }, radius: 5));
        else if (item.HasAttachedFile) {
            vis.Children.Add(Ui.Border(radius: 5, bg: ColorHelperEx.ToBrush(item.AccentColorHex)).Align(opacity: contrastFileIcon ? 0.85 : 0.24));
            vis.Children.Add(Ui.Icon(fileGlyph, iconSize, contrastFileIcon ? ColorHelperEx.GetContrastBrush(item.AccentColorHex) : null)
                .Align(HorizontalAlignment.Center, VerticalAlignment.Center, opacity: contrastFileIcon ? 1 : 0.85));
        }
        else {
            vis.Children.Add(Ui.Border(radius: 5, bg: ColorHelperEx.ToBrush(item.AccentColorHex)).Align(opacity: 0.24));
            vis.Children.Add(Ui.Text(item.Notes, notesSize, wrap: true, center: true, maxLines: notesMaxLines, trim: true)
                .Align(HorizontalAlignment.Center, VerticalAlignment.Center, new(notesMaxLines > 0 ? 2 : 8, notesMaxLines > 0 ? 2 : 6, notesMaxLines > 0 ? 2 : 8, notesMaxLines > 0 ? 2 : 6)));
        }
        if (showExtBadge && !string.IsNullOrWhiteSpace(item.ExtensionBadge)) {
            var badgeTxt = Ui.Text(item.ExtensionBadge, 9, bold: true); badgeTxt.Foreground = ColorHelperEx.ToBrush("#FFFFFF");
            vis.Children.Add(Ui.Border(badgeTxt, pad: new(4, 1, 4, 1), radius: 4, bg: ColorHelperEx.ToBrush("#CC18181B"))
                .Align(HorizontalAlignment.Right, VerticalAlignment.Top, new(3)));
        }
        return vis;
    }

    public static void AttachItemInteractions(FrameworkElement el, TierItemViewModel item, TierListEditorViewModel vm,
        Action<TierItemViewModel> onEdit, bool nativeDrag = true, bool allowSwapDrop = true, string? bracketSlot = null,
        bool showExplorer = true, bool allowResizeReset = true, string? unplaceLabel = null, Action? onUnplace = null,
        string? extraText = null, Action? extraAction = null) {
        el.Tag = new TileDropTag(item.Id); ToolTipService.SetToolTip(el, item.TooltipText);
        if (nativeDrag) StartDrag(el, item, bracketSlot);
        if (allowSwapDrop && !vm.IsTierSelectionMode) AttachItemSwapDrop(el, item.Id, vm);
        el.DoubleTapped += (_, e) => { e.Handled = true; if (item.HasAttachedFile) vm.OpenItemFile(item); else onEdit(item); };
        el.ContextRequested += (s, args) => {
            args.Handled = true; var menu = new MenuFlyout();
            if (extraText is not null && extraAction is not null) { menu.Items.Add(Ui.MenuItem(extraText, "\uE72A", extraAction)); menu.Items.Add(new MenuFlyoutSeparator()); }
            menu.Items.Add(Ui.MenuItem("Edit item...", "\uE70F", () => onEdit(item)));
            if (allowResizeReset && item.Model.CustomSize.HasValue) menu.Items.Add(Ui.MenuItem("Reset thumbnail size", "\uE777", () => { _ = vm.SetItemCustomSizeAsync(item.Id, null); }));
            menu.Items.Add(Ui.MenuItem("Open file", "\uE8E5", () => vm.OpenItemFile(item), item.HasAttachedFile));
            if (showExplorer) menu.Items.Add(Ui.MenuItem("Show in Explorer", "\uE838", () => vm.RevealItemFile(item), item.HasAttachedFile));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Ui.MenuItem(unplaceLabel ?? "Move to unranked", "\uE74B", () => { if (onUnplace is not null) onUnplace(); else _ = vm.MutateAsync(d => d.UnplaceItem(item.Id)); }));
            menu.Items.Add(Ui.MenuItem("Remove", "\uE74D", () => { _ = vm.MutateAsync(d => d.RemoveItem(item.Id)); }));
            App.Services.ApplyTheme(menu);
            if (args.TryGetPosition(el, out var pt)) menu.ShowAt(el, new FlyoutShowOptions { Position = pt }); else menu.ShowAt(el);
        };
    }

    public static void AttachResizeGrip(Grid vis, FrameworkElement hoverHost, FrameworkElement dragOwner, bool nativeDrag,
        Border? widthTarget, RowDefinition? heightRow, double origW, double origH, Action<double> onCommit) {
        var grip = new Border {
            Width = 16, Height = 16, CornerRadius = new(4, 0, 5, 0), Background = ColorHelperEx.ToBrush("#B818181B"),
            Child = Ui.Icon("\uE740", 9, ColorHelperEx.ToBrush("#FFFFFF"))
        }.Align(HorizontalAlignment.Right, VerticalAlignment.Bottom, opacity: 0);
        ToolTipService.SetToolTip(grip, "Drag to resize thumbnail"); vis.Children.Add(grip);
        var (resizing, startPt, curH, ratio) = (false, new Point(), origH, origW / Math.Max(1, origH));

        hoverHost.PointerEntered += (_, _) => grip.Opacity = 0.85;
        hoverHost.PointerExited += (_, _) => { if (!resizing) grip.Opacity = 0; };
        grip.PointerEntered += (_, _) => { if (nativeDrag) dragOwner.CanDrag = false; grip.Opacity = 1; };
        grip.PointerExited += (_, _) => { if (!resizing && nativeDrag) dragOwner.CanDrag = true; };
        grip.PointerPressed += (_, a) => {
            if (!a.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            resizing = true; curH = origH; startPt = a.GetCurrentPoint(dragOwner.XamlRoot?.Content).Position;
            dragOwner.CanDrag = false; grip.CapturePointer(a.Pointer); a.Handled = true;
        };
        grip.PointerMoved += (_, a) => {
            if (!resizing) return;
            var pt = a.GetCurrentPoint(dragOwner.XamlRoot?.Content).Position; var (dx, dy) = (pt.X - startPt.X, pt.Y - startPt.Y);
            curH = Math.Clamp(Math.Round(origH + (Math.Abs(dy) >= Math.Abs(dx) ? dy : dx / Math.Max(0.45, ratio))), 48, 320);
            var curW = Math.Round(curH * ratio); vis.Width = curW; vis.Height = curH;
            if (widthTarget is not null) widthTarget.Width = curW;
            if (heightRow is not null) heightRow.Height = new(curH);
            a.Handled = true;
        };
        void End(object s, PointerRoutedEventArgs a) {
            if (!resizing) return;
            resizing = false; grip.Opacity = 0; grip.ReleasePointerCaptures();
            if (nativeDrag) dragOwner.CanDrag = true; a.Handled = true;
            if (Math.Abs(curH - origH) >= 2) onCommit(curH);
        }
        grip.PointerReleased += End; grip.PointerCaptureLost += End;
    }

    public static Border BuildTile(TierItemViewModel item, double w, double h, bool showLabel,
        TierListEditorViewModel vm, Action<TierItemViewModel> onEdit, bool nativeDrag = true) {
        Border border;
        if (item.Thumbnail is null && !item.HasAttachedFile && !item.HasNotes) {
            var pill = new Grid { MinHeight = 36, Children = { Ui.Border(radius: 5, bg: ColorHelperEx.ToBrush(item.AccentColorHex)).Align(opacity: 0.22) } };
            if (item.HasLabel) {
                var tb = Ui.Text(item.DisplayLabel, 13, wrap: true, center: true, maxLines: 3, trim: true).Align(HorizontalAlignment.Center, VerticalAlignment.Center);
                tb.FontWeight = FontWeights.Medium; tb.Padding = new(12, 8, 12, 8); pill.Children.Add(tb);
            }
            border = Ui.Border(pill, "EzTileBorderStyle").Align(v: VerticalAlignment.Center);
            border.MinWidth = 48; border.MaxWidth = Math.Max(w, 180);
        }
        else {
            border = Ui.Border(style: "EzTileBorderStyle", w: w);
            var vRow = new RowDefinition { Height = new(h) };
            var grid = new Grid { RowDefinitions = { vRow, new() { Height = GridLength.Auto } } };
            var vis = BuildItemVisual(item, w, h, true, Math.Max(16, Math.Min(w, h) * 0.28), Math.Min(w, h) < 84 ? 11 : 13);
            grid.Children.Add(vis);
            if (showLabel && item.HasLabel) {
                var lbl = Ui.Text(item.DisplayLabel, 11, maxLines: 1, trim: true).Align(HorizontalAlignment.Center);
                lbl.Padding = new(4, 2, 4, 3); Grid.SetRow(lbl, 1); grid.Children.Add(lbl);
            }
            border.Child = grid;
            if (!vm.IsTierSelectionMode) AttachResizeGrip(vis, border, border, nativeDrag, border, vRow, w, h, nh => _ = vm.SetItemCustomSizeAsync(item.Id, nh));
        }
        AttachItemInteractions(border, item, vm, onEdit, nativeDrag);
        return border;
    }

    public static EzWrapPanel BuildWrappingGrid(IEnumerable<UIElement> tiles, bool centerLines = false) { var p = new EzWrapPanel { CenterLines = centerLines }; foreach (var t in tiles) p.Children.Add(t); return p; }

    public static void ShowTierEditFlyout(FrameworkElement anchor, TierListEditorViewModel vm, TierRow tier, bool allowReorder = true) {
        var (nameBox, picker, panel, undoPushed) = (Ui.Box("Label", tier.Name), Ui.ColorPicker(tier.ColorHex), new StackPanel { Spacing = 10, Width = 280 }, false);
        Flyout? flyout = null;
        void Live() {
            var hex = ColorHelperEx.ToHex(picker.Color);
            if (anchor is Button b) {
                b.Background = ColorHelperEx.ToBrush(hex); b.Foreground = ColorHelperEx.GetContrastBrush(hex);
                if (b.Content is TextBlock tb) tb.Text = string.IsNullOrWhiteSpace(nameBox.Text) ? tier.Name : nameBox.Text.Trim();
            }
            if (vm.UpdateTier(tier.Id, nameBox.Text, hex, false, !undoPushed)) undoPushed = true;
        }
        nameBox.TextChanged += (_, _) => Live(); picker.ColorChanged += (_, _) => Live();
        panel.Children.Add(nameBox); panel.Children.Add(picker);
        if (allowReorder) panel.Children.Add(Ui.HStack(6,
            Ui.Btn("Move Up", () => { flyout?.Hide(); _ = vm.MutateAsync(d => d.MoveTier(tier.Id, -1)); }),
            Ui.Btn("Move Down", () => { flyout?.Hide(); _ = vm.MutateAsync(d => d.MoveTier(tier.Id, 1)); })));
        var dRow = Ui.HStack(6, Ui.Btn("Clear", () => { flyout?.Hide(); _ = vm.MutateAsync(d => d.ClearTier(tier.Id)); }));
        if (allowReorder) dRow.Children.Add(Ui.Btn("Delete Tier", () => { flyout?.Hide(); _ = vm.MutateAsync(d => d.DeleteTier(tier.Id)); }));
        panel.Children.Add(dRow); flyout = Ui.ShowFlyout(anchor, panel);
    }

    public static void AddThumbnailSizeControls(StackPanel panel, LayoutOptions opts, bool liveApply, Action<Action<LayoutOptions>>? apply, double defSize = 124) {
        var lbl = Ui.Text(opts.ItemSize.HasValue ? $"Thumbnail size: {opts.ItemSize.Value} px" : $"Thumbnail size: Default ({defSize:0} px)", 12, bold: true).Align(v: VerticalAlignment.Center);
        var rst = Ui.Btn("Reset", pad: new(8, 2, 8, 2)).Align(HorizontalAlignment.Right); rst.FontSize = 11; rst.IsEnabled = opts.ItemSize.HasValue;
        var (slider, db, sup) = (new Slider { Minimum = 56, Maximum = 260, StepFrequency = 4, Value = opts.ItemSize ?? defSize }, new Debouncer(160), false);
        slider.ValueChanged += (_, a) => {
            if (sup) return; var px = (int)Math.Round(a.NewValue); lbl.Text = $"Thumbnail size: {px} px"; rst.IsEnabled = true;
            if (!liveApply) opts.ItemSize = px; else db.Run(() => apply?.Invoke(o => o.ItemSize = px));
        };
        rst.Click += (_, _) => {
            db.Cancel(); sup = true; slider.Value = defSize; lbl.Text = $"Thumbnail size: Default ({defSize:0} px)"; rst.IsEnabled = false; sup = false;
            if (liveApply) apply?.Invoke(o => o.ItemSize = null); else opts.ItemSize = null;
        };
        panel.Children.Add(new Grid { Children = { lbl, rst } }); panel.Children.Add(slider);
    }

    public static ComboBox BuildAspectRatioCombo(string hdr, AspectRatioPreset cur, bool live,
        Action<AspectRatioPreset> direct, Action<Action<LayoutOptions>>? apply, Action<LayoutOptions, AspectRatioPreset> set) =>
        Ui.Combo(hdr, LayoutMetadata.AspectRatios, cur, LayoutMetadata.GetAspectRatioLabel, p => { if (live) apply?.Invoke(o => set(o, p)); else direct(p); });

    public static StackPanel BuildLayoutOptionsEditor(TierListLayout layout, LayoutOptions opts, bool liveApply,
        Action<Action<LayoutOptions>>? apply = null, double defSize = 124, Action? onPickTitleColor = null, bool includeSizing = true) {
        var panel = new StackPanel { Spacing = 8 };
        void Set(Action<LayoutOptions> m) { if (liveApply) apply?.Invoke(m); else m(opts); }
        TextBox LiveBox(StackPanel p, string hdr, string val, Action<string> onVal, int ms = 220, string ph = "", Func<bool>? suppressed = null) {
            var db = new Debouncer(ms);
            var tb = Ui.Box(hdr, val, ph, onChanged: t => { if (suppressed?.Invoke() == true) return; if (!liveApply) onVal(t); else db.Run(() => onVal(t)); });
            p.Children.Add(tb); return tb;
        }
        StackPanel ToggleGroup(string label, bool isOn, Action<bool> onToggle) {
            var sub = new StackPanel { Spacing = 8, Visibility = Ui.Vis(isOn) };
            panel.Children.Add(Ui.Toggle(label, isOn, v => { sub.Visibility = Ui.Vis(v); onToggle(v); }));
            panel.Children.Add(sub); return sub;
        }
        static List<string> Split(string txt, bool drop) =>
            txt.Split(',', (drop ? StringSplitOptions.RemoveEmptyEntries : StringSplitOptions.None) | StringSplitOptions.TrimEntries).ToList();

        if (includeSizing) {
            AddThumbnailSizeControls(panel, opts, liveApply, apply, defSize);
            panel.Children.Add(BuildAspectRatioCombo("Item thumbnail aspect ratio", opts.ItemAspectRatio, liveApply, p => opts.ItemAspectRatio = p, apply, (o, p) => o.ItemAspectRatio = p));
            if (LayoutMetadata.UsesTierRows(layout) || layout == TierListLayout.AlignmentChart)
                panel.Children.Add(BuildAspectRatioCombo("Tier aspect ratio", opts.TierAspectRatio, liveApply, p => opts.TierAspectRatio = p, apply, (o, p) => o.TierAspectRatio = p));
        }

        var tp = ToggleGroup("Show title & subtitle", opts.ShowTitle, on => Set(o => o.ShowTitle = on));
        LiveBox(tp, "Subtitle", opts.SubtitleText ?? "", v => Set(o => o.SubtitleText = v), 250, "Optional subtitle...");
        var (tsLbl, tsSlider, tsDb) = (Ui.Text($"Title size: {opts.TitleFontSize} px", 12, bold: true), new Slider { Minimum = 12, Maximum = 72, StepFrequency = 2, Value = Math.Clamp(opts.TitleFontSize, 12, 72) }, new Debouncer(160));
        tsSlider.ValueChanged += (_, a) => { var px = (int)Math.Round(a.NewValue); tsLbl.Text = $"Title size: {px} px"; if (!liveApply) opts.TitleFontSize = px; else tsDb.Run(() => apply?.Invoke(o => o.TitleFontSize = px)); };
        tp.Children.Add(tsLbl); tp.Children.Add(tsSlider);

        var fonts = LayoutMetadata.BuiltInTitleFonts.ToList(); var curF = opts.TitleFontFamily?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(curF) && !fonts.Any(f => f.Equals(curF, StringComparison.OrdinalIgnoreCase))) fonts.Add(curF);
        tp.Children.Add(Ui.Combo("Font", fonts, fonts.FirstOrDefault(f => f.Equals(curF, StringComparison.OrdinalIgnoreCase)) ?? "",
            f => string.IsNullOrEmpty(f) ? "Default" : f, f => Set(o => o.TitleFontFamily = f), (ci, f) => { if (!string.IsNullOrEmpty(f)) ci.FontFamily = new FontFamily(f); }));
        tp.Children.Add(Ui.Combo("Style", LayoutMetadata.TitleFontStyles, opts.TitleStyle, st => st.ToString(), st => Set(o => o.TitleStyle = st)));

        var cLbl = Ui.Text("Title color", 12, bold: true).Align(v: VerticalAlignment.Center);
        var cRst = Ui.Btn("Reset", pad: new(8, 2, 8, 2)).Align(HorizontalAlignment.Right); cRst.FontSize = 11; cRst.IsEnabled = !string.IsNullOrWhiteSpace(opts.TitleColorHex);
        var (cBox, supC, cDb) = (Ui.Box(text: opts.TitleColorHex, ph: "Default (theme)"), false, new Debouncer(200));
        void ApplyC(string hex, bool upd) { cRst.IsEnabled = !string.IsNullOrWhiteSpace(hex); if (upd) { supC = true; cBox.Text = hex; supC = false; } Set(o => o.TitleColorHex = hex); }
        cRst.Click += (_, _) => { cDb.Cancel(); ApplyC("", true); };
        cBox.TextChanged += (_, _) => {
            if (supC) return; var raw = cBox.Text.Trim(); var bare = raw.StartsWith('#') ? raw[1..] : raw;
            var norm = raw.Length == 0 ? "" : (bare.Length == 6 && bare.All(Uri.IsHexDigit) ? "#" + bare.ToUpperInvariant() : null);
            if (norm is null) return; cRst.IsEnabled = norm.Length > 0;
            if (!liveApply) opts.TitleColorHex = norm; else cDb.Run(() => apply?.Invoke(o => o.TitleColorHex = norm));
        };
        tp.Children.Add(new Grid { Children = { cLbl, cRst } });
        tp.Children.Add(Ui.Swatches(new[] { "#FFFFFF", "#18181B" }.Concat(ColorHelperEx.MinimalPalette), 22, 4, h => { cDb.Cancel(); ApplyC(h, true); }));
        tp.Children.Add(onPickTitleColor is not null ? Ui.Grid("*,Auto", colGap: 6, items: [(cBox, 0, 0), (Ui.Btn("Picker...", onPickTitleColor), 0, 1)]) : Ui.Grid("*", items: [(cBox, 0, 0)]));

        switch (layout) {
            case TierListLayout.Classic or TierListLayout.Pyramid or TierListLayout.RankedList:
                panel.Children.Add(Ui.Toggle("Show tier labels", opts.ShowTierLabels, v => Set(o => o.ShowTierLabels = v))); break;
            case TierListLayout.Grid:
                panel.Children.Add(Ui.Combo("Grid columns", (int[])[2, 3, 4], Math.Clamp(opts.GridColumns, 2, 4), n => $"{n} columns", c => Set(o => o.GridColumns = c)));
                panel.Children.Add(Ui.Toggle("Show tier labels", opts.ShowGridTierLabels, v => Set(o => o.ShowGridTierLabels = v))); break;
            case TierListLayout.AlignmentChart:
                panel.Children.Add(Ui.Toggle("Show tier labels", opts.ShowGridTierLabels, v => Set(o => o.ShowGridTierLabels = v)));
                panel.Children.Add(Ui.Toggle("Show column & row headers", opts.ShowAlignmentHeaders, v => Set(o => o.ShowAlignmentHeaders = v)));
                LiveBox(panel, "Column headers (comma-separated)", string.Join(", ", opts.AlignmentColumns), v => Set(o => o.AlignmentColumns = Split(v, true)), 350);
                LiveBox(panel, "Row headers (comma-separated)", string.Join(", ", opts.AlignmentRows), v => Set(o => o.AlignmentRows = Split(v, true)), 350); break;
            case TierListLayout.Bracket:
                var supH = false; TextBox? rhBox = null;
                panel.Children.Add(Ui.Combo("Bracket size", (int[])[4, 8, 16], opts.BracketSize <= 4 ? 4 : opts.BracketSize <= 8 ? 8 : 16, n => $"{n} entrants", s => {
                    Set(o => o.BracketSize = s);
                    if (opts.BracketRoundHeaders.Count == 0 && rhBox is not null) { supH = true; rhBox.Text = string.Join(", ", LayoutOptions.GetDefaultBracketRoundHeaders(s)); supH = false; }
                }));
                var rhP = ToggleGroup("Show round headers", opts.ShowBracketRoundHeaders, v => Set(o => o.ShowBracketRoundHeaders = v));
                var rhText = string.Join(", ", opts.BracketRoundHeaders.Count > 0 ? opts.BracketRoundHeaders : LayoutOptions.GetDefaultBracketRoundHeaders(opts.BracketSize));
                rhBox = LiveBox(rhP, "Round headers (comma-separated)", rhText, v => Set(o => o.BracketRoundHeaders = Split(v, false)), 220, "e.g. Quarterfinals, Semifinals, Finals, Champion", () => supH);
                break;
            case TierListLayout.Spectrum:
                var spP = ToggleGroup("Show labels", opts.ShowSpectrumLabels, v => Set(o => o.ShowSpectrumLabels = v));
                LiveBox(spP, "Left label", opts.SpectrumLeftLabel, v => Set(o => o.SpectrumLeftLabel = v));
                LiveBox(spP, "Right label", opts.SpectrumRightLabel, v => Set(o => o.SpectrumRightLabel = v)); break;
            case TierListLayout.QuadrantChart:
                var qpP = ToggleGroup("Show labels", opts.ShowQuadrantLabels, v => Set(o => o.ShowQuadrantLabels = v));
                LiveBox(qpP, "Top axis label", opts.QuadrantTopLabel, v => Set(o => o.QuadrantTopLabel = v));
                LiveBox(qpP, "Bottom axis label", opts.QuadrantBottomLabel, v => Set(o => o.QuadrantBottomLabel = v));
                LiveBox(qpP, "Left axis label", opts.QuadrantLeftLabel, v => Set(o => o.QuadrantLeftLabel = v));
                LiveBox(qpP, "Right axis label", opts.QuadrantRightLabel, v => Set(o => o.QuadrantRightLabel = v));
                LiveBox(qpP, "Corner labels (TL, TR, BL, BR)", string.Join(", ", opts.QuadrantCornerLabels), v => Set(o => o.QuadrantCornerLabels = Split(v, false))); break;
        }
        return panel;
    }

    public static Task<bool> ConfirmDeleteAsync(XamlRoot root, string title, string msg) => !App.Services.Config.General.ConfirmDelete ? Task.FromResult(true) : Dialogs.ShowConfirmAsync(root, title, msg, "Delete", false);
    public static Task<bool> ConfirmDeleteListWithAssetsAsync(XamlRoot root, string title) => ConfirmDeleteAsync(root, "Delete list & stored items?",
        $"Permanently delete \"{title}\", all of its items, and their stored files from the data store? (Files still used by other lists or templates will be kept.)");
    public static Task<bool> ConfirmDeleteTemplateWithAssetsAsync(XamlRoot root, string name) => ConfirmDeleteAsync(root, "Delete template & stored items?",
        $"Permanently delete \"{name}\", its starter items, and their stored files from the data store? (Files still used by other lists or templates will be kept.)");
    public static ComboBox BuildLayoutCombo(string? hdr = null, int sel = 0) { var cb = new ComboBox { Header = hdr, HorizontalAlignment = HorizontalAlignment.Stretch }; foreach (var l in LayoutMetadata.All) cb.Items.Add(LayoutMetadata.GetDisplayName(l)); cb.SelectedIndex = Math.Clamp(sel, 0, LayoutMetadata.All.Count - 1); return cb; }
}
