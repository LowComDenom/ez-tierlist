using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.Views;

public static class Dialogs
{
    public static async Task<(string Title, string? Description, string? Category, TierTemplate? Template, TierListLayout BlankLayout)?> ShowNewListAsync(
        XamlRoot root, IReadOnlyList<TierTemplate> templates, TierTemplate? preselected = null)
    {
        var titleBox = new TextBox { Header = "Title", PlaceholderText = "e.g. Favorite Indie Games", Text = "Untitled Tier List" };
        var descBox = new TextBox { Header = "Description (optional)", PlaceholderText = "Leave blank to inherit template description", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 64 };
        var catBox = new TextBox { Header = "Category (optional)", PlaceholderText = "e.g. Anime, Video Games, Documents" };
        var tplCombo = new ComboBox { Header = "Start from", HorizontalAlignment = HorizontalAlignment.Stretch, DisplayMemberPath = "Name" };
        var layoutCombo = UiHelpers.BuildLayoutCombo("Layout");
        var hint = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };

        var options = new List<(TierTemplate? Tpl, string Name, string Hint)>
        { (null, "Blank (default tiers from config.toml)", "Creates an empty tier list using the selected layout.") };
        foreach (var t in templates)
        {
            var meta = t.StarterItems.Count > 0 ? $"{LayoutMetadata.GetDisplayName(t.Layout)} · {t.StarterItems.Count} starter item(s)." : $"{LayoutMetadata.GetDisplayName(t.Layout)} layout.";
            options.Add((t, $"{t.Name} ({LayoutMetadata.GetShortBadge(t.Layout)})", string.IsNullOrWhiteSpace(t.Description) ? meta : $"{t.Description} ({meta})"));
        }
        tplCombo.ItemsSource = options.Select(o => new PickerOpt(o.Tpl, o.Name, o.Hint)).ToList();
        void SyncPicker()
        {
            var opt = tplCombo.SelectedItem as PickerOpt;
            hint.Text = opt?.Hint ?? "";
            layoutCombo.Visibility = opt?.Template is null ? Visibility.Visible : Visibility.Collapsed;
        }
        tplCombo.SelectionChanged += (_, _) => SyncPicker();
        tplCombo.SelectedIndex = preselected is null ? 0 : Math.Max(0, options.FindIndex(o => o.Tpl?.Id == preselected.Id));
        SyncPicker();
        titleBox.SelectAll();

        var panel = new StackPanel { Spacing = 12, MinWidth = 360 };
        foreach (UIElement el in new UIElement[] { titleBox, descBox, catBox, tplCombo, layoutCombo, hint }) panel.Children.Add(el);
        var dlg = new ContentDialog { Title = "New Tier List", Content = panel, PrimaryButtonText = "Create", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, XamlRoot = root };
        App.Services.ApplyTheme(dlg);
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return null;
        return (string.IsNullOrWhiteSpace(titleBox.Text) ? "Untitled Tier List" : titleBox.Text.Trim(),
            string.IsNullOrWhiteSpace(descBox.Text) ? null : descBox.Text.Trim(),
            string.IsNullOrWhiteSpace(catBox.Text) ? null : catBox.Text.Trim(),
            (tplCombo.SelectedItem as PickerOpt)?.Template,
            LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)]);
    }

    public static async Task<(string Name, string Description, string Category, bool IncludeItems)?> ShowSaveAsTemplateAsync(
        XamlRoot root, string defaultName, string defaultDesc, string defaultCategory, int itemCount)
    {
        var nameBox = new TextBox { Header = "Template Name", Text = defaultName };
        var descBox = new TextBox { Header = "Description (optional)", Text = defaultDesc, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 64 };
        var catBox = new TextBox { Header = "Category (optional)", PlaceholderText = "e.g. Anime, Video Games, Documents", Text = defaultCategory };
        var chk = new CheckBox { Content = "Include current items as unranked starter pool", IsEnabled = itemCount > 0 };
        var hint = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Text = itemCount > 0 ? $"Copies all {itemCount} item(s) and assets into the starter pool." : "Saves tier structure and layout only." };
        nameBox.SelectAll();

        var panel = new StackPanel { Spacing = 12, MinWidth = 360 };
        foreach (UIElement el in new UIElement[] { nameBox, descBox, catBox, chk, hint }) panel.Children.Add(el);
        var dlg = new ContentDialog { Title = "Save as Template", Content = panel, PrimaryButtonText = "Save Template", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, XamlRoot = root };
        App.Services.ApplyTheme(dlg);
        return await dlg.ShowAsync() == ContentDialogResult.Primary ? (nameBox.Text.Trim(), descBox.Text.Trim(), catBox.Text.Trim(), chk.IsChecked == true) : null;
    }

    public static async Task<(string Label, string? Notes)?> ShowAddTextItemAsync(XamlRoot root)
    {
        var lbl = new TextBox { Header = "Label (optional)", PlaceholderText = "Shown as the item's label" };
        var notes = new TextBox { Header = "Notes (optional)", PlaceholderText = "Drawn in place of a thumbnail", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 72 };
        var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
        panel.Children.Add(lbl); panel.Children.Add(notes);
        var dlg = new ContentDialog { Title = "Add Text Item", Content = panel, PrimaryButtonText = "Add", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, XamlRoot = root };
        App.Services.ApplyTheme(dlg);
        return await dlg.ShowAsync() == ContentDialogResult.Primary ? (lbl.Text.Trim(), notes.Text) : null;
    }

    public static async Task<(string Label, string? Notes, string? AssetId, string? CoverAssetId)?> ShowEditItemAsync(XamlRoot root, AppServices svc, TierItem item)
    {
        string? assetId = item.AssetId, coverId = item.CoverAssetId;
        var lbl = new TextBox { Header = "Label", Text = item.Label };
        var notes = new TextBox { Header = "Notes (optional)", Text = item.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 68 };
        lbl.SelectAll();

        var panel = new StackPanel { Spacing = 12, MinWidth = 400 };
        panel.Children.Add(lbl); panel.Children.Add(notes);
        panel.Children.Add(FileRow("Attached asset (image or file)", () => svc.AssetStore.TryGetRecord(assetId)?.OriginalFileName ?? "None attached",
            async () => { if (await svc.FilePicker.PickSingleFileAsync() is { } f) { var r = await svc.AssetStore.ImportFileAsync(f.Path); assetId = r.Id; } },
            () => assetId = null));
        panel.Children.Add(FileRow("Custom thumbnail image (optional)", () => svc.AssetStore.TryGetRecord(coverId)?.OriginalFileName ?? "Use asset default",
            async () => { if (await svc.FilePicker.PickImageAsync() is { } f) coverId = (await svc.AssetStore.ImportFileAsync(f.Path)).Id; },
            () => coverId = null));

        var dlg = new ContentDialog { Title = "Edit Item", Content = panel, PrimaryButtonText = "Save", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, XamlRoot = root };
        App.Services.ApplyTheme(dlg);
        return await dlg.ShowAsync() == ContentDialogResult.Primary ? (lbl.Text.Trim(), string.IsNullOrWhiteSpace(notes.Text) ? null : notes.Text.Trim(), assetId, coverId) : null;

        static FrameworkElement FileRow(string header, Func<string> getText, Func<Task> onPick, Action onClear)
        {
            var txt = new TextBlock { Text = getText(), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0.85 };
            var pick = new Button { Content = "Choose..." }; pick.Click += async (_, _) => { await onPick(); txt.Text = getText(); };
            var clr = new Button { Content = "Clear" }; clr.Click += (_, _) => { onClear(); txt.Text = getText(); };
            var g = new Grid { ColumnSpacing = 8 };
            g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            g.Children.Add(txt); Grid.SetColumn(pick, 1); g.Children.Add(pick); Grid.SetColumn(clr, 2); g.Children.Add(clr);
            return new StackPanel { Spacing = 6, Children = { new TextBlock { Text = header, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, new Border { Style = UiHelpers.Styled("EzTileBorderStyle"), Padding = new(10, 6, 10, 6), Child = g } } };
        }
    }

    public static async Task<TierTemplate?> ShowTemplateEditorAsync(XamlRoot root, AppServices svc, TierTemplate? existing = null)
    {
        var copy = existing is not null ? existing.DeepClone() : new TierTemplate { Name = "New Template", Tiers = svc.Config.DefaultTiers.Select(d => d.Clone()).ToList() };
        copy.LayoutOptions ??= new();

        var iconPreview = new Image { Stretch = Stretch.UniformToFill };
        var iconPh = new FontIcon { Glyph = "\uE8F1", FontSize = 18, Opacity = 0.6 };
        var iconTxt = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0.8 };
        async Task RefreshIcon()
        {
            var img = string.IsNullOrWhiteSpace(copy.IconAssetId) ? null : await svc.AssetVisuals.GetThumbnailAsync(copy.IconAssetId);
            iconPreview.Source = img; iconPh.Visibility = img is null ? Visibility.Visible : Visibility.Collapsed;
            iconTxt.Text = string.IsNullOrWhiteSpace(copy.IconAssetId) ? "No custom icon" : svc.AssetStore.TryGetRecord(copy.IconAssetId)?.OriginalFileName ?? "Custom icon";
        }
        var chooseIcon = new Button { Content = "Choose..." }; chooseIcon.Click += async (_, _) => { if (await svc.FilePicker.PickImageAsync() is { } f) { copy.IconAssetId = (await svc.AssetStore.ImportFileAsync(f.Path)).Id; await RefreshIcon(); } };
        var clearIcon = new Button { Content = "Clear" }; clearIcon.Click += async (_, _) => { copy.IconAssetId = null; await RefreshIcon(); };
        var iconGrid = new Grid { ColumnSpacing = 10 };
        iconGrid.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); iconGrid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); iconGrid.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); iconGrid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        iconGrid.Children.Add(new Border { Width = 48, Height = 48, Style = UiHelpers.Styled("EzCardBorderStyle"), Child = new Grid { Children = { iconPh, iconPreview } } });
        Grid.SetColumn(iconTxt, 1); iconGrid.Children.Add(iconTxt); Grid.SetColumn(chooseIcon, 2); iconGrid.Children.Add(chooseIcon); Grid.SetColumn(clearIcon, 3); iconGrid.Children.Add(clearIcon);

        var nameBox = new TextBox { Header = "Template Name", Text = copy.Name };
        var descBox = new TextBox { Header = "Description (optional)", Text = copy.Description };
        var catBox = new TextBox { Header = "Category (optional)", PlaceholderText = "e.g. Anime, Video Games, Documents", Text = copy.Category };
        var layoutCombo = UiHelpers.BuildLayoutCombo("Layout", (int)copy.Layout);
        var optsHost = new StackPanel { Spacing = 8 };
        var tiersPanel = new StackPanel { Spacing = 6 };
        var tiersSection = new StackPanel { Spacing = 8 };
        var itemsPanel = new StackPanel { Spacing = 6 };
        var emptyHint = new TextBlock { Text = "No starter items.", FontSize = 12, Opacity = 0.65 };

        void RebuildTiers()
        {
            tiersPanel.Children.Clear();
            for (var i = 0; i < copy.Tiers.Count; i++)
            {
                var idx = i; var td = copy.Tiers[i];
                var row = new Grid { ColumnSpacing = 6 };
                row.ColumnDefinitions.Add(new() { Width = new(34) }); row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                var cb = new Button { Width = 32, Height = 32, Padding = new(0), CornerRadius = new(6), Background = ColorHelperEx.ToBrush(td.Color) };
                var cp = new ColorPicker { Color = ColorHelperEx.ParseHex(td.Color), IsAlphaEnabled = false, IsMoreButtonVisible = false, IsColorChannelTextInputVisible = false, IsHexInputVisible = true };
                cp.ColorChanged += (_, a) => { td.Color = ColorHelperEx.ToHex(a.NewColor); cb.Background = ColorHelperEx.ToBrush(td.Color); };
                var cf = new Flyout { Content = cp }; svc.ApplyTheme(cf); cb.Flyout = cf;
                var nb = new TextBox { Text = td.Name, PlaceholderText = "Tier" }; nb.TextChanged += (_, _) => td.Name = nb.Text;
                var up = SmallBtn("\uE70E", idx > 0, () => { (copy.Tiers[idx - 1], copy.Tiers[idx]) = (copy.Tiers[idx], copy.Tiers[idx - 1]); RebuildTiers(); });
                var dn = SmallBtn("\uE70D", idx < copy.Tiers.Count - 1, () => { (copy.Tiers[idx + 1], copy.Tiers[idx]) = (copy.Tiers[idx], copy.Tiers[idx + 1]); RebuildTiers(); });
                var del = SmallBtn("\uE74D", copy.Tiers.Count > 1, () => { copy.Tiers.RemoveAt(idx); RebuildTiers(); });
                row.Children.Add(cb); Grid.SetColumn(nb, 1); row.Children.Add(nb); Grid.SetColumn(up, 2); row.Children.Add(up); Grid.SetColumn(dn, 3); row.Children.Add(dn); Grid.SetColumn(del, 4); row.Children.Add(del);
                tiersPanel.Children.Add(row);
            }
        }

        void RebuildItems()
        {
            itemsPanel.Children.Clear();
            emptyHint.Visibility = copy.StarterItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            for (var i = 0; i < copy.StarterItems.Count; i++)
            {
                var idx = i; var it = copy.StarterItems[i]; var rec = svc.AssetStore.TryGetRecord(it.AssetId);
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                var lb = new TextBox { Text = it.Label, PlaceholderText = "Optional label" }; lb.TextChanged += (_, _) => it.Label = lb.Text;
                var bt = rec is null ? "TEXT" : rec.Kind == AssetKind.Image ? "IMG" : rec.Extension.TrimStart('.').ToUpperInvariant();
                var bd = new Border { Style = UiHelpers.Styled("EzSmallBadgeBorderStyle"), Padding = new(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = string.IsNullOrWhiteSpace(bt) ? "FILE" : bt, FontSize = 11, Opacity = 0.8 } };
                var rm = SmallBtn("\uE74D", true, () => { copy.StarterItems.RemoveAt(idx); RebuildItems(); });
                row.Children.Add(lb); Grid.SetColumn(bd, 1); row.Children.Add(bd); Grid.SetColumn(rm, 2); row.Children.Add(rm);
                itemsPanel.Children.Add(row);
            }
        }

        void RebuildOpts()
        {
            optsHost.Children.Clear();
            var ed = UiHelpers.BuildLayoutOptionsEditor(copy.Layout, copy.LayoutOptions, liveApply: false);
            foreach (var c in ed.Children.ToList()) { ed.Children.Remove(c); optsHost.Children.Add(c); }
            tiersSection.Visibility = LayoutMetadata.UsesTierRows(copy.Layout) ? Visibility.Visible : Visibility.Collapsed;
        }

        layoutCombo.SelectionChanged += (_, _) =>
        {
            copy.Layout = LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)];
            if (LayoutMetadata.UsesTierRows(copy.Layout) && copy.Tiers.Count == 0)
            { copy.Tiers = TierListDocument.CreateDefaultTiersForLayout(copy.Layout).Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList(); RebuildTiers(); }
            RebuildOpts();
        };

        var addTier = new Button { Content = "+ Add Tier", HorizontalAlignment = HorizontalAlignment.Right };
        addTier.Click += (_, _) => { copy.Tiers.Add(new() { Name = $"Tier {copy.Tiers.Count + 1}", Color = ColorHelperEx.MinimalPalette[copy.Tiers.Count % ColorHelperEx.MinimalPalette.Length] }); RebuildTiers(); };
        tiersSection.Children.Add(new Grid { Children = { new TextBlock { Text = "Tiers", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, addTier } });
        tiersSection.Children.Add(tiersPanel);

        var addTxt = new Button { Content = "+ Text Item" }; addTxt.Click += (_, _) => { copy.StarterItems.Add(new() { Label = "", AccentColor = ColorHelperEx.MinimalPalette[copy.StarterItems.Count % ColorHelperEx.MinimalPalette.Length] }); RebuildItems(); };
        var addFiles = new Button { Content = "+ Add Files" }; addFiles.Click += async (_, _) =>
        {
            foreach (var f in await svc.FilePicker.PickFilesAsync())
            {
                var r = await svc.AssetStore.ImportFileAsync(f.Path);
                copy.StarterItems.Add(new() { Label = "", AssetId = r.Id, AccentColor = ColorHelperEx.MinimalPalette[copy.StarterItems.Count % ColorHelperEx.MinimalPalette.Length] });
            }
            RebuildItems();
        };

        var body = new StackPanel { Spacing = 12, MinWidth = 460, Padding = new(0, 0, 8, 0) };
        foreach (UIElement el in new UIElement[]
        {
            new StackPanel { Spacing = 6, Children = { new TextBlock { Text = "Icon (optional)", FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, iconGrid } },
            nameBox, descBox, catBox, layoutCombo, optsHost, tiersSection,
            new Grid { Children = { new TextBlock { Text = "Starter Item Pool (optional)", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Children = { addTxt, addFiles } } } },
            emptyHint, itemsPanel
        }) body.Children.Add(el);

        _ = RefreshIcon(); RebuildOpts(); RebuildTiers(); RebuildItems();
        var dlg = new ContentDialog { Title = existing is null ? "New Template" : "Edit Template", Content = new ScrollViewer { MaxHeight = 560, Content = body }, PrimaryButtonText = "Save Template", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, XamlRoot = root };
        svc.ApplyTheme(dlg);
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return null;

        copy.Name = string.IsNullOrWhiteSpace(nameBox.Text) ? "Untitled Template" : nameBox.Text.Trim();
        copy.Description = descBox.Text.Trim(); copy.Category = catBox.Text.Trim(); copy.LayoutOptions.Normalize(); copy.UpdatedAtUtc = DateTimeOffset.UtcNow;
        if (copy.Layout == TierListLayout.AlignmentChart)
        {
            var tmp = new TierListDocument { Layout = TierListLayout.AlignmentChart, LayoutOptions = copy.LayoutOptions.Clone() };
            tmp.EnsureAlignmentDimensions();
            if (copy.Tiers.Count != tmp.Tiers.Count) copy.Tiers = tmp.Tiers.Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList();
        }
        else if (LayoutMetadata.UsesTierRows(copy.Layout) && copy.Tiers.Count == 0) copy.Tiers.Add(new() { Name = "S", Color = "#E06C75" });
        return copy;

        static Button SmallBtn(string glyph, bool enabled, Action onClick)
        {
            var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 12 }, IsEnabled = enabled, Padding = new(8, 6, 8, 6) };
            b.Click += (_, _) => onClick();
            return b;
        }
    }

    public static async Task<string?> ShowTierColorPickerAsync(XamlRoot root, string title, string? initialHex = null)
    {
        var picker = new ColorPicker
        {
            Color = ColorHelperEx.ParseHex(initialHex ?? ColorHelperEx.MinimalPalette[0]),
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true
        };

        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var hex in ColorHelperEx.MinimalPalette)
        {
            var localHex = hex;
            var btn = new Button
            {
                Width = 24, Height = 24, Padding = new(0), CornerRadius = new(5),
                Background = ColorHelperEx.ToBrush(localHex)
            };
            ToolTipService.SetToolTip(btn, localHex);
            btn.Click += (_, _) => picker.Color = ColorHelperEx.ParseHex(localHex);
            swatches.Children.Add(btn);
        }

        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(swatches);
        panel.Children.Add(picker);

        var dlg = new ContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = "Apply",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root
        };
        App.Services.ApplyTheme(dlg);
        return await dlg.ShowAsync() == ContentDialogResult.Primary ? ColorHelperEx.ToHex(picker.Color) : null;
    }

    private sealed record PickerOpt(TierTemplate? Template, string Name, string Hint);
}
