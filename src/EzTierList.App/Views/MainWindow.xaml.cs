using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace EzTierList.App.Views;

public sealed partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly AppWindow _appWindow;
    private bool _init = true;
    private bool _windowReady;
    private bool _applyingWindowConfig;
    private bool _userResized;
    private SizeInt32? _lastRestoredSize;
    private bool _paneWasOpen = true;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        _appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this)));
        var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(icon)) _appWindow.SetIcon(icon);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        ApplyWindowConfig();
        ApplyTheme();
        _appWindow.Changed += (_, a) =>
        {
            if (!a.DidSizeChange || !_windowReady || _applyingWindowConfig) return;
            if (_appWindow.Presenter is OverlappedPresenter { State: not OverlappedPresenterState.Restored }) return;
            var sz = _appWindow.Size;
            if (sz.Width >= 400 && sz.Height >= 300 &&
                (sz.Width != _services.Config.Window.Width || sz.Height != _services.Config.Window.Height))
            {
                _lastRestoredSize = sz;
                _userResized = true;
            }
        };
        _services.ConfigChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyTheme);
        _services.ConfigReloaded += (_, _) => DispatcherQueue.TryEnqueue(ApplyWindowConfig);
        _services.FocusModeChanged += (_, enabled) => DispatcherQueue.TryEnqueue(() =>
        {
            if (enabled) { _paneWasOpen = NavView.IsPaneOpen; NavView.IsPaneVisible = false; }
            else { NavView.IsPaneVisible = true; NavView.IsPaneOpen = _paneWasOpen; }
        });
        _services.NotificationRequested += (_, n) => DispatcherQueue.TryEnqueue(() => { StatusInfoBar.Title = n.Title; StatusInfoBar.Message = n.Message; StatusInfoBar.Severity = n.Severity; StatusInfoBar.IsOpen = true; });
        Closed += (_, _) =>
        {
            var dirty = false;
            if (_userResized && _lastRestoredSize is { } sz)
            {
                _services.Config.Window.Width = sz.Width;
                _services.Config.Window.Height = sz.Height;
                dirty = true;
            }
            if (_services.Config.Window.SidebarExpanded != NavView.IsPaneOpen)
            {
                _services.Config.Window.SidebarExpanded = NavView.IsPaneOpen;
                dirty = true;
            }
            if (dirty) _services.SaveConfig();
        };
    }

    public Task InitializeAsync()
    {
        _init = false;
        NavView.SelectedItem = NavView.MenuItems[0];
        ContentFrame.Navigate(typeof(ListsWorkspacePage));
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _windowReady = true);
        return Task.CompletedTask;
    }

    public void OpenListInWorkspace(Guid id)
    {
        NavView.SelectedItem = NavView.MenuItems[0];
        if (ContentFrame.Content is ListsWorkspacePage p) _ = p.OpenListAsync(id); else ContentFrame.Navigate(typeof(ListsWorkspacePage), id);
    }

    public async Task OpenTemplateAsNewListAsync(TierTemplate t, string title, string? desc = null, string? category = null)
    {
        var doc = t.CreateTierList(title);
        if (!string.IsNullOrWhiteSpace(desc)) doc.Description = desc.Trim();
        if (!string.IsNullOrWhiteSpace(category)) doc.Category = category.Trim();
        await _services.TierListRepository.SaveAsync(doc);
        OpenListInWorkspace(doc.Id);
    }

    private void ApplyWindowConfig()
    {
        _applyingWindowConfig = true;
        try
        {
            var width = Math.Clamp(_services.Config.Window.Width, 400, 7680);
            var height = Math.Clamp(_services.Config.Window.Height, 300, 4320);
            _appWindow.Resize(new SizeInt32(width, height));
            NavView.IsPaneOpen = _services.Config.Window.SidebarExpanded;
            _userResized = false;
            _lastRestoredSize = null;
        }
        finally
        {
            _applyingWindowConfig = false;
        }
    }

    private void ApplyTheme()
    {
        var theme = _services.GetRequestedTheme();
        RootGrid.RequestedTheme = theme;
        var tb = _appWindow.TitleBar;
        if (theme == ElementTheme.Dark) { tb.ButtonForegroundColor = tb.ButtonHoverForegroundColor = tb.ButtonPressedForegroundColor = Colors.White; tb.ButtonHoverBackgroundColor = Color.FromArgb(24, 255, 255, 255); tb.ButtonPressedBackgroundColor = Color.FromArgb(40, 255, 255, 255); tb.ButtonInactiveForegroundColor = Color.FromArgb(140, 255, 255, 255); }
        else if (theme == ElementTheme.Light) { tb.ButtonForegroundColor = tb.ButtonHoverForegroundColor = tb.ButtonPressedForegroundColor = Colors.Black; tb.ButtonHoverBackgroundColor = Color.FromArgb(20, 0, 0, 0); tb.ButtonPressedBackgroundColor = Color.FromArgb(36, 0, 0, 0); tb.ButtonInactiveForegroundColor = Color.FromArgb(120, 0, 0, 0); }
        else { tb.ButtonForegroundColor = tb.ButtonHoverForegroundColor = tb.ButtonPressedForegroundColor = tb.ButtonHoverBackgroundColor = tb.ButtonPressedBackgroundColor = tb.ButtonInactiveForegroundColor = null; }
    }

    private void OnNav(NavigationView s, NavigationViewSelectionChangedEventArgs a)
    {
        if (_init) return;
        if (_services.IsFocusMode) _services.SetFocusMode(false);
        if (a.IsSettingsSelected) ContentFrame.Navigate(typeof(SettingsPage));
        else if ((a.SelectedItemContainer as NavigationViewItem)?.Tag as string == "templates") ContentFrame.Navigate(typeof(TemplatesPage));
        else if ((a.SelectedItemContainer as NavigationViewItem)?.Tag as string == "faq") ContentFrame.Navigate(typeof(FaqPage));
        else ContentFrame.Navigate(typeof(ListsWorkspacePage));
    }

    private void OnPane(NavigationView s, object a)
    {
        if (_windowReady && !_applyingWindowConfig && _services.Config.Window.SidebarExpanded != NavView.IsPaneOpen)
        {
            _services.Config.Window.SidebarExpanded = NavView.IsPaneOpen;
            _services.SaveConfig();
        }
    }
}
