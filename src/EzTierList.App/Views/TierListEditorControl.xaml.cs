using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace EzTierList.App.Views;

public sealed partial class TierListEditorControl : UserControl
{
    private const string DragItemIdKey = "EzTierItemId";
    private const string DragSourceIdKey = "EzTierSourceId";

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(TierListEditorViewModel),
            typeof(TierListEditorControl),
            new PropertyMetadata(null));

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

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(labelBox.Text))
        {
            await ViewModel.AddTextItemAsync(labelBox.Text, notesBox.Text);
        }
    }

    private void OnTierBadgeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TierRowViewModel tier } anchor)
        {
            return;
        }

        var nameBox = new TextBox { Header = "Tier name", Text = tier.Name };
        var picker = new ColorPicker
        {
            Color = ColorHelperEx.ParseHex(tier.ColorHex),
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorSliderVisible = true,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true
        };

        var flyout = new Flyout();

        var applyBtn = new Button
        {
            Content = "Apply",
            Style = Application.Current.Resources["AccentButtonStyle"] as Style,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        applyBtn.Click += (_, _) =>
        {
            ViewModel.UpdateTier(tier.Id, nameBox.Text, ColorHelperEx.ToHex(picker.Color));
            flyout.Hide();
        };

        var actionsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var moveUpBtn = new Button { Content = "Move Up" };
        moveUpBtn.Click += async (_, _) =>
        {
            flyout.Hide();
            await ViewModel.MoveTierAsync(tier.Id, -1);
        };
        var moveDownBtn = new Button { Content = "Move Down" };
        moveDownBtn.Click += async (_, _) =>
        {
            flyout.Hide();
            await ViewModel.MoveTierAsync(tier.Id, 1);
        };
        actionsRow.Children.Add(moveUpBtn);
        actionsRow.Children.Add(moveDownBtn);

        var dangerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var clearBtn = new Button { Content = "Clear Row" };
        clearBtn.Click += async (_, _) =>
        {
            flyout.Hide();
            await ViewModel.ClearTierAsync(tier.Id);
        };
        var deleteBtn = new Button { Content = "Delete Tier" };
        deleteBtn.Click += async (_, _) =>
        {
            flyout.Hide();
            await ViewModel.DeleteTierAsync(tier.Id);
        };
        dangerRow.Children.Add(clearBtn);
        dangerRow.Children.Add(deleteBtn);

        var panel = new StackPanel { Spacing = 10, Width = 280 };
        panel.Children.Add(nameBox);
        panel.Children.Add(picker);
        panel.Children.Add(applyBtn);
        panel.Children.Add(actionsRow);
        panel.Children.Add(dangerRow);

        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }

    private void OnItemTileDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TierItemViewModel item } && item.HasAttachedFile)
        {
            ViewModel.OpenItemFile(item);
        }
    }

    private async void OnEditItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TierItemViewModel item })
        {
            return;
        }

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
            await ViewModel.MoveItemAsync(item.Id, null);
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
        e.Data.Properties[DragItemIdKey] = draggedItem.Id.ToString("D");

        if (sender is FrameworkElement { Tag: Guid tierId })
        {
            e.Data.Properties[DragSourceIdKey] = tierId.ToString("D");
        }
        else
        {
            e.Data.Properties[DragSourceIdKey] = "unranked";
        }
    }

    private void OnContainerDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Properties.ContainsKey(DragItemIdKey))
        {
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = "Move here";
            e.Handled = true;
        }
        else if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Attach file(s)";
            e.Handled = true;
        }
    }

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

        if (e.DataView.Properties.TryGetValue(DragItemIdKey, out var rawItemId) &&
            rawItemId is string itemIdStr &&
            Guid.TryParse(itemIdStr, out var itemId))
        {
            await ViewModel.MoveItemAsync(itemId, targetTierId);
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
