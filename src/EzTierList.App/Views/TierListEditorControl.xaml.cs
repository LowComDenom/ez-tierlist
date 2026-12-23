using EzTierList.App.ViewModels;
using EzTierList.App.Views.Layouts;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace EzTierList.App.Views;

public sealed partial class TierListEditorControl : UserControl
{
    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(TierListEditorViewModel),
            typeof(TierListEditorControl),
            new PropertyMetadata(null, OnViewModelChanged));

    public TierListEditorViewModel ViewModel
    {
        get => (TierListEditorViewModel)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public event EventHandler? SaveAsTemplateRequested;
    public event EventHandler? ExportRequested;
    public event EventHandler? DuplicateListRequested;
    public event EventHandler? DeleteListRequested;

    public TierListEditorControl()
    {
        InitializeComponent();
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TierListEditorControl control && e.NewValue is TierListEditorViewModel vm)
        {
            control.PyramidView.Bind(vm);
            control.GridViewControl.Bind(vm);
            control.RankedListView.Bind(vm);
            control.AlignmentView.Bind(vm);
            control.BracketView.Bind(vm);
            control.SpectrumView.Bind(vm);
            control.QuadrantView.Bind(vm);
        }
    }

    private async void OnUndoClick(object sender, RoutedEventArgs e) => await ViewModel.UndoAsync();
    private async void OnRedoClick(object sender, RoutedEventArgs e) => await ViewModel.RedoAsync();

    private async void OnUndoAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (FocusManager.GetFocusedElement(XamlRoot) is TextBox)
        {
            return;
        }

        args.Handled = true;
        await ViewModel.UndoAsync();
    }

    private async void OnRedoAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (FocusManager.GetFocusedElement(XamlRoot) is TextBox)
        {
            return;
        }

        args.Handled = true;
        await ViewModel.RedoAsync();
    }

    private async void OnAddTierClick(object sender, RoutedEventArgs e) => await ViewModel.AddTierAsync();

    private async void OnChooseListIconClick(object sender, RoutedEventArgs e)
    {
        var file = await App.Services.FilePicker.PickImageAsync();
        if (file is not null)
        {
            await ViewModel.SetIconFromFileAsync(file.Path);
        }
    }

    private void OnClearListIconClick(object sender, RoutedEventArgs e) => ViewModel.ClearIcon();

    private void OnLayoutOptionsClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.Document is null || sender is not FrameworkElement anchor)
        {
            return;
        }

        var opts = ViewModel.Document.LayoutOptions;
        var panel = new StackPanel { Spacing = 10, Width = 280 };
        var flyout = new Flyout { Content = panel };
        App.Services.ApplyTheme(flyout);

        switch (ViewModel.Layout)
        {
            case TierListLayout.Grid:
            {
                var colsCombo = new ComboBox { Header = "Columns", HorizontalAlignment = HorizontalAlignment.Stretch };
                colsCombo.Items.Add(new ComboBoxItem { Content = "2 columns", Tag = 2 });
                colsCombo.Items.Add(new ComboBoxItem { Content = "3 columns", Tag = 3 });
                colsCombo.Items.Add(new ComboBoxItem { Content = "4 columns", Tag = 4 });
                colsCombo.SelectedIndex = Math.Clamp(opts.GridColumns - 2, 0, 2);
                colsCombo.SelectionChanged += async (_, _) =>
                {
                    if (colsCombo.SelectedItem is ComboBoxItem { Tag: int cols })
                    {
                        await ViewModel.UpdateLayoutOptionsAsync(o => o.GridColumns = cols);
                    }
                };
                panel.Children.Add(colsCombo);
                break;
            }
            case TierListLayout.AlignmentChart:
            {
                var colsBox = new TextBox
                {
                    Header = "Column headers (comma-separated)",
                    Text = string.Join(", ", opts.AlignmentColumns)
                };
                var rowsBox = new TextBox
                {
                    Header = "Row headers (comma-separated)",
                    Text = string.Join(", ", opts.AlignmentRows)
                };
                var applyBtn = new Button
                {
                    Content = "Apply",
                    Style = Application.Current.Resources["AccentButtonStyle"] as Style,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                applyBtn.Click += async (_, _) =>
                {
                    await ViewModel.UpdateLayoutOptionsAsync(o =>
                    {
                        o.AlignmentColumns = colsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                        o.AlignmentRows = rowsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                    });
                    flyout.Hide();
                };
                panel.Children.Add(colsBox);
                panel.Children.Add(rowsBox);
                panel.Children.Add(applyBtn);
                break;
            }
            case TierListLayout.Bracket:
            {
                var sizeCombo = new ComboBox { Header = "Bracket size", HorizontalAlignment = HorizontalAlignment.Stretch };
                sizeCombo.Items.Add(new ComboBoxItem { Content = "4 entrants", Tag = 4 });
                sizeCombo.Items.Add(new ComboBoxItem { Content = "8 entrants", Tag = 8 });
                sizeCombo.Items.Add(new ComboBoxItem { Content = "16 entrants", Tag = 16 });
                sizeCombo.SelectedIndex = opts.BracketSize switch { <= 4 => 0, <= 8 => 1, _ => 2 };
                sizeCombo.SelectionChanged += async (_, _) =>
                {
                    if (sizeCombo.SelectedItem is ComboBoxItem { Tag: int sz })
                    {
                        await ViewModel.UpdateLayoutOptionsAsync(o => o.BracketSize = sz);
                    }
                };
                var clearBtn = new Button { Content = "Clear bracket to unranked", HorizontalAlignment = HorizontalAlignment.Stretch };
                clearBtn.Click += async (_, _) =>
                {
                    flyout.Hide();
                    await ViewModel.ResetAllToUnrankedAsync();
                };
                panel.Children.Add(sizeCombo);
                panel.Children.Add(clearBtn);
                break;
            }
            case TierListLayout.Spectrum:
            {
                var leftBox = new TextBox { Header = "Left label", Text = opts.SpectrumLeftLabel };
                var rightBox = new TextBox { Header = "Right label", Text = opts.SpectrumRightLabel };
                var applyBtn = new Button
                {
                    Content = "Apply",
                    Style = Application.Current.Resources["AccentButtonStyle"] as Style,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                applyBtn.Click += async (_, _) =>
                {
                    await ViewModel.UpdateLayoutOptionsAsync(o =>
                    {
                        o.SpectrumLeftLabel = leftBox.Text;
                        o.SpectrumRightLabel = rightBox.Text;
                    });
                    flyout.Hide();
                };
                panel.Children.Add(leftBox);
                panel.Children.Add(rightBox);
                panel.Children.Add(applyBtn);
                break;
            }
            case TierListLayout.QuadrantChart:
            {
                var topBox = new TextBox { Header = "Top axis label", Text = opts.QuadrantTopLabel };
                var bottomBox = new TextBox { Header = "Bottom axis label", Text = opts.QuadrantBottomLabel };
                var leftBox = new TextBox { Header = "Left axis label", Text = opts.QuadrantLeftLabel };
                var rightBox = new TextBox { Header = "Right axis label", Text = opts.QuadrantRightLabel };
                var cornersBox = new TextBox
                {
                    Header = "Corner labels (TL, TR, BL, BR)",
                    Text = string.Join(", ", opts.QuadrantCornerLabels)
                };
                var applyBtn = new Button
                {
                    Content = "Apply",
                    Style = Application.Current.Resources["AccentButtonStyle"] as Style,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                applyBtn.Click += async (_, _) =>
                {
                    await ViewModel.UpdateLayoutOptionsAsync(o =>
                    {
                        o.QuadrantTopLabel = topBox.Text;
                        o.QuadrantBottomLabel = bottomBox.Text;
                        o.QuadrantLeftLabel = leftBox.Text;
                        o.QuadrantRightLabel = rightBox.Text;
                        o.QuadrantCornerLabels = cornersBox.Text.Split(',', StringSplitOptions.TrimEntries).ToList();
                    });
                    flyout.Hide();
                };
                panel.Children.Add(topBox);
                panel.Children.Add(bottomBox);
                panel.Children.Add(leftBox);
                panel.Children.Add(rightBox);
                panel.Children.Add(cornersBox);
                panel.Children.Add(applyBtn);
                break;
            }
            default:
                return;
        }

        flyout.ShowAt(anchor);
    }

    private void OnSaveAsTemplateClick(object sender, RoutedEventArgs e) => SaveAsTemplateRequested?.Invoke(this, EventArgs.Empty);
    private void OnExportClick(object sender, RoutedEventArgs e) => ExportRequested?.Invoke(this, EventArgs.Empty);
    private void OnDuplicateListClick(object sender, RoutedEventArgs e) => DuplicateListRequested?.Invoke(this, EventArgs.Empty);
    private void OnDeleteListClick(object sender, RoutedEventArgs e) => DeleteListRequested?.Invoke(this, EventArgs.Empty);

    private async void OnResetAllClick(object sender, RoutedEventArgs e) =>
        await ViewModel.ResetAllToUnrankedAsync();

    private async void OnAddFilesClick(object sender, RoutedEventArgs e)
    {
        var files = await App.Services.FilePicker.PickFilesAsync();
        if (files.Count > 0)
        {
            await ViewModel.AddFilesAsync(files.Select(f => f.Path));
        }
    }

    private async void OnAddTextItemClick(object sender, RoutedEventArgs e)
    {
        var labelBox = new TextBox { PlaceholderText = "Item label" };
        var notesBox = new TextBox { PlaceholderText = "Optional notes", AcceptsReturn = true, Height = 64 };
        var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
        panel.Children.Add(labelBox);
        panel.Children.Add(notesBox);

        var dialog = new ContentDialog
        {
            Title = "Add Text Item",
            Content = panel,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };
        App.Services.ApplyTheme(dialog);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(labelBox.Text))
        {
            await ViewModel.AddTextItemAsync(labelBox.Text, notesBox.Text);
        }
    }

    private void OnTierBadgeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: TierRowViewModel tier } anchor)
        {
            LayoutHelper.ShowTierEditFlyout(anchor, ViewModel, tier);
        }
    }

    private void OnItemTileDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TierItemViewModel item } && item.HasAttachedFile)
        {
            ViewModel.OpenItemFile(item);
        }
    }

    private async void OnLayoutEditItemRequested(object? sender, TierItemViewModel item) =>
        await EditItemAsync(item);

    private async void OnEditItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TierItemViewModel item })
        {
            await EditItemAsync(item);
        }
    }

    private async Task EditItemAsync(TierItemViewModel item)
    {
        var dialog = new EditItemDialog(App.Services, item.Model) { XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.UpdateItemAsync(
                item.Id,
                dialog.ItemLabel,
                dialog.ItemNotes,
                dialog.AssetId,
                dialog.CoverAssetId,
                item.Model.AccentColor);
        }
    }

    private void OnOpenItemFileClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TierItemViewModel item })
        {
            ViewModel.OpenItemFile(item);
        }
    }

    private void OnRevealItemFileClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TierItemViewModel item })
        {
            ViewModel.RevealItemFile(item);
        }
    }

    private async void OnUnrankItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TierItemViewModel item })
        {
            await ViewModel.UnplaceItemAsync(item.Id);
        }
    }

    private async void OnRemoveItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TierItemViewModel item })
        {
            await ViewModel.RemoveItemAsync(item.Id);
        }
    }

    private void OnItemsDragStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.FirstOrDefault() is not TierItemViewModel draggedItem)
        {
            return;
        }

        e.Data.RequestedOperation = DataPackageOperation.Move;
        e.Data.Properties[LayoutHelper.DragItemIdKey] = draggedItem.Id.ToString("D");

        if (sender is FrameworkElement { Tag: Guid tierId })
        {
            e.Data.Properties[LayoutHelper.DragSourceIdKey] = tierId.ToString("D");
        }
        else
        {
            e.Data.Properties[LayoutHelper.DragSourceIdKey] = "unranked";
        }
    }

    private void OnContainerDragOver(object sender, DragEventArgs e) =>
        LayoutHelper.HandleStandardDragOver(e);

    private void OnTierRowDragOver(object sender, DragEventArgs e) => OnContainerDragOver(sender, e);

    private async void OnTierRowDrop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Guid tierId })
        {
            await HandleDropAsync(e, tierId);
        }
    }

    private async void OnContainerDrop(object sender, DragEventArgs e)
    {
        Guid? targetTierId = sender is FrameworkElement { Tag: Guid id } ? id : null;
        await HandleDropAsync(e, targetTierId);
    }

    private async void OnUnrankedDrop(object sender, DragEventArgs e) =>
        await HandleDropAsync(e, targetTierId: null);

    private async Task HandleDropAsync(DragEventArgs e, Guid? targetTierId)
    {
        e.Handled = true;

        if (LayoutHelper.TryGetDroppedItemId(e.DataView, out var itemId))
        {
            if (targetTierId.HasValue)
            {
                await ViewModel.MoveItemAsync(itemId, targetTierId);
            }
            else
            {
                await ViewModel.UnplaceItemAsync(itemId);
            }
            return;
        }

        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            var deferral = e.GetDeferral();
            try
            {
                var items = await e.DataView.GetStorageItemsAsync();
                var paths = items.OfType<StorageFile>().Select(f => f.Path).ToList();
                if (paths.Count > 0)
                {
                    await ViewModel.AddFilesAsync(paths, targetTierId);
                }
            }
            finally
            {
                deferral.Complete();
            }
        }
    }
}
