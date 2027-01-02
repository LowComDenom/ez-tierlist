using System.Reflection;
using Microsoft.UI.Xaml.Media.Imaging;

namespace EzTierList.App.Views;

public sealed class SettingsPage : Page {
    private static readonly string AppVersion = ResolveVersion();
    private bool _loading, _isUpdating;

    public SettingsPage() {
        Background = ColorHelperEx.ToBrush("#00000000"); var svc = App.Services;
        static Grid Row(string lbl, FrameworkElement right) => new() { Children = { Ui.Text(lbl).Align(v: VerticalAlignment.Center), right.Align(HorizontalAlignment.Right) } };
        static Border Card(params UIElement[] items) => Ui.Border(Ui.Stack(12, items), "EzCardBorderStyle", new(16));
        static ComboBox FixedCombo(string[] opts, Action<int> fn) {
            var cb = new ComboBox { Width = 150 }; foreach (var o in opts) cb.Items.Add(o);
            cb.SelectionChanged += (_, _) => { if (cb.SelectedIndex >= 0) fn(cb.SelectedIndex); }; return cb;
        }
        void SavePref(Action mutate) { if (_loading) return; mutate(); svc.SaveConfig(); }

        var warnBar = new InfoBar { Title = "config.toml parse warning", Severity = InfoBarSeverity.Warning, IsClosable = false };
        var themeCombo = FixedCombo(["System", "Light", "Dark"], i => SavePref(() => svc.Config.Appearance.Theme = i switch { 1 => "light", 2 => "dark", _ => "system" }));
        var tileCombo = FixedCombo(["Compact", "Medium", "Large"], i => SavePref(() => svc.Config.SetTileSizeEnum((TileSize)Math.Clamp(i, 0, 2))));
        var labelsToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.Appearance.ShowItemLabels = v));
        var labelWBox = new NumberBox { Width = 150, Minimum = 56, Maximum = 220, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline };
        labelWBox.ValueChanged += (_, a) => { if (!double.IsNaN(a.NewValue)) SavePref(() => svc.Config.Appearance.TierLabelWidth = (int)Math.Round(a.NewValue)); };
        var confirmToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.General.ConfirmDelete = v));
        var openLastToggle = Ui.Toggle(null, true, v => SavePref(() => svc.Config.General.OpenLastListOnStartup = v));

        var cfgPathTxt = Ui.Text(svc.ConfigService.ConfigFilePath, 12, opacity: 0.7, wrap: true); cfgPathTxt.IsTextSelectionEnabled = true;
        var dataDirTxt = Ui.Text("", 12, opacity: 0.7, wrap: true); dataDirTxt.IsTextSelectionEnabled = true;
        var statsTxt = Ui.Text("", 12, opacity: 0.58);
        var scStatus = Ui.Text("", 12, opacity: 0.68).Align(v: VerticalAlignment.Center);
        var updStatus = Ui.Text("", 12, opacity: 0.68, wrap: true).Align(v: VerticalAlignment.Center);
        Button scBtn = null!, updBtn = null!;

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
                confirmToggle.IsOn = c.General.ConfirmDelete; openLastToggle.IsOn = c.General.OpenLastListOnStartup;
                dataDirTxt.Text = svc.DataDirectory; _ = svc.RunSafeAsync(RefreshStatsAsync, "Could not inspect assets"); SyncShortcut();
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
                    if (!GitHubReleaseUpdater.IsNewerVersion(AppVersion, rel.VersionText)) {
                        svc.AvailableUpdate = null; updStatus.Text = $"You're on the latest version ({AppVersion}).";
                        svc.Notify("Up to date", $"You are already running {AppVersion}.", InfoBarSeverity.Informational); return;
                    }
                    latest = svc.AvailableUpdate = rel; updStatus.Text = $"Update available: {rel.VersionText}";
                }
                catch (Exception ex) { updStatus.Text = ""; svc.Notify("Update check failed", ex.Message, InfoBarSeverity.Warning); return; }
                finally { _isUpdating = false; SyncUpdate(); }
            }
            if (!await Dialogs.ShowConfirmAsync(XamlRoot, "Update available", $"Update from {AppVersion} to {latest.VersionText} and restart?", "Update & Restart")) return;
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
            }));

        var dataBtns = Ui.HStack(8,
            Ui.Btn("Change Folder...", async () => {
                if (await svc.FilePicker.PickFolderAsync() is not { } f) return;
                svc.Config.General.DataDir = f.Path.Trim(); await svc.SaveConfigAndReloadStorageIfChangedAsync(); LoadFromConfig();
                svc.Notify("Data folder updated", svc.DataDirectory, InfoBarSeverity.Success);
            }),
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

        var verTxt = Ui.Text(AppVersion, 12, bold: true); verTxt.IsTextSelectionEnabled = true;
        var aboutTop = Ui.Grid("Auto,*,Auto", colGap: 12, items: [
            (new Image { Source = new BitmapImage(new Uri("ms-appx:///Assets/AppIcon.png")), Width = 28, Height = 28 }.Align(v: VerticalAlignment.Center), 0, 0),
            (Ui.Stack(2, Ui.Text("EzTierList", 14, bold: true), Ui.Text("Standalone Windows tier list builder", 12, opacity: 0.62),
                new HyperlinkButton { Content = "github.com/LowComDenom/ez-tierlist", NavigateUri = new Uri("https://github.com/LowComDenom/ez-tierlist"), Padding = new(0, 2, 0, 2), FontSize = 12 }), 0, 1),
            (Ui.Border(verTxt, "EzSmallBadgeBorderStyle", new(10, 4, 10, 4)).Align(v: VerticalAlignment.Center), 0, 2)
        ]);

        var body = Ui.Stack(16,
            Ui.Stack(2, Ui.Text("Settings", 24, bold: true), Ui.Text("All preferences are persisted in config.toml.", 13, opacity: 0.68)), warnBar,
            Ui.Text("Appearance", 14, bold: true), Card(Row("Theme", themeCombo), Row("Tile size", tileCombo), Row("Show item labels", labelsToggle), Row("Tier label width (px)", labelWBox)),
            Ui.Text("Behavior", 14, bold: true), Card(Row("Confirm before deleting", confirmToggle), Row("Open last tier list on startup", openLastToggle)),
            Ui.Text("Configuration and Storage", 14, bold: true), Card(Ui.Stack(2, Ui.Text("config.toml", 14, bold: true), cfgPathTxt), cfgBtns, new MenuFlyoutSeparator(),
                Ui.Stack(2, Ui.Text("Data folder", 14, bold: true), dataDirTxt, statsTxt), dataBtns),
            Ui.Text("About", 14, bold: true), Card(aboutTop, Ui.Grid("*,Auto", colGap: 12, items: [(scStatus, 0, 0), (scBtn, 0, 1)]), Ui.Grid("*,Auto", colGap: 12, items: [(updStatus, 0, 0), (updBtn, 0, 1)])));
        body.MaxWidth = 740; body.Padding = new(24, 18, 24, 32); body.HorizontalAlignment = HorizontalAlignment.Left;
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };
        Loaded += (_, _) => LoadFromConfig(); LoadFromConfig();
    }

    private static string ResolveVersion() {
        var asm = typeof(SettingsPage).Assembly;
        if (asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0].Trim() is { Length: > 0 } raw)
            return raw is ['v' or 'V', .. var r] ? $"v{r}" : $"v{raw}";
        return asm.GetName().Version is { } v ? $"v{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "v1.0.0";
    }
}
