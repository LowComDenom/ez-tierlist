using EzTierList.Core.Models;
using EzTierList.Core.Storage;

namespace EzTierList.Core.Tests;

internal static class ExampleBundleGenerator
{
    private const string MinimalGridAssetId = "242aa2529acbe136ce302092e0fdba0abeceddf0cd39cbea4812cf1e713788bc";

    public static async Task RegenerateAsync(string exampleZipPath)
    {
        if (string.IsNullOrWhiteSpace(exampleZipPath) || !File.Exists(exampleZipPath))
            throw new FileNotFoundException("Example bundle archive was not found.", exampleZipPath);

        var tempDir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ez-tl-regen-{Guid.NewGuid():N}")).FullName;
        try
        {
            var store = new AssetStore(tempDir);
            var bundles = new BundleArchiveService(store);
            var imported = await bundles.ImportBundleAsync(exampleZipPath);
            if (imported.Warnings.Count > 0)
                throw new InvalidDataException($"Importing existing example bundle produced warnings: {string.Join("; ", imported.Warnings)}");

            var lists = imported.TierLists;
            var templates = imported.Templates;

            foreach (var doc in lists)
            {
                doc.Category = doc.Layout switch
                {
                    TierListLayout.Classic => "Creative",
                    TierListLayout.Pyramid => "Creative",
                    TierListLayout.Grid => "Design",
                    TierListLayout.RankedList => "Productivity",
                    TierListLayout.AlignmentChart => "Productivity",
                    TierListLayout.Bracket => "Tournament",
                    TierListLayout.Spectrum => "Tech",
                    TierListLayout.QuadrantChart => "Productivity",
                    _ => "General"
                };

                switch (doc.Layout)
                {
                    case TierListLayout.Classic:
                        doc.Description = "Comprehensive example tier list exercising images, attached files, custom covers, deduplicated assets, categories, aspect ratios, custom thumbnail sizes, empty-label items, notes-as-thumbnail text items, rendered title & subtitle, an empty tier, unranked pool items, and a custom icon.";
                        doc.LayoutOptions.ItemAspectRatio = AspectRatioPreset.Auto;
                        doc.LayoutOptions.TierAspectRatio = TierAspectRatioPreset.Auto;
                        doc.LayoutOptions.ItemSize = 112;
                        doc.LayoutOptions.ShowTitle = true;
                        doc.LayoutOptions.TitleFontSize = 28;
                        doc.LayoutOptions.TitleFontFamily = "Segoe UI";
                        doc.LayoutOptions.TitleStyle = TitleFontStyle.Bold;
                        doc.LayoutOptions.TitleColorHex = "";
                        doc.LayoutOptions.SubtitleText = "Tools, references, and workflows ranked S through F";
                        UpdateClassicItems(doc);
                        break;

                    case TierListLayout.Pyramid:
                        doc.LayoutOptions.ItemAspectRatio = AspectRatioPreset.Poster;
                        doc.LayoutOptions.ItemSize = 120;
                        doc.LayoutOptions.ShowTitle = true;
                        doc.LayoutOptions.TitleFontSize = 24;
                        doc.LayoutOptions.TitleFontFamily = "Georgia";
                        doc.LayoutOptions.TitleStyle = TitleFontStyle.Italic;
                        doc.LayoutOptions.TitleColorHex = "#E5C07B";
                        doc.LayoutOptions.SubtitleText = "From fundamentals to mastery";
                        break;

                    case TierListLayout.Grid:
                        doc.LayoutOptions.GridColumns = 3;
                        doc.LayoutOptions.ItemAspectRatio = AspectRatioPreset.Landscape;
                        doc.LayoutOptions.TierAspectRatio = TierAspectRatioPreset.Square;
                        doc.LayoutOptions.ShowGridTierLabels = true;
                        var firstGridItemId = doc.Tiers.FirstOrDefault()?.ItemIds.FirstOrDefault();
                        if (firstGridItemId.HasValue && firstGridItemId.Value != Guid.Empty && doc.Items.TryGetValue(firstGridItemId.Value, out var gridItem))
                            gridItem.CustomSize = 136;
                        break;

                    case TierListLayout.RankedList:
                        doc.LayoutOptions.ItemAspectRatio = AspectRatioPreset.Wide;
                        break;

                    case TierListLayout.AlignmentChart:
                        doc.LayoutOptions.TierAspectRatio = TierAspectRatioPreset.Square;
                        doc.LayoutOptions.ShowGridTierLabels = false;
                        break;

                    case TierListLayout.Bracket:
                        doc.LayoutOptions.ShowBracketRoundHeaders = true;
                        doc.LayoutOptions.BracketRoundHeaders = ["Opening Round", "Semifinals", "Grand Final", "Winner"];
                        break;
                }
            }

            foreach (var tpl in templates)
            {
                switch (tpl.Layout)
                {
                    case TierListLayout.Classic:
                        tpl.Category = "Creative";
                        tpl.LayoutOptions.ItemAspectRatio = AspectRatioPreset.Auto;
                        tpl.LayoutOptions.ItemSize = 112;
                        break;

                    case TierListLayout.QuadrantChart:
                        tpl.Category = "Productivity";
                        tpl.LayoutOptions.ItemAspectRatio = AspectRatioPreset.Square;
                        break;

                    default:
                        tpl.Category = string.IsNullOrWhiteSpace(tpl.Category) ? "General" : tpl.Category;
                        break;
                }
            }

            await bundles.ExportBatchAsync(lists, templates, exampleZipPath);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    private static void UpdateClassicItems(TierListDocument doc)
    {
        var tierS = doc.Tiers.FirstOrDefault(t => string.Equals(t.Name, "S", StringComparison.OrdinalIgnoreCase));
        var tierA = doc.Tiers.FirstOrDefault(t => string.Equals(t.Name, "A", StringComparison.OrdinalIgnoreCase));
        var unrankedSet = doc.UnrankedItemIds.ToHashSet();

        foreach (var item in doc.Items.Values)
        {
            if (tierS is not null && tierS.ItemIds.Contains(item.Id) && item.Label == "Synthwave Palette")
            {
                item.CustomSize = 148;
            }
            else if (tierA is not null && tierA.ItemIds.Contains(item.Id) &&
                string.Equals(item.AssetId, MinimalGridAssetId, StringComparison.OrdinalIgnoreCase))
            {
                item.Label = "";
                item.Notes = "Image item with an empty label (default behavior — empty labels stay hidden).";
            }
            else if (item.Label == "Focus Mode")
            {
                item.Notes = "Text-only item: notes render in place of a thumbnail when no file is attached.";
            }
            else if (item.Label == "Legacy Placeholder")
            {
                item.Notes = "";
            }
            else if (item.Label == "Palette Reference")
            {
                item.Notes = "Shares the exact same stored PNG asset as 'Synthwave Palette' in tier S (SHA-256 deduplication across lists and templates).";
            }
            else if (unrankedSet.Contains(item.Id) && item.Label == "Sunset Swatch")
            {
                item.CustomSize = 132;
                item.Notes = "Unranked PNG image with a custom thumbnail size (try Reset Sizes in the tray).";
            }
        }
    }
}
