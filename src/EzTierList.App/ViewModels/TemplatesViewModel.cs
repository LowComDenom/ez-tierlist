using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EzTierList.App.Services;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.ViewModels;

public sealed partial class TemplateCardViewModel : ObservableObject
{
    public TierTemplate Model { get; }
    public Guid Id => Model.Id;
    public string Name => Model.Name;
    public string Description => Model.Description;
    public IReadOnlyList<TierDefinition> Tiers => Model.Tiers;
    public string MetaText =>
        Model.StarterItems.Count > 0
            ? $"{Model.Tiers.Count} tiers · {Model.StarterItems.Count} starter item(s)"
            : $"{Model.Tiers.Count} tiers · Structure only";

    public TemplateCardViewModel(TierTemplate model)
    {
        Model = model;
    }
}

public sealed partial class TemplatesViewModel : ObservableObject
{
    private readonly AppServices _services;

    public ObservableCollection<TemplateCardViewModel> Templates { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    public TemplatesViewModel(AppServices services)
    {
        _services = services;
    }

    public async Task LoadAsync()
    {
        var items = await _services.TemplateRepository.ListAsync();
        Templates.Clear();
        foreach (var t in items)
        {
            Templates.Add(new TemplateCardViewModel(t));
        }

        IsEmpty = Templates.Count == 0;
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
