using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace EzTierList.App.Views.Layouts;

public sealed partial class SpectrumLayoutView : UserControl
{
    private Guid? _draggingItemId;
    private FrameworkElement? _draggingElement;
    private double _dragCurrentX;
    private double _tileSize = 72;

    public TierListEditorViewModel? ViewModel { get; private set; }
    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public SpectrumLayoutView()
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
    private void OnSurfaceSizeChanged(object sender, SizeChangedEventArgs e) => Render();

    public void Render()
    {
        ItemsCanvas.Children.Clear();
        TicksCanvas.Children.Clear();

        if (ViewModel?.Document is null)
        {
            return;
        }

        var doc = ViewModel.Document;
        LeftLabelText.Text = doc.LayoutOptions.SpectrumLeftLabel;
        RightLabelText.Text = doc.LayoutOptions.SpectrumRightLabel;

        var width = SurfaceGrid.ActualWidth;
        var height = Math.Max(220, ItemsCanvas.ActualHeight);
        if (width < 80)
        {
            return;
        }

        _tileSize = Math.Clamp(ViewModel.TileDimension, 58, 86);
        var halfTile = _tileSize / 2.0;

        // Draw subtle 0/25/50/75/100% ticks along the axis.
        for (var i = 0; i <= 4; i++)
        {
            var tx = i * (width / 4.0);
            var tick = new Rectangle
            {
                Width = 2,
                Height = i is 0 or 2 or 4 ? 14 : 8,
                Style = Application.Current.Resources["EzAxisTickRectStyle"] as Style,
                Opacity = i == 2 ? 0.55 : 0.3
            };
            Canvas.SetLeft(tick, tx - 1);
            Canvas.SetTop(tick, i is 0 or 2 or 4 ? 1 : 4);
            TicksCanvas.Children.Add(tick);
        }

        // Draw placed items with subtle vertical stem pins and staggered rows to reduce overlap.
        var placed = doc.ItemPositions
            .Where(kvp => ViewModel.ItemViewModels.ContainsKey(kvp.Key))
            .OrderBy(kvp => kvp.Value.X)
            .ToList();

        var axisY = height - 26;
        for (var i = 0; i < placed.Count; i++)
        {
            var (itemId, pos) = placed[i];
            var itemVm = ViewModel.ItemViewModels[itemId];
            var centerX = Math.Clamp(pos.X, 0.0, 1.0) * Math.Max(1, width - _tileSize) + halfTile;
            var laneOffset = (i % 2) * (_tileSize + 28);
            var tileTop = Math.Max(6, axisY - _tileSize - 38 - laneOffset);

            var stem = new Rectangle
            {
                Width = 2,
                Height = Math.Max(6, axisY - tileTop - 4),
                Style = Application.Current.Resources["EzAxisStemRectStyle"] as Style,
                Opacity = 0.55,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(stem, centerX - 1);
            Canvas.SetTop(stem, tileTop + 4);
            ItemsCanvas.Children.Add(stem);

            var dot = new Ellipse
            {
                Width = 8,
                Height = 8,
                Style = Application.Current.Resources["EzAccentDotEllipseStyle"] as Style,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(dot, centerX - 4);
            Canvas.SetTop(dot, axisY - 4);
            ItemsCanvas.Children.Add(dot);

            var tile = LayoutHelper.BuildCompactTile(
                itemVm,
                _tileSize,
                ViewModel.ShowItemLabels,
                it => EditItemRequested?.Invoke(this, it),
                it => ViewModel.OpenItemFile(it),
                it => ViewModel.RevealItemFile(it),
                async it => await ViewModel.UnplaceItemAsync(it.Id),
                async it => await ViewModel.RemoveItemAsync(it.Id),
                enableNativeDrag: false);

            tile.PointerPressed += (_, args) =>
            {
                if (!args.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                {
                    return;
                }

                _draggingItemId = itemId;
                _draggingElement = tile;
                _dragCurrentX = pos.X;
                ItemsCanvas.CapturePointer(args.Pointer);
                args.Handled = true;
            };

            Canvas.SetLeft(tile, centerX - halfTile);
            Canvas.SetTop(tile, tileTop);
            ItemsCanvas.Children.Add(tile);
        }
    }

    private void OnCanvasPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_draggingItemId.HasValue || _draggingElement is null)
        {
            return;
        }

        var pt = e.GetCurrentPoint(ItemsCanvas).Position;
        var usable = Math.Max(1, SurfaceGrid.ActualWidth - _tileSize);
        var normX = Math.Clamp((pt.X - _tileSize / 2.0) / usable, 0.0, 1.0);
        _dragCurrentX = normX;
        Canvas.SetLeft(_draggingElement, normX * usable);
    }

    private async void OnCanvasPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_draggingItemId.HasValue || ViewModel is null)
        {
            return;
        }

        var id = _draggingItemId.Value;
        var x = _dragCurrentX;
        _draggingItemId = null;
        _draggingElement = null;
        ItemsCanvas.ReleasePointerCaptures();

        await ViewModel.SetItemPositionAsync(id, x, 0.5, pushHistory: true);
    }

    private void OnCanvasPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _draggingItemId = null;
        _draggingElement = null;
    }

    private void OnSurfaceDragOver(object sender, DragEventArgs e) =>
        LayoutHelper.HandleStandardDragOver(e, "Place on spectrum");

    private async void OnSurfaceDrop(object sender, DragEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        e.Handled = true;
        var pt = e.GetPosition(ItemsCanvas);
        var usable = Math.Max(1, SurfaceGrid.ActualWidth - _tileSize);
        var normX = Math.Clamp((pt.X - _tileSize / 2.0) / usable, 0.0, 1.0);

        if (LayoutHelper.TryGetDroppedItemId(e.DataView, out var itemId))
        {
            await ViewModel.SetItemPositionAsync(itemId, normX, 0.5, pushHistory: true);
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var paths = await LayoutHelper.GetDroppedFilePathsAsync(e);
            if (paths.Count > 0)
            {
                await ViewModel.AddFilesAtPositionAsync(paths, normX, 0.5);
            }
        }
        finally
        {
            deferral.Complete();
        }
    }
}
