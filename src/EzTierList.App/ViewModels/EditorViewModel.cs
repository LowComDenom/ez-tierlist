using Microsoft.UI.Dispatching;

namespace EzTierList.App.ViewModels;

public sealed class UndoRedoStack<T>(int maxDepth = 50) {
    private readonly LinkedList<T> _undo = new(); private readonly Stack<T> _redo = new();
    private int _maxDepth = Math.Clamp(maxDepth, 10, 200);
    public bool CanUndo => _undo.Count > 0; public bool CanRedo => _redo.Count > 0;
    public void SetMaxDepth(int depth) { _maxDepth = Math.Clamp(depth, 10, 200); while (_undo.Count > _maxDepth) _undo.RemoveFirst(); }
    public void Push(T snap) { _undo.AddLast(snap); while (_undo.Count > _maxDepth) _undo.RemoveFirst(); _redo.Clear(); }
    public T? Undo(T cur) { if (_undo.Count == 0) return default; var p = _undo.Last!.Value; _undo.RemoveLast(); _redo.Push(cur); return p; }
    public T? Redo(T cur) { if (_redo.Count == 0) return default; var n = _redo.Pop(); _undo.AddLast(cur); return n; }
    public void Clear() { _undo.Clear(); _redo.Clear(); }
}

public sealed class TierItemViewModel(TierItem model, AssetRecord? rec) {
    private string? _loadedVisualId; private bool _visualLoaded;
    public TierItem Model { get; private set; } = model; public Guid Id => Model.Id;
    public AssetRecord? AssetRecord { get; private set; } = rec; public ImageSource? Thumbnail { get; private set; } public double? NaturalAspectRatio { get; private set; }
    public string Notes => Model.Notes ?? ""; public bool HasLabel => !string.IsNullOrWhiteSpace(Model.Label); public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public string DisplayLabel => Model.Label.Trim(); public bool HasAttachedFile => !string.IsNullOrWhiteSpace(Model.AssetId) && AssetRecord is not null;
    public string? DisplayTitleOrFileName => HasLabel ? DisplayLabel : (Thumbnail is null && HasAttachedFile ? AssetRecord?.OriginalFileName : null);
    public string AccentColorHex => string.IsNullOrWhiteSpace(Model.AccentColor) ? "#4C566A" : Model.AccentColor;
    public string ExtensionBadge => AssetRecord?.Kind == AssetKind.File ? (string.IsNullOrWhiteSpace(AssetRecord.Extension) ? "FILE" : AssetRecord.Extension.TrimStart('.').ToUpperInvariant()) : "";

    public string TooltipText {
        get {
            List<string> t = [];
            if (HasLabel) t.Add(DisplayLabel); if (AssetRecord is not null) t.Add($"File: {AssetRecord.OriginalFileName}"); if (HasNotes) t.Add(Notes);
            if (t.Count == 0) t.Add(HasAttachedFile ? AssetRecord?.OriginalFileName ?? "File" : "Untitled item");
            if (HasAttachedFile) t.Add("Double-click to open file");
            return string.Join("\n", t);
        }
    }

    public bool SyncModel(TierItem model, AppServices svc) {
        Model = model; AssetRecord = svc.AssetStore.TryGetRecord(model.AssetId);
        var vid = !string.IsNullOrWhiteSpace(model.CoverAssetId) ? model.CoverAssetId : model.AssetId;
        var needs = !_visualLoaded || !string.Equals(_loadedVisualId, vid, StringComparison.OrdinalIgnoreCase);
        if (needs && string.IsNullOrWhiteSpace(vid)) { Thumbnail = null; NaturalAspectRatio = null; _loadedVisualId = null; _visualLoaded = true; return false; }
        return needs;
    }

    public async Task LoadVisualAsync(AppServices svc) {
        AssetRecord = svc.AssetStore.TryGetRecord(Model.AssetId);
        var vid = !string.IsNullOrWhiteSpace(Model.CoverAssetId) ? Model.CoverAssetId : Model.AssetId;
        Thumbnail = await svc.AssetVisuals.GetThumbnailAsync(vid); NaturalAspectRatio = svc.AssetVisuals.GetNaturalAspectRatio(vid);
        _loadedVisualId = vid; _visualLoaded = true;
    }
}

public sealed class TierListEditorViewModel : IDisposable {
    private readonly AppServices _services; private readonly UndoRedoStack<TierListDocument> _history = new(50); private readonly HashSet<Guid> _selectedTierIds = [];
    private DispatcherQueueTimer? _saveTimer; private CancellationTokenSource? _saveCts; private bool _isTierSelectionMode, _savePending; private double _zoomLevel = 1.0;

    public TierListDocument? Document { get; private set; } public Dictionary<Guid, TierItemViewModel> ItemViewModels { get; } = [];
    public IReadOnlyList<TierRow> Tiers => Document?.Tiers ?? []; public ImageSource? IconImage { get; private set; }
    public bool HasIcon => IconImage is not null; public bool HasDocument => Document is not null; public bool CanUndo => _history.CanUndo; public bool CanRedo => _history.CanRedo;
    public double TierLabelWidth { get; private set; } = 96; public double TileDimension { get; private set; } = 124; public bool ShowItemLabels { get; private set; } = true;
    public TierListLayout Layout => Document?.Layout ?? TierListLayout.Classic; public double EffectiveTileDimension => Document?.LayoutOptions.ItemSize ?? TileDimension;
    public bool HasUnrankedItems => Document?.UnrankedItemIds.Count > 0;
    public bool HasPlacedItems => Document is not null && (Document.Tiers.Any(t => t.ItemIds.Count > 0) || Document.BracketSlots.Count > 0 || Document.ItemPositions.Count > 0);
    public bool HasCustomSizedItems => Document is not null && Document.Items.Values.Any(i => i.CustomSize.HasValue);
    public bool SupportsAddTier => LayoutMetadata.UsesTierRows(Layout); public bool SupportsTiersMenu => SupportsAddTier || Layout == TierListLayout.AlignmentChart;
    public bool SupportsTierSelection => SupportsAddTier && Tiers.Count > 0; public int SelectedTierCount => _selectedTierIds.Count; public bool HasSelectedTiers => _selectedTierIds.Count > 0;
    public string SelectedTierSummaryText => $"{_selectedTierIds.Count} tier(s) selected"; public string AddTierButtonLabel => Layout == TierListLayout.RankedList ? "+ Rank" : "+ Tier";
    public string ZoomPercentText => $"{Math.Round(_zoomLevel * 100):0}%"; public double ZoomLevel => _zoomLevel;
    public double DefaultZoomLevel => Math.Clamp(_services.Config.Editor.DefaultZoomPercent, 50, 200) / 100.0;
    public bool IsTierSelectionMode { get => _isTierSelectionMode; set { if (_isTierSelectionMode == value) return; _isTierSelectionMode = value; if (!value) _selectedTierIds.Clear(); StateChanged?.Invoke(); LayoutSurfaceInvalidated?.Invoke(); } }

    public event Action<TierListSummary>? DocumentSaved;
    public event Action? StateChanged, LayoutSurfaceInvalidated, ViewResetRequested, ZoomChanged;

    public TierListEditorViewModel(AppServices services) { _services = services; _zoomLevel = DefaultZoomLevel; ApplyAppearance(); _services.ConfigChanged += OnConfigChanged; }
    private void OnConfigChanged(object? s, EventArgs e) => ApplyAppearance();
    public void Dispose() { _services.ConfigChanged -= OnConfigChanged; CancelPendingSave(); }
    public void SetTitle(string v) { if (Document is null || Document.Title == v) return; Document.Title = v; if (Document.LayoutOptions.ShowTitle) LayoutSurfaceInvalidated?.Invoke(); ScheduleSave(); }
    public void SetDescription(string v) { if (Document is not null && Document.Description != v) { Document.Description = v; ScheduleSave(); } }
    public void SetCategory(string v) { var t = v.Trim(); if (Document is not null && Document.Category != t) { Document.Category = t; ScheduleSave(); } }
    public void SetZoom(double v) { var z = Math.Round(Math.Clamp(v, 0.5, 2.0), 2); if (Math.Abs(_zoomLevel - z) < 0.001) return; _zoomLevel = z; ZoomChanged?.Invoke(); StateChanged?.Invoke(); }
    public void ZoomIn() => SetZoom(_zoomLevel + 0.15); public void ZoomOut() => SetZoom(_zoomLevel - 0.15); public void ResetZoom() { SetZoom(DefaultZoomLevel); ViewResetRequested?.Invoke(); }

    public bool IsTierSelected(Guid id) => _selectedTierIds.Contains(id);
    public void ToggleTierSelection(Guid id) { if (!_selectedTierIds.Add(id)) _selectedTierIds.Remove(id); StateChanged?.Invoke(); LayoutSurfaceInvalidated?.Invoke(); }
    public void SelectAllTiers() { foreach (var t in Tiers) _selectedTierIds.Add(t.Id); StateChanged?.Invoke(); LayoutSurfaceInvalidated?.Invoke(); }
    public void ClearTierSelection() { _selectedTierIds.Clear(); StateChanged?.Invoke(); LayoutSurfaceInvalidated?.Invoke(); }
    public async Task DeleteSelectedTiersAsync() { var ids = _selectedTierIds.ToList(); if (ids.Count == 0) return; _isTierSelectionMode = false; _selectedTierIds.Clear(); await MutateAsync(d => d.DeleteTiers(ids) > 0); }
    public Task SetSelectedTiersColorAsync(string hex) => _selectedTierIds.Count == 0 ? Task.CompletedTask : MutateAsync(d => d.SetTiersColor(_selectedTierIds.ToList(), hex) > 0);

    public async Task LoadDocumentAsync(TierListDocument doc) {
        CancelPendingSave(); Document = doc; Document.NormalizeIntegrity(); _history.Clear(); ItemViewModels.Clear();
        _isTierSelectionMode = false; _selectedTierIds.Clear(); ApplyAppearance(false); await LoadIconAsync(); await RebuildAsync();
    }

    public void Clear() {
        CancelPendingSave(); Document = null; IconImage = null; _isTierSelectionMode = false; _selectedTierIds.Clear();
        _zoomLevel = DefaultZoomLevel; ItemViewModels.Clear(); _history.Clear(); StateChanged?.Invoke(); LayoutSurfaceInvalidated?.Invoke();
    }

    public void ApplyAppearance(bool notify = true) {
        TierLabelWidth = _services.Config.Appearance.TierLabelWidth; ShowItemLabels = _services.Config.Appearance.ShowItemLabels;
        TileDimension = _services.Config.GetTileSizeEnum() switch { TileSize.Compact => 88, TileSize.Large => 164, _ => 124 };
        _history.SetMaxDepth(_services.Config.Editor.UndoHistoryDepth);
        if (_saveTimer is not null) _saveTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_services.Config.Editor.AutosaveDelayMs, 100, 2000));
        if (notify) LayoutSurfaceInvalidated?.Invoke();
    }

    public Task UndoAsync() => RestoreSnapshotAsync(_history.Undo); public Task RedoAsync() => RestoreSnapshotAsync(_history.Redo);
    private async Task RestoreSnapshotAsync(Func<TierListDocument, TierListDocument?> pop) { if (Document is null || pop(Document.DeepClone()) is not { } snap) return; Document = snap; await LoadIconAsync(); await RebuildAsync(); ScheduleSave(); }
    public async Task MutateAsync(Func<TierListDocument, bool> change, bool reloadIcon = false) {
        if (Document is null) return; var snap = Document.DeepClone(); if (!change(Document)) return;
        _history.Push(snap); if (reloadIcon) await LoadIconAsync(); await RebuildAsync(); ScheduleSave();
    }

    public Task SwitchLayoutAsync(TierListLayout next) => MutateAsync(d => {
        if (d.Layout == next) return false; d.SwitchLayout(next);
        if (!LayoutMetadata.UsesTierRows(next)) { _isTierSelectionMode = false; _selectedTierIds.Clear(); } return true;
    });

    public Task UpdateLayoutOptionsAsync(Action<LayoutOptions> mutate) => MutateAsync(d => {
        var prevSize = d.LayoutOptions?.ItemSize; mutate(d.LayoutOptions ??= new()); d.LayoutOptions.Normalize();
        if (d.LayoutOptions.ItemSize != prevSize) foreach (var i in d.Items.Values) i.CustomSize = null;
        if (d.Layout == TierListLayout.AlignmentChart) d.EnsureAlignmentDimensions(); else if (d.Layout == TierListLayout.Bracket) d.SetBracketSize(d.LayoutOptions.BracketSize);
        d.Touch(); return true;
    });

    public async Task SetIconFromFileAsync(string path) {
        if (Document is null || !File.Exists(path)) return;
        try { var rec = await _services.AssetStore.ImportFileAsync(path); await MutateAsync(d => { d.IconAssetId = rec.Id; d.Touch(); return true; }, true); }
        catch (Exception ex) { _services.Notify("Could not set icon", ex.Message, InfoBarSeverity.Warning); }
    }

    public Task AddTierAsync() => MutateAsync(d => {
        d.Tiers.Add(new() { Name = d.Layout == TierListLayout.RankedList ? $"#{d.Tiers.Count + 1}" : $"Tier {d.Tiers.Count + 1}", ColorHex = ColorHelperEx.MinimalPalette[d.Tiers.Count % ColorHelperEx.MinimalPalette.Length] });
        d.Touch(); return true;
    });

    public bool UpdateTier(Guid id, string name, string hex, bool invalidate = true, bool pushUndo = true) {
        if (Document?.Tiers.FirstOrDefault(t => t.Id == id) is not { } row) return false;
        var trimmed = string.IsNullOrWhiteSpace(name) ? row.Name : name.Trim();
        if (row.Name == trimmed && row.ColorHex.Equals(hex, StringComparison.OrdinalIgnoreCase)) return false;
        if (pushUndo) { _history.Push(Document.DeepClone()); StateChanged?.Invoke(); }
        row.Name = trimmed; row.ColorHex = hex; Document.Touch(); if (invalidate) LayoutSurfaceInvalidated?.Invoke(); ScheduleSave(); return true;
    }

    public Task SetItemCustomSizeAsync(Guid id, double? size) => MutateAsync(d => {
        if (!d.Items.TryGetValue(id, out var i)) return false;
        double? n = size.HasValue ? Math.Round(Math.Clamp(size.Value, 48, 320)) : null;
        if (i.CustomSize == n) return false; i.CustomSize = n; d.Touch(); return true;
    });

    public Task ResetAllThumbnailSizesAsync() => MutateAsync(d => { var ch = false; foreach (var i in d.Items.Values) if (i.CustomSize.HasValue) { i.CustomSize = null; ch = true; } if (ch) d.Touch(); return ch; });
    public Task AddTextItemAsync(string? label, string? notes = null) => MutateAsync(d => { d.AddItem(new() { Label = label?.Trim() ?? "", Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(), AccentColor = ColorHelperEx.MinimalPalette[d.Items.Count % ColorHelperEx.MinimalPalette.Length] }); return true; });
    public Task UpdateItemAsync(Guid id, string label, string? notes, string? assetId, string? coverId) => MutateAsync(d => {
        if (!d.Items.TryGetValue(id, out var i)) return false;
        i.Label = label.Trim(); i.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        i.AssetId = string.IsNullOrWhiteSpace(assetId) ? null : assetId; i.CoverAssetId = string.IsNullOrWhiteSpace(coverId) ? null : coverId;
        d.Touch(); return true;
    });

    public async Task AddFilesAsync(IEnumerable<string> paths, Guid? tierId = null, string? bracketSlot = null, (double X, double Y)? pos = null) {
        if (Document is null) return;
        var valid = paths.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).ToList(); if (valid.Count == 0) return;
        var (snap, added) = (Document.DeepClone(), 0);
        await _services.AssetStore.RunBatchAsync(async () => {
            foreach (var p in valid) {
                try { PlaceNewAssetItem((await _services.AssetStore.ImportFileAsync(p)).Id, tierId, bracketSlot, pos, added++); if (bracketSlot is not null) break; }
                catch (Exception ex) { _services.Notify("Could not attach file", $"{Path.GetFileName(p)}: {ex.Message}", InfoBarSeverity.Warning); }
            }
        });
        if (added > 0) { _history.Push(snap); await RebuildAsync(); ScheduleSave(); }
    }

    public async Task AddBrowserDropAsync(BrowserDropPayload payload, Guid? tierId = null, string? bracketSlot = null, (double X, double Y)? pos = null) {
        if (Document is null) return;
        var (cands, refOrig) = WebImageHelper.ExtractImageCandidates(payload.Html, payload.WebLink, payload.Text);
        var dl = cands.Count > 0 ? await WebImageHelper.DownloadImageAsync(cands, refOrig) : null;
        var (bytes, name) = dl is { } d ? (d.Bytes, d.FileName) : payload.BitmapBytes is { Length: > 0 } bmp ? (bmp, $"browser-image{WebImageHelper.DetectImageExtension(bmp) ?? ".png"}") : (null, null);
        if (bytes is null || string.IsNullOrWhiteSpace(name)) { _services.Notify("Could not import image", "No image could be downloaded from the dropped browser item.", InfoBarSeverity.Warning); return; }
        try {
            var snap = Document.DeepClone(); using var ms = new MemoryStream(bytes, false);
            PlaceNewAssetItem((await _services.AssetStore.ImportStreamAsync(ms, name)).Id, tierId, bracketSlot, pos, 0);
            _history.Push(snap); await RebuildAsync(); ScheduleSave();
        }
        catch (Exception ex) { _services.Notify("Could not import image", ex.Message, InfoBarSeverity.Warning); }
    }

    private void PlaceNewAssetItem(string assetId, Guid? tierId, string? bracketSlot, (double X, double Y)? pos, int offset) {
        var doc = Document!; var item = new TierItem { Label = "", AssetId = assetId, AccentColor = ColorHelperEx.MinimalPalette[doc.Items.Count % ColorHelperEx.MinimalPalette.Length] };
        if (bracketSlot is not null) { doc.Items[item.Id] = item; doc.SetBracketSlot(bracketSlot, item.Id); }
        else if (pos is { } pt) { doc.Items[item.Id] = item; doc.SetItemPosition(item.Id, Math.Clamp(pt.X + offset * 0.04, 0.04, 0.96), Math.Clamp(pt.Y + offset * 0.03, 0.05, 0.95)); }
        else doc.AddItem(item, tierId);
    }

    public void OpenItemFile(TierItemViewModel vm) => Launch(vm, false); public void RevealItemFile(TierItemViewModel vm) => Launch(vm, true);
    private void Launch(TierItemViewModel vm, bool reveal) {
        var fp = _services.AssetStore.GetAssetFilePath(vm.Model.AssetId);
        var ok = reveal ? _services.ShellLauncher.RevealInExplorer(fp, out var e) : _services.ShellLauncher.OpenFile(fp, out e);
        if (!ok && e is not null) _services.Notify(reveal ? "Cannot reveal file" : "Cannot open file", e, InfoBarSeverity.Warning);
    }

    public void CancelPendingSave() { _savePending = false; _saveTimer?.Stop(); _saveCts?.Cancel(); }
    public Task SaveNowAsync() { CancelPendingSave(); return Document is null ? Task.CompletedTask : SaveSnapshotAsync(Document.DeepClone(), CancellationToken.None); }
    public Task FlushPendingSaveAsync() => _savePending ? SaveNowAsync() : Task.CompletedTask;
    public void FlushPendingSaveSync() { if (!_savePending || Document is not { } d) return; CancelPendingSave(); var snap = d.DeepClone(); try { Task.Run(() => _services.TierListRepository.SaveAsync(snap)).GetAwaiter().GetResult(); } catch { } }
    private async Task LoadIconAsync() => IconImage = Document is not null && !string.IsNullOrWhiteSpace(Document.IconAssetId) ? await _services.AssetVisuals.GetThumbnailAsync(Document.IconAssetId) : null;

    private void ScheduleSave() {
        _savePending = true;
        if (DispatcherQueue.GetForCurrentThread() is not { } dq) { _ = FlushScheduledSaveAsync(); return; }
        var delay = TimeSpan.FromMilliseconds(Math.Clamp(_services.Config.Editor.AutosaveDelayMs, 100, 2000));
        if (_saveTimer is null) { _saveTimer = dq.CreateTimer(); _saveTimer.Interval = delay; _saveTimer.IsRepeating = false; _saveTimer.Tick += (_, _) => _ = FlushScheduledSaveAsync(); }
        else _saveTimer.Interval = delay;
        _saveTimer.Stop(); _saveTimer.Start();
    }

    private async Task FlushScheduledSaveAsync() {
        _savePending = false; if (Document is null) return; _saveCts?.Cancel(); var cts = _saveCts = new CancellationTokenSource();
        try { await SaveSnapshotAsync(Document.DeepClone(), cts.Token); } catch (OperationCanceledException) { } catch (Exception ex) { _services.Notify("Save failed", ex.Message, InfoBarSeverity.Error); }
    }

    private async Task SaveSnapshotAsync(TierListDocument snap, CancellationToken ct) { await _services.TierListRepository.SaveAsync(snap, ct); DocumentSaved?.Invoke(snap.ToSummary()); }

    private async Task RebuildAsync() {
        if (Document is null) return; Document.NormalizeIntegrity();
        foreach (var stale in ItemViewModels.Keys.Where(id => !Document.Items.ContainsKey(id)).ToList()) ItemViewModels.Remove(stale);
        List<Task>? pending = null;
        foreach (var (id, item) in Document.Items) {
            if (!ItemViewModels.TryGetValue(id, out var vm)) { vm = new(item, _services.AssetStore.TryGetRecord(item.AssetId)); ItemViewModels[id] = vm; (pending ??= []).Add(vm.LoadVisualAsync(_services)); }
            else if (vm.SyncModel(item, _services)) (pending ??= []).Add(vm.LoadVisualAsync(_services));
        }
        _selectedTierIds.IntersectWith(Document.Tiers.Select(t => t.Id));
        StateChanged?.Invoke(); LayoutSurfaceInvalidated?.Invoke();
        if (pending is { Count: > 0 }) { var anyAsync = pending.Any(t => !t.IsCompletedSuccessfully); await Task.WhenAll(pending); if (anyAsync) LayoutSurfaceInvalidated?.Invoke(); }
    }
}
