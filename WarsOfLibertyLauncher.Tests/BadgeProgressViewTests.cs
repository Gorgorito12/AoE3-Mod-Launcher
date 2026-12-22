using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Progress to the next badge: the ELO still missing to the next cut, computed from the player's own
/// number and nothing else.
/// </summary>
public class BadgeProgressViewTests
{
    [Theory]
    [InlineData(1577, RankAge.Imperial, 23, 0.885)]
    [InlineData(1599.4, RankAge.Imperial, 1, 0.995)]
    [InlineData(1600, RankAge.Sovereign, 200, 0)]
    [InlineData(1400, RankAge.Imperial, 200, 0)]
    [InlineData(1100, RankAge.Fortress, 100, 0.5)]
    // Colonial has no floor: far below, the bar is empty and the points are the real ones.
    [InlineData(900, RankAge.Fortress, 300, 0)]
    public void THE_ONE_THAT_MATTERS_ThePrintedEloPlusThePointsIsTheNextCut(
        double rating, RankAge next, int points, double fill)
    {
        var p = BadgeProgressView.For(place: 7, rating)!;
        Assert.Equal(next, p.NextAge);
        Assert.Equal(points, p.Points);
        Assert.Equal(fill, p.Fill, 3);
        Assert.Equal(next, RankAges.ForElo(System.Math.Round(rating) + p.Points));
    }

    [Theory]
    [InlineData(0, 1577)]    // being placed
    [InlineData(-1, 1577)]
    [InlineData(1, 1800)]    // already at the top
    [InlineData(1, 2100)]
    public void NothingWhilePlacingOrAtTheTop(int place, double rating)
        => Assert.Null(BadgeProgressView.For(place, rating));
}
