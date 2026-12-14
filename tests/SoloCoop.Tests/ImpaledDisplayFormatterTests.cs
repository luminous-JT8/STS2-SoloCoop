using SoloCoop.UI.Combat;
using Xunit;

namespace SoloCoop.Tests;

public sealed class ImpaledDisplayFormatterTests
{
    [Theory]
    [InlineData(1, "扎穿", 1, "P1 扎穿的箭")]
    [InlineData(2, "扎穿", 1, "P2 扎穿的箭")]
    [InlineData(1, "扎穿", 2, "P1 扎穿的箭 (×2)")]
    [InlineData(2, "Impaled", 1, "P2 Impaled Arrow")]
    [InlineData(3, "Impaled", 2, "P3 Impaled Arrows (x2)")]
    public void FormatImpaledTitle_LabelsSlotAndArrowCount(
        int slotIndex,
        string rawTitle,
        int arrowCount,
        string expected)
    {
        string actual = ImpaledDisplayFormatter.FormatImpaledTitle(slotIndex, rawTitle, arrowCount);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void FormatImpaledDescription_PrependsSlotColoredSummaryHeader()
    {
        string actual = ImpaledDisplayFormatter.FormatImpaledDescription(2, "再受到 2 次攻击后拔出。", 1, 2);

        Assert.Contains("[color=#10B981]P2 扎穿的箭[/color]（共 1 支 · 还需 P2 攻击 2 次拔出）", actual);
        Assert.EndsWith("\n再受到 2 次攻击后拔出。", actual);
    }

    [Fact]
    public void FormatInstancedPowerTitle_PrefixesBadgeWithoutDuplication()
    {
        Assert.Equal("[P1] 咬他！", ImpaledDisplayFormatter.FormatInstancedPowerTitle(1, "咬他！"));
        Assert.Equal("[P1] 咬他！", ImpaledDisplayFormatter.FormatInstancedPowerTitle(1, "[P1] 咬他！"));
    }
}
