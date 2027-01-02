namespace EzTierList.Core.TierMaker;

public enum TierMakerSort { Popular, Recent, Alphabetical }

public sealed record TierMakerCategory(string Slug, string Name, string? ThumbnailUrl);

public sealed record TierMakerTemplateCard(
    string Slug,
    string Title,
    string TemplateUrl,
    string? ThumbnailUrl,
    int? ImageCount,
    string? CategoryName = null);

public sealed record TierMakerFeaturedSection(
    string CategorySlug,
    string CategoryName,
    IReadOnlyList<TierMakerTemplateCard> Templates);

public sealed record TierMakerHomePage(
    IReadOnlyList<TierMakerCategory> FeaturedCategories,
    IReadOnlyList<TierMakerFeaturedSection> Sections);

public sealed record TierMakerBrowsePage(
    IReadOnlyList<TierMakerTemplateCard> Templates,
    int Page,
    int? TotalPages,
    bool HasPreviousPage,
    bool HasNextPage);

public sealed record TierMakerTemplateDetails(
    string Slug,
    string Title,
    string Description,
    string CategoryName,
    string TemplateUrl,
    string? CoverImageUrl,
    string BaseImagePath,
    string DateLastEdited,
    string Variation,
    AspectRatioPreset SuggestedAspectRatio,
    IReadOnlyList<TierDefinition> Tiers,
    IReadOnlyList<string> ImageUrls);

public sealed record TierMakerImportOptions(
    string? TitleOverride = null,
    string? DescriptionOverride = null,
    string? CategoryOverride = null,
    TierListLayout Layout = TierListLayout.Classic,
    AspectRatioPreset? AspectRatioOverride = null,
    bool UseMutedPalette = false,
    bool IncludeCoverIcon = true);

public sealed record TierMakerImportProgress(int Completed, int Total, int Failed, string StatusMessage);

public sealed record TierMakerImportResult(
    TierTemplate Template,
    int ImportedImageCount,
    int FailedImageCount,
    IReadOnlyList<string> Warnings);

public static class TierMakerPalettes {
    public static readonly string[] TierMaker = [
        "#FF7F7F", "#FFBF7F", "#FFDF7F", "#FFFF7F", "#BFFF7F",
        "#7FFF7F", "#7FFFFF", "#7FBFFF", "#7F7FFF", "#FF7FFF",
        "#BF7FBF", "#3B3B3B", "#858585", "#CFCFCF", "#F7F7F7"
    ];

    public static readonly string[] EzMuted = [
        "#E06C75", "#E59A6B", "#E5C07B", "#98C379", "#61AFEF",
        "#8A8F98", "#56B6C2", "#81A1C1", "#B48EAD", "#4C566A"
    ];
}
