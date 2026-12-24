using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Who beats whom (Statistics, design 144).</summary>
public class CivMatrixViewTests
{
    private static MatchupEntry E(string a, string b, int played, int wins, int losses, string version = "v1")
        => new() { ModId = "wol", ModVersion = version, CivA = a, CivB = b, Played = played, WinsA = wins, LossesA = losses };

    /// <summary>The same numbers mean the opposite from the other side.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_APairReadsFromTheSideItIsAskedFrom()
    {
        var pairs = new CivMatrixView(new[] { E("Germans", "Dutch", 10, 7, 2) }, c => c);
        Assert.Equal(new CivPairRow("Dutch", 10, 7, 2), pairs.Of("Germans", "Dutch"));
        Assert.Equal(new CivPairRow("Germans", 10, 2, 7), pairs.Of("Dutch", "Germans"));
        Assert.Null(pairs.Of("Dutch", "British"));

        // On the same team the record is the pair's and never turns round.
        var allies = new CivMatrixView(new[] { E("Germans", "Dutch", 10, 7, 2) }, c => c, sameSide: true);
        Assert.Equal(new CivPairRow("Germans", 10, 7, 2), allies.Of("Dutch", "Germans"));
    }

    [Fact]
    public void AVersionsPairsAreOnlyItsOwn_AndTwoSpellingsAreOnePair()
    {
        var rows = new[] { E("Germans", "Dutch", 4, 3, 1, "v1"), E("DUTCH", "Prussians", 6, 4, 2, "v2") };
        string Name(string civ) => civ == "Prussians" ? "Germans" : civ;
        Assert.Equal(new CivPairRow("Dutch", 10, 5, 5), new CivMatrixView(rows, Name).Of("Germans", "Dutch"));
        Assert.Equal(4, new CivMatrixView(rows, Name, "v1").Of("Germans", "Dutch")!.Played);
        Assert.True(new CivMatrixView(null, Name).IsEmpty);
    }

    [Fact]
    public void TheTableTakesTheMostPlayedAndOrdersThemFromTheBest()
    {
        static CivBoardRow Row(string name, int wins, int losses) => new(name, name, wins + losses, wins, losses, null);
        var rows = new[] { Row("a", 20, 40), Row("b", 30, 20), Row("c", 15, 15), Row("d", 9, 1), new CivBoardRow("e", "e", 80, 1, 1, null) };
        // Three by matches; the best rate of them first. Under three decided there is no row at all.
        Assert.Equal(new[] { "b", "c", "a" }, CivMatrixView.Axis(rows, 3).Select(r => r.Label));
        Assert.DoesNotContain(CivMatrixView.Axis(rows, 9), r => r.Label == "e");
    }

    [Fact]
    public void RivalsGoFromTheEasiest_AndThoseWithFewMatchesApart()
    {
        var pairs = new CivMatrixView(new[]
        {
            E("Germans", "Dutch", 10, 7, 3), E("British", "Germans", 6, 5, 1), E("Germans", "French", 5, 5, 0),
            E("Germans", "Swedes", 3, 3, 0), E("Germans", "Germans", 9, 4, 4), E("Dutch", "French", 9, 4, 5),
        }, c => c);
        var (known, few) = pairs.RivalsOf("Germans");
        Assert.Equal(new[] { "French", "Dutch", "British" }, known.Select(r => r.Other));
        Assert.Equal(17, known[^1].Percent);
        Assert.Equal("Swedes", Assert.Single(few).Other);
    }

    /// <summary>49 % and 50 % used to be two colours. Around even nothing is claimed.</summary>
    [Theory]
    [InlineData(50, 50, "grey")]
    [InlineData(48, 52, "grey")]
    [InlineData(52, 48, "grey")]
    [InlineData(53, 47, "green")]
    [InlineData(47, 53, "red")]
    [InlineData(3, 1, "few")]
    public void AColourIsOnlyGivenAwayFromEven(int wins, int losses, string tone)
    {
        var (r, g, _, alpha) = CivMatrixView.Tone(new CivPairRow("x", wins + losses, wins, losses));
        string seen = alpha < .1 ? "few" : g > r && g - r > 60 ? "green" : r > g && r - g > 60 ? "red" : "grey";
        Assert.Equal(tone, seen);
        Assert.True(CivMatrixView.Tone(null).Alpha < alpha);
    }

    [Fact]
    public void TheFurtherFromEvenTheStronger()
    {
        double Of(int wins) => CivMatrixView.Tone(new CivPairRow("x", 100, wins, 100 - wins)).Alpha;
        Assert.True(Of(60) < Of(75));
        Assert.Equal(Of(85), Of(100), 6);
    }
}
