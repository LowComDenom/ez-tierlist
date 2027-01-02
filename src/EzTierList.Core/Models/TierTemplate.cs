namespace EzTierList.Core.Models;

public sealed class TierTemplate {
    public const int CurrentSchemaVersion = 1;
    public int SchemaVersion { get; set; } = CurrentSchemaVersion; public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled Template"; public string Description { get; set; } = ""; public string Category { get; set; } = "";
    public string? IconAssetId { get; set; } public TierListLayout Layout { get; set; } public LayoutOptions LayoutOptions { get; set; } = new();
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow; public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public TileSize? DefaultTileSize { get; set; } public List<TierDefinition> Tiers { get; set; } = []; public List<TierItem> StarterItems { get; set; } = [];

    public HashSet<string> GetReferencedAssetIds() => TierListDocument.CollectAssets(IconAssetId, StarterItems);

    public void Normalize() {
        Name = string.IsNullOrWhiteSpace(Name) ? "Untitled Template" : Name; Description ??= ""; Category ??= "";
        if (!Enum.IsDefined(Layout)) Layout = TierListLayout.Classic;
        (LayoutOptions ??= new()).Normalize();
        Tiers = (Tiers ?? []).Where(t => t is not null).ToList();
        foreach (var t in Tiers) { t.Name ??= ""; t.Color = string.IsNullOrWhiteSpace(t.Color) ? "#8A8F98" : t.Color; }
        StarterItems = (StarterItems ?? []).Where(i => i is not null).ToList();
        foreach (var item in StarterItems) item.Normalize();
    }

    public TierTemplate DeepClone(bool newId = false) {
        var c = (TierTemplate)MemberwiseClone();
        if (newId) { c.Id = Guid.NewGuid(); c.CreatedAtUtc = c.UpdatedAtUtc = DateTimeOffset.UtcNow; }
        c.LayoutOptions = (LayoutOptions ?? new()).Clone(); c.Tiers = Tiers.Select(t => t.Clone()).ToList(); c.StarterItems = StarterItems.Select(i => i.Clone(newId)).ToList();
        return c;
    }

    public TierListDocument CreateTierList(string title) {
        var (now, opts) = (DateTimeOffset.UtcNow, (LayoutOptions ?? new()).Clone()); opts.Normalize();
        var doc = new TierListDocument {
            Title = string.IsNullOrWhiteSpace(title) ? Name : title.Trim(), Description = Description, Category = Category, IconAssetId = IconAssetId,
            TemplateId = Id, Layout = Layout, LayoutOptions = opts, CreatedAtUtc = now, UpdatedAtUtc = now, Tiers = Tiers.Select(d => new TierRow { Name = d.Name, ColorHex = d.Color }).ToList()
        };
        if (doc.Layout == TierListLayout.AlignmentChart) doc.EnsureAlignmentDimensions();
        foreach (var s in StarterItems) { var c = s.Clone(true); doc.Items[c.Id] = c; doc.UnrankedItemIds.Add(c.Id); }
        return doc;
    }

    public static TierTemplate FromTierList(TierListDocument src, string name, string? desc, bool includeItems) {
        ArgumentNullException.ThrowIfNull(src);
        var now = DateTimeOffset.UtcNow;
        var tpl = new TierTemplate {
            Name = string.IsNullOrWhiteSpace(name) ? src.Title : name.Trim(), Description = desc?.Trim() ?? "", Category = src.Category, IconAssetId = src.IconAssetId,
            Layout = src.Layout, LayoutOptions = (src.LayoutOptions ?? new()).Clone(), CreatedAtUtc = now, UpdatedAtUtc = now,
            Tiers = src.Tiers.Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList()
        };
        if (includeItems) {
            var seen = new HashSet<Guid>();
            foreach (var id in src.Tiers.SelectMany(t => t.ItemIds).Concat(src.UnrankedItemIds).Concat(src.Items.Keys))
                if (seen.Add(id) && src.Items.TryGetValue(id, out var item)) tpl.StarterItems.Add(item.Clone(true));
        }
        return tpl;
    }
}
