namespace EzTierList.App.Views;

public sealed class FaqPage : Page {
    private sealed record FaqItem(string Question, List<string> Paragraphs, List<(string Label, string Detail)> Bullets);
    private sealed record FaqSection(string Title, List<FaqItem> Items);

    private const string ShortcutsData = """
        Ctrl + Z / Ctrl + Y | Undo or redo your recent edits (configurable in Settings, 50 steps by default).
        Ctrl + Mouse Wheel | Zoom the tier list canvas in or out smoothly (50%–200%).
        Ctrl + + / Ctrl + − | Zoom in or out from the keyboard.
        Ctrl + 0  (or click %) | Reset both zoom and pan back to the default centered view.
        Right-click + Drag | Drag in any empty area of the canvas to pan freely around large lists.
        Wheel / Shift + Wheel | Scroll the canvas vertically or horizontally.
        Drag item onto item | Swap the two items' exact positions anywhere—within or across tiers, ranks, bracket slots, charts, or the unranked tray.
        Drag bottom-right corner | Hover over any item tile and drag its corner handle to resize that thumbnail (48–320 px).
        Drag / resize Unranked Pool | Drag the Unranked Pool header to float it anywhere or snap-dock it to any edge (double-click to reset to bottom), and drag its splitter or edges/corner to resize.
        Double-click item | Open an attached file in its default Windows app, or edit a text-only item.
        Right-click item | Edit item details, reset thumbnail size, open or reveal its file, move to unranked, or remove.
        Esc | Exit Focus Mode or finish multi-tier selection.
        """;

    private const string SectionsData = """
        ## Getting Started & Organizing Lists
        ### How do I create a tier list and edit its details?
        Click + New List in the top-right corner of the Lists page. You can start blank (using your default tiers from Settings) or pick any Template to pre-fill the layout, tiers, and optional starter items.
        Inside the editor, click directly on the title, description, or category fields at the top to edit them in place. Click the square icon button to the left of the title to give your tier list a custom image icon.
        ### How do I browse, search, sort, or manage multiple lists at once?
        Use the top dropdown in the editor to jump quickly between lists, or click All Lists to open the card grid.
        In All Lists (and Templates), you can search by title, category, layout, or tier names, filter by a specific category (such as Anime, Video Games, or Documents), and sort by Recently updated, Name, Most items, or Layout.
        Click Select to pick multiple cards at once, then use the action bar to Duplicate, Export .zip, or Delete them in a single step.
        ### What is Focus Mode?
        Click the expand icon in the editor toolbar to enter Focus Mode. It hides the sidebar, top headers, toolbar, and bottom item tray so only your tier list stays on screen—great for distraction-free viewing, presenting, or taking screenshots.
        Click Exit Focus in the top-right corner or press Esc at any time to return.
        ## Items, Attachments & Thumbnails
        ### What kinds of items can I add to a tier list?
        You can add images, any other file type (PDFs, audio, videos, documents, shortcuts, etc.), or text-only items.
        Drag and drop local files from Windows Explorer—or drag images straight from a web browser—into the bottom tray or right onto a tier. You can also click + Add Files or + Text Item.
        ### How do items without attached files (text items) work?
        New items start with an empty label by default, and empty labels are hidden to keep your list clean.
        When an item has no attached file or custom thumbnail, whatever you write in its Notes field is displayed right inside the tile in place of an image. If Notes is left blank, only the item's label is shown as a compact pill.
        ### Can I give a non-image file a custom picture?
        Yes. Right-click the item, choose Edit item..., and pick a Custom thumbnail image. The item keeps its original attached file (so double-clicking still opens it) while displaying your chosen image on the board.
        ### How do I resize thumbnails or change aspect ratios?
        You can tune thumbnail sizing at three levels:
        - Single item | Hover over any item tile and drag the small grip in its bottom-right corner (48–320 px). Right-click the item and choose Reset thumbnail size to undo, or open the Items menu and click Reset Sizes to reset all resized thumbnails at once.
        - Per tier list | Open the Items menu to adjust the Thumbnail size slider (56–260 px) and Item thumbnail aspect ratio (Auto keeps each image's original shape, or pick 1:1, 3:4, 2:3, 4:3, or 16:9). Open the Tiers menu to set the Tier aspect ratio.
        - App-wide defaults | Open Settings to pick your default Tile size (Compact, Medium, or Large) and toggle whether item labels appear underneath thumbnails.
        ### How do I open or find an item's attached file?
        Double-click any item with an attached file to open it in your default Windows application. You can also right-click the item and choose Open file or Show in Explorer.
        ## Layouts
        ### Can I switch layouts without losing my items?
        Yes. Open the Layout Options (sliders) menu in the editor toolbar and use the Layout dropdown at the top to switch between any of the 8 layouts at any time. All of your items and attachments stay intact—anything that doesn't map directly to the new layout stays safely in the bottom unranked tray.
        ### What does each of the 8 layouts do?
        Choose whichever structure best fits what you're ranking or organizing:
        - Classic | Traditional horizontal tier rows (S through F) with colored labels on the left.
        - Pyramid | Centered rows that narrow from a wide base up to an exclusive top apex.
        - Grid | Clean multi-column cells (2–4 columns) displaying item thumbnails by default, with an optional Show tier labels toggle in Layout Options.
        - Ranked List | Strictly one item per rank (#1, #2, #3...). Dragging an item onto an occupied rank automatically swaps the two items.
        - Alignment Chart | A customizable row-by-column matrix (such as Good/Evil × Lawful/Chaotic) with outer axis headers and optional Show tier labels toggle in Layout Options.
        - Bracket | Single-elimination tournament for 4, 8, or 16 entrants. Drop items into slots and click the arrow button (→) on a slot—or right-click and choose Advance winner—to move winners forward until you crown a Champion.
        - Spectrum | A 1D continuous line between two custom endpoints. Drop items onto the bar and drag them smoothly left or right.
        - Quadrant Chart | A 2D continuous X/Y plane with custom axis and corner labels. Drop items onto the chart and drag them freely anywhere in 2D space.
        ### How do I change columns, bracket size, or axis labels?
        Click the sliders icon (Layout Options) in the editor toolbar. Depending on the active layout, you can show or hide tier labels, hide Alignment Chart column/row headers, hide or rename Bracket round headers, hide or edit Spectrum and Quadrant Chart labels, adjust Grid columns, or change Bracket size (4, 8, or 16). All changes update and render in real time.
        ## Managing Tiers
        ### How do I rename, recolor, reorder, clear, or delete a tier?
        Click any tier's colored label badge to open its quick editor. From there you can rename the tier, pick a new color (or enter a hex code), Move Up / Move Down, Clear its items back to the unranked tray, or Delete Tier.
        Open the Tiers menu in the editor toolbar to add a new tier (+ Tier / + Rank), change the Tier aspect ratio, or recolor all tiers at once.
        ### How do I delete or recolor multiple tiers at once?
        Open the Tiers menu and click Select Multiple Tiers, pick the tiers you want to change (or use Select All), then click Change Color... or Delete Selected. You can also recolor every tier at once via Tiers → Change all tier colors....
        Any items inside deleted tiers are moved safely back to the bottom unranked tray, and both bulk recoloring and deletion can be undone with Ctrl+Z.
        ### How do I reset all ranked items back to the bottom tray?
        Open the Items menu in the editor toolbar and click Reset All Items. Every placed item returns to the unranked pool (and can be undone with Ctrl+Z).
        ## Canvas, Zooming & Panning
        ### How do I zoom in/out and move around a large tier list?
        The tier list sits on a free-moving canvas so you can inspect small thumbnails or navigate tall/wide boards comfortably:
        Zoom with the − / % / + buttons in the toolbar, Ctrl + Mouse Wheel, or Ctrl + + / Ctrl + − (from 50% to 200%).
        Pan freely by holding right-click and dragging in any empty area of the canvas, or scroll using your mouse wheel (hold Shift + Mouse Wheel to scroll horizontally). Click the zoom percentage button or press Ctrl + 0 to snap back to 100%.
        ## Templates
        ### What are Templates and how do I use or create them?
        Templates are reusable blueprints that save a layout, tier names and colors, aspect ratio settings, custom icon, category, and an optional starter pool of items.
        Open Templates in the sidebar to start a new list with Use Template, build a custom template from scratch with + New Template, edit/duplicate/export existing templates, or click Restore Built-in to bring back any default templates you removed.
        ### How do I turn an existing tier list into a template?
        Click Save in the editor toolbar and choose Save as Template.... Give it a name, optional description/category, and check Include current items as unranked starter pool if you want future lists made from this template to start with the same items.
        ### How do I browse and import templates and lists from external sources?
        Open Web in the left sidebar (or click Browse Web on the Templates page) to pick a supported source from the start page or toolbar switcher, search by keyword, or paste a supported URL inside the built-in ad-blocked browser (toggle with the shield icon in the toolbar).
        When you open a template or filled list page, click Import This Template / Import This List to preview its layout, tiers, and images, customize the title, layout, aspect ratio, labels, placement preservation, or tier color palette, and either Save as Template or Import & Start List right away.
        ## Saving, Exporting & Sharing
        ### How do I save my tier list as a PNG image?
        Click Save in the editor toolbar, choose Save as PNG..., and pick where to save the file.
        PNG export automatically resets temporary zoom/pan and crops tightly to your tier list's content—removing excess empty space on the right so the image is ready to share right away. To display the tier list's title and an optional subtitle in both the editor and exported PNGs, enable Show title & subtitle in the Layout Options (sliders) menu, where you can also customize size, font, color, and Normal/Bold/Italic style.
        ### How do .zip exports and imports work?
        Click Save → Export as .zip... in the editor (or select multiple lists/templates using Select mode in All Lists or Templates) to create a single portable .zip bundle.
        The bundle packs your tier lists, templates, custom icons, and every attached image or file—avoiding duplicate copies automatically. Anyone running ez-tierlist can click Import .zip to load the bundle cleanly without overwriting their existing lists.
        ## Settings & Data Storage
        ### Where are my preferences, lists, and attached files stored?
        Your app settings (appearance, editor defaults, default tiers, window and unranked pool layout, web import options, delete confirmations, library sorting, and startup behavior) are all available in Settings and saved in a plain-text config.toml file.
        Your tier lists, templates, and local copies of attached files live in your Data folder. Open Settings to inspect or open either location, reload config.toml after manual edits, or move your Data folder (for example, into a cloud-synced folder).
        ### What does Clean Unused Assets do?
        When you attach a file or image, ez-tierlist stores one deduplicated copy in your Data folder so moving or deleting the original file on your PC won't break your tier list.
        If you want to delete a list along with all of its stored files immediately, open the ⋯ menu and choose Delete list & stored items (any file still used by another list or template is safely kept). You can also click Clean Unused Assets in Settings at any time to remove unreferenced files and reclaim disk space.
        ### Where can I find crash logs if something goes wrong?
        If the app ever runs into an unexpected error, it records the timestamp and technical details in %LocalAppData%\ez-tierlist\crash.log so the issue is easier to diagnose.
        """;

    private static readonly (string Keys, string Desc)[] Shortcuts = ShortcutsData.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(" | ", 2)).Select(p => (p[0], p[1])).ToArray();
    private static readonly List<FaqSection> Sections = ParseSections();

    private readonly List<Expander> _expanders = [];
    private readonly TextBox _searchBox = new() { PlaceholderText = "Search questions, layouts, or controls..." };
    private readonly Button _clearBtn, _expandBtn, _collapseBtn;
    private readonly StackPanel _emptyPanel, _contentHost = new() { Spacing = 18 };

    public FaqPage() {
        Background = ColorHelperEx.ToBrush("#00000000");
        void Clear() { _searchBox.Text = ""; _searchBox.Focus(FocusState.Programmatic); }
        _clearBtn = Ui.Btn("Clear", Clear); _clearBtn.Visibility = Visibility.Collapsed;
        _expandBtn = Ui.Btn("Expand All", () => { foreach (var e in _expanders) e.IsExpanded = true; });
        _collapseBtn = Ui.Btn("Collapse All", () => { foreach (var e in _expanders) e.IsExpanded = false; });
        _searchBox.TextChanged += (_, _) => Render(_searchBox.Text);

        var clearEmpty = Ui.Btn("Clear search", Clear); clearEmpty.HorizontalAlignment = HorizontalAlignment.Center;
        _emptyPanel = Ui.Stack(10, Ui.Text("No F.A.Q. entries match your search.", 14, opacity: 0.68, center: true), clearEmpty);
        _emptyPanel.Padding = new(0, 28, 0, 0); _emptyPanel.HorizontalAlignment = HorizontalAlignment.Center; _emptyPanel.Visibility = Visibility.Collapsed;

        var inner = Ui.Stack(16, Ui.Stack(2, Ui.Text("F.A.Q.", 24, bold: true), Ui.Text("Answers to common questions, feature guides, and controls.", 13, opacity: 0.68, wrap: true)),
            Ui.Grid("*,Auto,Auto", colGap: 8, items: [(_searchBox, 0, 0), (_clearBtn, 0, 1), (Ui.HStack(6, _expandBtn, _collapseBtn), 0, 2)]), _emptyPanel, _contentHost);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Grid { Padding = new(24, 18, 24, 32), ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star), MaxWidth = 820 } }, Children = { inner } } };
        Render("");
    }

    private void Render(string? raw) {
        var (q, searching) = (raw?.Trim() ?? "", !string.IsNullOrWhiteSpace(raw));
        _clearBtn.Visibility = Ui.Vis(searching); _contentHost.Children.Clear(); _expanders.Clear();
        var sc = searching ? Shortcuts.Where(s => Has(s.Keys, q) || Has(s.Desc, q) || Has("controls shortcuts keyboard mouse", q)).ToArray() : Shortcuts;
        if (sc.Length > 0) {
            var rows = new StackPanel { Spacing = 10 };
            foreach (var (k, d) in sc) rows.Children.Add(KvRow(k, d, 196, 14, new(9, 4, 9, 4)));
            _contentHost.Children.Add(Ui.Stack(8, Ui.Text("Controls & Shortcuts", 14, bold: true), new Border { Style = Ui.Styled("EzCardBorderStyle"), Padding = new(16), Child = rows }));
        }
        foreach (var sec in Sections) {
            var items = searching && !Has(sec.Title, q) ? sec.Items.Where(i => Has(i.Question, q) || i.Paragraphs.Any(p => Has(p, q)) || i.Bullets.Any(b => Has(b.Label, q) || Has(b.Detail, q))).ToList() : sec.Items;
            if (items.Count == 0) continue;
            var grp = Ui.Stack(8, Ui.Text(sec.Title, 14, bold: true));
            foreach (var it in items) { var exp = BuildExpander(it, searching); _expanders.Add(exp); grp.Children.Add(exp); }
            _contentHost.Children.Add(grp);
        }
        _emptyPanel.Visibility = Ui.Vis(_contentHost.Children.Count == 0);
        _expandBtn.IsEnabled = _collapseBtn.IsEnabled = _expanders.Count > 0;
    }

    private static Grid KvRow(string key, string desc, double w, double gap, Thickness pad) {
        var badge = new Border { Style = Ui.Styled("EzSmallBadgeBorderStyle"), Padding = pad, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = Ui.Text(key, 12, bold: true) };
        var txt = Ui.Text(desc, 13, opacity: 0.85, wrap: true); txt.VerticalAlignment = VerticalAlignment.Center;
        return Ui.Grid($"{w},*", colGap: gap, items: [(badge, 0, 0), (txt, 0, 1)]);
    }

    private static Expander BuildExpander(FaqItem item, bool expanded) {
        var body = new StackPanel { Spacing = 8 };
        foreach (var p in item.Paragraphs) body.Children.Add(Ui.Text(p, 13, opacity: 0.86, wrap: true));
        if (item.Bullets.Count > 0) {
            var list = new StackPanel { Spacing = 6, Margin = new(4, 2, 0, 0) };
            foreach (var (l, d) in item.Bullets) list.Children.Add(KvRow(l, d, 136, 10, new(8, 3, 8, 3)));
            body.Children.Add(list);
        }
        return new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, IsExpanded = expanded, Header = new TextBlock { Text = item.Question, FontSize = 14, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap }, Content = body };
    }

    private static List<FaqSection> ParseSections() {
        List<FaqSection> list = []; FaqSection? sec = null; FaqItem? item = null;
        foreach (var line in SectionsData.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            if (line.StartsWith("## ")) { sec = new(line[3..], []); list.Add(sec); item = null; }
            else if (line.StartsWith("### ") && sec is not null) { item = new(line[4..], [], []); sec.Items.Add(item); }
            else if (line.StartsWith("- ") && item is not null && line[2..].Split(" | ", 2) is [var l, var d]) item.Bullets.Add((l, d));
            else if (item is not null) item.Paragraphs.Add(line);
        }
        return list;
    }
    private static bool Has(string s, string q) => s.Contains(q, StringComparison.OrdinalIgnoreCase);
}
