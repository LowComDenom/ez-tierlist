using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace EzTierList.App.Views;

public sealed partial class TierListEditorControl : UserControl
{
    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(nameof(ViewModel), typeof(TierListEditorViewModel), typeof(TierListEditorControl), new PropertyMetadata(null, OnVmChanged));

    public TierListEditorViewModel ViewModel { get => (TierListEditorViewModel)GetValue(ViewModelProperty); set => SetValue(ViewModelProperty, value); }
    public event EventHandler? SaveAsTemplateRequested, ExportRequested, DuplicateListRequested, DeleteListRequested;

    public TierListEditorControl()
    {
        InitializeComponent();
        App.Services.ApplyTheme(IconMenu);
        App.Services.ApplyTheme(MoreMenu);
        UiHelpers.AttachDrop(UnrankedTray, "Move to unranked", id => ViewModel.UnplaceItemAsync(id), ps => ViewModel.AddFilesAsync(ps));
    }

    private void OnSurfaceInvalidated(object? s, EventArgs e) => RenderUnranked();

    private static void OnVmChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TierListEditorControl c) return;
        if (e.OldValue is TierListEditorViewModel oldVm) oldVm.LayoutSurfaceInvalidated -= c.OnSurfaceInvalidated;
        if (e.NewValue is TierListEditorViewModel vm)
        {
            c.Surface.Bind(vm);
            vm.LayoutSurfaceInvalidated += c.OnSurfaceInvalidated;
            c.RenderUnranked();
        }
    }

    private void RenderUnranked()
    {
        UnrankedHost.Children.Clear();
        if (ViewModel is null || ViewModel.UnrankedItems.Count == 0) return;
        var tiles = ViewModel.UnrankedItems.Select(it => UiHelpers.BuildTile(it, ViewModel.TileDimension, ViewModel.ShowItemLabels, ViewModel, i => _ = EditItemAsync(i)));
        UnrankedHost.Children.Add(UiHelpers.BuildWrappingGrid(tiles));
    }

    private async void OnUndo(object s, RoutedEventArgs e) => await ViewModel.UndoAsync();
    private async void OnRedo(object s, RoutedEventArgs e) => await ViewModel.RedoAsync();
    private async void OnUndoKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return; a.Handled = true; await ViewModel.UndoAsync(); }
    private async void OnRedoKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return; a.Handled = true; await ViewModel.RedoAsync(); }
    private async void OnAddTier(object s, RoutedEventArgs e) => await ViewModel.AddTierAsync();
    private async void OnChooseIcon(object s, RoutedEventArgs e) { if (await App.Services.FilePicker.PickImageAsync() is { } f) await ViewModel.SetIconFromFileAsync(f.Path); }
    private async void OnClearIcon(object s, RoutedEventArgs e) => await ViewModel.ClearIconAsync();
    private void OnSaveAsTemplate(object s, RoutedEventArgs e) => SaveAsTemplateRequested?.Invoke(this, EventArgs.Empty);
    private void OnExport(object s, RoutedEventArgs e) => ExportRequested?.Invoke(this, EventArgs.Empty);
    private void OnDuplicate(object s, RoutedEventArgs e) => DuplicateListRequested?.Invoke(this, EventArgs.Empty);
    private void OnDelete(object s, RoutedEventArgs e) => DeleteListRequested?.Invoke(this, EventArgs.Empty);
    private async void OnResetAll(object s, RoutedEventArgs e) => await ViewModel.ResetAllToUnrankedAsync();
    private async void OnAddFiles(object s, RoutedEventArgs e) { var fs = await App.Services.FilePicker.PickFilesAsync(); if (fs.Count > 0) await ViewModel.AddFilesAsync(fs.Select(f => f.Path)); }
    private async void OnAddText(object s, RoutedEventArgs e) { if (await Dialogs.ShowAddTextItemAsync(XamlRoot) is { } r) await ViewModel.AddTextItemAsync(r.Label, r.Notes); }
    private async void OnEditItem(object? s, TierItemViewModel item) => await EditItemAsync(item);

    private async Task EditItemAsync(TierItemViewModel item)
    {
        if (await Dialogs.ShowEditItemAsync(XamlRoot, App.Services, item.Model) is { } r)
            await ViewModel.UpdateItemAsync(item.Id, r.Label, r.Notes, r.AssetId, r.CoverAssetId);
    }

    private void OnLayoutOptions(object s, RoutedEventArgs e)
    {
        if (ViewModel?.Document is not { } doc || s is not FrameworkElement anchor) return;
        Flyout? flyout = null;
        var panel = UiHelpers.BuildLayoutOptionsEditor(doc.Layout, doc.LayoutOptions, liveApply: true, a => _ = ViewModel.UpdateLayoutOptionsAsync(a), () => flyout?.Hide());
        panel.Width = 280;
        if (doc.Layout == EzTierList.Core.Models.TierListLayout.Bracket)
        {
            var clr = new Button { Content = "Clear bracket to unranked", HorizontalAlignment = HorizontalAlignment.Stretch };
            clr.Click += async (_, _) => { flyout?.Hide(); await ViewModel.ResetAllToUnrankedAsync(); };
            panel.Children.Add(clr);
        }
        flyout = new Flyout { Content = panel };
        App.Services.ApplyTheme(flyout);
        flyout.ShowAt(anchor);
    }
}
