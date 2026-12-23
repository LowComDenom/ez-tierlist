using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EzTierList.App.Services;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.ViewModels;

public sealed partial class TierListCardViewModel : ObservableObject
{
    public TierListSummary Summary { get; }
    public Guid Id => Summary.Id;
    public string Title => Summary.Title;
    public string Description => Summary.Description;
    public IReadOnlyList<TierDefinition> TiersPreview => Summary.TiersPreview;
    public TierListLayout Layout => Summary.Layout;
    public string LayoutBadge => LayoutMetadata.GetShortBadge(Summary.Layout);
    public string MetaText =>
        LayoutMetadata.UsesTierRows(Summary.Layout) || Summary.Layout == TierListLayout.AlignmentChart
            ? $"{Summary.TierCount} tiers · {Summary.ItemCount} item(s)"
            : $"{Summary.ItemCount} item(s)";
    public string UpdatedText => $"Updated {Summary.UpdatedAtUtc.LocalDateTime:MMM d, yyyy}";

    [ObservableProperty]
    public partial ImageSource? IconImage { get; set; }

    public bool HasIcon => IconImage is not null;

    partial void OnIconImageChanged(ImageSource? value) => OnPropertyChanged(nameof(HasIcon));

    public TierListCardViewModel(TierListSummary summary)
    {
        Summary = summary;
    }

    public async Task LoadIconAsync(AppServices services)
    {
        if (string.IsNullOrWhiteSpace(Summary.IconAssetId))
        {
            IconImage = null;
            return;
        }

        IconImage = await services.AssetVisuals.GetThumbnailAsync(Summary.IconAssetId);
    }
}

public sealed partial class ListsWorkspaceViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Dictionary<Guid, TierListCardViewModel> _cardsById = [];

    public ObservableCollection<TierListSummary> Lists { get; } = [];
    public ObservableCollection<TierListCardViewModel> ListCards { get; } = [];
    public TierListEditorViewModel Editor { get; }

    [ObservableProperty]
    public partial TierListSummary? SelectedSummary { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    [ObservableProperty]
    public partial bool IsGridView { get; set; }

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SelectedSortIndex { get; set; }

    public bool HasSearchFilter => !string.IsNullOrWhiteSpace(SearchQuery);
    public bool ShowGridView => !IsEmpty && IsGridView;
    public bool ShowNoSearchMatches => ShowGridView && ListCards.Count == 0 && HasSearchFilter;
    public bool ShowEditorView => !IsEmpty && !IsGridView && Editor.HasDocument;
    public bool CanSwitchToEditor => !IsEmpty && Editor.HasDocument;
    public string GridHeaderText =>
        HasSearchFilter
            ? $"All Lists ({ListCards.Count} of {Lists.Count})"
            : $"All Lists ({Lists.Count})";

    public ListsWorkspaceViewModel(AppServices services)
    {
        _services = services;
        Editor = new TierListEditorViewModel(services);
        Editor.DocumentSaved += OnEditorDocumentSaved;
        Editor.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(TierListEditorViewModel.HasDocument))
            {
                RaiseViewModeProperties();
            }
        };
    }

    partial void OnIsEmptyChanged(bool value) => RaiseViewModeProperties();
    partial void OnIsGridViewChanged(bool value) => RaiseViewModeProperties();
    partial void OnSearchQueryChanged(string value) => ApplyFilterAndSort();
    partial void OnSelectedSortIndexChanged(int value) => ApplyFilterAndSort();

    public void ClearSearch() => SearchQuery = string.Empty;

    private void RaiseViewModeProperties()
    {
        OnPropertyChanged(nameof(HasSearchFilter));
        OnPropertyChanged(nameof(ShowGridView));
        OnPropertyChanged(nameof(ShowNoSearchMatches));
        OnPropertyChanged(nameof(ShowEditorView));
        OnPropertyChanged(nameof(CanSwitchToEditor));
        OnPropertyChanged(nameof(GridHeaderText));
    }

    private void ApplyFilterAndSort()
    {
        var sort = SelectedSortIndex is >= 0 and <= 4
            ? (ListSortOrder)SelectedSortIndex
            : ListSortOrder.RecentlyUpdated;

        var ordered = LibraryQuery.FilterAndSortLists(Lists, SearchQuery, sort);

        ListCards.Clear();
        foreach (var summary in ordered)
        {
            if (!_cardsById.TryGetValue(summary.Id, out var card) || card.Summary != summary)
            {
                card = new TierListCardViewModel(summary);
                _cardsById[summary.Id] = card;
                _ = card.LoadIconAsync(_services);
            }

            ListCards.Add(card);
        }

        RaiseViewModeProperties();
    }

    public async Task LoadLibraryAsync(Guid? preferredListId = null, bool preserveCurrentSelection = false)
    {
        var summaries = await _services.TierListRepository.ListSummariesAsync();
        Lists.Clear();
        _cardsById.Clear();
        var iconTasks = new List<Task>();
        foreach (var s in summaries)
        {
            Lists.Add(s);
            var card = new TierListCardViewModel(s);
            _cardsById[s.Id] = card;
            iconTasks.Add(card.LoadIconAsync(_services));
        }

        IsEmpty = Lists.Count == 0;
        ApplyFilterAndSort();
        _ = Task.WhenAll(iconTasks);

        if (IsEmpty)
        {
            SelectedSummary = null;
            Editor.Clear();
            return;
        }

        if (preserveCurrentSelection && Editor.Document is not null && Lists.Any(s => s.Id == Editor.Document.Id))
        {
            SelectedSummary = Lists.FirstOrDefault(s => s.Id == Editor.Document.Id);
            return;
        }

        Guid? targetId = preferredListId;
        if (!targetId.HasValue &&
            _services.Config.General.OpenLastListOnStartup &&
            Guid.TryParse(_services.Config.General.LastOpenedListId, out var lastId))
        {
            targetId = lastId;
        }

        var selected = targetId.HasValue
            ? Lists.FirstOrDefault(s => s.Id == targetId.Value)
            : Lists.FirstOrDefault();

        selected ??= Lists.FirstOrDefault();

        if (selected is not null)
        {
            await OpenListAsync(selected.Id);
        }
    }

    public async Task OpenListAsync(Guid id)
    {
        var doc = await _services.TierListRepository.GetAsync(id);
        if (doc is null)
        {
            return;
        }

        SelectedSummary = Lists.FirstOrDefault(s => s.Id == id) ?? doc.ToSummary();
        await Editor.LoadDocumentAsync(doc);

        _services.Config.General.LastOpenedListId = id.ToString("D");
        _services.SaveConfig();
        RaiseViewModeProperties();
    }

    public async Task OpenListAndShowEditorAsync(Guid id)
    {
        await OpenListAsync(id);
        IsGridView = false;
    }

    public async Task<TierListDocument> CreateBlankListAsync(
        string title,
        string? description = null,
        TierListLayout layout = TierListLayout.Classic)
    {
        var now = DateTimeOffset.UtcNow;
        var tiers = layout == TierListLayout.Classic
            ? _services.Config.DefaultTiers.Select(d => new TierRow
            {
                Id = Guid.NewGuid(),
                Name = d.Name,
                ColorHex = d.Color
            }).ToList()
            : layout is TierListLayout.Bracket or TierListLayout.Spectrum or TierListLayout.QuadrantChart
                ? []
                : TierListDocument.CreateDefaultTiersForLayout(layout);

        var doc = new TierListDocument
        {
            Title = string.IsNullOrWhiteSpace(title) ? "Untitled Tier List" : title.Trim(),
            Description = description?.Trim() ?? string.Empty,
            Layout = layout,
            LayoutOptions = new LayoutOptions(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Tiers = tiers
        };

        if (layout == TierListLayout.AlignmentChart)
        {
            doc.EnsureAlignmentDimensions();
        }

        await _services.TierListRepository.SaveAsync(doc);
        await LoadLibraryAsync(doc.Id);
        IsGridView = false;
        return doc;
    }

    public async Task<TierListDocument> CreateFromTemplateAsync(TierTemplate template, string title, string? description = null)
    {
        var doc = template.CreateTierList(title);
        if (!string.IsNullOrWhiteSpace(description))
        {
            doc.Description = description.Trim();
        }
        await _services.TierListRepository.SaveAsync(doc);
        await LoadLibraryAsync(doc.Id);
        IsGridView = false;
        return doc;
    }

    public async Task DuplicateCurrentListAsync()
    {
        if (Editor.Document is null)
        {
            return;
        }

        await Editor.SaveNowAsync();
        await DuplicateListByIdAsync(Editor.Document.Id);
    }

    public async Task DuplicateListByIdAsync(Guid id)
    {
        var source = await _services.TierListRepository.GetAsync(id);
        if (source is null)
        {
            return;
        }

        var copy = source.DeepClone();
        copy.Id = Guid.NewGuid();
        copy.Title = $"{copy.Title} (Copy)";
        copy.CreatedAtUtc = DateTimeOffset.UtcNow;
        copy.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await _services.TierListRepository.SaveAsync(copy);
        if (IsGridView)
        {
            await LoadLibraryAsync(preserveCurrentSelection: true);
        }
        else
        {
            await LoadLibraryAsync(copy.Id);
        }

        _services.Notify("List duplicated", $"Created \"{copy.Title}\".", InfoBarSeverity.Success);
    }

    public async Task DeleteCurrentListAsync()
    {
        if (Editor.Document is null)
        {
            return;
        }

        await DeleteListByIdAsync(Editor.Document.Id);
    }

    public async Task DeleteListByIdAsync(Guid id)
    {
        var summary = Lists.FirstOrDefault(s => s.Id == id);
        var title = summary?.Title ?? "Tier list";
        await _services.TierListRepository.DeleteAsync(id);

        if (IsGridView)
        {
            var preserve = Editor.Document is not null && Editor.Document.Id != id;
            await LoadLibraryAsync(preserveCurrentSelection: preserve);
        }
        else
        {
            await LoadLibraryAsync();
        }

        _services.Notify("List deleted", $"Removed \"{title}\".", InfoBarSeverity.Informational);
    }

    public async Task SaveCurrentAsTemplateAsync(string name, string? description, bool includeItems)
    {
        if (Editor.Document is null)
        {
            return;
        }

        await Editor.SaveNowAsync();
        var template = TierTemplate.FromTierList(Editor.Document, name, description, includeItems);
        await _services.TemplateRepository.SaveAsync(template);
        _services.Notify(
            "Template saved",
            includeItems
                ? $"Saved \"{template.Name}\" with {template.StarterItems.Count} starter item(s)."
                : $"Saved \"{template.Name}\" (tier structure only).",
            InfoBarSeverity.Success);
    }

    public async Task ExportCurrentAsync(string zipPath)
    {
        if (Editor.Document is null)
        {
            return;
        }

        await Editor.SaveNowAsync();
        await _services.BundleService.ExportTierListAsync(Editor.Document, zipPath);
        _services.Notify("Export complete", $"Saved bundle to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success);
    }

    public async Task ExportListByIdAsync(Guid id, string zipPath)
    {
        if (Editor.Document?.Id == id)
        {
            await Editor.SaveNowAsync();
        }

        var doc = await _services.TierListRepository.GetAsync(id);
        if (doc is null)
        {
            return;
        }

        await _services.BundleService.ExportTierListAsync(doc, zipPath);
        _services.Notify("Export complete", $"Saved bundle to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success);
    }

    public async Task<BundleImportResult?> ImportBundleAsync(string zipPath)
    {
        try
        {
            var result = await _services.BundleService.ImportBundleAsync(zipPath);
            if (result.Kind == BundleKind.TierList && result.TierList is not null)
            {
                await _services.TierListRepository.SaveAsync(result.TierList);
                await LoadLibraryAsync(result.TierList.Id);
                IsGridView = false;
                var msg = $"Imported tier list \"{result.TierList.Title}\" ({result.ImportedAssetCount} asset(s)).";
                if (result.Warnings.Count > 0)
                {
                    msg += $" {result.Warnings.Count} warning(s).";
                }
                _services.Notify("Import complete", msg, InfoBarSeverity.Success);
            }
            else if (result.Kind == BundleKind.Template && result.Template is not null)
            {
                await _services.TemplateRepository.SaveAsync(result.Template);
                _services.Notify(
                    "Template imported",
                    $"Imported template \"{result.Template.Name}\" ({result.ImportedAssetCount} asset(s)). Open Templates to use it.",
                    InfoBarSeverity.Success);
            }

            return result;
        }
        catch (Exception ex)
        {
            _services.Notify("Import failed", ex.Message, InfoBarSeverity.Error);
            return null;
        }
    }

    private void OnEditorDocumentSaved(object? sender, TierListSummary summary)
    {
        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        if (dispatcher is not null)
        {
            UpdateSummaryInCollection(summary);
        }
        else
        {
            // Invoked from debounced background save thread; marshal via App main window dispatcher if available.
            App.MainWindow?.DispatcherQueue.TryEnqueue(() => UpdateSummaryInCollection(summary));
        }
    }

    private void UpdateSummaryInCollection(TierListSummary summary)
    {
        var index = -1;
        for (var i = 0; i < Lists.Count; i++)
        {
            if (Lists[i].Id == summary.Id)
            {
                index = i;
                break;
            }
        }

        if (index >= 0)
        {
            Lists[index] = summary;
            if (SelectedSummary?.Id == summary.Id)
            {
                SelectedSummary = summary;
            }
        }
        else
        {
            Lists.Insert(0, summary);
            SelectedSummary = summary;
        }

        var card = new TierListCardViewModel(summary);
        _cardsById[summary.Id] = card;
        _ = card.LoadIconAsync(_services);

        IsEmpty = Lists.Count == 0;
        ApplyFilterAndSort();
    }
}
