using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>One of the last matches, as a small square: won or lost, and whether the streak still holds it.</summary>
public sealed record StreakPip(bool Won, bool Inside);

/// <summary>The "current streak" cell of the profile (design 140).</summary>
/// <param name="Count">The wins in a row; 0 when there is none going on.</param>
/// <param name="Note">Since when, or what ended the last one; null when neither is known.</param>
public sealed record StreakNow(int Count, IReadOnlyList<StreakPip> Pips, string? Note);

public static class ProfileStreakView
{
    public const int Pips = 8;

    /// <param name="rows">The history, newest first.</param>
    public static StreakNow For(LadderStanding ladder, IReadOnlyList<MatchHistoryRow>? rows, bool team)
    {
        int streak = Math.Max(0, ladder.StreakCurrent);
        var rated = (rows ?? Array.Empty<MatchHistoryRow>())
            .Where(r => MatchHistoryView.IsRated(r) && ProfileHistoryView.IsTeams(r) == team
                        && MatchOutcomeView.Classify(r.Result) != MatchVerdict.NoResult)
            .ToList();
        var last = rated.Take(Pips).ToList();
        var pips = last.Select((r, i) => new StreakPip(MatchOutcomeView.Classify(r.Result) == MatchVerdict.Win, i < streak))
            .Reverse().ToList();
        return new StreakNow(streak, pips, Note(ladder, rated, streak));
    }

    private static string? Note(LadderStanding ladder, List<MatchHistoryRow> rated, int streak)
    {
        static string? Day(MatchHistoryRow? row)
            => MatchHistoryView.ParseLocal(row?.EndedAt) is { } at ? ShortDate.Format(at) : null;

        if (streak > 0)
        {
            // Its first match can be further back than the history reaches: then no date is claimed.
            var from = rated.Count >= streak ? Day(rated[streak - 1]) : null;
            string unit = streak == 1 ? "MpProfileStreakWinOne" : "MpProfileStreakWinMany";
            return from == null ? Strings.Get(unit) : Strings.Format(unit + "Since", from);
        }
        if (StreakView.ExpiredOn(ladder.StreakEndedAt) is { } ended)
            return Strings.Format("MpProfileStreakExpired", ShortDate.Format(ended));
        return rated.Count > 0 && MatchOutcomeView.Classify(rated[0].Result) == MatchVerdict.Loss && Day(rated[0]) is { } lost
            ? Strings.Format("MpProfileStreakCut", lost) : null;
    }
}
