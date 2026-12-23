using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace EzTierList.App.Views;

public sealed partial class ListsWorkspacePage : Page
{
    private readonly GridView _cardsGrid = LibraryCardBuilder.CreateGrid();
    private bool _suppress;
    public ListsWorkspaceViewModel ViewModel { get; } = new(App.Services);

    public ListsWorkspacePage()
    {
        InitializeComponent();
        CardsHost.Children.Add(_cardsGrid);
        ViewModel.CardsChanged += (_, _) => RenderCards();
        Loaded += (_, _) => { App.Services.FocusModeChanged += OnFocusChanged; ApplyFocus(App.Services.IsFocusMode); };
        Unloaded += (_, _) => App.Services.FocusModeChanged -= OnFocusChanged;
    }

    private void OnFocusChanged(object? s, bool enabled) => ApplyFocus(enabled);
    private void ApplyFocus(bool enabled)
    {
        WorkspaceHeader.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        WorkspaceGrid.Padding = enabled ? new Thickness(8, 4, 8, 8) : new Thickness(20, 12, 20, 16);
    }

    private void RenderCards()
    {
        _cardsGrid.ItemsSource = ViewModel.ListCards.Select(c => LibraryCardBuilder.Build(c, 232,
            async x => await RunSafe(() => OpenAndShow(x.Id)),
            null,
            async x => await RunSafe(() => ViewModel.DuplicateByIdAsync(x.Id)),
            async x => { if (await App.Services.FilePicker.PickZipToSaveAsync(x.Title) is { } f) await ViewModel.ExportByIdAsync(x.Id, f.Path); },
            async x => { if (await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete tier list?", $"Remove \"{x.Title}\"? Unused assets can be cleaned up later in Settings.")) await RunSafe(() => ViewModel.DeleteByIdAsync(x.Id)); },
            ViewModel.IsSelectionMode,
            x => ViewModel.ToggleSelection(x.Id),
            async x => { if (await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete list & stored items?", $"Permanently delete \"{x.Title}\", all of its items, and their stored files from the data store? (Files still used by other lists or templates will be kept.)")) await RunSafe(() => ViewModel.DeleteByIdWithAssetsAsync(x.Id)); })).ToList();
    }

    private async Task OpenAndShow(Guid id) { await ViewModel.OpenListAsync(id); ViewModel.IsGridView = false; }
    private async Task RunSafe(Func<Task> action) { _suppress = true; try { await action(); } finally { _suppress = false; } }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var pid = e.Parameter is Guid id ? id : (Guid?)null;
        await RunSafe(async () => { await ViewModel.LoadLibraryAsync(pid); if (pid.HasValue) ViewModel.IsGridView = false; });
    }

    public Task OpenListAsync(Guid id) => RunSafe(async () => { await ViewModel.LoadLibraryAsync(id); ViewModel.IsGridView = false; });
    private async void OnShowAll(object s, RoutedEventArgs e) { App.Services.SetFocusMode(false); await ViewModel.Editor.SaveNowAsync(); await RunSafe(() => ViewModel.LoadLibraryAsync(preserveSelection: true)); ViewModel.IsGridView = true; }
    private void OnBackToEditor(object s, RoutedEventArgs e) => ViewModel.IsGridView = false;
    private void OnClearSearch(object s, RoutedEventArgs e) => ViewModel.ClearSearch();
    private void OnEnterSelect(object s, RoutedEventArgs e) => ViewModel.IsSelectionMode = true;
    private void OnExitSelect(object s, RoutedEventArgs e) => ViewModel.IsSelectionMode = false;
    private void OnSelectAll(object s, RoutedEventArgs e) => ViewModel.SelectAllVisible();
    private void OnClearSelection(object s, RoutedEventArgs e) => ViewModel.ClearSelection();
    private async void OnDuplicateSelected(object s, RoutedEventArgs e) => await RunSafe(() => ViewModel.DuplicateSelectedAsync());
    private async void OnExportSelected(object s, RoutedEventArgs e) { if (ViewModel.HasSelection && await App.Services.FilePicker.PickZipToSaveAsync(ViewModel.GetBatchExportSuggestedName()) is { } f) await RunSafe(() => ViewModel.ExportSelectedAsync(f.Path)); }
    private async void OnDeleteSelected(object s, RoutedEventArgs e) { if (ViewModel.HasSelection && await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete selected tier lists?", $"Remove {ViewModel.SelectedCount} selected tier list(s)? Unused assets can be cleaned up later in Settings.")) await RunSafe(() => ViewModel.DeleteSelectedAsync()); }

    private async void OnListSelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (_suppress || ListSwitcherCombo.SelectedItem is not TierListSummary sum || ViewModel.Editor.Document?.Id == sum.Id) return;
        await ViewModel.Editor.SaveNowAsync();
        await ViewModel.OpenListAsync(sum.Id);
    }

    private async void OnNew(object s, RoutedEventArgs e)
    {
        if (await Dialogs.ShowNewListAsync(XamlRoot, await App.Services.TemplateRepository.ListAsync()) is not { } r) return;
        await RunSafe(() => r.Template is not null ? ViewModel.CreateFromTemplateAsync(r.Template, r.Title, r.Description, r.Category) : ViewModel.CreateBlankListAsync(r.Title, r.Description, r.BlankLayout, r.Category));
    }

    private async void OnImport(object s, RoutedEventArgs e) { if (await App.Services.FilePicker.PickZipToOpenAsync() is { } f) await RunSafe(() => ViewModel.ImportBundleAsync(f.Path)); }
    private async void OnSaveAsTemplate(object? s, EventArgs e) { if (ViewModel.Editor.Document is { } d && await Dialogs.ShowSaveAsTemplateAsync(XamlRoot, d.Title, d.Description, d.Category, d.Items.Count) is { } r) await ViewModel.SaveAsTemplateAsync(r.Name, r.Description, r.IncludeItems, r.Category); }
    private async void OnExportCurrent(object? s, EventArgs e) { if (ViewModel.Editor.Document is { } d && await App.Services.FilePicker.PickZipToSaveAsync(d.Title) is { } f) await ViewModel.ExportByIdAsync(d.Id, f.Path); }
    private async void OnDuplicateCurrent(object? s, EventArgs e) { if (ViewModel.Editor.Document is { } d) await RunSafe(() => ViewModel.DuplicateByIdAsync(d.Id)); }
    private async void OnDeleteCurrent(object? s, EventArgs e) { if (ViewModel.Editor.Document is { } d && await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete tier list?", $"Remove \"{d.Title}\"?")) await RunSafe(() => ViewModel.DeleteByIdAsync(d.Id)); }
    private async void OnDeleteCurrentWithAssets(object? s, EventArgs e) { if (ViewModel.Editor.Document is { } d && await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete list & stored items?", $"Permanently delete \"{d.Title}\", all of its items, and their stored files from the data store? (Files still used by other lists or templates will be kept.)")) await RunSafe(() => ViewModel.DeleteByIdWithAssetsAsync(d.Id)); }
}
