namespace EzTierList.Core.Models;

public enum AssetKind
{
    Image,
    File
}

public static class AssetClassifier
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".webp",
        ".bmp",
        ".gif",
        ".ico"
    };

    public static AssetKind ClassifyExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return AssetKind.File;
        }

        var normalized = extension.StartsWith('.') ? extension : "." + extension;
        return ImageExtensions.Contains(normalized) ? AssetKind.Image : AssetKind.File;
    }

    public static string NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return string.Empty;
        }

        var trimmed = extension.Trim().ToLowerInvariant();
        if (!trimmed.StartsWith('.'))
        {
            trimmed = "." + trimmed;
        }

        // Strip any invalid filename characters just in case.
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(trimmed.Where(c => !invalid.Contains(c) && c != '/' && c != '\\').ToArray());
        return cleaned == "." ? string.Empty : cleaned;
    }
}

public sealed class AssetRecord
{
    public string Id { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public AssetKind Kind { get; set; } = AssetKind.File;
    public long SizeBytes { get; set; }
    public string StoredFileName { get; set; } = string.Empty;
    public DateTimeOffset AddedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
