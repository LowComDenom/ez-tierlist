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
    public TierTemplate? SelectedTemplate => (TemplateCombo.SelectedItem as TemplatePickerOption)?.Template;

    public NewTierListDialog(IReadOnlyList<TierTemplate> templates, TierTemplate? preselected = null)
    {
        InitializeComponent();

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
            var hint = t.StarterItems.Count > 0
                ? $"{t.Tiers.Count} tiers · Includes {t.StarterItems.Count} unranked starter item(s)."
                : $"{t.Tiers.Count} tiers · Structure only.";

            options.Add(new TemplatePickerOption
            {
                Template = t,
                DisplayName = t.Name,
                Hint = string.IsNullOrWhiteSpace(t.Description) ? hint : $"{t.Description} ({hint})"
            });
        }

        TemplateCombo.ItemsSource = options;
        TemplateCombo.SelectionChanged += (_, _) =>
        {
            TemplateHintText.Text = (TemplateCombo.SelectedItem as TemplatePickerOption)?.Hint ?? string.Empty;
        };

        var initialIndex = preselected is null
            ? 0
            : Math.Max(0, options.FindIndex(o => o.Template?.Id == preselected.Id));
        TemplateCombo.SelectedIndex = initialIndex;
        TitleBox.SelectAll();
    }
}
