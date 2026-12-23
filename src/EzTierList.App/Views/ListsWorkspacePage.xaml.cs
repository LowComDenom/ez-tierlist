using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace EzTierList.App.Views;

public sealed partial class ListsWorkspacePage : Page
{
    private bool _suppressSelectionChange;
    public ListsWorkspaceViewModel ViewModel { get; }

    public ListsWorkspacePage()
    {
        ViewModel = new ListsWorkspaceViewModel(App.Services);
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var preferredId = e.Parameter is Guid id ? id : (Guid?)null;
        _suppressSelectionChange = true;
        try
        {
            await ViewModel.LoadLibraryAsync(preferredId);
            if (preferredId.HasValue)
            {
                ViewModel.IsGridView = false;
            }
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    public async Task OpenListAsync(Guid listId)
    {
        _suppressSelectionChange = true;
        try
        {
            await ViewModel.LoadLibraryAsync(listId);
            ViewModel.IsGridView = false;
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    private async void OnShowAllListsClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.Editor.SaveNowAsync();
        await ViewModel.LoadLibraryAsync(preserveCurrentSelection: true);
        ViewModel.IsGridView = true;
    }

    private void OnBackToEditorClick(object sender, RoutedEventArgs e)
    {
        ViewModel.IsGridView = false;
    }

    private void OnClearSearchClick(object sender, RoutedEventArgs e) => ViewModel.ClearSearch();

    private async void OnListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionChange || ListSwitcherCombo.SelectedItem is not TierListSummary summary)
        {
            return;
        }

        if (ViewModel.Editor.Document?.Id == summary.Id)
        {
            return;
        }

        await ViewModel.Editor.SaveNowAsync();
        await ViewModel.OpenListAsync(summary.Id);
    }

    private async void OnOpenCardListClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierListSummary summary })
        {
            return;
        }

        _suppressSelectionChange = true;
        try
        {
            await ViewModel.OpenListAndShowEditorAsync(summary.Id);
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    private async void OnDuplicateCardListClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierListSummary summary })
        {
            return;
        }

        _suppressSelectionChange = true;
        try
        {
            await ViewModel.DuplicateListByIdAsync(summary.Id);
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    private async void OnExportCardListClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierListSummary summary })
        {
            return;
        }

        var file = await App.Services.FilePicker.PickZipToSaveAsync(summary.Title);
        if (file is not null)
        {
            await ViewModel.ExportListByIdAsync(summary.Id, file.Path);
        }
    }

    private async void OnDeleteCardListClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierListSummary summary })
        {
            return;
        }

        if (!await ConfirmDeleteAsync(summary.Title))
        {
            return;
        }

        _suppressSelectionChange = true;
        try
        {
            await ViewModel.DeleteListByIdAsync(summary.Id);
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    private async void OnNewListClick(object sender, RoutedEventArgs e)
    {
        var templates = await App.Services.TemplateRepository.ListAsync();
        var dialog = new NewTierListDialog(templates) { XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        _suppressSelectionChange = true;
        try
        {
            if (dialog.SelectedTemplate is not null)
            {
                await ViewModel.CreateFromTemplateAsync(dialog.SelectedTemplate, dialog.ListTitle, dialog.ListDescription);
            }
            else
            {
                await ViewModel.CreateBlankListAsync(dialog.ListTitle, dialog.ListDescription, dialog.SelectedBlankLayout);
            }
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        var file = await App.Services.FilePicker.PickZipToOpenAsync();
        if (file is null)
        {
            return;
        }

        _suppressSelectionChange = true;
        try
        {
            await ViewModel.ImportBundleAsync(file.Path);
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    private async void OnSaveAsTemplateRequested(object? sender, EventArgs e)
    {
        var doc = ViewModel.Editor.Document;
        if (doc is null)
        {
            return;
        }

        var dialog = new SaveAsTemplateDialog(doc.Title, doc.Description, doc.Items.Count) { XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.SaveCurrentAsTemplateAsync(
                dialog.TemplateName,
                dialog.TemplateDescription,
                dialog.IncludeItems);
        }
    }

    private async void OnExportRequested(object? sender, EventArgs e)
    {
        var doc = ViewModel.Editor.Document;
        if (doc is null)
        {
            return;
        }

        var file = await App.Services.FilePicker.PickZipToSaveAsync(doc.Title);
        if (file is not null)
        {
            await ViewModel.ExportCurrentAsync(file.Path);
        }
    }

    private async void OnDuplicateListRequested(object? sender, EventArgs e)
    {
        _suppressSelectionChange = true;
        try
        {
            await ViewModel.DuplicateCurrentListAsync();
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    private async void OnDeleteListRequested(object? sender, EventArgs e)
    {
        var doc = ViewModel.Editor.Document;
        if (doc is null)
        {
            return;
        }

        if (!await ConfirmDeleteAsync(doc.Title))
        {
            return;
        }

        _suppressSelectionChange = true;
        try
        {
            await ViewModel.DeleteCurrentListAsync();
        }
        finally
        {
            _suppressSelectionChange = false;
        }
    }

    private async Task<bool> ConfirmDeleteAsync(string title)
    {
        if (!App.Services.Config.General.ConfirmDelete)
        {
            return true;
        }

        var confirm = new ContentDialog
        {
            Title = "Delete tier list?",
            Content = $"Remove \"{title}\"? Unused assets can be cleaned up later in Settings.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        App.Services.ApplyTheme(confirm);

        return await confirm.ShowAsync() == ContentDialogResult.Primary;
    }
}
