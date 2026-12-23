using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.Views.Layouts;

public sealed partial class RankedListLayoutView : UserControl
{
    public TierListEditorViewModel? ViewModel { get; private set; }
    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public RankedListLayoutView()
    {
        InitializeComponent();
    }

    public void Bind(TierListEditorViewModel vm)
    {
        if (ViewModel is not null)
        {
            ViewModel.LayoutSurfaceInvalidated -= OnInvalidated;
        }

        ViewModel = vm;
        ViewModel.LayoutSurfaceInvalidated += OnInvalidated;
        Render();
    }

    private void OnInvalidated(object? sender, EventArgs e) => Render();

    public void Render()
    {
        RanksStack.Children.Clear();
        if (ViewModel is null || !ViewModel.HasDocument)
        {
            return;
        }

        foreach (var tier in ViewModel.Tiers)
        {
            var occupant = tier.Items.FirstOrDefault();

            var rowCard = new Border
            {
                MinWidth = 480,
                Width = 760,
                MinHeight = 76,
                Style = Application.Current.Resources["EzCardBorderStyle"] as Style,
                AllowDrop = true
            };

            rowCard.DragOver += (_, e) => LayoutHelper.HandleStandardDragOver(
                e,
                occupant is not null ? $"Swap / place in {tier.Name}" : $"Place in {tier.Name}");
            rowCard.Drop += async (_, e) =>
            {
                e.Handled = true;
                if (LayoutHelper.TryGetDroppedItemId(e.DataView, out var itemId))
                {
                    await ViewModel.MoveItemAsync(itemId, tier.Id);
                    return;
                }

                var deferral = e.GetDeferral();
                try
                {
                    var paths = await LayoutHelper.GetDroppedFilePathsAsync(e);
                    if (paths.Count > 0)
                    {
                        await ViewModel.AddFilesAsync(new[] { paths[0] }, tier.Id);
                    }
                }
                finally
                {
                    deferral.Complete();
                }
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var badgeBtn = new Button
            {
                Width = 82,
                MinHeight = 74,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(7, 0, 0, 7),
                Background = ColorHelperEx.ToBrush(tier.ColorHex),
                Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
                Content = new TextBlock
                {
                    Text = tier.Name,
                    FontSize = 18,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                }
            };
            ToolTipService.SetToolTip(badgeBtn, "Click to edit rank");
            badgeBtn.Click += (_, _) => LayoutHelper.ShowTierEditFlyout(badgeBtn, ViewModel, tier);
            Grid.SetColumn(badgeBtn, 0);
            grid.Children.Add(badgeBtn);

            var slot = new Grid { Padding = new Thickness(12, 8, 12, 8) };
            if (occupant is null)
            {
                slot.Children.Add(new TextBlock
                {
                    Text = $"Drop one item for {tier.Name} (dragging between ranks swaps)",
                    FontSize = 12,
                    Opacity = 0.48,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else
            {
                var content = new Grid { ColumnSpacing = 12, Background = ColorHelperEx.ToBrush("#00000000") };
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var thumbBorder = new Border
                {
                    Width = 56,
                    Height = 56,
                    Style = Application.Current.Resources["EzSubtlePillBorderStyle"] as Style
                };
                if (occupant.Thumbnail is null)
                {
                    thumbBorder.Background = ColorHelperEx.ToBrush(occupant.AccentColorHex);
                }
                if (occupant.Thumbnail is not null)
                {
                    thumbBorder.Child = new Image { Source = occupant.Thumbnail, Stretch = Stretch.UniformToFill };
                }
                else
                {
                    thumbBorder.Opacity = 0.85;
                    thumbBorder.Child = new FontIcon
                    {
                        Glyph = occupant.HasAttachedFile ? "\uE8A5" : "\uE8D2",
                        FontSize = 20,
                        Foreground = ColorHelperEx.GetContrastBrush(occupant.AccentColorHex)
                    };
                }
                Grid.SetColumn(thumbBorder, 0);
                content.Children.Add(thumbBorder);

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
                infoStack.Children.Add(new TextBlock
                {
                    Text = occupant.DisplayLabel,
                    FontSize = 15,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                if (!string.IsNullOrWhiteSpace(occupant.Notes))
                {
                    infoStack.Children.Add(new TextBlock
                    {
                        Text = occupant.Notes,
                        FontSize = 12,
                        Opacity = 0.7,
                        MaxLines = 2,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextWrapping = TextWrapping.Wrap
                    });
                }
                Grid.SetColumn(infoStack, 1);
                content.Children.Add(infoStack);

                if (!string.IsNullOrWhiteSpace(occupant.ExtensionBadge))
                {
                    var extBadge = new Border
                    {
                        Padding = new Thickness(6, 2, 6, 2),
                        Style = Application.Current.Resources["EzSmallBadgeBorderStyle"] as Style,
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock { Text = occupant.ExtensionBadge, FontSize = 10, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }
                    };
                    Grid.SetColumn(extBadge, 2);
                    content.Children.Add(extBadge);
                }

                LayoutHelper.StartItemDrag(content, occupant, tier.Id.ToString("D"));
                ToolTipService.SetToolTip(content, occupant.TooltipText);

                content.DoubleTapped += (_, _) =>
                {
                    if (occupant.HasAttachedFile) ViewModel.OpenItemFile(occupant);
                    else EditItemRequested?.Invoke(this, occupant);
                };

                var flyout = new MenuFlyout();
                App.Services.ApplyTheme(flyout);
                var editMi = new MenuFlyoutItem { Text = "Edit item...", Icon = new FontIcon { Glyph = "\uE70F" } };
                editMi.Click += (_, _) => EditItemRequested?.Invoke(this, occupant);
                flyout.Items.Add(editMi);
                var openMi = new MenuFlyoutItem { Text = "Open file", Icon = new FontIcon { Glyph = "\uE8E5" }, IsEnabled = occupant.HasAttachedFile };
                openMi.Click += (_, _) => ViewModel.OpenItemFile(occupant);
                flyout.Items.Add(openMi);
                var revealMi = new MenuFlyoutItem { Text = "Show in Explorer", Icon = new FontIcon { Glyph = "\uE838" }, IsEnabled = occupant.HasAttachedFile };
                revealMi.Click += (_, _) => ViewModel.RevealItemFile(occupant);
                flyout.Items.Add(revealMi);
                flyout.Items.Add(new MenuFlyoutSeparator());
                var unrankMi = new MenuFlyoutItem { Text = "Move to unranked", Icon = new FontIcon { Glyph = "\uE74B" } };
                unrankMi.Click += async (_, _) => await ViewModel.MoveItemAsync(occupant.Id, null);
                flyout.Items.Add(unrankMi);
                var removeMi = new MenuFlyoutItem { Text = "Remove", Icon = new FontIcon { Glyph = "\uE74D" } };
                removeMi.Click += async (_, _) => await ViewModel.RemoveItemAsync(occupant.Id);
                flyout.Items.Add(removeMi);
                content.ContextFlyout = flyout;

                slot.Children.Add(content);
            }

            Grid.SetColumn(slot, 1);
            grid.Children.Add(slot);
            rowCard.Child = grid;
            RanksStack.Children.Add(rowCard);
        }
    }
}
