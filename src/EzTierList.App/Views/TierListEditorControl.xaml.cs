using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace EzTierList.App.Views;

public sealed partial class TierListEditorControl : UserControl
{
    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(nameof(ViewModel), typeof(TierListEditorViewModel), typeof(TierListEditorControl), new PropertyMetadata(null, OnVmChanged));

    public TierListEditorViewModel ViewModel { get => (TierListEditorViewModel)GetValue(ViewModelProperty); set => SetValue(ViewModelProperty, value); }
    public event EventHandler? SaveAsTemplateRequested, ExportRequested, DuplicateListRequested, DeleteListRequested, DeleteListWithAssetsRequested;

    public TierListEditorControl()
    {
        InitializeComponent();
        App.Services.ApplyTheme(IconMenu);
        App.Services.ApplyTheme(SaveMenu);
        App.Services.ApplyTheme(MoreMenu);
        UiHelpers.AttachDrop(UnrankedTray, "Move to unranked", id => ViewModel.UnplaceItemAsync(id), ps => ViewModel.AddFilesAsync(ps), p => ViewModel.AddBrowserDropAsync(p));

        AddAccel(VirtualKey.Add, VirtualKeyModifiers.Control, () => ViewModel?.ZoomIn());
        AddAccel((VirtualKey)187, VirtualKeyModifiers.Control, () => ViewModel?.ZoomIn());
        AddAccel(VirtualKey.Subtract, VirtualKeyModifiers.Control, () => ViewModel?.ZoomOut());
        AddAccel((VirtualKey)189, VirtualKeyModifiers.Control, () => ViewModel?.ZoomOut());
        AddAccel(VirtualKey.Number0, VirtualKeyModifiers.Control, () => ViewModel?.ResetZoom());
        AddAccel(VirtualKey.NumberPad0, VirtualKeyModifiers.Control, () => ViewModel?.ResetZoom());
        AddAccel(VirtualKey.Escape, VirtualKeyModifiers.None, OnEscapeKey, ignoreTextBox: false);

        Loaded += (_, _) => { App.Services.FocusModeChanged += OnFocusChanged; ApplyFocus(App.Services.IsFocusMode); };
        Unloaded += (_, _) => App.Services.FocusModeChanged -= OnFocusChanged;
    }

    private void AddAccel(VirtualKey key, VirtualKeyModifiers mod, Action action, bool ignoreTextBox = true)
    {
        var ka = new KeyboardAccelerator { Key = key, Modifiers = mod };
        ka.Invoked += (_, a) => { if (ignoreTextBox && FocusManager.GetFocusedElement(XamlRoot) is TextBox) return; a.Handled = true; action(); };
        KeyboardAccelerators.Add(ka);
    }

    private void OnEscapeKey()
    {
        if (App.Services.IsFocusMode) App.Services.SetFocusMode(false);
        else if (ViewModel?.IsTierSelectionMode == true) ViewModel.IsTierSelectionMode = false;
    }

    private void OnFocusChanged(object? s, bool enabled) => ApplyFocus(enabled);

    private void ApplyFocus(bool enabled)
    {
        if (enabled && ViewModel is not null) ViewModel.IsTierSelectionMode = false;
        HeaderBar.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        TierBarHost.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        UnrankedTray.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        ExitFocusButton.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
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
        if (ViewModel?.Document is null || ViewModel.UnrankedItems.Count == 0) return;
        var ar = ViewModel.Document.LayoutOptions.ItemAspectRatio;
        var tiles = ViewModel.UnrankedItems.Select(it =>
        {
            var (tw, th) = LayoutMetadata.GetTileSize(it.Model.CustomSize ?? ViewModel.EffectiveTileDimension, ar, it.NaturalAspectRatio);
            return UiHelpers.BuildTile(it, tw, th, ViewModel.ShowItemLabels, ViewModel, i => _ = EditItemAsync(i));
        });
        UnrankedHost.Children.Add(UiHelpers.BuildWrappingGrid(tiles));
    }

    private async void OnUndo(object s, RoutedEventArgs e) => await ViewModel.UndoAsync();
    private async void OnRedo(object s, RoutedEventArgs e) => await ViewModel.RedoAsync();
    private async void OnUndoKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return; a.Handled = true; await ViewModel.UndoAsync(); }
    private async void OnRedoKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return; a.Handled = true; await ViewModel.RedoAsync(); }
    private void OnZoomIn(object s, RoutedEventArgs e) => ViewModel.ZoomIn();
    private void OnZoomOut(object s, RoutedEventArgs e) => ViewModel.ZoomOut();
    private void OnZoomReset(object s, RoutedEventArgs e) => ViewModel.ResetZoom();
    private void OnEnterFocus(object s, RoutedEventArgs e) => App.Services.SetFocusMode(true);
    private void OnExitFocus(object s, RoutedEventArgs e) => App.Services.SetFocusMode(false);
    private void OnEnterTierSelect(object s, RoutedEventArgs e) => ViewModel.IsTierSelectionMode = true;
    private void OnExitTierSelect(object s, RoutedEventArgs e) => ViewModel.IsTierSelectionMode = false;
    private void OnSelectAllTiers(object s, RoutedEventArgs e) => ViewModel.SelectAllTiers();
    private void OnClearTierSelection(object s, RoutedEventArgs e) => ViewModel.ClearTierSelection();
    private async void OnChangeSelectedTiersColor(object s, RoutedEventArgs e)
    {
        if (!ViewModel.HasSelectedTiers) return;
        var initialHex = ViewModel.Tiers.FirstOrDefault(t => ViewModel.IsTierSelected(t.Id))?.ColorHex;
        if (await Dialogs.ShowTierColorPickerAsync(XamlRoot, $"Change color for {ViewModel.SelectedTierCount} selected tier(s)", initialHex) is { } hex)
            await ViewModel.SetSelectedTiersColorAsync(hex);
    }
    private async void OnDeleteSelectedTiers(object s, RoutedEventArgs e)
    {
        if (ViewModel.HasSelectedTiers && await UiHelpers.ConfirmDeleteAsync(XamlRoot, "Delete selected tiers?", $"Delete {ViewModel.SelectedTierCount} selected tier(s)? Their items will move to the Unranked Pool (undoable with Ctrl+Z)."))
            await ViewModel.DeleteSelectedTiersAsync();
    }
    private async void OnAddTier(object s, RoutedEventArgs e) => await ViewModel.AddTierAsync();
    private async void OnChooseIcon(object s, RoutedEventArgs e) { if (await App.Services.FilePicker.PickImageAsync() is { } f) await ViewModel.SetIconFromFileAsync(f.Path); }
    private async void OnClearIcon(object s, RoutedEventArgs e) => await ViewModel.ClearIconAsync();
    private void OnSaveAsTemplate(object s, RoutedEventArgs e) => SaveAsTemplateRequested?.Invoke(this, EventArgs.Empty);
    private void OnExport(object s, RoutedEventArgs e) => ExportRequested?.Invoke(this, EventArgs.Empty);
    private void OnDuplicate(object s, RoutedEventArgs e) => DuplicateListRequested?.Invoke(this, EventArgs.Empty);
    private void OnDelete(object s, RoutedEventArgs e) => DeleteListRequested?.Invoke(this, EventArgs.Empty);
    private void OnDeleteWithAssets(object s, RoutedEventArgs e) => DeleteListWithAssetsRequested?.Invoke(this, EventArgs.Empty);
    private async void OnResetAll(object s, RoutedEventArgs e) => await ViewModel.ResetAllToUnrankedAsync();
    private async void OnResetUnrankedSizes(object s, RoutedEventArgs e) => await ViewModel.ResetUnrankedThumbnailSizesAsync();
    private async void OnAddFiles(object s, RoutedEventArgs e) { var fs = await App.Services.FilePicker.PickFilesAsync(); if (fs.Count > 0) await ViewModel.AddFilesAsync(fs.Select(f => f.Path)); }
    private async void OnAddText(object s, RoutedEventArgs e) { if (await Dialogs.ShowAddTextItemAsync(XamlRoot) is { } r) await ViewModel.AddTextItemAsync(r.Label, r.Notes); }
    private async void OnEditItem(object? s, TierItemViewModel item) => await EditItemAsync(item);

    private async void OnExportPng(object s, RoutedEventArgs e)
    {
        if (ViewModel?.Document is null) return;
        if (await App.Services.FilePicker.PickPngToSaveAsync(ViewModel.Title) is not { } file) return;
        try
        {
            await Surface.SaveAsPngAsync(file.Path);
            App.Services.Notify("PNG saved", $"Saved image to {Path.GetFileName(file.Path)}.", InfoBarSeverity.Success);
        }
        catch (Exception ex) { App.Services.Notify("PNG export failed", ex.Message, InfoBarSeverity.Error); }
    }

    private async Task EditItemAsync(TierItemViewModel item)
    {
        if (await Dialogs.ShowEditItemAsync(XamlRoot, App.Services, item.Model) is { } r)
            await ViewModel.UpdateItemAsync(item.Id, r.Label, r.Notes, r.AssetId, r.CoverAssetId);
    }

    private void OnLayoutOptions(object s, RoutedEventArgs e)
    {
        if (ViewModel?.Document is not { } doc || s is not FrameworkElement anchor) return;
        Flyout? flyout = null;
        var panel = UiHelpers.BuildLayoutOptionsEditor(doc.Layout, doc.LayoutOptions, liveApply: true, a => _ = ViewModel.UpdateLayoutOptionsAsync(a), () => flyout?.Hide(), ViewModel.TileDimension);
        panel.Width = 280;
        if ((LayoutMetadata.UsesTierRows(doc.Layout) || doc.Layout == TierListLayout.AlignmentChart) && doc.Tiers.Count > 0)
        {
            var colorAll = new Button { Content = "Change all tier colors...", HorizontalAlignment = HorizontalAlignment.Stretch };
            colorAll.Click += async (_, _) =>
            {
                flyout?.Hide();
                if (await Dialogs.ShowTierColorPickerAsync(XamlRoot, "Change color for all tiers", doc.Tiers[0].ColorHex) is { } hex)
                    await ViewModel.SetAllTiersColorAsync(hex);
            };
            panel.Children.Add(colorAll);
        }
        if (doc.Layout == TierListLayout.Bracket)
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
