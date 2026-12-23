using EzTierList.App.Services;
using EzTierList.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class TemplateEditorDialog : ContentDialog
{
    private readonly AppServices _services;
    private readonly TierTemplate _workingCopy;
    private bool _initializing = true;

    public TierTemplate ResultTemplate => BuildResult();

    public TemplateEditorDialog(AppServices services, TierTemplate? existing = null)
    {
        _services = services;
        InitializeComponent();
        _services.ApplyTheme(this);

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
        _workingCopy.LayoutOptions ??= new LayoutOptions();
        LayoutCombo.SelectedIndex = (int)_workingCopy.Layout;
        _initializing = false;

        _ = RefreshIconPreviewAsync();
        RebuildLayoutOptionsPanel();
        RebuildTierRows();
        RebuildStarterItemRows();
    }

    private void OnLayoutSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || LayoutCombo.SelectedIndex < 0)
        {
            return;
        }

        _workingCopy.Layout = LayoutMetadata.All[LayoutCombo.SelectedIndex];
        if (LayoutMetadata.UsesTierRows(_workingCopy.Layout) && _workingCopy.Tiers.Count == 0)
        {
            _workingCopy.Tiers = TierListDocument
                .CreateDefaultTiersForLayout(_workingCopy.Layout)
                .Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex })
                .ToList();
            RebuildTierRows();
        }

        RebuildLayoutOptionsPanel();
    }

    private void RebuildLayoutOptionsPanel()
    {
        LayoutOptionsPanel.Children.Clear();
        var opts = _workingCopy.LayoutOptions ??= new LayoutOptions();

        var showTiers = LayoutMetadata.UsesTierRows(_workingCopy.Layout);
        TiersSection.Visibility = showTiers ? Visibility.Visible : Visibility.Collapsed;

        switch (_workingCopy.Layout)
        {
            case TierListLayout.Grid:
            {
                var combo = new ComboBox { Header = "Grid columns", HorizontalAlignment = HorizontalAlignment.Stretch };
                combo.Items.Add(new ComboBoxItem { Content = "2 columns", Tag = 2 });
                combo.Items.Add(new ComboBoxItem { Content = "3 columns", Tag = 3 });
                combo.Items.Add(new ComboBoxItem { Content = "4 columns", Tag = 4 });
                combo.SelectedIndex = Math.Clamp(opts.GridColumns - 2, 0, 2);
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedItem is ComboBoxItem { Tag: int c }) opts.GridColumns = c;
                };
                LayoutOptionsPanel.Children.Add(combo);
                break;
            }
            case TierListLayout.AlignmentChart:
            {
                var colsBox = new TextBox
                {
                    Header = "Column headers (comma-separated)",
                    Text = string.Join(", ", opts.AlignmentColumns)
                };
                colsBox.TextChanged += (_, _) =>
                {
                    opts.AlignmentColumns = colsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                };
                var rowsBox = new TextBox
                {
                    Header = "Row headers (comma-separated)",
                    Text = string.Join(", ", opts.AlignmentRows)
                };
                rowsBox.TextChanged += (_, _) =>
                {
                    opts.AlignmentRows = rowsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                };
                LayoutOptionsPanel.Children.Add(colsBox);
                LayoutOptionsPanel.Children.Add(rowsBox);
                break;
            }
            case TierListLayout.Bracket:
            {
                var combo = new ComboBox { Header = "Bracket size", HorizontalAlignment = HorizontalAlignment.Stretch };
                combo.Items.Add(new ComboBoxItem { Content = "4 entrants", Tag = 4 });
                combo.Items.Add(new ComboBoxItem { Content = "8 entrants", Tag = 8 });
                combo.Items.Add(new ComboBoxItem { Content = "16 entrants", Tag = 16 });
                combo.SelectedIndex = opts.BracketSize switch { <= 4 => 0, <= 8 => 1, _ => 2 };
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedItem is ComboBoxItem { Tag: int sz }) opts.BracketSize = sz;
                };
                LayoutOptionsPanel.Children.Add(combo);
                break;
            }
            case TierListLayout.Spectrum:
            {
                var leftBox = new TextBox { Header = "Left label", Text = opts.SpectrumLeftLabel };
                leftBox.TextChanged += (_, _) => opts.SpectrumLeftLabel = leftBox.Text;
                var rightBox = new TextBox { Header = "Right label", Text = opts.SpectrumRightLabel };
                rightBox.TextChanged += (_, _) => opts.SpectrumRightLabel = rightBox.Text;
                LayoutOptionsPanel.Children.Add(leftBox);
                LayoutOptionsPanel.Children.Add(rightBox);
                break;
            }
            case TierListLayout.QuadrantChart:
            {
                var topBox = new TextBox { Header = "Top axis label", Text = opts.QuadrantTopLabel };
                topBox.TextChanged += (_, _) => opts.QuadrantTopLabel = topBox.Text;
                var bottomBox = new TextBox { Header = "Bottom axis label", Text = opts.QuadrantBottomLabel };
                bottomBox.TextChanged += (_, _) => opts.QuadrantBottomLabel = bottomBox.Text;
                var leftBox = new TextBox { Header = "Left axis label", Text = opts.QuadrantLeftLabel };
                leftBox.TextChanged += (_, _) => opts.QuadrantLeftLabel = leftBox.Text;
                var rightBox = new TextBox { Header = "Right axis label", Text = opts.QuadrantRightLabel };
                rightBox.TextChanged += (_, _) => opts.QuadrantRightLabel = rightBox.Text;
                var cornersBox = new TextBox
                {
                    Header = "Corner labels (TL, TR, BL, BR)",
                    Text = string.Join(", ", opts.QuadrantCornerLabels)
                };
                cornersBox.TextChanged += (_, _) =>
                {
                    opts.QuadrantCornerLabels = cornersBox.Text.Split(',', StringSplitOptions.TrimEntries).ToList();
                };
                LayoutOptionsPanel.Children.Add(topBox);
                LayoutOptionsPanel.Children.Add(bottomBox);
                LayoutOptionsPanel.Children.Add(leftBox);
                LayoutOptionsPanel.Children.Add(rightBox);
                LayoutOptionsPanel.Children.Add(cornersBox);
                break;
            }
        }

        LayoutOptionsPanel.Visibility = LayoutOptionsPanel.Children.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private async Task RefreshIconPreviewAsync()
    {
        if (string.IsNullOrWhiteSpace(_workingCopy.IconAssetId))
        {
            IconPreview.Source = null;
            IconPlaceholder.Visibility = Visibility.Visible;
            IconFileText.Text = "No custom icon";
            return;
        }

        var record = _services.AssetStore.TryGetRecord(_workingCopy.IconAssetId);
        var image = await _services.AssetVisuals.GetThumbnailAsync(_workingCopy.IconAssetId);
        IconPreview.Source = image;
        IconPlaceholder.Visibility = image is null ? Visibility.Visible : Visibility.Collapsed;
        IconFileText.Text = record?.OriginalFileName ?? "Custom icon";
    }

    private async void OnChooseIconClick(object sender, RoutedEventArgs e)
    {
        var file = await _services.FilePicker.PickImageAsync();
        if (file is null)
        {
            return;
        }

        var record = await _services.AssetStore.ImportFileAsync(file.Path);
        _workingCopy.IconAssetId = record.Id;
        await RefreshIconPreviewAsync();
    }

    private async void OnClearIconClick(object sender, RoutedEventArgs e)
    {
        _workingCopy.IconAssetId = null;
        await RefreshIconPreviewAsync();
    }

    private TierTemplate BuildResult()
    {
        _workingCopy.Name = string.IsNullOrWhiteSpace(NameBox.Text) ? "Untitled Template" : NameBox.Text.Trim();
        _workingCopy.Description = DescriptionBox.Text.Trim();
        _workingCopy.LayoutOptions ??= new LayoutOptions();
        _workingCopy.LayoutOptions.Normalize();
        _workingCopy.UpdatedAtUtc = DateTimeOffset.UtcNow;

        if (_workingCopy.Layout == TierListLayout.AlignmentChart)
        {
            var opts = _workingCopy.LayoutOptions;
            var needed = opts.AlignmentRows.Count * opts.AlignmentColumns.Count;
            if (_workingCopy.Tiers.Count != needed)
            {
                var tempDoc = new TierListDocument { Layout = TierListLayout.AlignmentChart, LayoutOptions = opts.Clone() };
                tempDoc.EnsureAlignmentDimensions();
                _workingCopy.Tiers = tempDoc.Tiers.Select(t => new TierDefinition { Name = t.Name, Color = t.ColorHex }).ToList();
            }
        }
        else if (LayoutMetadata.UsesTierRows(_workingCopy.Layout) && _workingCopy.Tiers.Count == 0)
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
            var colorFlyout = new Flyout { Content = picker };
            _services.ApplyTheme(colorFlyout);
            colorBtn.Flyout = colorFlyout;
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
                Style = Application.Current.Resources["EzSmallBadgeBorderStyle"] as Style,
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
