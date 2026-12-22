using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The two rules behind the community strip's ranking and peak-hours cards. Pure and
/// WPF-free, like its siblings, so the arithmetic that decides what the player is told
/// can be tested rather than buried in a control builder.
/// </summary>
public static class CommunityStatsView
{
    /// <summary>
    /// A community match reduced to what the strip draws: was it decided, and by whom.
    /// </summary>
    /// <param name="Decided">A clean 1v1 whose winner is known. Everything else is false.</param>
    /// <param name="Winner">The winner's name, or null when <paramref name="Decided"/> is false.</param>
    /// <param name="Loser">The loser's name, same rule.</param>
    /// <param name="WinnerCiv">The winner's civilization, or null. Formatted by the caller: this
    /// class stays free of the string table so its rules can be tested on their own.</param>
    /// <param name="LoserCiv">The loser's, same rule.</param>
    public sealed record CommunityMatchLine(
        bool Decided, string? Winner, string? Loser,
        string? WinnerCiv = null, string? LoserCiv = null)
    {
        /// <summary>
        /// Whether there is a matchup worth printing. <b>Both or neither</b> — one civilization
        /// alone would sit in a line of mod and map naming neither of the two players it belongs
        /// to, and the reader could not tell which.
        /// </summary>
        public bool HasMatchup => WinnerCiv != null && LoserCiv != null;
    }

    /// <summary>
    /// Who beat whom in this match — or nobody, which is the usual answer.
    ///
    /// <para><b>Only a two-player match with one winner and one loser is described.</b>
    /// Most stored matches carry 0.5 for everyone because the outcome could not be read,
    /// and past two players a single reported loser does not name a winner at all. In both
    /// cases the caller falls back to naming the mod and the map, which is what the card
    /// has always shown.</para>
    ///
    /// <para>Built on <see cref="MatchParticipantsView.Build"/> so the ordering and the
    /// 0.5 rule live in one place: this method never looks at a raw score itself.</para>
    /// </summary>
    public static CommunityMatchLine Describe(CommunityMatch? match)
    {
        var lines = MatchParticipantsView.Build(match?.Participants, null);
        if (lines.Count != 2) return new CommunityMatchLine(false, null, null);
        if (lines[0].Verdict != MatchVerdict.Win) return new CommunityMatchLine(false, null, null);
        if (lines[1].Verdict != MatchVerdict.Loss) return new CommunityMatchLine(false, null, null);
        return new CommunityMatchLine(
            true, lines[0].Name, lines[1].Name, lines[0].Civ, lines[1].Civ);
    }

    /// <summary>
    /// How many decided games the ladder demands, or null when the server did not say.
    ///
    /// <para>A backend older than the field deserializes it to 0, and "you get in with 0
    /// decided matches" is worse than saying nothing — it is both wrong and impossible.
    /// The empty-state note is shown only when there is a real number to put in it.</para>
    /// </summary>
    public static int? RequiredDecided(CommunityStats? stats)
        => stats is { MinDecided: > 0 } ? stats.MinDecided : null;

    /// <summary>
    /// The placement length on one ladder (rating v3: 10 rated matches in 1v1, 5 in teams), or 0
    /// when the server did not say — never a number written here, the same rule as
    /// <see cref="RequiredDecided"/>.
    /// </summary>
    public static int PlacementRequiredFor(CommunityStats? stats, bool team)
        => stats?.PlacementRequired is { } p ? Math.Max(0, team ? p.Team : p.Default) : 0;

    /// <summary>
    /// The players still being placed on a ladder (design 55a), in the SERVER's order — most
    /// matches first, then by name — and never re-sorted here. Empty on an older backend.
    /// </summary>
    public static IReadOnlyList<PlacementRow> PlacementRows(CommunityStats? stats, bool team)
        => (team ? stats?.LeaderboardTeamPlacement : stats?.LeaderboardPlacement)
           ?? (IReadOnlyList<PlacementRow>)Array.Empty<PlacementRow>();

    /// <summary>How many players are in placement on a ladder: the server's total, else the
    /// length of the list it sent.</summary>
    public static int PlacementCount(CommunityStats? stats, bool team)
        => (team ? stats?.PlacementPlayersTeam : stats?.PlacementPlayers)
           ?? PlacementRows(stats, team).Count;

    /// <summary>
    /// The community's recent numbers, or null when this backend does not report them.
    ///
    /// <para>Null is not zero. A backend that predates the field tells us nothing, and
    /// drawing zeroes for it would report a dead community — the same refusal the rating
    /// makes about a rating it could not fetch. Genuine zeroes DO show: "0 matches in 30
    /// days" is a fact, and an unwelcome one is still worth knowing.</para>
    /// </summary>
    public static CommunityTotals? Totals(CommunityStats? stats) => stats?.Totals;

    /// <summary>
    /// The community's last matches, newest first as the server ordered them.
    ///
    /// <para>Never reordered here: the server sorts by when it RECORDED each match, which
    /// is the one timestamp a wrong clock on somebody's PC cannot move.</para>
    /// </summary>
    public static IReadOnlyList<CommunityMatch> RecentMatches(CommunityStats? stats)
        => stats?.RecentMatches ?? new List<CommunityMatch>();

    /// <summary>
    /// Fewest rooms in the window before a peak hour is worth naming.
    ///
    /// <para>The point of the threshold is that a histogram will always have a tallest
    /// bar. Over four rooms that bar means nothing, and drawing it under the words "peak
    /// hours" dresses noise up as a finding — the same refusal the rest of this code
    /// makes about an unknown rating or an unread result. Below the line the card is not
    /// shown at all.</para>
    /// </summary>
    public const int MinSampleRooms = 20;

    /// <summary>
    /// Shift a server histogram into the viewer's own day.
    ///
    /// <para>The server counts in UTC — it has no idea where any given player lives — and
    /// says so in the payload. Here is where that becomes a local hour, because this is
    /// the only side that knows the answer. Without the shift a Latin American player is
    /// told the community peaks four to six hours away from when it actually does.</para>
    ///
    /// <para>Whole hours only. Offsets like India's +5:30 land on the nearest hour, which
    /// is a half-bucket error on a chart whose buckets are an hour wide; every offset in
    /// the Americas is whole.</para>
    /// </summary>
    public static int[] ToLocalHours(IReadOnlyList<int> utcCounts, TimeSpan offset)
    {
        var local = new int[24];
        if (utcCounts == null) return local;

        var shift = (int)Math.Round(offset.TotalHours);
        for (var h = 0; h < 24 && h < utcCounts.Count; h++)
        {
            // (h + shift) can go negative, and C# % keeps the sign — so a player west of
            // UTC would index outside the array. The extra + 24 is what stops that.
            var target = ((h + shift) % 24 + 24) % 24;
            local[target] += utcCounts[h];
        }
        return local;
    }

    /// <summary>
    /// How many hours the card names at once.
    ///
    /// <para><b>Three, and it used to be one — which was reporting a coin toss as a finding.</b>
    /// Measured on the real histogram (119 rooms over 30 days): the tallest bar was 11 rooms and
    /// it was TIED between two hours four apart, so the card picked whichever the loop reached
    /// first and stated it as the answer. Over the same data the busiest three-hour window wins
    /// 25 to 23, which is a margin rather than a tie.</para>
    ///
    /// <para>It is also what the card's own heading has always promised — "peak hourS" — and it
    /// is the same reasoning as <see cref="MinSampleRooms"/> one step further in: a histogram
    /// this thin, 119 rooms across 24 buckets, cannot support a claim about one particular
    /// hour.</para>
    /// </summary>
    public const int PeakWindowHours = 3;

    /// <summary>
    /// The start of the busiest <see cref="PeakWindowHours"/>-hour stretch of the viewer's day,
    /// or null when there is not enough to go on.
    ///
    /// <para>Null on too small a sample, on an empty histogram, and on a null payload — all
    /// three mean the same thing to the caller, which is "don't show the card".</para>
    ///
    /// <para><b>The window wraps midnight</b>, and that is not a detail: a community that plays
    /// from 23:00 to 01:00 has its whole peak split across the ends of the array, and a window
    /// that stopped at 23 would never find it.</para>
    ///
    /// <para><b>Ties between OVERLAPPING windows are still possible and still resolved by taking
    /// the earliest — deliberately.</b> On the measured data 10–13 and 11–14 both total 25. That
    /// is not the defect this replaced: both contain the same busy hour, so either answer names
    /// the right stretch of the day. What was wrong before was a tie between two hours FOUR
    /// APART, where the two answers pointed at genuinely different times.</para>
    /// </summary>
    public static int? PeakWindow(int[]? localCounts, int total)
    {
        if (localCounts == null || localCounts.Length == 0) return null;
        if (total < MinSampleRooms) return null;

        var best = -1;
        var bestCount = 0;
        for (var h = 0; h < localCounts.Length; h++)
        {
            var sum = 0;
            for (var i = 0; i < PeakWindowHours; i++)
                sum += localCounts[(h + i) % localCounts.Length];

            if (sum > bestCount) { bestCount = sum; best = h; }
        }
        return bestCount > 0 ? best : null;
    }

    /// <summary>
    /// The ladder rows worth drawing, in the order the server gave them.
    ///
    /// <para>Deliberately does NOT renumber. The rank is decided by the query that
    /// produced the list, and a client that recomputed it after dropping a row would
    /// report the fourth player as the third — a table that quietly disagrees with itself
    /// between two people looking at it.</para>
    /// </summary>
    /// <summary>
    /// The TEAM ladder's rows, or null when this backend has none.
    ///
    /// <para>Null and empty mean different things and the caller needs both: null is an older
    /// server that never had a team ladder, empty is one that has it and nobody has qualified
    /// yet. The first hides the selector; the second explains itself, like the 1v1 table
    /// does through <see cref="RequiredDecided"/>.</para>
    /// </summary>
    public static IReadOnlyList<LeaderboardRow>? TeamRows(CommunityStats? stats)
        => stats?.LeaderboardTeam;

    public static IReadOnlyList<LeaderboardRow> Rows(CommunityStats? stats)
        => stats?.Leaderboard ?? new List<LeaderboardRow>();

    /// <summary>
    /// Whether the table draws its PEAK column: true when the server sent a peak for at least one
    /// row of the ladder on screen.
    ///
    /// <para>False for a server older than <c>rating_peak</c> — every row reads null — and then the
    /// column is not drawn at all rather than filled with dashes or with a number nobody earned.
    /// A row with no peak inside a table that has the column is a dash (placement not finished).</para>
    ///
    /// <para>Not called <c>ShowsPeak</c>: in this class "peak" is the busiest hours of the day.</para>
    /// </summary>
    public static bool ShowsRatingPeak(IReadOnlyList<LeaderboardRow>? rows)
        => rows != null && rows.Any(r => r?.RatingPeak != null);

    /// <summary>
    /// How many players are on a ladder in total, or 0 when the server did not say.
    ///
    /// <para><b>Not the length of the list.</b> The lists are capped at the server's page
    /// size, so the day the league passes it, counting the rows would quietly start reporting
    /// the page as the size of the community — and it would report it inside a sentence
    /// ("rank 7 of 18") that reads as a fact about the league.</para>
    ///
    /// <para>0 means an older backend, and the caller's job is then to say the rank alone
    /// rather than invent a denominator — the same refusal the rest of this class makes about
    /// a figure the server did not send.</para>
    /// </summary>
    /// <summary>Placed players the server hides for inactivity, and its days; null when it lists them.</summary>
    public static (int Hidden, int Days)? InactiveHidden(CommunityStats? stats, bool team)
    {
        var n = team ? stats?.InactiveHiddenTeam : stats?.InactiveHidden;
        var d = team ? stats?.InactiveDaysTeam : stats?.InactiveDays;
        return n is int hidden && d is int days ? (hidden, days) : null;
    }

    /// <summary>A player's ELO as the loaded table has it, for a payload that names his place but not
    /// his number; null when he is not on the page.</summary>
    public static double? RatingOf(CommunityStats? stats, bool team, string? userId)
        => HighlightsMosaic.RowOf(userId, team ? TeamRows(stats) : Rows(stats))?.Rating;

    public static int RankedPlayers(CommunityStats? stats, bool team)
    {
        var total = team ? stats?.RankedPlayersTeam : stats?.RankedPlayers;
        return total is > 0 ? total.Value : 0;
    }
}
