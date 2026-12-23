using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.Views;

public sealed class LibraryCardBuilder
{
    public static Border Build(
        LibraryCardViewModel card,
        double height,
        Action<LibraryCardViewModel> onPrimary,
        Action<LibraryCardViewModel>? onEdit,
        Action<LibraryCardViewModel> onDuplicate,
        Action<LibraryCardViewModel> onExport,
        Action<LibraryCardViewModel> onDelete,
        bool isSelectionMode = false,
        Action<LibraryCardViewModel>? onToggleSelect = null,
        Action<LibraryCardViewModel>? onDeleteWithAssets = null)
    {
        var border = new Border
        {
            Width = 336, Height = height,
            Style = UiHelpers.Styled(isSelectionMode && card.IsSelected ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle"),
            Padding = new(isSelectionMode && card.IsSelected ? 13 : 14)
        };
        var root = new Grid { RowSpacing = 10 };
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });

        // Row 0: Optional checkbox + Tier color strip + layout badge
        var top = new Grid { ColumnSpacing = 6 };
        CheckBox? chk = null;
        var stripCol = 0;
        if (isSelectionMode)
        {
            top.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            chk = new CheckBox { IsChecked = card.IsSelected, MinWidth = 0, Padding = new(0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            top.Children.Add(chk);
            stripCol = 1;
        }
        top.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
        foreach (var t in card.Tiers)
            strip.Children.Add(new Border
            {
                Height = 22, MinWidth = 28, Padding = new(6, 0, 6, 0), CornerRadius = new(4),
                Background = ColorHelperEx.ToBrush(t.Color),
                Child = new TextBlock { Text = t.Name, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = ColorHelperEx.GetContrastBrush(t.Color), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
        var stripScroll = new ScrollViewer { HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, IsHitTestVisible = !isSelectionMode, Content = strip };
        Grid.SetColumn(stripScroll, stripCol); top.Children.Add(stripScroll);
        var badge = new Border { Style = UiHelpers.Styled("EzSmallBadgeBorderStyle"), BorderThickness = new(1), Padding = new(7, 2, 7, 2), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = card.LayoutBadge, FontSize = 10, FontWeight = FontWeights.SemiBold, Opacity = 0.82 } };
        var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrWhiteSpace(card.Category))
            badges.Children.Add(new Border { Style = UiHelpers.Styled("EzSmallBadgeBorderStyle"), BorderThickness = new(1), Padding = new(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = card.Category, FontSize = 10, Opacity = 0.78, MaxWidth = 88, TextTrimming = TextTrimming.CharacterEllipsis } });
        badges.Children.Add(badge);
        Grid.SetColumn(badges, stripCol + 1); top.Children.Add(badges);
        root.Children.Add(top);

        // Row 1: 76x76 icon + details
        var mid = new Grid { ColumnSpacing = 14 };
        mid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        mid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var iconImg = new Image { Source = card.IconImage, Stretch = Stretch.UniformToFill };
        var iconBox = new Border { Width = 76, Height = 76, CornerRadius = new(10), VerticalAlignment = VerticalAlignment.Center, Style = UiHelpers.Styled("EzTileBorderStyle"), Visibility = card.HasIcon ? Visibility.Visible : Visibility.Collapsed, Child = iconImg };
        System.ComponentModel.PropertyChangedEventHandler onPropChanged = (_, e) =>
        {
            if (e.PropertyName is nameof(card.IconImage) or nameof(card.HasIcon))
            { iconImg.Source = card.IconImage; iconBox.Visibility = card.HasIcon ? Visibility.Visible : Visibility.Collapsed; }
            else if (isSelectionMode && e.PropertyName == nameof(card.IsSelected))
            {
                border.Style = UiHelpers.Styled(card.IsSelected ? "EzSelectedCardBorderStyle" : "EzCardBorderStyle");
                border.Padding = new(card.IsSelected ? 13 : 14);
                if (chk is not null) chk.IsChecked = card.IsSelected;
            }
        };
        card.PropertyChanged += onPropChanged;
        border.Unloaded += (_, _) => card.PropertyChanged -= onPropChanged;
        mid.Children.Add(iconBox);

        var info = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock { Text = card.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrWhiteSpace(card.Description))
        {
            var desc = new TextBlock { Text = card.Description, FontSize = 12, Opacity = 0.72, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTipService.SetToolTip(desc, card.Description);
            info.Children.Add(desc);
        }
        info.Children.Add(new TextBlock { Text = card.MetaText, FontSize = 11, Opacity = 0.62, Margin = new(0, 4, 0, 0) });
        if (!string.IsNullOrWhiteSpace(card.SubMetaText)) info.Children.Add(new TextBlock { Text = card.SubMetaText, FontSize = 11, Opacity = 0.5 });
        Grid.SetColumn(info, 1); mid.Children.Add(info);
        Grid.SetRow(mid, 1); root.Children.Add(mid);

        // Row 2: Primary button + overflow menu
        var actions = new Grid { ColumnSpacing = 6, Opacity = isSelectionMode ? 0.35 : 1.0, IsHitTestVisible = !isSelectionMode };
        actions.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        actions.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var primary = new Button { Style = UiHelpers.Styled("AccentButtonStyle"), HorizontalAlignment = HorizontalAlignment.Stretch, Content = card.PrimaryButtonText };
        primary.Click += (_, _) => onPrimary(card);
        actions.Children.Add(primary);

        var menu = new MenuFlyout(); App.Services.ApplyTheme(menu);
        if (onEdit is not null) menu.Items.Add(UiHelpers.MenuItem("Edit", "\uE70F", () => onEdit(card)));
        menu.Items.Add(UiHelpers.MenuItem("Duplicate", "\uE8C8", () => onDuplicate(card)));
        menu.Items.Add(UiHelpers.MenuItem("Export .zip", "\uEDE1", () => onExport(card)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(UiHelpers.MenuItem("Delete", "\uE74D", () => onDelete(card)));
        if (onDeleteWithAssets is not null)
            menu.Items.Add(UiHelpers.MenuItem("Delete list & stored items", "\uE74D", () => onDeleteWithAssets(card)));
        var more = new Button { Padding = new(8, 6, 8, 6), Content = new FontIcon { Glyph = "\uE712", FontSize = 14 }, Flyout = menu };
        ToolTipService.SetToolTip(more, "More actions");
        Grid.SetColumn(more, 1); actions.Children.Add(more);
        Grid.SetRow(actions, 2); root.Children.Add(actions);

        if (isSelectionMode) border.Tapped += (_, _) => onToggleSelect?.Invoke(card);
        border.Child = root;
        return border;
    }

    public static GridView CreateGrid()
    {
        var gv = new GridView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false };
        var st = new Style(typeof(GridViewItem));
        st.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 12, 12)));
        st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        st.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        st.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Stretch));
        gv.ItemContainerStyle = st;
        return gv;
    }
}
