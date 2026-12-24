using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

public class MatchupListViewTests
{
    private static MatchupEntry E(string a, string b, int played, int wins, int losses, string version = "v1")
        => new() { CivA = a, CivB = b, Played = played, WinsA = wins, LossesA = losses, ModVersion = version };

    [Fact]
    public void THE_ONE_THAT_MATTERS_OnePairIsOneLineWhateverTheVersions()
    {
        var lines = MatchupListView.Merge(new[]
        {
            E("Germans", "Dutch", 5, 3, 2, "v1"),
            E("Germans", "Dutch", 4, 1, 3, "v2"),
        });

        var line = Assert.Single(lines);
        Assert.Equal(new MatchupLine("Germans", "Dutch", 9, 4, 5), line);
    }

    [Fact]
    public void APairSentTheOtherWayRoundIsFoldedWithItsRecordTurned()
    {
        var lines = MatchupListView.Merge(new[]
        {
            E("Germans", "Dutch", 5, 3, 2),
            E("Dutch", "Germans", 2, 2, 0),
        });

        Assert.Equal(new MatchupLine("Germans", "Dutch", 7, 3, 4), Assert.Single(lines));
    }

    [Fact]
    public void MostPlayedFirst_AndTiesKeepTheServersOrder()
    {
        var lines = MatchupListView.Merge(new[]
        {
            E("A", "B", 3, 1, 1),
            E("C", "D", 9, 4, 4),
            E("E", "F", 3, 2, 1),
        });

        Assert.Equal(new[] { "C", "A", "E" }, lines.Select(l => l.CivA));
    }

    [Fact]
    public void AnAlliesRecordIsThePairsAndNeverTurnsRound()
    {
        var lines = MatchupListView.Merge(new[]
        {
            E("Germans", "Dutch", 5, 3, 2),
            E("Dutch", "Germans", 2, 2, 0),
        }, sameSide: true);

        Assert.Equal(new MatchupLine("Germans", "Dutch", 7, 5, 2), Assert.Single(lines));
    }

    [Fact]
    public void EmptyAndBrokenRowsGiveNothing()
    {
        Assert.Empty(MatchupListView.Merge(null));
        Assert.Empty(MatchupListView.Merge(new[] { E("", "Dutch", 3, 1, 1), E("Germans", " ", 3, 1, 1) }));
    }

}
