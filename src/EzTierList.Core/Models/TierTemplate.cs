namespace EzTierList.Core.Models;

public sealed class TierDefinition
{
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = "#8A8F98";

    public TierDefinition Clone() => new()
    {
        Name = Name,
        Color = Color
    };
}

public sealed class TierTemplate
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled Template";
    public string Description { get; set; } = string.Empty;
    public string? IconAssetId { get; set; }
    public TierListLayout Layout { get; set; } = TierListLayout.Classic;
    public LayoutOptions LayoutOptions { get; set; } = new();
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public TileSize? DefaultTileSize { get; set; }
    public List<TierDefinition> Tiers { get; set; } = [];
    public List<TierItem> StarterItems { get; set; } = [];

    public HashSet<string> GetReferencedAssetIds()
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(IconAssetId))
        {
            ids.Add(IconAssetId);
        }

        foreach (var item in StarterItems)
        {
            if (!string.IsNullOrWhiteSpace(item.AssetId))
            {
                ids.Add(item.AssetId);
            }

            if (!string.IsNullOrWhiteSpace(item.CoverAssetId))
            {
                ids.Add(item.CoverAssetId);
            }
        }

        return ids;
    }

    public TierTemplate DeepClone(bool newId = false)
    {
        var now = DateTimeOffset.UtcNow;
        return new TierTemplate
        {
            SchemaVersion = SchemaVersion,
            Id = newId ? Guid.NewGuid() : Id,
            Name = Name,
            Description = Description,
            IconAssetId = IconAssetId,
            Layout = Layout,
            LayoutOptions = (LayoutOptions ?? new LayoutOptions()).Clone(),
            CreatedAtUtc = newId ? now : CreatedAtUtc,
            UpdatedAtUtc = newId ? now : UpdatedAtUtc,
            DefaultTileSize = DefaultTileSize,
            Tiers = Tiers.Select(t => t.Clone()).ToList(),
            StarterItems = StarterItems.Select(i => i.Clone(newId)).ToList()
        };
    }

    public TierListDocument CreateTierList(string title)
    {
        var now = DateTimeOffset.UtcNow;
        var opts = (LayoutOptions ?? new LayoutOptions()).Clone();
        opts.Normalize();

        var doc = new TierListDocument
        {
            SchemaVersion = TierListDocument.CurrentSchemaVersion,
            Id = Guid.NewGuid(),
            Title = string.IsNullOrWhiteSpace(title) ? Name : title.Trim(),
            Description = Description,
            IconAssetId = IconAssetId,
            TemplateId = Id,
            Layout = Layout,
            LayoutOptions = opts,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Tiers = Tiers.Select(def => new TierRow
            {
                Id = Guid.NewGuid(),
                Name = def.Name,
                ColorHex = def.Color,
                ItemIds = []
            }).ToList()
        };

        if (doc.Layout == TierListLayout.AlignmentChart)
        {
            doc.EnsureAlignmentDimensions();
        }

        foreach (var starter in StarterItems)
        {
            var itemCopy = starter.Clone(newId: true);
            doc.Items[itemCopy.Id] = itemCopy;
            doc.UnrankedItemIds.Add(itemCopy.Id);
        }

        return doc;
    }

    public static TierTemplate FromTierList(
        TierListDocument source,
        string name,
        string? description,
        bool includeItems)
    {
        ArgumentNullException.ThrowIfNull(source);

        var now = DateTimeOffset.UtcNow;
        var template = new TierTemplate
        {
            SchemaVersion = CurrentSchemaVersion,
            Id = Guid.NewGuid(),
            Name = string.IsNullOrWhiteSpace(name) ? source.Title : name.Trim(),
            Description = description?.Trim() ?? string.Empty,
            IconAssetId = source.IconAssetId,
            Layout = source.Layout,
            LayoutOptions = (source.LayoutOptions ?? new LayoutOptions()).Clone(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Tiers = source.Tiers.Select(t => new TierDefinition
            {
                Name = t.Name,
                Color = t.ColorHex
            }).ToList()
        };

        if (includeItems)
        {
            var seen = new HashSet<Guid>();
            foreach (var tier in source.Tiers)
            {
                foreach (var itemId in tier.ItemIds)
                {
                    if (seen.Add(itemId) && source.Items.TryGetValue(itemId, out var item))
                    {
                        template.StarterItems.Add(item.Clone(newId: true));
                    }
                }
            }

            foreach (var itemId in source.UnrankedItemIds)
            {
                if (seen.Add(itemId) && source.Items.TryGetValue(itemId, out var item))
                {
                    template.StarterItems.Add(item.Clone(newId: true));
                }
            }

            foreach (var (itemId, item) in source.Items)
            {
                if (seen.Add(itemId))
                {
                    template.StarterItems.Add(item.Clone(newId: true));
                }
            }
        }

        return template;
    }
}
