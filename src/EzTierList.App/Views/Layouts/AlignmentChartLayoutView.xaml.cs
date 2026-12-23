using EzTierList.App.Services;
using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.Views.Layouts;

public sealed partial class AlignmentChartLayoutView : UserControl
{
    public TierListEditorViewModel? ViewModel { get; private set; }
    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public AlignmentChartLayoutView()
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
        MatrixGrid.Children.Clear();
        MatrixGrid.ColumnDefinitions.Clear();
        MatrixGrid.RowDefinitions.Clear();

        if (ViewModel?.Document is null)
        {
            return;
        }

        var opts = ViewModel.Document.LayoutOptions;
        var cols = opts.AlignmentColumns;
        var rows = opts.AlignmentRows;
        var tileSize = Math.Min(ViewModel.TileDimension, 74);

        MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        for (var c = 0; c < cols.Count; c++)
        {
            MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 170 });
        }

        MatrixGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var r = 0; r < rows.Count; r++)
        {
            MatrixGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 132 });
        }

        // Column headers
        for (var c = 0; c < cols.Count; c++)
        {
            var header = new Border
            {
                Padding = new Thickness(8, 6, 8, 6),
                Style = Application.Current.Resources["EzSubtlePillBorderStyle"] as Style,
                Child = new TextBlock
                {
                    Text = cols[c],
                    FontSize = 13,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            Grid.SetRow(header, 0);
            Grid.SetColumn(header, c + 1);
            MatrixGrid.Children.Add(header);
        }

        // Row headers + cells
        for (var r = 0; r < rows.Count; r++)
        {
            var rowHeader = new Border
            {
                Padding = new Thickness(8, 6, 8, 6),
                Style = Application.Current.Resources["EzSubtlePillBorderStyle"] as Style,
                Child = new TextBlock
                {
                    Text = rows[r],
                    FontSize = 13,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center
                }
            };
            Grid.SetRow(rowHeader, r + 1);
            Grid.SetColumn(rowHeader, 0);
            MatrixGrid.Children.Add(rowHeader);

            for (var c = 0; c < cols.Count; c++)
            {
                var tierIndex = r * cols.Count + c;
                if (tierIndex >= ViewModel.Tiers.Count)
                {
                    continue;
                }

                var tier = ViewModel.Tiers[tierIndex];

                var cellCard = new Border
                {
                    MinHeight = 132,
                    Style = Application.Current.Resources["EzCardBorderStyle"] as Style,
                    AllowDrop = true
                };

                cellCard.DragOver += (_, e) => LayoutHelper.HandleStandardDragOver(e, $"Place in {tier.Name}");
                cellCard.Drop += async (_, e) =>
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

                var cellHeaderBtn = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Padding = new Thickness(6, 4, 6, 4),
                    BorderThickness = new Thickness(0),
                    CornerRadius = new CornerRadius(7, 7, 0, 0),
                    Background = ColorHelperEx.ToBrush(tier.ColorHex),
                    Foreground = ColorHelperEx.GetContrastBrush(tier.ColorHex),
                    Content = new TextBlock
                    {
                        Text = tier.Name,
                        FontSize = 11,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                ToolTipService.SetToolTip(cellHeaderBtn, "Click to edit cell label & color");
                cellHeaderBtn.Click += (_, _) => LayoutHelper.ShowTierEditFlyout(cellHeaderBtn, ViewModel, tier, allowReorderAndDelete: false);
                Grid.SetRow(cellHeaderBtn, 0);
                inner.Children.Add(cellHeaderBtn);

                var body = new Grid { Padding = new Thickness(6) };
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
                        Text = "Drop here",
                        FontSize = 11,
                        Opacity = 0.4,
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
                cellCard.Child = inner;

                Grid.SetRow(cellCard, r + 1);
                Grid.SetColumn(cellCard, c + 1);
                MatrixGrid.Children.Add(cellCard);
            }
        }
    }
}
