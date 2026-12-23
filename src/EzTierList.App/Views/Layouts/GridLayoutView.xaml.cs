using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.Views.Layouts;

public sealed partial class GridLayoutView : UserControl
{
    public TierListEditorViewModel? ViewModel { get; private set; }
    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public GridLayoutView()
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
        BucketsGrid.Children.Clear();
        BucketsGrid.ColumnDefinitions.Clear();
        BucketsGrid.RowDefinitions.Clear();

        if (ViewModel?.Document is null)
        {
            return;
        }

        var cols = Math.Clamp(ViewModel.Document.LayoutOptions.GridColumns, 2, 4);
        var rows = (int)Math.Ceiling(ViewModel.Tiers.Count / (double)cols);
        var tileSize = Math.Min(ViewModel.TileDimension, 88);

        for (var c = 0; c < cols; c++)
        {
            BucketsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
        for (var r = 0; r < rows; r++)
        {
            BucketsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var i = 0; i < ViewModel.Tiers.Count; i++)
        {
            var tier = ViewModel.Tiers[i];
            var card = new Border
            {
                MinHeight = 160,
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

            var inner = new Grid();
            inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var headerBtn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(12, 8, 12, 8),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(7, 7, 0, 0),
                Background = ColorHelperEx.ToBrush(tier.ColorHex),
                Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex)
            };
            var headerGrid = new Grid();
            headerGrid.Children.Add(new TextBlock
            {
                Text = tier.Name,
                FontSize = 15,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            headerGrid.Children.Add(new TextBlock
            {
                Text = tier.Items.Count.ToString(),
                FontSize = 12,
                Opacity = 0.85,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            });
            headerBtn.Content = headerGrid;
            headerBtn.Click += (_, _) => LayoutHelper.ShowTierEditFlyout(headerBtn, ViewModel, tier);
            Grid.SetRow(headerBtn, 0);
            inner.Children.Add(headerBtn);

            var body = new Grid { Padding = new Thickness(10) };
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

            if (tiles.Count == 0)
            {
                body.Children.Add(new TextBlock
                {
                    Text = "Drop items here",
                    FontSize = 12,
                    Opacity = 0.45,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else
            {
                body.Children.Add(LayoutHelper.BuildWrappingItemsControl(tiles));
            }

            Grid.SetRow(body, 1);
            inner.Children.Add(body);
            card.Child = inner;

            Grid.SetRow(card, i / cols);
            Grid.SetColumn(card, i % cols);
            BucketsGrid.Children.Add(card);
        }
    }
}
