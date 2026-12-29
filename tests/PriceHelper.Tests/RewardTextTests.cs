using PriceHelper.Core.Expedition;
using Xunit;

namespace PriceHelper.Tests;

public class RewardTextTests
{
    [Theory]
    [InlineData("2x Runic Alloy", 2, "Runic Alloy")]
    [InlineData("lx Swift Alloy", 1, "Swift Alloy")]
    [InlineData("IOx Exalted Orb", 10, "Exalted Orb")]
    [InlineData("Unique Belt", 1, "Unique Belt")]
    [InlineData("Uncut Skill Gem (Level 19)", 1, "Uncut Skill Gem (Level 19)")]
    public void Splits_the_count_from_the_name(string line, int quantity, string name) =>
        Assert.Equal((quantity, name), RewardText.Parse(line));

    [Theory]
    [InlineData("Runic AIloy", "Runic Alloy")]
    [InlineData("Something Else Entirely", null)]
    [InlineData("Thaumaturgic Flux (Level 12)", null)]
    public void Matches_a_small_misread_but_never_another_level(string read, string? expected) =>
        Assert.Equal(expected, new NameMatcher(["Runic Alloy", "Thaumaturgic Flux (Level 13)"]).Find(read));
}
