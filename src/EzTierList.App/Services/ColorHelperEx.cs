using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace EzTierList.App.Services;

public static class ColorHelperEx
{
    public static readonly string[] MinimalPalette =
    [
        "#E06C75",
        "#E59A6B",
        "#E5C07B",
        "#98C379",
        "#56B6C2",
        "#61AFEF",
        "#81A1C1",
        "#B48EAD",
        "#8A8F98",
        "#4C566A"
    ];

    public static Color ParseHex(string? hex, Color? fallback = null)
    {
        var defaultColor = fallback ?? Color.FromArgb(255, 138, 143, 152);
        if (string.IsNullOrWhiteSpace(hex))
        {
            return defaultColor;
        }

        var span = hex.Trim().AsSpan();
        if (span.StartsWith("#"))
        {
            span = span[1..];
        }

        try
        {
            if (span.Length == 6)
            {
                var r = Convert.ToByte(span[..2].ToString(), 16);
                var g = Convert.ToByte(span[2..4].ToString(), 16);
                var b = Convert.ToByte(span[4..6].ToString(), 16);
                return Color.FromArgb(255, r, g, b);
            }

            if (span.Length == 8)
            {
                var a = Convert.ToByte(span[..2].ToString(), 16);
                var r = Convert.ToByte(span[2..4].ToString(), 16);
                var g = Convert.ToByte(span[4..6].ToString(), 16);
                var b = Convert.ToByte(span[6..8].ToString(), 16);
                return Color.FromArgb(a, r, g, b);
            }
        }
        catch
        {
            // Ignore malformed hex strings and return fallback.
        }

        return defaultColor;
    }

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static SolidColorBrush ToBrush(string? hex) => new(ParseHex(hex));

    public static SolidColorBrush GetContrastBrush(string? hex)
    {
        var c = ParseHex(hex);
        var luminance = ComputeRelativeLuminance(c);
        // Dark ink on bright swatches, soft white ink on darker swatches.
        return luminance > 0.42
            ? new SolidColorBrush(Color.FromArgb(255, 24, 24, 27))
            : new SolidColorBrush(Colors.White);
    }

    private static double ComputeRelativeLuminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        var r = Channel(c.R);
        var g = Channel(c.G);
        var b = Channel(c.B);
        return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    }
}
