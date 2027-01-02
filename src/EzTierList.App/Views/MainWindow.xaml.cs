using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace EzTierList.App.Views;

public sealed partial class MainWindow : Window {
    private readonly AppServices _services;
    private readonly AppWindow _appWindow;
    private readonly DispatcherQueueTimer _settleTimer, _saveSizeTimer;
    private bool _init = true, _loadedOnce, _windowReady, _applyingWindowConfig, _userResized, _paneWasOpen = true;
    private SizeInt32? _settledSize, _lastRestoredSize;
    private TierMakerBrowserPage? _tierMakerPage;

    public MainWindow(AppServices services) {
        _services = services; InitializeComponent();
        _appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this)));
        if (Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico") is var icon && File.Exists(icon)) _appWindow.SetIcon(icon);
        ExtendsContentIntoTitleBar = true; SetTitleBar(AppTitleBar);
        _settleTimer = OneShot(400, () => { _settledSize = _appWindow.Size; _applyingWindowConfig = false; _windowReady = true; });
        _saveSizeTimer = OneShot(600, FlushWindowSizeSave);
        ApplyWindowConfig(false); ApplyTheme();

        RootGrid.Loaded += (_, _) => { if (!_loadedOnce) { _loadedOnce = true; ApplyWindowConfig(false); } };
        _appWindow.Changed += (_, a) => {
            if (!a.DidSizeChange || !_windowReady || _applyingWindowConfig) return;
            if (_appWindow.Presenter is OverlappedPresenter { State: not OverlappedPresenterState.Restored }) { _saveSizeTimer.Stop(); return; }
            var sz = _appWindow.Size; if (sz.Width < 400 || sz.Height < 300) return;
            if (_settledSize is { } s && sz.Width == s.Width && sz.Height == s.Height) { _userResized = false; _lastRestoredSize = null; _saveSizeTimer.Stop(); return; }
            _lastRestoredSize = sz; _userResized = true; _saveSizeTimer.Stop(); _saveSizeTimer.Start();
        };
        _services.ConfigChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyTheme);
        _services.ConfigReloaded += (_, _) => DispatcherQueue.TryEnqueue(() => ApplyWindowConfig(true));
        _services.FocusModeChanged += (_, on) => DispatcherQueue.TryEnqueue(() => { if (on) { _paneWasOpen = NavView.IsPaneOpen; NavView.IsPaneVisible = false; } else { NavView.IsPaneVisible = true; NavView.IsPaneOpen = _paneWasOpen; } });
        _services.NotificationRequested += (_, n) => DispatcherQueue.TryEnqueue(() => { StatusInfoBar.Title = n.Title; StatusInfoBar.Message = n.Message; StatusInfoBar.Severity = n.Severity; StatusInfoBar.IsOpen = true; });
        Closed += (_, _) => { _settleTimer.Stop(); _saveSizeTimer.Stop(); FlushWindowSizeSave(); (ContentHost.Content as ListsWorkspacePage)?.FlushPendingSaveSync(); _tierMakerPage?.Dispose(); };
    }

    private DispatcherQueueTimer OneShot(int ms, Action tick) {
        var t = DispatcherQueue.CreateTimer(); t.Interval = TimeSpan.FromMilliseconds(ms); t.IsRepeating = false; t.Tick += (_, _) => tick(); return t;
    }

    public Task InitializeAsync() { NavView.SelectedItem = NavView.MenuItems[0]; ContentHost.Content = new ListsWorkspacePage(); _init = false; return Task.CompletedTask; }
    public void OpenListInWorkspace(Guid id) { _init = true; NavView.SelectedItem = NavView.MenuItems[0]; _init = false; if (ContentHost.Content is ListsWorkspacePage p) _ = p.OpenListAsync(id); else ContentHost.Content = new ListsWorkspacePage(id); }
    public void OpenTierMakerBrowser() { _init = true; NavView.SelectedItem = NavView.MenuItems[2]; _init = false; ContentHost.Content = _tierMakerPage ??= new TierMakerBrowserPage(); }
    public async Task OpenTemplateAsNewListAsync(TierTemplate t, string title, string? desc = null, string? cat = null) {
        var doc = t.CreateTierList(title); if (!string.IsNullOrWhiteSpace(desc)) doc.Description = desc.Trim(); if (!string.IsNullOrWhiteSpace(cat)) doc.Category = cat.Trim();
        await _services.TierListRepository.SaveAsync(doc); OpenListInWorkspace(doc.Id);
    }

    private void ApplyWindowConfig(bool restoreIfMax) {
        _applyingWindowConfig = true; _saveSizeTimer.Stop(); _settleTimer.Stop(); _userResized = false; _lastRestoredSize = null;
        if (restoreIfMax && _appWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized } op) op.Restore();
        if (_appWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Maximized })
            _appWindow.Resize(new(Math.Clamp(_services.Config.Window.Width, 400, 7680), Math.Clamp(_services.Config.Window.Height, 300, 4320)));
        NavView.IsPaneOpen = _services.Config.Window.SidebarExpanded; _settleTimer.Start();
    }

    private void FlushWindowSizeSave() {
        if (!_userResized || _lastRestoredSize is not { } sz) return; _userResized = false; _lastRestoredSize = null;
        if (sz.Width == _services.Config.Window.Width && sz.Height == _services.Config.Window.Height) return;
        _services.Config.Window.Width = sz.Width; _services.Config.Window.Height = sz.Height; _settledSize = sz; _services.SaveConfig();
    }

    private void ApplyTheme() {
        var theme = _services.GetRequestedTheme(); RootGrid.RequestedTheme = theme;
        var (fg, hov, prs, ina) = theme switch {
            ElementTheme.Dark => ((Color?)Colors.White, (Color?)Color.FromArgb(24, 255, 255, 255), (Color?)Color.FromArgb(40, 255, 255, 255), (Color?)Color.FromArgb(140, 255, 255, 255)),
            ElementTheme.Light => ((Color?)Colors.Black, (Color?)Color.FromArgb(20, 0, 0, 0), (Color?)Color.FromArgb(36, 0, 0, 0), (Color?)Color.FromArgb(120, 0, 0, 0)),
            _ => ((Color?)null, (Color?)null, (Color?)null, (Color?)null)
        };
        var tb = _appWindow.TitleBar;
        tb.ButtonForegroundColor = tb.ButtonHoverForegroundColor = tb.ButtonPressedForegroundColor = fg;
        tb.ButtonHoverBackgroundColor = hov; tb.ButtonPressedBackgroundColor = prs; tb.ButtonInactiveForegroundColor = ina;
    }

    private void OnNav(NavigationView s, NavigationViewSelectionChangedEventArgs a) {
        if (_init) return; if (_services.IsFocusMode) _services.SetFocusMode(false);
        ContentHost.Content = a.IsSettingsSelected ? new SettingsPage()
            : ((a.SelectedItemContainer as NavigationViewItem)?.Tag as string) switch { "templates" => new TemplatesPage(), "tiermaker" => _tierMakerPage ??= new TierMakerBrowserPage(), "faq" => new FaqPage(), _ => new ListsWorkspacePage() };
    }

    private void OnPane(NavigationView s, object a) {
        if (_windowReady && !_applyingWindowConfig && !_services.IsFocusMode && _services.Config.Window.SidebarExpanded != NavView.IsPaneOpen) {
            _services.Config.Window.SidebarExpanded = NavView.IsPaneOpen; _services.SaveConfig();
        }
    }
}
