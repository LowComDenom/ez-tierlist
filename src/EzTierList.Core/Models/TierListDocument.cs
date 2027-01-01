namespace EzTierList.Core.Models;

public sealed class TierListSummary
{
    public Guid Id { get; init; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Category { get; init; } = "";
    public string? IconAssetId { get; init; }
    public TierListLayout Layout { get; init; }
    public int TierCount { get; init; }
    public int ItemCount { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }
    public List<TierDefinition> TiersPreview { get; init; } = [];
}

public sealed class TierListDocument
{
    public const int CurrentSchemaVersion = 1;
    private static readonly string[] AlignPalette =
        ["#98C379", "#81A1C1", "#B48EAD", "#E5C07B", "#8A8F98", "#E59A6B", "#61AFEF", "#D97A7E", "#E06C75"];

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "Untitled Tier List";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public string? IconAssetId { get; set; }
    public Guid? TemplateId { get; set; }
    public TierListLayout Layout { get; set; }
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
        Id = Id, Title = Title, Description = Description, Category = Category, IconAssetId = IconAssetId, Layout = Layout,
        TierCount = Tiers.Count, ItemCount = Items.Count, UpdatedAtUtc = UpdatedAtUtc,
        TiersPreview = Tiers.Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList()
    };

    public TierListDocument DeepClone() => new()
    {
        SchemaVersion = SchemaVersion, Id = Id, Title = Title, Description = Description, Category = Category, IconAssetId = IconAssetId,
        TemplateId = TemplateId, Layout = Layout, LayoutOptions = (LayoutOptions ?? new()).Clone(),
        CreatedAtUtc = CreatedAtUtc, UpdatedAtUtc = UpdatedAtUtc,
        Tiers = Tiers.Select(t => t.Clone()).ToList(), UnrankedItemIds = [.. UnrankedItemIds],
        Items = Items.ToDictionary(k => k.Key, k => k.Value.Clone()),
        ItemPositions = ItemPositions.ToDictionary(k => k.Key, k => k.Value.Clone()),
        BracketSlots = new(BracketSlots, StringComparer.OrdinalIgnoreCase)
    };

    public HashSet<string> GetReferencedAssetIds() => CollectAssets(IconAssetId, Items.Values);

    internal static HashSet<string> CollectAssets(string? iconId, IEnumerable<TierItem> items)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(iconId)) ids.Add(iconId);
        foreach (var i in items)
        {
            if (!string.IsNullOrWhiteSpace(i.AssetId)) ids.Add(i.AssetId);
            if (!string.IsNullOrWhiteSpace(i.CoverAssetId)) ids.Add(i.CoverAssetId);
        }
        return ids;
    }

    public void Touch() => UpdatedAtUtc = DateTimeOffset.UtcNow;

    public void AddItem(TierItem item, Guid? targetTierId = null, int? insertIndex = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        Items[item.Id] = item;
        if (Layout == TierListLayout.RankedList && targetTierId.HasValue && FindTier(targetTierId) is { } rt)
        {
            if (rt.ItemIds.Count > 0 && rt.ItemIds[0] != item.Id) AddUnranked(rt.ItemIds[0]);
            rt.ItemIds = [item.Id];
            UnrankedItemIds.Remove(item.Id);
        }
        else InsertInto(ResolveList(targetTierId), item.Id, insertIndex);
        Touch();
    }

    public bool MoveItem(Guid itemId, Guid? targetTierId, int? insertIndex = null)
    {
        if (!Items.ContainsKey(itemId)) return false;
        ItemPositions.Remove(itemId);
        RemoveFromBracket(itemId);

        if (Layout == TierListLayout.RankedList && targetTierId.HasValue && FindTier(targetTierId) is { } rt)
        {
            var src = Tiers.FirstOrDefault(t => t.ItemIds.Contains(itemId));
            if (src?.Id == rt.Id) return true;
            if (rt.ItemIds.Count > 0)
            {
                var occ = rt.ItemIds[0];
                if (src is not null) { src.ItemIds = [occ]; rt.ItemIds = [itemId]; }
                else { StripFromLists(itemId); rt.ItemIds = [itemId]; AddUnranked(occ); }
            }
            else { StripFromLists(itemId); rt.ItemIds = [itemId]; }
            Touch();
            return true;
        }

        var list = ResolveList(targetTierId);
        var idx = list.IndexOf(itemId);
        if (idx >= 0)
        {
            list.RemoveAt(idx);
            InsertInto(list, itemId, insertIndex.HasValue && idx < insertIndex.Value ? insertIndex.Value - 1 : insertIndex);
        }
        else
        {
            StripFromLists(itemId);
            InsertInto(list, itemId, insertIndex);
        }
        Touch();
        return true;
    }

    public bool RemoveItem(Guid itemId)
    {
        StripFromLists(itemId);
        ItemPositions.Remove(itemId);
        RemoveFromBracket(itemId);
        var removed = Items.Remove(itemId);
        if (removed) Touch();
        return removed;
    }

    public bool UnplaceItem(Guid itemId)
    {
        if (!Items.ContainsKey(itemId)) return false;
        StripFromLists(itemId);
        ItemPositions.Remove(itemId);
        RemoveFromBracket(itemId);
        AddUnranked(itemId);
        Touch();
        return true;
    }

    public bool SwapItems(Guid firstId, Guid secondId, string? firstBracketSlot = null, string? secondBracketSlot = null)
    {
        if (firstId == secondId || !Items.ContainsKey(firstId) || !Items.ContainsKey(secondId)) return false;

        if (Layout is TierListLayout.Spectrum or TierListLayout.QuadrantChart)
        {
            var p1 = ItemPositions.TryGetValue(firstId, out var pos1);
            var p2 = ItemPositions.TryGetValue(secondId, out var pos2);
            var u1 = UnrankedItemIds.IndexOf(firstId);
            var u2 = UnrankedItemIds.IndexOf(secondId);

            if (p1 && p2) { ItemPositions[firstId] = pos2!; ItemPositions[secondId] = pos1!; }
            else if (p1 && u2 >= 0) { ItemPositions.Remove(firstId); ItemPositions[secondId] = pos1!; UnrankedItemIds[u2] = firstId; }
            else if (u1 >= 0 && p2) { ItemPositions.Remove(secondId); ItemPositions[firstId] = pos2!; UnrankedItemIds[u1] = secondId; }
            else if (u1 >= 0 && u2 >= 0) { (UnrankedItemIds[u1], UnrankedItemIds[u2]) = (secondId, firstId); }
            else return false;

            Touch();
            return true;
        }

        if (Layout == TierListLayout.Bracket)
        {
            var slot1 = ResolveBracketSlot(firstId, firstBracketSlot);
            var slot2 = ResolveBracketSlot(secondId, secondBracketSlot);
            var u1 = UnrankedItemIds.IndexOf(firstId);
            var u2 = UnrankedItemIds.IndexOf(secondId);

            if (slot1 is not null && slot2 is not null)
            {
                if (string.Equals(slot1, slot2, StringComparison.Ordinal)) return false;
                BracketSlots[slot1] = secondId;
                BracketSlots[slot2] = firstId;
            }
            else if (slot1 is not null && u2 >= 0)
            {
                BracketSlots[slot1] = secondId;
                if (!BracketSlots.Values.Contains(firstId)) UnrankedItemIds[u2] = firstId;
                else UnrankedItemIds.RemoveAt(u2);
            }
            else if (u1 >= 0 && slot2 is not null)
            {
                BracketSlots[slot2] = firstId;
                if (!BracketSlots.Values.Contains(secondId)) UnrankedItemIds[u1] = secondId;
                else UnrankedItemIds.RemoveAt(u1);
            }
            else if (u1 >= 0 && u2 >= 0)
            {
                (UnrankedItemIds[u1], UnrankedItemIds[u2]) = (secondId, firstId);
            }
            else return false;

            Touch();
            return true;
        }

        var (list1, idx1) = FindItemSlot(firstId);
        var (list2, idx2) = FindItemSlot(secondId);
        if (list1 is null || list2 is null) return false;
        (list1[idx1], list2[idx2]) = (secondId, firstId);
        Touch();
        return true;

        string? ResolveBracketSlot(Guid itemId, string? preferred)
        {
            if (!string.IsNullOrWhiteSpace(preferred) && BracketSlots.TryGetValue(preferred, out var occ) && occ == itemId)
                return preferred;
            return BracketSlots
                .Where(kv => kv.Value == itemId && TryParseBracketSlotKey(kv.Key, out _, out _))
                .OrderBy(kv => { TryParseBracketSlotKey(kv.Key, out var r, out var s); return (r, s); })
                .Select(kv => kv.Key)
                .FirstOrDefault();
        }

        (List<Guid>? List, int Index) FindItemSlot(Guid itemId)
        {
            foreach (var t in Tiers)
            {
                var i = t.ItemIds.IndexOf(itemId);
                if (i >= 0) return (t.ItemIds, i);
            }
            var u = UnrankedItemIds.IndexOf(itemId);
            return u >= 0 ? (UnrankedItemIds, u) : (null, -1);
        }
    }

    public bool SetItemPosition(Guid itemId, double x, double y)
    {
        if (!Items.ContainsKey(itemId)) return false;
        StripFromLists(itemId);
        RemoveFromBracket(itemId);
        ItemPositions[itemId] = new() { X = Math.Clamp(x, 0, 1), Y = Math.Clamp(y, 0, 1) };
        Touch();
        return true;
    }

    public static string MakeBracketSlotKey(int round, int slot) => $"r{round}_s{slot}";

    public static bool TryParseBracketSlotKey(string key, out int round, out int slot)
    {
        round = slot = -1;
        if (string.IsNullOrWhiteSpace(key) || !key.StartsWith('r')) return false;
        var p = key[1..].Split("_s", StringSplitOptions.None);
        return p.Length == 2 && int.TryParse(p[0], out round) && int.TryParse(p[1], out slot) && round >= 0 && slot >= 0;
    }

    public int GetBracketRoundCount() => (LayoutOptions?.BracketSize ?? 8) switch { <= 4 => 2, <= 8 => 3, _ => 4 };

    public bool IsValidBracketSlot(int round, int slot)
    {
        var rc = GetBracketRoundCount();
        return round >= 0 && round <= rc && slot >= 0 && slot < (1 << (rc - round));
    }

    public bool SetBracketSlot(string slotKey, Guid itemId)
    {
        if (!Items.ContainsKey(itemId) || !TryParseBracketSlotKey(slotKey, out var r, out var s) || !IsValidBracketSlot(r, s)) return false;
        var key = MakeBracketSlotKey(r, s);
        var hasPrev = BracketSlots.TryGetValue(key, out var prev);
        if (hasPrev && prev == itemId) return true;

        if (r == 0)
        {
            var oldKey = BracketSlots.FirstOrDefault(kv => kv.Value == itemId && TryParseBracketSlotKey(kv.Key, out var rr, out _) && rr == 0).Key;
            if (oldKey is not null && oldKey != key)
            {
                ClearDownstream(oldKey, itemId);
                if (hasPrev) BracketSlots[oldKey] = prev; else BracketSlots.Remove(oldKey);
            }
        }
        if (hasPrev) ClearDownstream(key, prev);
        BracketSlots[key] = itemId;
        StripFromLists(itemId);
        ItemPositions.Remove(itemId);
        if (hasPrev && !BracketSlots.Values.Contains(prev)) AddUnranked(prev);
        Touch();
        return true;
    }

    public bool AdvanceBracketSlot(string slotKey)
    {
        if (!TryParseBracketSlotKey(slotKey, out var r, out var s) || !IsValidBracketSlot(r, s) || r >= GetBracketRoundCount()) return false;
        if (!BracketSlots.TryGetValue(MakeBracketSlotKey(r, s), out var itemId)) return false;
        var nextKey = MakeBracketSlotKey(r + 1, s / 2);
        if (BracketSlots.TryGetValue(nextKey, out var prev) && prev != itemId) ClearDownstream(nextKey, prev);
        BracketSlots[nextKey] = itemId;
        Touch();
        return true;
    }

    public bool ClearBracketSlot(string slotKey)
    {
        if (!TryParseBracketSlotKey(slotKey, out var r, out var s)) return false;
        var key = MakeBracketSlotKey(r, s);
        if (!BracketSlots.Remove(key, out var removed)) return false;
        ClearDownstream(key, removed);
        if (!BracketSlots.Values.Contains(removed)) AddUnranked(removed);
        Touch();
        return true;
    }

    public void SetBracketSize(int size)
    {
        (LayoutOptions ??= new()).BracketSize = size <= 4 ? 4 : size <= 8 ? 8 : 16;
        foreach (var k in BracketSlots.Keys.Where(k => !TryParseBracketSlotKey(k, out var r, out var s) || !IsValidBracketSlot(r, s)).ToList())
            BracketSlots.Remove(k);
        NormalizeIntegrity();
        Touch();
    }

    public void EnsureAlignmentDimensions()
    {
        (LayoutOptions ??= new()).Normalize();
        var (cols, rows) = (LayoutOptions.AlignmentColumns, LayoutOptions.AlignmentRows);
        var needed = rows.Count * cols.Count;
        for (var i = Tiers.Count; i < needed; i++)
        {
            var (r, c) = (i / cols.Count, i % cols.Count);
            var name = string.Equals(rows[r], cols[c], StringComparison.OrdinalIgnoreCase) ? $"True {rows[r]}" : $"{cols[c]} {rows[r]}";
            Tiers.Add(new() { Name = name, ColorHex = AlignPalette[i % AlignPalette.Length] });
        }
        if (Tiers.Count > needed)
        {
            for (var i = needed; i < Tiers.Count; i++) foreach (var id in Tiers[i].ItemIds) AddUnranked(id);
            Tiers.RemoveRange(needed, Tiers.Count - needed);
        }
    }

    public void EnforceRankedListConstraint()
    {
        foreach (var t in Tiers.Where(t => t.ItemIds.Count > 1))
        {
            foreach (var extra in t.ItemIds.Skip(1).ToList()) AddUnranked(extra);
            t.ItemIds = [t.ItemIds[0]];
        }
    }

    public void SwitchLayout(TierListLayout newLayout)
    {
        if (Layout == newLayout) return;
        var oldLayout = Layout;
        (LayoutOptions ??= new()).Normalize();

        if (newLayout is TierListLayout.Spectrum or TierListLayout.QuadrantChart)
        {
            SeedPositions(oldLayout, newLayout);
            foreach (var t in Tiers) t.ItemIds.Clear();
            BracketSlots.Clear();
        }
        else if (newLayout == TierListLayout.Bracket)
        {
            foreach (var t in Tiers) t.ItemIds.Clear();
            ItemPositions.Clear();
        }
        else
        {
            if (Tiers.Count == 0) Tiers = CreateDefaultTiersForLayout(newLayout);
            Layout = newLayout;
            if (newLayout == TierListLayout.AlignmentChart) EnsureAlignmentDimensions();
            if (ItemPositions.Count > 0) { MapPositionsToTiers(oldLayout); ItemPositions.Clear(); }
            if (BracketSlots.Count > 0) { MapBracketToTiers(); BracketSlots.Clear(); }
            if (newLayout == TierListLayout.RankedList) EnforceRankedListConstraint();
        }

        Layout = newLayout;
        NormalizeIntegrity();
        Touch();
    }

    public bool DeleteTier(Guid tierId)
    {
        var idx = Tiers.FindIndex(t => t.Id == tierId);
        if (idx < 0) return false;
        foreach (var id in Tiers[idx].ItemIds) AddUnranked(id);
        Tiers.RemoveAt(idx);
        Touch();
        return true;
    }

    public int DeleteTiers(IEnumerable<Guid> tierIds)
    {
        var idSet = tierIds.ToHashSet();
        if (idSet.Count == 0) return 0;
        foreach (var t in Tiers.Where(t => idSet.Contains(t.Id)))
            foreach (var itemId in t.ItemIds) AddUnranked(itemId);
        var removed = Tiers.RemoveAll(t => idSet.Contains(t.Id));
        if (removed > 0) Touch();
        return removed;
    }

    public int SetTiersColor(IEnumerable<Guid> tierIds, string colorHex)
    {
        if (string.IsNullOrWhiteSpace(colorHex)) return 0;
        var hex = colorHex.Trim();
        var idSet = tierIds.ToHashSet();
        if (idSet.Count == 0) return 0;
        var updated = 0;
        foreach (var t in Tiers.Where(t => idSet.Contains(t.Id)))
        {
            if (!string.Equals(t.ColorHex, hex, StringComparison.OrdinalIgnoreCase))
            {
                t.ColorHex = hex;
                updated++;
            }
        }
        if (updated > 0) Touch();
        return updated;
    }

    public int SetAllTiersColor(string colorHex) => SetTiersColor(Tiers.Select(t => t.Id), colorHex);

    public bool ClearTier(Guid tierId)
    {
        var t = FindTier(tierId);
        if (t is null || t.ItemIds.Count == 0) return false;
        foreach (var id in t.ItemIds) AddUnranked(id);
        t.ItemIds.Clear();
        Touch();
        return true;
    }

    public void ResetAllItemsToUnranked()
    {
        foreach (var t in Tiers) { foreach (var id in t.ItemIds) AddUnranked(id); t.ItemIds.Clear(); }
        ItemPositions.Clear();
        BracketSlots.Clear();
        foreach (var id in Items.Keys) AddUnranked(id);
        Touch();
    }

    public bool MoveTier(Guid tierId, int delta)
    {
        var cur = Tiers.FindIndex(t => t.Id == tierId);
        if (delta == 0 || cur < 0) return false;
        var next = Math.Clamp(cur + delta, 0, Tiers.Count - 1);
        if (next == cur) return false;
        var t = Tiers[cur];
        Tiers.RemoveAt(cur);
        Tiers.Insert(next, t);
        Touch();
        return true;
    }

    public void NormalizeIntegrity()
    {
        Title ??= "Untitled Tier List";
        Description ??= "";
        Category ??= "";
        if (!Enum.IsDefined(Layout)) Layout = TierListLayout.Classic;
        (LayoutOptions ??= new()).Normalize();
        Tiers = (Tiers ?? []).Where(t => t is not null).ToList();
        foreach (var t in Tiers)
        {
            t.Name ??= "Tier";
            t.ColorHex = string.IsNullOrWhiteSpace(t.ColorHex) ? "#8A8F98" : t.ColorHex;
            t.ItemIds ??= [];
        }
        Items ??= [];
        foreach (var k in Items.Where(kv => kv.Value is null).Select(kv => kv.Key).ToList()) Items.Remove(k);
        foreach (var item in Items.Values)
        {
            item.Label ??= "";
            if (item.CustomSize is { } cs) item.CustomSize = double.IsFinite(cs) ? Math.Round(Math.Clamp(cs, 48, 320)) : null;
        }
        UnrankedItemIds ??= [];
        ItemPositions ??= [];
        foreach (var k in ItemPositions.Where(kv => kv.Value is null).Select(kv => kv.Key).ToList()) ItemPositions.Remove(k);
        BracketSlots ??= [];
        var seen = new HashSet<Guid>();

        if (Layout is TierListLayout.Spectrum or TierListLayout.QuadrantChart)
        {
            foreach (var k in ItemPositions.Keys.Where(id => !Items.ContainsKey(id)).ToList()) ItemPositions.Remove(k);
            foreach (var p in ItemPositions.Values)
            {
                p.X = double.IsFinite(p.X) ? Math.Clamp(p.X, 0, 1) : 0.5;
                p.Y = double.IsFinite(p.Y) ? Math.Clamp(p.Y, 0, 1) : 0.5;
            }
            seen.UnionWith(ItemPositions.Keys);
        }
        else if (Layout == TierListLayout.Bracket)
        {
            foreach (var k in BracketSlots.Where(kv => !Items.ContainsKey(kv.Value) || !TryParseBracketSlotKey(kv.Key, out var r, out var s) || !IsValidBracketSlot(r, s)).Select(kv => kv.Key).ToList())
                BracketSlots.Remove(k);
            seen.UnionWith(BracketSlots.Values);
        }
        else
        {
            foreach (var t in Tiers) t.ItemIds = t.ItemIds.Where(id => Items.ContainsKey(id) && seen.Add(id)).ToList();
        }

        UnrankedItemIds = UnrankedItemIds.Where(id => Items.ContainsKey(id) && seen.Add(id)).ToList();
        foreach (var id in Items.Keys) if (seen.Add(id)) UnrankedItemIds.Add(id);
        if (Layout == TierListLayout.RankedList) EnforceRankedListConstraint();
    }

    public static List<TierRow> CreateDefaultTiersForLayout(TierListLayout layout) => layout switch
    {
        TierListLayout.Pyramid => Rows(("Apex", "#E06C75"), ("Upper", "#E59A6B"), ("Mid", "#E5C07B"), ("Base", "#61AFEF")),
        TierListLayout.RankedList => Rows(("#1", "#E5C07B"), ("#2", "#B8C0CC"), ("#3", "#D89A6A"), ("#4", "#61AFEF"), ("#5", "#8A8F98")),
        TierListLayout.AlignmentChart => Rows(
            ("Lawful Good", "#98C379"), ("Neutral Good", "#81A1C1"), ("Chaotic Good", "#B48EAD"),
            ("Lawful Neutral", "#E5C07B"), ("True Neutral", "#8A8F98"), ("Chaotic Neutral", "#E59A6B"),
            ("Lawful Evil", "#61AFEF"), ("Neutral Evil", "#D97A7E"), ("Chaotic Evil", "#E06C75")),
        _ => Rows(("S", "#E06C75"), ("A", "#E59A6B"), ("B", "#E5C07B"), ("C", "#98C379"), ("D", "#61AFEF"), ("F", "#8A8F98"))
    };

    private static List<TierRow> Rows(params (string N, string C)[] defs) =>
        defs.Select(d => new TierRow { Name = d.N, ColorHex = d.C }).ToList();

    private Dictionary<Guid, int> MaxBracketRounds()
    {
        var map = new Dictionary<Guid, int>();
        foreach (var (k, id) in BracketSlots)
            if (Items.ContainsKey(id) && TryParseBracketSlotKey(k, out var r, out _) && (!map.TryGetValue(id, out var p) || r > p))
                map[id] = r;
        return map;
    }

    private void SeedPositions(TierListLayout oldLayout, TierListLayout newLayout)
    {
        if (oldLayout is TierListLayout.Spectrum or TierListLayout.QuadrantChart && ItemPositions.Count > 0) return;
        var groups = oldLayout == TierListLayout.Bracket && BracketSlots.Count > 0
            ? MaxBracketRounds().GroupBy(kv => kv.Value).OrderByDescending(g => g.Key).Select(g => g.Select(kv => kv.Key).ToList()).ToList()
            : Tiers.Where(t => t.ItemIds.Count > 0).Select(t => t.ItemIds.ToList()).ToList();

        for (var g = 0; g < groups.Count; g++)
        {
            var score = groups.Count == 1 ? 0.5 : 1.0 - (double)g / (groups.Count - 1);
            var grp = groups[g];
            for (var i = 0; i < grp.Count; i++)
            {
                if (!Items.ContainsKey(grp[i])) continue;
                var sp = grp.Count == 1 ? 0.5 : (double)i / (grp.Count - 1);
                ItemPositions[grp[i]] = newLayout == TierListLayout.Spectrum
                    ? new() { X = Math.Clamp(0.1 + score * 0.8 + (sp - 0.5) * 0.08, 0.05, 0.95), Y = 0.5 }
                    : new() { X = Math.Clamp(0.15 + sp * 0.7, 0.08, 0.92), Y = Math.Clamp(0.85 - score * 0.7, 0.08, 0.92) };
            }
        }
    }

    private void MapPositionsToTiers(TierListLayout oldLayout)
    {
        if (Tiers.Count == 0) return;
        var ranked = ItemPositions.Where(kv => Items.ContainsKey(kv.Key))
            .OrderByDescending(kv => oldLayout == TierListLayout.QuadrantChart ? (1.0 - kv.Value.Y) + kv.Value.X : kv.Value.X).ToList();
        for (var i = 0; i < ranked.Count; i++)
        {
            var b = Math.Clamp((int)Math.Floor((double)i * Tiers.Count / Math.Max(1, ranked.Count)), 0, Tiers.Count - 1);
            if (!Tiers[b].ItemIds.Contains(ranked[i].Key)) Tiers[b].ItemIds.Add(ranked[i].Key);
        }
    }

    private void MapBracketToTiers()
    {
        if (Tiers.Count == 0) return;
        var rc = GetBracketRoundCount();
        foreach (var (id, hr) in MaxBracketRounds().OrderByDescending(kv => kv.Value))
        {
            var idx = Math.Clamp(rc - hr, 0, Tiers.Count - 1);
            if (!Tiers[idx].ItemIds.Contains(id)) Tiers[idx].ItemIds.Add(id);
        }
    }

    private void ClearDownstream(string startKey, Guid itemId)
    {
        if (!TryParseBracketSlotKey(startKey, out var r, out var s)) return;
        var rc = GetBracketRoundCount();
        for (r += 1, s /= 2; r <= rc; r++, s /= 2)
        {
            var ak = MakeBracketSlotKey(r, s);
            if (BracketSlots.TryGetValue(ak, out var occ) && occ == itemId) BracketSlots.Remove(ak);
        }
    }

    private void RemoveFromBracket(Guid id)
    {
        foreach (var k in BracketSlots.Where(kv => kv.Value == id).Select(kv => kv.Key).ToList()) BracketSlots.Remove(k);
    }

    private TierRow? FindTier(Guid? id) => id.HasValue ? Tiers.FirstOrDefault(t => t.Id == id.Value) : null;
    private List<Guid> ResolveList(Guid? id) => FindTier(id)?.ItemIds ?? UnrankedItemIds;
    private void StripFromLists(Guid id) { UnrankedItemIds.RemoveAll(x => x == id); foreach (var t in Tiers) t.ItemIds.RemoveAll(x => x == id); }
    private void AddUnranked(Guid id) { if (Items.ContainsKey(id) && !UnrankedItemIds.Contains(id)) UnrankedItemIds.Add(id); }
    private static void InsertInto(List<Guid> list, Guid id, int? idx)
    {
        if (idx.HasValue) list.Insert(Math.Clamp(idx.Value, 0, list.Count), id); else list.Add(id);
    }
}
