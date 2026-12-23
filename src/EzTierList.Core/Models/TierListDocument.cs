namespace EzTierList.Core.Models;

public sealed class TierListSummary
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string? IconAssetId { get; init; }
    public TierListLayout Layout { get; init; } = TierListLayout.Classic;
    public int TierCount { get; init; }
    public int ItemCount { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public List<TierDefinition> TiersPreview { get; init; } = [];
}

public sealed class TierListDocument
{
    public const int CurrentSchemaVersion = 1;

    private static readonly string[] AlignmentFallbackPalette =
    [
        "#98C379", "#81A1C1", "#B48EAD",
        "#E5C07B", "#8A8F98", "#E59A6B",
        "#61AFEF", "#D97A7E", "#E06C75"
    ];

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "Untitled Tier List";
    public string Description { get; set; } = string.Empty;
    public string? IconAssetId { get; set; }
    public Guid? TemplateId { get; set; }
    public TierListLayout Layout { get; set; } = TierListLayout.Classic;
    public LayoutOptions LayoutOptions { get; set; } = new();
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<TierRow> Tiers { get; set; } = [];
    public List<Guid> UnrankedItemIds { get; set; } = [];
    public Dictionary<Guid, TierItem> Items { get; set; } = [];
    public Dictionary<Guid, ItemPosition> ItemPositions { get; set; } = [];
    public Dictionary<string, Guid> BracketSlots { get; set; } = [];

    public TierListSummary ToSummary() => new()
    {
        Id = Id,
        Title = Title,
        Description = Description,
        IconAssetId = IconAssetId,
        Layout = Layout,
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
            IconAssetId = IconAssetId,
            TemplateId = TemplateId,
            Layout = Layout,
            LayoutOptions = (LayoutOptions ?? new LayoutOptions()).Clone(),
            CreatedAtUtc = CreatedAtUtc,
            UpdatedAtUtc = UpdatedAtUtc,
            Tiers = Tiers.Select(t => t.Clone()).ToList(),
            UnrankedItemIds = [.. UnrankedItemIds],
            Items = Items.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone()),
            ItemPositions = ItemPositions.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone()),
            BracketSlots = new Dictionary<string, Guid>(BracketSlots, StringComparer.OrdinalIgnoreCase)
        };
    }

    public HashSet<string> GetReferencedAssetIds()
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(IconAssetId))
        {
            ids.Add(IconAssetId);
        }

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

        if (Layout == TierListLayout.RankedList && targetTierId.HasValue)
        {
            var targetTier = Tiers.FirstOrDefault(t => t.Id == targetTierId.Value);
            if (targetTier is not null)
            {
                if (targetTier.ItemIds.Count > 0 && targetTier.ItemIds[0] != item.Id)
                {
                    var occupant = targetTier.ItemIds[0];
                    if (!UnrankedItemIds.Contains(occupant))
                    {
                        UnrankedItemIds.Add(occupant);
                    }
                }

                targetTier.ItemIds = [item.Id];
                UnrankedItemIds.Remove(item.Id);
                Touch();
                return;
            }
        }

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

        // Remove from continuous/bracket structures if moving into a tier or unranked pool.
        ItemPositions.Remove(itemId);
        RemoveItemFromBracketSlots(itemId);

        if (Layout == TierListLayout.RankedList && targetTierId.HasValue)
        {
            var targetTier = Tiers.FirstOrDefault(t => t.Id == targetTierId.Value);
            if (targetTier is not null)
            {
                var sourceTier = Tiers.FirstOrDefault(t => t.ItemIds.Contains(itemId));
                if (sourceTier is not null && sourceTier.Id == targetTier.Id)
                {
                    return true;
                }

                if (targetTier.ItemIds.Count > 0)
                {
                    var occupantId = targetTier.ItemIds[0];
                    if (sourceTier is not null)
                    {
                        // Swap between ranked slots.
                        sourceTier.ItemIds = [occupantId];
                        targetTier.ItemIds = [itemId];
                    }
                    else
                    {
                        // Dropping from Unranked bumps the existing occupant to Unranked.
                        RemoveItemIdFromAllLists(itemId);
                        targetTier.ItemIds = [itemId];
                        if (!UnrankedItemIds.Contains(occupantId))
                        {
                            UnrankedItemIds.Add(occupantId);
                        }
                    }
                }
                else
                {
                    RemoveItemIdFromAllLists(itemId);
                    targetTier.ItemIds = [itemId];
                }

                Touch();
                return true;
            }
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
        ItemPositions.Remove(itemId);
        RemoveItemFromBracketSlots(itemId);
        var removed = Items.Remove(itemId);
        if (removed)
        {
            Touch();
        }

        return removed;
    }

    public bool UnplaceItem(Guid itemId)
    {
        if (!Items.ContainsKey(itemId))
        {
            return false;
        }

        RemoveItemIdFromAllLists(itemId);
        ItemPositions.Remove(itemId);
        RemoveItemFromBracketSlots(itemId);
        if (!UnrankedItemIds.Contains(itemId))
        {
            UnrankedItemIds.Add(itemId);
        }

        Touch();
        return true;
    }

    public bool SetItemPosition(Guid itemId, double x, double y)
    {
        if (!Items.ContainsKey(itemId))
        {
            return false;
        }

        RemoveItemIdFromAllLists(itemId);
        RemoveItemFromBracketSlots(itemId);

        ItemPositions[itemId] = new ItemPosition
        {
            X = Math.Clamp(x, 0.0, 1.0),
            Y = Math.Clamp(y, 0.0, 1.0)
        };

        Touch();
        return true;
    }

    public static string MakeBracketSlotKey(int round, int slot) => $"r{round}_s{slot}";

    public static bool TryParseBracketSlotKey(string key, out int round, out int slot)
    {
        round = -1;
        slot = -1;
        if (string.IsNullOrWhiteSpace(key) || !key.StartsWith('r'))
        {
            return false;
        }

        var parts = key[1..].Split("_s", StringSplitOptions.None);
        return parts.Length == 2 &&
               int.TryParse(parts[0], out round) &&
               int.TryParse(parts[1], out slot) &&
               round >= 0 && slot >= 0;
    }

    public int GetBracketRoundCount()
    {
        LayoutOptions ??= new LayoutOptions();
        var size = LayoutOptions.BracketSize switch
        {
            <= 4 => 4,
            <= 8 => 8,
            _ => 16
        };
        return size switch
        {
            4 => 2,
            8 => 3,
            _ => 4
        };
    }

    public bool IsValidBracketSlot(int round, int slot)
    {
        var roundCount = GetBracketRoundCount();
        if (round < 0 || round > roundCount)
        {
            return false;
        }

        var slotsInRound = 1 << (roundCount - round);
        return slot >= 0 && slot < slotsInRound;
    }

    public bool SetBracketSlot(string slotKey, Guid itemId)
    {
        if (!Items.ContainsKey(itemId) ||
            !TryParseBracketSlotKey(slotKey, out var round, out var slot) ||
            !IsValidBracketSlot(round, slot))
        {
            return false;
        }

        var normalizedKey = MakeBracketSlotKey(round, slot);
        var hasPrevious = BracketSlots.TryGetValue(normalizedKey, out var previousId);

        if (hasPrevious && previousId == itemId)
        {
            return true;
        }

        // Prevent duplicate entrants in Round 0 by moving/swapping from any existing Round-0 slot.
        if (round == 0)
        {
            var existingRound0Key = BracketSlots
                .FirstOrDefault(kvp =>
                    kvp.Value == itemId &&
                    TryParseBracketSlotKey(kvp.Key, out var r, out _) &&
                    r == 0)
                .Key;

            if (existingRound0Key is not null && existingRound0Key != normalizedKey)
            {
                ClearDownstreamAncestorMatches(existingRound0Key, itemId);
                if (hasPrevious)
                {
                    BracketSlots[existingRound0Key] = previousId;
                }
                else
                {
                    BracketSlots.Remove(existingRound0Key);
                }
            }
        }

        if (hasPrevious)
        {
            ClearDownstreamAncestorMatches(normalizedKey, previousId);
        }

        BracketSlots[normalizedKey] = itemId;
        RemoveItemIdFromAllLists(itemId);
        ItemPositions.Remove(itemId);

        if (hasPrevious && !BracketSlots.Values.Contains(previousId) && !UnrankedItemIds.Contains(previousId))
        {
            UnrankedItemIds.Add(previousId);
        }

        Touch();
        return true;
    }

    public bool AdvanceBracketSlot(string slotKey)
    {
        if (!TryParseBracketSlotKey(slotKey, out var round, out var slot) ||
            !IsValidBracketSlot(round, slot))
        {
            return false;
        }

        var roundCount = GetBracketRoundCount();
        if (round >= roundCount)
        {
            return false;
        }

        var normalizedKey = MakeBracketSlotKey(round, slot);
        if (!BracketSlots.TryGetValue(normalizedKey, out var itemId))
        {
            return false;
        }

        var nextKey = MakeBracketSlotKey(round + 1, slot / 2);
        if (BracketSlots.TryGetValue(nextKey, out var previousWinner) && previousWinner != itemId)
        {
            ClearDownstreamAncestorMatches(nextKey, previousWinner);
        }

        BracketSlots[nextKey] = itemId;
        Touch();
        return true;
    }

    public bool ClearBracketSlot(string slotKey)
    {
        if (!TryParseBracketSlotKey(slotKey, out var round, out var slot))
        {
            return false;
        }

        var normalizedKey = MakeBracketSlotKey(round, slot);
        if (!BracketSlots.TryGetValue(normalizedKey, out var removedId))
        {
            return false;
        }

        BracketSlots.Remove(normalizedKey);
        ClearDownstreamAncestorMatches(normalizedKey, removedId);

        if (Items.ContainsKey(removedId) &&
            !BracketSlots.Values.Contains(removedId) &&
            !UnrankedItemIds.Contains(removedId))
        {
            UnrankedItemIds.Add(removedId);
        }

        Touch();
        return true;
    }

    public void SetBracketSize(int size)
    {
        LayoutOptions ??= new LayoutOptions();
        LayoutOptions.BracketSize = size switch
        {
            <= 4 => 4,
            <= 8 => 8,
            _ => 16
        };

        var invalidKeys = BracketSlots.Keys
            .Where(k => !TryParseBracketSlotKey(k, out var r, out var s) || !IsValidBracketSlot(r, s))
            .ToList();

        foreach (var k in invalidKeys)
        {
            BracketSlots.Remove(k);
        }

        NormalizeIntegrity();
        Touch();
    }

    public void EnsureAlignmentDimensions()
    {
        LayoutOptions ??= new LayoutOptions();
        LayoutOptions.Normalize();

        var cols = LayoutOptions.AlignmentColumns;
        var rows = LayoutOptions.AlignmentRows;
        var needed = rows.Count * cols.Count;

        if (Tiers.Count < needed)
        {
            for (var i = Tiers.Count; i < needed; i++)
            {
                var r = i / cols.Count;
                var c = i % cols.Count;
                var name = string.Equals(rows[r], cols[c], StringComparison.OrdinalIgnoreCase)
                    ? $"True {rows[r]}"
                    : $"{cols[c]} {rows[r]}";
                Tiers.Add(new TierRow
                {
                    Id = Guid.NewGuid(),
                    Name = name,
                    ColorHex = AlignmentFallbackPalette[i % AlignmentFallbackPalette.Length]
                });
            }
        }
        else if (Tiers.Count > needed)
        {
            for (var i = needed; i < Tiers.Count; i++)
            {
                foreach (var itemId in Tiers[i].ItemIds)
                {
                    if (Items.ContainsKey(itemId) && !UnrankedItemIds.Contains(itemId))
                    {
                        UnrankedItemIds.Add(itemId);
                    }
                }
            }

            Tiers.RemoveRange(needed, Tiers.Count - needed);
        }
    }

    public void EnforceRankedListConstraint()
    {
        foreach (var tier in Tiers)
        {
            if (tier.ItemIds.Count <= 1)
            {
                continue;
            }

            var extras = tier.ItemIds.Skip(1).ToList();
            tier.ItemIds = [tier.ItemIds[0]];
            foreach (var extra in extras)
            {
                if (Items.ContainsKey(extra) && !UnrankedItemIds.Contains(extra))
                {
                    UnrankedItemIds.Add(extra);
                }
            }
        }
    }

    public void SwitchLayout(TierListLayout newLayout)
    {
        if (Layout == newLayout)
        {
            return;
        }

        var oldLayout = Layout;
        LayoutOptions ??= new LayoutOptions();
        LayoutOptions.Normalize();

        if (newLayout is TierListLayout.Spectrum or TierListLayout.QuadrantChart)
        {
            SeedPositionsFromCurrentState(oldLayout, newLayout);
            foreach (var tier in Tiers)
            {
                tier.ItemIds.Clear();
            }
            BracketSlots.Clear();
            Layout = newLayout;
        }
        else if (newLayout == TierListLayout.Bracket)
        {
            // Move non-bracket items into Unranked Pool ready to drag into Round 1.
            foreach (var tier in Tiers)
            {
                tier.ItemIds.Clear();
            }
            ItemPositions.Clear();
            Layout = newLayout;
        }
        else
        {
            // Switching to a discrete tier layout (Classic, Pyramid, Grid, RankedList, AlignmentChart).
            if (Tiers.Count == 0)
            {
                Tiers = CreateDefaultTiersForLayout(newLayout);
            }

            Layout = newLayout;
            if (newLayout == TierListLayout.AlignmentChart)
            {
                EnsureAlignmentDimensions();
            }

            if (ItemPositions.Count > 0)
            {
                MapPositionsIntoTiers(oldLayout);
                ItemPositions.Clear();
            }

            if (BracketSlots.Count > 0)
            {
                MapBracketIntoTiers();
                BracketSlots.Clear();
            }

            if (newLayout == TierListLayout.RankedList)
            {
                EnforceRankedListConstraint();
            }
        }

        NormalizeIntegrity();
        Touch();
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

        ItemPositions.Clear();
        BracketSlots.Clear();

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
        LayoutOptions ??= new LayoutOptions();
        LayoutOptions.Normalize();
        ItemPositions ??= [];
        BracketSlots ??= [];

        if (Layout is TierListLayout.Spectrum or TierListLayout.QuadrantChart)
        {
            var validPosKeys = ItemPositions.Keys.Where(id => !Items.ContainsKey(id)).ToList();
            foreach (var k in validPosKeys)
            {
                ItemPositions.Remove(k);
            }

            foreach (var (id, pos) in ItemPositions)
            {
                pos.X = Math.Clamp(pos.X, 0.0, 1.0);
                pos.Y = Math.Clamp(pos.Y, 0.0, 1.0);
            }

            var placed = new HashSet<Guid>(ItemPositions.Keys);
            UnrankedItemIds = UnrankedItemIds
                .Where(id => Items.ContainsKey(id) && placed.Add(id))
                .ToList();

            foreach (var id in Items.Keys)
            {
                if (placed.Add(id))
                {
                    UnrankedItemIds.Add(id);
                }
            }

            return;
        }

        if (Layout == TierListLayout.Bracket)
        {
            var invalidSlots = BracketSlots
                .Where(kvp =>
                    !Items.ContainsKey(kvp.Value) ||
                    !TryParseBracketSlotKey(kvp.Key, out var r, out var s) ||
                    !IsValidBracketSlot(r, s))
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var key in invalidSlots)
            {
                BracketSlots.Remove(key);
            }

            var inBracket = new HashSet<Guid>(BracketSlots.Values);
            var seen = new HashSet<Guid>(inBracket);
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

            return;
        }

        var seenTier = new HashSet<Guid>();
        foreach (var tier in Tiers)
        {
            tier.ItemIds = tier.ItemIds
                .Where(id => Items.ContainsKey(id) && seenTier.Add(id))
                .ToList();
        }

        UnrankedItemIds = UnrankedItemIds
            .Where(id => Items.ContainsKey(id) && seenTier.Add(id))
            .ToList();

        foreach (var id in Items.Keys)
        {
            if (seenTier.Add(id))
            {
                UnrankedItemIds.Add(id);
            }
        }

        if (Layout == TierListLayout.RankedList)
        {
            EnforceRankedListConstraint();
        }
    }

    public static List<TierRow> CreateDefaultTiersForLayout(TierListLayout layout) => layout switch
    {
        TierListLayout.Pyramid =>
        [
            new TierRow { Id = Guid.NewGuid(), Name = "Apex", ColorHex = "#E06C75" },
            new TierRow { Id = Guid.NewGuid(), Name = "Upper", ColorHex = "#E59A6B" },
            new TierRow { Id = Guid.NewGuid(), Name = "Mid", ColorHex = "#E5C07B" },
            new TierRow { Id = Guid.NewGuid(), Name = "Base", ColorHex = "#61AFEF" }
        ],
        TierListLayout.RankedList =>
        [
            new TierRow { Id = Guid.NewGuid(), Name = "#1", ColorHex = "#E5C07B" },
            new TierRow { Id = Guid.NewGuid(), Name = "#2", ColorHex = "#B8C0CC" },
            new TierRow { Id = Guid.NewGuid(), Name = "#3", ColorHex = "#D89A6A" },
            new TierRow { Id = Guid.NewGuid(), Name = "#4", ColorHex = "#61AFEF" },
            new TierRow { Id = Guid.NewGuid(), Name = "#5", ColorHex = "#8A8F98" }
        ],
        TierListLayout.AlignmentChart =>
        [
            new TierRow { Id = Guid.NewGuid(), Name = "Lawful Good", ColorHex = "#98C379" },
            new TierRow { Id = Guid.NewGuid(), Name = "Neutral Good", ColorHex = "#81A1C1" },
            new TierRow { Id = Guid.NewGuid(), Name = "Chaotic Good", ColorHex = "#B48EAD" },
            new TierRow { Id = Guid.NewGuid(), Name = "Lawful Neutral", ColorHex = "#E5C07B" },
            new TierRow { Id = Guid.NewGuid(), Name = "True Neutral", ColorHex = "#8A8F98" },
            new TierRow { Id = Guid.NewGuid(), Name = "Chaotic Neutral", ColorHex = "#E59A6B" },
            new TierRow { Id = Guid.NewGuid(), Name = "Lawful Evil", ColorHex = "#61AFEF" },
            new TierRow { Id = Guid.NewGuid(), Name = "Neutral Evil", ColorHex = "#D97A7E" },
            new TierRow { Id = Guid.NewGuid(), Name = "Chaotic Evil", ColorHex = "#E06C75" }
        ],
        _ =>
        [
            new TierRow { Id = Guid.NewGuid(), Name = "S", ColorHex = "#E06C75" },
            new TierRow { Id = Guid.NewGuid(), Name = "A", ColorHex = "#E59A6B" },
            new TierRow { Id = Guid.NewGuid(), Name = "B", ColorHex = "#E5C07B" },
            new TierRow { Id = Guid.NewGuid(), Name = "C", ColorHex = "#98C379" },
            new TierRow { Id = Guid.NewGuid(), Name = "D", ColorHex = "#61AFEF" },
            new TierRow { Id = Guid.NewGuid(), Name = "F", ColorHex = "#8A8F98" }
        ]
    };

    private void SeedPositionsFromCurrentState(TierListLayout oldLayout, TierListLayout newLayout)
    {
        // Keep existing positions if switching between Spectrum and QuadrantChart.
        if (oldLayout is TierListLayout.Spectrum or TierListLayout.QuadrantChart && ItemPositions.Count > 0)
        {
            return;
        }

        var orderedGroups = new List<List<Guid>>();
        if (oldLayout == TierListLayout.Bracket && BracketSlots.Count > 0)
        {
            var maxRoundByItem = new Dictionary<Guid, int>();
            foreach (var (key, itemId) in BracketSlots)
            {
                if (TryParseBracketSlotKey(key, out var r, out _))
                {
                    if (!maxRoundByItem.TryGetValue(itemId, out var prev) || r > prev)
                    {
                        maxRoundByItem[itemId] = r;
                    }
                }
            }

            foreach (var grp in maxRoundByItem.GroupBy(kvp => kvp.Value).OrderByDescending(g => g.Key))
            {
                orderedGroups.Add(grp.Select(kvp => kvp.Key).ToList());
            }
        }
        else
        {
            foreach (var tier in Tiers)
            {
                if (tier.ItemIds.Count > 0)
                {
                    orderedGroups.Add([.. tier.ItemIds]);
                }
            }
        }

        if (orderedGroups.Count == 0)
        {
            return;
        }

        var totalGroups = orderedGroups.Count;
        for (var g = 0; g < totalGroups; g++)
        {
            var score = totalGroups == 1 ? 0.5 : 1.0 - (double)g / (totalGroups - 1);
            var group = orderedGroups[g];
            for (var idx = 0; idx < group.Count; idx++)
            {
                var itemId = group[idx];
                if (!Items.ContainsKey(itemId))
                {
                    continue;
                }

                var spread = group.Count == 1 ? 0.5 : (double)idx / (group.Count - 1);
                if (newLayout == TierListLayout.Spectrum)
                {
                    var x = Math.Clamp(0.1 + score * 0.8 + (spread - 0.5) * 0.08, 0.05, 0.95);
                    ItemPositions[itemId] = new ItemPosition { X = x, Y = 0.5 };
                }
                else
                {
                    var y = Math.Clamp(0.85 - score * 0.7, 0.08, 0.92);
                    var x = Math.Clamp(0.15 + spread * 0.7, 0.08, 0.92);
                    ItemPositions[itemId] = new ItemPosition { X = x, Y = y };
                }
            }
        }
    }

    private void MapPositionsIntoTiers(TierListLayout oldLayout)
    {
        if (Tiers.Count == 0 || ItemPositions.Count == 0)
        {
            return;
        }

        var ranked = oldLayout == TierListLayout.QuadrantChart
            ? ItemPositions
                .Where(kvp => Items.ContainsKey(kvp.Key))
                .OrderByDescending(kvp => (1.0 - kvp.Value.Y) + kvp.Value.X)
                .ToList()
            : ItemPositions
                .Where(kvp => Items.ContainsKey(kvp.Key))
                .OrderByDescending(kvp => kvp.Value.X)
                .ToList();

        for (var i = 0; i < ranked.Count; i++)
        {
            var bucket = Math.Clamp((int)Math.Floor((double)i * Tiers.Count / Math.Max(1, ranked.Count)), 0, Tiers.Count - 1);
            if (!Tiers[bucket].ItemIds.Contains(ranked[i].Key))
            {
                Tiers[bucket].ItemIds.Add(ranked[i].Key);
            }
        }
    }

    private void MapBracketIntoTiers()
    {
        if (Tiers.Count == 0 || BracketSlots.Count == 0)
        {
            return;
        }

        var roundCount = GetBracketRoundCount();
        var maxRoundByItem = new Dictionary<Guid, int>();
        foreach (var (key, itemId) in BracketSlots)
        {
            if (Items.ContainsKey(itemId) && TryParseBracketSlotKey(key, out var r, out _))
            {
                if (!maxRoundByItem.TryGetValue(itemId, out var prev) || r > prev)
                {
                    maxRoundByItem[itemId] = r;
                }
            }
        }

        foreach (var (itemId, highestRound) in maxRoundByItem.OrderByDescending(kvp => kvp.Value))
        {
            var tierIndex = Math.Clamp(roundCount - highestRound, 0, Tiers.Count - 1);
            if (!Tiers[tierIndex].ItemIds.Contains(itemId))
            {
                Tiers[tierIndex].ItemIds.Add(itemId);
            }
        }
    }

    private void ClearDownstreamAncestorMatches(string startSlotKey, Guid itemId)
    {
        if (!TryParseBracketSlotKey(startSlotKey, out var round, out var slot))
        {
            return;
        }

        var roundCount = GetBracketRoundCount();
        var currentRound = round + 1;
        var currentSlot = slot / 2;

        while (currentRound <= roundCount)
        {
            var ancestorKey = MakeBracketSlotKey(currentRound, currentSlot);
            if (BracketSlots.TryGetValue(ancestorKey, out var occupant) && occupant == itemId)
            {
                BracketSlots.Remove(ancestorKey);
            }

            currentRound++;
            currentSlot /= 2;
        }
    }

    private void RemoveItemFromBracketSlots(Guid itemId)
    {
        var keys = BracketSlots.Where(kvp => kvp.Value == itemId).Select(kvp => kvp.Key).ToList();
        foreach (var k in keys)
        {
            BracketSlots.Remove(k);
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
