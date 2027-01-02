using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using EzTierList.Core.Config;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace EzTierList.App.Services;

public static class ColorHelperEx {
    public static readonly string[] MinimalPalette = ["#E06C75", "#E59A6B", "#E5C07B", "#98C379", "#56B6C2", "#61AFEF", "#81A1C1", "#B48EAD", "#8A8F98", "#4C566A"];
    private static readonly Color FallbackColor = Color.FromArgb(255, 138, 143, 152), DarkInk = Color.FromArgb(255, 24, 24, 27);
    private static readonly Dictionary<Color, SolidColorBrush> BrushCache = [];

    public static Color ParseHex(string? hex) {
        if (string.IsNullOrWhiteSpace(hex)) return FallbackColor;
        var s = hex.Trim().AsSpan(); if (s.StartsWith("#")) s = s[1..];
        if (s.Length == 6 && TryB(s[..2], out var r) && TryB(s[2..4], out var g) && TryB(s[4..6], out var b)) return Color.FromArgb(255, r, g, b);
        if (s.Length == 8 && TryB(s[..2], out var a) && TryB(s[2..4], out r) && TryB(s[4..6], out g) && TryB(s[6..8], out b)) return Color.FromArgb(a, r, g, b);
        return FallbackColor;
        static bool TryB(ReadOnlySpan<char> p, out byte v) => byte.TryParse(p, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v);
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    public static SolidColorBrush ToBrush(Color c) => BrushCache.TryGetValue(c, out var b) ? b : BrushCache[c] = new(c);
    public static SolidColorBrush ToBrush(string? hex) => ToBrush(ParseHex(hex));

    public static SolidColorBrush GetContrastBrush(string? hex) {
        var c = ParseHex(hex);
        static double Ch(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return ToBrush(0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B) > 0.42 ? DarkInk : Colors.White);
    }
}

public sealed class ShellLauncherService {
    public bool OpenFile(string? path, out string? error) => Run(path, "", out error, path);
    public bool RevealInExplorer(string? path, out string? error) => Run("explorer.exe", $"/select,\"{path}\"", out error, path);
    public bool OpenFolder(string? path, out string? error) { if (string.IsNullOrWhiteSpace(path)) { error = "Folder path is empty."; return false; } Directory.CreateDirectory(path); return Run("explorer.exe", $"\"{path}\"", out error, null); }
    private static bool Run(string? target, string args, out string? error, string? checkPath) {
        error = null;
        if (checkPath is not null && (string.IsNullOrWhiteSpace(checkPath) || !File.Exists(checkPath))) { error = "The file could not be found on disk."; return false; }
        try { Process.Start(new ProcessStartInfo(target!) { Arguments = args, UseShellExecute = true }); return true; }
        catch (Exception ex) { error = $"Could not open: {ex.Message}"; return false; }
    }
}

public sealed class FilePickerService {
    private Window? _window;
    public void AttachWindow(Window w) => _window = w;
    private nint Hwnd => WindowNative.GetWindowHandle(_window ?? throw new InvalidOperationException("Window not attached."));
    private FileOpenPicker OpenPicker(PickerViewMode m, PickerLocationId l, params string[] exts) {
        var p = new FileOpenPicker { ViewMode = m, SuggestedStartLocation = l }; foreach (var e in exts) p.FileTypeFilter.Add(e);
        InitializeWithWindow.Initialize(p, Hwnd); return p;
    }
    public async Task<IReadOnlyList<StorageFile>> PickFilesAsync() => await OpenPicker(PickerViewMode.Thumbnail, PickerLocationId.PicturesLibrary, "*").PickMultipleFilesAsync() ?? [];
    public async Task<StorageFile?> PickSingleFileAsync() => await OpenPicker(PickerViewMode.List, PickerLocationId.DocumentsLibrary, "*").PickSingleFileAsync();
    public async Task<StorageFile?> PickImageAsync() => await OpenPicker(PickerViewMode.Thumbnail, PickerLocationId.PicturesLibrary, ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".ico").PickSingleFileAsync();
    public async Task<StorageFile?> PickZipToOpenAsync() => await OpenPicker(PickerViewMode.List, PickerLocationId.Downloads, ".zip").PickSingleFileAsync();
    public Task<StorageFile?> PickZipToSaveAsync(string name) => PickSaveAsync(name, "tier-list", "Tier List Bundle (ZIP)", ".zip");
    public Task<StorageFile?> PickPngToSaveAsync(string name) => PickSaveAsync(name, "tier-list", "PNG Image", ".png");
    private async Task<StorageFile?> PickSaveAsync(string name, string fb, string lbl, string ext) {
        var p = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, SuggestedFileName = FileOps.SanitizeFileName(name, fb, 128, false) };
        p.FileTypeChoices.Add(lbl, [ext]); InitializeWithWindow.Initialize(p, Hwnd); return await p.PickSaveFileAsync();
    }
    public async Task<StorageFolder?> PickFolderAsync() {
        var p = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary }; p.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(p, Hwnd); return await p.PickSingleFolderAsync();
    }
}

internal static class BitmapDecodeHelper {
    // Keep BitmapImage creation and SetSourceAsync on the UI thread (do not use ConfigureAwait(false)).
    public static async Task<BitmapImage> DecodeAsync(byte[] bytes, int decodeWidth) {
        var bmp = new BitmapImage { DecodePixelWidth = decodeWidth };
        using var ms = new MemoryStream(bytes, false);
        using var ras = ms.AsRandomAccessStream();
        await bmp.SetSourceAsync(ras);
        return bmp;
    }
}

public sealed class AssetVisualService(AssetStore store) {
    private readonly Dictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _ratios = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task<ImageSource?>> _inflight = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _loadGate = new(8, 8);
    private AssetStore _store = store; private int _generation;
    public void UpdateAssetStore(AssetStore store) { _generation++; _store = store; _cache.Clear(); _ratios.Clear(); _inflight.Clear(); }
    public void Evict(IEnumerable<string> ids) { foreach (var id in ids) { _cache.Remove(id); _ratios.Remove(id); _inflight.Remove(id); } }
    public double? GetNaturalAspectRatio(string? id) => !string.IsNullOrWhiteSpace(id) && _ratios.TryGetValue(id, out var r) ? r : null;
    public Task<ImageSource?> GetThumbnailAsync(string? id) => string.IsNullOrWhiteSpace(id) ? Task.FromResult<ImageSource?>(null) : _cache.TryGetValue(id, out var c) ? Task.FromResult<ImageSource?>(c) : _inflight.TryGetValue(id, out var p) ? p : (_inflight[id] = LoadAsync(id));

    private async Task<ImageSource?> LoadAsync(string id) {
        var gen = _generation;
        await _loadGate.WaitAsync();
        try {
            if (gen != _generation || !_store.TryGetFile(id, out var rec, out var path)) return null;
            BitmapImage bmp;
            if (rec.Kind == AssetKind.Image) bmp = await BitmapDecodeHelper.DecodeAsync(await File.ReadAllBytesAsync(path), 256);
            else {
                using var th = await (await StorageFile.GetFileFromPathAsync(path)).GetThumbnailAsync(ThumbnailMode.SingleItem, 192, ThumbnailOptions.ResizeThumbnail);
                if (th is null) return null; bmp = new(); await bmp.SetSourceAsync(th);
            }
            if (gen != _generation) return null;
            if (bmp.PixelWidth > 0 && bmp.PixelHeight > 0) _ratios[id] = (double)bmp.PixelWidth / bmp.PixelHeight;
            return _cache[id] = bmp;
        }
        catch { return null; }
        finally { _loadGate.Release(); if (gen == _generation) _inflight.Remove(id); }
    }
}

public sealed class RemoteImageCache(WebImportClient client, int maxEntries = 200) {
    private readonly Dictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _order = new();
    private readonly Dictionary<string, Task<ImageSource?>> _inflight = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _netGate = new(6, 6);

    public async Task<ImageSource?> GetThumbnailAsync(string? url, int decodeWidth = 256, string? referer = null, CancellationToken ct = default) {
        if (string.IsNullOrWhiteSpace(url) || ct.IsCancellationRequested) return null;
        var key = $"{decodeWidth}|{url}";
        if (_cache.TryGetValue(key, out var cached)) return cached;
        if (!_inflight.TryGetValue(key, out var task)) _inflight[key] = task = LoadAsync(key, url, decodeWidth, referer, ct);
        try { return await task.WaitAsync(ct); } catch (OperationCanceledException) { return null; }
    }

    private async Task<ImageSource?> LoadAsync(string key, string url, int decodeWidth, string? referer, CancellationToken ct) {
        try {
            (byte[] Bytes, string FileName)? dl;
            await _netGate.WaitAsync(ct);
            try { dl = await client.DownloadImageAsync(url, referer, cacheBytes: true, ct: ct); }
            finally { _netGate.Release(); }
            if (dl is not { } img) return null;
            var bmp = await BitmapDecodeHelper.DecodeAsync(img.Bytes, decodeWidth);
            if (!_cache.ContainsKey(key)) { while (_cache.Count >= maxEntries && _order.Count > 0) _cache.Remove(_order.Dequeue()); _order.Enqueue(key); }
            return _cache[key] = bmp;
        }
        catch { return null; }
        finally { _inflight.Remove(key); }
    }
}

public sealed class AppServices {
    public static string AppVersion { get; } = ResolveVersion();
    public TomlConfigService ConfigService { get; } = new(); public AppConfig Config { get; private set; } = AppConfig.CreateDefault();
    public string DataDirectory { get; private set; } = ""; public string? LastConfigWarning { get; private set; }
    public bool IsConfigFallback { get; private set; } public bool IsFocusMode { get; private set; }
    public AssetStore AssetStore { get; private set; } = null!; public TierListRepository TierListRepository { get; private set; } = null!;
    public TemplateRepository TemplateRepository { get; private set; } = null!; public BundleArchiveService BundleService { get; private set; } = null!;
    public FilePickerService FilePicker { get; } = new(); public ShellLauncherService ShellLauncher { get; } = new();
    public StartMenuShortcutService StartMenuShortcut { get; } = new(); public GitHubReleaseUpdater ReleaseUpdater { get; } = new();
    public GitHubReleaseInfo? AvailableUpdate { get; set; } public AssetVisualService AssetVisuals { get; private set; } = null!;
    public WebImportClient WebImport { get; } = new(); public RemoteImageCache RemoteImages { get; }
    public AppServices() { RemoteImages = new(WebImport); }

    public event EventHandler? ConfigChanged, ConfigReloaded;
    public event EventHandler<(string Title, string Message, InfoBarSeverity Severity)>? NotificationRequested;
    public event EventHandler<bool>? FocusModeChanged;

    public void SetFocusMode(bool on) { if (IsFocusMode != on) { IsFocusMode = on; FocusModeChanged?.Invoke(this, on); } }
    public Task InitializeAsync() => LoadAndBuildAsync();
    public async Task ReloadConfigAsync() { await LoadAndBuildAsync(); ConfigChanged?.Invoke(this, EventArgs.Empty); ConfigReloaded?.Invoke(this, EventArgs.Empty); }
    public void SaveConfig() { if (IsConfigFallback) return; try { ConfigService.Save(Config); } catch (Exception ex) { Notify("Could not save config.toml", ex.Message, InfoBarSeverity.Warning); } ConfigChanged?.Invoke(this, EventArgs.Empty); }
    public void ResetConfigToDefaults() {
        var prevDataDir = Config.General.DataDir;
        Config = AppConfig.CreateDefault(); Config.General.DataDir = prevDataDir;
        IsConfigFallback = false; LastConfigWarning = null;
        SaveConfig(); ConfigReloaded?.Invoke(this, EventArgs.Empty);
    }
    public async Task SaveConfigAndReloadStorageIfChangedAsync() { IsConfigFallback = false; LastConfigWarning = null; ConfigService.Save(Config); await EnsureStorageAsync(); ConfigChanged?.Invoke(this, EventArgs.Empty); }
    public void Notify(string title, string msg, InfoBarSeverity sev = InfoBarSeverity.Informational) => NotificationRequested?.Invoke(this, (title, msg, sev));
    public async Task RunSafeAsync(Func<Task> action, string title = "Action failed") { try { await action(); } catch (Exception ex) { Notify(title, ex.Message, InfoBarSeverity.Error); } }
    public ElementTheme GetRequestedTheme() => Config.Appearance.Theme switch { "light" => ElementTheme.Light, "dark" => ElementTheme.Dark, _ => ElementTheme.Default };
    public void ApplyTheme(ContentDialog dlg) => dlg.RequestedTheme = GetRequestedTheme();

    public async Task<(HashSet<string> ListRefs, HashSet<string> TemplateRefs, HashSet<string> AllRefs)> GetReferencedAssetBreakdownAsync() {
        var listRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tplRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in await TierListRepository.GetAllAsync()) listRefs.UnionWith(l.GetReferencedAssetIds());
        foreach (var t in await TemplateRepository.ListAsync()) tplRefs.UnionWith(t.GetReferencedAssetIds());
        var allRefs = new HashSet<string>(listRefs, StringComparer.OrdinalIgnoreCase);
        allRefs.UnionWith(tplRefs);
        return (listRefs, tplRefs, allRefs);
    }

    public async Task<HashSet<string>> GetAllReferencedAssetIdsAsync() => (await GetReferencedAssetBreakdownAsync()).AllRefs;

    public void ApplyTheme(FlyoutBase flyout) {
        if (flyout is Flyout { Content: FrameworkElement fe }) fe.RequestedTheme = GetRequestedTheme();
        flyout.Opening += (_, _) => {
            var t = GetRequestedTheme();
            if (flyout is Flyout { Content: FrameworkElement c }) c.RequestedTheme = t;
            else if (flyout is MenuFlyout mf) foreach (var i in mf.Items) i.RequestedTheme = t;
        };
        flyout.Opened += (_, _) => {
            var t = GetRequestedTheme();
            if (flyout is Flyout { Content: FrameworkElement c } && VisualTreeHelper.GetParent(c) is FrameworkElement p) p.RequestedTheme = t;
            else if (flyout is MenuFlyout mf && mf.Items.FirstOrDefault() is { } f
                && VisualTreeHelper.GetParent(f) is FrameworkElement p1 && VisualTreeHelper.GetParent(p1) is FrameworkElement p2) p2.RequestedTheme = t;
        };
    }

    private async Task LoadAndBuildAsync() { var res = ConfigService.Load(); Config = res.Config; LastConfigWarning = res.WarningMessage; IsConfigFallback = res.IsFallback; await EnsureStorageAsync(); }
    private async Task EnsureStorageAsync() {
        var newDir = ConfigService.ResolveDataDirectory(Config);
        if (AssetStore is not null && DataDirectory.Equals(newDir, StringComparison.OrdinalIgnoreCase)) return;
        DataDirectory = newDir; Directory.CreateDirectory(DataDirectory);
        AssetStore = new(DataDirectory); TierListRepository = new(DataDirectory); TemplateRepository = new(DataDirectory); BundleService = new(AssetStore);
        if (AssetVisuals is null) AssetVisuals = new(AssetStore); else AssetVisuals.UpdateAssetStore(AssetStore);
        await AssetStore.InitializeAsync(); await TemplateRepository.EnsureSeedTemplatesAsync();
    }

    private static string ResolveVersion() {
        var asm = typeof(AppServices).Assembly;
        if (asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0].Trim() is { Length: > 0 } raw)
            return raw is ['v' or 'V', .. var r] ? $"v{r}" : $"v{raw}";
        return asm.GetName().Version is { } v ? $"v{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "v1.0.0";
    }
}
