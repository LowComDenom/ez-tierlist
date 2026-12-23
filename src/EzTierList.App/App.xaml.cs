using EzTierList.App.Services;
using EzTierList.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App;

public partial class App : Application
{
    public static AppServices Services { get; } = new();
    public static MainWindow? MainWindow { get; private set; }

    public App()
    {
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        await Services.InitializeAsync();

        MainWindow = new MainWindow(Services);
        Services.FilePicker.AttachWindow(MainWindow);
        MainWindow.Activate();

        if (Services.IsConfigFallback && !string.IsNullOrWhiteSpace(Services.LastConfigWarning))
        {
            Services.Notify("config.toml needs attention", Services.LastConfigWarning, InfoBarSeverity.Warning);
        }

        await MainWindow.InitializeAsync();
    }
}
