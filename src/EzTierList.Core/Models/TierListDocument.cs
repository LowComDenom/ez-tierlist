namespace EzTierList.Core.Models;

public sealed class TierListSummary {
    public Guid Id { get; init; } public string Title { get; init; } = ""; public string Description { get; init; } = "";
    public string Category { get; init; } = ""; public string? IconAssetId { get; init; } public TierListLayout Layout { get; init; }
    public int TierCount { get; init; } public int ItemCount { get; init; } public DateTimeOffset UpdatedAtUtc { get; init; }
    public List<TierDefinition> TiersPreview { get; init; } = [];
}

public sealed class TierListDocument {
    public const int CurrentSchemaVersion = 1;
    private static readonly string[] AlignPalette = ["#98C379", "#81A1C1", "#B48EAD", "#E5C07B", "#8A8F98", "#E59A6B", "#61AFEF", "#D97A7E", "#E06C75"];

    public int SchemaVersion { get; set; } = CurrentSchemaVersion; public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "Untitled Tier List"; public string Description { get; set; } = ""; public string Category { get; set; } = "";
    public string? IconAssetId { get; set; } public Guid? TemplateId { get; set; } public TierListLayout Layout { get; set; }
    public LayoutOptions LayoutOptions { get; set; } = new();
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow; public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<TierRow> Tiers { get; set; } = []; public List<Guid> UnrankedItemIds { get; set; } = [];
    public Dictionary<Guid, TierItem> Items { get; set; } = []; public Dictionary<Guid, ItemPosition> ItemPositions { get; set; } = [];
    public Dictionary<string, Guid> BracketSlots { get; set; } = [];

    public TierListSummary ToSummary() => new() {
        Id = Id, Title = Title, Description = Description, Category = Category, IconAssetId = IconAssetId, Layout = Layout,
        TierCount = Tiers.Count, ItemCount = Items.Count, UpdatedAtUtc = UpdatedAtUtc,
        TiersPreview = Tiers.Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList()
    };

    public TierListDocument DeepClone() {
        var c = (TierListDocument)MemberwiseClone();
        c.LayoutOptions = (LayoutOptions ?? new()).Clone(); c.Tiers = Tiers.Select(t => t.Clone()).ToList(); c.UnrankedItemIds = [.. UnrankedItemIds];
        c.Items = Items.ToDictionary(k => k.Key, k => k.Value.Clone()); c.ItemPositions = ItemPositions.ToDictionary(k => k.Key, k => k.Value.Clone());
        c.BracketSlots = new(BracketSlots, StringComparer.OrdinalIgnoreCase); return c;
    }

    public HashSet<string> GetReferencedAssetIds() => CollectAssets(IconAssetId, Items.Values);
    public void Touch() => UpdatedAtUtc = DateTimeOffset.UtcNow;

    internal static HashSet<string> CollectAssets(string? iconId, IEnumerable<TierItem> items) {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(iconId)) ids.Add(iconId);
        foreach (var i in items) { if (!string.IsNullOrWhiteSpace(i.AssetId)) ids.Add(i.AssetId); if (!string.IsNullOrWhiteSpace(i.CoverAssetId)) ids.Add(i.CoverAssetId); }
        return ids;
    }

    public void AddItem(TierItem item, Guid? targetTierId = null, int? insertIndex = null) { ArgumentNullException.ThrowIfNull(item); Items[item.Id] = item; MoveItem(item.Id, targetTierId, insertIndex); }
    public bool RemoveItem(Guid itemId) { DetachItem(itemId); var ok = Items.Remove(itemId); if (ok) Touch(); return ok; }
    public bool UnplaceItem(Guid itemId) => Items.ContainsKey(itemId) && (!UnrankedItemIds.Contains(itemId) || ItemPositions.ContainsKey(itemId) || BracketSlots.Values.Contains(itemId) || Tiers.Any(t => t.ItemIds.Contains(itemId))) && MoveItem(itemId, null);

    public bool MoveItem(Guid itemId, Guid? targetTierId, int? insertIndex = null) {
        if (!Items.ContainsKey(itemId)) return false;
        ItemPositions.Remove(itemId); RemoveFromBracket(itemId);
        if (Layout == TierListLayout.RankedList && FindTier(targetTierId) is { } rt) {
            var src = Tiers.FirstOrDefault(t => t.ItemIds.Contains(itemId));
            if (src?.Id == rt.Id) { Touch(); return true; }
            if (rt.ItemIds.Count > 0) {
                var occ = rt.ItemIds[0];
                if (src is not null) { src.ItemIds = [occ]; rt.ItemIds = [itemId]; } else { StripFromLists(itemId); rt.ItemIds = [itemId]; AddUnranked(occ); }
            }
            else { StripFromLists(itemId); rt.ItemIds = [itemId]; }
            Touch(); return true;
        }
        var list = ResolveList(targetTierId); var idx = list.IndexOf(itemId);
        if (idx >= 0) { list.RemoveAt(idx); InsertInto(list, itemId, insertIndex.HasValue && idx < insertIndex.Value ? insertIndex.Value - 1 : insertIndex); }
        else { StripFromLists(itemId); InsertInto(list, itemId, insertIndex); }
        Touch(); return true;
    }

    public bool SwapItems(Guid firstId, Guid secondId, string? firstBracketSlot = null, string? secondBracketSlot = null) {
        if (firstId == secondId || !Items.ContainsKey(firstId) || !Items.ContainsKey(secondId)) return false;
        if (Layout is TierListLayout.Spectrum or TierListLayout.QuadrantChart) {
            var (p1, p2) = (ItemPositions.TryGetValue(firstId, out var pos1), ItemPositions.TryGetValue(secondId, out var pos2));
            if (p1 && p2) (ItemPositions[firstId], ItemPositions[secondId]) = (pos2!, pos1!);
            else if (p1 || p2) {
                var (pid, ppos, oid) = p1 ? (firstId, pos1!, secondId) : (secondId, pos2!, firstId);
                if (UnrankedItemIds.IndexOf(oid) is not (>= 0 and var ui)) return false;
                ItemPositions.Remove(pid); ItemPositions[oid] = ppos; UnrankedItemIds[ui] = pid;
            }
            else if (!SwapUnranked(firstId, secondId)) return false;
            Touch(); return true;
        }
        if (Layout == TierListLayout.Bracket) {
            var (s1, s2) = (ResolveSlot(firstId, firstBracketSlot), ResolveSlot(secondId, secondBracketSlot));
            if (s1 is not null && s2 is not null) { if (s1 == s2) return false; (BracketSlots[s1], BracketSlots[s2]) = (secondId, firstId); }
            else if (s1 is not null || s2 is not null) {
                var (slot, sid, oid) = s1 is not null ? (s1, firstId, secondId) : (s2!, secondId, firstId);
                if (UnrankedItemIds.IndexOf(oid) is not (>= 0 and var ui)) return false;
                BracketSlots[slot] = oid;
                if (!BracketSlots.Values.Contains(sid)) UnrankedItemIds[ui] = sid; else UnrankedItemIds.RemoveAt(ui);
            }
            else if (!SwapUnranked(firstId, secondId)) return false;
            Touch(); return true;
        }
        var ((l1, i1), (l2, i2)) = (FindSlot(firstId), FindSlot(secondId));
        if (l1 is null || l2 is null) return false;
        (l1[i1], l2[i2]) = (secondId, firstId); Touch(); return true;

        bool SwapUnranked(Guid a, Guid b) { var (ua, ub) = (UnrankedItemIds.IndexOf(a), UnrankedItemIds.IndexOf(b)); if (ua < 0 || ub < 0) return false; (UnrankedItemIds[ua], UnrankedItemIds[ub]) = (b, a); return true; }
        string? ResolveSlot(Guid id, string? pref) => !string.IsNullOrWhiteSpace(pref) && BracketSlots.TryGetValue(pref, out var occ) && occ == id ? pref
            : BracketSlots.Where(kv => kv.Value == id && TryParseBracketSlotKey(kv.Key, out _, out _)).OrderBy(kv => { TryParseBracketSlotKey(kv.Key, out var r, out var s); return (r, s); }).Select(kv => kv.Key).FirstOrDefault();
        (List<Guid>? List, int Index) FindSlot(Guid id) { foreach (var t in Tiers) if (t.ItemIds.IndexOf(id) is >= 0 and var i) return (t.ItemIds, i); return UnrankedItemIds.IndexOf(id) is >= 0 and var u ? (UnrankedItemIds, u) : (null, -1); }
    }

    public bool SetItemPosition(Guid itemId, double x, double y) {
        if (!Items.ContainsKey(itemId)) return false;
        StripFromLists(itemId); RemoveFromBracket(itemId);
        ItemPositions[itemId] = new() { X = Math.Clamp(x, 0, 1), Y = Math.Clamp(y, 0, 1) }; Touch(); return true;
    }

    public static string MakeBracketSlotKey(int round, int slot) => $"r{round}_s{slot}";
    public int GetBracketRoundCount() => (LayoutOptions?.BracketSize ?? 8) switch { <= 4 => 2, <= 8 => 3, _ => 4 };
    public bool IsValidBracketSlot(int round, int slot) => GetBracketRoundCount() is var rc && round >= 0 && round <= rc && slot >= 0 && slot < (1 << (rc - round));
    public static bool TryParseBracketSlotKey(string key, out int round, out int slot) {
        round = slot = -1;
        if (string.IsNullOrWhiteSpace(key) || key[0] != 'r') return false;
        var sep = key.IndexOf("_s", 1, StringComparison.Ordinal);
        return sep > 1 && key.IndexOf("_s", sep + 2, StringComparison.Ordinal) < 0 && int.TryParse(key.AsSpan(1, sep - 1), out round) && int.TryParse(key.AsSpan(sep + 2), out slot) && round >= 0 && slot >= 0;
    }

    public bool SetBracketSlot(string slotKey, Guid itemId) {
        if (!Items.ContainsKey(itemId) || !TryParseBracketSlotKey(slotKey, out var r, out var s) || !IsValidBracketSlot(r, s)) return false;
        var key = MakeBracketSlotKey(r, s); var hasPrev = BracketSlots.TryGetValue(key, out var prev);
        if (hasPrev && prev == itemId) return true;
        if (r == 0 && BracketSlots.FirstOrDefault(kv => kv.Value == itemId && TryParseBracketSlotKey(kv.Key, out var rr, out _) && rr == 0).Key is { } old && old != key) {
            ClearDownstream(old, itemId); if (hasPrev) BracketSlots[old] = prev; else BracketSlots.Remove(old);
        }
        if (hasPrev) ClearDownstream(key, prev);
        BracketSlots[key] = itemId; StripFromLists(itemId); ItemPositions.Remove(itemId);
        if (hasPrev && !BracketSlots.Values.Contains(prev)) AddUnranked(prev);
        Touch(); return true;
    }

    public bool AdvanceBracketSlot(string slotKey) {
        if (!TryParseBracketSlotKey(slotKey, out var r, out var s) || !IsValidBracketSlot(r, s) || r >= GetBracketRoundCount() || !BracketSlots.TryGetValue(MakeBracketSlotKey(r, s), out var id)) return false;
        var nextKey = MakeBracketSlotKey(r + 1, s / 2);
        if (BracketSlots.TryGetValue(nextKey, out var prev) && prev != id) ClearDownstream(nextKey, prev);
        BracketSlots[nextKey] = id; Touch(); return true;
    }

    public bool ClearBracketSlot(string slotKey) {
        if (!TryParseBracketSlotKey(slotKey, out var r, out var s)) return false;
        var key = MakeBracketSlotKey(r, s);
        if (!BracketSlots.Remove(key, out var removed)) return false;
        ClearDownstream(key, removed); if (!BracketSlots.Values.Contains(removed)) AddUnranked(removed);
        Touch(); return true;
    }

    public void SetBracketSize(int size) {
        (LayoutOptions ??= new()).BracketSize = size <= 4 ? 4 : size <= 8 ? 8 : 16;
        RemoveWhere(BracketSlots, kv => !TryParseBracketSlotKey(kv.Key, out var r, out var s) || !IsValidBracketSlot(r, s));
        NormalizeIntegrity(); Touch();
    }

    public void EnsureAlignmentDimensions() {
        (LayoutOptions ??= new()).Normalize();
        var (cols, rows) = (LayoutOptions.AlignmentColumns, LayoutOptions.AlignmentRows);
        var needed = rows.Count * cols.Count;
        for (var i = Tiers.Count; i < needed; i++) Tiers.Add(new() { Name = AlignName(cols[i % cols.Count], rows[i / cols.Count]), ColorHex = AlignPalette[i % AlignPalette.Length] });
        if (Tiers.Count > needed) { for (var i = needed; i < Tiers.Count; i++) foreach (var id in Tiers[i].ItemIds) AddUnranked(id); Tiers.RemoveRange(needed, Tiers.Count - needed); }
    }

    public void EnforceRankedListConstraint() {
        foreach (var t in Tiers.Where(t => t.ItemIds.Count > 1)) { for (var i = 1; i < t.ItemIds.Count; i++) AddUnranked(t.ItemIds[i]); t.ItemIds.RemoveRange(1, t.ItemIds.Count - 1); }
    }

    public void SwitchLayout(TierListLayout next) {
        if (Layout == next) return;
        var prev = Layout; (LayoutOptions ??= new()).Normalize();
        if (next is TierListLayout.Spectrum or TierListLayout.QuadrantChart) { SeedPositions(prev, next); foreach (var t in Tiers) t.ItemIds.Clear(); BracketSlots.Clear(); }
        else if (next == TierListLayout.Bracket) { foreach (var t in Tiers) t.ItemIds.Clear(); ItemPositions.Clear(); }
        else {
            if (Tiers.Count == 0) Tiers = CreateDefaultTiersForLayout(next);
            Layout = next;
            if (next == TierListLayout.AlignmentChart) EnsureAlignmentDimensions();
            if (ItemPositions.Count > 0) { MapPositionsToTiers(prev); ItemPositions.Clear(); }
            if (BracketSlots.Count > 0) { MapBracketToTiers(); BracketSlots.Clear(); }
            if (next == TierListLayout.RankedList) EnforceRankedListConstraint();
        }
        Layout = next; NormalizeIntegrity(); Touch();
    }

    public bool DeleteTier(Guid tierId) => DeleteTiers([tierId]) > 0;
    public int DeleteTiers(IEnumerable<Guid> tierIds) {
        var set = tierIds.ToHashSet(); if (set.Count == 0) return 0;
        foreach (var t in Tiers.Where(t => set.Contains(t.Id))) foreach (var id in t.ItemIds) AddUnranked(id);
        var removed = Tiers.RemoveAll(t => set.Contains(t.Id));
        if (removed > 0) Touch(); return removed;
    }

    public int SetAllTiersColor(string colorHex) => SetTiersColor(Tiers.Select(t => t.Id), colorHex);
    public int SetTiersColor(IEnumerable<Guid> tierIds, string colorHex) {
        if (string.IsNullOrWhiteSpace(colorHex)) return 0;
        var (hex, set, n) = (colorHex.Trim(), tierIds.ToHashSet(), 0);
        foreach (var t in Tiers.Where(t => set.Contains(t.Id) && !t.ColorHex.Equals(hex, StringComparison.OrdinalIgnoreCase))) { t.ColorHex = hex; n++; }
        if (n > 0) Touch(); return n;
    }

    public bool ClearTier(Guid tierId) { if (FindTier(tierId) is not { ItemIds.Count: > 0 } t) return false; foreach (var id in t.ItemIds) AddUnranked(id); t.ItemIds.Clear(); Touch(); return true; }
    public void ResetAllItemsToUnranked() { foreach (var t in Tiers) { foreach (var id in t.ItemIds) AddUnranked(id); t.ItemIds.Clear(); } ItemPositions.Clear(); BracketSlots.Clear(); foreach (var id in Items.Keys) AddUnranked(id); Touch(); }
    public bool MoveTier(Guid tierId, int delta) {
        var cur = Tiers.FindIndex(t => t.Id == tierId); var next = cur >= 0 ? Math.Clamp(cur + delta, 0, Tiers.Count - 1) : -1;
        if (delta == 0 || cur < 0 || next == cur) return false;
        var t = Tiers[cur]; Tiers.RemoveAt(cur); Tiers.Insert(next, t); Touch(); return true;
    }

    public void NormalizeIntegrity() {
        Title ??= "Untitled Tier List"; Description ??= ""; Category ??= "";
        if (!Enum.IsDefined(Layout)) Layout = TierListLayout.Classic;
        (LayoutOptions ??= new()).Normalize();
        Tiers = (Tiers ?? []).Where(t => t is not null).ToList();
        foreach (var t in Tiers) { t.Name ??= "Tier"; t.ColorHex = string.IsNullOrWhiteSpace(t.ColorHex) ? "#8A8F98" : t.ColorHex; t.ItemIds ??= []; }
        Items ??= []; RemoveWhere(Items, kv => kv.Value is null); foreach (var item in Items.Values) item.Normalize();
        UnrankedItemIds ??= []; ItemPositions ??= []; RemoveWhere(ItemPositions, kv => kv.Value is null); BracketSlots ??= [];
        var seen = new HashSet<Guid>(Items.Count);
        if (Layout is TierListLayout.Spectrum or TierListLayout.QuadrantChart) {
            RemoveWhere(ItemPositions, kv => !Items.ContainsKey(kv.Key));
            foreach (var p in ItemPositions.Values) { p.X = double.IsFinite(p.X) ? Math.Clamp(p.X, 0, 1) : 0.5; p.Y = double.IsFinite(p.Y) ? Math.Clamp(p.Y, 0, 1) : 0.5; }
            seen.UnionWith(ItemPositions.Keys);
        }
        else if (Layout == TierListLayout.Bracket) {
            RemoveWhere(BracketSlots, kv => !Items.ContainsKey(kv.Value) || !TryParseBracketSlotKey(kv.Key, out var r, out var s) || !IsValidBracketSlot(r, s));
            seen.UnionWith(BracketSlots.Values);
        }
        else foreach (var t in Tiers) t.ItemIds = t.ItemIds.Where(id => Items.ContainsKey(id) && seen.Add(id)).ToList();
        UnrankedItemIds = UnrankedItemIds.Where(id => Items.ContainsKey(id) && seen.Add(id)).ToList();
        foreach (var id in Items.Keys) if (seen.Add(id)) UnrankedItemIds.Add(id);
        if (Layout == TierListLayout.RankedList) EnforceRankedListConstraint();
    }

    public static List<TierDefinition> CreateDefaultTierDefinitions(TierListLayout layout) {
        static List<TierDefinition> Defs(params (string N, string C)[] d) => d.Select(x => new TierDefinition { Name = x.N, Color = x.C }).ToList();
        if (layout == TierListLayout.AlignmentChart) {
            var o = new LayoutOptions();
            return o.AlignmentRows.SelectMany((row, r) => o.AlignmentColumns.Select((col, c) => new TierDefinition { Name = AlignName(col, row), Color = AlignPalette[(r * o.AlignmentColumns.Count + c) % AlignPalette.Length] })).ToList();
        }
        return layout switch {
            TierListLayout.Pyramid => Defs(("Apex", "#E06C75"), ("Upper", "#E59A6B"), ("Mid", "#E5C07B"), ("Base", "#61AFEF")),
            TierListLayout.RankedList => Defs(("#1", "#E5C07B"), ("#2", "#B8C0CC"), ("#3", "#D89A6A"), ("#4", "#61AFEF"), ("#5", "#8A8F98")),
            _ => Defs(("S", "#E06C75"), ("A", "#E59A6B"), ("B", "#E5C07B"), ("C", "#98C379"), ("D", "#61AFEF"), ("F", "#8A8F98"))
        };
    }

    public static List<TierRow> CreateDefaultTiersForLayout(TierListLayout layout) => CreateDefaultTierDefinitions(layout).Select(d => new TierRow { Name = d.Name, ColorHex = d.Color }).ToList();
    private static string AlignName(string col, string row) => row.Equals(col, StringComparison.OrdinalIgnoreCase) ? $"True {row}" : $"{col} {row}";

    private Dictionary<Guid, int> MaxBracketRounds() {
        var map = new Dictionary<Guid, int>();
        foreach (var (k, id) in BracketSlots) if (Items.ContainsKey(id) && TryParseBracketSlotKey(k, out var r, out _) && (!map.TryGetValue(id, out var p) || r > p)) map[id] = r;
        return map;
    }

    private void SeedPositions(TierListLayout oldLayout, TierListLayout newLayout) {
        if (oldLayout is TierListLayout.Spectrum or TierListLayout.QuadrantChart && ItemPositions.Count > 0) return;
        var groups = oldLayout == TierListLayout.Bracket && BracketSlots.Count > 0
            ? MaxBracketRounds().GroupBy(kv => kv.Value).OrderByDescending(g => g.Key).Select(g => g.Select(kv => kv.Key).ToList()).ToList()
            : Tiers.Where(t => t.ItemIds.Count > 0).Select(t => t.ItemIds.ToList()).ToList();
        for (var g = 0; g < groups.Count; g++) {
            var (score, grp) = (groups.Count == 1 ? 0.5 : 1.0 - (double)g / (groups.Count - 1), groups[g]);
            for (var i = 0; i < grp.Count; i++) {
                if (!Items.ContainsKey(grp[i])) continue;
                var sp = grp.Count == 1 ? 0.5 : (double)i / (grp.Count - 1);
                ItemPositions[grp[i]] = newLayout == TierListLayout.Spectrum ? new() { X = Math.Clamp(0.1 + score * 0.8 + (sp - 0.5) * 0.08, 0.05, 0.95), Y = 0.5 } : new() { X = Math.Clamp(0.15 + sp * 0.7, 0.08, 0.92), Y = Math.Clamp(0.85 - score * 0.7, 0.08, 0.92) };
            }
        }
    }

    private void MapPositionsToTiers(TierListLayout oldLayout) {
        if (Tiers.Count == 0) return;
        var ranked = ItemPositions.Where(kv => Items.ContainsKey(kv.Key)).OrderByDescending(kv => oldLayout == TierListLayout.QuadrantChart ? (1.0 - kv.Value.Y) + kv.Value.X : kv.Value.X).ToList();
        for (var i = 0; i < ranked.Count; i++) { var b = Math.Clamp((int)Math.Floor((double)i * Tiers.Count / Math.Max(1, ranked.Count)), 0, Tiers.Count - 1); if (!Tiers[b].ItemIds.Contains(ranked[i].Key)) Tiers[b].ItemIds.Add(ranked[i].Key); }
    }

    private void MapBracketToTiers() {
        if (Tiers.Count == 0) return; var rc = GetBracketRoundCount();
        foreach (var (id, hr) in MaxBracketRounds().OrderByDescending(kv => kv.Value)) { var b = Math.Clamp(rc - hr, 0, Tiers.Count - 1); if (!Tiers[b].ItemIds.Contains(id)) Tiers[b].ItemIds.Add(id); }
    }

    private void ClearDownstream(string startKey, Guid itemId) {
        if (!TryParseBracketSlotKey(startKey, out var r, out var s)) return;
        for (var rc = GetBracketRoundCount(); ++r <= rc; ) { s /= 2; if (MakeBracketSlotKey(r, s) is var ak && BracketSlots.TryGetValue(ak, out var occ) && occ == itemId) BracketSlots.Remove(ak); }
    }

    private void DetachItem(Guid id) { StripFromLists(id); ItemPositions.Remove(id); RemoveFromBracket(id); }
    private void RemoveFromBracket(Guid id) => RemoveWhere(BracketSlots, kv => kv.Value == id);
    private TierRow? FindTier(Guid? id) => id.HasValue ? Tiers.FirstOrDefault(t => t.Id == id.Value) : null;
    private List<Guid> ResolveList(Guid? id) => FindTier(id)?.ItemIds ?? UnrankedItemIds;
    private void StripFromLists(Guid id) { UnrankedItemIds.RemoveAll(x => x == id); foreach (var t in Tiers) t.ItemIds.RemoveAll(x => x == id); }
    private void AddUnranked(Guid id) { if (Items.ContainsKey(id) && !UnrankedItemIds.Contains(id)) UnrankedItemIds.Add(id); }
    private static void InsertInto(List<Guid> list, Guid id, int? idx) { if (idx.HasValue) list.Insert(Math.Clamp(idx.Value, 0, list.Count), id); else list.Add(id); }
    private static void RemoveWhere<TK, TV>(Dictionary<TK, TV> d, Func<KeyValuePair<TK, TV>, bool> pred) where TK : notnull {
        List<TK>? doomed = null; foreach (var kv in d) if (pred(kv)) (doomed ??= []).Add(kv.Key);
        if (doomed is not null) foreach (var k in doomed) d.Remove(k);
    }
}
