using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EzTierList.App.Views;

public sealed partial class FaqPage : Page
{
    private sealed record ShortcutEntry(string Keys, string Description);
    private sealed record FaqItem(string Question, string[] Paragraphs, (string Label, string Detail)[]? Bullets = null);
    private sealed record FaqSection(string Title, FaqItem[] Items);

    private static readonly ShortcutEntry[] Shortcuts =
    [
        new("Ctrl + Z / Ctrl + Y", "Undo or redo your recent edits (up to 50 steps)."),
        new("Ctrl + Mouse Wheel", "Zoom the tier list canvas in or out smoothly (50%–200%)."),
        new("Ctrl + + / Ctrl + −", "Zoom in or out from the keyboard."),
        new("Ctrl + 0  (or click %)", "Reset both zoom and pan back to the default centered view."),
        new("Right-click + Drag", "Drag in any empty area of the canvas to pan freely around large lists."),
        new("Wheel / Shift + Wheel", "Scroll the canvas vertically or horizontally."),
        new("Drag item onto item", "Swap the two items' exact positions anywhere—within or across tiers, ranks, bracket slots, charts, or the unranked tray."),
        new("Drag bottom-right corner", "Hover over any item tile and drag its corner handle to resize that thumbnail (48–320 px)."),
        new("Double-click item", "Open an attached file in its default Windows app, or edit a text-only item."),
        new("Right-click item", "Edit item details, reset thumbnail size, open or reveal its file, move to unranked, or remove."),
        new("Esc", "Exit Focus Mode or finish multi-tier selection.")
    ];

    private static readonly FaqSection[] Sections =
    [
        new("Getting Started & Organizing Lists",
        [
            new("How do I create a tier list and edit its details?",
            [
                "Click + New List in the top-right corner of the Lists page. You can start blank (using your default tiers from Settings) or pick any Template to pre-fill the layout, tiers, and optional starter items.",
                "Inside the editor, click directly on the title, description, or category fields at the top to edit them in place. Click the square icon button to the left of the title to give your tier list a custom image icon."
            ]),
            new("How do I browse, search, sort, or manage multiple lists at once?",
            [
                "Use the top dropdown in the editor to jump quickly between lists, or click All Lists to open the card grid.",
                "In All Lists (and Templates), you can search by title, category, layout, or tier names, filter by a specific category (such as Anime, Video Games, or Documents), and sort by Recently updated, Name, Most items, or Layout.",
                "Click Select to pick multiple cards at once, then use the action bar to Duplicate, Export .zip, or Delete them in a single step."
            ]),
            new("What is Focus Mode?",
            [
                "Click the expand icon in the editor toolbar to enter Focus Mode. It hides the sidebar, top headers, toolbar, and bottom item tray so only your tier list stays on screen—great for distraction-free viewing, presenting, or taking screenshots.",
                "Click Exit Focus in the top-right corner or press Esc at any time to return."
            ])
        ]),
        new("Items, Attachments & Thumbnails",
        [
            new("What kinds of items can I add to a tier list?",
            [
                "You can add images, any other file type (PDFs, audio, videos, documents, shortcuts, etc.), or text-only items.",
                "Drag and drop local files from Windows Explorer—or drag images straight from a web browser—into the bottom tray or right onto a tier. You can also click + Add Files or + Text Item."
            ]),
            new("How do items without attached files (text items) work?",
            [
                "New items start with an empty label by default, and empty labels are hidden to keep your list clean.",
                "When an item has no attached file or custom thumbnail, whatever you write in its Notes field is displayed right inside the tile in place of an image. If Notes is left blank, only the item's label is shown as a compact pill."
            ]),
            new("Can I give a non-image file a custom picture?",
            [
                "Yes. Right-click the item, choose Edit item..., and pick a Custom thumbnail image. The item keeps its original attached file (so double-clicking still opens it) while displaying your chosen image on the board."
            ]),
            new("How do I resize thumbnails or change aspect ratios?",
            [
                "You can tune thumbnail sizing at three levels:"
            ],
            [
                ("Single item", "Hover over any item tile and drag the small grip in its bottom-right corner (48–320 px). Right-click the item and choose Reset thumbnail size to undo, or open the Items menu and click Reset Sizes to reset all resized thumbnails at once."),
                ("Per tier list", "Open the Items menu to adjust the Thumbnail size slider (56–260 px) and Item thumbnail aspect ratio (Auto keeps each image's original shape, or pick 1:1, 3:4, 2:3, 4:3, or 16:9). Open the Tiers menu to set the Tier aspect ratio."),
                ("App-wide defaults", "Open Settings to pick your default Tile size (Compact, Medium, or Large) and toggle whether item labels appear underneath thumbnails.")
            ]),
            new("How do I open or find an item's attached file?",
            [
                "Double-click any item with an attached file to open it in your default Windows application. You can also right-click the item and choose Open file or Show in Explorer."
            ])
        ]),
        new("Layouts",
        [
            new("Can I switch layouts without losing my items?",
            [
                "Yes. Open the Layout Options (sliders) menu in the editor toolbar and use the Layout dropdown at the top to switch between any of the 8 layouts at any time. All of your items and attachments stay intact—anything that doesn't map directly to the new layout stays safely in the bottom unranked tray."
            ]),
            new("What does each of the 8 layouts do?",
            [
                "Choose whichever structure best fits what you're ranking or organizing:"
            ],
            [
                ("Classic", "Traditional horizontal tier rows (S through F) with colored labels on the left."),
                ("Pyramid", "Centered rows that narrow from a wide base up to an exclusive top apex."),
                ("Grid", "Clean multi-column cells (2–4 columns) displaying item thumbnails by default, with an optional Show tier labels toggle in Layout Options."),
                ("Ranked List", "Strictly one item per rank (#1, #2, #3...). Dragging an item onto an occupied rank automatically swaps the two items."),
                ("Alignment Chart", "A customizable row-by-column matrix (such as Good/Evil × Lawful/Chaotic) with outer axis headers and optional Show tier labels toggle in Layout Options."),
                ("Bracket", "Single-elimination tournament for 4, 8, or 16 entrants. Drop items into slots and click the arrow button (→) on a slot—or right-click and choose Advance winner—to move winners forward until you crown a Champion."),
                ("Spectrum", "A 1D continuous line between two custom endpoints. Drop items onto the bar and drag them smoothly left or right."),
                ("Quadrant Chart", "A 2D continuous X/Y plane with custom axis and corner labels. Drop items onto the chart and drag them freely anywhere in 2D space.")
            ]),
            new("How do I change columns, bracket size, or axis labels?",
            [
                "Click the sliders icon (Layout Options) in the editor toolbar. Depending on the active layout, you can show or hide tier labels, hide Alignment Chart column/row headers, hide or rename Bracket round headers, hide or edit Spectrum and Quadrant Chart labels, adjust Grid columns, or change Bracket size (4, 8, or 16). All changes update and render in real time."
            ])
        ]),
        new("Managing Tiers",
        [
            new("How do I rename, recolor, reorder, clear, or delete a tier?",
            [
                "Click any tier's colored label badge to open its quick editor. From there you can rename the tier, pick a new color (or enter a hex code), Move Up / Move Down, Clear its items back to the unranked tray, or Delete Tier.",
                "Open the Tiers menu in the editor toolbar to add a new tier (+ Tier / + Rank), change the Tier aspect ratio, or recolor all tiers at once."
            ]),
            new("How do I delete or recolor multiple tiers at once?",
            [
                "Open the Tiers menu and click Select Multiple Tiers, pick the tiers you want to change (or use Select All), then click Change Color... or Delete Selected. You can also recolor every tier at once via Tiers → Change all tier colors....",
                "Any items inside deleted tiers are moved safely back to the bottom unranked tray, and both bulk recoloring and deletion can be undone with Ctrl+Z."
            ]),
            new("How do I reset all ranked items back to the bottom tray?",
            [
                "Open the Items menu in the editor toolbar and click Reset All Items. Every placed item returns to the unranked pool (and can be undone with Ctrl+Z)."
            ])
        ]),
        new("Canvas, Zooming & Panning",
        [
            new("How do I zoom in/out and move around a large tier list?",
            [
                "The tier list sits on a free-moving canvas so you can inspect small thumbnails or navigate tall/wide boards comfortably:",
                "Zoom with the − / % / + buttons in the toolbar, Ctrl + Mouse Wheel, or Ctrl + + / Ctrl + − (from 50% to 200%).",
                "Pan freely by holding right-click and dragging in any empty area of the canvas, or scroll using your mouse wheel (hold Shift + Mouse Wheel to scroll horizontally). Click the zoom percentage button or press Ctrl + 0 to snap back to 100%."
            ])
        ]),
        new("Templates",
        [
            new("What are Templates and how do I use or create them?",
            [
                "Templates are reusable blueprints that save a layout, tier names and colors, aspect ratio settings, custom icon, category, and an optional starter pool of items.",
                "Open Templates in the sidebar to start a new list with Use Template, build a custom template from scratch with + New Template, edit/duplicate/export existing templates, or click Restore Built-in to bring back any default templates you removed."
            ]),
            new("How do I turn an existing tier list into a template?",
            [
                "Click Save in the editor toolbar and choose Save as Template.... Give it a name, optional description/category, and check Include current items as unranked starter pool if you want future lists made from this template to start with the same items."
            ])
        ]),
        new("Saving, Exporting & Sharing",
        [
            new("How do I save my tier list as a PNG image?",
            [
                "Click Save in the editor toolbar, choose Save as PNG..., and pick where to save the file.",
                "PNG export automatically resets temporary zoom/pan and crops tightly to your tier list's content—removing excess empty space on the right so the image is ready to share right away. To display the tier list's title and an optional subtitle in both the editor and exported PNGs, enable Show title & subtitle in the Layout Options (sliders) menu, where you can also customize size, font, color, and Normal/Bold/Italic style."
            ]),
            new("How do .zip exports and imports work?",
            [
                "Click Save → Export as .zip... in the editor (or select multiple lists/templates using Select mode in All Lists or Templates) to create a single portable .zip bundle.",
                "The bundle packs your tier lists, templates, custom icons, and every attached image or file—avoiding duplicate copies automatically. Anyone running ez-tierlist can click Import .zip to load the bundle cleanly without overwriting their existing lists."
            ])
        ]),
        new("Settings & Data Storage",
        [
            new("Where are my preferences, lists, and attached files stored?",
            [
                "Your app settings (theme, default tile size, label visibility, tier label width, delete confirmations, and startup behavior) are saved in a plain-text config.toml file.",
                "Your tier lists, templates, and local copies of attached files live in your Data folder. Open Settings to inspect or open either location, reload config.toml after manual edits, or move your Data folder (for example, into a cloud-synced folder)."
            ]),
            new("What does Clean Unused Assets do?",
            [
                "When you attach a file or image, ez-tierlist stores one deduplicated copy in your Data folder so moving or deleting the original file on your PC won't break your tier list.",
                "If you want to delete a list along with all of its stored files immediately, open the ⋯ menu and choose Delete list & stored items (any file still used by another list or template is safely kept). You can also click Clean Unused Assets in Settings at any time to remove unreferenced files and reclaim disk space."
            ]),
            new("Where can I find crash logs if something goes wrong?",
            [
                "If the app ever runs into an unexpected error, it records the timestamp and technical details in %LocalAppData%\\ez-tierlist\\crash.log so the issue is easier to diagnose."
            ])
        ])
    ];

    private readonly List<Expander> _expanders = [];

    public FaqPage()
    {
        InitializeComponent();
        Render("");
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => Render(SearchBox.Text);

    private void OnClearSearch(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = "";
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void OnExpandAll(object sender, RoutedEventArgs e)
    {
        foreach (var exp in _expanders) exp.IsExpanded = true;
    }

    private void OnCollapseAll(object sender, RoutedEventArgs e)
    {
        foreach (var exp in _expanders) exp.IsExpanded = false;
    }

    private void Render(string? rawQuery)
    {
        var query = rawQuery?.Trim() ?? "";
        var searching = query.Length > 0;
        ClearSearchButton.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;

        ContentHost.Children.Clear();
        _expanders.Clear();

        var matchedShortcuts = searching
            ? Shortcuts.Where(s => Contains(s.Keys, query) || Contains(s.Description, query) || Contains("controls shortcuts keyboard mouse", query)).ToArray()
            : Shortcuts;

        if (matchedShortcuts.Length > 0)
            ContentHost.Children.Add(BuildShortcutsSection(matchedShortcuts));

        foreach (var section in Sections)
        {
            var sectionMatches = searching && Contains(section.Title, query);
            var matchedItems = searching && !sectionMatches
                ? section.Items.Where(i => ItemMatches(i, query)).ToArray()
                : section.Items;

            if (matchedItems.Length == 0) continue;

            var group = new StackPanel { Spacing = 8 };
            group.Children.Add(new TextBlock { Text = section.Title, FontSize = 14, FontWeight = FontWeights.SemiBold });

            foreach (var item in matchedItems)
            {
                var exp = BuildExpander(item, isExpanded: searching);
                _expanders.Add(exp);
                group.Children.Add(exp);
            }

            ContentHost.Children.Add(group);
        }

        var hasResults = ContentHost.Children.Count > 0;
        EmptySearchPanel.Visibility = hasResults ? Visibility.Collapsed : Visibility.Visible;
        ExpandAllButton.IsEnabled = _expanders.Count > 0;
        CollapseAllButton.IsEnabled = _expanders.Count > 0;
    }

    private static StackPanel BuildShortcutsSection(ShortcutEntry[] entries)
    {
        var section = new StackPanel { Spacing = 8 };
        section.Children.Add(new TextBlock { Text = "Controls & Shortcuts", FontSize = 14, FontWeight = FontWeights.SemiBold });

        var rows = new StackPanel { Spacing = 10 };
        foreach (var entry in entries)
        {
            var row = new Grid { ColumnSpacing = 14 };
            row.ColumnDefinitions.Add(new() { Width = new GridLength(196) });
            row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });

            var badge = new Border
            {
                Style = UiHelpers.Styled("EzSmallBadgeBorderStyle"),
                Padding = new Thickness(9, 4, 9, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = entry.Keys, FontSize = 12, FontWeight = FontWeights.SemiBold }
            };

            var desc = new TextBlock
            {
                Text = entry.Description,
                FontSize = 13,
                Opacity = 0.85,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };

            row.Children.Add(badge);
            Grid.SetColumn(desc, 1);
            row.Children.Add(desc);
            rows.Children.Add(row);
        }

        section.Children.Add(new Border
        {
            Style = UiHelpers.Styled("EzCardBorderStyle"),
            Padding = new Thickness(16),
            Child = rows
        });
        return section;
    }

    private static Expander BuildExpander(FaqItem item, bool isExpanded)
    {
        var body = new StackPanel { Spacing = 8 };

        foreach (var p in item.Paragraphs)
            body.Children.Add(new TextBlock { Text = p, FontSize = 13, Opacity = 0.86, TextWrapping = TextWrapping.Wrap });

        if (item.Bullets is { Length: > 0 })
        {
            var list = new StackPanel { Spacing = 6, Margin = new Thickness(4, 2, 0, 0) };
            foreach (var (label, detail) in item.Bullets)
            {
                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new() { Width = new GridLength(136) });
                row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });

                var pill = new Border
                {
                    Style = UiHelpers.Styled("EzSmallBadgeBorderStyle"),
                    Padding = new Thickness(8, 3, 8, 3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold }
                };

                var txt = new TextBlock { Text = detail, FontSize = 13, Opacity = 0.85, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(pill);
                Grid.SetColumn(txt, 1);
                row.Children.Add(txt);
                list.Children.Add(row);
            }
            body.Children.Add(list);
        }

        return new Expander
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsExpanded = isExpanded,
            Header = new TextBlock { Text = item.Question, FontSize = 14, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap },
            Content = body
        };
    }

    private static bool ItemMatches(FaqItem item, string query)
    {
        if (Contains(item.Question, query)) return true;
        if (item.Paragraphs.Any(p => Contains(p, query))) return true;
        return item.Bullets is not null && item.Bullets.Any(b => Contains(b.Label, query) || Contains(b.Detail, query));
    }

    private static bool Contains(string source, string query) =>
        source.Contains(query, StringComparison.OrdinalIgnoreCase);
}
