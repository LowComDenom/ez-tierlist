using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.Views.Layouts;

public sealed partial class PyramidLayoutView : UserControl
{
    public TierListEditorViewModel? ViewModel { get; private set; }
    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public PyramidLayoutView()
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
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Render();

    public void Render()
    {
        PyramidStack.Children.Clear();
        if (ViewModel is null || !ViewModel.HasDocument)
        {
            return;
        }

        var availWidth = Math.Max(420, PyramidStack.ActualWidth - 8);
        var tierCount = ViewModel.Tiers.Count;
        var tileSize = Math.Min(ViewModel.TileDimension, 84);

        for (var i = 0; i < tierCount; i++)
        {
            var tier = ViewModel.Tiers[i];
            var fraction = tierCount <= 1 ? 1.0 : 0.44 + (0.56 * i / (tierCount - 1));
            var rowWidth = Math.Clamp(availWidth * fraction, 280, availWidth);

            var card = new Border
            {
                Width = rowWidth,
                MinHeight = 84,
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = Application.Current.Resources["EzCardBorderStyle"] as Style,
                AllowDrop = true
            };

            card.DragOver += (_, e) => LayoutHelper.HandleStandardDragOver(e, $"Place in {tier.Name}");
            card.Drop += async (_, e) =>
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
                        await ViewModel.AddFilesAsync(paths, tier.Id);
                    }
                }
                finally
                {
                    deferral.Complete();
                }
            };

            var rowGrid = new Grid();
            rowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rowGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var headerBtn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(10, 5, 10, 5),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(7, 7, 0, 0),
                Background = ColorHelperEx.ToBrush(tier.ColorHex),
                Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
                Content = new TextBlock
                {
                    Text = tier.Name,
                    FontSize = 14,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                }
            };
            ToolTipService.SetToolTip(headerBtn, "Click to edit tier");
            headerBtn.Click += (_, _) => LayoutHelper.ShowTierEditFlyout(headerBtn, ViewModel, tier);
            Grid.SetRow(headerBtn, 0);
            rowGrid.Children.Add(headerBtn);

            var tiles = tier.Items.Select(item => LayoutHelper.BuildCompactTile(
                item,
                tileSize,
                ViewModel.ShowItemLabels,
                it => EditItemRequested?.Invoke(this, it),
                it => ViewModel.OpenItemFile(it),
                it => ViewModel.RevealItemFile(it),
                async it => await ViewModel.MoveItemAsync(it.Id, null),
                async it => await ViewModel.RemoveItemAsync(it.Id),
                tier.Id.ToString("D"))).ToList();

            var body = new Grid { Padding = new Thickness(8, 6, 8, 6), MinHeight = 64 };
            if (tiles.Count == 0)
            {
                body.Children.Add(new TextBlock
                {
                    Text = "Drop items here",
                    FontSize = 11,
                    Opacity = 0.45,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else
            {
                var ic = LayoutHelper.BuildWrappingItemsControl(tiles);
                ic.HorizontalAlignment = HorizontalAlignment.Center;
                body.Children.Add(ic);
            }

            Grid.SetRow(body, 1);
            rowGrid.Children.Add(body);
            card.Child = rowGrid;
            PyramidStack.Children.Add(card);
        }
    }
}
