namespace EzTierList.Core.Models;

public sealed class TierTemplate
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled Template";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public string? IconAssetId { get; set; }
    public TierListLayout Layout { get; set; }
    public LayoutOptions LayoutOptions { get; set; } = new();
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public TileSize? DefaultTileSize { get; set; }
    public List<TierDefinition> Tiers { get; set; } = [];
    public List<TierItem> StarterItems { get; set; } = [];

    public HashSet<string> GetReferencedAssetIds() => TierListDocument.CollectAssets(IconAssetId, StarterItems);

    public void Normalize()
    {
        Name = string.IsNullOrWhiteSpace(Name) ? "Untitled Template" : Name;
        Description ??= "";
        Category ??= "";
        if (!Enum.IsDefined(Layout)) Layout = TierListLayout.Classic;
        (LayoutOptions ??= new()).Normalize();
        Tiers = (Tiers ?? []).Where(t => t is not null).ToList();
        foreach (var t in Tiers)
        {
            t.Name ??= "";
            t.Color = string.IsNullOrWhiteSpace(t.Color) ? "#8A8F98" : t.Color;
        }
        StarterItems = (StarterItems ?? []).Where(i => i is not null).ToList();
        foreach (var item in StarterItems)
        {
            item.Label ??= "";
            if (item.CustomSize is { } cs) item.CustomSize = double.IsFinite(cs) ? Math.Round(Math.Clamp(cs, 48, 320)) : null;
        }
    }

    public TierTemplate DeepClone(bool newId = false)
    {
        var now = DateTimeOffset.UtcNow;
        return new()
        {
            SchemaVersion = SchemaVersion, Id = newId ? Guid.NewGuid() : Id, Name = Name, Description = Description, Category = Category,
            IconAssetId = IconAssetId, Layout = Layout, LayoutOptions = (LayoutOptions ?? new()).Clone(),
            CreatedAtUtc = newId ? now : CreatedAtUtc, UpdatedAtUtc = newId ? now : UpdatedAtUtc,
            DefaultTileSize = DefaultTileSize, Tiers = Tiers.Select(t => t.Clone()).ToList(),
            StarterItems = StarterItems.Select(i => i.Clone(newId)).ToList()
        };
    }

    public TierListDocument CreateTierList(string title)
    {
        var now = DateTimeOffset.UtcNow;
        var opts = (LayoutOptions ?? new()).Clone();
        opts.Normalize();
        var doc = new TierListDocument
        {
            Title = string.IsNullOrWhiteSpace(title) ? Name : title.Trim(),
            Description = Description, Category = Category, IconAssetId = IconAssetId, TemplateId = Id,
            Layout = Layout, LayoutOptions = opts, CreatedAtUtc = now, UpdatedAtUtc = now,
            Tiers = Tiers.Select(d => new TierRow { Name = d.Name, ColorHex = d.Color }).ToList()
        };
        if (doc.Layout == TierListLayout.AlignmentChart) doc.EnsureAlignmentDimensions();
        foreach (var s in StarterItems) { var copy = s.Clone(true); doc.Items[copy.Id] = copy; doc.UnrankedItemIds.Add(copy.Id); }
        return doc;
    }

    public static TierTemplate FromTierList(TierListDocument source, string name, string? description, bool includeItems)
    {
        ArgumentNullException.ThrowIfNull(source);
        var now = DateTimeOffset.UtcNow;
        var tpl = new TierTemplate
        {
            Name = string.IsNullOrWhiteSpace(name) ? source.Title : name.Trim(),
            Description = description?.Trim() ?? "", Category = source.Category, IconAssetId = source.IconAssetId,
            Layout = source.Layout, LayoutOptions = (source.LayoutOptions ?? new()).Clone(),
            CreatedAtUtc = now, UpdatedAtUtc = now,
            Tiers = source.Tiers.Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList()
        };
        if (includeItems)
        {
            var seen = new HashSet<Guid>();
            var ordered = source.Tiers.SelectMany(t => t.ItemIds).Concat(source.UnrankedItemIds).Concat(source.Items.Keys);
            foreach (var id in ordered)
                if (seen.Add(id) && source.Items.TryGetValue(id, out var item)) tpl.StarterItems.Add(item.Clone(true));
        }
        return tpl;
    }
}
