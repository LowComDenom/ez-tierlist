using EzTierList.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace EzTierList.App.Views.Layouts;

public sealed partial class QuadrantChartLayoutView : UserControl
{
    private Guid? _draggingItemId;
    private FrameworkElement? _draggingElement;
    private double _dragCurrentX;
    private double _dragCurrentY;
    private double _tileSize = 68;

    public TierListEditorViewModel? ViewModel { get; private set; }
    public event EventHandler<TierItemViewModel>? EditItemRequested;

    public QuadrantChartLayoutView()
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
    private void OnPlaneSizeChanged(object sender, SizeChangedEventArgs e) => Render();

    public void Render()
    {
        ItemsCanvas.Children.Clear();
        if (ViewModel?.Document is null)
        {
            return;
        }

        var doc = ViewModel.Document;
        var opts = doc.LayoutOptions;

        TopLabelText.Text = opts.QuadrantTopLabel;
        BottomLabelText.Text = opts.QuadrantBottomLabel;
        LeftLabelText.Text = opts.QuadrantLeftLabel;
        RightLabelText.Text = opts.QuadrantRightLabel;

        CornerTopLeft.Text = opts.QuadrantCornerLabels.ElementAtOrDefault(0) ?? string.Empty;
        CornerTopRight.Text = opts.QuadrantCornerLabels.ElementAtOrDefault(1) ?? string.Empty;
        CornerBottomLeft.Text = opts.QuadrantCornerLabels.ElementAtOrDefault(2) ?? string.Empty;
        CornerBottomRight.Text = opts.QuadrantCornerLabels.ElementAtOrDefault(3) ?? string.Empty;

        var width = PlaneGrid.ActualWidth;
        var height = PlaneGrid.ActualHeight;
        if (width < 80 || height < 80)
        {
            return;
        }

        _tileSize = Math.Clamp(ViewModel.TileDimension * 0.85, 56, 82);
        var usableW = Math.Max(1, width - _tileSize);
        var usableH = Math.Max(1, height - (_tileSize + (ViewModel.ShowItemLabels ? 18 : 0)));

        foreach (var (itemId, pos) in doc.ItemPositions)
        {
            if (!ViewModel.ItemViewModels.TryGetValue(itemId, out var itemVm))
            {
                continue;
            }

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
                _dragCurrentY = pos.Y;
                ItemsCanvas.CapturePointer(args.Pointer);
                args.Handled = true;
            };

            Canvas.SetLeft(tile, Math.Clamp(pos.X, 0.0, 1.0) * usableW);
            Canvas.SetTop(tile, Math.Clamp(pos.Y, 0.0, 1.0) * usableH);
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
        var usableW = Math.Max(1, PlaneGrid.ActualWidth - _tileSize);
        var labelExtra = ViewModel?.ShowItemLabels == true ? 18 : 0;
        var usableH = Math.Max(1, PlaneGrid.ActualHeight - (_tileSize + labelExtra));

        _dragCurrentX = Math.Clamp((pt.X - _tileSize / 2.0) / usableW, 0.0, 1.0);
        _dragCurrentY = Math.Clamp((pt.Y - _tileSize / 2.0) / usableH, 0.0, 1.0);

        Canvas.SetLeft(_draggingElement, _dragCurrentX * usableW);
        Canvas.SetTop(_draggingElement, _dragCurrentY * usableH);
    }

    private async void OnCanvasPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_draggingItemId.HasValue || ViewModel is null)
        {
            return;
        }

        var id = _draggingItemId.Value;
        var x = _dragCurrentX;
        var y = _dragCurrentY;
        _draggingItemId = null;
        _draggingElement = null;
        ItemsCanvas.ReleasePointerCaptures();

        await ViewModel.SetItemPositionAsync(id, x, y, pushHistory: true);
    }

    private void OnCanvasPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _draggingItemId = null;
        _draggingElement = null;
    }

    private void OnSurfaceDragOver(object sender, DragEventArgs e) =>
        LayoutHelper.HandleStandardDragOver(e, "Place on quadrant chart");

    private async void OnSurfaceDrop(object sender, DragEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        e.Handled = true;
        var pt = e.GetPosition(ItemsCanvas);
        var usableW = Math.Max(1, PlaneGrid.ActualWidth - _tileSize);
        var usableH = Math.Max(1, PlaneGrid.ActualHeight - (_tileSize + (ViewModel.ShowItemLabels ? 18 : 0)));
        var normX = Math.Clamp((pt.X - _tileSize / 2.0) / usableW, 0.0, 1.0);
        var normY = Math.Clamp((pt.Y - _tileSize / 2.0) / usableH, 0.0, 1.0);

        if (LayoutHelper.TryGetDroppedItemId(e.DataView, out var itemId))
        {
            await ViewModel.SetItemPositionAsync(itemId, normX, normY, pushHistory: true);
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var paths = await LayoutHelper.GetDroppedFilePathsAsync(e);
            if (paths.Count > 0)
            {
                await ViewModel.AddFilesAtPositionAsync(paths, normX, normY);
            }
        }
        finally
        {
            deferral.Complete();
        }
    }
}
