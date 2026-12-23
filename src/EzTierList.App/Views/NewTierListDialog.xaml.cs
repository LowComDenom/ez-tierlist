using EzTierList.Core.Models;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed class TemplatePickerOption
{
    public TierTemplate? Template { get; init; }
    public required string DisplayName { get; init; }
    public required string Hint { get; init; }
}

public sealed partial class NewTierListDialog : ContentDialog
{
    public string ListTitle => string.IsNullOrWhiteSpace(TitleBox.Text) ? "Untitled Tier List" : TitleBox.Text.Trim();
    public string? ListDescription => string.IsNullOrWhiteSpace(DescriptionBox.Text) ? null : DescriptionBox.Text.Trim();
    public TierTemplate? SelectedTemplate => (TemplateCombo.SelectedItem as TemplatePickerOption)?.Template;
    public TierListLayout SelectedBlankLayout =>
        BlankLayoutCombo.SelectedIndex >= 0 && BlankLayoutCombo.SelectedIndex < LayoutMetadata.All.Count
            ? LayoutMetadata.All[BlankLayoutCombo.SelectedIndex]
            : TierListLayout.Classic;

    public NewTierListDialog(IReadOnlyList<TierTemplate> templates, TierTemplate? preselected = null)
    {
        InitializeComponent();
        App.Services.ApplyTheme(this);

        var options = new List<TemplatePickerOption>
        {
            new()
            {
                Template = null,
                DisplayName = "Blank (default tiers from config.toml)",
                Hint = "Creates an empty tier list using [[default_tiers]] from config.toml."
            }
        };

        foreach (var t in templates)
        {
            var layoutBadge = LayoutMetadata.GetDisplayName(t.Layout);
            var hint = t.StarterItems.Count > 0
                ? $"{layoutBadge} · {t.StarterItems.Count} unranked starter item(s)."
                : $"{layoutBadge} layout.";

            options.Add(new TemplatePickerOption
            {
                Template = t,
                DisplayName = $"{t.Name} ({LayoutMetadata.GetShortBadge(t.Layout)})",
                Hint = string.IsNullOrWhiteSpace(t.Description) ? hint : $"{t.Description} ({hint})"
            });
        }

        TemplateCombo.ItemsSource = options;
        TemplateCombo.SelectionChanged += (_, _) =>
        {
            var option = TemplateCombo.SelectedItem as TemplatePickerOption;
            TemplateHintText.Text = option?.Hint ?? string.Empty;
            BlankLayoutCombo.Visibility = option?.Template is null
                ? Microsoft.UI.Xaml.Visibility.Visible
                : Microsoft.UI.Xaml.Visibility.Collapsed;
        };

        var initialIndex = preselected is null
            ? 0
            : Math.Max(0, options.FindIndex(o => o.Template?.Id == preselected.Id));
        TemplateCombo.SelectedIndex = initialIndex;
        TitleBox.SelectAll();
    }
}
