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
        UnhandledException += (_, e) => LogCrash("Xaml.UnhandledException", e.Exception, e.Message);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("AppDomain.UnhandledException", e.ExceptionObject as Exception, e.ExceptionObject?.ToString());
        TaskScheduler.UnobservedTaskException += (_, e) => LogCrash("TaskScheduler.UnobservedTaskException", e.Exception);
    }

    private static void LogCrash(string source, Exception? ex, string? message = null)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ez-tierlist");
            Directory.CreateDirectory(dir);
            var logPath = Path.Combine(dir, "crash.log");
            var hr = ex is not null ? $" (0x{ex.HResult:X8})" : "";
            var entry = $"[{DateTimeOffset.Now:O}] {source}{hr}: {message ?? ex?.Message}\n{ex}\n---\n";
            File.AppendAllText(logPath, entry);
        }
        catch { }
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
