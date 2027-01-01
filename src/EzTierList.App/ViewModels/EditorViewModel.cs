using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EzTierList.App.ViewModels;

public sealed class UndoRedoStack<T>(int maxDepth = 50)
{
    private readonly LinkedList<T> _undo = new();
    private readonly Stack<T> _redo = new();
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public void Push(T snap) { _undo.AddLast(snap); while (_undo.Count > maxDepth) _undo.RemoveFirst(); _redo.Clear(); }
    public T? Undo(T cur) { if (_undo.Count == 0) return default; var p = _undo.Last!.Value; _undo.RemoveLast(); _redo.Push(cur); return p; }
    public T? Redo(T cur) { if (_redo.Count == 0) return default; var n = _redo.Pop(); _undo.AddLast(cur); return n; }
    public void Clear() { _undo.Clear(); _redo.Clear(); }
}

public sealed partial class TierItemViewModel : ObservableObject
{
    public TierItem Model { get; }
    public Guid Id => Model.Id;
    public AssetRecord? AssetRecord { get; private set; }
    public double? NaturalAspectRatio { get; private set; }

    [ObservableProperty] public partial string Label { get; set; }
    [ObservableProperty] public partial string Notes { get; set; }
    [ObservableProperty] public partial ImageSource? Thumbnail { get; set; }
    [ObservableProperty] public partial bool ShowLabel { get; set; } = true;
    [ObservableProperty] public partial double TileDimension { get; set; } = 124;
    [ObservableProperty] public partial string ExtensionBadge { get; set; } = "";
    [ObservableProperty] public partial bool HasAttachedFile { get; set; }
    [ObservableProperty] public partial bool ShowFallbackGlyph { get; set; }
    [ObservableProperty] public partial string TooltipText { get; set; } = "";
    [ObservableProperty] public partial string AccentColorHex { get; set; } = "#4C566A";

    public bool HasLabel => !string.IsNullOrWhiteSpace(Label);
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public string DisplayLabel => Label.Trim();

    public TierItemViewModel(TierItem model, AssetRecord? rec, bool showLabel, double tileDim)
    {
        Model = model; AssetRecord = rec; Label = model.Label; Notes = model.Notes ?? "";
        ShowLabel = showLabel; TileDimension = tileDim;
        Refresh();
    }

    public void UpdateDisplayOptions(bool showLabel, double tileDim) { ShowLabel = showLabel; TileDimension = tileDim; }

    public void Refresh()
    {
        HasAttachedFile = !string.IsNullOrWhiteSpace(Model.AssetId) && AssetRecord is not null;
        ExtensionBadge = AssetRecord?.Kind == AssetKind.File
            ? (string.IsNullOrWhiteSpace(AssetRecord.Extension) ? "FILE" : AssetRecord.Extension.TrimStart('.').ToUpperInvariant()) : "";
        AccentColorHex = string.IsNullOrWhiteSpace(Model.AccentColor) ? "#4C566A" : Model.AccentColor;
        var tips = new List<string>();
        if (HasLabel) tips.Add(DisplayLabel);
        if (AssetRecord is not null) tips.Add($"File: {AssetRecord.OriginalFileName}");
        if (HasNotes) tips.Add(Notes);
        if (tips.Count == 0) tips.Add(HasAttachedFile ? AssetRecord?.OriginalFileName ?? "File" : "Untitled item");
        if (HasAttachedFile) tips.Add("Double-click to open file");
        TooltipText = string.Join("\n", tips);
        ShowFallbackGlyph = Thumbnail is null;
        OnPropertyChanged(nameof(HasLabel));
        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(DisplayLabel));
    }

    public async Task LoadVisualAsync(AppServices svc)
    {
        AssetRecord = svc.AssetStore.TryGetRecord(Model.AssetId);
        var visualId = !string.IsNullOrWhiteSpace(Model.CoverAssetId) ? Model.CoverAssetId : Model.AssetId;
        Thumbnail = await svc.AssetVisuals.GetThumbnailAsync(visualId);
        NaturalAspectRatio = svc.AssetVisuals.GetNaturalAspectRatio(visualId);
        Refresh();
    }
}

public sealed partial class TierRowViewModel(TierRow model, double labelWidth) : ObservableObject
{
    public TierRow Model { get; } = model;
    public Guid Id => Model.Id;
    [ObservableProperty] public partial string Name { get; set; } = model.Name;
    [ObservableProperty] public partial string ColorHex { get; set; } = model.ColorHex;
    [ObservableProperty] public partial double LabelWidth { get; set; } = labelWidth;
    public ObservableCollection<TierItemViewModel> Items { get; } = [];
    partial void OnNameChanged(string value) => Model.Name = value;
    partial void OnColorHexChanged(string value) => Model.ColorHex = value;
}

public sealed partial class TierListEditorViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly UndoRedoStack<TierListDocument> _history = new(50);
    private readonly HashSet<Guid> _selectedTierIds = [];
    private CancellationTokenSource? _saveCts;
    private bool _loading;

    public TierListDocument? Document { get; private set; }
    public ObservableCollection<TierRowViewModel> Tiers { get; } = [];
    public ObservableCollection<TierItemViewModel> UnrankedItems { get; } = [];
    public Dictionary<Guid, TierItemViewModel> ItemViewModels { get; } = [];

    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Description { get; set; } = "";
    [ObservableProperty] public partial string Category { get; set; } = "";
    [ObservableProperty] public partial ImageSource? IconImage { get; set; }
    [ObservableProperty] public partial bool HasIcon { get; set; }
    [ObservableProperty] public partial TierListLayout Layout { get; set; }
    [ObservableProperty] public partial bool HasDocument { get; set; }
    [ObservableProperty] public partial bool CanUndo { get; set; }
    [ObservableProperty] public partial bool CanRedo { get; set; }
    [ObservableProperty] public partial double TierLabelWidth { get; set; } = 96;
    [ObservableProperty] public partial double TileDimension { get; set; } = 124;
    [ObservableProperty] public partial bool ShowItemLabels { get; set; } = true;
    [ObservableProperty] public partial bool IsTierSelectionMode { get; set; }
    [ObservableProperty] public partial double ZoomLevel { get; set; } = 1.0;

    public double EffectiveTileDimension => Document?.LayoutOptions.ItemSize ?? TileDimension;

    public bool HasUnrankedItems => UnrankedItems.Count > 0;
    public bool HasPlacedItems => Document is not null && (Document.Tiers.Any(t => t.ItemIds.Count > 0) || Document.BracketSlots.Count > 0 || Document.ItemPositions.Count > 0);
    public bool HasCustomSizedItems => Document is not null && Document.Items.Values.Any(i => i.CustomSize.HasValue);
    public bool SupportsAddTier => LayoutMetadata.UsesTierRows(Layout);
    public bool SupportsTiersMenu => LayoutMetadata.UsesTierRows(Layout) || Layout == TierListLayout.AlignmentChart;
    public bool SupportsTierSelection => SupportsAddTier && Tiers.Count > 0;
    public int SelectedTierCount => _selectedTierIds.Count;
    public bool HasSelectedTiers => _selectedTierIds.Count > 0;
    public string SelectedTierSummaryText => $"{_selectedTierIds.Count} tier(s) selected";
    public string AddTierButtonLabel => Layout == TierListLayout.RankedList ? "+ Rank" : "+ Tier";
    public bool SupportsLayoutOptions => true;
    public string ZoomPercentText => $"{Math.Round(ZoomLevel * 100):0}%";

    public int SelectedLayoutIndex
    {
        get => (int)Layout;
        set { if (!_loading && value >= 0 && value < LayoutMetadata.All.Count && LayoutMetadata.All[value] != Layout) _ = SwitchLayoutAsync(LayoutMetadata.All[value]); }
    }

    public event EventHandler<TierListSummary>? DocumentSaved;
    public event EventHandler? LayoutSurfaceInvalidated;
    public event EventHandler? ViewResetRequested;

    public TierListEditorViewModel(AppServices services)
    {
        _services = services;
        ApplyAppearance();
        _services.ConfigChanged += (_, _) => ApplyAppearance();
    }

    partial void OnLayoutChanged(TierListLayout value)
    {
        foreach (var p in new[] { nameof(SupportsAddTier), nameof(SupportsTiersMenu), nameof(SupportsTierSelection), nameof(AddTierButtonLabel), nameof(SupportsLayoutOptions), nameof(SelectedLayoutIndex) })
            OnPropertyChanged(p);
    }

    partial void OnTitleChanged(string value)
    {
        if (!_loading && Document is not null && Document.Title != value)
        {
            Document.Title = value;
            if (Document.LayoutOptions.ShowTitle) LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty);
            ScheduleSave();
        }
    }
    partial void OnDescriptionChanged(string value) { if (!_loading && Document is not null && Document.Description != value) { Document.Description = value; ScheduleSave(); } }
    partial void OnCategoryChanged(string value) { if (!_loading && Document is not null && Document.Category != value) { Document.Category = value.Trim(); ScheduleSave(); } }
    partial void OnZoomLevelChanged(double value) => OnPropertyChanged(nameof(ZoomPercentText));
    partial void OnIsTierSelectionModeChanged(bool value)
    {
        if (!value) _selectedTierIds.Clear();
        RaiseTierSelection();
        LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty);
    }

    public void SetZoom(double value) => ZoomLevel = Math.Round(Math.Clamp(value, 0.5, 2.0), 2);
    public void ZoomIn() => SetZoom(ZoomLevel + 0.15);
    public void ZoomOut() => SetZoom(ZoomLevel - 0.15);
    public void ResetZoom() { SetZoom(1.0); ViewResetRequested?.Invoke(this, EventArgs.Empty); }

    public bool IsTierSelected(Guid id) => _selectedTierIds.Contains(id);
    public void ToggleTierSelection(Guid id)
    {
        if (!_selectedTierIds.Add(id)) _selectedTierIds.Remove(id);
        RaiseTierSelection();
        LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty);
    }
    public void SelectAllTiers() { foreach (var t in Tiers) _selectedTierIds.Add(t.Id); RaiseTierSelection(); LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty); }
    public void ClearTierSelection() { _selectedTierIds.Clear(); RaiseTierSelection(); LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty); }
    public async Task DeleteSelectedTiersAsync()
    {
        var ids = _selectedTierIds.ToList();
        if (ids.Count == 0) return;
        IsTierSelectionMode = false;
        await MutateAsync(d => d.DeleteTiers(ids) > 0);
    }

    public async Task SetSelectedTiersColorAsync(string colorHex)
    {
        var ids = _selectedTierIds.ToList();
        if (ids.Count == 0) return;
        await MutateAsync(d => d.SetTiersColor(ids, colorHex) > 0);
    }

    public Task SetAllTiersColorAsync(string colorHex) =>
        MutateAsync(d => d.SetAllTiersColor(colorHex) > 0);
    private void RaiseTierSelection()
    {
        foreach (var p in new[] { nameof(SupportsTierSelection), nameof(SelectedTierCount), nameof(HasSelectedTiers), nameof(SelectedTierSummaryText) })
            OnPropertyChanged(p);
    }

    public async Task LoadDocumentAsync(TierListDocument doc)
    {
        _loading = true;
        try
        {
            Document = doc; Document.NormalizeIntegrity(); _history.Clear(); SyncUndo();
            IsTierSelectionMode = false;
            Title = doc.Title; Description = doc.Description; Category = doc.Category; Layout = doc.Layout; HasDocument = true;
            ApplyAppearance(); await LoadIconAsync(); await RebuildAsync();
        }
        finally { _loading = false; }
    }

    public void Clear()
    {
        Document = null; Title = Description = Category = ""; IconImage = null; HasIcon = false; HasDocument = false;
        IsTierSelectionMode = false; ZoomLevel = 1.0;
        Layout = TierListLayout.Classic; Tiers.Clear(); UnrankedItems.Clear(); ItemViewModels.Clear();
        _history.Clear(); SyncUndo(); RaiseTierSelection(); OnPropertyChanged(nameof(HasUnrankedItems)); OnPropertyChanged(nameof(HasPlacedItems)); OnPropertyChanged(nameof(HasCustomSizedItems)); LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty);
    }

    public void ApplyAppearance()
    {
        TierLabelWidth = _services.Config.Appearance.TierLabelWidth;
        ShowItemLabels = _services.Config.Appearance.ShowItemLabels;
        TileDimension = _services.Config.GetTileSizeEnum() switch { TileSize.Compact => 88, TileSize.Large => 164, _ => 124 };
        foreach (var t in Tiers) t.LabelWidth = TierLabelWidth;
        foreach (var i in ItemViewModels.Values) i.UpdateDisplayOptions(ShowItemLabels, TileDimension);
        LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty);
    }

    public Task UndoAsync() => RestoreSnapshotAsync(d => _history.Undo(d));
    public Task RedoAsync() => RestoreSnapshotAsync(d => _history.Redo(d));

    private async Task RestoreSnapshotAsync(Func<TierListDocument, TierListDocument?> pop)
    {
        if (Document is null || pop(Document.DeepClone()) is not { } snap) return;
        _loading = true;
        try { Document = snap; Title = snap.Title; Description = snap.Description; Category = snap.Category; Layout = snap.Layout; await LoadIconAsync(); await RebuildAsync(); }
        finally { _loading = false; }
        SyncUndo(); ScheduleSave();
    }

    public async Task MutateAsync(Func<TierListDocument, bool> change, bool reloadIcon = false)
    {
        if (Document is null) return;
        var snap = Document.DeepClone();
        if (!change(Document)) return;
        _history.Push(snap); SyncUndo();
        if (reloadIcon) await LoadIconAsync();
        await RebuildAsync();
        ScheduleSave();
    }

    public Task SwitchLayoutAsync(TierListLayout next) => MutateAsync(d =>
    {
        if (d.Layout == next) return false;
        _loading = true;
        try { d.SwitchLayout(next); Layout = d.Layout; if (!LayoutMetadata.UsesTierRows(next)) IsTierSelectionMode = false; } finally { _loading = false; }
        return true;
    });

    public Task UpdateLayoutOptionsAsync(Action<LayoutOptions> mutate) => MutateAsync(d =>
    {
        var prevItemSize = d.LayoutOptions?.ItemSize;
        mutate(d.LayoutOptions ??= new()); d.LayoutOptions.Normalize();
        if (d.LayoutOptions.ItemSize != prevItemSize)
            foreach (var item in d.Items.Values) item.CustomSize = null;
        if (d.Layout == TierListLayout.AlignmentChart) d.EnsureAlignmentDimensions();
        else if (d.Layout == TierListLayout.Bracket) d.SetBracketSize(d.LayoutOptions.BracketSize);
        d.Touch(); return true;
    });

    public async Task SetIconFromFileAsync(string path)
    {
        if (Document is null || !File.Exists(path)) return;
        try { var rec = await _services.AssetStore.ImportFileAsync(path); await MutateAsync(d => { d.IconAssetId = rec.Id; d.Touch(); return true; }, reloadIcon: true); }
        catch (Exception ex) { _services.Notify("Could not set icon", ex.Message, InfoBarSeverity.Warning); }
    }

    public Task ClearIconAsync() => MutateAsync(d => { if (string.IsNullOrWhiteSpace(d.IconAssetId)) return false; d.IconAssetId = null; d.Touch(); return true; }, reloadIcon: true);

    public Task AddTierAsync() => MutateAsync(d =>
    {
        var name = d.Layout == TierListLayout.RankedList ? $"#{d.Tiers.Count + 1}" : $"Tier {d.Tiers.Count + 1}";
        d.Tiers.Add(new() { Name = name, ColorHex = ColorHelperEx.MinimalPalette[d.Tiers.Count % ColorHelperEx.MinimalPalette.Length] });
        d.Touch(); return true;
    });

    public bool UpdateTier(Guid id, string name, string hex, bool invalidateSurface = true, bool pushUndo = true)
    {
        if (Document?.Tiers.FirstOrDefault(t => t.Id == id) is not { } row) return false;
        var trimmed = string.IsNullOrWhiteSpace(name) ? row.Name : name.Trim();
        if (row.Name == trimmed && string.Equals(row.ColorHex, hex, StringComparison.OrdinalIgnoreCase)) return false;
        if (pushUndo) { _history.Push(Document.DeepClone()); SyncUndo(); }
        row.Name = trimmed; row.ColorHex = hex; Document.Touch();
        if (Tiers.FirstOrDefault(t => t.Id == id) is { } vm) { vm.Name = trimmed; vm.ColorHex = hex; }
        if (invalidateSurface) LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty);
        ScheduleSave();
        return true;
    }

    public Task MoveTierAsync(Guid id, int delta) => MutateAsync(d => d.MoveTier(id, delta));
    public Task ClearTierAsync(Guid id) => MutateAsync(d => d.ClearTier(id));
    public Task DeleteTierAsync(Guid id) => MutateAsync(d => d.DeleteTier(id));
    public Task ResetAllToUnrankedAsync() => MutateAsync(d => { d.ResetAllItemsToUnranked(); return true; });
    public Task MoveItemAsync(Guid id, Guid? tierId, int? idx = null) => MutateAsync(d => d.MoveItem(id, tierId, idx));
    public Task SwapItemsAsync(Guid firstId, Guid secondId, string? firstBracketSlot = null, string? secondBracketSlot = null) =>
        MutateAsync(d => d.SwapItems(firstId, secondId, firstBracketSlot, secondBracketSlot));
    public Task RemoveItemAsync(Guid id) => MutateAsync(d => d.RemoveItem(id));
    public Task UnplaceItemAsync(Guid id) => MutateAsync(d => d.UnplaceItem(id));
    public Task SetBracketSlotAsync(string key, Guid id) => MutateAsync(d => d.SetBracketSlot(key, id));
    public Task AdvanceBracketSlotAsync(string key) => MutateAsync(d => d.AdvanceBracketSlot(key));
    public Task ClearBracketSlotAsync(string key) => MutateAsync(d => d.ClearBracketSlot(key));
    public Task SetItemPositionAsync(Guid id, double x, double y) => MutateAsync(d => d.SetItemPosition(id, x, y));

    public Task SetItemCustomSizeAsync(Guid id, double? customSize) => MutateAsync(d =>
    {
        if (!d.Items.TryGetValue(id, out var item)) return false;
        double? next = customSize.HasValue ? Math.Round(Math.Clamp(customSize.Value, 48, 320)) : null;
        if (item.CustomSize == next) return false;
        item.CustomSize = next;
        d.Touch();
        return true;
    });

    public Task ResetAllThumbnailSizesAsync() => MutateAsync(d =>
    {
        var changed = false;
        foreach (var item in d.Items.Values)
            if (item.CustomSize.HasValue)
            { item.CustomSize = null; changed = true; }
        if (changed) d.Touch();
        return changed;
    });

    public Task AddTextItemAsync(string? label, string? notes = null) => MutateAsync(d =>
    {
        d.AddItem(new() { Label = label?.Trim() ?? "", Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(), AccentColor = ColorHelperEx.MinimalPalette[d.Items.Count % ColorHelperEx.MinimalPalette.Length] });
        return true;
    });

    public Task UpdateItemAsync(Guid id, string label, string? notes, string? assetId, string? coverId) => MutateAsync(d =>
    {
        if (!d.Items.TryGetValue(id, out var item)) return false;
        item.Label = label.Trim(); item.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        item.AssetId = string.IsNullOrWhiteSpace(assetId) ? null : assetId;
        item.CoverAssetId = string.IsNullOrWhiteSpace(coverId) ? null : coverId;
        d.Touch(); return true;
    });

    public async Task AddFilesAsync(IEnumerable<string> paths, Guid? tierId = null, string? bracketSlot = null, (double X, double Y)? pos = null)
    {
        if (Document is null) return;
        var valid = paths.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).ToList();
        if (valid.Count == 0) return;
        var snap = Document.DeepClone();
        var added = 0;
        foreach (var path in valid)
        {
            try
            {
                var rec = await _services.AssetStore.ImportFileAsync(path);
                var item = new TierItem { Label = "", AssetId = rec.Id, AccentColor = ColorHelperEx.MinimalPalette[(Document.Items.Count + added) % ColorHelperEx.MinimalPalette.Length] };
                if (bracketSlot is not null) { Document.Items[item.Id] = item; Document.SetBracketSlot(bracketSlot, item.Id); break; }
                if (pos is { } pt) { Document.Items[item.Id] = item; Document.SetItemPosition(item.Id, Math.Clamp(pt.X + added * 0.04, 0.04, 0.96), Math.Clamp(pt.Y + added * 0.03, 0.05, 0.95)); }
                else Document.AddItem(item, tierId);
                added++;
            }
            catch (Exception ex) { _services.Notify("Could not attach file", $"{Path.GetFileName(path)}: {ex.Message}", InfoBarSeverity.Warning); }
        }
        if (added > 0 || bracketSlot is not null) { _history.Push(snap); SyncUndo(); await RebuildAsync(); ScheduleSave(); }
    }

    public async Task AddBrowserDropAsync(Views.BrowserDropPayload payload, Guid? tierId = null, string? bracketSlot = null, (double X, double Y)? pos = null)
    {
        if (Document is null) return;
        byte[]? bytes = null;
        string? fileName = null;

        var (candidates, referer) = Core.Storage.WebImageHelper.ExtractImageCandidates(payload.Html, payload.WebLink, payload.Text);
        if (candidates.Count > 0 && await Core.Storage.WebImageHelper.DownloadImageAsync(candidates, referer) is { } dl)
        {
            bytes = dl.Bytes;
            fileName = dl.FileName;
        }
        else if (payload.BitmapBytes is { Length: > 0 } bmp)
        {
            var ext = Core.Storage.WebImageHelper.DetectImageExtension(bmp) ?? ".png";
            bytes = bmp;
            fileName = $"browser-image{ext}";
        }

        if (bytes is null || string.IsNullOrWhiteSpace(fileName))
        {
            _services.Notify("Could not import image", "No image could be downloaded from the dropped browser item.", InfoBarSeverity.Warning);
            return;
        }

        try
        {
            var snap = Document.DeepClone();
            using var ms = new MemoryStream(bytes, writable: false);
            var rec = await _services.AssetStore.ImportStreamAsync(ms, fileName);
            var item = new TierItem { Label = "", AssetId = rec.Id, AccentColor = ColorHelperEx.MinimalPalette[Document.Items.Count % ColorHelperEx.MinimalPalette.Length] };
            if (bracketSlot is not null) { Document.Items[item.Id] = item; Document.SetBracketSlot(bracketSlot, item.Id); }
            else if (pos is { } pt) { Document.Items[item.Id] = item; Document.SetItemPosition(item.Id, Math.Clamp(pt.X, 0.04, 0.96), Math.Clamp(pt.Y, 0.05, 0.95)); }
            else Document.AddItem(item, tierId);
            _history.Push(snap); SyncUndo(); await RebuildAsync(); ScheduleSave();
        }
        catch (Exception ex) { _services.Notify("Could not import image", ex.Message, InfoBarSeverity.Warning); }
    }

    public void OpenItemFile(TierItemViewModel vm) => Launch(vm, false);
    public void RevealItemFile(TierItemViewModel vm) => Launch(vm, true);
    private void Launch(TierItemViewModel vm, bool reveal)
    {
        var fp = _services.AssetStore.GetAssetFilePath(vm.Model.AssetId);
        var ok = reveal ? _services.ShellLauncher.RevealInExplorer(fp, out var err) : _services.ShellLauncher.OpenFile(fp, out err);
        if (!ok && err is not null) _services.Notify(reveal ? "Cannot reveal file" : "Cannot open file", err, InfoBarSeverity.Warning);
    }

    public void CancelPendingSave() => _saveCts?.Cancel();

    public async Task SaveNowAsync()
    {
        _saveCts?.Cancel();
        if (Document is null) return;
        await _services.TierListRepository.SaveAsync(Document);
        DocumentSaved?.Invoke(this, Document.ToSummary());
    }

    private void SyncUndo() { CanUndo = _history.CanUndo; CanRedo = _history.CanRedo; }

    private async Task LoadIconAsync()
    {
        IconImage = Document is not null && !string.IsNullOrWhiteSpace(Document.IconAssetId)
            ? await _services.AssetVisuals.GetThumbnailAsync(Document.IconAssetId) : null;
        HasIcon = IconImage is not null;
    }

    private void ScheduleSave()
    {
        _saveCts?.Cancel();
        var cts = _saveCts = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(250, cts.Token);
                if (Document is not null && !cts.Token.IsCancellationRequested)
                {
                    await _services.TierListRepository.SaveAsync(Document, cts.Token);
                    DocumentSaved?.Invoke(this, Document.ToSummary());
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { _services.Notify("Save failed", ex.Message, InfoBarSeverity.Error); }
        }, cts.Token);
    }

    private async Task RebuildAsync()
    {
        if (Document is null) return;
        Document.NormalizeIntegrity();
        ItemViewModels.Clear(); Tiers.Clear(); UnrankedItems.Clear();
        var tasks = new List<Task>();
        foreach (var item in Document.Items.Values)
        {
            var vm = new TierItemViewModel(item, _services.AssetStore.TryGetRecord(item.AssetId), ShowItemLabels, TileDimension);
            ItemViewModels[item.Id] = vm;
            tasks.Add(vm.LoadVisualAsync(_services));
        }
        foreach (var row in Document.Tiers)
        {
            var rvm = new TierRowViewModel(row, TierLabelWidth);
            foreach (var id in row.ItemIds) if (ItemViewModels.TryGetValue(id, out var ivm)) rvm.Items.Add(ivm);
            Tiers.Add(rvm);
        }
        foreach (var id in Document.UnrankedItemIds) if (ItemViewModels.TryGetValue(id, out var ivm)) UnrankedItems.Add(ivm);
        _selectedTierIds.IntersectWith(Tiers.Select(t => t.Id));
        RaiseTierSelection();
        OnPropertyChanged(nameof(HasUnrankedItems));
        OnPropertyChanged(nameof(HasPlacedItems));
        OnPropertyChanged(nameof(HasCustomSizedItems));
        LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty);
        await Task.WhenAll(tasks);
        LayoutSurfaceInvalidated?.Invoke(this, EventArgs.Empty);
    }
}
