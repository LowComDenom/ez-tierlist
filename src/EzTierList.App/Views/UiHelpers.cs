using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace EzTierList.App.Views;

public static class UiHelpers
{
    public const string DragItemIdKey = "EzTierItemId";
    public static Style? Styled(string key) => Application.Current.Resources[key] as Style;

    public static bool TryGetDroppedItemId(DataPackageView dv, out Guid id)
    {
        id = Guid.Empty;
        return dv.Properties.TryGetValue(DragItemIdKey, out var raw) && raw is string s && Guid.TryParse(s, out id);
    }

    public static void HandleDragOver(DragEventArgs e, string moveCaption = "Move here")
    {
        if (e.DataView.Properties.ContainsKey(DragItemIdKey)) { e.AcceptedOperation = DataPackageOperation.Move; e.DragUIOverride.Caption = moveCaption; e.Handled = true; }
        else if (e.DataView.Contains(StandardDataFormats.StorageItems)) { e.AcceptedOperation = DataPackageOperation.Copy; e.DragUIOverride.Caption = "Attach file(s)"; e.Handled = true; }
    }

    public static void AttachDrop(UIElement target, string moveCaption, Func<Guid, Task> onItem, Func<List<string>, Task> onFiles)
    {
        target.AllowDrop = true;
        target.DragOver += (_, e) => HandleDragOver(e, moveCaption);
        target.Drop += async (_, e) =>
        {
            e.Handled = true;
            if (TryGetDroppedItemId(e.DataView, out var id)) { await onItem(id); return; }
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var def = e.GetDeferral();
            try
            {
                var paths = (await e.DataView.GetStorageItemsAsync()).OfType<StorageFile>().Select(f => f.Path).ToList();
                if (paths.Count > 0) await onFiles(paths);
            }
            finally { def.Complete(); }
        };
    }

    public static void StartDrag(UIElement el, TierItemViewModel item)
    {
        el.CanDrag = true;
        el.DragStarting += (_, a) => { a.Data.RequestedOperation = DataPackageOperation.Move; a.Data.Properties[DragItemIdKey] = item.Id.ToString("D"); };
    }

    public static MenuFlyoutItem MenuItem(string text, string glyph, Action onClick, bool enabled = true)
    {
        var mi = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
        mi.Click += (_, _) => onClick();
        return mi;
    }

    public static Border BuildTile(TierItemViewModel item, double size, bool showLabel, TierListEditorViewModel vm,
        Action<TierItemViewModel> onEdit, bool nativeDrag = true, string? extraText = null, Action<TierItemViewModel>? extraAction = null)
    {
        var border = new Border { Width = size, Style = Styled("EzTileBorderStyle") };
        ToolTipService.SetToolTip(border, item.TooltipText);
        var grid = new Grid();
        grid.RowDefinitions.Add(new() { Height = new(size) });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });

        var visual = new Grid { Width = size, Height = size };
        if (item.Thumbnail is null)
        {
            visual.Children.Add(new Border { CornerRadius = new(5), Background = ColorHelperEx.ToBrush(item.AccentColorHex), Opacity = 0.24 });
            visual.Children.Add(item.HasAttachedFile
                ? new FontIcon { Glyph = "\uE8A5", FontSize = Math.Max(16, size * 0.28), Opacity = 0.85, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                : new TextBlock { Text = item.DisplayLabel, FontSize = size < 72 ? 10 : 12, FontWeight = FontWeights.Medium, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(4, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        }
        else visual.Children.Add(new Image { Source = item.Thumbnail, Stretch = Stretch.UniformToFill });

        if (!string.IsNullOrWhiteSpace(item.ExtensionBadge))
            visual.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(3), Padding = new(4, 1, 4, 1), CornerRadius = new(4), Background = ColorHelperEx.ToBrush("#CC18181B"), Child = new TextBlock { Text = item.ExtensionBadge, FontSize = 9, FontWeight = FontWeights.SemiBold, Foreground = ColorHelperEx.ToBrush("#FFFFFF") } });

        grid.Children.Add(visual);
        if (showLabel)
        {
            var lbl = new TextBlock { Text = item.DisplayLabel, FontSize = 11, Padding = new(4, 2, 4, 3), TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetRow(lbl, 1); grid.Children.Add(lbl);
        }
        border.Child = grid;
        if (nativeDrag) StartDrag(border, item);
        border.DoubleTapped += (_, e) => { e.Handled = true; if (item.HasAttachedFile) vm.OpenItemFile(item); else onEdit(item); };

        var menu = new MenuFlyout(); App.Services.ApplyTheme(menu);
        if (extraText is not null && extraAction is not null) { menu.Items.Add(MenuItem(extraText, "\uE72A", () => extraAction(item))); menu.Items.Add(new MenuFlyoutSeparator()); }
        menu.Items.Add(MenuItem("Edit item...", "\uE70F", () => onEdit(item)));
        menu.Items.Add(MenuItem("Open file", "\uE8E5", () => vm.OpenItemFile(item), item.HasAttachedFile));
        menu.Items.Add(MenuItem("Show in Explorer", "\uE838", () => vm.RevealItemFile(item), item.HasAttachedFile));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem("Move to unranked", "\uE74B", () => _ = vm.UnplaceItemAsync(item.Id)));
        menu.Items.Add(MenuItem("Remove", "\uE74D", () => _ = vm.RemoveItemAsync(item.Id)));
        border.ContextFlyout = menu;
        return border;
    }

    public static GridView BuildWrappingGrid(IEnumerable<UIElement> tiles)
    {
        var gv = new GridView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false, ItemsSource = tiles.ToList() };
        ScrollViewer.SetVerticalScrollMode(gv, ScrollMode.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(gv, ScrollBarVisibility.Disabled);
        var st = new Style(typeof(GridViewItem));
        st.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 6)));
        st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        st.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0.0));
        st.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0.0));
        gv.ItemContainerStyle = st;
        return gv;
    }

    public static void ShowTierEditFlyout(FrameworkElement anchor, TierListEditorViewModel vm, TierRowViewModel tier, bool allowReorder = true)
    {
        var nameBox = new TextBox { Header = "Label", Text = tier.Name };
        var picker = new ColorPicker { Color = ColorHelperEx.ParseHex(tier.ColorHex), IsAlphaEnabled = false, IsMoreButtonVisible = false, IsColorChannelTextInputVisible = false, IsHexInputVisible = true };
        var panel = new StackPanel { Spacing = 10, Width = 280 };
        var flyout = new Flyout { Content = panel };
        App.Services.ApplyTheme(flyout);

        var apply = new Button { Content = "Apply", Style = Styled("AccentButtonStyle"), HorizontalAlignment = HorizontalAlignment.Stretch };
        apply.Click += (_, _) => { vm.UpdateTier(tier.Id, nameBox.Text, ColorHelperEx.ToHex(picker.Color)); flyout.Hide(); };
        panel.Children.Add(nameBox); panel.Children.Add(picker); panel.Children.Add(apply);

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

    public static StackPanel BuildLayoutOptionsEditor(TierListLayout layout, LayoutOptions opts, bool liveApply, Action<Action<LayoutOptions>>? apply = null, Action? close = null)
    {
        var panel = new StackPanel { Spacing = 8 };
        switch (layout)
        {
            case TierListLayout.Grid:
                var gc = new ComboBox { Header = "Grid columns", HorizontalAlignment = HorizontalAlignment.Stretch };
                foreach (var n in new[] { 2, 3, 4 }) gc.Items.Add(new ComboBoxItem { Content = $"{n} columns", Tag = n });
                gc.SelectedIndex = Math.Clamp(opts.GridColumns - 2, 0, 2);
                gc.SelectionChanged += (_, _) => { if (gc.SelectedItem is ComboBoxItem { Tag: int c }) { if (liveApply) apply?.Invoke(o => o.GridColumns = c); else opts.GridColumns = c; } };
                panel.Children.Add(gc);
                break;
            case TierListLayout.AlignmentChart:
                AddTextOpt(panel, "Column headers (comma-separated)", string.Join(", ", opts.AlignmentColumns), v => Split(v, true), liveApply, out var cBox);
                AddTextOpt(panel, "Row headers (comma-separated)", string.Join(", ", opts.AlignmentRows), v => Split(v, false), liveApply, out var rBox);
                if (liveApply) AddApplyBtn(panel, () => { apply?.Invoke(o => { o.AlignmentColumns = SplitList(cBox.Text, true); o.AlignmentRows = SplitList(rBox.Text, false); }); close?.Invoke(); });
                break;
            case TierListLayout.Bracket:
                var bc = new ComboBox { Header = "Bracket size", HorizontalAlignment = HorizontalAlignment.Stretch };
                foreach (var n in new[] { 4, 8, 16 }) bc.Items.Add(new ComboBoxItem { Content = $"{n} entrants", Tag = n });
                bc.SelectedIndex = opts.BracketSize <= 4 ? 0 : opts.BracketSize <= 8 ? 1 : 2;
                bc.SelectionChanged += (_, _) => { if (bc.SelectedItem is ComboBoxItem { Tag: int s }) { if (liveApply) apply?.Invoke(o => o.BracketSize = s); else opts.BracketSize = s; } };
                panel.Children.Add(bc);
                break;
            case TierListLayout.Spectrum:
                AddTextOpt(panel, "Left label", opts.SpectrumLeftLabel, v => opts.SpectrumLeftLabel = v, liveApply, out var sl);
                AddTextOpt(panel, "Right label", opts.SpectrumRightLabel, v => opts.SpectrumRightLabel = v, liveApply, out var sr);
                if (liveApply) AddApplyBtn(panel, () => { apply?.Invoke(o => { o.SpectrumLeftLabel = sl.Text; o.SpectrumRightLabel = sr.Text; }); close?.Invoke(); });
                break;
            case TierListLayout.QuadrantChart:
                AddTextOpt(panel, "Top axis label", opts.QuadrantTopLabel, v => opts.QuadrantTopLabel = v, liveApply, out var qt);
                AddTextOpt(panel, "Bottom axis label", opts.QuadrantBottomLabel, v => opts.QuadrantBottomLabel = v, liveApply, out var qb);
                AddTextOpt(panel, "Left axis label", opts.QuadrantLeftLabel, v => opts.QuadrantLeftLabel = v, liveApply, out var ql);
                AddTextOpt(panel, "Right axis label", opts.QuadrantRightLabel, v => opts.QuadrantRightLabel = v, liveApply, out var qr);
                AddTextOpt(panel, "Corner labels (TL, TR, BL, BR)", string.Join(", ", opts.QuadrantCornerLabels), v => opts.QuadrantCornerLabels = v.Split(',', StringSplitOptions.TrimEntries).ToList(), liveApply, out var qc);
                if (liveApply) AddApplyBtn(panel, () => { apply?.Invoke(o => { o.QuadrantTopLabel = qt.Text; o.QuadrantBottomLabel = qb.Text; o.QuadrantLeftLabel = ql.Text; o.QuadrantRightLabel = qr.Text; o.QuadrantCornerLabels = qc.Text.Split(',', StringSplitOptions.TrimEntries).ToList(); }); close?.Invoke(); });
                break;
        }
        return panel;

        void Split(string txt, bool isCols) { var l = SplitList(txt, true); if (isCols) opts.AlignmentColumns = l; else opts.AlignmentRows = l; }
        static List<string> SplitList(string txt, bool dropEmpty) => txt.Split(',', (dropEmpty ? StringSplitOptions.RemoveEmptyEntries : StringSplitOptions.None) | StringSplitOptions.TrimEntries).ToList();
        static void AddTextOpt(StackPanel p, string hdr, string val, Action<string> onEdit, bool live, out TextBox tb)
        {
            tb = new TextBox { Header = hdr, Text = val };
            if (!live) { var local = tb; tb.TextChanged += (_, _) => onEdit(local.Text); }
            p.Children.Add(tb);
        }
        static void AddApplyBtn(StackPanel p, Action onClick)
        {
            var b = new Button { Content = "Apply", Style = Styled("AccentButtonStyle"), HorizontalAlignment = HorizontalAlignment.Stretch };
            b.Click += (_, _) => onClick();
            p.Children.Add(b);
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
