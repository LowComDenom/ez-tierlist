using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace EzTierList.App.Views.Layouts;

public static class LayoutHelper
{
    public const string DragItemIdKey = "EzTierItemId";
    public const string DragSourceIdKey = "EzTierSourceId";

    public static bool TryGetDroppedItemId(DataPackageView dataView, out Guid itemId)
    {
        itemId = Guid.Empty;
        if (dataView.Properties.TryGetValue(DragItemIdKey, out var raw) &&
            raw is string str &&
            Guid.TryParse(str, out itemId))
        {
            return true;
        }

        return false;
    }

    public static async Task<List<string>> GetDroppedFilePathsAsync(DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return [];
        }

        var items = await e.DataView.GetStorageItemsAsync();
        return items.OfType<StorageFile>().Select(f => f.Path).ToList();
    }

    public static void HandleStandardDragOver(DragEventArgs e, string moveCaption = "Move here", string copyCaption = "Attach file(s)")
    {
        if (e.DataView.Properties.ContainsKey(DragItemIdKey))
        {
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = moveCaption;
            e.Handled = true;
        }
        else if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = copyCaption;
            e.Handled = true;
        }
    }

    public static void StartItemDrag(UIElement element, TierItemViewModel item, string sourceTag)
    {
        element.CanDrag = true;
        element.DragStarting += (_, args) =>
        {
            args.Data.RequestedOperation = DataPackageOperation.Move;
            args.Data.Properties[DragItemIdKey] = item.Id.ToString("D");
            args.Data.Properties[DragSourceIdKey] = sourceTag;
        };
    }

    public static Border BuildCompactTile(
        TierItemViewModel item,
        double size,
        bool showLabel,
        Action<TierItemViewModel> onEdit,
        Action<TierItemViewModel> onOpen,
        Action<TierItemViewModel> onReveal,
        Action<TierItemViewModel> onUnrank,
        Action<TierItemViewModel> onRemove,
        string? dragSourceTag = null,
        bool enableNativeDrag = true,
        string? extraMenuText = null,
        Action<TierItemViewModel>? extraMenuAction = null)
    {
        var border = new Border
        {
            Width = size,
            Style = Application.Current.Resources["EzTileBorderStyle"] as Style
        };
        ToolTipService.SetToolTip(border, item.TooltipText);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(size) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var visual = new Grid { Width = size, Height = size };

        if (item.Thumbnail is null)
        {
            visual.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = ColorHelperEx.ToBrush(item.AccentColorHex),
                Opacity = 0.24
            });

            if (item.HasAttachedFile)
            {
                visual.Children.Add(new FontIcon
                {
                    Glyph = "\uE8A5",
                    FontSize = Math.Max(16, size * 0.28),
                    Opacity = 0.85,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else
            {
                visual.Children.Add(new TextBlock
                {
                    Text = item.DisplayLabel,
                    FontSize = size < 72 ? 10 : 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.Medium,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = 3,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(4, 2, 4, 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
        }
        else
        {
            visual.Children.Add(new Image
            {
                Source = item.Thumbnail,
                Stretch = Stretch.UniformToFill
            });
        }

        if (!string.IsNullOrWhiteSpace(item.ExtensionBadge))
        {
            var badge = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(3),
                Padding = new Thickness(4, 1, 4, 1),
                CornerRadius = new CornerRadius(4),
                Background = ColorHelperEx.ToBrush("#CC18181B"),
                Child = new TextBlock
                {
                    Text = item.ExtensionBadge,
                    FontSize = 9,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = ColorHelperEx.ToBrush("#FFFFFF")
                }
            };
            visual.Children.Add(badge);
        }

        Grid.SetRow(visual, 0);
        grid.Children.Add(visual);

        if (showLabel)
        {
            var label = new TextBlock
            {
                Text = item.DisplayLabel,
                FontSize = 11,
                Padding = new Thickness(4, 2, 4, 3),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetRow(label, 1);
            grid.Children.Add(label);
        }

        border.Child = grid;

        if (enableNativeDrag)
        {
            StartItemDrag(border, item, dragSourceTag ?? "layout");
        }

        border.DoubleTapped += (_, e) =>
        {
            e.Handled = true;
            if (item.HasAttachedFile)
            {
                onOpen(item);
            }
            else
            {
                onEdit(item);
            }
        };

        var flyout = new MenuFlyout();
        App.Services.ApplyTheme(flyout);

        if (!string.IsNullOrWhiteSpace(extraMenuText) && extraMenuAction is not null)
        {
            var extraItem = new MenuFlyoutItem { Text = extraMenuText, Icon = new FontIcon { Glyph = "\uE72A" } };
            extraItem.Click += (_, _) => extraMenuAction(item);
            flyout.Items.Add(extraItem);
            flyout.Items.Add(new MenuFlyoutSeparator());
        }

        var editItem = new MenuFlyoutItem { Text = "Edit item...", Icon = new FontIcon { Glyph = "\uE70F" } };
        editItem.Click += (_, _) => onEdit(item);
        flyout.Items.Add(editItem);

        var openItem = new MenuFlyoutItem { Text = "Open file", Icon = new FontIcon { Glyph = "\uE8E5" }, IsEnabled = item.HasAttachedFile };
        openItem.Click += (_, _) => onOpen(item);
        flyout.Items.Add(openItem);

        var revealItem = new MenuFlyoutItem { Text = "Show in Explorer", Icon = new FontIcon { Glyph = "\uE838" }, IsEnabled = item.HasAttachedFile };
        revealItem.Click += (_, _) => onReveal(item);
        flyout.Items.Add(revealItem);

        flyout.Items.Add(new MenuFlyoutSeparator());

        var unrankItem = new MenuFlyoutItem { Text = "Move to unranked", Icon = new FontIcon { Glyph = "\uE74B" } };
        unrankItem.Click += (_, _) => onUnrank(item);
        flyout.Items.Add(unrankItem);

        var removeItem = new MenuFlyoutItem { Text = "Remove", Icon = new FontIcon { Glyph = "\uE74D" } };
        removeItem.Click += (_, _) => onRemove(item);
        flyout.Items.Add(removeItem);

        border.ContextFlyout = flyout;
        return border;
    }

    public static void ShowTierEditFlyout(
        FrameworkElement anchor,
        TierListEditorViewModel vm,
        TierRowViewModel tier,
        bool allowReorderAndDelete = true)
    {
        var nameBox = new TextBox { Header = "Label", Text = tier.Name };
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
        App.Services.ApplyTheme(flyout);

        var applyBtn = new Button
        {
            Content = "Apply",
            Style = Application.Current.Resources["AccentButtonStyle"] as Style,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        applyBtn.Click += (_, _) =>
        {
            vm.UpdateTier(tier.Id, nameBox.Text, ColorHelperEx.ToHex(picker.Color));
            flyout.Hide();
        };

        var panel = new StackPanel { Spacing = 10, Width = 280 };
        panel.Children.Add(nameBox);
        panel.Children.Add(picker);
        panel.Children.Add(applyBtn);

        if (allowReorderAndDelete)
        {
            var actionsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var moveUpBtn = new Button { Content = "Move Up" };
            moveUpBtn.Click += async (_, _) =>
            {
                flyout.Hide();
                await vm.MoveTierAsync(tier.Id, -1);
            };
            var moveDownBtn = new Button { Content = "Move Down" };
            moveDownBtn.Click += async (_, _) =>
            {
                flyout.Hide();
                await vm.MoveTierAsync(tier.Id, 1);
            };
            actionsRow.Children.Add(moveUpBtn);
            actionsRow.Children.Add(moveDownBtn);
            panel.Children.Add(actionsRow);
        }

        var clearRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var clearBtn = new Button { Content = "Clear" };
        clearBtn.Click += async (_, _) =>
        {
            flyout.Hide();
            await vm.ClearTierAsync(tier.Id);
        };
        clearRow.Children.Add(clearBtn);

        if (allowReorderAndDelete)
        {
            var deleteBtn = new Button { Content = "Delete Tier" };
            deleteBtn.Click += async (_, _) =>
            {
                flyout.Hide();
                await vm.DeleteTierAsync(tier.Id);
            };
            clearRow.Children.Add(deleteBtn);
        }

        panel.Children.Add(clearRow);
        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }

    public static StackPanel BuildWrapItemsPanel(IEnumerable<UIElement> children)
    {
        var panel = new StackPanel { Spacing = 6 };
        foreach (var child in children)
        {
            panel.Children.Add(child);
        }
        return panel;
    }

    public static ItemsControl BuildWrappingItemsControl(IEnumerable<UIElement> tiles)
    {
        var gridView = new GridView
        {
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = false,
            ItemsSource = tiles.ToList()
        };
        ScrollViewer.SetVerticalScrollMode(gridView, ScrollMode.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(gridView, ScrollBarVisibility.Disabled);

        var style = new Style(typeof(GridViewItem));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 6)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0.0));
        style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0.0));
        gridView.ItemContainerStyle = style;

        return gridView;
    }
}
