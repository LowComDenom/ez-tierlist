using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.ViewModels;

public sealed partial class TierListEditorViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly UndoRedoStack<TierListDocument> _history = new(50);
    private readonly CancellationTokenSource _lifetimeCts = new();
    private CancellationTokenSource? _saveDebounceCts;
    private bool _isLoading;

    public TierListDocument? Document { get; private set; }

    public ObservableCollection<TierRowViewModel> Tiers { get; } = [];
    public ObservableCollection<TierItemViewModel> UnrankedItems { get; } = [];

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasDocument { get; set; }

    [ObservableProperty]
    public partial bool CanUndo { get; set; }

    [ObservableProperty]
    public partial bool CanRedo { get; set; }

    [ObservableProperty]
    public partial double TierLabelWidth { get; set; } = 96.0;

    [ObservableProperty]
    public partial double TileDimension { get; set; } = 92.0;

    [ObservableProperty]
    public partial bool ShowItemLabels { get; set; } = true;

    public bool HasUnrankedItems => UnrankedItems.Count > 0;
    public int TotalItemCount => Document?.Items.Count ?? 0;

    public event EventHandler<TierListSummary>? DocumentSaved;

    public TierListEditorViewModel(AppServices services)
    {
        _services = services;
        ApplyAppearanceFromConfig();
        _services.ConfigChanged += (_, _) => ApplyAppearanceFromConfig();
    }

    public async Task LoadDocumentAsync(TierListDocument document)
    {
        _isLoading = true;
        try
        {
            Document = document;
            _history.Clear();
            UpdateUndoRedoState();

            Title = document.Title;
            Description = document.Description;
            HasDocument = true;
            ApplyAppearanceFromConfig();
            await RebuildCollectionsAsync();
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void Clear()
    {
        Document = null;
        Title = string.Empty;
        Description = string.Empty;
        Tiers.Clear();
        UnrankedItems.Clear();
        _history.Clear();
        HasDocument = false;
        UpdateUndoRedoState();
        OnPropertyChanged(nameof(HasUnrankedItems));
        OnPropertyChanged(nameof(TotalItemCount));
    }

    partial void OnTitleChanged(string value)
    {
        if (_isLoading || Document is null)
        {
            return;
        }

        if (!string.Equals(Document.Title, value, StringComparison.Ordinal))
        {
            Document.Title = value;
            ScheduleSave();
        }
    }

    partial void OnDescriptionChanged(string value)
    {
        if (_isLoading || Document is null)
        {
            return;
        }

        if (!string.Equals(Document.Description, value, StringComparison.Ordinal))
        {
            Document.Description = value;
            ScheduleSave();
        }
    }

    public void ApplyAppearanceFromConfig()
    {
        var appearance = _services.Config.Appearance;
        TierLabelWidth = appearance.TierLabelWidth;
        ShowItemLabels = appearance.ShowItemLabels;
        TileDimension = _services.Config.GetTileSizeEnum() switch
        {
            TileSize.Compact => 68.0,
            TileSize.Large => 124.0,
            _ => 92.0
        };

        foreach (var tier in Tiers)
        {
            tier.LabelWidth = TierLabelWidth;
            foreach (var item in tier.Items)
            {
                item.UpdateDisplayOptions(ShowItemLabels, TileDimension);
            }
        }

        foreach (var item in UnrankedItems)
        {
            item.UpdateDisplayOptions(ShowItemLabels, TileDimension);
        }
    }

    private void PushHistory()
    {
        if (Document is null)
        {
            return;
        }

        _history.Push(Document.DeepClone());
        UpdateUndoRedoState();
    }

    private void UpdateUndoRedoState()
    {
        CanUndo = _history.CanUndo;
        CanRedo = _history.CanRedo;
    }

    [RelayCommand]
    public async Task UndoAsync()
    {
        if (Document is null || !_history.CanUndo)
        {
            return;
        }

        var prev = _history.Undo(Document.DeepClone());
        if (prev is null)
        {
            return;
        }

        _isLoading = true;
        try
        {
            Document = prev;
            Title = prev.Title;
            Description = prev.Description;
            await RebuildCollectionsAsync();
        }
        finally
        {
            _isLoading = false;
        }

        UpdateUndoRedoState();
        ScheduleSave();
    }

    [RelayCommand]
    public async Task RedoAsync()
    {
        if (Document is null || !_history.CanRedo)
        {
            return;
        }

        var next = _history.Redo(Document.DeepClone());
        if (next is null)
        {
            return;
        }

        _isLoading = true;
        try
        {
            Document = next;
            Title = next.Title;
            Description = next.Description;
            await RebuildCollectionsAsync();
        }
        finally
        {
            _isLoading = false;
        }

        UpdateUndoRedoState();
        ScheduleSave();
    }

    public async Task AddTierAsync(string? name = null, string? colorHex = null)
    {
        if (Document is null)
        {
            return;
        }

        PushHistory();
        var palette = ColorHelperEx.MinimalPalette;
        var chosenColor = colorHex ?? palette[Document.Tiers.Count % palette.Length];
        var chosenName = string.IsNullOrWhiteSpace(name) ? $"Tier {Document.Tiers.Count + 1}" : name.Trim();

        Document.Tiers.Add(new TierRow
        {
            Id = Guid.NewGuid(),
            Name = chosenName,
            ColorHex = chosenColor
        });
        Document.Touch();

        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public void UpdateTier(Guid tierId, string newName, string newColorHex)
    {
        if (Document is null)
        {
            return;
        }

        var row = Document.Tiers.FirstOrDefault(t => t.Id == tierId);
        if (row is null)
        {
            return;
        }

        var trimmedName = string.IsNullOrWhiteSpace(newName) ? row.Name : newName.Trim();
        if (row.Name == trimmedName && string.Equals(row.ColorHex, newColorHex, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        PushHistory();
        row.Name = trimmedName;
        row.ColorHex = newColorHex;
        Document.Touch();

        var vm = Tiers.FirstOrDefault(t => t.Id == tierId);
        if (vm is not null)
        {
            vm.Name = trimmedName;
            vm.ColorHex = newColorHex;
        }

        ScheduleSave();
    }

    public async Task MoveTierAsync(Guid tierId, int delta)
    {
        if (Document is null)
        {
            return;
        }

        var snapshot = Document.DeepClone();
        if (!Document.MoveTier(tierId, delta))
        {
            return;
        }

        _history.Push(snapshot);
        UpdateUndoRedoState();
        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public async Task ClearTierAsync(Guid tierId)
    {
        if (Document is null)
        {
            return;
        }

        var snapshot = Document.DeepClone();
        if (!Document.ClearTier(tierId))
        {
            return;
        }

        _history.Push(snapshot);
        UpdateUndoRedoState();
        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public async Task DeleteTierAsync(Guid tierId)
    {
        if (Document is null)
        {
            return;
        }

        PushHistory();
        Document.DeleteTier(tierId);
        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public async Task ResetAllToUnrankedAsync()
    {
        if (Document is null)
        {
            return;
        }

        PushHistory();
        Document.ResetAllItemsToUnranked();
        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public async Task AddFilesAsync(IEnumerable<string> filePaths, Guid? targetTierId = null, int? insertIndex = null)
    {
        if (Document is null)
        {
            return;
        }

        var validPaths = filePaths.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).ToList();
        if (validPaths.Count == 0)
        {
            return;
        }

        PushHistory();
        var addedCount = 0;

        foreach (var path in validPaths)
        {
            try
            {
                var record = await _services.AssetStore.ImportFileAsync(path);
                var label = Path.GetFileNameWithoutExtension(record.OriginalFileName);
                if (string.IsNullOrWhiteSpace(label))
                {
                    label = record.OriginalFileName;
                }

                var item = new TierItem
                {
                    Id = Guid.NewGuid(),
                    Label = label,
                    AssetId = record.Id,
                    AccentColor = ColorHelperEx.MinimalPalette[(Document.Items.Count + addedCount) % ColorHelperEx.MinimalPalette.Length]
                };

                var idx = insertIndex.HasValue ? insertIndex.Value + addedCount : (int?)null;
                Document.AddItem(item, targetTierId, idx);
                addedCount++;
            }
            catch (Exception ex)
            {
                _services.Notify("Could not attach file", $"{Path.GetFileName(path)}: {ex.Message}", InfoBarSeverity.Warning);
            }
        }

        if (addedCount > 0)
        {
            await RebuildCollectionsAsync();
            ScheduleSave();
        }
    }

    public async Task AddTextItemAsync(string label, string? notes = null, string? accentColor = null, Guid? targetTierId = null)
    {
        if (Document is null || string.IsNullOrWhiteSpace(label))
        {
            return;
        }

        PushHistory();
        var item = new TierItem
        {
            Id = Guid.NewGuid(),
            Label = label.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            AccentColor = string.IsNullOrWhiteSpace(accentColor)
                ? ColorHelperEx.MinimalPalette[Document.Items.Count % ColorHelperEx.MinimalPalette.Length]
                : accentColor
        };

        Document.AddItem(item, targetTierId);
        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public async Task UpdateItemAsync(
        Guid itemId,
        string label,
        string? notes,
        string? assetId,
        string? coverAssetId,
        string? accentColor)
    {
        if (Document is null || !Document.Items.TryGetValue(itemId, out var item))
        {
            return;
        }

        PushHistory();
        item.Label = label.Trim();
        item.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        item.AssetId = string.IsNullOrWhiteSpace(assetId) ? null : assetId;
        item.CoverAssetId = string.IsNullOrWhiteSpace(coverAssetId) ? null : coverAssetId;
        item.AccentColor = string.IsNullOrWhiteSpace(accentColor) ? item.AccentColor : accentColor;
        Document.Touch();

        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public async Task MoveItemAsync(Guid itemId, Guid? targetTierId, int? insertIndex = null)
    {
        if (Document is null)
        {
            return;
        }

        var snapshot = Document.DeepClone();
        if (!Document.MoveItem(itemId, targetTierId, insertIndex))
        {
            return;
        }

        _history.Push(snapshot);
        UpdateUndoRedoState();
        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public async Task RemoveItemAsync(Guid itemId)
    {
        if (Document is null)
        {
            return;
        }

        var snapshot = Document.DeepClone();
        if (!Document.RemoveItem(itemId))
        {
            return;
        }

        _history.Push(snapshot);
        UpdateUndoRedoState();
        await RebuildCollectionsAsync();
        ScheduleSave();
    }

    public void OpenItemFile(TierItemViewModel itemVm)
    {
        if (string.IsNullOrWhiteSpace(itemVm.Model.AssetId))
        {
            return;
        }

        var path = _services.AssetStore.GetAssetFilePath(itemVm.Model.AssetId);
        if (!_services.ShellLauncher.OpenFile(path, out var error) && error is not null)
        {
            _services.Notify("Cannot open file", error, InfoBarSeverity.Warning);
        }
    }

    public void RevealItemFile(TierItemViewModel itemVm)
    {
        if (string.IsNullOrWhiteSpace(itemVm.Model.AssetId))
        {
            return;
        }

        var path = _services.AssetStore.GetAssetFilePath(itemVm.Model.AssetId);
        if (!_services.ShellLauncher.RevealInExplorer(path, out var error) && error is not null)
        {
            _services.Notify("Cannot reveal file", error, InfoBarSeverity.Warning);
        }
    }

    public async Task SaveNowAsync()
    {
        _saveDebounceCts?.Cancel();
        if (Document is null)
        {
            return;
        }

        await _services.TierListRepository.SaveAsync(Document);
        DocumentSaved?.Invoke(this, Document.ToSummary());
    }

    private void ScheduleSave()
    {
        _saveDebounceCts?.Cancel();
        _saveDebounceCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        var token = _saveDebounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(250, token);
                if (Document is not null && !token.IsCancellationRequested)
                {
                    await _services.TierListRepository.SaveAsync(Document, token);
                    DocumentSaved?.Invoke(this, Document.ToSummary());
                }
            }
            catch (OperationCanceledException)
            {
                // Debounced by a newer edit.
            }
            catch (Exception ex)
            {
                _services.Notify("Save failed", ex.Message, InfoBarSeverity.Error);
            }
        }, token);
    }

    private async Task RebuildCollectionsAsync()
    {
        if (Document is null)
        {
            return;
        }

        var loadTasks = new List<Task>();

        Tiers.Clear();
        foreach (var tierRow in Document.Tiers)
        {
            var tierVm = new TierRowViewModel(tierRow, TierLabelWidth);
            foreach (var itemId in tierRow.ItemIds)
            {
                if (Document.Items.TryGetValue(itemId, out var item))
                {
                    var rec = _services.AssetStore.TryGetRecord(item.AssetId);
                    var itemVm = new TierItemViewModel(item, rec, ShowItemLabels, TileDimension);
                    tierVm.Items.Add(itemVm);
                    loadTasks.Add(itemVm.LoadVisualAsync(_services));
                }
            }

            Tiers.Add(tierVm);
        }

        UnrankedItems.Clear();
        foreach (var itemId in Document.UnrankedItemIds)
        {
            if (Document.Items.TryGetValue(itemId, out var item))
            {
                var rec = _services.AssetStore.TryGetRecord(item.AssetId);
                var itemVm = new TierItemViewModel(item, rec, ShowItemLabels, TileDimension);
                UnrankedItems.Add(itemVm);
                loadTasks.Add(itemVm.LoadVisualAsync(_services));
            }
        }

        OnPropertyChanged(nameof(HasUnrankedItems));
        OnPropertyChanged(nameof(TotalItemCount));

        await Task.WhenAll(loadTasks);
    }
}
