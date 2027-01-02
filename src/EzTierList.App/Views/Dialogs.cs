namespace EzTierList.App.Views;

public static class Dialogs {
    private static bool _dialogOpen;

    public static async Task<T?> RunExclusiveAsync<T>(Func<Task<T?>> show) {
        if (_dialogOpen) return default;
        _dialogOpen = true;
        try { return await show(); }
        finally { _dialogOpen = false; }
    }

    public static async Task<bool> ShowDialogAsync(XamlRoot root, string title, object content, string primaryText, bool defaultPrimary = true) =>
        await RunExclusiveAsync(async () => {
            var dlg = new ContentDialog { Title = title, Content = content, PrimaryButtonText = primaryText, CloseButtonText = "Cancel", DefaultButton = defaultPrimary ? ContentDialogButton.Primary : ContentDialogButton.Close, XamlRoot = root };
            App.Services.ApplyTheme(dlg);
            return await dlg.ShowAsync() == ContentDialogResult.Primary;
        });
    public static Task<bool> ShowConfirmAsync(XamlRoot root, string title, string message, string primaryText, bool defaultPrimary = true) => ShowDialogAsync(root, title, message, primaryText, defaultPrimary);

    public static async Task<(string Title, string? Description, string? Category, TierTemplate? Template, TierListLayout BlankLayout)?> ShowNewListAsync(
        XamlRoot root, IReadOnlyList<TierTemplate> templates, TierTemplate? preselected = null) {
        var titleBox = Ui.Box("Title", "Untitled Tier List", "e.g. Favorite Indie Games");
        var descBox = Ui.Box("Description (optional)", ph: "Leave blank to inherit template description", height: 64);
        var catBox = Ui.Box("Category (optional)", ph: "e.g. Anime, Video Games, Documents");
        var (layoutCombo, hint) = (UiHelpers.BuildLayoutCombo("Layout", (int)App.Services.Config.GetDefaultLayoutEnum()), Ui.Text("", 12, opacity: 0.7, wrap: true));

        List<PickerOpt> opts = [new(null, "Blank (default tiers from config.toml)", "Creates an empty tier list using the selected layout.")];
        foreach (var t in templates) {
            var m = t.StarterItems.Count > 0 ? $"{LayoutMetadata.GetDisplayName(t.Layout)} · {t.StarterItems.Count} starter item(s)." : $"{LayoutMetadata.GetDisplayName(t.Layout)} layout.";
            opts.Add(new(t, $"{t.Name} ({LayoutMetadata.GetShortBadge(t.Layout)})", string.IsNullOrWhiteSpace(t.Description) ? m : $"{t.Description} ({m})"));
        }
        var tplCombo = new ComboBox { Header = "Start from", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = opts };
        void Sync() { var o = tplCombo.SelectedItem as PickerOpt; hint.Text = o?.Hint ?? ""; layoutCombo.Visibility = Ui.Vis(o?.Template is null); }
        tplCombo.SelectionChanged += (_, _) => Sync();
        tplCombo.SelectedIndex = preselected is null ? 0 : Math.Max(0, opts.FindIndex(o => o.Template?.Id == preselected.Id));
        Sync(); titleBox.SelectAll();

        var panel = Ui.Stack(12, titleBox, descBox, catBox, tplCombo, layoutCombo, hint); panel.MinWidth = 360;
        if (!await ShowDialogAsync(root, "New Tier List", panel, "Create")) return null;
        return (string.IsNullOrWhiteSpace(titleBox.Text) ? "Untitled Tier List" : titleBox.Text.Trim(),
            string.IsNullOrWhiteSpace(descBox.Text) ? null : descBox.Text.Trim(),
            string.IsNullOrWhiteSpace(catBox.Text) ? null : catBox.Text.Trim(),
            (tplCombo.SelectedItem as PickerOpt)?.Template,
            LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)]);
    }

    public static async Task<(string Name, string Description, string Category, bool IncludeItems)?> ShowSaveAsTemplateAsync(
        XamlRoot root, string defName, string defDesc, string defCat, int itemCount) {
        var (nameBox, descBox, catBox) = (Ui.Box("Template Name", defName), Ui.Box("Description (optional)", defDesc, height: 64), Ui.Box("Category (optional)", defCat, "e.g. Anime, Video Games, Documents"));
        nameBox.SelectAll();
        var chk = new CheckBox { Content = "Include current items as unranked starter pool", IsEnabled = itemCount > 0 };
        var note = itemCount > 0 ? $"Copies all {itemCount} item(s) and assets into the starter pool." : "Saves tier structure and layout only.";
        var panel = Ui.Stack(12, nameBox, descBox, catBox, chk, Ui.Text(note, 12, opacity: 0.7, wrap: true)); panel.MinWidth = 360;
        return await ShowDialogAsync(root, "Save as Template", panel, "Save Template") ? (nameBox.Text.Trim(), descBox.Text.Trim(), catBox.Text.Trim(), chk.IsChecked == true) : null;
    }

    public static async Task<(string Label, string? Notes)?> ShowAddTextItemAsync(XamlRoot root) {
        var (lbl, notes) = (Ui.Box("Label (optional)", ph: "Shown as the item's label"), Ui.Box("Notes (optional)", ph: "Drawn in place of a thumbnail", height: 72));
        var panel = Ui.Stack(10, lbl, notes); panel.MinWidth = 320;
        return await ShowDialogAsync(root, "Add Text Item", panel, "Add") ? (lbl.Text.Trim(), notes.Text) : null;
    }

    public static async Task<(string Label, string? Notes, string? AssetId, string? CoverAssetId)?> ShowEditItemAsync(XamlRoot root, AppServices svc, TierItem item) {
        string? assetId = item.AssetId, coverId = item.CoverAssetId;
        var lbl = Ui.Box("Label", item.Label); lbl.SelectAll();
        var notes = Ui.Box("Notes (optional)", item.Notes, height: 68);
        var panel = Ui.Stack(12, lbl, notes,
            FileRow("Attached asset (image or file)", () => svc.AssetStore.TryGetRecord(assetId)?.OriginalFileName ?? "None attached",
                async () => { if (await svc.FilePicker.PickSingleFileAsync() is { } f) assetId = (await svc.AssetStore.ImportFileAsync(f.Path)).Id; }, () => assetId = null),
            FileRow("Custom thumbnail image (optional)", () => svc.AssetStore.TryGetRecord(coverId)?.OriginalFileName ?? "Use asset default",
                async () => { if (await svc.FilePicker.PickImageAsync() is { } f) coverId = (await svc.AssetStore.ImportFileAsync(f.Path)).Id; }, () => coverId = null));
        panel.MinWidth = 400;
        return await ShowDialogAsync(root, "Edit Item", panel, "Save")
            ? (lbl.Text.Trim(), string.IsNullOrWhiteSpace(notes.Text) ? null : notes.Text.Trim(), assetId, coverId) : null;

        static FrameworkElement FileRow(string hdr, Func<string> get, Func<Task> onPick, Action onClr) {
            var txt = Ui.Text(get(), opacity: 0.85, trim: true).Align(v: VerticalAlignment.Center);
            return Ui.Stack(6, Ui.Text(hdr, 12, bold: true), Ui.Border(
                Ui.Grid("*,Auto,Auto", colGap: 8, items: [(txt, 0, 0), (Ui.Btn("Choose...", async () => { await onPick(); txt.Text = get(); }), 0, 1), (Ui.Btn("Clear", () => { onClr(); txt.Text = get(); }), 0, 2)]),
                "EzTileBorderStyle", new(10, 6, 10, 6)));
        }
    }

    public static async Task<TierTemplate?> ShowTemplateEditorAsync(XamlRoot root, AppServices svc, TierTemplate? existing = null) {
        TierTemplate copy;
        if (existing is not null) copy = existing.DeepClone();
        else {
            var defLayout = svc.Config.GetDefaultLayoutEnum();
            copy = new TierTemplate {
                Name = "New Template", Layout = defLayout,
                Tiers = defLayout == TierListLayout.Classic ? svc.Config.DefaultTiers.Select(d => d.Clone()).ToList()
                    : LayoutMetadata.UsesTierRows(defLayout) ? TierListDocument.CreateDefaultTierDefinitions(defLayout) : [],
                LayoutOptions = new() { ItemAspectRatio = svc.Config.GetDefaultAspectRatioEnum(), ShowTierLabels = svc.Config.Editor.ShowTierLabelsByDefault, ShowTitle = svc.Config.Editor.ShowTitleByDefault }
            };
        }
        copy.LayoutOptions ??= new();

        var (iconImg, iconPh, iconTxt) = (new Image { Stretch = Stretch.UniformToFill }, Ui.Icon("\uE8F1", 18).Align(opacity: 0.6), Ui.Text("", opacity: 0.8, trim: true).Align(v: VerticalAlignment.Center));
        async Task RefreshIcon() {
            var img = string.IsNullOrWhiteSpace(copy.IconAssetId) ? null : await svc.AssetVisuals.GetThumbnailAsync(copy.IconAssetId);
            iconImg.Source = img; iconPh.Visibility = Ui.Vis(img is null);
            iconTxt.Text = string.IsNullOrWhiteSpace(copy.IconAssetId) ? "No custom icon" : svc.AssetStore.TryGetRecord(copy.IconAssetId)?.OriginalFileName ?? "Custom icon";
        }
        var iconGrid = Ui.Grid("Auto,*,Auto,Auto", colGap: 10, items: [
            (Ui.Border(new Grid { Children = { iconPh, iconImg } }, "EzCardBorderStyle", w: 48, h: 48), 0, 0), (iconTxt, 0, 1),
            (Ui.Btn("Choose...", async () => { if (await svc.FilePicker.PickImageAsync() is { } f) { copy.IconAssetId = (await svc.AssetStore.ImportFileAsync(f.Path)).Id; await RefreshIcon(); } }), 0, 2),
            (Ui.Btn("Clear", async () => { copy.IconAssetId = null; await RefreshIcon(); }), 0, 3)
        ]);

        var (nameBox, descBox, catBox, layoutCombo) = (Ui.Box("Template Name", copy.Name), Ui.Box("Description (optional)", copy.Description), Ui.Box("Category (optional)", copy.Category, "e.g. Anime, Video Games, Documents"), UiHelpers.BuildLayoutCombo("Layout", (int)copy.Layout));
        var (optsHost, tiersPanel, tiersSection, itemsPanel, emptyHint) = (new StackPanel { Spacing = 8 }, new StackPanel { Spacing = 6 }, new StackPanel { Spacing = 8 }, new StackPanel { Spacing = 6 }, Ui.Text("No starter items.", 12, opacity: 0.65));

        void RebuildTiers() {
            tiersPanel.Children.Clear();
            for (var i = 0; i < copy.Tiers.Count; i++) {
                var (idx, td) = (i, copy.Tiers[i]);
                var cb = new Button { Width = 32, Height = 32, Padding = new(0), CornerRadius = new(6), Background = ColorHelperEx.ToBrush(td.Color) };
                var cp = Ui.ColorPicker(td.Color); cp.ColorChanged += (_, a) => { td.Color = ColorHelperEx.ToHex(a.NewColor); cb.Background = ColorHelperEx.ToBrush(td.Color); };
                var cf = new Flyout { Content = cp }; svc.ApplyTheme(cf); cb.Flyout = cf;
                var nb = Ui.Box(text: td.Name, ph: "Tier", onChanged: v => td.Name = v);
                tiersPanel.Children.Add(Ui.Grid("34,*,Auto,Auto,Auto", colGap: 6, items: [
                    (cb, 0, 0), (nb, 0, 1),
                    (SmallBtn("\uE70E", idx > 0, () => { (copy.Tiers[idx - 1], copy.Tiers[idx]) = (copy.Tiers[idx], copy.Tiers[idx - 1]); RebuildTiers(); }), 0, 2),
                    (SmallBtn("\uE70D", idx < copy.Tiers.Count - 1, () => { (copy.Tiers[idx + 1], copy.Tiers[idx]) = (copy.Tiers[idx], copy.Tiers[idx + 1]); RebuildTiers(); }), 0, 3),
                    (SmallBtn("\uE74D", copy.Tiers.Count > 1, () => { copy.Tiers.RemoveAt(idx); RebuildTiers(); }), 0, 4)
                ]));
            }
        }
        void RebuildItems() {
            itemsPanel.Children.Clear(); emptyHint.Visibility = Ui.Vis(copy.StarterItems.Count == 0);
            for (var i = 0; i < copy.StarterItems.Count; i++) {
                var (idx, it, rec) = (i, copy.StarterItems[i], svc.AssetStore.TryGetRecord(copy.StarterItems[i].AssetId));
                var lb = Ui.Box(text: it.Label, ph: "Optional label", onChanged: v => it.Label = v);
                var bt = rec is null ? "TEXT" : rec.Kind == AssetKind.Image ? "IMG" : rec.Extension.TrimStart('.').ToUpperInvariant();
                var bd = Ui.Border(Ui.Text(string.IsNullOrWhiteSpace(bt) ? "FILE" : bt, 11, opacity: 0.8), "EzSmallBadgeBorderStyle", new(6, 2, 6, 2)).Align(v: VerticalAlignment.Center);
                itemsPanel.Children.Add(Ui.Grid("*,Auto,Auto", colGap: 8, items: [(lb, 0, 0), (bd, 0, 1), (SmallBtn("\uE74D", true, () => { copy.StarterItems.RemoveAt(idx); RebuildItems(); }), 0, 2)]));
            }
        }
        void RebuildOpts() {
            optsHost.Children.Clear();
            var ed = UiHelpers.BuildLayoutOptionsEditor(copy.Layout, copy.LayoutOptions, false);
            foreach (var c in ed.Children.ToList()) { ed.Children.Remove(c); optsHost.Children.Add(c); }
            tiersSection.Visibility = Ui.Vis(LayoutMetadata.UsesTierRows(copy.Layout));
        }

        layoutCombo.SelectionChanged += (_, _) => {
            copy.Layout = LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)];
            if (LayoutMetadata.UsesTierRows(copy.Layout) && copy.Tiers.Count == 0) { copy.Tiers = TierListDocument.CreateDefaultTierDefinitions(copy.Layout); RebuildTiers(); }
            RebuildOpts();
        };

        tiersSection.Children.Add(new Grid {
            Children = { Ui.Text("Tiers", 14, bold: true).Align(v: VerticalAlignment.Center),
                Ui.Btn("+ Add Tier", () => { copy.Tiers.Add(new() { Name = $"Tier {copy.Tiers.Count + 1}", Color = ColorHelperEx.MinimalPalette[copy.Tiers.Count % ColorHelperEx.MinimalPalette.Length] }); RebuildTiers(); }).Align(HorizontalAlignment.Right) }
        });
        tiersSection.Children.Add(tiersPanel);

        var itemBtns = Ui.HStack(6,
            Ui.Btn("+ Text Item", () => { copy.StarterItems.Add(new() { Label = "", AccentColor = ColorHelperEx.MinimalPalette[copy.StarterItems.Count % ColorHelperEx.MinimalPalette.Length] }); RebuildItems(); }),
            Ui.Btn("+ Add Files", async () => {
                var fs = await svc.FilePicker.PickFilesAsync();
                await svc.AssetStore.RunBatchAsync(async () => {
                    foreach (var f in fs) copy.StarterItems.Add(new() { Label = "", AssetId = (await svc.AssetStore.ImportFileAsync(f.Path)).Id, AccentColor = ColorHelperEx.MinimalPalette[copy.StarterItems.Count % ColorHelperEx.MinimalPalette.Length] });
                });
                RebuildItems();
            })).Align(HorizontalAlignment.Right);

        var body = Ui.Stack(12, Ui.Stack(6, Ui.Text("Icon (optional)", 12, bold: true), iconGrid), nameBox, descBox, catBox, layoutCombo, optsHost,
            tiersSection, new Grid { Children = { Ui.Text("Starter Item Pool (optional)", 14, bold: true).Align(v: VerticalAlignment.Center), itemBtns } }, emptyHint, itemsPanel);
        body.MinWidth = 460; body.Padding = new(0, 0, 8, 0);
        _ = RefreshIcon(); RebuildOpts(); RebuildTiers(); RebuildItems();
        if (!await ShowDialogAsync(root, existing is null ? "New Template" : "Edit Template", new ScrollViewer { MaxHeight = 560, Content = body }, "Save Template")) return null;

        copy.Name = string.IsNullOrWhiteSpace(nameBox.Text) ? "Untitled Template" : nameBox.Text.Trim();
        copy.Description = descBox.Text.Trim(); copy.Category = catBox.Text.Trim(); copy.LayoutOptions.Normalize(); copy.UpdatedAtUtc = DateTimeOffset.UtcNow;
        if (copy.Layout == TierListLayout.AlignmentChart) {
            var tmp = new TierListDocument { Layout = TierListLayout.AlignmentChart, LayoutOptions = copy.LayoutOptions.Clone() }; tmp.EnsureAlignmentDimensions();
            if (copy.Tiers.Count != tmp.Tiers.Count) copy.Tiers = tmp.Tiers.Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList();
        }
        else if (LayoutMetadata.UsesTierRows(copy.Layout) && copy.Tiers.Count == 0) copy.Tiers.Add(new() { Name = "S", Color = "#E06C75" });
        return copy;
        static Button SmallBtn(string g, bool en, Action fn) { var b = Ui.IconBtn(g, fn, iconSize: 12, pad: new(8, 6, 8, 6)); b.IsEnabled = en; return b; }
    }

    public static async Task<string?> ShowTierColorPickerAsync(XamlRoot root, string title, string? initHex = null) {
        var picker = Ui.ColorPicker(initHex ?? ColorHelperEx.MinimalPalette[0]);
        var sw = Ui.Swatches(ColorHelperEx.MinimalPalette, 24, 6, hex => picker.Color = ColorHelperEx.ParseHex(hex)).Align(HorizontalAlignment.Center);
        return await ShowDialogAsync(root, title, Ui.Stack(12, sw, picker), "Apply") ? ColorHelperEx.ToHex(picker.Color) : null;
    }

    private sealed record PickerOpt(TierTemplate? Template, string Name, string Hint) { public override string ToString() => Name; }
}
