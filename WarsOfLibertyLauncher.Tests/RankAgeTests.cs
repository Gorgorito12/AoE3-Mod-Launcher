using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Pins <see cref="RankAges"/>: which age a player wears. The badge is drawn on every screen from
/// this one rule, so a mistake here is a mistake everywhere a player's name appears.
/// </summary>
[Collection("wpf-and-language")]
public class RankAgeTests
{
    /// <summary>
    /// The SAME table as the server's <c>src/elo/ages.test.ts</c>, which gives the Promotion medal by
    /// it: change a cut in one repo and the other's test must change too. The .4 / .6 rows pin that
    /// the age is judged on the whole number the screens print.
    /// </summary>
    [Theory]
    [InlineData(0, RankAge.Colonial)]
    [InlineData(1035, RankAge.Colonial)]
    [InlineData(1199, RankAge.Colonial)]
    [InlineData(1199.4, RankAge.Colonial)]
    [InlineData(1199.6, RankAge.Fortress)]
    [InlineData(1200, RankAge.Fortress)]
    [InlineData(1399, RankAge.Fortress)]
    [InlineData(1399.4, RankAge.Fortress)]
    [InlineData(1399.6, RankAge.Industrial)]
    [InlineData(1400, RankAge.Industrial)]
    [InlineData(1500, RankAge.Industrial)]
    [InlineData(1599, RankAge.Industrial)]
    [InlineData(1599.4, RankAge.Industrial)]
    [InlineData(1599.6, RankAge.Imperial)]
    [InlineData(1600, RankAge.Imperial)]
    [InlineData(1799, RankAge.Imperial)]
    [InlineData(1799.4, RankAge.Imperial)]
    [InlineData(1799.6, RankAge.Sovereign)]
    [InlineData(1800, RankAge.Sovereign)]
    [InlineData(1822, RankAge.Sovereign)]
    [InlineData(2600, RankAge.Sovereign)]
    public void THE_ONE_THAT_MATTERS_TheAgeCutsMatchTheServers(double rating, RankAge expected)
        => Assert.Equal(expected, RankAges.ForElo(rating));

    /// <summary>The place says whether there is a badge at all: 0 is "being placed" whatever the
    /// number, and an unknown place or rating is no badge, never Discovery.</summary>
    [Fact]
    public void ThePlaceDecidesWhetherThereIsABadge()
    {
        Assert.Equal(RankAge.Discovery, RankAges.OfPlayer(0, 1900));
        Assert.Equal(RankAge.Discovery, RankAges.OfPlayer(-1, null));
        Assert.Equal(RankAge.Colonial, RankAges.OfPlayer(1, 1100));
        Assert.Equal(RankAge.Sovereign, RankAges.OfPlayer(30, 1850));
        Assert.Null(RankAges.OfPlayer(null, 1850));
        Assert.Null(RankAges.OfPlayer(4, null));
    }

    /// <summary>
    /// Nomad is a CLAIM, "has never played a rated match", so only a count of zero makes it. One
    /// match is Discovery, and so is a count nobody sent (an older server); a place on the table is
    /// neither, whatever the count says; and an unknown place is still no badge.
    /// </summary>
    [Theory]
    [InlineData(0, 0, RankAge.Nomad)]
    [InlineData(0, 1, RankAge.Discovery)]
    [InlineData(0, null, RankAge.Discovery)]
    [InlineData(5, 0, RankAge.Industrial)]
    [InlineData(null, 0, null)]
    public void NomadIsSomebodyWithNoRatedMatchAtAll(int? place, int? games, RankAge? expected)
        => Assert.Equal(expected, RankAges.OfPlayer(place, 1500, games));

    [Fact]
    public void OnlyAPlaceOnTheLadderIsPlaced()
        => Assert.Equal(new[] { RankAge.Colonial, RankAge.Fortress, RankAge.Industrial, RankAge.Imperial, RankAge.Sovereign },
            System.Enum.GetValues<RankAge>().Where(RankAges.IsPlaced));

    [Theory]
    [InlineData(1577, RankAge.Imperial, 23)]
    [InlineData(1599.6, RankAge.Sovereign, 200)]
    [InlineData(1000, RankAge.Fortress, 200)]
    public void TheNextAgeAndThePointsToIt(double rating, RankAge age, int points)
        => Assert.Equal((age, points), RankAges.NextFor(rating));

    [Fact]
    public void NothingIsAboveTheTop() => Assert.Null(RankAges.NextFor(1800));

    /// <summary>What a heading says is what the rule does: both ends of every range wear its age.</summary>
    [Fact]
    public void TheRangesInWordsAreTheCuts()
    {
        var was = Strings.Language;
        Strings.SetLanguage(Strings.LangEs);
        try
        {
            Assert.Equal("1800 ELO o más", RankAges.RangeText(RankAge.Sovereign));
            Assert.Equal("1600–1799 ELO", RankAges.RangeText(RankAge.Imperial));
            Assert.Equal("1400–1599 ELO", RankAges.RangeText(RankAge.Industrial));
            Assert.Equal("1200–1399 ELO", RankAges.RangeText(RankAge.Fortress));
            Assert.Equal("menos de 1200 ELO", RankAges.RangeText(RankAge.Colonial));
            Assert.Null(RankAges.RangeText(RankAge.Discovery));
            Assert.Null(RankAges.RangeText(RankAge.Nomad));
        }
        finally { Strings.SetLanguage(was); }
        foreach (var age in RankAges.TopDown.Where(a => RankAges.FloorOf(a) != null))
        {
            Assert.Equal(age, RankAges.ForElo(RankAges.FloorOf(age)!.Value));
            Assert.Equal(age - 1, RankAges.ForElo(RankAges.FloorOf(age)!.Value - 1));
        }
    }

    /// <summary>Every age has a name, and the table carries both languages for it.</summary>
    [Fact]
    public void EveryAgeHasALocalizedName()
    {
        foreach (var age in System.Enum.GetValues<RankAge>())
        {
            var key = RankAges.NameKey(age);
            Assert.StartsWith("MpAge", key);
            // GetIn, never SetLanguage: the language is process-wide and tests run in parallel.
            var es = Strings.GetIn(Strings.LangEs, key);
            var en = Strings.GetIn(Strings.LangEn, key);
            Assert.NotEqual(key, es);
            Assert.NotEqual(key, en);
        }
    }
}
