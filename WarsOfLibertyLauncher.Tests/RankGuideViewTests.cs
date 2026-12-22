using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The rank guide's content (46a). It must describe the SAME ages the badges wear, so who holds what
/// comes from <see cref="RankAges.ForElo"/> over the loaded table.
/// </summary>
public class RankGuideViewTests
{
    private static List<LeaderboardRow> Rows(params double[] ratings)
        => ratings.Select((r, i) => new LeaderboardRow { Rank = i + 1, DisplayName = "P" + (i + 1), Rating = r }).ToList();

    private static readonly List<LeaderboardRow> Six = Rows(1830, 1650, 1600, 1450, 1390, 1150);

    [Fact]
    public void THE_ONE_THAT_MATTERS_EveryoneIsHeldByTheAgeTheirBadgeWears()
    {
        var view = RankGuideView.Build(4, 1450, 6, Six);
        Assert.Equal(new[] { RankAge.Sovereign, RankAge.Imperial, RankAge.Industrial, RankAge.Fortress, RankAge.Colonial, RankAge.Discovery, RankAge.Nomad },
            view.Ages.Select(a => a.Age));
        Assert.Equal(new int?[] { 1, 2, 1, 1, 1, null, null }, view.Ages.Select(a => a.Count));
        Assert.Equal(new[] { "P2", "P3" }, view.Ages[1].Holders);
        Assert.Equal(RankAge.Industrial, Assert.Single(view.Ages, a => a.IsMine).Age);
    }

    /// <summary>The page is only the top of a long ladder: an age it may cut in half has no count,
    /// rather than one that is too small.</summary>
    [Fact]
    public void AnAgeThePageMayCutHasNoCount()
    {
        var view = RankGuideView.Build(90, 1100, 200, Rows(1830, 1650, 1600, 1450));
        Assert.Equal(new int?[] { 1, 2, null, null, null, null, null }, view.Ages.Select(a => a.Count));
    }

    [Theory]
    [InlineData(1450, RankAge.Imperial, 150)]
    [InlineData(1799, RankAge.Sovereign, 1)]
    [InlineData(1150, RankAge.Fortress, 50)]
    public void TheNextStepIsTheEloToTheNextAge(double rating, RankAge next, int points)
        => Assert.Equal(new RankGuideStep(RankGuideStepKind.Climb, points, next), RankGuideView.Build(4, rating, 6, Six).Next);

    [Fact]
    public void TheEdgesOfTheLadder()
    {
        Assert.Equal(RankGuideStepKind.Defend, RankGuideView.Build(1, 1830, 6, Six).Next.Kind);

        var discovery = RankGuideView.Build(0, 1500, 6, Six);
        Assert.Equal(RankAge.Discovery, discovery.MyAge);
        Assert.Equal(RankGuideStepKind.PlayFirst, discovery.Next.Kind);
        Assert.True(discovery.Ages.Single(a => a.Age == RankAge.Discovery).IsMine);

        // No rated match at all: the row under it, and the same next step.
        var nomad = RankGuideView.Build(0, 1500, 6, Six, myGames: 0);
        Assert.Equal(RankAge.Nomad, nomad.MyAge);
        Assert.Equal(RankGuideStepKind.PlayFirst, nomad.Next.Kind);
        Assert.Equal(RankAge.Nomad, Assert.Single(nomad.Ages, a => a.IsMine).Age);

        // Unknown place: no age claimed, no step, nobody marked.
        var unknown = RankGuideView.Build(null, 1500, 6, Six);
        Assert.Null(unknown.MyAge);
        Assert.Equal(RankGuideStepKind.Unknown, unknown.Next.Kind);
        Assert.DoesNotContain(unknown.Ages, a => a.IsMine);
    }

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(12, "12th")]
    [InlineData(13, "13th")]
    [InlineData(21, "21st")]
    [InlineData(22, "22nd")]
    public void EnglishOrdinals(int n, string expected)
        => Assert.Equal(expected, RankGuideView.Ordinal(n, Strings.LangEn));

    [Fact]
    public void SpanishOrdinals() => Assert.Equal("11.º", RankGuideView.Ordinal(11, Strings.LangEs));
}
