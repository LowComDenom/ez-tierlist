using EzTierList.Core.Config;
using Microsoft.UI.Xaml.Media.Imaging;

namespace EzTierList.App.Views;

public sealed class SettingsPage : Page {
    private static readonly string[] PoolDockValues = ["bottom", "top", "left", "right", "float"];
    private static readonly string[] PoolDockLabels = ["Bottom", "Top", "Left", "Right", "Float"];
    private static readonly string[] ListSortLabels = ["Recently updated", "Name (A–Z)", "Name (Z–A)", "Most items", "Layout"];
    private static readonly string[] TemplateSortLabels = ["Recently updated", "Name (A–Z)", "Name (Z–A)", "Layout", "Most starter items"];
    private bool _loading, _saving, _isUpdating;

    public SettingsPage() {
        Background = ColorHelperEx.ToBrush("#00000000"); var svc = App.Services;
        var tiersSaveDebounce = new Debouncer(220);

        static Grid Row(string lbl, FrameworkElement right) => new() { Children = { Ui.Text(lbl).Align(v: VerticalAlignment.Center), right.Align(HorizontalAlignment.Right) } };
        static Border Card(params UIElement[] items) => Ui.Border(Ui.Stack(12, items), "EzCardBorderStyle", new(16));
        static ComboBox FixedCombo(string[] opts, Action<int> fn, double width = 180) {
            var cb = new ComboBox { Width = width }; foreach (var o in opts) cb.Items.Add(o);
            cb.SelectionChanged += (_, _) => { if (cb.SelectedIndex >= 0) fn(cb.SelectedIndex); }; return cb;
        }
        static Button SmallBtn(string g, bool en, Action fn) { var b = Ui.IconBtn(g, fn, iconSize: 12, pad: new(8, 6, 8, 6)); b.IsEnabled = en; return b; }
        void SavePref(Action mutate) {
            if (_loading) return;
            _saving = true;
            try { mutate(); svc.SaveConfig(); }
            finally { _saving = false; }
        }
        NumberBox NumBox(double min, double max, double step, Func<int> get, Action<int> set) {
            var nb = new NumberBox { Width = 150, Minimum = min, Maximum = max, SmallChange = step, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline };
            nb.ValueChanged += (_, a) => {
                if (_loading || double.IsNaN(a.NewValue)) return;
                var v = Math.Clamp((int)Math.Round(a.NewValue), (int)min, (int)max);
                if (get() != v) SavePref(() => set(v));
            };
            return nb;
        }

        var warnBar = new InfoBar { Title = "config.toml parse warning", Severity = InfoBarSeverity.Warning, IsClosable = false };

        // Appearance
        var themeCombo = FixedCombo(["System", "Light", "Dark"], i => SavePref(() => svc.Config.Appearance.Theme = i switch { 1 => "light", 2 => "dark", _ => "system" }), 150);
        var tileCombo = FixedCombo(["Compact", "Medium", "Large"], i => SavePref(() => svc.Config.SetTileSizeEnum((TileSize)Math.Clamp(i, 0, 2))), 150);
        var labelsToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.Appearance.ShowItemLabels = v));
        var labelWBox = NumBox(56, 220, 4, () => svc.Config.Appearance.TierLabelWidth, v => svc.Config.Appearance.TierLabelWidth = v);

        // Editor & Defaults
        var layoutCombo = FixedCombo(LayoutMetadata.All.Select(LayoutMetadata.GetDisplayName).ToArray(), i => SavePref(() => svc.Config.SetDefaultLayoutEnum(LayoutMetadata.All[Math.Clamp(i, 0, LayoutMetadata.All.Count - 1)])));
        var aspectCombo = FixedCombo(LayoutMetadata.AspectRatios.Select(LayoutMetadata.GetAspectRatioLabel).ToArray(), i => SavePref(() => svc.Config.SetDefaultAspectRatioEnum(LayoutMetadata.AspectRatios[Math.Clamp(i, 0, LayoutMetadata.AspectRatios.Count - 1)])));
        var showTierLabelsToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.Editor.ShowTierLabelsByDefault = v));
        var showTitleToggle = Ui.Toggle(null, false, v => SavePref(() => svc.Config.Editor.ShowTitleByDefault = v));
        var zoomBox = NumBox(50, 200, 10, () => svc.Config.Editor.DefaultZoomPercent, v => svc.Config.Editor.DefaultZoomPercent = v);
        var undoBox = NumBox(10, 200, 10, () => svc.Config.Editor.UndoHistoryDepth, v => svc.Config.Editor.UndoHistoryDepth = v);
        var autosaveBox = NumBox(100, 2000, 50, () => svc.Config.Editor.AutosaveDelayMs, v => svc.Config.Editor.AutosaveDelayMs = v);

        // Default Tiers
        var tiersPanel = new StackPanel { Spacing = 6 };
        void RebuildDefaultTiers() {
            tiersPanel.Children.Clear();
            var list = svc.Config.DefaultTiers;
            for (var i = 0; i < list.Count; i++) {
                var (idx, td) = (i, list[i]);
                var cb = new Button { Width = 32, Height = 32, Padding = new(0), CornerRadius = new(6), Background = ColorHelperEx.ToBrush(td.Color) };
                var cp = Ui.ColorPicker(td.Color);
                void SetTierColor(string hex) { td.Color = hex; cb.Background = ColorHelperEx.ToBrush(hex); tiersSaveDebounce.Run(() => SavePref(() => { })); }
                cp.ColorChanged += (_, a) => { if (!_loading) SetTierColor(ColorHelperEx.ToHex(a.NewColor)); };
                var sw = Ui.Swatches(ColorHelperEx.MinimalPalette, 22, 5, hex => cp.Color = ColorHelperEx.ParseHex(hex));
                var cf = new Flyout { Content = Ui.Stack(8, sw, cp) }; svc.ApplyTheme(cf); cb.Flyout = cf;
                var nb = Ui.Box(text: td.Name, ph: "Tier name", onChanged: v => {
                    if (_loading || string.IsNullOrWhiteSpace(v)) return;
                    td.Name = v.Trim(); tiersSaveDebounce.Run(() => SavePref(() => { }));
                });
                tiersPanel.Children.Add(Ui.Grid("34,*,Auto,Auto,Auto", colGap: 6, items: [
                    (cb, 0, 0), (nb, 0, 1),
                    (SmallBtn("\uE70E", idx > 0, () => { tiersSaveDebounce.Cancel(); SavePref(() => (list[idx - 1], list[idx]) = (list[idx], list[idx - 1])); RebuildDefaultTiers(); }), 0, 2),
                    (SmallBtn("\uE70D", idx < list.Count - 1, () => { tiersSaveDebounce.Cancel(); SavePref(() => (list[idx + 1], list[idx]) = (list[idx], list[idx + 1])); RebuildDefaultTiers(); }), 0, 3),
                    (SmallBtn("\uE74D", list.Count > 1, () => { tiersSaveDebounce.Cancel(); SavePref(() => list.RemoveAt(idx)); RebuildDefaultTiers(); }), 0, 4)
                ]));
            }
        }
        var tiersHeader = Ui.Grid("*,Auto", colGap: 12, items: [
            (Ui.Text("Used when creating a new blank Classic tier list.", 12, opacity: 0.65, wrap: true).Align(v: VerticalAlignment.Center), 0, 0),
            (Ui.HStack(8,
                Ui.Btn("+ Add Tier", () => {
                    tiersSaveDebounce.Cancel();
                    SavePref(() => svc.Config.DefaultTiers.Add(new() { Name = $"Tier {svc.Config.DefaultTiers.Count + 1}", Color = ColorHelperEx.MinimalPalette[svc.Config.DefaultTiers.Count % ColorHelperEx.MinimalPalette.Length] }));
                    RebuildDefaultTiers();
                }),
                Ui.Btn("Reset Defaults", () => {
                    tiersSaveDebounce.Cancel();
                    SavePref(() => svc.Config.DefaultTiers = AppConfig.CreateDefault().DefaultTiers);
                    RebuildDefaultTiers();
                })), 0, 1)
        ]);

        // Window & Unranked Pool
        var winWBox = NumBox(400, 7680, 20, () => svc.Config.Window.Width, v => svc.Config.Window.Width = v);
        var winHBox = NumBox(300, 4320, 20, () => svc.Config.Window.Height, v => svc.Config.Window.Height = v);
        var sidebarToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.Window.SidebarExpanded = v));
        var poolDockCombo = FixedCombo(PoolDockLabels, i => SavePref(() => svc.Config.Window.PoolDock = PoolDockValues[Math.Clamp(i, 0, PoolDockValues.Length - 1)]), 150);
        var poolWBox = NumBox(240, 2400, 16, () => svc.Config.Window.PoolWidth, v => svc.Config.Window.PoolWidth = v);
        var poolHBox = NumBox(112, 1600, 16, () => svc.Config.Window.PoolHeight, v => svc.Config.Window.PoolHeight = v);
        var poolXBox = NumBox(-1, 7680, 16, () => svc.Config.Window.PoolX, v => svc.Config.Window.PoolX = v);
        var poolYBox = NumBox(-1, 4320, 16, () => svc.Config.Window.PoolY, v => svc.Config.Window.PoolY = v);

        var winSizeBtns = Ui.HStack(8,
            Ui.Btn("Use Current Size", () => {
                if (App.MainWindow is not { } mw) return;
                var (w, h) = mw.CurrentWindowSize;
                SavePref(() => { svc.Config.Window.Width = Math.Clamp(w, 400, 7680); svc.Config.Window.Height = Math.Clamp(h, 300, 4320); });
                _loading = true; try { winWBox.Value = svc.Config.Window.Width; winHBox.Value = svc.Config.Window.Height; } finally { _loading = false; }
                svc.Notify("Startup size updated", $"Captured {svc.Config.Window.Width} × {svc.Config.Window.Height}.", InfoBarSeverity.Success);
            }),
            Ui.Btn("Apply Size Now", () => App.MainWindow?.ApplyConfiguredWindowSize()));

        var resetPoolBtn = Ui.Btn("Reset Pool Layout", () => {
            SavePref(() => { var w = svc.Config.Window; w.PoolDock = "bottom"; w.PoolWidth = 360; w.PoolHeight = 168; w.PoolX = -1; w.PoolY = -1; });
            _loading = true;
            try { poolDockCombo.SelectedIndex = 0; poolWBox.Value = 360; poolHBox.Value = 168; poolXBox.Value = -1; poolYBox.Value = -1; }
            finally { _loading = false; }
            svc.Notify("Pool layout reset", "Restored unranked pool to default bottom dock.", InfoBarSeverity.Success);
        });

        // TierMaker
        var tmAdBlockToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.TierMaker.AdblockEnabled = v));
        var tmMutedToggle = Ui.Toggle(null, false, v => SavePref(() => svc.Config.TierMaker.DefaultUseMutedPalette = v));
        var tmSaveTplToggle = Ui.Toggle(null, false, v => SavePref(() => svc.Config.TierMaker.SaveTemplateOnListImport = v));
        var tmCoverToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.TierMaker.IncludeCoverIcon = v));
        var tmParallelBox = NumBox(1, 16, 1, () => svc.Config.TierMaker.MaxParallelDownloads, v => svc.Config.TierMaker.MaxParallelDownloads = v);

        // Behavior & Library
        var confirmToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.General.ConfirmDelete = v));
        var openLastToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.General.OpenLastListOnStartup = v));
        var checkUpdatesToggle = Ui.Toggle(null, false, v => SavePref(() => svc.Config.General.CheckForUpdatesOnStartup = v));
        var listSortCombo = FixedCombo(ListSortLabels, i => SavePref(() => svc.Config.SetDefaultListSortEnum(i is >= 0 and <= 4 ? (ListSortOrder)i : ListSortOrder.RecentlyUpdated)));
        var tplSortCombo = FixedCombo(TemplateSortLabels, i => SavePref(() => svc.Config.SetDefaultTemplateSortEnum(i is >= 0 and <= 4 ? (TemplateSortOrder)i : TemplateSortOrder.RecentlyUpdated)));

        var cfgPathTxt = Ui.Text(svc.ConfigService.ConfigFilePath, 12, opacity: 0.7, wrap: true); cfgPathTxt.IsTextSelectionEnabled = true;
        var dataDirTxt = Ui.Text("", 12, opacity: 0.7, wrap: true); dataDirTxt.IsTextSelectionEnabled = true;
        var statsTxt = Ui.Text("", 12, opacity: 0.58);
        var scStatus = Ui.Text("", 12, opacity: 0.68).Align(v: VerticalAlignment.Center);
        var updStatus = Ui.Text("", 12, opacity: 0.68, wrap: true).Align(v: VerticalAlignment.Center);
        Button scBtn = null!, updBtn = null!, resetDataDirBtn = null!;

        async Task RefreshStatsAsync() {
            var recs = svc.AssetStore.ListAllRecords();
            var (listRefs, tplRefs, allRefs) = await svc.GetReferencedAssetBreakdownAsync();
            var (inLists, inTpls, unused) = (recs.Count(r => listRefs.Contains(r.Id)), recs.Count(r => tplRefs.Contains(r.Id)), recs.Count(r => !allRefs.Contains(r.Id)));
            statsTxt.Text = $"{recs.Count} managed asset(s) · {recs.Sum(r => r.SizeBytes) / (1024.0 * 1024.0):F2} MB ({inLists} in lists · {inTpls} in templates · {unused} unused)";
        }
        void SyncShortcut() { var has = svc.StartMenuShortcut.Exists(); scStatus.Text = has ? "Installed in Start Menu" : "Not installed in Start Menu"; scBtn.Content = has ? "Remove from Start Menu" : "Add to Start Menu"; }
        void SyncUpdate() { updBtn.IsEnabled = !_isUpdating; updBtn.Content = _isUpdating ? (svc.AvailableUpdate is not null ? "Updating..." : "Checking...") : (svc.AvailableUpdate is not null ? "Update" : "Check for updates"); }

        void LoadFromConfig() {
            _loading = true;
            try {
                var c = svc.Config; warnBar.Message = svc.LastConfigWarning ?? ""; warnBar.IsOpen = !string.IsNullOrWhiteSpace(svc.LastConfigWarning);
                themeCombo.SelectedIndex = c.Appearance.Theme switch { "light" => 1, "dark" => 2, _ => 0 }; tileCombo.SelectedIndex = (int)c.GetTileSizeEnum();
                labelsToggle.IsOn = c.Appearance.ShowItemLabels; labelWBox.Value = c.Appearance.TierLabelWidth;
                layoutCombo.SelectedIndex = Math.Clamp((int)c.GetDefaultLayoutEnum(), 0, LayoutMetadata.All.Count - 1);
                aspectCombo.SelectedIndex = Math.Clamp((int)c.GetDefaultAspectRatioEnum(), 0, LayoutMetadata.AspectRatios.Count - 1);
                showTierLabelsToggle.IsOn = c.Editor.ShowTierLabelsByDefault; showTitleToggle.IsOn = c.Editor.ShowTitleByDefault;
                zoomBox.Value = c.Editor.DefaultZoomPercent; undoBox.Value = c.Editor.UndoHistoryDepth; autosaveBox.Value = c.Editor.AutosaveDelayMs;
                RebuildDefaultTiers();
                winWBox.Value = c.Window.Width; winHBox.Value = c.Window.Height; sidebarToggle.IsOn = c.Window.SidebarExpanded;
                poolDockCombo.SelectedIndex = Math.Max(0, Array.IndexOf(PoolDockValues, c.Window.PoolDock));
                poolWBox.Value = c.Window.PoolWidth; poolHBox.Value = c.Window.PoolHeight; poolXBox.Value = c.Window.PoolX; poolYBox.Value = c.Window.PoolY;
                tmAdBlockToggle.IsOn = c.TierMaker.AdblockEnabled; tmMutedToggle.IsOn = c.TierMaker.DefaultUseMutedPalette;
                tmSaveTplToggle.IsOn = c.TierMaker.SaveTemplateOnListImport; tmCoverToggle.IsOn = c.TierMaker.IncludeCoverIcon; tmParallelBox.Value = c.TierMaker.MaxParallelDownloads;
                confirmToggle.IsOn = c.General.ConfirmDelete; openLastToggle.IsOn = c.General.OpenLastListOnStartup; checkUpdatesToggle.IsOn = c.General.CheckForUpdatesOnStartup;
                listSortCombo.SelectedIndex = Math.Clamp((int)c.GetDefaultListSortEnum(), 0, ListSortLabels.Length - 1);
                tplSortCombo.SelectedIndex = Math.Clamp((int)c.GetDefaultTemplateSortEnum(), 0, TemplateSortLabels.Length - 1);
                dataDirTxt.Text = svc.DataDirectory; resetDataDirBtn.IsEnabled = !string.IsNullOrWhiteSpace(c.General.DataDir);
                _ = svc.RunSafeAsync(RefreshStatsAsync, "Could not inspect assets"); SyncShortcut();
                if (svc.AvailableUpdate is { } a && string.IsNullOrWhiteSpace(updStatus.Text)) updStatus.Text = $"Update available: {a.VersionText}";
                SyncUpdate();
            }
            finally { _loading = false; }
        }

        scBtn = Ui.Btn("", () => {
            if (svc.StartMenuShortcut.Exists()) {
                var ok = svc.StartMenuShortcut.Remove(out var err); SyncShortcut();
                svc.Notify(ok ? "Start Menu shortcut removed" : "Could not remove shortcut", ok ? "Removed ez-tierlist from the Start Menu." : err ?? "Unknown error.", ok ? InfoBarSeverity.Informational : InfoBarSeverity.Warning);
                return;
            }
            if (Environment.ProcessPath is not { Length: > 0 } exe) { svc.Notify("Could not add shortcut", "Unable to locate the application executable.", InfoBarSeverity.Warning); return; }
            var wd = Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory; var ico = Path.Combine(wd, "Assets", "AppIcon.ico");
            var okAdd = svc.StartMenuShortcut.Create(exe, wd, File.Exists(ico) ? ico : exe, "ez-tierlist", out var ae); SyncShortcut();
            svc.Notify(okAdd ? "Start Menu shortcut added" : "Could not add shortcut", okAdd ? "Added ez-tierlist to the Start Menu." : ae ?? "Unknown error.", okAdd ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
        });

        updBtn = Ui.Btn("", async () => {
            var latest = svc.AvailableUpdate;
            if (latest is null) {
                _isUpdating = true; updStatus.Text = "Checking GitHub for the latest release..."; SyncUpdate();
                try {
                    var rel = await svc.ReleaseUpdater.GetLatestReleaseAsync();
                    if (!GitHubReleaseUpdater.IsNewerVersion(AppServices.AppVersion, rel.VersionText)) {
                        svc.AvailableUpdate = null; updStatus.Text = $"You're on the latest version ({AppServices.AppVersion}).";
                        svc.Notify("Up to date", $"You are already running {AppServices.AppVersion}.", InfoBarSeverity.Informational); return;
                    }
                    latest = svc.AvailableUpdate = rel; updStatus.Text = $"Update available: {rel.VersionText}";
                }
                catch (Exception ex) { updStatus.Text = ""; svc.Notify("Update check failed", ex.Message, InfoBarSeverity.Warning); return; }
                finally { _isUpdating = false; SyncUpdate(); }
            }
            if (!await Dialogs.ShowConfirmAsync(XamlRoot, "Update available", $"Update from {AppServices.AppVersion} to {latest.VersionText} and restart?", "Update & Restart")) return;
            if (Environment.ProcessPath is not { Length: > 0 } exe) { svc.Notify("Update failed", "Unable to locate the running executable.", InfoBarSeverity.Error); return; }
            _isUpdating = true; SyncUpdate();
            try {
                var script = await svc.ReleaseUpdater.DownloadAndStageReleaseAsync(latest, exe, new Progress<string>(m => updStatus.Text = m));
                updStatus.Text = "Restarting to finish update..."; GitHubReleaseUpdater.LaunchApplyScript(script); App.MainWindow?.Close(); Application.Current.Exit();
            }
            catch (Exception ex) {
                _isUpdating = false; updStatus.Text = svc.AvailableUpdate is { } a ? $"Update available: {a.VersionText}" : ""; SyncUpdate();
                svc.Notify("Update failed", ex.Message, InfoBarSeverity.Error);
            }
        });

        var cfgBtns = Ui.HStack(8,
            Ui.Btn("Open config.toml", () => { if (!svc.ShellLauncher.OpenFile(svc.ConfigService.ConfigFilePath, out var e) && e is not null) svc.Notify("Cannot open config.toml", e, InfoBarSeverity.Warning); }),
            Ui.Btn("Reload config.toml", async () => {
                await svc.ReloadConfigAsync(); LoadFromConfig();
                svc.Notify(svc.IsConfigFallback ? "config.toml warning" : "Settings reloaded", svc.LastConfigWarning ?? "Applied changes from config.toml.", svc.IsConfigFallback ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
            }),
            Ui.Btn("Reset All Settings", async () => {
                if (!await Dialogs.ShowConfirmAsync(XamlRoot, "Reset all settings?", "Restore all preferences in config.toml to their default values? Your tier lists, templates, and custom data folder path will be preserved.", "Reset Settings", false)) return;
                tiersSaveDebounce.Cancel(); _saving = true;
                try { svc.ResetConfigToDefaults(); } finally { _saving = false; }
                LoadFromConfig();
                svc.Notify("Settings reset", "Restored default preferences in config.toml.", InfoBarSeverity.Success);
            }));

        resetDataDirBtn = Ui.Btn("Reset Default", async () => {
            svc.Config.General.DataDir = ""; await svc.SaveConfigAndReloadStorageIfChangedAsync(); LoadFromConfig();
            svc.Notify("Data folder reset", svc.DataDirectory, InfoBarSeverity.Success);
        });

        var dataBtns = Ui.HStack(8,
            Ui.Btn("Change Folder...", async () => {
                if (await svc.FilePicker.PickFolderAsync() is not { } f) return;
                svc.Config.General.DataDir = f.Path.Trim(); await svc.SaveConfigAndReloadStorageIfChangedAsync(); LoadFromConfig();
                svc.Notify("Data folder updated", svc.DataDirectory, InfoBarSeverity.Success);
            }),
            resetDataDirBtn,
            Ui.Btn("Open Folder", () => { if (!svc.ShellLauncher.OpenFolder(svc.DataDirectory, out var e) && e is not null) svc.Notify("Cannot open data folder", e, InfoBarSeverity.Warning); }),
            Ui.Btn("Clean Unused Assets", async () => {
                var (listRefs, tplRefs, allRefs) = await svc.GetReferencedAssetBreakdownAsync();
                var (n, b, failed, removedIds) = await svc.AssetStore.CleanupOrphanedAssetsDetailedAsync(allRefs);
                if (removedIds.Count > 0) svc.AssetVisuals.Evict(removedIds);
                await RefreshStatsAsync();
                var tplOnly = tplRefs.Count(id => !listRefs.Contains(id));
                if (failed > 0)
                    svc.Notify("Cleanup partially completed", $"Removed {n} unused asset(s) ({b / (1024.0 * 1024.0):F2} MB reclaimed), but {failed} file(s) could not be deleted because they are in use.", InfoBarSeverity.Warning);
                else if (n > 0)
                    svc.Notify("Cleanup complete", $"Removed {n} unused asset(s) ({b / (1024.0 * 1024.0):F2} MB reclaimed).", InfoBarSeverity.Success);
                else if (tplOnly > 0)
                    svc.Notify("No unused assets found", $"{tplOnly} asset(s) are still referenced by saved Templates. Delete unused templates (or use \"Delete template & stored items\") to free them.", InfoBarSeverity.Informational);
                else
                    svc.Notify("Cleanup complete", "No unused assets found.", InfoBarSeverity.Success);
            }));

        var verTxt = Ui.Text(AppServices.AppVersion, 12, bold: true); verTxt.IsTextSelectionEnabled = true;
        var aboutTop = Ui.Grid("Auto,*,Auto", colGap: 12, items: [
            (new Image { Source = new BitmapImage(new Uri("ms-appx:///Assets/AppIcon.png")), Width = 28, Height = 28 }.Align(v: VerticalAlignment.Center), 0, 0),
            (Ui.Stack(2, Ui.Text("EzTierList", 14, bold: true), Ui.Text("Standalone Windows tier list builder", 12, opacity: 0.62),
                new HyperlinkButton { Content = "github.com/LowComDenom/ez-tierlist", NavigateUri = new Uri("https://github.com/LowComDenom/ez-tierlist"), Padding = new(0, 2, 0, 2), FontSize = 12 }), 0, 1),
            (Ui.Border(verTxt, "EzSmallBadgeBorderStyle", new(10, 4, 10, 4)).Align(v: VerticalAlignment.Center), 0, 2)
        ]);

        var body = Ui.Stack(16,
            Ui.Stack(2, Ui.Text("Settings", 24, bold: true), Ui.Text("All preferences are persisted in config.toml.", 13, opacity: 0.68)), warnBar,
            Ui.Text("Appearance", 14, bold: true), Card(Row("Theme", themeCombo), Row("Tile size", tileCombo), Row("Show item labels", labelsToggle), Row("Tier label width (px)", labelWBox)),
            Ui.Text("Editor & Defaults", 14, bold: true), Card(Row("Default layout for new lists", layoutCombo), Row("Default thumbnail aspect ratio", aspectCombo),
                Row("Show tier labels on new lists", showTierLabelsToggle), Row("Show title & subtitle on new lists", showTitleToggle),
                Row("Default canvas zoom (%)", zoomBox), Row("Undo history depth", undoBox), Row("Autosave delay (ms)", autosaveBox)),
            Ui.Text("Default Tiers", 14, bold: true), Card(tiersHeader, tiersPanel),
            Ui.Text("Window & Unranked Pool", 14, bold: true), Card(Row("Startup window width (px)", winWBox), Row("Startup window height (px)", winHBox), winSizeBtns,
                Row("Sidebar expanded", sidebarToggle), new MenuFlyoutSeparator(),
                Row("Unranked pool dock", poolDockCombo), Row("Unranked pool width (px)", poolWBox), Row("Unranked pool height (px)", poolHBox),
                Row("Floating pool X (px, -1 = auto)", poolXBox), Row("Floating pool Y (px, -1 = auto)", poolYBox), resetPoolBtn),
            Ui.Text("TierMaker", 14, bold: true), Card(Row("Built-in ad blocker", tmAdBlockToggle), Row("Use muted tier colors by default", tmMutedToggle),
                Row("Save to My Templates when starting list", tmSaveTplToggle), Row("Use cover image as list icon", tmCoverToggle), Row("Max parallel image downloads", tmParallelBox)),
            Ui.Text("Behavior & Library", 14, bold: true), Card(Row("Confirm before deleting", confirmToggle), Row("Open last tier list on startup", openLastToggle),
                Row("Check for updates on startup", checkUpdatesToggle), Row("Default lists sort", listSortCombo), Row("Default templates sort", tplSortCombo)),
            Ui.Text("Configuration and Storage", 14, bold: true), Card(Ui.Stack(2, Ui.Text("config.toml", 14, bold: true), cfgPathTxt), cfgBtns, new MenuFlyoutSeparator(),
                Ui.Stack(2, Ui.Text("Data folder", 14, bold: true), dataDirTxt, statsTxt), dataBtns),
            Ui.Text("About", 14, bold: true), Card(aboutTop, Ui.Grid("*,Auto", colGap: 12, items: [(scStatus, 0, 0), (scBtn, 0, 1)]), Ui.Grid("*,Auto", colGap: 12, items: [(updStatus, 0, 0), (updBtn, 0, 1)])));
        body.MaxWidth = 740; body.Padding = new(24, 18, 24, 32); body.HorizontalAlignment = HorizontalAlignment.Left;
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };

        void OnExternalConfigChanged(object? s, EventArgs e) { if (!_saving && !_loading) DispatcherQueue.TryEnqueue(LoadFromConfig); }
        Loaded += (_, _) => { svc.ConfigChanged += OnExternalConfigChanged; LoadFromConfig(); };
        Unloaded += (_, _) => { svc.ConfigChanged -= OnExternalConfigChanged; tiersSaveDebounce.Cancel(); };
        LoadFromConfig();
    }
}
