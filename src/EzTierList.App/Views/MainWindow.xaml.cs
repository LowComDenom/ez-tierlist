using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using WinRT.Interop;

namespace EzTierList.App.Views;

public sealed partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly AppWindow _appWindow;
    private bool _isInitializing = true;
    private Guid? _pendingOpenListId;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        var hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            _appWindow.SetIcon(iconPath);
        }

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        ApplySavedWindowSize();
        ApplyTheme();

        NavView.IsPaneOpen = _services.Config.Window.SidebarExpanded;
        _services.ConfigChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyTheme);
        _services.NotificationRequested += OnNotificationRequested;
        Closed += OnWindowClosed;
    }

    public async Task InitializeAsync()
    {
        _isInitializing = false;
        NavView.SelectedItem = NavView.MenuItems[0];
        ContentFrame.Navigate(typeof(ListsWorkspacePage), _pendingOpenListId);
        _pendingOpenListId = null;
        await Task.CompletedTask;
    }

    public void OpenListInWorkspace(Guid listId)
    {
        _pendingOpenListId = listId;
        NavView.SelectedItem = NavView.MenuItems[0];
        if (ContentFrame.Content is ListsWorkspacePage page)
        {
            _pendingOpenListId = null;
            _ = page.OpenListAsync(listId);
        }
        else
        {
            ContentFrame.Navigate(typeof(ListsWorkspacePage), listId);
            _pendingOpenListId = null;
        }
    }

    public async Task OpenTemplateAsNewListAsync(TierTemplate template, string title)
    {
        var doc = template.CreateTierList(title);
        await _services.TierListRepository.SaveAsync(doc);
        OpenListInWorkspace(doc.Id);
    }

    private void ApplySavedWindowSize()
    {
        var width = Math.Clamp(_services.Config.Window.Width, 800, 3840);
        var height = Math.Clamp(_services.Config.Window.Height, 560, 2160);
        _appWindow.Resize(new SizeInt32(width, height));
    }

    private void ApplyTheme()
    {
        RootGrid.RequestedTheme = _services.GetRequestedTheme();
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_isInitializing)
        {
            return;
        }

        if (args.IsSettingsSelected)
        {
            ContentFrame.Navigate(typeof(SettingsPage));
            return;
        }

        if (args.SelectedItemContainer is NavigationViewItem item)
        {
            switch (item.Tag as string)
            {
                case "lists":
                    ContentFrame.Navigate(typeof(ListsWorkspacePage), _pendingOpenListId);
                    _pendingOpenListId = null;
                    break;
                case "templates":
                    ContentFrame.Navigate(typeof(TemplatesPage));
                    break;
            }
        }
    }

    private void OnPaneStateChanged(NavigationView sender, object args)
    {
        if (_isInitializing)
        {
            return;
        }

        _services.Config.Window.SidebarExpanded = NavView.IsPaneOpen;
        _services.SaveConfig();
    }

    private void OnNotificationRequested(object? sender, (string Title, string Message, InfoBarSeverity Severity) note)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            StatusInfoBar.Title = note.Title;
            StatusInfoBar.Message = note.Message;
            StatusInfoBar.Severity = note.Severity;
            StatusInfoBar.IsOpen = true;
        });
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        var size = _appWindow.Size;
        if (size.Width >= 800 && size.Height >= 560)
        {
            _services.Config.Window.Width = size.Width;
            _services.Config.Window.Height = size.Height;
        }

        _services.Config.Window.SidebarExpanded = NavView.IsPaneOpen;
        _services.SaveConfig();
    }
}
