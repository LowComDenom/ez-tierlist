using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using EzTierList.App.Services;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.ViewModels;

public sealed partial class LibraryCardViewModel : ObservableObject
{
    public Guid Id { get; init; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Category { get; init; } = "";
    public string? IconAssetId { get; init; }
    public IReadOnlyList<TierDefinition> Tiers { get; init; } = [];
    public string LayoutBadge { get; init; } = "";
    public string MetaText { get; init; } = "";
    public string SubMetaText { get; init; } = "";
    public string PrimaryButtonText { get; init; } = "Open";
    public TierListSummary? ListSummary { get; init; }
    public TierTemplate? TemplateModel { get; init; }

    [ObservableProperty] public partial ImageSource? IconImage { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    public bool HasIcon => IconImage is not null;
    partial void OnIconImageChanged(ImageSource? value) => OnPropertyChanged(nameof(HasIcon));

    public async Task LoadIconAsync(AppServices svc) =>
        IconImage = string.IsNullOrWhiteSpace(IconAssetId) ? null : await svc.AssetVisuals.GetThumbnailAsync(IconAssetId);

    public static LibraryCardViewModel FromList(TierListSummary s) => new()
    {
        Id = s.Id, Title = s.Title, Description = s.Description, Category = s.Category, IconAssetId = s.IconAssetId,
        Tiers = s.TiersPreview, LayoutBadge = LayoutMetadata.GetShortBadge(s.Layout),
        MetaText = LayoutMetadata.UsesTierRows(s.Layout) || s.Layout == TierListLayout.AlignmentChart
            ? $"{s.TierCount} tiers · {s.ItemCount} item(s)" : $"{s.ItemCount} item(s)",
        SubMetaText = $"Updated {s.UpdatedAtUtc.LocalDateTime:MMM d, yyyy}",
        PrimaryButtonText = "Open", ListSummary = s
    };

    public static LibraryCardViewModel FromTemplate(TierTemplate t)
    {
        var info = t.Layout switch
        {
            TierListLayout.Bracket => $"{t.LayoutOptions.BracketSize}-team bracket",
            TierListLayout.Spectrum => $"{t.LayoutOptions.SpectrumLeftLabel} ↔ {t.LayoutOptions.SpectrumRightLabel}",
            TierListLayout.QuadrantChart => $"{t.LayoutOptions.QuadrantTopLabel} / {t.LayoutOptions.QuadrantBottomLabel}",
            TierListLayout.AlignmentChart => $"{t.LayoutOptions.AlignmentRows.Count}×{t.LayoutOptions.AlignmentColumns.Count} matrix",
            TierListLayout.Grid => $"{t.Tiers.Count} buckets · {t.LayoutOptions.GridColumns} cols",
            _ => $"{t.Tiers.Count} tiers"
        };
        return new()
        {
            Id = t.Id, Title = t.Name, Description = t.Description, Category = t.Category, IconAssetId = t.IconAssetId,
            Tiers = t.Tiers, LayoutBadge = LayoutMetadata.GetShortBadge(t.Layout),
            MetaText = t.StarterItems.Count > 0 ? $"{info} · {t.StarterItems.Count} starter item(s)" : info,
            PrimaryButtonText = "Use Template", TemplateModel = t
        };
    }
}

public sealed partial class ListsWorkspaceViewModel : ObservableObject
{
    public const string AllCategoriesLabel = "All categories";
    private readonly AppServices _services;
    private readonly Dictionary<Guid, LibraryCardViewModel> _cards = [];
    private readonly HashSet<Guid> _selectedIds = [];
    private bool _updatingCategories;

    public event EventHandler? CardsChanged;
    public ObservableCollection<TierListSummary> Lists { get; } = [];
    public ObservableCollection<LibraryCardViewModel> ListCards { get; } = [];
    public ObservableCollection<string> Categories { get; } = [AllCategoriesLabel];
    public TierListEditorViewModel Editor { get; }

    [ObservableProperty] public partial TierListSummary? SelectedSummary { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; } = true;
    [ObservableProperty] public partial bool IsGridView { get; set; }
    [ObservableProperty] public partial bool IsSelectionMode { get; set; }
    [ObservableProperty] public partial string SearchQuery { get; set; } = "";
    [ObservableProperty] public partial string SelectedCategory { get; set; } = AllCategoriesLabel;
    [ObservableProperty] public partial int SelectedSortIndex { get; set; }

    public int SelectedCount => _selectedIds.Count;
    public bool HasSelection => _selectedIds.Count > 0;
    public bool ShowSelectButton => ShowGridView && !IsSelectionMode;
    public string SelectionSummaryText => $"{_selectedIds.Count} selected";
    public bool HasSearchFilter => !string.IsNullOrWhiteSpace(SearchQuery) || SelectedCategory != AllCategoriesLabel;
    public bool ShowGridView => !IsEmpty && IsGridView;
    public bool ShowNoSearchMatches => ShowGridView && ListCards.Count == 0 && HasSearchFilter;
    public bool ShowEditorView => !IsEmpty && !IsGridView && Editor.HasDocument;
    public bool CanSwitchToEditor => !IsEmpty && Editor.HasDocument;
    public string GridHeaderText => HasSearchFilter ? $"All Lists ({ListCards.Count} of {Lists.Count})" : $"All Lists ({Lists.Count})";

    public ListsWorkspaceViewModel(AppServices services)
    {
        _services = services;
        Editor = new(services);
        Editor.DocumentSaved += (_, s) =>
        {
            if (Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread() is not null) UpsertSummary(s);
            else App.MainWindow?.DispatcherQueue.TryEnqueue(() => UpsertSummary(s));
        };
        Editor.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Editor.HasDocument)) RaiseView(); };
    }

    partial void OnIsEmptyChanged(bool value) => RaiseView();
    partial void OnIsGridViewChanged(bool value) { if (!value && IsSelectionMode) IsSelectionMode = false; RaiseView(); }
    partial void OnIsSelectionModeChanged(bool value) { if (!value) ClearSelection(); RaiseView(); CardsChanged?.Invoke(this, EventArgs.Empty); }
    partial void OnSearchQueryChanged(string value) => ApplyFilter();
    partial void OnSelectedCategoryChanged(string value)
    {
        if (_updatingCategories) return;
        if (string.IsNullOrWhiteSpace(value)) { SelectedCategory = AllCategoriesLabel; return; }
        ApplyFilter();
    }
    partial void OnSelectedSortIndexChanged(int value) => ApplyFilter();
    public void ClearSearch() { SearchQuery = ""; SelectedCategory = AllCategoriesLabel; }

    private void RefreshCategories(IEnumerable<string> raw)
    {
        _updatingCategories = true;
        try
        {
            var prev = SelectedCategory;
            var distinct = raw.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
            Categories.Clear(); Categories.Add(AllCategoriesLabel);
            foreach (var c in distinct) Categories.Add(c);
            SelectedCategory = Categories.FirstOrDefault(c => c.Equals(prev, StringComparison.OrdinalIgnoreCase)) ?? AllCategoriesLabel;
        }
        finally { _updatingCategories = false; }
    }

    public void ToggleSelection(Guid id)
    {
        var selected = _selectedIds.Add(id);
        if (!selected) _selectedIds.Remove(id);
        if (_cards.TryGetValue(id, out var c)) c.IsSelected = selected;
        RaiseSelection();
    }

    public void SelectAllVisible()
    {
        foreach (var c in ListCards) { _selectedIds.Add(c.Id); c.IsSelected = true; }
        RaiseSelection();
    }

    public void ClearSelection()
    {
        _selectedIds.Clear();
        foreach (var c in _cards.Values) c.IsSelected = false;
        RaiseSelection();
    }

    public string GetBatchExportSuggestedName() => _selectedIds.Count == 1
        ? Lists.FirstOrDefault(s => _selectedIds.Contains(s.Id))?.Title ?? "tier-list"
        : $"tier-lists-batch-{_selectedIds.Count}";

    private List<Guid> GetOrderedSelectedIds()
    {
        var ids = ListCards.Where(c => _selectedIds.Contains(c.Id)).Select(c => c.Id).ToList();
        var seen = new HashSet<Guid>(ids);
        foreach (var s in Lists) if (_selectedIds.Contains(s.Id) && seen.Add(s.Id)) ids.Add(s.Id);
        return ids;
    }

    private void RaiseSelection()
    {
        foreach (var p in new[] { nameof(SelectedCount), nameof(HasSelection), nameof(ShowSelectButton), nameof(SelectionSummaryText) })
            OnPropertyChanged(p);
    }

    private void RaiseView()
    {
        foreach (var p in new[] { nameof(HasSearchFilter), nameof(ShowGridView), nameof(ShowNoSearchMatches), nameof(ShowEditorView), nameof(CanSwitchToEditor), nameof(GridHeaderText) })
            OnPropertyChanged(p);
        RaiseSelection();
    }

    private void ApplyFilter()
    {
        var sort = SelectedSortIndex is >= 0 and <= 4 ? (ListSortOrder)SelectedSortIndex : ListSortOrder.RecentlyUpdated;
        var cat = SelectedCategory == AllCategoriesLabel ? null : SelectedCategory;
        ListCards.Clear();
        foreach (var s in LibraryQuery.FilterAndSortLists(Lists, SearchQuery, sort, cat))
        {
            if (!_cards.TryGetValue(s.Id, out var c) || c.ListSummary != s)
            { c = LibraryCardViewModel.FromList(s); _cards[s.Id] = c; _ = c.LoadIconAsync(_services); }
            c.IsSelected = _selectedIds.Contains(s.Id);
            ListCards.Add(c);
        }
        RaiseView();
        CardsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task LoadLibraryAsync(Guid? preferredId = null, bool preserveSelection = false)
    {
        Lists.Clear(); _cards.Clear();
        foreach (var s in await _services.TierListRepository.ListSummariesAsync())
        {
            Lists.Add(s);
            var c = LibraryCardViewModel.FromList(s);
            _cards[s.Id] = c;
            _ = c.LoadIconAsync(_services);
        }
        _selectedIds.IntersectWith(Lists.Select(s => s.Id));
        RefreshCategories(Lists.Select(s => s.Category));
        IsEmpty = Lists.Count == 0;
        ApplyFilter();
        if (IsEmpty) { SelectedSummary = null; Editor.Clear(); return; }
        if (preserveSelection && Editor.Document is not null && Lists.Any(s => s.Id == Editor.Document.Id))
        { SelectedSummary = Lists.First(s => s.Id == Editor.Document.Id); return; }

        var target = preferredId ?? (_services.Config.General.OpenLastListOnStartup && Guid.TryParse(_services.Config.General.LastOpenedListId, out var lid) ? lid : (Guid?)null);
        var pick = (target.HasValue ? Lists.FirstOrDefault(s => s.Id == target.Value) : null) ?? Lists[0];
        await OpenListAsync(pick.Id);
    }

    public async Task OpenListAsync(Guid id)
    {
        if (await _services.TierListRepository.GetAsync(id) is not { } doc) return;
        SelectedSummary = Lists.FirstOrDefault(s => s.Id == id) ?? doc.ToSummary();
        await Editor.LoadDocumentAsync(doc);
        var idText = id.ToString("D");
        if (!string.Equals(_services.Config.General.LastOpenedListId, idText, StringComparison.OrdinalIgnoreCase))
        {
            _services.Config.General.LastOpenedListId = idText;
            _services.SaveConfig();
        }
        RaiseView();
    }

    public async Task CreateBlankListAsync(string title, string? desc, TierListLayout layout, string? category = null)
    {
        var tiers = layout == TierListLayout.Classic
            ? _services.Config.DefaultTiers.Select(d => new TierRow { Name = d.Name, ColorHex = d.Color }).ToList()
            : layout is TierListLayout.Bracket or TierListLayout.Spectrum or TierListLayout.QuadrantChart ? [] : TierListDocument.CreateDefaultTiersForLayout(layout);
        var doc = new TierListDocument { Title = string.IsNullOrWhiteSpace(title) ? "Untitled Tier List" : title.Trim(), Description = desc?.Trim() ?? "", Category = category?.Trim() ?? "", Layout = layout, Tiers = tiers };
        if (layout == TierListLayout.AlignmentChart) doc.EnsureAlignmentDimensions();
        await _services.TierListRepository.SaveAsync(doc);
        await LoadLibraryAsync(doc.Id);
        IsGridView = false;
    }

    public async Task CreateFromTemplateAsync(TierTemplate tpl, string title, string? desc, string? category = null)
    {
        var doc = tpl.CreateTierList(title);
        if (!string.IsNullOrWhiteSpace(desc)) doc.Description = desc.Trim();
        if (!string.IsNullOrWhiteSpace(category)) doc.Category = category.Trim();
        await _services.TierListRepository.SaveAsync(doc);
        await LoadLibraryAsync(doc.Id);
        IsGridView = false;
    }

    public async Task DuplicateByIdAsync(Guid id)
    {
        if (Editor.Document?.Id == id) await Editor.SaveNowAsync();
        if (await _services.TierListRepository.GetAsync(id) is not { } src) return;
        var copy = src.DeepClone();
        copy.Id = Guid.NewGuid(); copy.Title = $"{copy.Title} (Copy)"; copy.CreatedAtUtc = copy.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await _services.TierListRepository.SaveAsync(copy);
        await LoadLibraryAsync(IsGridView ? null : copy.Id, preserveSelection: IsGridView);
        _services.Notify("List duplicated", $"Created \"{copy.Title}\".", InfoBarSeverity.Success);
    }

    public async Task DeleteByIdAsync(Guid id)
    {
        if (Editor.Document?.Id == id) Editor.CancelPendingSave();
        var title = Lists.FirstOrDefault(s => s.Id == id)?.Title ?? "Tier list";
        await _services.TierListRepository.DeleteAsync(id);
        await LoadLibraryAsync(preserveSelection: IsGridView && Editor.Document?.Id != id);
        _services.Notify("List deleted", $"Removed \"{title}\".", InfoBarSeverity.Informational);
    }

    public async Task DeleteByIdWithAssetsAsync(Guid id)
    {
        if (Editor.Document?.Id == id) Editor.CancelPendingSave();
        var doc = Editor.Document?.Id == id ? Editor.Document : await _services.TierListRepository.GetAsync(id);
        var title = doc?.Title ?? Lists.FirstOrDefault(s => s.Id == id)?.Title ?? "Tier list";
        var candidates = doc?.GetReferencedAssetIds() ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await _services.TierListRepository.DeleteAsync(id);

        var stillReferenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in await _services.TierListRepository.GetAllAsync()) stillReferenced.UnionWith(l.GetReferencedAssetIds());
        foreach (var t in await _services.TemplateRepository.ListAsync()) stillReferenced.UnionWith(t.GetReferencedAssetIds());

        var toDelete = candidates.Where(a => !stillReferenced.Contains(a)).ToList();
        var sharedCount = candidates.Count - toDelete.Count;
        var (removed, bytes) = await _services.AssetStore.DeleteAssetsAsync(toDelete);
        _services.AssetVisuals.Evict(toDelete);

        await LoadLibraryAsync(preserveSelection: IsGridView && Editor.Document?.Id != id);
        var detail = removed > 0
            ? $"Removed \"{title}\" and {removed} stored file(s) ({bytes / (1024.0 * 1024.0):F2} MB reclaimed)."
            : $"Removed \"{title}\".";
        if (sharedCount > 0) detail += $" Kept {sharedCount} file(s) still used by other lists or templates.";
        _services.Notify("List & stored items deleted", detail, InfoBarSeverity.Informational);
    }

    public async Task SaveAsTemplateAsync(string name, string? desc, bool includeItems, string? category = null)
    {
        if (Editor.Document is null) return;
        await Editor.SaveNowAsync();
        var tpl = TierTemplate.FromTierList(Editor.Document, name, desc, includeItems);
        if (category is not null) tpl.Category = category.Trim();
        await _services.TemplateRepository.SaveAsync(tpl);
        _services.Notify("Template saved", includeItems ? $"Saved \"{tpl.Name}\" with {tpl.StarterItems.Count} starter item(s)." : $"Saved \"{tpl.Name}\" (structure only).", InfoBarSeverity.Success);
    }

    public async Task ExportByIdAsync(Guid id, string zipPath)
    {
        if (Editor.Document?.Id == id) await Editor.SaveNowAsync();
        if (await _services.TierListRepository.GetAsync(id) is not { } doc) return;
        await _services.BundleService.ExportTierListAsync(doc, zipPath);
        _services.Notify("Export complete", $"Saved bundle to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success);
    }

    public async Task DuplicateSelectedAsync()
    {
        var ids = GetOrderedSelectedIds();
        if (ids.Count == 0) return;
        if (Editor.Document is { } cur && ids.Contains(cur.Id)) await Editor.SaveNowAsync();
        var created = 0;
        foreach (var id in ids)
        {
            if (await _services.TierListRepository.GetAsync(id) is not { } src) continue;
            var copy = src.DeepClone();
            copy.Id = Guid.NewGuid(); copy.Title = $"{copy.Title} (Copy)"; copy.CreatedAtUtc = copy.UpdatedAtUtc = DateTimeOffset.UtcNow;
            await _services.TierListRepository.SaveAsync(copy);
            created++;
        }
        IsSelectionMode = false;
        await LoadLibraryAsync(preserveSelection: true);
        _services.Notify("Lists duplicated", $"Created {created} duplicate list(s).", InfoBarSeverity.Success);
    }

    public async Task DeleteSelectedAsync()
    {
        var ids = GetOrderedSelectedIds();
        if (ids.Count == 0) return;
        var deletedActive = Editor.Document is { } d && _selectedIds.Contains(d.Id);
        if (deletedActive) Editor.CancelPendingSave();
        foreach (var id in ids) await _services.TierListRepository.DeleteAsync(id);
        IsSelectionMode = false;
        await LoadLibraryAsync(preserveSelection: !deletedActive);
        if (IsEmpty) IsGridView = false;
        _services.Notify("Lists deleted", $"Removed {ids.Count} tier list(s).", InfoBarSeverity.Informational);
    }

    public async Task ExportSelectedAsync(string zipPath)
    {
        var ids = GetOrderedSelectedIds();
        if (ids.Count == 0) return;
        if (Editor.Document is { } cur && ids.Contains(cur.Id)) await Editor.SaveNowAsync();
        var docs = new List<TierListDocument>();
        foreach (var id in ids) if (await _services.TierListRepository.GetAsync(id) is { } doc) docs.Add(doc);
        if (docs.Count == 0) return;
        if (docs.Count == 1) await _services.BundleService.ExportTierListAsync(docs[0], zipPath);
        else await _services.BundleService.ExportBatchAsync(docs, null, zipPath);
        IsSelectionMode = false;
        _services.Notify("Export complete", $"Exported {docs.Count} tier list(s) to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success);
    }

    public async Task ImportBundleAsync(string zipPath)
    {
        try
        {
            var res = await _services.BundleService.ImportBundleAsync(zipPath);
            if (res.Kind == BundleKind.TierList && res.TierList is { } doc)
            {
                await _services.TierListRepository.SaveAsync(doc);
                await LoadLibraryAsync(doc.Id); IsGridView = false;
                _services.Notify("Import complete", $"Imported \"{doc.Title}\" ({res.ImportedAssetCount} asset(s)).", InfoBarSeverity.Success);
            }
            else if (res.Kind == BundleKind.Template && res.Template is { } tpl)
            {
                await _services.TemplateRepository.SaveAsync(tpl);
                _services.Notify("Template imported", $"Imported \"{tpl.Name}\". Open Templates to use it.", InfoBarSeverity.Success);
            }
            else if (res.Kind == BundleKind.Batch)
            {
                foreach (var d in res.TierLists) await _services.TierListRepository.SaveAsync(d);
                foreach (var t in res.Templates) await _services.TemplateRepository.SaveAsync(t);
                if (res.TierLists.Count > 0) { await LoadLibraryAsync(res.TierLists[0].Id); IsGridView = res.TierLists.Count > 1; }
                _services.Notify("Batch import complete", $"Imported {res.TierLists.Count} list(s), {res.Templates.Count} template(s), and {res.ImportedAssetCount} asset(s).", InfoBarSeverity.Success);
            }
        }
        catch (Exception ex) { _services.Notify("Import failed", ex.Message, InfoBarSeverity.Error); }
    }

    private void UpsertSummary(TierListSummary s)
    {
        var idx = Lists.ToList().FindIndex(x => x.Id == s.Id);
        if (idx >= 0) { Lists[idx] = s; if (SelectedSummary?.Id == s.Id) SelectedSummary = s; }
        else { Lists.Insert(0, s); SelectedSummary = s; }
        var c = LibraryCardViewModel.FromList(s); _cards[s.Id] = c; _ = c.LoadIconAsync(_services);
        RefreshCategories(Lists.Select(x => x.Category));
        IsEmpty = Lists.Count == 0;
        ApplyFilter();
    }
}

public sealed partial class TemplatesViewModel : ObservableObject
{
    public const string AllCategoriesLabel = "All categories";
    private readonly AppServices _services;
    private readonly Dictionary<Guid, LibraryCardViewModel> _cards = [];
    private readonly HashSet<Guid> _selectedIds = [];
    private List<TierTemplate> _all = [];
    private bool _updatingCategories;

    public event EventHandler? CardsChanged;
    public ObservableCollection<LibraryCardViewModel> Templates { get; } = [];
    public ObservableCollection<string> Categories { get; } = [AllCategoriesLabel];
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool IsSelectionMode { get; set; }
    [ObservableProperty] public partial string SearchQuery { get; set; } = "";
    [ObservableProperty] public partial string SelectedCategory { get; set; } = AllCategoriesLabel;
    [ObservableProperty] public partial int SelectedSortIndex { get; set; }

    public int SelectedCount => _selectedIds.Count;
    public bool HasSelection => _selectedIds.Count > 0;
    public bool ShowSelectButton => !IsEmpty && !IsSelectionMode;
    public string SelectionSummaryText => $"{_selectedIds.Count} selected";
    public bool HasSearchFilter => !string.IsNullOrWhiteSpace(SearchQuery) || SelectedCategory != AllCategoriesLabel;
    public bool ShowNoSearchMatches => !IsEmpty && Templates.Count == 0 && HasSearchFilter;

    public TemplatesViewModel(AppServices services) => _services = services;
    partial void OnSearchQueryChanged(string value) => ApplyFilter();
    partial void OnSelectedCategoryChanged(string value)
    {
        if (_updatingCategories) return;
        if (string.IsNullOrWhiteSpace(value)) { SelectedCategory = AllCategoriesLabel; return; }
        ApplyFilter();
    }
    partial void OnSelectedSortIndexChanged(int value) => ApplyFilter();
    partial void OnIsEmptyChanged(bool value) { OnPropertyChanged(nameof(ShowNoSearchMatches)); RaiseSelection(); }
    partial void OnIsSelectionModeChanged(bool value) { if (!value) ClearSelection(); RaiseSelection(); CardsChanged?.Invoke(this, EventArgs.Empty); }
    public void ClearSearch() { SearchQuery = ""; SelectedCategory = AllCategoriesLabel; }

    private void RefreshCategories(IEnumerable<string> raw)
    {
        _updatingCategories = true;
        try
        {
            var prev = SelectedCategory;
            var distinct = raw.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
            Categories.Clear(); Categories.Add(AllCategoriesLabel);
            foreach (var c in distinct) Categories.Add(c);
            SelectedCategory = Categories.FirstOrDefault(c => c.Equals(prev, StringComparison.OrdinalIgnoreCase)) ?? AllCategoriesLabel;
        }
        finally { _updatingCategories = false; }
    }

    public void ToggleSelection(Guid id)
    {
        var selected = _selectedIds.Add(id);
        if (!selected) _selectedIds.Remove(id);
        if (_cards.TryGetValue(id, out var c)) c.IsSelected = selected;
        RaiseSelection();
    }

    public void SelectAllVisible()
    {
        foreach (var c in Templates) { _selectedIds.Add(c.Id); c.IsSelected = true; }
        RaiseSelection();
    }

    public void ClearSelection()
    {
        _selectedIds.Clear();
        foreach (var c in _cards.Values) c.IsSelected = false;
        RaiseSelection();
    }

    public string GetBatchExportSuggestedName() => _selectedIds.Count == 1
        ? $"{_all.FirstOrDefault(t => _selectedIds.Contains(t.Id))?.Name ?? "template"}-template"
        : $"templates-batch-{_selectedIds.Count}";

    private List<TierTemplate> GetOrderedSelectedTemplates()
    {
        var list = Templates.Where(c => _selectedIds.Contains(c.Id) && c.TemplateModel is not null).Select(c => c.TemplateModel!).ToList();
        var seen = new HashSet<Guid>(list.Select(t => t.Id));
        foreach (var t in _all) if (_selectedIds.Contains(t.Id) && seen.Add(t.Id)) list.Add(t);
        return list;
    }

    private void RaiseSelection()
    {
        foreach (var p in new[] { nameof(SelectedCount), nameof(HasSelection), nameof(ShowSelectButton), nameof(SelectionSummaryText) })
            OnPropertyChanged(p);
    }

    private void ApplyFilter()
    {
        var sort = SelectedSortIndex is >= 0 and <= 4 ? (TemplateSortOrder)SelectedSortIndex : TemplateSortOrder.RecentlyUpdated;
        var cat = SelectedCategory == AllCategoriesLabel ? null : SelectedCategory;
        Templates.Clear();
        foreach (var t in LibraryQuery.FilterAndSortTemplates(_all, SearchQuery, sort, cat))
        {
            if (!_cards.TryGetValue(t.Id, out var c) || c.TemplateModel != t)
            { c = LibraryCardViewModel.FromTemplate(t); _cards[t.Id] = c; _ = c.LoadIconAsync(_services); }
            c.IsSelected = _selectedIds.Contains(t.Id);
            Templates.Add(c);
        }
        OnPropertyChanged(nameof(HasSearchFilter));
        OnPropertyChanged(nameof(ShowNoSearchMatches));
        RaiseSelection();
        CardsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task LoadAsync()
    {
        _all = (await _services.TemplateRepository.ListAsync()).ToList();
        _cards.Clear();
        _selectedIds.IntersectWith(_all.Select(t => t.Id));
        RefreshCategories(_all.Select(t => t.Category));
        var tasks = _all.Select(t => { var c = LibraryCardViewModel.FromTemplate(t); _cards[t.Id] = c; return c.LoadIconAsync(_services); }).ToList();
        IsEmpty = _all.Count == 0;
        if (IsEmpty) IsSelectionMode = false;
        ApplyFilter();
        await Task.WhenAll(tasks);
    }

    public async Task SaveAsync(TierTemplate t) { await _services.TemplateRepository.SaveAsync(t); await LoadAsync(); _services.Notify("Template saved", $"Saved \"{t.Name}\".", InfoBarSeverity.Success); }
    public async Task DuplicateAsync(TierTemplate t) { var c = t.DeepClone(true); c.Name = $"{t.Name} (Copy)"; await SaveAsync(c); }
    public async Task DeleteAsync(TierTemplate t) { await _services.TemplateRepository.DeleteAsync(t.Id); await LoadAsync(); _services.Notify("Template deleted", $"Removed \"{t.Name}\".", InfoBarSeverity.Informational); }
    public async Task RestoreBuiltInAsync() { var n = await _services.TemplateRepository.RestoreSeedTemplatesAsync(); await LoadAsync(); _services.Notify("Built-in templates", n > 0 ? $"Restored {n} template(s)." : "All built-in templates are present.", InfoBarSeverity.Success); }
    public async Task ExportAsync(TierTemplate t, string zipPath) { await _services.BundleService.ExportTemplateAsync(t, zipPath); _services.Notify("Template exported", $"Saved bundle to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success); }

    public async Task DuplicateSelectedAsync()
    {
        var tpls = GetOrderedSelectedTemplates();
        if (tpls.Count == 0) return;
        foreach (var t in tpls)
        {
            var copy = t.DeepClone(true);
            copy.Name = $"{t.Name} (Copy)";
            await _services.TemplateRepository.SaveAsync(copy);
        }
        IsSelectionMode = false;
        await LoadAsync();
        _services.Notify("Templates duplicated", $"Created {tpls.Count} duplicate template(s).", InfoBarSeverity.Success);
    }

    public async Task DeleteSelectedAsync()
    {
        var ids = GetOrderedSelectedTemplates().Select(t => t.Id).ToList();
        if (ids.Count == 0) return;
        foreach (var id in ids) await _services.TemplateRepository.DeleteAsync(id);
        IsSelectionMode = false;
        await LoadAsync();
        _services.Notify("Templates deleted", $"Removed {ids.Count} template(s).", InfoBarSeverity.Informational);
    }

    public async Task ExportSelectedAsync(string zipPath)
    {
        var tpls = GetOrderedSelectedTemplates();
        if (tpls.Count == 0) return;
        if (tpls.Count == 1) await _services.BundleService.ExportTemplateAsync(tpls[0], zipPath);
        else await _services.BundleService.ExportBatchAsync(null, tpls, zipPath);
        IsSelectionMode = false;
        _services.Notify("Export complete", $"Exported {tpls.Count} template(s) to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success);
    }

    public async Task ImportBundleAsync(string zipPath)
    {
        try
        {
            var res = await _services.BundleService.ImportBundleAsync(zipPath);
            if (res.Kind == BundleKind.Template && res.Template is { } t) { await SaveAsync(t); }
            else if (res.Kind == BundleKind.TierList && res.TierList is { } d) { await _services.TierListRepository.SaveAsync(d); _services.Notify("Tier list imported", $"Imported \"{d.Title}\". Open Lists to view it.", InfoBarSeverity.Success); }
            else if (res.Kind == BundleKind.Batch)
            {
                foreach (var tpl in res.Templates) await _services.TemplateRepository.SaveAsync(tpl);
                foreach (var doc in res.TierLists) await _services.TierListRepository.SaveAsync(doc);
                if (res.Templates.Count > 0) await LoadAsync();
                _services.Notify("Batch import complete", $"Imported {res.Templates.Count} template(s), {res.TierLists.Count} list(s), and {res.ImportedAssetCount} asset(s).", InfoBarSeverity.Success);
            }
        }
        catch (Exception ex) { _services.Notify("Import failed", ex.Message, InfoBarSeverity.Error); }
    }
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private bool _loading;

    public string ConfigFilePath => _services.ConfigService.ConfigFilePath;
    public string AppVersionText { get; } = ResolveAppVersion();
    [ObservableProperty] public partial string EffectiveDataDirectory { get; set; } = "";
    [ObservableProperty] public partial int SelectedThemeIndex { get; set; }
    [ObservableProperty] public partial int SelectedTileSizeIndex { get; set; } = 1;
    [ObservableProperty] public partial bool ShowItemLabels { get; set; } = true;
    [ObservableProperty] public partial double TierLabelWidth { get; set; } = 96;
    [ObservableProperty] public partial bool ConfirmDelete { get; set; } = true;
    [ObservableProperty] public partial bool OpenLastListOnStartup { get; set; } = true;
    [ObservableProperty] public partial bool IncludeTitleInPngExport { get; set; }
    [ObservableProperty] public partial bool HasStartMenuShortcut { get; set; }
    [ObservableProperty] public partial bool IsUpdating { get; set; }
    [ObservableProperty] public partial GitHubReleaseInfo? AvailableUpdate { get; set; }
    [ObservableProperty] public partial string UpdateStatusText { get; set; } = "";
    [ObservableProperty] public partial string ConfigWarning { get; set; } = "";
    [ObservableProperty] public partial string StorageStatsText { get; set; } = "";

    public string StartMenuShortcutButtonText => HasStartMenuShortcut ? "Remove from Start Menu" : "Add to Start Menu";
    public string StartMenuShortcutStatusText => HasStartMenuShortcut ? "Installed in Start Menu" : "Not installed in Start Menu";
    public bool CanCheckForUpdate => !IsUpdating;
    public bool HasUpdateStatus => !string.IsNullOrWhiteSpace(UpdateStatusText);
    public string UpdateButtonText => IsUpdating
        ? (AvailableUpdate is not null ? "Updating..." : "Checking...")
        : (AvailableUpdate is not null ? "Update" : "Check for updates");

    partial void OnHasStartMenuShortcutChanged(bool value)
    {
        OnPropertyChanged(nameof(StartMenuShortcutButtonText));
        OnPropertyChanged(nameof(StartMenuShortcutStatusText));
    }

    partial void OnAvailableUpdateChanged(GitHubReleaseInfo? value) => OnPropertyChanged(nameof(UpdateButtonText));

    partial void OnIsUpdatingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCheckForUpdate));
        OnPropertyChanged(nameof(UpdateButtonText));
    }

    partial void OnUpdateStatusTextChanged(string value) => OnPropertyChanged(nameof(HasUpdateStatus));

    public SettingsViewModel(AppServices services) { _services = services; LoadFromConfig(); }

    public void LoadFromConfig()
    {
        _loading = true;
        try
        {
            var c = _services.Config;
            EffectiveDataDirectory = _services.DataDirectory; ConfirmDelete = c.General.ConfirmDelete;
            OpenLastListOnStartup = c.General.OpenLastListOnStartup; IncludeTitleInPngExport = c.General.IncludeTitleInPngExport; ShowItemLabels = c.Appearance.ShowItemLabels;
            TierLabelWidth = c.Appearance.TierLabelWidth; ConfigWarning = _services.LastConfigWarning ?? "";
            SelectedThemeIndex = c.Appearance.Theme switch { "light" => 1, "dark" => 2, _ => 0 };
            SelectedTileSizeIndex = (int)c.GetTileSizeEnum();
            HasStartMenuShortcut = _services.StartMenuShortcut.Exists();
            AvailableUpdate = _services.AvailableUpdate;
            if (AvailableUpdate is { } avail && string.IsNullOrWhiteSpace(UpdateStatusText))
                UpdateStatusText = $"Update available: {avail.VersionText}";
            RefreshStats();
        }
        finally { _loading = false; }
    }

    private void RefreshStats()
    {
        var recs = _services.AssetStore.ListAllRecords();
        StorageStatsText = $"{recs.Count} managed asset(s) · {recs.Sum(r => r.SizeBytes) / (1024.0 * 1024.0):F2} MB";
    }

    partial void OnSelectedThemeIndexChanged(int value) => Save();
    partial void OnSelectedTileSizeIndexChanged(int value) => Save();
    partial void OnShowItemLabelsChanged(bool value) => Save();
    partial void OnTierLabelWidthChanged(double value) => Save();
    partial void OnConfirmDeleteChanged(bool value) => Save();
    partial void OnOpenLastListOnStartupChanged(bool value) => Save();
    partial void OnIncludeTitleInPngExportChanged(bool value) => Save();

    private void Save()
    {
        if (_loading) return;
        var c = _services.Config;
        c.General.ConfirmDelete = ConfirmDelete; c.General.OpenLastListOnStartup = OpenLastListOnStartup; c.General.IncludeTitleInPngExport = IncludeTitleInPngExport;
        c.Appearance.ShowItemLabels = ShowItemLabels; c.Appearance.TierLabelWidth = (int)Math.Round(TierLabelWidth);
        c.Appearance.Theme = SelectedThemeIndex switch { 1 => "light", 2 => "dark", _ => "system" };
        c.SetTileSizeEnum((TileSize)Math.Clamp(SelectedTileSizeIndex, 0, 2));
        _services.SaveConfig();
    }

    public async Task ApplyDataDirAsync(string dir)
    {
        _services.Config.General.DataDir = dir.Trim();
        await _services.SaveConfigAndReloadStorageIfChangedAsync();
        EffectiveDataDirectory = _services.DataDirectory; ConfigWarning = ""; RefreshStats();
        _services.Notify("Data folder updated", EffectiveDataDirectory, InfoBarSeverity.Success);
    }

    public void OpenConfig() { if (!_services.ShellLauncher.OpenFile(ConfigFilePath, out var e) && e is not null) _services.Notify("Cannot open config.toml", e, InfoBarSeverity.Warning); }
    public void OpenDataFolder() { if (!_services.ShellLauncher.OpenFolder(_services.DataDirectory, out var e) && e is not null) _services.Notify("Cannot open data folder", e, InfoBarSeverity.Warning); }

    public void ToggleStartMenuShortcut()
    {
        if (_services.StartMenuShortcut.Exists())
        {
            var ok = _services.StartMenuShortcut.Remove(out var err);
            HasStartMenuShortcut = _services.StartMenuShortcut.Exists();
            if (ok) _services.Notify("Start Menu shortcut removed", "Removed ez-tierlist from the Start Menu.", InfoBarSeverity.Informational);
            else _services.Notify("Could not remove shortcut", err ?? "Unknown error.", InfoBarSeverity.Warning);
        }
        else
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                _services.Notify("Could not add shortcut", "Unable to locate the application executable.", InfoBarSeverity.Warning);
                return;
            }
            var workDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
            var ico = Path.Combine(workDir, "Assets", "AppIcon.ico");
            var iconPath = File.Exists(ico) ? ico : exePath;
            var ok = _services.StartMenuShortcut.Create(exePath, workDir, iconPath, "ez-tierlist", out var err);
            HasStartMenuShortcut = _services.StartMenuShortcut.Exists();
            if (ok) _services.Notify("Start Menu shortcut added", "Added ez-tierlist to the Start Menu.", InfoBarSeverity.Success);
            else _services.Notify("Could not add shortcut", err ?? "Unknown error.", InfoBarSeverity.Warning);
        }
    }

    public async Task ReloadConfigAsync()
    {
        await _services.ReloadConfigAsync(); LoadFromConfig();
        _services.Notify(_services.IsConfigFallback ? "config.toml warning" : "Settings reloaded", _services.LastConfigWarning ?? "Applied changes from config.toml.", _services.IsConfigFallback ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
    }

    public async Task CleanOrphansAsync()
    {
        var refs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in await _services.TierListRepository.GetAllAsync()) refs.UnionWith(l.GetReferencedAssetIds());
        foreach (var t in await _services.TemplateRepository.ListAsync()) refs.UnionWith(t.GetReferencedAssetIds());
        var (n, bytes) = await _services.AssetStore.CleanupOrphanedAssetsAsync(refs);
        RefreshStats();
        _services.Notify("Cleanup complete", n > 0 ? $"Removed {n} unused asset(s) ({bytes / (1024.0 * 1024.0):F2} MB reclaimed)." : "No unused assets found.", InfoBarSeverity.Success);
    }

    public async Task<GitHubReleaseInfo?> CheckForUpdateAsync()
    {
        IsUpdating = true;
        UpdateStatusText = "Checking GitHub for the latest release...";
        try
        {
            var latest = await _services.ReleaseUpdater.GetLatestReleaseAsync();
            if (!GitHubReleaseUpdater.IsNewerVersion(AppVersionText, latest.VersionText))
            {
                AvailableUpdate = _services.AvailableUpdate = null;
                UpdateStatusText = $"You're on the latest version ({AppVersionText}).";
                _services.Notify("Up to date", $"You are already running {AppVersionText}.", InfoBarSeverity.Informational);
                return null;
            }
            AvailableUpdate = _services.AvailableUpdate = latest;
            UpdateStatusText = $"Update available: {latest.VersionText}";
            return latest;
        }
        catch (Exception ex)
        {
            UpdateStatusText = "";
            _services.Notify("Update check failed", ex.Message, InfoBarSeverity.Warning);
            return null;
        }
        finally { IsUpdating = false; }
    }

    public async Task<bool> ApplyUpdateAsync(GitHubReleaseInfo release)
    {
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            _services.Notify("Update failed", "Unable to locate the running executable.", InfoBarSeverity.Error);
            return false;
        }

        IsUpdating = true;
        try
        {
            var progress = new Progress<string>(msg => UpdateStatusText = msg);
            var scriptPath = await _services.ReleaseUpdater.DownloadAndStageReleaseAsync(release, exePath, progress);
            UpdateStatusText = "Restarting to finish update...";
            GitHubReleaseUpdater.LaunchApplyScript(scriptPath);
            return true;
        }
        catch (Exception ex)
        {
            IsUpdating = false;
            UpdateStatusText = AvailableUpdate is { } avail ? $"Update available: {avail.VersionText}" : "";
            _services.Notify("Update failed", ex.Message, InfoBarSeverity.Error);
            return false;
        }
    }

    private static string ResolveAppVersion()
    {
        var asm = typeof(SettingsViewModel).Assembly;
        var raw = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            var clean = raw.Split('+')[0].Trim();
            if (clean.Length > 0) return clean.StartsWith('v') || clean.StartsWith('V') ? $"v{clean[1..]}" : $"v{clean}";
        }
        var ver = asm.GetName().Version;
        return ver is not null ? $"v{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}" : "v1.0.0";
    }
}
