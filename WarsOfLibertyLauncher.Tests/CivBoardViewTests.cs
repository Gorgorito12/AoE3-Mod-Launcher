using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What the balance of the civilizations may say about each one (Statistics, design 144).</summary>
public class CivBoardViewTests
{
    private static CivStatEntry E(string civ, int played, int wins, int losses, string version = "v1", int? seconds = null)
        => new() { ModId = "wol", ModVersion = version, Civ = civ, Played = played, Wins = wins, Losses = losses, AvgSeconds = seconds };

    private static CivBoardRow Row(string name, int wins, int losses, int? played = null, double? seconds = null)
        => new(name, name, played ?? wins + losses, wins, losses, seconds);

    /// <summary>
    /// The server sends a row per version of the mod, and the page drew each: after an update the same
    /// civilization was on it two and three times, each with a part of its record.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ACivilizationIsOneRowWhateverTheVersions()
    {
        var rows = CivBoardView.Rows(new[]
        {
            E("Mexicans", 10, 6, 4, "v1", 600), E("British", 12, 5, 7, "v1"), E("mexicans", 30, 10, 18, "v2", 1200),
        }, c => c);

        Assert.Equal(2, rows.Count);
        Assert.Equal(("Mexicans", 40, 16, 22), (rows[0].Label, rows[0].Played, rows[0].Wins, rows[0].Losses));
        // Weighted by matches: thirty of twenty minutes and ten of ten.
        Assert.Equal(1050, rows[0].AverageSeconds);
        Assert.Null(rows[1].AverageSeconds);

        var own = Assert.Single(CivBoardView.Rows(new[] { E("Mexicans", 10, 6, 4, "v1"), E("Mexicans", 30, 10, 18, " V2 ") }, c => c, "v2"));
        Assert.Equal(30, own.Played);
    }

    /// <summary>Two names the mod shows alike are one civilization on screen.</summary>
    [Fact]
    public void RowsAreAddedByTheNameAPlayerReads()
    {
        var rows = CivBoardView.Rows(new[] { E("XPSioux", 4, 2, 2), E("Lakota", 6, 3, 3), E("", 9, 9, 0) },
            c => c == "XPSioux" ? "Lakota" : c);
        Assert.Equal(10, Assert.Single(rows).Played);
    }

    /// <summary>
    /// Ten matches at 60 % is what a coin does one time in three. A civilization only leaves the middle
    /// when the interval around its rate leaves one in two out.
    /// </summary>
    [Theory]
    [InlineData(6, 4, CivTier.Mid)]
    [InlineData(5, 4, CivTier.Few)]     // nine decided: not judged
    [InlineData(9, 0, CivTier.Few)]     // not even nine out of nine
    [InlineData(9, 1, CivTier.Up)]
    [InlineData(1, 9, CivTier.Down)]
    [InlineData(54, 31, CivTier.Up)]
    [InlineData(18, 32, CivTier.Down)]
    [InlineData(0, 0, CivTier.Few)]
    public void ACivilizationIsOnlyJudgedWhenLuckDoesNotExplainIt(int wins, int losses, object tier)
        => Assert.Equal((CivTier)tier, CivBoardView.TierOf(wins, losses));

    [Fact]
    public void TheIntervalIsWilsonsAtNinetyPercent()
    {
        var (low, high) = CivBoardView.Interval(54, 31);
        Assert.Equal(55, low, 0);
        Assert.Equal(72, high, 0);
        Assert.Equal((0, 100), CivBoardView.Interval(0, 0));
        // It never leaves the scale, however small the sample.
        var (from, to) = CivBoardView.Interval(1, 0);
        Assert.InRange(from, 0, 100);
        Assert.InRange(to, 0, 100.0001);
    }

    [Theory]
    [InlineData(20, 0)]
    [InlineData(50, .5)]
    [InlineData(80, 1)]
    [InlineData(5, 0)]
    [InlineData(100, 1)]
    public void TheBarGoesFromTwentyToEighty(double percent, double at) => Assert.Equal(at, CivBoardView.OnScale(percent), 6);

    [Fact]
    public void ALaneGoesFromTheBest_AndTheOneOfFewByMatches()
    {
        var rows = new[] { Row("a", 20, 30), Row("b", 60, 30), Row("c", 45, 45), Row("d", 40, 20), Row("e", 2, 1), Row("f", 0, 3, 7) };
        Assert.Equal(new[] { "b", "d" }, CivBoardView.Lane(rows, CivTier.Up).Select(r => r.Label));
        Assert.Equal(new[] { "c", "a" }, rows.Where(r => r.Tier != CivTier.Up && r.Tier != CivTier.Few).OrderByDescending(r => r.Percent).Select(r => r.Label));
        // Two of three is no better than none of three: the order is the server's, by matches.
        Assert.Equal(new[] { "e", "f" }, CivBoardView.Lane(rows, CivTier.Few).Select(r => r.Label));
    }

    /// <summary>A civilization with no percentage is unknown, not the lowest: it goes last both ways.</summary>
    [Fact]
    public void WhatIsNotKnownGoesLastWhicheverWayTheColumnRuns()
    {
        var rows = new[] { Row("few", 1, 0), Row("best", 9, 1, seconds: 900), Row("worst", 1, 9, seconds: 1200) };
        Assert.Equal(new[] { "best", "worst", "few" }, CivBoardView.Sorted(rows, CivSort.Percent, true).Select(r => r.Label));
        Assert.Equal(new[] { "worst", "best", "few" }, CivBoardView.Sorted(rows, CivSort.Percent, false).Select(r => r.Label));
        Assert.Equal(new[] { "worst", "best", "few" }, CivBoardView.Sorted(rows, CivSort.Length, true).Select(r => r.Label));
        Assert.Equal(new[] { "best", "few", "worst" }, CivBoardView.Sorted(rows, CivSort.Name, false).Select(r => r.Label));
        Assert.Equal("few", CivBoardView.Sorted(rows, CivSort.Played, true)[2].Label);
    }

    [Fact]
    public void OnlyYoursIsOfferedWhenBothSidesHaveSomething()
    {
        var both = new[] { E("A", 5, 3, 2, "mine"), E("A", 5, 3, 2, "older") };
        Assert.True(CivBoardView.HasOwnAndOthers(both, " MINE "));
        Assert.False(CivBoardView.HasOwnAndOthers(both, null));
        Assert.False(CivBoardView.HasOwnAndOthers(both, "a third one"));
        Assert.False(CivBoardView.HasOwnAndOthers(both.Take(1), "mine"));
        Assert.False(CivBoardView.HasOwnAndOthers(null, "mine"));
    }

    [Fact]
    public void TheAverageLengthIsOfTheMatchesThatHaveOne()
    {
        Assert.Equal(20, CivBoardView.AverageMinutes(new[] { Row("a", 1, 1, 10, 600), Row("b", 1, 1, 20, 1500), Row("c", 1, 1, 50) }));
        Assert.Null(CivBoardView.AverageMinutes(new[] { Row("c", 1, 1, 50) }));
    }
}
