namespace EzTierList.Core.Models;

public sealed class TierItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Label { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? AssetId { get; set; }
    public string? CoverAssetId { get; set; }
    public string? AccentColor { get; set; }

    public TierItem Clone(bool newId = false) => new()
    {
        Id = newId ? Guid.NewGuid() : Id,
        Label = Label,
        Notes = Notes,
        AssetId = AssetId,
        CoverAssetId = CoverAssetId,
        AccentColor = AccentColor
    };
}
