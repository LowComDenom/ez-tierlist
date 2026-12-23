using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.Views.Layouts;

public sealed partial class BracketLayoutView : UserControl
{
    public TierListEditorViewModel? ViewModel { get; private set; }
    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public BracketLayoutView()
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
        RoundsStack.Children.Clear();
        if (ViewModel?.Document is null)
        {
            return;
        }

        var doc = ViewModel.Document;
        var roundCount = doc.GetBracketRoundCount();

        for (var r = 0; r <= roundCount; r++)
        {
            var isChampion = r == roundCount;
            var slotsInRound = 1 << (roundCount - r);

            var columnPanel = new StackPanel
            {
                Width = isChampion ? 220 : 210,
                Spacing = 10
            };

            columnPanel.Children.Add(new TextBlock
            {
                Text = GetRoundTitle(r, roundCount),
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Opacity = isChampion ? 0.95 : 0.7,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            });

            var slotsArea = new Grid();
            var matchCount = isChampion ? 1 : Math.Max(1, slotsInRound / 2);

            for (var m = 0; m < matchCount; m++)
            {
                slotsArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            }

            if (isChampion)
            {
                var champKey = TierListDocument.MakeBracketSlotKey(r, 0);
                var champCard = BuildSlotCard(champKey, isChampion: true, canAdvance: false);
                champCard.VerticalAlignment = VerticalAlignment.Center;
                slotsArea.Children.Add(champCard);
            }
            else
            {
                for (var m = 0; m < matchCount; m++)
                {
                    var slotAKey = TierListDocument.MakeBracketSlotKey(r, m * 2);
                    var slotBKey = TierListDocument.MakeBracketSlotKey(r, m * 2 + 1);

                    var matchCard = new Border
                    {
                        Padding = new Thickness(6),
                        Margin = new Thickness(0, 6, 0, 6),
                        VerticalAlignment = VerticalAlignment.Center,
                        Style = Application.Current.Resources["EzSecondaryCardBorderStyle"] as Style
                    };

                    var pairStack = new StackPanel { Spacing = 4 };
                    pairStack.Children.Add(BuildSlotCard(slotAKey, isChampion: false, canAdvance: true));
                    pairStack.Children.Add(BuildSlotCard(slotBKey, isChampion: false, canAdvance: true));
                    matchCard.Child = pairStack;

                    Grid.SetRow(matchCard, m);
                    slotsArea.Children.Add(matchCard);
                }
            }

            // Scale minimum height evenly so rounds center vertically into a classic tournament tree.
            slotsArea.MinHeight = Math.Max(220, (1 << roundCount) * 62);
            columnPanel.Children.Add(slotsArea);
            RoundsStack.Children.Add(columnPanel);
        }
    }

    private Border BuildSlotCard(string slotKey, bool isChampion, bool canAdvance)
    {
        var doc = ViewModel!.Document!;
        var hasOccupant = doc.BracketSlots.TryGetValue(slotKey, out var itemId) &&
                          ViewModel.ItemViewModels.TryGetValue(itemId, out _);
        var occupant = hasOccupant ? ViewModel.ItemViewModels[itemId] : null;

        var border = new Border
        {
            MinHeight = isChampion ? 76 : 48,
            Padding = new Thickness(8, 6, 8, 6),
            Style = Application.Current.Resources[isChampion ? "EzBracketChampionBorderStyle" : "EzCardBorderStyle"] as Style,
            CornerRadius = new CornerRadius(6),
            AllowDrop = true
        };

        border.DragOver += (_, e) => LayoutHelper.HandleStandardDragOver(e, isChampion ? "Crown champion" : "Place entrant");
        border.Drop += async (_, e) =>
        {
            e.Handled = true;
            if (LayoutHelper.TryGetDroppedItemId(e.DataView, out var droppedId))
            {
                await ViewModel.SetBracketSlotAsync(slotKey, droppedId);
                return;
            }

            var deferral = e.GetDeferral();
            try
            {
                var paths = await LayoutHelper.GetDroppedFilePathsAsync(e);
                if (paths.Count > 0)
                {
                    await ViewModel.AddFilesToBracketSlotAsync(slotKey, paths);
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        if (occupant is null)
        {
            var emptyStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (isChampion)
            {
                emptyStack.Children.Add(new FontIcon { Glyph = "\uE734", FontSize = 14, Foreground = ColorHelperEx.ToBrush("#E5C07B") });
            }
            emptyStack.Children.Add(new TextBlock
            {
                Text = isChampion ? "Champion" : "Empty slot",
                FontSize = 11,
                Opacity = 0.45
            });
            border.Child = emptyStack;
            return border;
        }

        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isChampion ? 40 : 32) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var thumbSize = isChampion ? 40 : 32;
        var thumb = new Border
        {
            Width = thumbSize,
            Height = thumbSize,
            CornerRadius = new CornerRadius(5),
            Background = occupant.Thumbnail is null ? ColorHelperEx.ToBrush(occupant.AccentColorHex) : null
        };
        if (occupant.Thumbnail is not null)
        {
            thumb.Child = new Image { Source = occupant.Thumbnail, Stretch = Stretch.UniformToFill };
        }
        else
        {
            thumb.Opacity = 0.85;
            thumb.Child = new FontIcon
            {
                Glyph = isChampion ? "\uE734" : (occupant.HasAttachedFile ? "\uE8A5" : "\uE8D2"),
                FontSize = 14,
                Foreground = ColorHelperEx.GetContrastBrush(occupant.AccentColorHex)
            };
        }
        Grid.SetColumn(thumb, 0);
        row.Children.Add(thumb);

        var label = new TextBlock
        {
            Text = occupant.DisplayLabel,
            FontSize = isChampion ? 14 : 12,
            FontWeight = isChampion ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(label, 1);
        row.Children.Add(label);

        if (canAdvance)
        {
            var advBtn = new Button
            {
                Padding = new Thickness(6, 4, 6, 4),
                Content = new FontIcon { Glyph = "\uE72A", FontSize = 11 }
            };
            ToolTipService.SetToolTip(advBtn, "Advance winner to next round");
            advBtn.Click += async (_, _) => await ViewModel.AdvanceBracketSlotAsync(slotKey);
            Grid.SetColumn(advBtn, 2);
            row.Children.Add(advBtn);
        }
        else if (isChampion)
        {
            var trophy = new FontIcon
            {
                Glyph = "\uE734",
                FontSize = 16,
                Foreground = ColorHelperEx.ToBrush("#E5C07B"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(trophy, 2);
            row.Children.Add(trophy);
        }

        border.Child = row;
        ToolTipService.SetToolTip(border, occupant.TooltipText);
        LayoutHelper.StartItemDrag(border, occupant, slotKey);

        border.DoubleTapped += (_, e) =>
        {
            e.Handled = true;
            if (occupant.HasAttachedFile) ViewModel.OpenItemFile(occupant);
            else EditItemRequested?.Invoke(this, occupant);
        };

        var flyout = new MenuFlyout();
        App.Services.ApplyTheme(flyout);
        if (canAdvance)
        {
            var advMi = new MenuFlyoutItem { Text = "Advance winner", Icon = new FontIcon { Glyph = "\uE72A" } };
            advMi.Click += async (_, _) => await ViewModel.AdvanceBracketSlotAsync(slotKey);
            flyout.Items.Add(advMi);
            flyout.Items.Add(new MenuFlyoutSeparator());
        }
        var editMi = new MenuFlyoutItem { Text = "Edit item...", Icon = new FontIcon { Glyph = "\uE70F" } };
        editMi.Click += (_, _) => EditItemRequested?.Invoke(this, occupant);
        flyout.Items.Add(editMi);
        var openMi = new MenuFlyoutItem { Text = "Open file", Icon = new FontIcon { Glyph = "\uE8E5" }, IsEnabled = occupant.HasAttachedFile };
        openMi.Click += (_, _) => ViewModel.OpenItemFile(occupant);
        flyout.Items.Add(openMi);
        var clearMi = new MenuFlyoutItem { Text = "Clear slot", Icon = new FontIcon { Glyph = "\uE74B" } };
        clearMi.Click += async (_, _) => await ViewModel.ClearBracketSlotAsync(slotKey);
        flyout.Items.Add(clearMi);
        var removeMi = new MenuFlyoutItem { Text = "Remove item", Icon = new FontIcon { Glyph = "\uE74D" } };
        removeMi.Click += async (_, _) => await ViewModel.RemoveItemAsync(occupant.Id);
        flyout.Items.Add(removeMi);
        border.ContextFlyout = flyout;

        return border;
    }

    private static string GetRoundTitle(int round, int roundCount)
    {
        var remaining = roundCount - round;
        return remaining switch
        {
            0 => "Champion",
            1 => "Finals",
            2 => "Semifinals",
            3 => "Quarterfinals",
            _ => $"Round {round + 1}"
        };
    }
}
