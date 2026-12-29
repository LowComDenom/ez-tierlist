using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; } = new(App.Services);
    public SettingsPage() { InitializeComponent(); Loaded += (_, _) => ViewModel.LoadFromConfig(); }
    public bool HasWarning(string? w) => !string.IsNullOrWhiteSpace(w);
    private void OnOpenConfig(object s, RoutedEventArgs e) => ViewModel.OpenConfig();
    private async void OnReloadConfig(object s, RoutedEventArgs e) => await ViewModel.ReloadConfigAsync();
    private async void OnChangeDir(object s, RoutedEventArgs e) { if (await App.Services.FilePicker.PickFolderAsync() is { } f) await ViewModel.ApplyDataDirAsync(f.Path); }
    private void OnOpenDir(object s, RoutedEventArgs e) => ViewModel.OpenDataFolder();
    private void OnToggleStartMenuShortcut(object s, RoutedEventArgs e) => ViewModel.ToggleStartMenuShortcut();
    private async void OnClean(object s, RoutedEventArgs e) => await ViewModel.CleanOrphansAsync();
}
