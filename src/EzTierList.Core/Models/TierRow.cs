namespace EzTierList.Core.Models;

public sealed class TierRow
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Tier";
    public string ColorHex { get; set; } = "#8A8F98";
    public List<Guid> ItemIds { get; set; } = [];

    public TierRow Clone() => new()
    {
        Id = Id,
        Name = Name,
        ColorHex = ColorHex,
        ItemIds = [.. ItemIds]
    };
}
