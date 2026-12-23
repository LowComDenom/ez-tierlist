using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class SaveAsTemplateDialog : ContentDialog
{
    public string TemplateName => NameBox.Text.Trim();
    public string TemplateDescription => DescriptionBox.Text.Trim();
    public bool IncludeItems => IncludeItemsCheck.IsChecked == true;

    public SaveAsTemplateDialog(string defaultName, string defaultDescription, int itemCount)
    {
        InitializeComponent();
        App.Services.ApplyTheme(this);
        NameBox.Text = defaultName;
        DescriptionBox.Text = defaultDescription;
        ItemCountHint.Text = itemCount > 0
            ? $"When checked, all {itemCount} item(s) and their attached assets are copied into the template's starter pool."
            : "This tier list currently has no items; only tier names and colors will be saved.";
        IncludeItemsCheck.IsEnabled = itemCount > 0;
        NameBox.SelectAll();
    }
}
