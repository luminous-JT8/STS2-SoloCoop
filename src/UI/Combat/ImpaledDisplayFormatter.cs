using System;

namespace SoloCoop.UI.Combat;

/// <summary>
/// 愚者“扎穿”与按施加者实例化的多角色能力文案格式化器（无 Godot 原生静态依赖，可直接单测）。
/// </summary>
internal static class ImpaledDisplayFormatter
{
    /// <summary>
    /// 生成“扎穿”悬浮提示标题，明确标识为 P1 / P2 扎穿的箭（及同角色扎入的多支箭数量）。
    /// 注意：%Title 节点为 MegaLabel，仅支持纯文本，不可写入 BBCode 标签。
    /// </summary>
    public static string FormatImpaledTitle(int slotIndex, string? rawTitle, int arrowCount)
    {
        string badge = SlotTheme.GetBadge(slotIndex);
        int count = Math.Max(1, arrowCount);
        bool isCjk = ContainsCjk(rawTitle);

        if (isCjk)
        {
            return count > 1
                ? $"{badge} 扎穿的箭 (×{count})"
                : $"{badge} 扎穿的箭";
        }

        return count > 1
            ? $"{badge} Impaled Arrows (x{count})"
            : $"{badge} Impaled Arrow";
    }

    /// <summary>
    /// 生成“扎穿”悬浮提示正文，在原版描述上方增加槽位专属色归属说明行（%Description 为 MegaRichTextLabel，支持 BBCode）。
    /// </summary>
    public static string FormatImpaledDescription(int slotIndex, string? rawDescription, int arrowCount, int hitCounter)
    {
        string badge = SlotTheme.GetBadge(slotIndex);
        string hex = SlotTheme.GetColor(slotIndex).Hex;
        int count = Math.Max(1, arrowCount);
        int hits = Math.Max(0, hitCounter);
        bool isCjk = ContainsCjk(rawDescription);

        string header = isCjk
            ? $"[color={hex}]{badge} 扎穿的箭[/color]（共 {count} 支 · 还需 {badge} 攻击 {hits} 次拔出）"
            : $"[color={hex}]{badge} Impaled Arrow[/color] ({count} arrow(s) · {hits} hit(s) by {badge} to dislodge)";

        if (string.IsNullOrWhiteSpace(rawDescription))
        {
            return header;
        }

        return $"{header}\n{rawDescription}";
    }

    /// <summary>
    /// 为其他按施加者独立实例化的能力（如 SicEm / Oblivion / Strangle）补充槽位前缀。
    /// </summary>
    public static string FormatInstancedPowerTitle(int slotIndex, string? rawTitle)
    {
        string badge = SlotTheme.GetBadge(slotIndex);
        if (string.IsNullOrWhiteSpace(rawTitle))
        {
            return badge;
        }

        string prefix = $"[{badge}] ";
        return rawTitle.StartsWith(prefix, StringComparison.Ordinal) ? rawTitle : prefix + rawTitle;
    }

    private static bool ContainsCjk(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        foreach (char c in text)
        {
            if (c >= '\u4E00' && c <= '\u9FFF')
            {
                return true;
            }
        }

        return false;
    }
}
