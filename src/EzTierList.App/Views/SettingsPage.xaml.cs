using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; }

    public SettingsPage()
    {
        ViewModel = new SettingsViewModel(App.Services);
        InitializeComponent();
        Loaded += (_, _) => ViewModel.LoadFromConfig();
    }

    public bool HasWarning(string? warning) => !string.IsNullOrWhiteSpace(warning);

    private void OnOpenConfigClick(object sender, RoutedEventArgs e) => ViewModel.OpenConfigFile();

    private async void OnReloadConfigClick(object sender, RoutedEventArgs e) =>
        await ViewModel.ReloadConfigFromDiskAsync();

    private async void OnChangeDataDirClick(object sender, RoutedEventArgs e)
    {
        var folder = await App.Services.FilePicker.PickFolderAsync();
        if (folder is not null)
        {
            await ViewModel.ApplyDataDirAsync(folder.Path);
        }
    }

    private void OnOpenDataFolderClick(object sender, RoutedEventArgs e) => ViewModel.OpenDataFolder();

    private async void OnCleanAssetsClick(object sender, RoutedEventArgs e) =>
        await ViewModel.CleanOrphanedAssetsAsync();
}
