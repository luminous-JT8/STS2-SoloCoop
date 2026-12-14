using System;
using System.Text.RegularExpressions;

namespace SoloCoop.UI.PartyHud;

/// <summary>
/// 卡牌费用文本格式化与 BBCode 牌面描述清洗工具（纯 C#，便于单元测试）。
/// </summary>
internal static class CardTextFormatter
{
    private static readonly Regex ImgTagRegex = new(
        @"\[img[^\]]*\](.*?)\[/img\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static readonly Regex BbCodeTagRegex = new(
        @"\[(?!(?:lb|rb)\])[^\]]*\]",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex MultiSpaceRegex = new(
        @"[ \t]{2,}",
        RegexOptions.Compiled);

    /// <summary>
    /// 格式化卡牌能量与星费文本（支持 X 费、不可消耗费用 "-" 与星费 ★N / ★X）。
    /// </summary>
    public static string FormatCostText(
        bool costsX,
        int canonicalEnergy,
        int resolvedEnergy,
        bool hasStarCostX,
        int currentStarCost,
        int resolvedStarCost)
    {
        string energyPart;
        if (costsX)
        {
            energyPart = "X";
        }
        else if (canonicalEnergy < 0)
        {
            energyPart = "-";
        }
        else
        {
            energyPart = Math.Max(0, resolvedEnergy).ToString();
        }

        string starPart = string.Empty;
        if (hasStarCostX)
        {
            starPart = "★X";
        }
        else if (resolvedStarCost > 0 || (resolvedStarCost == 0 && currentStarCost >= 0))
        {
            starPart = $"★{resolvedStarCost}";
        }

        if (!string.IsNullOrEmpty(starPart) && energyPart == "-")
        {
            return starPart;
        }

        return energyPart + starPart;
    }

    /// <summary>
    /// 剥离游戏本地化文本中的 [img] 与 BBCode 标签，还原干净可读文本。
    /// </summary>
    public static string StripBbCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string text = ImgTagRegex.Replace(raw, static match =>
        {
            string inner = match.Groups[1].Value;
            if (inner.Contains("star_icon", StringComparison.OrdinalIgnoreCase))
            {
                return "★";
            }

            if (inner.Contains("energy_icon", StringComparison.OrdinalIgnoreCase))
            {
                return "⚡";
            }

            return string.Empty;
        });

        text = BbCodeTagRegex.Replace(text, string.Empty);
        text = text.Replace("[lb]", "[", StringComparison.Ordinal)
                   .Replace("[rb]", "]", StringComparison.Ordinal)
                   .Replace("\r\n", "\n", StringComparison.Ordinal);

        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = MultiSpaceRegex.Replace(lines[i], " ").Trim();
        }

        return string.Join("\n", lines).Trim();
    }
}
