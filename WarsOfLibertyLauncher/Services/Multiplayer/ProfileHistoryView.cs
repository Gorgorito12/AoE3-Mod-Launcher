using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>The chips over the History (design 153). A match is in "all" and in one of the others, or in none
/// of them when nobody knows what kind of room it was.</summary>
public enum HistoryKind
{
    All,

    /// <summary>A competitive 1v1 outside a tournament, whether or not it ended up counting.</summary>
    Solo,

    /// <summary>The same, by teams.</summary>
    Teams,

    Cup,
    Casual,

    /// <summary>Stored before the kind of room was. No chip: only under "all".</summary>
    Unknown,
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

/// <summary>What some matches did to a player's two ratings. Two ladders, so they are never added up; null
/// where none of the matches moved that one, or the move is not to be seen.</summary>
public readonly record struct HistoryMoves(int? Solo, int? Team)
{
    /// <summary>"+19 ELO", or "+19 in 1v1, +8 in teams" when both moved. Empty when neither did.</summary>
    public string Words => (Solo, Team) switch
    {
        ({ } solo, { } team) => Strings.Format("MpHistoryMovesBoth", RatingDisplay.FormatDelta(solo), RatingDisplay.FormatDelta(team)),
        (null, null) => "",
        var one => Strings.Format("MpHistoryMoves", RatingDisplay.FormatDelta(one.Solo ?? one.Team)),
    };

    public bool Down => (Solo ?? 0) + (Team ?? 0) < 0;
}

/// <summary>A stretch of the History: today, yesterday, or a month.</summary>
/// <param name="Wins">Of the whole stretch, also when only part of it is on screen.</param>
public sealed record HistoryStretch(string Title, int Wins, int Losses, HistoryMoves Moves, IReadOnlyList<MatchHistoryRow> Rows)
{
    public string Tally => Strings.Format("MpHistoryTally",
        Strings.Format(Wins == 1 ? "MpHistoryTallyWin" : "MpHistoryTallyWins", Wins),
        Strings.Format(Losses == 1 ? "MpHistoryTallyLoss" : "MpHistoryTallyLosses", Losses));
}

/// <summary>The strip over the list: the matches the filters leave, in four figures.</summary>
/// <param name="Percent">Null under the launcher's own minimum of decided matches for a rate.</param>
/// <param name="Elo">"+134", or null when there is no change to add up; <paramref name="EloNote"/> says of
/// which ladder, or why not.</param>
/// <param name="Minutes">The average; null when no match kept how long it was.</param>
public sealed record HistorySummary(int Wins, int Losses, int? Percent, int? Elo, string EloNote, int? Minutes,
    string? Map, int MapMatches);

public enum HistoryWorthTone
{
    Gain,
    Loss,

    /// <summary>Nothing happened, and that is no news.</summary>
    Quiet,

    /// <summary>It did not go as usual: it did not count, or it is still being placed.</summary>
    Amber,
}

/// <summary>What a match did to the rating: the figure, and under it from where to where, or why there is
/// none.</summary>
/// <param name="Digits">The figure is a number, and lines up with the others.</param>
/// <param name="Tip">The whole explanation, where the two lines are short for it.</param>
public sealed record HistoryWorth(string Figure, string Note, HistoryWorthTone Tone, bool Digits, string? Tip = null);

/// <summary>The rank a rival had when the match started, by the ELO they brought to it.</summary>
public readonly record struct HistoryRivalRank(RankAge Age, int Elo);

public static class ProfileHistoryView
{
    /// <summary>How many matches the page opens with, and how many more each press brings.</summary>
    public const int Page = 12;

    /// <summary>The kinds with a chip, in its order.</summary>
    public static readonly IReadOnlyList<HistoryKind> Chips = new[]
        { HistoryKind.All, HistoryKind.Solo, HistoryKind.Teams, HistoryKind.Cup, HistoryKind.Casual };

    /// <summary>
    /// By teams. A match that counted says so itself, and with no word on it it is a 1v1 (the two ladders are
    /// never mixed); one that did not may say nothing, and then it is how many played.
    /// </summary>
    public static bool IsTeams(MatchHistoryRow row)
        => string.Equals(row.RatingMode, "team", StringComparison.OrdinalIgnoreCase)
           || (!MatchHistoryView.IsRated(row) && Math.Max(row.Participants?.Count ?? 0, row.PlayerCount) > 2);

    public static HistoryKind KindOf(MatchHistoryRow row)
    {
        if (row.Tournament != null) return HistoryKind.Cup;
        if (row.Rated != true && (row.Competitive == false || row.UnratedReason == "not_competitive")) return HistoryKind.Casual;
        if (row.Competitive != true && !MatchHistoryView.IsRated(row)) return HistoryKind.Unknown;
        return IsTeams(row) ? HistoryKind.Teams : HistoryKind.Solo;
    }

    /// <summary>It moved the rating of who played it.</summary>
    public static bool Counted(MatchHistoryRow row)
        => MatchHistoryView.IsRated(row) && KindOf(row) != HistoryKind.Casual;

    /// <summary>"Competitive · 1v1", "Casual · 2v2", "Tournament · 1v1"; what is not known is left out.</summary>
    public static string KindText(MatchHistoryRow row)
    {
        string? word = KindOf(row) switch
        {
            HistoryKind.Cup => Strings.Get("MpHistoryKindCupOne"),
            HistoryKind.Casual => Strings.Get("MpHistoryKindCasualOne"),
            HistoryKind.Unknown => null,
            _ => Strings.Get("MpHistoryKindRankedOne"),
        };
        return string.Join(" · ", new[] { word, FormatOf(row) }.Where(p => !string.IsNullOrEmpty(p)));
    }

    public static string? FormatOf(MatchHistoryRow row)
        => MatchParticipantsView.FormatOf(MatchParticipantsView.Build(row.Participants, null));

    /// <summary>The players of the other side: everybody else when there were no teams.</summary>
    public static IReadOnlyList<MatchHistoryParticipant> RivalsOf(MatchHistoryRow row, string? meId)
    {
        var all = row.Participants ?? new List<MatchHistoryParticipant>();
        var me = all.FirstOrDefault(p => string.Equals(p.UserId, meId, StringComparison.Ordinal));
        if (me == null) return all;
        bool teams = BySides(all);
        return all.Where(p => !ReferenceEquals(p, me) && (!teams || p.Team != me.Team)).ToList();
    }

    /// <summary>Who played beside the player. Nobody when the sides were not stored.</summary>
    public static IReadOnlyList<MatchHistoryParticipant> AlliesOf(MatchHistoryRow row, string? meId)
    {
        var all = row.Participants ?? new List<MatchHistoryParticipant>();
        var me = all.FirstOrDefault(p => string.Equals(p.UserId, meId, StringComparison.Ordinal));
        return me == null || !BySides(all) ? Array.Empty<MatchHistoryParticipant>()
            : all.Where(p => !ReferenceEquals(p, me) && p.Team == me.Team).ToList();
    }

    private static bool BySides(IReadOnlyList<MatchHistoryParticipant> all)
        => all.Count > 2 && all.Select(p => p.Team).Distinct().Count() > 1;

    /// <param name="search">Every word of it has to be in the match: a player, a civilization, the map or the
    /// tournament. Accents and capitals do not count.</param>
    public static IReadOnlyList<MatchHistoryRow> Filter(IReadOnlyList<MatchHistoryRow>? rows, HistoryKind kind,
        HistoryPick? pick, string? meId, string? search = null)
    {
        var wanted = RoomSearchFilter.Normalize(search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (rows ?? Array.Empty<MatchHistoryRow>())
            .Where(r => (kind == HistoryKind.All || KindOf(r) == kind) && Picked(r, pick, meId) && Says(r, wanted, meId))
            .OrderByDescending(When).ToList();
    }

    private static bool Says(MatchHistoryRow row, string[] wanted, string? meId)
    {
        if (wanted.Length == 0) return true;
        var others = (row.Participants ?? new List<MatchHistoryParticipant>()).Where(p => !string.Equals(p.UserId, meId, StringComparison.Ordinal));
        string all = RoomSearchFilter.Normalize(string.Join('\n', others.SelectMany(p => new[] { p.DisplayName, p.DiscordUsername, p.Civ })
            .Append(row.Civ).Append(LocalMatchView.PrettyMap(row.MapName)).Append(row.Tournament?.Name)));
        return wanted.All(word => all.Contains(word, StringComparison.Ordinal));
    }

    private static bool Picked(MatchHistoryRow row, HistoryPick? pick, string? meId) => pick?.Kind switch
    {
        null => true,
        HistoryPickKind.Civ => SameCiv(row.Civ, pick.Key),
        HistoryPickKind.Rival => RivalsOf(row, meId).Any(p => string.Equals(p.UserId, pick.Key, StringComparison.Ordinal)),
        _ => RivalsOf(row, meId).Any(p => SameCiv(p.Civ, pick.Key)),
    };

    private static bool SameCiv(string? a, string b)
        => string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- the figures

    /// <summary>The points a match gave or took, when it says so. Those of a placement are not counted: the
    /// rating it builds is not one yet.</summary>
    private static int? MoveOf(MatchHistoryRow row)
        => Counted(row) && row.PlacementIndex == null ? MatchOutcomeView.Delta(row.RatingBefore, row.RatingAfter) : null;

    private static HistoryMoves MovesOf(IEnumerable<MatchHistoryRow> rows)
    {
        int? solo = null, team = null;
        foreach (var row in rows)
        {
            if (MoveOf(row) is not { } points) continue;
            if (IsTeams(row)) team = (team ?? 0) + points;
            else solo = (solo ?? 0) + points;
        }
        return new HistoryMoves(solo, team);
    }

    /// <param name="hidden">The player keeps their rating private and this is not their own page.</param>
    public static HistorySummary? SummaryOf(IReadOnlyList<MatchHistoryRow> rows, string? meId, bool hidden)
    {
        if (rows.Count == 0) return null;
        int wins = rows.Count(r => MatchOutcomeView.Classify(r.Result) == MatchVerdict.Win);
        int losses = rows.Count(r => MatchOutcomeView.Classify(r.Result) == MatchVerdict.Loss);
        var moves = MovesOf(rows);
        string note = hidden ? "MpHistoryEloHidden"
            : moves.Solo != null ? "MpHistoryEloSolo"
            : moves.Team != null ? "MpHistoryEloTeams"
            : rows.All(r => KindOf(r) == HistoryKind.Casual) ? "MpHistoryEloNone"
            : rows.Any(r => Counted(r) && Placing(r, meId)) ? "MpHistoryEloPlacing"
            : "MpHistoryEloUnread";
        var lengths = rows.Where(r => r.DurationSeconds >= 60).Select(r => r.DurationSeconds / 60.0).ToList();
        var (map, matches) = MatchHistoryView.TopMap(rows);
        return new HistorySummary(wins, losses, PlayerStanding.PublishableWinPercent(wins, losses),
            hidden ? null : moves.Solo ?? moves.Team, Strings.Get(note),
            lengths.Count > 0 ? (int)Math.Round(lengths.Average()) : null, map == null ? null : LocalMatchView.PrettyMap(map), matches);
    }

    private static bool Placing(MatchHistoryRow row, string? meId)
        => row.PlacementIndex != null || Me(row, meId)?.InPlacement == true;

    private static MatchHistoryParticipant? Me(MatchHistoryRow row, string? meId)
        => row.Participants?.FirstOrDefault(p => string.Equals(p.UserId, meId, StringComparison.Ordinal));

    /// <param name="required">How many matches the placement of a ladder takes; true = teams.</param>
    public static HistoryWorth WorthOf(MatchHistoryRow row, string? meId, Func<bool, int> required)
    {
        string reason = Strings.Get(MatchHistoryView.UnratedReasonKey(row));
        if (KindOf(row) == HistoryKind.Casual)
            return new HistoryWorth(Strings.Get("MpHistoryNoElo"), Strings.Get("MpHistoryNoEloNote"), HistoryWorthTone.Quiet, false, reason);
        if (!MatchHistoryView.IsRated(row))
            return new HistoryWorth(Strings.Get("MpHistoryNotCounted"), ShortReason(row), HistoryWorthTone.Amber, false, reason);

        HistoryWorth InPlacement(int? played, int all, string tip) => new(RatingDisplay.PlacementLabel(played, all, shortForm: true),
            Strings.Get("MpHistoryPlacing"), HistoryWorthTone.Amber, true, tip);
        int? delta = MatchOutcomeView.Delta(row.RatingBefore, row.RatingAfter);
        if (row.PlacementIndex is { } index)
        {
            int all = required(IsTeams(row));
            return InPlacement(index, all, Strings.Format("MpHistoryPlacingTip", index, all));
        }
        if (delta == null)
            return Me(row, meId) is { InPlacement: true } me
                ? InPlacement(me.PlacementPlayed, me.PlacementRequired ?? 0, "")
                : new HistoryWorth(Strings.Get("MpDash"), "", HistoryWorthTone.Quiet, true);
        return new HistoryWorth(RatingDisplay.FormatDelta(delta)!, MoveText(row) ?? "",
            delta >= 0 ? HistoryWorthTone.Gain : HistoryWorthTone.Loss, true);
    }

    /// <summary>In two or three words why a competitive match did not count, for the ones that have them; the
    /// open match has the whole sentence of every one.</summary>
    private static string ShortReason(MatchHistoryRow row) => MatchHistoryView.UnratedReasonKey(row) switch
    {
        "MpHistReasonNoResult" => Strings.Get("MpHistoryEloUnread"),
        "MpHistReasonTeams" => Strings.Get("MpHistoryShortTeams"),
        "MpHistReasonNewAccount" => Strings.Get("MpHistoryShortNewAccount"),
        _ => "",
    };

    /// <summary>"1593 → 1612", or null for a match that moved nobody's rating.</summary>
    public static string? MoveText(MatchHistoryRow row)
        => MatchHistoryView.IsRated(row) && row.RatingBefore is { } before && row.RatingAfter is { } after
            ? Strings.Format("MpHistoryRatingMove", (int)Math.Round(before), (int)Math.Round(after)) : null;

    /// <summary>
    /// The rank of the rival in a 1v1, by the ELO they came with. Null for one still being placed, one who
    /// keeps it private and a match that did not count: the server sends no number, and none is worked out.
    /// </summary>
    public static HistoryRivalRank? RivalRank(MatchHistoryRow row, string? meId)
        => RivalsOf(row, meId) is { Count: 1 } rivals && !IsTeams(row) && Me(row, meId) != null
           && rivals[0] is { InPlacement: not true, RatingBefore: { } before }
            ? new HistoryRivalRank(RankAges.ForElo(before), (int)Math.Round(before)) : null;

    // ---------------------------------------------------------------- when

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
            Losses: g.Count(r => MatchOutcomeView.Classify(r.Result) == MatchVerdict.Loss),
            Moves: MovesOf(g)));
        return filtered.Take(take).GroupBy(Title)
            .Select(g => new HistoryStretch(g.Key, whole[g.Key].Wins, whole[g.Key].Losses, whole[g.Key].Moves, g.ToList())).ToList();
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

    /// <summary>"today" over "21:17", "26 Oct" over "23:48". Never the year: the heading of its stretch says
    /// it. Both empty when the date cannot be read.</summary>
    public static (string Day, string Hour) WhenLines(MatchHistoryRow row, DateTime today)
    {
        var when = When(row);
        if (when == DateTime.MinValue) return ("", "");
        string day = (today.Date - when.Date).Days switch
        {
            0 => Strings.Get("MpHistoryDayShortToday"),
            1 => Strings.Get("MpHistoryDayShortYesterday"),
            _ => ShortDate.Format(when, when, Strings.Language),
        };
        return (day, when.ToString("t", Strings.Culture));
    }

    // ---------------------------------------------------------------- who

    /// <summary>"Against Kaiser", "Against Kaiser and Siux", or how many played when nobody is named.</summary>
    public static string Versus(MatchHistoryRow row, string? meId)
        => RivalNames(row, meId) is { Length: > 0 } names ? Strings.Format("MpHistoryVersus", names) : Nobody(row);

    /// <summary>"Kaiser", "Kaiser and Siux", or how many played when nobody is named.</summary>
    public static string Rivals(MatchHistoryRow row, string? meId)
        => RivalNames(row, meId) is { Length: > 0 } names ? names : Nobody(row);

    /// <summary>What goes after the kind: the tournament and its round, or who played beside the player.</summary>
    public static string Beside(MatchHistoryRow row, string? meId)
    {
        if (row.Tournament != null)
        {
            var (name, round) = MatchModeView.TournamentParts(row.Tournament, (key, n) => Strings.Format(key, n));
            return string.Join(", ", new[] { name, round }.Where(p => !string.IsNullOrEmpty(p)));
        }
        string allies = Names(AlliesOf(row, meId));
        return allies.Length > 0 ? Strings.Format("MpHistoryBeside", allies) : "";
    }

    private static string RivalNames(MatchHistoryRow row, string? meId) => Names(RivalsOf(row, meId));

    private static string Names(IEnumerable<MatchHistoryParticipant> players)
        => NameList.Join(players.Select(NameOf).Where(n => n.Length > 0));

    private static string Nobody(MatchHistoryRow row)
        => row.PlayerCount > 0 ? Strings.Format("MpHistoryPlayers", row.PlayerCount) : Strings.Get("MpHistoryNoNames");

    /// <summary>The civilizations of one side, the player's first. Empty where a recording did not say.</summary>
    public static IReadOnlyList<string> CivsOf(MatchHistoryRow row, string? meId, bool mine)
        => (mine ? AlliesOf(row, meId).Select(p => p.Civ).Prepend(row.Civ) : RivalsOf(row, meId).Select(p => p.Civ))
            .Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).ToList();

    public static string NameOf(MatchHistoryParticipant p)
        => !string.IsNullOrWhiteSpace(p.DisplayName) ? p.DisplayName
            : !string.IsNullOrWhiteSpace(p.DiscordUsername) ? p.DiscordUsername : "";
}
