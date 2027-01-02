namespace EzTierList.App.Views;

public sealed class TemplatesPage : Page {
    private List<TierTemplate> _all = [];

    public TemplatesPage() {
        Background = ColorHelperEx.ToBrush("#00000000"); var svc = App.Services;
        var emptyText = Ui.Text("No templates yet. Create one or import a .zip bundle.", 14, opacity: 0.6, center: true).Align(v: VerticalAlignment.Center);
        LibraryBrowserControl? browser = null;

        async Task ReloadAsync() { _all = (await svc.TemplateRepository.ListAsync()).ToList(); emptyText.Visibility = Ui.Vis(_all.Count == 0); browser?.Refresh(); }
        async Task SaveAsync(TierTemplate t) { await svc.TemplateRepository.SaveAsync(t); await ReloadAsync(); svc.Notify("Template saved", $"Saved \"{t.Name}\".", InfoBarSeverity.Success); }

        browser = LibraryBrowserControl.Create(() => _all, new LibraryBrowserConfig<TierTemplate>(
            224, "Search templates, categories, layouts, or tiers...", "No templates match your search.",
            ["Recently updated", "Name (A–Z)", "Name (Z–A)", "Layout", "Most starter items"],
            "Delete selected templates?", n => $"Remove {n} selected template(s)?",
            t => t.Id, t => t.Category, LibraryCardData.FromTemplate,
            (src, q, sort, cat) => LibraryQuery.FilterAndSortTemplates(src, q, sort is >= 0 and <= 4 ? (TemplateSortOrder)sort : TemplateSortOrder.RecentlyUpdated, cat),
            sel => sel.Count == 1 ? $"{sel[0].Name}-template" : $"templates-batch-{sel.Count}",
            OnPrimary: async t => { if (await Dialogs.ShowNewListAsync(XamlRoot, await svc.TemplateRepository.ListAsync(), t) is { } r && App.MainWindow is { } mw) await mw.OpenTemplateAsNewListAsync(t, r.Title, r.Description, r.Category); },
            OnEdit: async t => { if (await Dialogs.ShowTemplateEditorAsync(XamlRoot, svc, t) is { } u) await SaveAsync(u); },
            OnDuplicate: async t => { var c = t.DeepClone(true); c.Name = $"{t.Name} (Copy)"; await SaveAsync(c); },
            OnExport: async t => {
                if (await svc.FilePicker.PickZipToSaveAsync($"{t.Name}-template") is not { } f) return;
                await svc.BundleService.ExportTemplateAsync(t, f.Path);
                svc.Notify("Template exported", $"Saved bundle to {Path.GetFileName(f.Path)}.", InfoBarSeverity.Success);
            },
            OnDelete: async t => {
                if (!await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete template?", $"Remove \"{t.Name}\"?")) return;
                await svc.TemplateRepository.DeleteAsync(t.Id); await ReloadAsync();
                svc.Notify("Template deleted", $"Removed \"{t.Name}\".", InfoBarSeverity.Informational);
            },
            OnBatchDuplicate: async sel => {
                foreach (var t in sel) { var c = t.DeepClone(true); c.Name = $"{t.Name} (Copy)"; await svc.TemplateRepository.SaveAsync(c); }
                await ReloadAsync(); svc.Notify("Templates duplicated", $"Created {sel.Count} duplicate template(s).", InfoBarSeverity.Success);
            },
            OnBatchExport: async (sel, zip) => {
                if (sel.Count == 1) await svc.BundleService.ExportTemplateAsync(sel[0], zip); else await svc.BundleService.ExportBatchAsync(null, sel, zip);
                svc.Notify("Export complete", $"Exported {sel.Count} template(s) to {Path.GetFileName(zip)}.", InfoBarSeverity.Success);
            },
            OnBatchDelete: async sel => {
                foreach (var t in sel) await svc.TemplateRepository.DeleteAsync(t.Id);
                await ReloadAsync(); svc.Notify("Templates deleted", $"Removed {sel.Count} template(s).", InfoBarSeverity.Informational);
            },
            OnDeleteWithAssets: async t => {
                if (!await UiHelpers.ConfirmDeleteTemplateWithAssetsAsync(XamlRoot, t.Name)) return;
                var candidates = t.GetReferencedAssetIds();
                await svc.TemplateRepository.DeleteAsync(t.Id);
                var stillRef = await svc.GetAllReferencedAssetIdsAsync();
                var toDelete = candidates.Where(a => !stillRef.Contains(a)).ToList();
                var (removed, bytes) = await svc.AssetStore.DeleteAssetsAsync(toDelete);
                svc.AssetVisuals.Evict(toDelete);
                await ReloadAsync();
                var detail = removed > 0 ? $"Removed \"{t.Name}\" and {removed} stored file(s) ({bytes / (1024.0 * 1024.0):F2} MB reclaimed)." : $"Removed \"{t.Name}\".";
                if (candidates.Count > toDelete.Count) detail += $" Kept {candidates.Count - toDelete.Count} file(s) still used by other lists or templates.";
                svc.Notify("Template & stored items deleted", detail, InfoBarSeverity.Informational);
            },
            DeleteWithAssetsLabel: "Delete template & stored items",
            InitialSortIndex: (int)svc.Config.GetDefaultTemplateSortEnum()));

        var actions = Ui.HStack(8,
            Ui.Btn("Restore Built-in", async () => { var n = await svc.TemplateRepository.RestoreSeedTemplatesAsync(); await ReloadAsync(); svc.Notify("Built-in templates", n > 0 ? $"Restored {n} template(s)." : "All built-in templates are present.", InfoBarSeverity.Success); }),
            Ui.Btn("Import .zip", async () => {
                if (await svc.FilePicker.PickZipToOpenAsync() is not { } f) return;
                await BundleImportHelper.ImportAsync(svc, f.Path, async res => {
                    if (res.Kind == BundleKind.Template && res.Template is { } t) { await ReloadAsync(); svc.Notify("Template saved", $"Saved \"{t.Name}\".", InfoBarSeverity.Success); }
                    else if (res.Kind == BundleKind.TierList && res.TierList is { } d) svc.Notify("Tier list imported", $"Imported \"{d.Title}\". Open Lists to view it.", InfoBarSeverity.Success);
                    else if (res.Kind == BundleKind.Batch) { if (res.Templates.Count > 0) await ReloadAsync(); svc.Notify("Batch import complete", $"Imported {res.Templates.Count} template(s), {res.TierLists.Count} list(s), and {res.ImportedAssetCount} asset(s).", InfoBarSeverity.Success); }
                });
            }),
            Ui.Btn("Browse TierMaker", () => App.MainWindow?.OpenTierMakerBrowser()),
            Ui.Btn("+ New Template", async () => { if (await Dialogs.ShowTemplateEditorAsync(XamlRoot, svc) is { } t) await SaveAsync(t); }, accent: true)
        ).Align(HorizontalAlignment.Right, VerticalAlignment.Center);

        var header = new Grid { Children = { Ui.Stack(2, Ui.Text("Templates", 24, bold: true), Ui.Text("Reusable tier layouts and starter item kits.", 13, opacity: 0.68)), actions } };
        var root = Ui.Grid(rows: "Auto,*", rowGap: 14, items: [(header, 0, 0), (new Grid { Children = { emptyText, browser } }, 1, 0)]);
        root.Padding = new(24, 18, 24, 24); Content = root; Loaded += async (_, _) => await svc.RunSafeAsync(ReloadAsync, "Could not load templates");
    }
}
