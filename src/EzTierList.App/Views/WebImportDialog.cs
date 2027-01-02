namespace EzTierList.App.Views;

public static class WebImportDialog {
    private const int PreviewLimit = 16;

    public static async Task ShowPreviewAndImportAsync(XamlRoot root, AppServices svc, WebTemplateDetails d) {
        ArgumentNullException.ThrowIfNull(d);
        var effectiveItems = d.GetEffectiveItems();
        var imageSeeds = effectiveItems.Select(i => i.ImageUrl).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var hasLabels = effectiveItems.Any(i => !string.IsNullOrWhiteSpace(i.Label));

        var openListId = await Dialogs.RunExclusiveAsync<Guid?>(async () => {
            var dlg = new ContentDialog {
                Title = d.HasPlacements ? "Import Web List" : "Import Web Template",
                PrimaryButtonText = "Import & Start List", SecondaryButtonText = "Save as Template",
                CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, XamlRoot = root
            };
            svc.ApplyTheme(dlg);

            using var previewCts = new CancellationTokenSource();
            CancellationTokenSource? importCts = null;
            bool isImporting = false; Guid? createdListId = null;
            void SafeCancel(CancellationTokenSource? cts) { try { cts?.Cancel(); } catch (ObjectDisposedException) { } }

            var (coverImg, coverPh) = (new Image { Stretch = Stretch.UniformToFill }, Ui.Icon("\uE8F1", 22).Align(HorizontalAlignment.Center, VerticalAlignment.Center, opacity: 0.45));
            var coverUrl = !WebTemplateParser.IsPlaceholderThumbnail(d.CoverImageUrl) ? d.CoverImageUrl : imageSeeds.FirstOrDefault();
            if (!WebTemplateParser.IsPlaceholderThumbnail(coverUrl)) _ = LoadThumbAsync(svc, coverUrl, 160, d.TemplateUrl, coverImg, coverPh, previewCts.Token);

            var defLayout = d.SuggestedLayout ?? svc.Config.GetDefaultLayoutEnum();
            var badges = Ui.HStack(6);
            if (d.HasPlacements) badges.Children.Add(Ui.Border(Ui.Text("Filled list", 11, bold: true, opacity: 0.9), "EzSmallBadgeBorderStyle", new(6, 2, 6, 2)));
            if (!string.IsNullOrWhiteSpace(d.CategoryName)) badges.Children.Add(Ui.Border(Ui.Text(d.CategoryName, 11, opacity: 0.8), "EzSmallBadgeBorderStyle", new(6, 2, 6, 2)));
            badges.Children.Add(Ui.Text(LayoutMetadata.GetDisplayName(defLayout), 12, opacity: 0.68).Align(v: VerticalAlignment.Center));
            badges.Children.Add(Ui.Text($"· {effectiveItems.Count:N0} item(s)", 12, opacity: 0.68).Align(v: VerticalAlignment.Center));
            var openLink = new HyperlinkButton { Content = "Open source page", Padding = new(0, 2, 0, 2), FontSize = 12 };
            if (Uri.TryCreate(d.TemplateUrl, UriKind.Absolute, out var tplUri)) openLink.NavigateUri = tplUri;
            var header = Ui.Grid("Auto,*", colGap: 12, items: [
                (Ui.Border(new Grid { Children = { coverPh, coverImg } }, "EzSecondaryCardBorderStyle", radius: 8, w: 68, h: 68), 0, 0),
                (Ui.Stack(4, Ui.Text(d.Title, 15, bold: true, wrap: true, maxLines: 2, trim: true), badges, openLink), 0, 1)
            ]);

            var tierStrip = Ui.HStack(4);
            var tierSection = Ui.Stack(6, Ui.Text("Tiers", 12, bold: true), new ScrollViewer {
                HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = tierStrip
            });
            void RebuildTiers(bool muted) {
                tierStrip.Children.Clear();
                var src = d.Tiers.Count > 0 ? d.Tiers : TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Classic);
                for (var i = 0; i < src.Count; i++) {
                    var hex = muted ? WebImportPalettes.EzMuted[i % WebImportPalettes.EzMuted.Length] : src[i].Color;
                    var lbl = Ui.Text(string.IsNullOrWhiteSpace(src[i].Name) ? " " : src[i].Name, 11, bold: true, center: true).Align(HorizontalAlignment.Center, VerticalAlignment.Center);
                    lbl.Foreground = ColorHelperEx.GetContrastBrush(hex);
                    var chip = Ui.Border(lbl, pad: new(8, 2, 8, 2), radius: 4, bg: ColorHelperEx.ToBrush(hex), h: 24); chip.MinWidth = 32;
                    tierStrip.Children.Add(chip);
                }
            }
            var defMuted = svc.Config.Web.DefaultUseMutedPalette;
            RebuildTiers(defMuted);
            tierSection.Visibility = Ui.Vis(LayoutMetadata.UsesTierRows(defLayout));

            var thumbPanel = new EzWrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
            var showCount = Math.Min(PreviewLimit, imageSeeds.Count);
            for (var i = 0; i < showCount; i++) {
                var (img, ph) = (new Image { Stretch = Stretch.UniformToFill }, Ui.Icon("\uEB9F", 16).Align(HorizontalAlignment.Center, VerticalAlignment.Center, opacity: 0.35));
                thumbPanel.Children.Add(Ui.Border(new Grid { Children = { ph, img } }, "EzTileBorderStyle", radius: 6, w: 50, h: 50));
                _ = LoadThumbAsync(svc, imageSeeds[i], 120, d.TemplateUrl, img, ph, previewCts.Token);
            }
            if (imageSeeds.Count > showCount)
                thumbPanel.Children.Add(Ui.Border(Ui.Text($"+{imageSeeds.Count - showCount:N0} more", 11, bold: true, opacity: 0.8).Align(HorizontalAlignment.Center, VerticalAlignment.Center), "EzSmallBadgeBorderStyle", new(10, 0, 10, 0), 6, h: 50));
            var previewSection = Ui.Stack(6, Ui.Text($"Images preview ({showCount} of {imageSeeds.Count:N0})", 12, bold: true), thumbPanel);
            previewSection.Visibility = Ui.Vis(imageSeeds.Count > 0);

            var titleBox = Ui.Box("Name", d.Title, "Template name");
            var catBox = Ui.Box("Category (optional)", d.CategoryName, "e.g. Video Games, Anime");
            var descBox = Ui.Box("Description (optional)", d.Description, "Optional description", height: 58);
            var layoutCombo = UiHelpers.BuildLayoutCombo("Layout", (int)defLayout);
            var selectedAspect = d.SuggestedAspectRatio;
            var aspectCombo = Ui.Combo("Item thumbnail aspect ratio", LayoutMetadata.AspectRatios, d.SuggestedAspectRatio, LayoutMetadata.GetAspectRatioLabel, p => selectedAspect = p);

            var mutedChk = new CheckBox { Content = "Use EzTierList muted tier colors", IsChecked = defMuted };
            mutedChk.Checked += (_, _) => RebuildTiers(true); mutedChk.Unchecked += (_, _) => RebuildTiers(false);
            var includeLabelsChk = new CheckBox { Content = "Include item names as labels", IsChecked = true, Visibility = Ui.Vis(hasLabels) };
            var preservePlacementsChk = new CheckBox { Content = "Preserve item placements when starting a list", IsChecked = true, Visibility = Ui.Vis(d.HasPlacements && defLayout == d.SuggestedLayout) };
            layoutCombo.SelectionChanged += (_, _) => {
                var pickedLayout = LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)];
                tierSection.Visibility = Ui.Vis(LayoutMetadata.UsesTierRows(pickedLayout));
                preservePlacementsChk.Visibility = Ui.Vis(d.HasPlacements && pickedLayout == d.SuggestedLayout);
            };
            var alsoSaveChk = new CheckBox { Content = "Also save to My Templates when starting a list", IsChecked = svc.Config.Web.SaveTemplateOnListImport };
            var includeCoverChk = new CheckBox { Content = "Use cover image as list icon", IsChecked = svc.Config.Web.IncludeCoverIcon };

            var progressBar = new ProgressBar { Minimum = 0, Maximum = Math.Max(1, imageSeeds.Count) };
            var statusTxt = Ui.Text("", 12, opacity: 0.78);
            var progressPanel = Ui.Stack(6, progressBar, statusTxt); progressPanel.Visibility = Visibility.Collapsed;
            var errorBar = new InfoBar { Title = "Import failed", Severity = InfoBarSeverity.Error, IsOpen = false, IsClosable = true };
            var catalogNoteBar = new InfoBar { Title = "Catalog subset", Message = d.CatalogNote ?? "", Severity = InfoBarSeverity.Informational, IsOpen = !string.IsNullOrWhiteSpace(d.CatalogNote), IsClosable = false };
            var largeWarning = new InfoBar { Title = "Large template", Message = $"This import has {imageSeeds.Count:N0} unique images. Downloading may take a moment and can be cancelled at any time.", Severity = InfoBarSeverity.Informational, IsOpen = imageSeeds.Count >= 200, IsClosable = false };

            void SetEnabled(bool on) {
                titleBox.IsEnabled = catBox.IsEnabled = descBox.IsEnabled = layoutCombo.IsEnabled = aspectCombo.IsEnabled = mutedChk.IsEnabled = includeLabelsChk.IsEnabled = preservePlacementsChk.IsEnabled = alsoSaveChk.IsEnabled = includeCoverChk.IsEnabled = on;
                dlg.IsPrimaryButtonEnabled = dlg.IsSecondaryButtonEnabled = on;
            }

            var form = Ui.Stack(12, header, catalogNoteBar, tierSection, previewSection,
                largeWarning, titleBox, Ui.Grid("*,*", colGap: 10, items: [(catBox, 0, 0), (layoutCombo, 0, 1)]), descBox, aspectCombo,
                Ui.Stack(2, mutedChk, includeLabelsChk, preservePlacementsChk, alsoSaveChk, includeCoverChk), progressPanel, errorBar);
            form.Padding = new(0, 0, 8, 0); form.MinWidth = 480;
            dlg.Content = new ScrollViewer { MaxHeight = 560, Content = form };

            async Task RunImportAsync(ContentDialogButtonClickEventArgs args, bool startList) {
                var def = args.GetDeferral();
                try {
                    isImporting = true; importCts?.Dispose(); importCts = new();
                    errorBar.IsOpen = false; SetEnabled(false); progressPanel.Visibility = Visibility.Visible; progressBar.Value = 0; statusTxt.Text = "Starting import...";
                    var layout = LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)];
                    var opts = new WebImportOptions(titleBox.Text, descBox.Text, catBox.Text, layout, selectedAspect,
                        mutedChk.IsChecked == true, includeCoverChk.IsChecked == true, svc.Config.Web.MaxParallelDownloads,
                        includeLabelsChk.IsChecked == true, preservePlacementsChk.IsChecked == true);
                    var prog = new Progress<WebImportProgress>(pr => {
                        progressBar.Maximum = Math.Max(1, pr.Total); progressBar.Value = pr.Completed;
                        statusTxt.Text = pr.Failed > 0 ? $"{pr.StatusMessage} ({pr.Failed} failed)" : pr.StatusMessage;
                    });
                    var res = await WebTemplateImporter.ImportTemplateAsync(svc.WebImport, svc.AssetStore, d, opts, prog, importCts.Token);
                    if (!startList || alsoSaveChk.IsChecked == true) await svc.TemplateRepository.SaveAsync(res.Template);
                    if (startList) {
                        var doc = res.ImportedDocument ?? res.Template.CreateTierList(res.Template.Name);
                        await svc.TierListRepository.SaveAsync(doc);
                        createdListId = doc.Id;
                    }
                    var msg = effectiveItems.Count == 0
                        ? $"Imported \"{res.Template.Name}\" ({res.Template.Tiers.Count} tier(s))."
                        : res.FailedImageCount > 0
                            ? $"Imported \"{res.Template.Name}\" with {res.Template.StarterItems.Count}/{effectiveItems.Count} item(s) ({res.FailedImageCount} image(s) failed)."
                            : $"Imported \"{res.Template.Name}\" with {res.Template.StarterItems.Count} item(s).";
                    svc.Notify(startList ? "List imported" : "Template saved", msg, res.FailedImageCount > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
                }
                catch (OperationCanceledException) { svc.Notify("Import cancelled", "Cancelled template import.", InfoBarSeverity.Informational); }
                catch (Exception ex) { args.Cancel = true; progressPanel.Visibility = Visibility.Collapsed; SetEnabled(true); errorBar.Message = ex.Message; errorBar.IsOpen = true; }
                finally { isImporting = false; def.Complete(); }
            }

            dlg.PrimaryButtonClick += (s, a) => { _ = RunImportAsync(a, true); };
            dlg.SecondaryButtonClick += (s, a) => { _ = RunImportAsync(a, false); };
            dlg.CloseButtonClick += (_, a) => { if (isImporting) { a.Cancel = true; statusTxt.Text = "Cancelling..."; SafeCancel(importCts); } else SafeCancel(previewCts); };
            dlg.Closing += (_, a) => { if (a.Result == ContentDialogResult.None) { SafeCancel(previewCts); SafeCancel(importCts); } };

            try { await dlg.ShowAsync(); return createdListId; }
            finally { SafeCancel(previewCts); SafeCancel(importCts); importCts?.Dispose(); importCts = null; }
        });

        if (openListId is { } id) App.MainWindow?.OpenListInWorkspace(id);
    }

    private static async Task LoadThumbAsync(AppServices svc, string? url, int w, string referer, Image img, UIElement ph, CancellationToken ct) {
        if (await svc.RemoteImages.GetThumbnailAsync(url, w, referer, ct) is { } src && !ct.IsCancellationRequested) { img.Source = src; ph.Visibility = Visibility.Collapsed; }
    }
}
