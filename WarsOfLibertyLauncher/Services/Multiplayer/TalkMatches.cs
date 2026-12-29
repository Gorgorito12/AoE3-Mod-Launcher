using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>A match of the two, as their conversation says it (design 168): "<b>You won</b> against
/// Malinche +9". It is no message: nobody wrote it, it is never unread and cannot be answered.</summary>
/// <param name="Won">Null when nobody won, or when it is not known.</param>
/// <param name="Lead">The word in colour; empty when nobody won.</param>
/// <param name="Rest">What follows it.</param>
/// <param name="Delta">What it moved of the player's own rating; empty when it moved nothing they are told.</param>
internal sealed record TalkMatch(MatchHistoryRow Row, DateTime At, bool? Won, string Lead, string Rest, string Delta, string Under);

/// <summary>One line of a conversation: a message, or a match between two of them.</summary>
/// <param name="Day">The day it opens, when it is the first of it.</param>
internal readonly record struct TalkLine(DateTime? Day, MessageRow? Said, TalkMatch? Match);

/// <summary>
/// The matches of two friends between their messages, made of the player's own history, which the
/// launcher already has: nothing is stored or sent for them. Pure.
/// </summary>
internal static class TalkMatches
{
    /// <summary>As long as the messages last.</summary>
    internal static readonly TimeSpan Kept = TimeSpan.FromDays(30);

    /// <summary>"Rematch" is offered for this long after it ended.</summary>
    internal static readonly TimeSpan RematchFor = TimeSpan.FromHours(1);

    /// <summary>The oldest first.</summary>
    internal static List<TalkMatch> For(IReadOnlyList<MatchHistoryRow>? history, string? me, string friend, string name, DateTime now)
        => (VersusView.For(history, me, friend, int.MaxValue)?.Recent ?? Array.Empty<VersusView.Meeting>())
            .Select(m => Of(m.Match, me!, friend, name)).Where(m => m != null && now - m.At <= Kept).Select(m => m!).OrderBy(m => m.At).ToList();

    private static TalkMatch? Of(MatchHistoryRow row, string me, string friend, string name)
    {
        if (MatchHistoryView.ParseLocal(row.EndedAt) is not { } at) return null;
        var self = row.Participants.First(p => p.UserId == me);
        var other = row.Participants.First(p => p.UserId == friend);
        var together = self.Team != 0 && self.Team == other.Team && row.Participants.Count > 2;
        bool? won = self.Result >= .999 ? true : self.Result <= .001 ? false : null;
        var (lead, rest) = won switch
        {
            null => ("", Strings.Format("FrTalkNoWinner", name)),
            true => together ? (Strings.Get("FrTalkWeWon"), " " + Strings.Get("FrTalkTogether")) : (Strings.Get("MpProfileVersusYouWon"), " " + Strings.Format("FrTalkWonTo", name)),
            false => together ? (Strings.Get("FrTalkWeLost"), " " + Strings.Get("FrTalkTogether")) : (Strings.Get("MpProfileVersusYouLost"), " " + Strings.Format("FrTalkLostTo", name)),
        };
        // What a placement match moved is never shown, not even to its owner: the rating is not one yet.
        var delta = won != null && ProfileHistoryView.Counted(row) && row.PlacementIndex == null ? MatchOutcomeView.Delta(row.RatingBefore, row.RatingAfter) : null;
        return new TalkMatch(row, at, won, lead, rest, RatingDisplay.FormatDelta(delta)?.Replace('-', '\u2212') ?? "", FriendsView.Dotted(
            KindText(row), LocalMatchView.PrettyMap(row.MapName),
            row.DurationSeconds > 0 ? Strings.Format("MpWatchMinutes", Math.Max(1, (int)Math.Round(row.DurationSeconds / 60.0))) : "", at.ToString("HH:mm")));
    }

    /// <summary>"Ranked 1v1", with the words of the friends' rooms.</summary>
    internal static string KindText(MatchHistoryRow row) => ProfileHistoryView.KindOf(row) switch
    {
        HistoryKind.Casual => Strings.Get("FrKindCasual"),
        HistoryKind.Unknown => ProfileHistoryView.FormatOf(row) ?? "",
        HistoryKind.Cup => ProfileHistoryView.KindText(row).Replace(" \u00B7 ", " "),
        _ => Strings.Format("FrKindRanked", ProfileHistoryView.FormatOf(row) ?? "").Trim(),
    };

    /// <summary>
    /// Both in the order they happened. A match cuts a run of messages in two, and opens the day when it
    /// is the first thing of it.
    /// </summary>
    /// <param name="more">There are older messages still to be asked for: a match older than the first one
    /// here waits for them, or it would stand above what came before it.</param>
    internal static List<TalkLine> Lines(IReadOnlyList<DirectMessage> messages, IReadOnlyList<TalkMatch> matches, string? me, bool more)
    {
        var lines = new List<TalkLine>();
        if (more && messages.Count > 0) matches = matches.Where(m => m.At >= TimeOf(messages[0])).ToList();
        DateTime? day = null;
        DateTime? Opens(DateTime at)
        {
            if (day == at.Date) return null;
            day = at.Date;
            return day;
        }
        var from = 0;
        void Say(int to)
        {
            if (to <= from) return;
            foreach (var row in MessagesView.Rows(messages.Skip(from).Take(to - from).ToList(), me)) lines.Add(new(Opens(TimeOf(row.Message)), row, null));
            from = to;
        }
        foreach (var match in matches)
        {
            var before = from;
            while (before < messages.Count && TimeOf(messages[before]) <= match.At) before++;
            Say(before);
            lines.Add(new(Opens(match.At), null, match));
        }
        Say(messages.Count);
        return lines;
    }

    private static DateTime TimeOf(DirectMessage m) => DateTimeOffset.FromUnixTimeMilliseconds(m.CreatedAt).LocalDateTime;

    /// <summary>The match that offers "Rematch": the last one, a 1v1 that ended less than an hour ago,
    /// with a friend who is there and in no room.</summary>
    /// <param name="mayOpen">The player may open a room for that match: they have its mod, are in no room and
    /// look for no rival.</param>
    internal static TalkMatch? RematchOf(IReadOnlyList<TalkMatch> matches, PlayerPresence? there, bool isFriend, Func<MatchHistoryRow, bool> mayOpen, DateTime now)
        => matches.Count > 0 && matches[^1] is { } last && isFriend && there is { InGame: false, InRoom: false } && IsFresh(last, now) && mayOpen(last.Row) ? last : null;

    /// <summary>The last match while a rematch of it makes sense, whoever could play it.</summary>
    internal static bool IsFresh(TalkMatch match, DateTime now) => match.Row.Participants.Count == 2 && now - match.At < RematchFor;
}
