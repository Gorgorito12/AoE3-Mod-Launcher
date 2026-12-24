using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What a shared deck allows to be said, for the typical deck and for the player's own beside it.</summary>
public class DeckStatsViewTests
{
    [Theory]
    [InlineData(1, 200, 1)]     // in somebody's deck, so never "0 %"
    [InlineData(5, 6, 83)]
    [InlineData(17, 17, 100)]
    [InlineData(1, 8, 13)]      // half rounds up
    public void AShareIsRoundedAwayFromZero(int players, int decks, int percent)
        => Assert.Equal(percent, DeckStatsView.Percent(players, decks));

    [Fact]
    public void NoDecksIsNoPercentage() => Assert.Equal(0, DeckStatsView.Percent(3, 0));

    /// <summary>Two thresholds on one page would be a page that contradicts itself.</summary>
    [Fact]
    public void ADeckAndACivilizationNeedTheSameSample()
        => Assert.Equal(CivStatsView.MinDecidedForPercent, DeckStatsView.MinDecksForPercent);
}
