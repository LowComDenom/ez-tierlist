using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class TemplatesPage : Page
{
    private readonly GridView _cardsGrid = LibraryCardBuilder.CreateGrid();
    public TemplatesViewModel ViewModel { get; } = new(App.Services);

    public TemplatesPage()
    {
        InitializeComponent();
        CardsHost.Children.Add(_cardsGrid);
        ViewModel.CardsChanged += (_, _) => RenderCards();
        Loaded += async (_, _) => await ViewModel.LoadAsync();
    }

    private void RenderCards()
    {
        _cardsGrid.ItemsSource = ViewModel.Templates.Select(c => LibraryCardBuilder.Build(c, 224,
            async x => { if (x.TemplateModel is { } t && await Dialogs.ShowNewListAsync(XamlRoot, await App.Services.TemplateRepository.ListAsync(), t) is { } r && App.MainWindow is { } mw) await mw.OpenTemplateAsNewListAsync(t, r.Title, r.Description, r.Category); },
            async x => { if (x.TemplateModel is { } t && await Dialogs.ShowTemplateEditorAsync(XamlRoot, App.Services, t) is { } upd) await ViewModel.SaveAsync(upd); },
            async x => { if (x.TemplateModel is { } t) await ViewModel.DuplicateAsync(t); },
            async x => { if (x.TemplateModel is { } t && await App.Services.FilePicker.PickZipToSaveAsync($"{t.Name}-template") is { } f) await ViewModel.ExportAsync(t, f.Path); },
            async x => { if (x.TemplateModel is { } t && await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete template?", $"Remove \"{t.Name}\"?")) await ViewModel.DeleteAsync(t); },
            ViewModel.IsSelectionMode,
            x => ViewModel.ToggleSelection(x.Id))).ToList();
    }

    private async void OnNew(object s, RoutedEventArgs e) { if (await Dialogs.ShowTemplateEditorAsync(XamlRoot, App.Services) is { } t) await ViewModel.SaveAsync(t); }
    private async void OnImport(object s, RoutedEventArgs e) { if (await App.Services.FilePicker.PickZipToOpenAsync() is { } f) await ViewModel.ImportBundleAsync(f.Path); }
    private async void OnRestore(object s, RoutedEventArgs e) => await ViewModel.RestoreBuiltInAsync();
    private void OnClearSearch(object s, RoutedEventArgs e) => ViewModel.ClearSearch();
    private void OnEnterSelect(object s, RoutedEventArgs e) => ViewModel.IsSelectionMode = true;
    private void OnExitSelect(object s, RoutedEventArgs e) => ViewModel.IsSelectionMode = false;
    private void OnSelectAll(object s, RoutedEventArgs e) => ViewModel.SelectAllVisible();
    private void OnClearSelection(object s, RoutedEventArgs e) => ViewModel.ClearSelection();
    private async void OnDuplicateSelected(object s, RoutedEventArgs e) => await ViewModel.DuplicateSelectedAsync();
    private async void OnExportSelected(object s, RoutedEventArgs e) { if (ViewModel.HasSelection && await App.Services.FilePicker.PickZipToSaveAsync(ViewModel.GetBatchExportSuggestedName()) is { } f) await ViewModel.ExportSelectedAsync(f.Path); }
    private async void OnDeleteSelected(object s, RoutedEventArgs e) { if (ViewModel.HasSelection && await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete selected templates?", $"Remove {ViewModel.SelectedCount} selected template(s)?")) await ViewModel.DeleteSelectedAsync(); }
}
