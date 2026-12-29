using System.Diagnostics;
using EzTierList.Core.Config;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace EzTierList.App.Services;

public static class ColorHelperEx
{
    public static readonly string[] MinimalPalette =
        ["#E06C75", "#E59A6B", "#E5C07B", "#98C379", "#56B6C2", "#61AFEF", "#81A1C1", "#B48EAD", "#8A8F98", "#4C566A"];

    public static Color ParseHex(string? hex)
    {
        var fallback = Color.FromArgb(255, 138, 143, 152);
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var s = hex.Trim().AsSpan();
        if (s.StartsWith("#")) s = s[1..];
        try
        {
            if (s.Length == 6) return Color.FromArgb(255, Hex(s[..2]), Hex(s[2..4]), Hex(s[4..6]));
            if (s.Length == 8) return Color.FromArgb(Hex(s[..2]), Hex(s[2..4]), Hex(s[4..6]), Hex(s[6..8]));
        }
        catch { }
        return fallback;
        static byte Hex(ReadOnlySpan<char> p) => Convert.ToByte(p.ToString(), 16);
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    public static SolidColorBrush ToBrush(string? hex) => new(ParseHex(hex));

    public static SolidColorBrush GetContrastBrush(string? hex)
    {
        var c = ParseHex(hex);
        static double Ch(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        var lum = 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        return new(lum > 0.42 ? Color.FromArgb(255, 24, 24, 27) : Colors.White);
    }
}

public sealed class ShellLauncherService
{
    public bool OpenFile(string? path, out string? error) => Run(path, false, path, out error);
    public bool OpenFolder(string? path, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(path)) { error = "Folder path is empty."; return false; }
        Directory.CreateDirectory(path);
        return Run("explorer.exe", false, $"\"{path}\"", out error, checkExists: false);
    }
    public bool RevealInExplorer(string? path, out string? error) => Run("explorer.exe", true, $"/select,\"{path}\"", out error, checkPath: path);

    private static bool Run(string? target, bool isReveal, string? args, out string? error, bool checkExists = true, string? checkPath = null)
    {
        error = null;
        var check = checkPath ?? target;
        if (checkExists && (string.IsNullOrWhiteSpace(check) || !File.Exists(check))) { error = "The file could not be found on disk."; return false; }
        try
        {
            Process.Start(new ProcessStartInfo(target!) { Arguments = (isReveal || target == "explorer.exe") ? (args ?? "") : "", UseShellExecute = true });
            return true;
        }
        catch (Exception ex) { error = $"Could not open: {ex.Message}"; return false; }
    }
}

public sealed class FilePickerService
{
    private Window? _window;
    public void AttachWindow(Window window) => _window = window;
    private nint Hwnd => WindowNative.GetWindowHandle(_window ?? throw new InvalidOperationException("Window not attached."));

    private FileOpenPicker OpenPicker(PickerViewMode mode, PickerLocationId loc, params string[] exts)
    {
        var p = new FileOpenPicker { ViewMode = mode, SuggestedStartLocation = loc };
        foreach (var e in exts) p.FileTypeFilter.Add(e);
        InitializeWithWindow.Initialize(p, Hwnd);
        return p;
    }

    public async Task<IReadOnlyList<StorageFile>> PickFilesAsync() => await OpenPicker(PickerViewMode.Thumbnail, PickerLocationId.PicturesLibrary, "*").PickMultipleFilesAsync() ?? [];
    public async Task<StorageFile?> PickSingleFileAsync() => await OpenPicker(PickerViewMode.List, PickerLocationId.DocumentsLibrary, "*").PickSingleFileAsync();
    public async Task<StorageFile?> PickImageAsync() => await OpenPicker(PickerViewMode.Thumbnail, PickerLocationId.PicturesLibrary, ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".ico").PickSingleFileAsync();
    public async Task<StorageFile?> PickZipToOpenAsync() => await OpenPicker(PickerViewMode.List, PickerLocationId.Downloads, ".zip").PickSingleFileAsync();

    public Task<StorageFile?> PickZipToSaveAsync(string name) => PickSaveAsync(name, "tier-list", "Tier List Bundle (ZIP)", ".zip");
    public Task<StorageFile?> PickPngToSaveAsync(string name) => PickSaveAsync(name, "tier-list", "PNG Image", ".png");

    private async Task<StorageFile?> PickSaveAsync(string name, string fallback, string label, string ext)
    {
        var inv = Path.GetInvalidFileNameChars();
        var safe = new string((name ?? "").Trim().Select(c => inv.Contains(c) ? '-' : c).ToArray());
        var p = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, SuggestedFileName = string.IsNullOrWhiteSpace(safe) ? fallback : safe };
        p.FileTypeChoices.Add(label, [ext]);
        InitializeWithWindow.Initialize(p, Hwnd);
        return await p.PickSaveFileAsync();
    }

    public async Task<StorageFolder?> PickFolderAsync()
    {
        var p = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        p.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(p, Hwnd);
        return await p.PickSingleFolderAsync();
    }
}

public sealed class AssetVisualService(AssetStore store)
{
    private readonly Dictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _ratios = new(StringComparer.OrdinalIgnoreCase);
    private AssetStore _store = store;

    public void UpdateAssetStore(AssetStore store) { _store = store; _cache.Clear(); _ratios.Clear(); }
    public void Evict(IEnumerable<string> assetIds) { foreach (var id in assetIds) { _cache.Remove(id); _ratios.Remove(id); } }

    public double? GetNaturalAspectRatio(string? assetId) =>
        !string.IsNullOrWhiteSpace(assetId) && _ratios.TryGetValue(assetId, out var r) ? r : null;

    public async Task<ImageSource?> GetThumbnailAsync(string? assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId)) return null;
        if (_cache.TryGetValue(assetId, out var cached)) return cached;
        if (_store.TryGetRecord(assetId) is not { } rec || _store.GetAssetFilePath(assetId) is not { } path) return null;
        try
        {
            var bmp = new BitmapImage();
            if (rec.Kind == AssetKind.Image)
            {
                bmp.DecodePixelWidth = 400;
                using var ms = new MemoryStream(await File.ReadAllBytesAsync(path));
                using var ras = ms.AsRandomAccessStream();
                await bmp.SetSourceAsync(ras);
            }
            else
            {
                using var thumb = await (await StorageFile.GetFileFromPathAsync(path)).GetThumbnailAsync(ThumbnailMode.SingleItem, 192, ThumbnailOptions.ResizeThumbnail);
                if (thumb is null) return null;
                await bmp.SetSourceAsync(thumb);
            }
            if (bmp.PixelWidth > 0 && bmp.PixelHeight > 0) _ratios[assetId] = (double)bmp.PixelWidth / bmp.PixelHeight;
            return _cache[assetId] = bmp;
        }
        catch { return null; }
    }
}

public sealed class AppServices
{
    public TomlConfigService ConfigService { get; } = new();
    public AppConfig Config { get; private set; } = AppConfig.CreateDefault();
    public string DataDirectory { get; private set; } = "";
    public string? LastConfigWarning { get; private set; }
    public bool IsConfigFallback { get; private set; }

    public AssetStore AssetStore { get; private set; } = null!;
    public TierListRepository TierListRepository { get; private set; } = null!;
    public TemplateRepository TemplateRepository { get; private set; } = null!;
    public BundleArchiveService BundleService { get; private set; } = null!;
    public FilePickerService FilePicker { get; } = new();
    public ShellLauncherService ShellLauncher { get; } = new();
    public StartMenuShortcutService StartMenuShortcut { get; } = new();
    public GitHubReleaseUpdater ReleaseUpdater { get; } = new();
    public GitHubReleaseInfo? AvailableUpdate { get; set; }
    public AssetVisualService AssetVisuals { get; private set; } = null!;

    public event EventHandler? ConfigChanged;
    public event EventHandler? ConfigReloaded;
    public event EventHandler<(string Title, string Message, InfoBarSeverity Severity)>? NotificationRequested;
    public bool IsFocusMode { get; private set; }
    public event EventHandler<bool>? FocusModeChanged;

    public void SetFocusMode(bool enabled)
    {
        if (IsFocusMode == enabled) return;
        IsFocusMode = enabled;
        FocusModeChanged?.Invoke(this, enabled);
    }

    public async Task InitializeAsync() => await LoadAndBuildAsync();

    public async Task ReloadConfigAsync()
    {
        await LoadAndBuildAsync();
        ConfigChanged?.Invoke(this, EventArgs.Empty);
        ConfigReloaded?.Invoke(this, EventArgs.Empty);
    }

    public void SaveConfig()
    {
        if (IsConfigFallback) return;
        try { ConfigService.Save(Config); }
        catch (Exception ex) { Notify("Could not save config.toml", ex.Message, InfoBarSeverity.Warning); }
        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SaveConfigAndReloadStorageIfChangedAsync()
    {
        IsConfigFallback = false; LastConfigWarning = null;
        ConfigService.Save(Config);
        await EnsureStorageAsync();
        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Notify(string title, string message, InfoBarSeverity severity = InfoBarSeverity.Informational) =>
        NotificationRequested?.Invoke(this, (title, message, severity));

    public ElementTheme GetRequestedTheme() => Config.Appearance.Theme switch
        { "light" => ElementTheme.Light, "dark" => ElementTheme.Dark, _ => ElementTheme.Default };

    public void ApplyTheme(ContentDialog dialog) => dialog.RequestedTheme = GetRequestedTheme();

    public void ApplyTheme(Flyout flyout)
    {
        if (flyout.Content is FrameworkElement fe) fe.RequestedTheme = GetRequestedTheme();
        flyout.Opening += (_, _) => { if (flyout.Content is FrameworkElement c) c.RequestedTheme = GetRequestedTheme(); };
        flyout.Opened += (_, _) => { if (flyout.Content is FrameworkElement c && VisualTreeHelper.GetParent(c) is FrameworkElement p) p.RequestedTheme = GetRequestedTheme(); };
    }

    public void ApplyTheme(MenuFlyout flyout)
    {
        flyout.Opening += (_, _) => { var t = GetRequestedTheme(); foreach (var i in flyout.Items) i.RequestedTheme = t; };
        flyout.Opened += (_, _) =>
        {
            if (flyout.Items.FirstOrDefault() is { } f && VisualTreeHelper.GetParent(f) is FrameworkElement p1 && VisualTreeHelper.GetParent(p1) is FrameworkElement p2)
                p2.RequestedTheme = GetRequestedTheme();
        };
    }

    private async Task LoadAndBuildAsync()
    {
        var res = ConfigService.Load();
        Config = res.Config; LastConfigWarning = res.WarningMessage; IsConfigFallback = res.IsFallback;
        await EnsureStorageAsync();
    }

    private async Task EnsureStorageAsync()
    {
        var newDir = ConfigService.ResolveDataDirectory(Config);
        if (AssetStore is not null && string.Equals(DataDirectory, newDir, StringComparison.OrdinalIgnoreCase)) return;
        DataDirectory = newDir;
        Directory.CreateDirectory(DataDirectory);
        AssetStore = new(DataDirectory);
        TierListRepository = new(DataDirectory);
        TemplateRepository = new(DataDirectory);
        BundleService = new(AssetStore);
        if (AssetVisuals is null) AssetVisuals = new(AssetStore); else AssetVisuals.UpdateAssetStore(AssetStore);
        await AssetStore.InitializeAsync();
        await TemplateRepository.EnsureSeedTemplatesAsync();
    }
}
