namespace EzTierList.Core.Models;

public sealed class TierListSummary
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int TierCount { get; init; }
    public int ItemCount { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public List<TierDefinition> TiersPreview { get; init; } = [];
}

public sealed class TierListDocument
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "Untitled Tier List";
    public string Description { get; set; } = string.Empty;
    public Guid? TemplateId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<TierRow> Tiers { get; set; } = [];
    public List<Guid> UnrankedItemIds { get; set; } = [];
    public Dictionary<Guid, TierItem> Items { get; set; } = [];

    public TierListSummary ToSummary() => new()
    {
        Id = Id,
        Title = Title,
        Description = Description,
        TierCount = Tiers.Count,
        ItemCount = Items.Count,
        UpdatedAtUtc = UpdatedAtUtc,
        TiersPreview = Tiers.Select(t => new TierDefinition
        {
            Name = t.Name,
            Color = t.ColorHex
        }).ToList()
    };

    public TierListDocument DeepClone()
    {
        return new TierListDocument
        {
            SchemaVersion = SchemaVersion,
            Id = Id,
            Title = Title,
            Description = Description,
            TemplateId = TemplateId,
            CreatedAtUtc = CreatedAtUtc,
            UpdatedAtUtc = UpdatedAtUtc,
            Tiers = Tiers.Select(t => t.Clone()).ToList(),
            UnrankedItemIds = [.. UnrankedItemIds],
            Items = Items.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone())
        };
    }

    public HashSet<string> GetReferencedAssetIds()
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Items.Values)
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

    public void Touch() => UpdatedAtUtc = DateTimeOffset.UtcNow;

    public void AddItem(TierItem item, Guid? targetTierId = null, int? insertIndex = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        Items[item.Id] = item;

        var targetList = ResolveTargetList(targetTierId);
        targetList.Remove(item.Id);

        if (insertIndex.HasValue)
        {
            var clamped = Math.Clamp(insertIndex.Value, 0, targetList.Count);
            targetList.Insert(clamped, item.Id);
        }
        else
        {
            targetList.Add(item.Id);
        }

        Touch();
    }

    public bool MoveItem(Guid itemId, Guid? targetTierId, int? insertIndex = null)
    {
        if (!Items.ContainsKey(itemId))
        {
            return false;
        }

        var targetList = ResolveTargetList(targetTierId);
        var existingIndexInTarget = targetList.IndexOf(itemId);

        if (existingIndexInTarget >= 0)
        {
            targetList.RemoveAt(existingIndexInTarget);
            var targetIdx = insertIndex ?? targetList.Count;
            if (insertIndex.HasValue && existingIndexInTarget < insertIndex.Value)
            {
                targetIdx--;
            }

            targetIdx = Math.Clamp(targetIdx, 0, targetList.Count);
            targetList.Insert(targetIdx, itemId);
            Touch();
            return true;
        }

        RemoveItemIdFromAllLists(itemId);

        if (insertIndex.HasValue)
        {
            var clamped = Math.Clamp(insertIndex.Value, 0, targetList.Count);
            targetList.Insert(clamped, itemId);
        }
        else
        {
            targetList.Add(itemId);
        }

        Touch();
        return true;
    }

    public bool RemoveItem(Guid itemId)
    {
        RemoveItemIdFromAllLists(itemId);
        var removed = Items.Remove(itemId);
        if (removed)
        {
            Touch();
        }

        return removed;
    }

    public bool DeleteTier(Guid tierId)
    {
        var index = Tiers.FindIndex(t => t.Id == tierId);
        if (index < 0)
        {
            return false;
        }

        var tier = Tiers[index];
        foreach (var itemId in tier.ItemIds)
        {
            if (Items.ContainsKey(itemId) && !UnrankedItemIds.Contains(itemId))
            {
                UnrankedItemIds.Add(itemId);
            }
        }

        Tiers.RemoveAt(index);
        Touch();
        return true;
    }

    public bool ClearTier(Guid tierId)
    {
        var tier = Tiers.FirstOrDefault(t => t.Id == tierId);
        if (tier is null || tier.ItemIds.Count == 0)
        {
            return false;
        }

        foreach (var itemId in tier.ItemIds)
        {
            if (Items.ContainsKey(itemId) && !UnrankedItemIds.Contains(itemId))
            {
                UnrankedItemIds.Add(itemId);
            }
        }

        tier.ItemIds.Clear();
        Touch();
        return true;
    }

    public void ResetAllItemsToUnranked()
    {
        foreach (var tier in Tiers)
        {
            foreach (var itemId in tier.ItemIds)
            {
                if (Items.ContainsKey(itemId) && !UnrankedItemIds.Contains(itemId))
                {
                    UnrankedItemIds.Add(itemId);
                }
            }

            tier.ItemIds.Clear();
        }

        // Ensure any orphaned item in Items dictionary is also present in unranked.
        foreach (var itemId in Items.Keys)
        {
            if (!UnrankedItemIds.Contains(itemId))
            {
                UnrankedItemIds.Add(itemId);
            }
        }

        Touch();
    }

    public bool MoveTier(Guid tierId, int delta)
    {
        if (delta == 0)
        {
            return false;
        }

        var currentIndex = Tiers.FindIndex(t => t.Id == tierId);
        if (currentIndex < 0)
        {
            return false;
        }

        var newIndex = Math.Clamp(currentIndex + delta, 0, Tiers.Count - 1);
        if (newIndex == currentIndex)
        {
            return false;
        }

        var tier = Tiers[currentIndex];
        Tiers.RemoveAt(currentIndex);
        Tiers.Insert(newIndex, tier);
        Touch();
        return true;
    }

    public void NormalizeIntegrity()
    {
        var seen = new HashSet<Guid>();

        foreach (var tier in Tiers)
        {
            tier.ItemIds = tier.ItemIds
                .Where(id => Items.ContainsKey(id) && seen.Add(id))
                .ToList();
        }

        UnrankedItemIds = UnrankedItemIds
            .Where(id => Items.ContainsKey(id) && seen.Add(id))
            .ToList();

        foreach (var id in Items.Keys)
        {
            if (seen.Add(id))
            {
                UnrankedItemIds.Add(id);
            }
        }
    }

    private List<Guid> ResolveTargetList(Guid? targetTierId)
    {
        if (!targetTierId.HasValue)
        {
            return UnrankedItemIds;
        }

        var tier = Tiers.FirstOrDefault(t => t.Id == targetTierId.Value);
        return tier?.ItemIds ?? UnrankedItemIds;
    }

    private void RemoveItemIdFromAllLists(Guid itemId)
    {
        UnrankedItemIds.RemoveAll(id => id == itemId);
        foreach (var tier in Tiers)
        {
            tier.ItemIds.RemoveAll(id => id == itemId);
        }
    }
}
