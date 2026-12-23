using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class EditItemDialog : ContentDialog
{
    private readonly AppServices _services;
    public string ItemLabel => LabelBox.Text.Trim();
    public string? ItemNotes => string.IsNullOrWhiteSpace(NotesBox.Text) ? null : NotesBox.Text.Trim();
    public string? AssetId { get; private set; }
    public string? CoverAssetId { get; private set; }

    public EditItemDialog(AppServices services, TierItem item)
    {
        _services = services;
        InitializeComponent();
        _services.ApplyTheme(this);

        LabelBox.Text = item.Label;
        NotesBox.Text = item.Notes ?? string.Empty;
        AssetId = item.AssetId;
        CoverAssetId = item.CoverAssetId;
        UpdateLabels();
        LabelBox.SelectAll();
    }

    private void UpdateLabels()
    {
        var assetRecord = _services.AssetStore.TryGetRecord(AssetId);
        AssetFileText.Text = assetRecord?.OriginalFileName ?? "None attached";

        var coverRecord = _services.AssetStore.TryGetRecord(CoverAssetId);
        CoverFileText.Text = coverRecord?.OriginalFileName ?? "Use asset default";
    }

    private async void OnChooseAssetClick(object sender, RoutedEventArgs e)
    {
        var file = await _services.FilePicker.PickSingleFileAsync();
        if (file is null)
        {
            return;
        }

        var record = await _services.AssetStore.ImportFileAsync(file.Path);
        AssetId = record.Id;
        if (string.IsNullOrWhiteSpace(LabelBox.Text))
        {
            LabelBox.Text = Path.GetFileNameWithoutExtension(record.OriginalFileName);
        }

        UpdateLabels();
    }

    private void OnClearAssetClick(object sender, RoutedEventArgs e)
    {
        AssetId = null;
        UpdateLabels();
    }

    private async void OnChooseCoverClick(object sender, RoutedEventArgs e)
    {
        var file = await _services.FilePicker.PickImageAsync();
        if (file is null)
        {
            return;
        }

        var record = await _services.AssetStore.ImportFileAsync(file.Path);
        CoverAssetId = record.Id;
        UpdateLabels();
    }

    private void OnClearCoverClick(object sender, RoutedEventArgs e)
    {
        CoverAssetId = null;
        UpdateLabels();
    }
}
