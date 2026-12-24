using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Pins <see cref="MatchHistoryView"/> — everything the History tab works out for itself.
///
/// <para>Most of these are REFUSALS, and that is the point: a 0.5 is never counted as a draw,
/// a timestamp that cannot be read never loses somebody their match, and a summary is never
/// computed over the filtered view.</para>
/// </summary>
public class MatchHistoryViewTests
{
    private static MatchHistoryRow Row(
        double result = 0.5,
        bool? rated = null,
        string? reason = null,
        string map = "ESOC Fertile Crescent",
        string started = "2026-08-29T17:50:00Z",
        double? before = null,
        double? after = null)
        => new()
        {
            Id = Guid.NewGuid().ToString(),
            ModId = "wol",
            MapName = map,
            StartedAt = started,
            EndedAt = started,
            Result = result,
            Rated = rated,
            UnratedReason = reason,
            RatingBefore = before,
            RatingAfter = after,
        };

    // -------------------------------------------------------------------- rated

    /// <summary>
    /// The SERVER's answer wins. It knows things the launcher cannot see — whether the room
    /// was competitive, whether the mod has a ladder, whether the recording had already been
    /// reported — and a match can have a perfectly readable result and still not have counted.
    /// </summary>
    [Fact]
    public void TheServerDecidesWhetherAMatchCounted()
    {
        // A clean win the server refused to rate: a friendly room.
        Assert.False(MatchHistoryView.IsRated(Row(result: 1.0, rated: false, reason: "not_competitive")));

        // And the reverse — the server says it counted, whatever the score looks like.
        Assert.True(MatchHistoryView.IsRated(Row(result: 0.5, rated: true)));
    }

    /// <summary>
    /// An older backend sends neither field, and the score is then the only thing to go on.
    /// This is the degradation that keeps every stored row rendering as it always did.
    /// </summary>
    [Theory]
    [InlineData(1.0, true)]
    [InlineData(0.0, true)]
    [InlineData(0.5, false)]
    public void WithNoServerAnswerTheScoreDecides(double result, bool expected)
    {
        Assert.Equal(expected, MatchHistoryView.IsRated(Row(result: result)));
    }

    // ------------------------------------------------------------------- filter

    [Fact]
    public void NoHistoryIsNotACrash()
    {
        Assert.Equal((null, 0), MatchHistoryView.TopMap(null));
    }

    // ---------------------------------------------------------------- grouping

    /// <summary>
    /// A timestamp with no zone marker is UTC — SQLite's <c>datetime('now')</c> writes them
    /// that way. Read as local time it would be hours out, which for an evening game means the
    /// wrong DAY.
    /// </summary>
    [Fact]
    public void ATimestampWithNoZoneIsReadAsUtc()
    {
        var bare = MatchHistoryView.ParseLocal("2026-08-29 17:50:00");
        var marked = MatchHistoryView.ParseLocal("2026-08-29T17:50:00Z");
        Assert.Equal(marked, bare);
    }

    /// <summary>An offset that IS stated must not be applied a second time.</summary>
    [Fact]
    public void AnExplicitOffsetIsNotAppliedTwice()
    {
        var withOffset = MatchHistoryView.ParseLocal("2026-08-29T12:50:00-05:00");
        var asUtc = MatchHistoryView.ParseLocal("2026-08-29T17:50:00Z");
        Assert.Equal(asUtc, withOffset);
    }

    [Fact]
    public void NothingIsNotATime()
    {
        Assert.Null(MatchHistoryView.ParseLocal(null));
        Assert.Null(MatchHistoryView.ParseLocal(""));
        Assert.Null(MatchHistoryView.ParseLocal("   "));
        Assert.Null(MatchHistoryView.ParseLocal("yesterday"));
    }

    // ----------------------------------------------------------------- top map

    [Fact]
    public void TheMostPlayedMapIsTheOnePlayedMost()
    {
        var rows = new List<MatchHistoryRow>
        {
            Row(map: "Fertile Crescent"),
            Row(map: "Malaysia"),
            Row(map: "Fertile Crescent"),
        };
        Assert.Equal(("Fertile Crescent", 2), MatchHistoryView.TopMap(rows));
    }

    /// <summary>
    /// A tie resolves the same way every time it is drawn. Without the tiebreak the card would
    /// name a different favourite map on each repaint, which is worse than naming none.
    /// </summary>
    [Fact]
    public void ATieIsBrokenStably()
    {
        var rows = new List<MatchHistoryRow> { Row(map: "Zanzibar"), Row(map: "Andes") };
        var first = MatchHistoryView.TopMap(rows);
        var reversed = MatchHistoryView.TopMap(rows.AsEnumerable().Reverse().ToList());
        Assert.Equal(first, reversed);
    }

    [Fact]
    public void MatchesWithNoMapNameDoNotBecomeAMap()
    {
        var rows = new List<MatchHistoryRow> { Row(map: ""), Row(map: null!) };
        Assert.Equal((null, 0), MatchHistoryView.TopMap(rows));
    }

    // ---------------------------------------------------------------- opponent

    /// <summary>
    /// THE ONE THAT MATTERS: the clock follows the culture it is HANDED — the launcher's
    /// language — and never Windows'. An English launcher on a Spanish Windows printed
    /// "7:09 p. m." because the card asked CurrentCulture.
    /// </summary>
    [Fact]
    public void TheHourFollowsTheCultureItIsGiven_NotTheOs()
    {
        var start = new DateTime(2026, 8, 29, 19, 9, 0);
        var end = new DateTime(2026, 8, 29, 19, 27, 0);
        var en = System.Globalization.CultureInfo.GetCultureInfo("en");
        var es = System.Globalization.CultureInfo.GetCultureInfo("es");

        var english = MatchHistoryView.FormatStart(start, end, en);
        Assert.Equal("7:09 PM", Norm(english));
        Assert.DoesNotContain("p. m.", english);

        Assert.Equal("19:09", MatchHistoryView.FormatStart(start, end, es));
    }

    /// <summary>Design 55k: the second line carries the hour the match started, never a span —
    /// a span is the duration the reference took off the card.</summary>
    [Fact]
    public void OnlyTheStartIsPrinted_AndTheEndStandsInWhenItIsAllThereIs()
    {
        var en = System.Globalization.CultureInfo.GetCultureInfo("en");
        var t = new DateTime(2026, 8, 29, 19, 9, 0);
        Assert.Equal("7:09 PM", Norm(MatchHistoryView.FormatStart(t, t.AddMinutes(18), en)));
        Assert.Equal("7:09 PM", Norm(MatchHistoryView.FormatStart(null, t, en)));
        Assert.Null(MatchHistoryView.FormatStart(null, null, en));
    }

    /// <summary>
    /// 55k's four reasons get the design's short lines; a reason it does not word keeps the
    /// end-of-match card's sentence, so the two surfaces never disagree.
    /// </summary>
    [Theory]
    [InlineData("teams_mismatch", 1.0, "MpHistReasonTeams")]
    [InlineData("not_competitive", 0.0, "MpHistReasonCasual")]
    [InlineData("new_account_short", 0.0, "MpHistReasonNewAccount")]
    [InlineData("no_decided_result", 0.5, "MpHistReasonNoResult")]
    [InlineData(null, 0.5, "MpHistReasonNoResult")]
    [InlineData("game_crashed", 1.0, "MpResultUnratedGameCrashed")]
    [InlineData("mod_not_ranked", 0.0, "MpResultUnratedMod")]
    public void TheUnratedReasonIsTheServers_InTheDesignsWords(string? reason, double result, string key)
    {
        var row = Row();
        row.Rated = false;
        row.UnratedReason = reason;
        row.Result = result;
        Assert.Equal(key, MatchHistoryView.UnratedReasonKey(row));
    }

    /// <summary>55k heads the two latest days HOY / AYER; anything older keeps its date.</summary>
    [Fact]
    public void TodayAndYesterdayAreNamed_OlderDaysKeepTheirDate()
    {
        var today = new DateTime(2026, 10, 3);
        Assert.Equal("MpHistoryDayToday", MatchHistoryView.RelativeDayKey(today, today.AddHours(23)));
        Assert.Equal("MpHistoryDayYesterday", MatchHistoryView.RelativeDayKey(today.AddDays(-1), today));
        Assert.Null(MatchHistoryView.RelativeDayKey(today.AddDays(-2), today));
        Assert.Null(MatchHistoryView.RelativeDayKey(today.AddDays(1), today));
    }

    /// <summary>A history card names one MATCH — "semifinal" — where the bracket names a round.</summary>
    [Theory]
    [InlineData(3, 3, "MpHistRoundFinal")]
    [InlineData(2, 3, "MpHistRoundSemi")]
    [InlineData(1, 3, "MpHistRoundQuarter")]
    [InlineData(1, 5, "MpHistRoundN")]
    [InlineData(2, null, "MpHistRoundN")]
    public void TheRoundIsNamedAsOneMatch(int round, int? total, string key)
        => Assert.Equal(key, MatchHistoryView.RoundKey(round, total));

    /// <summary>"· 40 %" only on a rated, discounted, non-tournament match.</summary>
    [Fact]
    public void ThePercentShowsOnlyWhereTheRuleApplied()
    {
        var farmed = Row();
        farmed.Rated = true;
        farmed.Result = 1;
        farmed.EloFactor = 0.4;
        Assert.Equal(0.4, MatchHistoryView.FarmFactorShown(farmed));

        farmed.EloFactor = 1;
        Assert.Null(MatchHistoryView.FarmFactorShown(farmed));

        farmed.EloFactor = 0.4;
        farmed.Tournament = new MatchTournamentRef { Id = "t", Name = "Copa", Round = 2 };
        Assert.Null(MatchHistoryView.FarmFactorShown(farmed));

        farmed.Tournament = null;
        farmed.Rated = false;
        Assert.Null(MatchHistoryView.FarmFactorShown(farmed));
    }

    /// <summary>ICU separates "PM" with a narrow no-break space; the test is about the culture, not the glyph.</summary>
    private static string? Norm(string? s) => s?.Replace(' ', ' ').Replace(' ', ' ');
}
