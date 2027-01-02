namespace EzTierList.App.ViewModels;

public sealed record LibraryCardData(Guid Id, string Title, string Description, string Category, string? IconAssetId,
    IReadOnlyList<TierDefinition> Tiers, string LayoutBadge, string MetaText, string SubMetaText, string PrimaryText) {
    public static LibraryCardData FromList(TierListSummary s) => new(
        s.Id, s.Title, s.Description, s.Category, s.IconAssetId, s.TiersPreview, LayoutMetadata.GetShortBadge(s.Layout),
        LayoutMetadata.UsesTierRows(s.Layout) || s.Layout == TierListLayout.AlignmentChart ? $"{s.TierCount} tiers · {s.ItemCount} item(s)" : $"{s.ItemCount} item(s)",
        $"Updated {s.UpdatedAtUtc.LocalDateTime:MMM d, yyyy}", "Open");

    public static LibraryCardData FromTemplate(TierTemplate t) {
        var info = t.Layout switch {
            TierListLayout.Bracket => $"{t.LayoutOptions.BracketSize}-team bracket",
            TierListLayout.Spectrum => $"{t.LayoutOptions.SpectrumLeftLabel} ↔ {t.LayoutOptions.SpectrumRightLabel}",
            TierListLayout.QuadrantChart => $"{t.LayoutOptions.QuadrantTopLabel} / {t.LayoutOptions.QuadrantBottomLabel}",
            TierListLayout.AlignmentChart => $"{t.LayoutOptions.AlignmentRows.Count}×{t.LayoutOptions.AlignmentColumns.Count} matrix",
            TierListLayout.Grid => $"{t.Tiers.Count} buckets · {t.LayoutOptions.GridColumns} cols",
            _ => $"{t.Tiers.Count} tiers"
        };
        return new(t.Id, t.Name, t.Description, t.Category, t.IconAssetId, t.Tiers, LayoutMetadata.GetShortBadge(t.Layout),
            t.StarterItems.Count > 0 ? $"{info} · {t.StarterItems.Count} starter item(s)" : info, "", "Use Template");
    }
}

public sealed class ListsWorkspaceViewModel {
    private readonly AppServices _services;
    public List<TierListSummary> Lists { get; } = [];
    public TierListEditorViewModel Editor { get; }
    public TierListSummary? SelectedSummary { get; private set; }
    public bool IsGridView { get; private set; }
    public bool IsEmpty => Lists.Count == 0;
    public bool ShowGridView => !IsEmpty && IsGridView;
    public bool ShowEditorView => !IsEmpty && !IsGridView && Editor.HasDocument;
    public bool CanSwitchToEditor => !IsEmpty && Editor.HasDocument;
    public event Action? StateChanged;

    public ListsWorkspaceViewModel(AppServices services) {
        _services = services; Editor = new(services);
        Editor.DocumentSaved += s => { if (Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread() is not null) UpsertSummary(s); else App.MainWindow?.DispatcherQueue.TryEnqueue(() => UpsertSummary(s)); };
        Editor.StateChanged += () => StateChanged?.Invoke();
    }

    public void SetGridView(bool grid) { if (IsGridView != grid) { IsGridView = grid; StateChanged?.Invoke(); } }

    public async Task LoadLibraryAsync(Guid? preferredId = null, bool preserveSelection = false) {
        Lists.Clear(); Lists.AddRange(await _services.TierListRepository.ListSummariesAsync());
        if (IsEmpty) { SelectedSummary = null; Editor.Clear(); IsGridView = false; StateChanged?.Invoke(); return; }
        if (preserveSelection && Editor.Document is not null && Lists.FirstOrDefault(s => s.Id == Editor.Document.Id) is { } cur) { SelectedSummary = cur; StateChanged?.Invoke(); return; }
        var target = preferredId ?? (_services.Config.General.OpenLastListOnStartup && Guid.TryParse(_services.Config.General.LastOpenedListId, out var lid) ? lid : (Guid?)null);
        await OpenListAsync(((target.HasValue ? Lists.FirstOrDefault(s => s.Id == target.Value) : null) ?? Lists[0]).Id);
    }

    public async Task OpenListAsync(Guid id) {
        if (await _services.TierListRepository.GetAsync(id) is not { } doc) return;
        SelectedSummary = Lists.FirstOrDefault(s => s.Id == id) ?? doc.ToSummary();
        await Editor.LoadDocumentAsync(doc);
        if (!_services.Config.General.LastOpenedListId.Equals(id.ToString("D"), StringComparison.OrdinalIgnoreCase)) { _services.Config.General.LastOpenedListId = id.ToString("D"); _services.SaveConfig(); }
        StateChanged?.Invoke();
    }

    public async Task CreateBlankListAsync(string title, string? desc, TierListLayout layout, string? category = null) {
        var tiers = layout == TierListLayout.Classic ? _services.Config.DefaultTiers.Select(d => new TierRow { Name = d.Name, ColorHex = d.Color }).ToList()
            : layout is TierListLayout.Bracket or TierListLayout.Spectrum or TierListLayout.QuadrantChart ? [] : TierListDocument.CreateDefaultTiersForLayout(layout);
        var doc = new TierListDocument {
            Title = string.IsNullOrWhiteSpace(title) ? "Untitled Tier List" : title.Trim(), Description = desc?.Trim() ?? "", Category = category?.Trim() ?? "",
            Layout = layout, Tiers = tiers,
            LayoutOptions = new() { ItemAspectRatio = _services.Config.GetDefaultAspectRatioEnum(), ShowTierLabels = _services.Config.Editor.ShowTierLabelsByDefault, ShowTitle = _services.Config.Editor.ShowTitleByDefault }
        };
        if (layout == TierListLayout.AlignmentChart) doc.EnsureAlignmentDimensions();
        await _services.TierListRepository.SaveAsync(doc); IsGridView = false; await LoadLibraryAsync(doc.Id);
    }

    public async Task CreateFromTemplateAsync(TierTemplate tpl, string title, string? desc, string? category = null) {
        var doc = tpl.CreateTierList(title); if (!string.IsNullOrWhiteSpace(desc)) doc.Description = desc.Trim(); if (!string.IsNullOrWhiteSpace(category)) doc.Category = category.Trim();
        await _services.TierListRepository.SaveAsync(doc); IsGridView = false; await LoadLibraryAsync(doc.Id);
    }

    public async Task DuplicateByIdAsync(Guid id) {
        if (Editor.Document?.Id == id) await Editor.SaveNowAsync();
        if (await _services.TierListRepository.GetAsync(id) is not { } src) return;
        var copy = CloneCopy(src); await _services.TierListRepository.SaveAsync(copy);
        await LoadLibraryAsync(IsGridView ? null : copy.Id, IsGridView);
        _services.Notify("List duplicated", $"Created \"{copy.Title}\".", InfoBarSeverity.Success);
    }

    public async Task DeleteByIdAsync(Guid id) {
        if (Editor.Document?.Id == id) Editor.CancelPendingSave();
        var title = Lists.FirstOrDefault(s => s.Id == id)?.Title ?? "Tier list";
        await _services.TierListRepository.DeleteAsync(id);
        await LoadLibraryAsync(preserveSelection: IsGridView && Editor.Document?.Id != id);
        _services.Notify("List deleted", $"Removed \"{title}\".", InfoBarSeverity.Informational);
    }

    public async Task DeleteByIdWithAssetsAsync(Guid id) {
        if (Editor.Document?.Id == id) Editor.CancelPendingSave();
        var doc = Editor.Document?.Id == id ? Editor.Document : await _services.TierListRepository.GetAsync(id);
        var (title, candidates) = (doc?.Title ?? Lists.FirstOrDefault(s => s.Id == id)?.Title ?? "Tier list", doc?.GetReferencedAssetIds() ?? []);
        await _services.TierListRepository.DeleteAsync(id);
        var stillRef = await _services.GetAllReferencedAssetIdsAsync();
        var toDelete = candidates.Where(a => !stillRef.Contains(a)).ToList();
        var (removed, bytes) = await _services.AssetStore.DeleteAssetsAsync(toDelete);
        _services.AssetVisuals.Evict(toDelete);
        await LoadLibraryAsync(preserveSelection: IsGridView && Editor.Document?.Id != id);
        var detail = removed > 0 ? $"Removed \"{title}\" and {removed} stored file(s) ({bytes / (1024.0 * 1024.0):F2} MB reclaimed)." : $"Removed \"{title}\".";
        if (candidates.Count > toDelete.Count) detail += $" Kept {candidates.Count - toDelete.Count} file(s) still used by other lists or templates.";
        _services.Notify("List & stored items deleted", detail, InfoBarSeverity.Informational);
    }

    public async Task SaveAsTemplateAsync(string name, string? desc, bool includeItems, string? category = null) {
        if (Editor.Document is null) return; await Editor.SaveNowAsync();
        var tpl = TierTemplate.FromTierList(Editor.Document, name, desc, includeItems);
        if (category is not null) tpl.Category = category.Trim();
        await _services.TemplateRepository.SaveAsync(tpl);
        _services.Notify("Template saved", includeItems ? $"Saved \"{tpl.Name}\" with {tpl.StarterItems.Count} starter item(s)." : $"Saved \"{tpl.Name}\" (structure only).", InfoBarSeverity.Success);
    }

    public async Task ExportByIdAsync(Guid id, string zipPath) {
        if (Editor.Document?.Id == id) await Editor.SaveNowAsync();
        if (await _services.TierListRepository.GetAsync(id) is not { } doc) return;
        await _services.BundleService.ExportTierListAsync(doc, zipPath);
        _services.Notify("Export complete", $"Saved bundle to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success);
    }

    public async Task DuplicateManyAsync(List<Guid> ids) {
        if (ids.Count == 0) return; if (Editor.Document is { } cur && ids.Contains(cur.Id)) await Editor.SaveNowAsync();
        var n = 0; foreach (var id in ids) if (await _services.TierListRepository.GetAsync(id) is { } src) { await _services.TierListRepository.SaveAsync(CloneCopy(src)); n++; }
        await LoadLibraryAsync(preserveSelection: true); _services.Notify("Lists duplicated", $"Created {n} duplicate list(s).", InfoBarSeverity.Success);
    }

    public async Task DeleteManyAsync(List<Guid> ids) {
        if (ids.Count == 0) return; var delActive = Editor.Document is { } d && ids.Contains(d.Id); if (delActive) Editor.CancelPendingSave();
        foreach (var id in ids) await _services.TierListRepository.DeleteAsync(id);
        await LoadLibraryAsync(preserveSelection: !delActive); _services.Notify("Lists deleted", $"Removed {ids.Count} tier list(s).", InfoBarSeverity.Informational);
    }

    public async Task ExportManyAsync(List<Guid> ids, string zipPath) {
        if (ids.Count == 0) return; if (Editor.Document is { } cur && ids.Contains(cur.Id)) await Editor.SaveNowAsync();
        List<TierListDocument> docs = []; foreach (var id in ids) if (await _services.TierListRepository.GetAsync(id) is { } doc) docs.Add(doc);
        if (docs.Count == 0) return;
        if (docs.Count == 1) await _services.BundleService.ExportTierListAsync(docs[0], zipPath); else await _services.BundleService.ExportBatchAsync(docs, null, zipPath);
        _services.Notify("Export complete", $"Exported {docs.Count} tier list(s) to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success);
    }

    public Task ImportBundleAsync(string zipPath) => BundleImportHelper.ImportAsync(_services, zipPath, async res => {
        if (res.Kind == BundleKind.TierList && res.TierList is { } doc) { IsGridView = false; await LoadLibraryAsync(doc.Id); _services.Notify("Import complete", $"Imported \"{doc.Title}\" ({res.ImportedAssetCount} asset(s)).", InfoBarSeverity.Success); }
        else if (res.Kind == BundleKind.Template && res.Template is { } tpl) _services.Notify("Template imported", $"Imported \"{tpl.Name}\". Open Templates to use it.", InfoBarSeverity.Success);
        else if (res.Kind == BundleKind.Batch) { if (res.TierLists.Count > 0) { IsGridView = res.TierLists.Count > 1; await LoadLibraryAsync(res.TierLists[0].Id); } _services.Notify("Batch import complete", $"Imported {res.TierLists.Count} list(s), {res.Templates.Count} template(s), and {res.ImportedAssetCount} asset(s).", InfoBarSeverity.Success); }
    });

    private static TierListDocument CloneCopy(TierListDocument src) { var c = src.DeepClone(); c.Id = Guid.NewGuid(); c.Title = $"{c.Title} (Copy)"; c.CreatedAtUtc = c.UpdatedAtUtc = DateTimeOffset.UtcNow; return c; }
    private void UpsertSummary(TierListSummary s) { var idx = Lists.FindIndex(x => x.Id == s.Id); if (idx >= 0) { Lists[idx] = s; if (SelectedSummary?.Id == s.Id) SelectedSummary = s; } else { Lists.Insert(0, s); SelectedSummary = s; } StateChanged?.Invoke(); }
}

public static class BundleImportHelper {
    public static async Task ImportAsync(AppServices svc, string zipPath, Func<BundleImportResult, Task> onImported) {
        try {
            var res = await svc.BundleService.ImportBundleAsync(zipPath);
            if (res.Kind == BundleKind.TierList && res.TierList is { } d) await svc.TierListRepository.SaveAsync(d);
            else if (res.Kind == BundleKind.Template && res.Template is { } t) await svc.TemplateRepository.SaveAsync(t);
            else if (res.Kind == BundleKind.Batch) { foreach (var doc in res.TierLists) await svc.TierListRepository.SaveAsync(doc); foreach (var tpl in res.Templates) await svc.TemplateRepository.SaveAsync(tpl); }
            await onImported(res);
        }
        catch (Exception ex) { svc.Notify("Import failed", ex.Message, InfoBarSeverity.Error); }
    }
}
