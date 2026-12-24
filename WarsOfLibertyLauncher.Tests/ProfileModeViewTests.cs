using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The Profile's mode cards (design 55d-55f): which card each ladder gets, the header's status
/// line, the current-streak cell and the head-to-head's folding. Every fact is the server's; what
/// is pinned here is how the page reads it.
/// </summary>
[Collection("wpf-and-language")]
public class ProfileModeViewTests
{
    private static LadderStanding Ranked(int rank = 3, int size = 12) => new()
    {
        Rating = 1612, GamesPlayed = 24, LadderRank = rank, LadderSize = size,
        PlacementPlayed = 10, PlacementRequired = 10,
    };

    // ---------------------------------------------------------------- the record (2026-10-28)

    /// <summary>
    /// The record line moved here from the ranking table, with the table's rules: the decided
    /// matches are the denominator — 6 of 8 decided, NOT 6 of 40 played, which would read 15 %.
    /// </summary>
    [Fact]
    public void TheRecordDividesByDecidedMatches()
    {
        var record = ProfileModeView.RecordOf(new LadderStanding { Wins = 6, Losses = 2, GamesPlayed = 40 });
        Assert.NotNull(record);
        Assert.Equal(6, record!.Wins);
        Assert.Equal(2, record.Losses);
        Assert.Equal(8, record.Decided);
        Assert.Equal(75, record.Percent);
    }

    /// <summary>Nothing decided — what an older backend's missing fields also read as — is no
    /// line at all, never "0–0".</summary>
    [Fact]
    public void NothingDecidedIsNoRecord_NotZeroZero()
    {
        Assert.Null(ProfileModeView.RecordOf(null));
        Assert.Null(ProfileModeView.RecordOf(new LadderStanding { Wins = 0, Losses = 0, GamesPlayed = 12 }));
        Assert.Null(ProfileModeView.RecordOf(new LadderStanding { Wins = -1, Losses = -3 }));
    }

    /// <summary>
    /// THE ONE THAT MATTERS. A rate needs a sample behind it: the live ladder once published
    /// "100 %" off one won match and "0 %" off one lost one. Below the shared bar the record and
    /// the count stay; only the rate goes.
    /// </summary>
    [Theory]
    [InlineData(1, 0)]   // "100 %"
    [InlineData(0, 1)]   // "0 %"
    [InlineData(0, 2)]
    [InlineData(2, 2)]   // four decided — still one short
    public void THE_ONE_THAT_MATTERS_AThinRecordGetsNoPercentage(int wins, int losses)
    {
        var record = ProfileModeView.RecordOf(new LadderStanding { Wins = wins, Losses = losses });
        Assert.NotNull(record);
        Assert.Equal(wins + losses, record!.Decided);
        Assert.Null(record.Percent);
    }

    /// <summary>The bar is a floor, not a wall: at exactly the threshold the rate appears.</summary>
    [Fact]
    public void AtTheThresholdThePercentageAppears()
    {
        var record = ProfileModeView.RecordOf(new LadderStanding { Wins = PlayerStanding.MinDecidedForPercent });
        Assert.Equal(100, record!.Percent);
    }

    // ---------------------------------------------------------------- shapes

    [Fact]
    public void EachLadderGetsTheCardItsStateCallsFor()
    {
        Assert.Equal(ProfileModeShape.NoGames, ProfileModeView.ShapeOf(null));
        Assert.Equal(ProfileModeShape.NoGames, ProfileModeView.ShapeOf(new LadderStanding { PlacementRequired = 5 }));
        Assert.Equal(ProfileModeShape.Placement, ProfileModeView.ShapeOf(new LadderStanding
        {
            GamesPlayed = 2, PlacementPlayed = 2, PlacementRequired = 5, LadderRank = 0,
        }));
        Assert.Equal(ProfileModeShape.Ranked, ProfileModeView.ShapeOf(Ranked()));

        var idle = Ranked();
        idle.Inactive = true;
        Assert.Equal(ProfileModeShape.Inactive, ProfileModeView.ShapeOf(idle));
    }

    [Fact]
    public void APlaceOfZeroIsPlacement_EvenWhenTheCountsSaySomethingElse()
    {
        // The server's place is the authority on "on the table or not": 0 is "not yet".
        var odd = Ranked();
        odd.LadderRank = 0;
        Assert.Equal(ProfileModeShape.Placement, ProfileModeView.ShapeOf(odd));
    }

    // ---------------------------------------------------------------- the status line

    [Fact]
    public void TheAgeIsTheElos_AndNobodyOffTheTableHasOne()
    {
        var first = Ranked(rank: 1, size: 40);
        first.Rating = 1390;
        Assert.Equal(RankAge.Fortress, ProfileModeView.AgeOf(first));
        first.LadderRank = 0;
        Assert.Null(ProfileModeView.AgeOf(first));
        Assert.Null(ProfileModeView.AgeOf(null));
    }


    // ---------------------------------------------------------------- relative days

    [Fact]
    public void RelativeDays_TodayYesterdayDaysWeeksMonthsYears()
    {
        WithLanguage(Strings.LangEs, () =>
        {
            var now = new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);
            Assert.Equal("hoy", RelativeDay.Format(now.AddHours(-1), now));
            Assert.Equal("ayer", RelativeDay.Format(now.AddDays(-1), now));
            Assert.Equal("hace 2 días", RelativeDay.Format(now.AddDays(-2), now));
            Assert.Equal("hace 1 semana", RelativeDay.Format(now.AddDays(-9), now));
            Assert.Equal("hace 3 semanas", RelativeDay.Format(now.AddDays(-21), now));
            Assert.Equal("hace 1 mes", RelativeDay.Format(now.AddDays(-40), now));
            Assert.Equal("hace 5 meses", RelativeDay.Format(now.AddDays(-150), now));
            Assert.Equal("hace 2 años", RelativeDay.Format(now.AddDays(-800), now));
            // A server clock ahead of ours is "today", never "-1 days ago".
            Assert.Equal("hoy", RelativeDay.Format(now.AddDays(2), now));
            Assert.Null(RelativeDay.Format((string?)null, now));
        });
        WithLanguage(Strings.LangEn, () =>
        {
            var now = new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);
            Assert.Equal("2 days ago", RelativeDay.Format(now.AddDays(-2), now));
            Assert.Equal("3 weeks ago", RelativeDay.Format(now.AddDays(-21), now));
        });
    }

    private static void WithLanguage(string language, Action body)
    {
        var previous = Strings.Language;
        Strings.SetLanguage(language);
        try { body(); }
        finally { Strings.SetLanguage(previous); }
    }
}
