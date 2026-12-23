namespace EzTierList.Core.Models;

public sealed class ItemPosition
{
    public double X { get; set; } = 0.5;
    public double Y { get; set; } = 0.5;

    public ItemPosition Clone() => new()
    {
        X = X,
        Y = Y
    };
}

public sealed class LayoutOptions
{
    public int GridColumns { get; set; } = 3;
    public List<string> AlignmentColumns { get; set; } = ["Lawful", "Neutral", "Chaotic"];
    public List<string> AlignmentRows { get; set; } = ["Good", "Neutral", "Evil"];
    public int BracketSize { get; set; } = 8;
    public string SpectrumLeftLabel { get; set; } = "Overrated";
    public string SpectrumRightLabel { get; set; } = "Underrated";
    public string QuadrantTopLabel { get; set; } = "High Impact";
    public string QuadrantBottomLabel { get; set; } = "Low Impact";
    public string QuadrantLeftLabel { get; set; } = "Low Effort";
    public string QuadrantRightLabel { get; set; } = "High Effort";
    public List<string> QuadrantCornerLabels { get; set; } = ["Quick Wins", "Major Projects", "Fill-Ins", "Thankless Tasks"];

    public LayoutOptions Clone() => new()
    {
        GridColumns = GridColumns,
        AlignmentColumns = [.. AlignmentColumns],
        AlignmentRows = [.. AlignmentRows],
        BracketSize = BracketSize,
        SpectrumLeftLabel = SpectrumLeftLabel,
        SpectrumRightLabel = SpectrumRightLabel,
        QuadrantTopLabel = QuadrantTopLabel,
        QuadrantBottomLabel = QuadrantBottomLabel,
        QuadrantLeftLabel = QuadrantLeftLabel,
        QuadrantRightLabel = QuadrantRightLabel,
        QuadrantCornerLabels = [.. QuadrantCornerLabels]
    };

    public void Normalize()
    {
        GridColumns = Math.Clamp(GridColumns, 2, 4);

        BracketSize = BracketSize switch
        {
            <= 4 => 4,
            <= 8 => 8,
            _ => 16
        };

        AlignmentColumns = NormalizeLabels(AlignmentColumns, ["Lawful", "Neutral", "Chaotic"], 2, 5, "Col");
        AlignmentRows = NormalizeLabels(AlignmentRows, ["Good", "Neutral", "Evil"], 2, 5, "Row");

        SpectrumLeftLabel = string.IsNullOrWhiteSpace(SpectrumLeftLabel) ? "Low" : SpectrumLeftLabel.Trim();
        SpectrumRightLabel = string.IsNullOrWhiteSpace(SpectrumRightLabel) ? "High" : SpectrumRightLabel.Trim();

        QuadrantTopLabel = string.IsNullOrWhiteSpace(QuadrantTopLabel) ? "High" : QuadrantTopLabel.Trim();
        QuadrantBottomLabel = string.IsNullOrWhiteSpace(QuadrantBottomLabel) ? "Low" : QuadrantBottomLabel.Trim();
        QuadrantLeftLabel = string.IsNullOrWhiteSpace(QuadrantLeftLabel) ? "Left" : QuadrantLeftLabel.Trim();
        QuadrantRightLabel = string.IsNullOrWhiteSpace(QuadrantRightLabel) ? "Right" : QuadrantRightLabel.Trim();

        QuadrantCornerLabels ??= [];
        while (QuadrantCornerLabels.Count < 4)
        {
            QuadrantCornerLabels.Add(string.Empty);
        }
        if (QuadrantCornerLabels.Count > 4)
        {
            QuadrantCornerLabels = QuadrantCornerLabels.Take(4).ToList();
        }
        for (var i = 0; i < 4; i++)
        {
            QuadrantCornerLabels[i] = QuadrantCornerLabels[i]?.Trim() ?? string.Empty;
        }
    }

    private static List<string> NormalizeLabels(List<string>? raw, string[] defaults, int minCount, int maxCount, string prefix)
    {
        var list = (raw ?? [])
            .Select(s => s?.Trim() ?? string.Empty)
            .Where(s => s.Length > 0)
            .Take(maxCount)
            .ToList();

        if (list.Count == 0)
        {
            return [.. defaults];
        }

        while (list.Count < minCount)
        {
            list.Add($"{prefix} {list.Count + 1}");
        }

        return list;
    }
}
