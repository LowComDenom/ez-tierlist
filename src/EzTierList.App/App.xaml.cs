namespace EzTierList.App;

public partial class App : Application {
    public static AppServices Services { get; } = new();
    public static MainWindow? MainWindow { get; private set; }

    public App() {
        InitializeComponent();
        UnhandledException += (_, e) => LogCrash("Xaml.UnhandledException", e.Exception, e.Message);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("AppDomain.UnhandledException", e.ExceptionObject as Exception, e.ExceptionObject?.ToString());
        TaskScheduler.UnobservedTaskException += (_, e) => LogCrash("TaskScheduler.UnobservedTaskException", e.Exception);
    }

    private static void LogCrash(string source, Exception? ex, string? msg = null) {
        try {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ez-tierlist");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), $"[{DateTimeOffset.Now:O}] {source}{(ex is not null ? $" (0x{ex.HResult:X8})" : "")}: {msg ?? ex?.Message}\n{ex}\n---\n");
        }
        catch { }
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args) {
        await Services.InitializeAsync();
        MainWindow = new MainWindow(Services);
        Services.FilePicker.AttachWindow(MainWindow);
        MainWindow.Activate();
        if (Services.IsConfigFallback && !string.IsNullOrWhiteSpace(Services.LastConfigWarning))
            Services.Notify("config.toml needs attention", Services.LastConfigWarning, InfoBarSeverity.Warning);
        await MainWindow.InitializeAsync();
        if (Services.Config.General.CheckForUpdatesOnStartup) _ = CheckForUpdatesOnStartupAsync();
    }

    private static async Task CheckForUpdatesOnStartupAsync() {
        try {
            var rel = await Services.ReleaseUpdater.GetLatestReleaseAsync();
            if (GitHubReleaseUpdater.IsNewerVersion(AppServices.AppVersion, rel.VersionText)) {
                Services.AvailableUpdate = rel;
                Services.Notify("Update available", $"EzTierList {rel.VersionText} is available. Open Settings to update.", InfoBarSeverity.Informational);
            }
        }
        catch { }
    }
}
