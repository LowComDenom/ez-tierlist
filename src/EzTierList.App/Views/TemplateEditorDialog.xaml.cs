using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class TemplateEditorDialog : ContentDialog
{
    private readonly AppServices _services;
    private readonly TierTemplate _workingCopy;

    public TierTemplate ResultTemplate => BuildResult();

    public TemplateEditorDialog(AppServices services, TierTemplate? existing = null)
    {
        _services = services;
        InitializeComponent();

        if (existing is not null)
        {
            Title = "Edit Template";
            _workingCopy = existing.DeepClone(newId: false);
        }
        else
        {
            Title = "New Template";
            _workingCopy = new TierTemplate
            {
                Name = "New Template",
                Tiers = _services.Config.DefaultTiers.Select(d => d.Clone()).ToList()
            };
        }

        NameBox.Text = _workingCopy.Name;
        DescriptionBox.Text = _workingCopy.Description;

        RebuildTierRows();
        RebuildStarterItemRows();
    }

    private TierTemplate BuildResult()
    {
        _workingCopy.Name = string.IsNullOrWhiteSpace(NameBox.Text) ? "Untitled Template" : NameBox.Text.Trim();
        _workingCopy.Description = DescriptionBox.Text.Trim();
        _workingCopy.UpdatedAtUtc = DateTimeOffset.UtcNow;

        if (_workingCopy.Tiers.Count == 0)
        {
            _workingCopy.Tiers.Add(new TierDefinition { Name = "S", Color = "#E06C75" });
        }

        return _workingCopy;
    }

    private void RebuildTierRows()
    {
        TiersPanel.Children.Clear();

        for (var i = 0; i < _workingCopy.Tiers.Count; i++)
        {
            var index = i;
            var tier = _workingCopy.Tiers[i];

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var colorBtn = new Button
            {
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                Background = ColorHelperEx.ToBrush(tier.Color),
                CornerRadius = new CornerRadius(6)
            };
            var picker = new ColorPicker
            {
                Color = ColorHelperEx.ParseHex(tier.Color),
                IsAlphaEnabled = false,
                IsMoreButtonVisible = false,
                IsColorSliderVisible = true,
                IsColorChannelTextInputVisible = false,
                IsHexInputVisible = true
            };
            picker.ColorChanged += (_, args) =>
            {
                tier.Color = ColorHelperEx.ToHex(args.NewColor);
                colorBtn.Background = ColorHelperEx.ToBrush(tier.Color);
            };
            colorBtn.Flyout = new Flyout { Content = picker };
            Grid.SetColumn(colorBtn, 0);

            var nameBox = new TextBox
            {
                Text = tier.Name,
                PlaceholderText = "Tier label"
            };
            nameBox.TextChanged += (_, _) => tier.Name = nameBox.Text;
            Grid.SetColumn(nameBox, 1);

            var upBtn = new Button
            {
                Content = new FontIcon { Glyph = "\uE70E", FontSize = 12 },
                IsEnabled = index > 0,
                Padding = new Thickness(8, 6, 8, 6)
            };
            upBtn.Click += (_, _) =>
            {
                (_workingCopy.Tiers[index - 1], _workingCopy.Tiers[index]) = (_workingCopy.Tiers[index], _workingCopy.Tiers[index - 1]);
                RebuildTierRows();
            };
            Grid.SetColumn(upBtn, 2);

            var downBtn = new Button
            {
                Content = new FontIcon { Glyph = "\uE70D", FontSize = 12 },
                IsEnabled = index < _workingCopy.Tiers.Count - 1,
                Padding = new Thickness(8, 6, 8, 6)
            };
            downBtn.Click += (_, _) =>
            {
                (_workingCopy.Tiers[index + 1], _workingCopy.Tiers[index]) = (_workingCopy.Tiers[index], _workingCopy.Tiers[index + 1]);
                RebuildTierRows();
            };
            Grid.SetColumn(downBtn, 3);

            var deleteBtn = new Button
            {
                Content = new FontIcon { Glyph = "\uE74D", FontSize = 12 },
                IsEnabled = _workingCopy.Tiers.Count > 1,
                Padding = new Thickness(8, 6, 8, 6)
            };
            deleteBtn.Click += (_, _) =>
            {
                _workingCopy.Tiers.RemoveAt(index);
                RebuildTierRows();
            };
            Grid.SetColumn(deleteBtn, 4);

            row.Children.Add(colorBtn);
            row.Children.Add(nameBox);
            row.Children.Add(upBtn);
            row.Children.Add(downBtn);
            row.Children.Add(deleteBtn);
            TiersPanel.Children.Add(row);
        }
    }

    private void RebuildStarterItemRows()
    {
        StarterItemsPanel.Children.Clear();
        EmptyItemsHint.Visibility = _workingCopy.StarterItems.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        for (var i = 0; i < _workingCopy.StarterItems.Count; i++)
        {
            var index = i;
            var item = _workingCopy.StarterItems[i];
            var assetRecord = _services.AssetStore.TryGetRecord(item.AssetId);

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var labelBox = new TextBox
            {
                Text = item.Label,
                PlaceholderText = "Item label"
            };
            labelBox.TextChanged += (_, _) => item.Label = labelBox.Text;
            Grid.SetColumn(labelBox, 0);

            var badgeText = assetRecord is null ? "TEXT" : (assetRecord.Kind == AssetKind.Image ? "IMG" : assetRecord.Extension.TrimStart('.').ToUpperInvariant());
            var badge = new Border
            {
                Padding = new Thickness(6, 2, 6, 2),
                CornerRadius = new CornerRadius(4),
                Background = Application.Current.Resources["CardBackgroundFillColorSecondaryBrush"] as Microsoft.UI.Xaml.Media.Brush,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = string.IsNullOrWhiteSpace(badgeText) ? "FILE" : badgeText, FontSize = 11, Opacity = 0.8 }
            };
            Grid.SetColumn(badge, 1);

            var removeBtn = new Button
            {
                Content = new FontIcon { Glyph = "\uE74D", FontSize = 12 },
                Padding = new Thickness(8, 6, 8, 6)
            };
            removeBtn.Click += (_, _) =>
            {
                _workingCopy.StarterItems.RemoveAt(index);
                RebuildStarterItemRows();
            };
            Grid.SetColumn(removeBtn, 2);

            row.Children.Add(labelBox);
            row.Children.Add(badge);
            row.Children.Add(removeBtn);
            StarterItemsPanel.Children.Add(row);
        }
    }

    private void OnAddTierClick(object sender, RoutedEventArgs e)
    {
        var palette = ColorHelperEx.MinimalPalette;
        _workingCopy.Tiers.Add(new TierDefinition
        {
            Name = $"Tier {_workingCopy.Tiers.Count + 1}",
            Color = palette[_workingCopy.Tiers.Count % palette.Length]
        });
        RebuildTierRows();
    }

    private void OnAddTextItemClick(object sender, RoutedEventArgs e)
    {
        _workingCopy.StarterItems.Add(new TierItem
        {
            Id = Guid.NewGuid(),
            Label = $"Item {_workingCopy.StarterItems.Count + 1}",
            AccentColor = ColorHelperEx.MinimalPalette[_workingCopy.StarterItems.Count % ColorHelperEx.MinimalPalette.Length]
        });
        RebuildStarterItemRows();
    }

    private async void OnAddFilesClick(object sender, RoutedEventArgs e)
    {
        var files = await _services.FilePicker.PickFilesAsync();
        foreach (var file in files)
        {
            var record = await _services.AssetStore.ImportFileAsync(file.Path);
            var label = Path.GetFileNameWithoutExtension(record.OriginalFileName);
            _workingCopy.StarterItems.Add(new TierItem
            {
                Id = Guid.NewGuid(),
                Label = string.IsNullOrWhiteSpace(label) ? record.OriginalFileName : label,
                AssetId = record.Id,
                AccentColor = ColorHelperEx.MinimalPalette[_workingCopy.StarterItems.Count % ColorHelperEx.MinimalPalette.Length]
            });
        }

        RebuildStarterItemRows();
    }
}
