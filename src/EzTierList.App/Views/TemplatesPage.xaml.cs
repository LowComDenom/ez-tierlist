using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class TemplatesPage : Page
{
    public TemplatesViewModel ViewModel { get; }

    public TemplatesPage()
    {
        ViewModel = new TemplatesViewModel(App.Services);
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadAsync();
    }

    private async void OnNewTemplateClick(object sender, RoutedEventArgs e)
    {
        var dialog = new TemplateEditorDialog(App.Services) { XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.SaveTemplateAsync(dialog.ResultTemplate);
        }
    }

    private async void OnUseTemplateClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierTemplate template })
        {
            return;
        }

        var templates = await App.Services.TemplateRepository.ListAsync();
        var dialog = new NewTierListDialog(templates, template) { XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && App.MainWindow is not null)
        {
            await App.MainWindow.OpenTemplateAsNewListAsync(template, dialog.ListTitle, dialog.ListDescription);
        }
    }

    private async void OnEditTemplateClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierTemplate template })
        {
            return;
        }

        var dialog = new TemplateEditorDialog(App.Services, template) { XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.SaveTemplateAsync(dialog.ResultTemplate);
        }
    }

    private async void OnDuplicateTemplateClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TierTemplate template })
        {
            await ViewModel.DuplicateTemplateAsync(template);
        }
    }

    private async void OnExportTemplateClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierTemplate template })
        {
            return;
        }

        var file = await App.Services.FilePicker.PickZipToSaveAsync($"{template.Name}-template");
        if (file is not null)
        {
            await ViewModel.ExportTemplateAsync(template, file.Path);
        }
    }

    private async void OnDeleteTemplateClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierTemplate template })
        {
            return;
        }

        if (App.Services.Config.General.ConfirmDelete)
        {
            var confirm = new ContentDialog
            {
                Title = "Delete template?",
                Content = $"Remove \"{template.Name}\" from your template library?",
                PrimaryButtonText = "Delete",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };
            App.Services.ApplyTheme(confirm);
            if (await confirm.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }
        }

        await ViewModel.DeleteTemplateAsync(template);
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        var file = await App.Services.FilePicker.PickZipToOpenAsync();
        if (file is not null)
        {
            await ViewModel.ImportBundleAsync(file.Path);
        }
    }

    private async void OnRestoreBuiltInClick(object sender, RoutedEventArgs e) =>
        await ViewModel.RestoreBuiltInTemplatesAsync();

    private void OnClearSearchClick(object sender, RoutedEventArgs e) => ViewModel.ClearSearch();
}
