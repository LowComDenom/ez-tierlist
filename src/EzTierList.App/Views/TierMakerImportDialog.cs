namespace EzTierList.App.Views;

public static class TierMakerImportDialog {
    private const int PreviewImageLimit = 16;

    public static async Task<string?> ShowUrlPromptAsync(XamlRoot root) {
        var urlBox = Ui.Box("TierMaker template URL", ph: "https://tiermaker.com/create/...");
        var hint = Ui.Text("Supports /create/... and /categories/.../... template links from tiermaker.com.", 12, opacity: 0.68, wrap: true);
        var panel = Ui.Stack(10, urlBox, hint);
        panel.MinWidth = 400;
        if (!await Dialogs.ShowDialogAsync(root, "Import from TierMaker URL", panel, "Preview")) return null;
        var text = urlBox.Text.Trim();
        return text.Length > 0 ? text : null;
    }

    public static Task ShowPreviewAndImportAsync(XamlRoot root, AppServices svc, TierMakerTemplateDetails preloadedDetails) {
        ArgumentNullException.ThrowIfNull(preloadedDetails);
        return ShowPreviewAndImportCoreAsync(
            root, svc,
            _ => Task.FromResult(preloadedDetails),
            preloadedDetails.Title,
            preloadedDetails.CoverImageUrl);
    }

    public static Task ShowPreviewAndImportAsync(XamlRoot root, AppServices svc, string slugOrUrl, TierMakerTemplateCard? cardHint = null) =>
        ShowPreviewAndImportCoreAsync(
            root, svc,
            ct => svc.TierMaker.GetTemplateDetailsAsync(slugOrUrl, ct),
            cardHint?.Title ?? "Import from TierMaker",
            cardHint?.ThumbnailUrl);

    private static async Task ShowPreviewAndImportCoreAsync(
        XamlRoot root,
        AppServices svc,
        Func<CancellationToken, Task<TierMakerTemplateDetails>> fetchDetails,
        string initialTitle,
        string? fallbackCoverUrl) {
        var openListId = await Dialogs.RunExclusiveAsync<Guid?>(async () => {
            var dlg = new ContentDialog {
                Title = initialTitle,
                PrimaryButtonText = "Import & Start List",
                SecondaryButtonText = "Save as Template",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
                IsPrimaryButtonEnabled = false,
                IsSecondaryButtonEnabled = false,
                XamlRoot = root
            };
            svc.ApplyTheme(dlg);

            var host = new Grid { MinWidth = 480, MinHeight = 140 };
            dlg.Content = host;

            CancellationTokenSource? loadCts = null;
            CancellationTokenSource? importCts = null;
            TierMakerTemplateDetails? details = null;
            var isImporting = false;
            var loadedOnce = false;
            Guid? createdListId = null;

            TextBox? titleBox = null, catBox = null, descBox = null;
            ComboBox? layoutCombo = null, aspectCombo = null;
            CheckBox? mutedChk = null, alsoSaveChk = null;
            ProgressBar? progressBar = null;
            TextBlock? statusTxt = null;
            StackPanel? progressPanel = null;
            InfoBar? errorBar = null;

            void SetFormEnabled(bool enabled) {
                if (titleBox is not null) titleBox.IsEnabled = enabled;
                if (catBox is not null) catBox.IsEnabled = enabled;
                if (descBox is not null) descBox.IsEnabled = enabled;
                if (layoutCombo is not null) layoutCombo.IsEnabled = enabled;
                if (aspectCombo is not null) aspectCombo.IsEnabled = enabled;
                if (mutedChk is not null) mutedChk.IsEnabled = enabled;
                if (alsoSaveChk is not null) alsoSaveChk.IsEnabled = enabled;
                dlg.IsPrimaryButtonEnabled = enabled && details is not null;
                dlg.IsSecondaryButtonEnabled = enabled && details is not null;
            }

            void ShowLoading() {
                host.Children.Clear();
                var ring = new ProgressRing { IsActive = true, Width = 36, Height = 36 }.Align(HorizontalAlignment.Center);
                host.Children.Add(Ui.Stack(12, ring, Ui.Text("Loading template details from TierMaker...", 13, opacity: 0.72, center: true))
                    .Align(HorizontalAlignment.Center, VerticalAlignment.Center));
            }

            void ShowLoadError(string message) {
                host.Children.Clear();
                var bar = new InfoBar { Title = "Could not load template", Message = message, Severity = InfoBarSeverity.Error, IsOpen = true, IsClosable = false };
                var retry = Ui.Btn("Retry", () => { _ = LoadDetailsAsync(); }, accent: true).Align(HorizontalAlignment.Center);
                host.Children.Add(Ui.Stack(12, bar, retry).Align(v: VerticalAlignment.Center));
            }

            void BuildPreview(TierMakerTemplateDetails d, CancellationToken ct) {
                host.Children.Clear();
                dlg.Title = "Import TierMaker Template";

                var coverImg = new Image { Stretch = Stretch.UniformToFill };
                var coverPh = Ui.Icon("\uE8F1", 22).Align(HorizontalAlignment.Center, VerticalAlignment.Center, opacity: 0.45);
                var coverBox = Ui.Border(new Grid { Children = { coverPh, coverImg } }, "EzSecondaryCardBorderStyle", radius: 8, w: 68, h: 68);
                var coverUrl = !TierMakerParser.IsPlaceholderThumbnail(d.CoverImageUrl) ? d.CoverImageUrl : fallbackCoverUrl;
                if (!TierMakerParser.IsPlaceholderThumbnail(coverUrl))
                    _ = LoadRemoteImageAsync(svc, coverUrl, 160, d.TemplateUrl, coverImg, coverPh, ct);

                var metaBadges = Ui.HStack(6);
                if (!string.IsNullOrWhiteSpace(d.CategoryName))
                    metaBadges.Children.Add(Ui.Border(Ui.Text(d.CategoryName, 11, opacity: 0.8), "EzSmallBadgeBorderStyle", new(6, 2, 6, 2)));
                metaBadges.Children.Add(Ui.Text($"{d.ImageUrls.Count:N0} image(s) · {d.Tiers.Count} tier(s)", 12, opacity: 0.68).Align(v: VerticalAlignment.Center));

                var openLink = new HyperlinkButton {
                    Content = "Open on TierMaker",
                    Padding = new(0, 2, 0, 2),
                    FontSize = 12
                };
                if (Uri.TryCreate(d.TemplateUrl, UriKind.Absolute, out var tplUri)) openLink.NavigateUri = tplUri;

                var headerInfo = Ui.Stack(4, Ui.Text(d.Title, 15, bold: true, wrap: true, maxLines: 2, trim: true), metaBadges, openLink);
                var header = Ui.Grid("Auto,*", colGap: 12, items: [(coverBox, 0, 0), (headerInfo, 0, 1)]);

                var tierStrip = Ui.HStack(4);
                var tierSection = Ui.Stack(6, Ui.Text("Tiers", 12, bold: true), new ScrollViewer {
                    HorizontalScrollMode = ScrollMode.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollMode = ScrollMode.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = tierStrip
                });

                void RebuildTiers(bool useMuted) {
                    tierStrip.Children.Clear();
                    var src = d.Tiers.Count > 0 ? d.Tiers : TierListDocument.CreateDefaultTierDefinitions(TierListLayout.Classic);
                    for (var i = 0; i < src.Count; i++) {
                        var hex = useMuted ? TierMakerPalettes.EzMuted[i % TierMakerPalettes.EzMuted.Length] : src[i].Color;
                        var label = string.IsNullOrWhiteSpace(src[i].Name) ? " " : src[i].Name;
                        var t = Ui.Text(label, 11, bold: true, center: true).Align(HorizontalAlignment.Center, VerticalAlignment.Center);
                        t.Foreground = ColorHelperEx.GetContrastBrush(hex);
                        var chip = Ui.Border(t, pad: new(8, 2, 8, 2), radius: 4, bg: ColorHelperEx.ToBrush(hex), h: 24);
                        chip.MinWidth = 32;
                        tierStrip.Children.Add(chip);
                    }
                }
                RebuildTiers(false);

                var thumbPanel = new EzWrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
                var previewCount = Math.Min(PreviewImageLimit, d.ImageUrls.Count);
                for (var i = 0; i < previewCount; i++) {
                    var img = new Image { Stretch = Stretch.UniformToFill };
                    var ph = Ui.Icon("\uEB9F", 16).Align(HorizontalAlignment.Center, VerticalAlignment.Center, opacity: 0.35);
                    var tile = Ui.Border(new Grid { Children = { ph, img } }, "EzTileBorderStyle", radius: 6, w: 50, h: 50);
                    thumbPanel.Children.Add(tile);
                    _ = LoadRemoteImageAsync(svc, d.ImageUrls[i], 120, d.TemplateUrl, img, ph, ct);
                }
                if (d.ImageUrls.Count > previewCount) {
                    var moreTxt = Ui.Text($"+{d.ImageUrls.Count - previewCount:N0} more", 11, bold: true, opacity: 0.8)
                        .Align(HorizontalAlignment.Center, VerticalAlignment.Center);
                    thumbPanel.Children.Add(Ui.Border(moreTxt, "EzSmallBadgeBorderStyle", pad: new(10, 0, 10, 0), radius: 6, h: 50));
                }

                var previewSection = d.ImageUrls.Count > 0
                    ? Ui.Stack(6, Ui.Text($"Starter images preview ({previewCount} of {d.ImageUrls.Count:N0})", 12, bold: true), thumbPanel)
                    : Ui.Stack(6, new InfoBar {
                        Title = "No starter images found",
                        Message = "This template's tiers can still be imported without images.",
                        Severity = InfoBarSeverity.Warning,
                        IsOpen = true,
                        IsClosable = false
                    });

                var largeWarning = new InfoBar {
                    Title = "Large template",
                    Message = $"This template has {d.ImageUrls.Count:N0} images. Downloading may take a moment and can be cancelled at any time.",
                    Severity = InfoBarSeverity.Informational,
                    IsOpen = d.ImageUrls.Count >= 200,
                    IsClosable = false
                };

                titleBox = Ui.Box("Name", d.Title, "Template name");
                catBox = Ui.Box("Category (optional)", d.CategoryName, "e.g. Video Games, Anime");
                descBox = Ui.Box("Description (optional)", d.Description, "Optional description", height: 58);

                layoutCombo = UiHelpers.BuildLayoutCombo("Layout", 0);
                layoutCombo.SelectionChanged += (_, _) => {
                    var sel = LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)];
                    tierSection.Visibility = Ui.Vis(LayoutMetadata.UsesTierRows(sel));
                };

                var selectedAspect = d.SuggestedAspectRatio;
                aspectCombo = Ui.Combo("Item thumbnail aspect ratio", LayoutMetadata.AspectRatios, d.SuggestedAspectRatio, LayoutMetadata.GetAspectRatioLabel, p => selectedAspect = p);
                aspectCombo.Tag = d.SuggestedAspectRatio;
                aspectCombo.SelectionChanged += (_, _) => {
                    if (aspectCombo.SelectedItem is ComboBoxItem { Tag: AspectRatioPreset p }) aspectCombo.Tag = p;
                };

                mutedChk = new CheckBox { Content = "Use EzTierList muted tier colors" };
                mutedChk.Checked += (_, _) => RebuildTiers(true);
                mutedChk.Unchecked += (_, _) => RebuildTiers(false);

                alsoSaveChk = new CheckBox { Content = "Also save to My Templates when starting a list", IsChecked = true };

                progressBar = new ProgressBar { Minimum = 0, Maximum = Math.Max(1, d.ImageUrls.Count), Value = 0 };
                statusTxt = Ui.Text("", 12, opacity: 0.78);
                progressPanel = Ui.Stack(6, progressBar, statusTxt);
                progressPanel.Visibility = Visibility.Collapsed;

                errorBar = new InfoBar { Title = "Import failed", Severity = InfoBarSeverity.Error, IsOpen = false, IsClosable = true };

                var form = Ui.Stack(12,
                    header,
                    tierSection,
                    previewSection,
                    largeWarning,
                    titleBox,
                    Ui.Grid("*,*", colGap: 10, items: [(catBox, 0, 0), (layoutCombo, 0, 1)]),
                    descBox,
                    aspectCombo,
                    Ui.Stack(2, mutedChk, alsoSaveChk),
                    progressPanel,
                    errorBar);
                form.Padding = new(0, 0, 8, 0);

                host.Children.Add(new ScrollViewer { MaxHeight = 560, Content = form });
                SetFormEnabled(true);
            }

            async Task LoadDetailsAsync() {
                loadCts?.Cancel();
                loadCts?.Dispose();
                loadCts = new();
                var ct = loadCts.Token;
                dlg.IsPrimaryButtonEnabled = dlg.IsSecondaryButtonEnabled = false;
                ShowLoading();

                try {
                    details = await fetchDetails(ct);
                    if (ct.IsCancellationRequested) return;
                    BuildPreview(details, ct);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) {
                    if (!ct.IsCancellationRequested) ShowLoadError(ex.Message);
                }
            }

            async Task RunImportAsync(ContentDialogButtonClickEventArgs args, bool startList) {
                if (details is null) { args.Cancel = true; return; }
                var def = args.GetDeferral();
                try {
                    isImporting = true;
                    importCts?.Dispose();
                    importCts = new();
                    if (errorBar is not null) errorBar.IsOpen = false;
                    SetFormEnabled(false);
                    if (progressPanel is not null) progressPanel.Visibility = Visibility.Visible;
                    if (progressBar is not null) progressBar.Value = 0;
                    if (statusTxt is not null) statusTxt.Text = "Starting import...";

                    var layout = layoutCombo is not null
                        ? LayoutMetadata.All[Math.Clamp(layoutCombo.SelectedIndex, 0, LayoutMetadata.All.Count - 1)]
                        : TierListLayout.Classic;
                    var aspect = aspectCombo?.Tag is AspectRatioPreset p ? p : details.SuggestedAspectRatio;
                    var opts = new TierMakerImportOptions(
                        TitleOverride: titleBox?.Text,
                        DescriptionOverride: descBox?.Text ?? details.Description,
                        CategoryOverride: catBox?.Text ?? details.CategoryName,
                        Layout: layout,
                        AspectRatioOverride: aspect,
                        UseMutedPalette: mutedChk?.IsChecked == true,
                        IncludeCoverIcon: true);

                    var prog = new Progress<TierMakerImportProgress>(pr => {
                        if (progressBar is not null) {
                            progressBar.Maximum = Math.Max(1, pr.Total);
                            progressBar.Value = pr.Completed;
                        }
                        if (statusTxt is not null)
                            statusTxt.Text = pr.Failed > 0 ? $"{pr.StatusMessage} ({pr.Failed} failed)" : pr.StatusMessage;
                    });

                    var result = await TierMakerImporter.ImportTemplateAsync(svc.TierMaker, svc.AssetStore, details, opts, prog, importCts.Token);
                    var shouldSaveTemplate = !startList || alsoSaveChk?.IsChecked == true;
                    if (shouldSaveTemplate)
                        await svc.TemplateRepository.SaveAsync(result.Template);

                    if (startList) {
                        var doc = result.Template.CreateTierList(result.Template.Name);
                        await svc.TierListRepository.SaveAsync(doc);
                        createdListId = doc.Id;
                    }

                    var sev = result.FailedImageCount > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
                    var msg = result.FailedImageCount > 0
                        ? $"Imported \"{result.Template.Name}\" with {result.ImportedImageCount}/{details.ImageUrls.Count} image(s) ({result.FailedImageCount} failed)."
                        : $"Imported \"{result.Template.Name}\" with {result.ImportedImageCount} image(s).";
                    svc.Notify(startList ? "TierMaker list imported" : "TierMaker template saved", msg, sev);
                }
                catch (OperationCanceledException) {
                    svc.Notify("Import cancelled", "Cancelled TierMaker template import.", InfoBarSeverity.Informational);
                }
                catch (Exception ex) {
                    args.Cancel = true;
                    if (progressPanel is not null) progressPanel.Visibility = Visibility.Collapsed;
                    SetFormEnabled(true);
                    if (errorBar is not null) { errorBar.Message = ex.Message; errorBar.IsOpen = true; }
                }
                finally {
                    isImporting = false;
                    def.Complete();
                }
            }

            dlg.Opened += (_, _) => {
                if (loadedOnce) return;
                loadedOnce = true;
                _ = LoadDetailsAsync();
            };
            dlg.PrimaryButtonClick += (s, a) => { _ = RunImportAsync(a, startList: true); };
            dlg.SecondaryButtonClick += (s, a) => { _ = RunImportAsync(a, startList: false); };
            dlg.CloseButtonClick += (_, a) => {
                if (isImporting) {
                    a.Cancel = true;
                    if (statusTxt is not null) statusTxt.Text = "Cancelling...";
                    importCts?.Cancel();
                }
                else {
                    loadCts?.Cancel();
                }
            };
            dlg.Closing += (_, a) => {
                if (a.Result == ContentDialogResult.None) {
                    loadCts?.Cancel();
                    importCts?.Cancel();
                }
            };

            try {
                ShowLoading();
                await dlg.ShowAsync();
                return createdListId;
            }
            finally {
                loadCts?.Cancel();
                loadCts?.Dispose();
                importCts?.Cancel();
                importCts?.Dispose();
            }
        });

        if (openListId is { } id)
            App.MainWindow?.OpenListInWorkspace(id);
    }

    private static async Task LoadRemoteImageAsync(AppServices svc, string? url, int decodeWidth, string? referer, Image img, UIElement placeholder, CancellationToken ct) {
        if (await svc.RemoteImages.GetThumbnailAsync(url, decodeWidth, referer, ct) is { } src && !ct.IsCancellationRequested) {
            img.Source = src;
            placeholder.Visibility = Visibility.Collapsed;
        }
    }
}
