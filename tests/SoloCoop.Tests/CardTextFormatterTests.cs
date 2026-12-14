using SoloCoop.UI.PartyHud;
using Xunit;

namespace SoloCoop.Tests;

public sealed class CardTextFormatterTests
{
    [Theory]
    [InlineData(false, 1, 1, false, -1, -1, "1")]
    [InlineData(true, 0, 0, false, -1, -1, "X")]
    [InlineData(false, -1, 0, false, -1, -1, "-")]
    [InlineData(false, 1, 1, false, 2, 2, "1★2")]
    [InlineData(false, -1, 0, false, 2, 2, "★2")]
    [InlineData(false, 0, 0, true, 0, 0, "0★X")]
    [InlineData(false, 2, 0, false, 1, 0, "0★0")]
    public void FormatCostText_FormatsEnergyAndStarsCorrectly(
        bool costsX,
        int canonicalEnergy,
        int resolvedEnergy,
        bool hasStarCostX,
        int currentStarCost,
        int resolvedStarCost,
        string expected)
    {
        string actual = CardTextFormatter.FormatCostText(
            costsX,
            canonicalEnergy,
            resolvedEnergy,
            hasStarCostX,
            currentStarCost,
            resolvedStarCost);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void StripBbCode_ReplacesKnownIconsAndRemovesFormattingTags()
    {
        const string input =
            "[gold]造成[/gold] [blue]9[/blue] 点伤害。\n" +
            "获得 [img]res://images/packed/sprite_fonts/energy_icon.png[/img] 与 [img]res://images/packed/sprite_fonts/star_icon.png[/img]。" +
            "[img]res://images/other.png[/img] [lb]测试[rb]";

        string actual = CardTextFormatter.StripBbCode(input);

        Assert.Equal("造成 9 点伤害。\n获得 ⚡ 与 ★。 [测试]", actual);
    }
}
