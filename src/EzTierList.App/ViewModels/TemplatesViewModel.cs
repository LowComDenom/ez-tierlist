using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EzTierList.App.Services;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.ViewModels;

public sealed partial class TemplateCardViewModel : ObservableObject
{
    public TierTemplate Model { get; }
    public Guid Id => Model.Id;
    public string Name => Model.Name;
    public string Description => Model.Description;
    public IReadOnlyList<TierDefinition> Tiers => Model.Tiers;
    public TierListLayout Layout => Model.Layout;
    public string LayoutBadge => LayoutMetadata.GetShortBadge(Model.Layout);
    public string MetaText
    {
        get
        {
            var layoutInfo = Model.Layout switch
            {
                TierListLayout.Bracket => $"{Model.LayoutOptions.BracketSize}-team bracket",
                TierListLayout.Spectrum => $"{Model.LayoutOptions.SpectrumLeftLabel} ↔ {Model.LayoutOptions.SpectrumRightLabel}",
                TierListLayout.QuadrantChart => $"{Model.LayoutOptions.QuadrantTopLabel} / {Model.LayoutOptions.QuadrantBottomLabel}",
                TierListLayout.AlignmentChart => $"{Model.LayoutOptions.AlignmentRows.Count}×{Model.LayoutOptions.AlignmentColumns.Count} matrix",
                TierListLayout.Grid => $"{Model.Tiers.Count} buckets · {Model.LayoutOptions.GridColumns} cols",
                _ => $"{Model.Tiers.Count} tiers"
            };

            return Model.StarterItems.Count > 0
                ? $"{layoutInfo} · {Model.StarterItems.Count} starter item(s)"
                : layoutInfo;
        }
    }

    [ObservableProperty]
    public partial ImageSource? IconImage { get; set; }

    public bool HasIcon => IconImage is not null;

    partial void OnIconImageChanged(ImageSource? value) => OnPropertyChanged(nameof(HasIcon));

    public TemplateCardViewModel(TierTemplate model)
    {
        Model = model;
    }

    public async Task LoadIconAsync(AppServices services)
    {
        if (string.IsNullOrWhiteSpace(Model.IconAssetId))
        {
            IconImage = null;
            return;
        }

        IconImage = await services.AssetVisuals.GetThumbnailAsync(Model.IconAssetId);
    }
}

public sealed partial class TemplatesViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Dictionary<Guid, TemplateCardViewModel> _cardsById = [];
    private List<TierTemplate> _allTemplates = [];

    public ObservableCollection<TemplateCardViewModel> Templates { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SelectedSortIndex { get; set; }

    public bool HasSearchFilter => !string.IsNullOrWhiteSpace(SearchQuery);
    public bool ShowNoSearchMatches => !IsEmpty && Templates.Count == 0 && HasSearchFilter;

    public TemplatesViewModel(AppServices services)
    {
        _services = services;
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilterAndSort();
    partial void OnSelectedSortIndexChanged(int value) => ApplyFilterAndSort();
    partial void OnIsEmptyChanged(bool value) => OnPropertyChanged(nameof(ShowNoSearchMatches));

    public void ClearSearch() => SearchQuery = string.Empty;

    private void ApplyFilterAndSort()
    {
        var sort = SelectedSortIndex is >= 0 and <= 4
            ? (TemplateSortOrder)SelectedSortIndex
            : TemplateSortOrder.RecentlyUpdated;

        var ordered = LibraryQuery.FilterAndSortTemplates(_allTemplates, SearchQuery, sort);

        Templates.Clear();
        foreach (var t in ordered)
        {
            if (!_cardsById.TryGetValue(t.Id, out var card) || card.Model != t)
            {
                card = new TemplateCardViewModel(t);
                _cardsById[t.Id] = card;
                _ = card.LoadIconAsync(_services);
            }

            Templates.Add(card);
        }

        OnPropertyChanged(nameof(HasSearchFilter));
        OnPropertyChanged(nameof(ShowNoSearchMatches));
    }

    public async Task LoadAsync()
    {
        var items = await _services.TemplateRepository.ListAsync();
        _allTemplates = items.ToList();
        _cardsById.Clear();

        var iconTasks = new List<Task>();
        foreach (var t in _allTemplates)
        {
            var card = new TemplateCardViewModel(t);
            _cardsById[t.Id] = card;
            iconTasks.Add(card.LoadIconAsync(_services));
        }

        IsEmpty = _allTemplates.Count == 0;
        ApplyFilterAndSort();
        await Task.WhenAll(iconTasks);
    }

    public async Task SaveTemplateAsync(TierTemplate template)
    {
        await _services.TemplateRepository.SaveAsync(template);
        await LoadAsync();
        _services.Notify("Template saved", $"Saved \"{template.Name}\".", InfoBarSeverity.Success);
    }

    public async Task DuplicateTemplateAsync(TierTemplate template)
    {
        var copy = template.DeepClone(newId: true);
        copy.Name = $"{template.Name} (Copy)";
        await _services.TemplateRepository.SaveAsync(copy);
        await LoadAsync();
        _services.Notify("Template duplicated", $"Created \"{copy.Name}\".", InfoBarSeverity.Success);
    }

    public async Task DeleteTemplateAsync(TierTemplate template)
    {
        await _services.TemplateRepository.DeleteAsync(template.Id);
        await LoadAsync();
        _services.Notify("Template deleted", $"Removed \"{template.Name}\".", InfoBarSeverity.Informational);
    }

    public async Task RestoreBuiltInTemplatesAsync()
    {
        var count = await _services.TemplateRepository.RestoreSeedTemplatesAsync();
        await LoadAsync();
        _services.Notify(
            "Built-in templates",
            count > 0 ? $"Restored {count} built-in template(s)." : "All built-in templates are already present.",
            InfoBarSeverity.Success);
    }

    public async Task ExportTemplateAsync(TierTemplate template, string zipPath)
    {
        await _services.BundleService.ExportTemplateAsync(template, zipPath);
        _services.Notify("Template exported", $"Saved bundle to {Path.GetFileName(zipPath)}.", InfoBarSeverity.Success);
    }

    public async Task ImportBundleAsync(string zipPath)
    {
        try
        {
            var result = await _services.BundleService.ImportBundleAsync(zipPath);
            if (result.Kind == BundleKind.Template && result.Template is not null)
            {
                await _services.TemplateRepository.SaveAsync(result.Template);
                await LoadAsync();
                _services.Notify("Template imported", $"Imported \"{result.Template.Name}\".", InfoBarSeverity.Success);
            }
            else if (result.Kind == BundleKind.TierList && result.TierList is not null)
            {
                await _services.TierListRepository.SaveAsync(result.TierList);
                _services.Notify("Tier list imported", $"Imported tier list \"{result.TierList.Title}\". Open Lists to view it.", InfoBarSeverity.Success);
            }
        }
        catch (Exception ex)
        {
            _services.Notify("Import failed", ex.Message, InfoBarSeverity.Error);
        }
    }
}
