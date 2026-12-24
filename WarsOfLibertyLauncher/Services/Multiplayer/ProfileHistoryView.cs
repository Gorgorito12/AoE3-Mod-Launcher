using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>The chips over the History (design 140). Every match is in "all" and in exactly one of the
/// other three, so their counts add up.</summary>
public enum HistoryKind
{
    All,
    Solo,
    Teams,
    Uncounted,
}

public enum HistoryPickKind
{
    /// <summary>Matches against one player.</summary>
    Rival,

    /// <summary>Matches played with one civilization.</summary>
    Civ,

    /// <summary>Matches against one civilization.</summary>
    RivalCiv,
}

/// <summary>What a click on a rival or a civilization asks the History for.</summary>
/// <param name="Key">The player's id, or the civilization as the server wrote it.</param>
/// <param name="Name">What the chip says.</param>
public sealed record HistoryPick(HistoryPickKind Kind, string Key, string Name)
{
    public string Label => Strings.Format(Kind == HistoryPickKind.Civ ? "MpHistoryPickWith" : "MpHistoryPickAgainst", Name);
}

/// <summary>A stretch of the History: today, yesterday, or a month.</summary>
/// <param name="Wins">Of the whole stretch, also when only part of it is on screen.</param>
public sealed record HistoryStretch(string Title, int Wins, int Losses, IReadOnlyList<MatchHistoryRow> Rows)
{
    public string Tally => Strings.Format("MpHistoryTally",
        Strings.Format(Wins == 1 ? "MpHistoryTallyWin" : "MpHistoryTallyWins", Wins),
        Strings.Format(Losses == 1 ? "MpHistoryTallyLoss" : "MpHistoryTallyLosses", Losses));
}

public static class ProfileHistoryView
{
    /// <summary>How many matches the page opens with, and how many more each press brings.</summary>
    public const int Page = 12;

    public static bool IsTeams(MatchHistoryRow row)
        => string.Equals(row.RatingMode, "team", StringComparison.OrdinalIgnoreCase);

    public static HistoryKind KindOf(MatchHistoryRow row)
        => !MatchHistoryView.IsRated(row) ? HistoryKind.Uncounted
            : IsTeams(row) ? HistoryKind.Teams : HistoryKind.Solo;

    /// <summary>The players of the other side: everybody else when there were no teams.</summary>
    public static IReadOnlyList<MatchHistoryParticipant> RivalsOf(MatchHistoryRow row, string? meId)
    {
        var all = row.Participants ?? new List<MatchHistoryParticipant>();
        var me = all.FirstOrDefault(p => string.Equals(p.UserId, meId, StringComparison.Ordinal));
        if (me == null) return all;
        bool teams = all.Count > 2 && all.Select(p => p.Team).Distinct().Count() > 1;
        return all.Where(p => !ReferenceEquals(p, me) && (!teams || p.Team != me.Team)).ToList();
    }

    public static IReadOnlyList<MatchHistoryRow> Filter(IReadOnlyList<MatchHistoryRow>? rows, HistoryKind kind,
        HistoryPick? pick, string? meId)
        => (rows ?? Array.Empty<MatchHistoryRow>())
            .Where(r => (kind == HistoryKind.All || KindOf(r) == kind) && Picked(r, pick, meId))
            .OrderByDescending(When).ToList();

    private static bool Picked(MatchHistoryRow row, HistoryPick? pick, string? meId) => pick?.Kind switch
    {
        null => true,
        HistoryPickKind.Civ => SameCiv(row.Civ, pick.Key),
        HistoryPickKind.Rival => RivalsOf(row, meId).Any(p => string.Equals(p.UserId, pick.Key, StringComparison.Ordinal)),
        _ => RivalsOf(row, meId).Any(p => SameCiv(p.Civ, pick.Key)),
    };

    private static bool SameCiv(string? a, string b)
        => string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The first <paramref name="take"/> matches in their stretches, newest first. A match whose
    /// date cannot be read is not dropped: it goes last, under a heading that says so.</summary>
    public static IReadOnlyList<HistoryStretch> Stretches(IReadOnlyList<MatchHistoryRow> filtered, int take, DateTime today)
    {
        string Title(MatchHistoryRow row)
        {
            var when = When(row);
            if (when == DateTime.MinValue) return Strings.Get("MpHistoryNoDate");
            if (when.Date == today.Date) return Strings.Get("MpHistoryToday");
            if (when.Date == today.Date.AddDays(-1)) return Strings.Get("MpHistoryYesterday");
            string month = when.ToString(when.Year == today.Year ? "MMMM" : "MMMM yyyy", Strings.Culture);
            return char.ToUpper(month[0], Strings.Culture) + month[1..];
        }

        var whole = filtered.GroupBy(Title).ToDictionary(g => g.Key, g => (
            Wins: g.Count(r => MatchOutcomeView.Classify(r.Result) == MatchVerdict.Win),
            Losses: g.Count(r => MatchOutcomeView.Classify(r.Result) == MatchVerdict.Loss)));
        return filtered.Take(take).GroupBy(Title)
            .Select(g => new HistoryStretch(g.Key, whole[g.Key].Wins, whole[g.Key].Losses, g.ToList())).ToList();
    }

    private static DateTime When(MatchHistoryRow row)
        => MatchHistoryView.ParseLocal(row.StartedAt) ?? MatchHistoryView.ParseLocal(row.EndedAt) ?? DateTime.MinValue;

    /// <summary>"today, 21:17", "yesterday, 19:40", then "26 Oct". Empty when the date cannot be read.</summary>
    public static string WhenText(MatchHistoryRow row, DateTime today)
    {
        var when = When(row);
        if (when == DateTime.MinValue) return "";
        int days = (today.Date - when.Date).Days;
        return days is 0 or 1
            ? Strings.Format(days == 0 ? "MpHistoryWhenToday" : "MpHistoryWhenYesterday", when.ToString("t", Strings.Culture))
            : ShortDate.Format(when);
    }

    /// <summary>"Against Kaiser", "Against Kaiser and Siux", or how many played when nobody is named.</summary>
    public static string Versus(MatchHistoryRow row, string? meId)
    {
        var names = RivalsOf(row, meId).Select(NameOf).Where(n => n.Length > 0).ToList();
        if (names.Count > 0) return Strings.Format("MpHistoryVersus", NameList.Join(names));
        return row.PlayerCount > 0 ? Strings.Format("MpHistoryPlayers", row.PlayerCount) : Strings.Get("MpHistoryNoNames");
    }

    public static string NameOf(MatchHistoryParticipant p)
        => !string.IsNullOrWhiteSpace(p.DisplayName) ? p.DisplayName
            : !string.IsNullOrWhiteSpace(p.DiscordUsername) ? p.DiscordUsername : "";
}
