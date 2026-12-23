using CommunityToolkit.Mvvm.ComponentModel;
using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.ViewModels;

public sealed partial class TierItemViewModel : ObservableObject
{
    public TierItem Model { get; }
    public Guid Id => Model.Id;
    public AssetRecord? AssetRecord { get; private set; }

    [ObservableProperty]
    public partial string Label { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    [ObservableProperty]
    public partial ImageSource? Thumbnail { get; set; }

    [ObservableProperty]
    public partial bool ShowLabel { get; set; } = true;

    [ObservableProperty]
    public partial double TileDimension { get; set; } = 92.0;

    [ObservableProperty]
    public partial string ExtensionBadge { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsImageVisual { get; set; }

    [ObservableProperty]
    public partial bool HasAttachedFile { get; set; }

    [ObservableProperty]
    public partial bool ShowFallbackGlyph { get; set; }

    [ObservableProperty]
    public partial string TooltipText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AccentColorHex { get; set; } = "#4C566A";

    public string DisplayLabel =>
        !string.IsNullOrWhiteSpace(Label)
            ? Label
            : AssetRecord?.OriginalFileName ?? "Item";

    public TierItemViewModel(TierItem model, AssetRecord? assetRecord, bool showLabel, double tileDimension)
    {
        Model = model;
        AssetRecord = assetRecord;
        Label = model.Label;
        Notes = model.Notes ?? string.Empty;
        ShowLabel = showLabel;
        TileDimension = tileDimension;
        AccentColorHex = string.IsNullOrWhiteSpace(model.AccentColor) ? "#4C566A" : model.AccentColor;
        RefreshMetadata();
    }

    public void UpdateDisplayOptions(bool showLabel, double tileDimension)
    {
        ShowLabel = showLabel;
        TileDimension = tileDimension;
    }

    public void RefreshMetadata()
    {
        HasAttachedFile = !string.IsNullOrWhiteSpace(Model.AssetId) && AssetRecord is not null;
        var hasCover = !string.IsNullOrWhiteSpace(Model.CoverAssetId);
        IsImageVisual = hasCover || AssetRecord?.Kind == AssetKind.Image;

        if (AssetRecord is not null && AssetRecord.Kind == AssetKind.File)
        {
            ExtensionBadge = string.IsNullOrWhiteSpace(AssetRecord.Extension)
                ? "FILE"
                : AssetRecord.Extension.TrimStart('.').ToUpperInvariant();
        }
        else
        {
            ExtensionBadge = string.Empty;
        }

        AccentColorHex = string.IsNullOrWhiteSpace(Model.AccentColor) ? "#4C566A" : Model.AccentColor;

        var parts = new List<string> { DisplayLabel };
        if (AssetRecord is not null)
        {
            parts.Add($"File: {AssetRecord.OriginalFileName}");
        }
        if (!string.IsNullOrWhiteSpace(Model.Notes))
        {
            parts.Add(Model.Notes);
        }
        if (HasAttachedFile)
        {
            parts.Add("Double-click to open file");
        }
        TooltipText = string.Join("\n", parts);

        ShowFallbackGlyph = Thumbnail is null;
        OnPropertyChanged(nameof(DisplayLabel));
    }

    public async Task LoadVisualAsync(AppServices services)
    {
        AssetRecord = services.AssetStore.TryGetRecord(Model.AssetId);
        var visualAssetId = !string.IsNullOrWhiteSpace(Model.CoverAssetId)
            ? Model.CoverAssetId
            : Model.AssetId;

        Thumbnail = await services.AssetVisuals.GetThumbnailAsync(visualAssetId);
        RefreshMetadata();
    }
}
