using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What one message of a conversation draws around itself.</summary>
/// <param name="Day">The day to announce above it, or null when it is the day of the one before.</param>
/// <param name="StartsGroup">The first of a run by one person: it takes the wider gap.</param>
/// <param name="EndsGroup">The last of the run: it carries the time.</param>
internal sealed record MessageRow(DirectMessage Message, bool Mine, DateTime? Day, bool StartsGroup, bool EndsGroup);

/// <summary>What a private message or a mention does when it arrives.</summary>
internal readonly record struct MessageAlert(bool Card, bool Sound);

/// <summary>What a line of the global chat does when it arrives: the short blip, or the notice of a
/// line that names the player.</summary>
internal enum ChatLineNotice { None, Blip, Mention }

/// <summary>
/// The rules of the private messages, with no window: the order of the list, what is unread, how a
/// conversation is grouped, and what tells the player about a new one.
/// </summary>
internal static class MessagesView
{
    /// <summary>The server's limit (<c>src/messages/store.ts</c>).</summary>
    internal const int MaxBody = 500;

    /// <summary>The counter appears only near the end: before that it is noise.</summary>
    internal const int CountFrom = 400;

    /// <summary>Messages of one person further apart than this do not share a time.</summary>
    private static readonly TimeSpan GroupGap = TimeSpan.FromMinutes(5);

    internal static string NameOf(SocialPerson person)
        => !string.IsNullOrWhiteSpace(person.DisplayName) ? person.DisplayName!
            : !string.IsNullOrWhiteSpace(person.Login) ? person.Login! : person.UserId;

    /// <summary>The newest conversation first.</summary>
    internal static List<MessageConversation> Ordered(IEnumerable<MessageConversation>? conversations)
        => (conversations ?? Enumerable.Empty<MessageConversation>())
            .OrderByDescending(c => c.LastAt).ThenByDescending(c => c.LastId).ToList();

    internal static int Unread(IEnumerable<MessageConversation>? conversations)
        => (conversations ?? Enumerable.Empty<MessageConversation>()).Sum(c => Math.Max(0, c.Unread));

    internal static string Badge(int count) => count > 99 ? "99+" : count.ToString(Strings.Culture);

    /// <summary>The last thing said, on one line, saying when it was the player who said it.</summary>
    internal static string Preview(MessageConversation c)
    {
        var body = string.Join(' ', (c.LastBody ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var mine = !string.IsNullOrEmpty(c.LastFrom) && c.LastFrom != c.UserId;
        return mine ? Strings.Format("DmYouSaid", body) : body;
    }

    /// <summary>The list's stamp: the time today, "yesterday", or the date.</summary>
    internal static string When(long atMs, DateTime now)
    {
        if (atMs <= 0) return "";
        var at = DateTimeOffset.FromUnixTimeMilliseconds(atMs);
        var day = at.LocalDateTime.Date;
        if (day == now.Date) return TimeOf(atMs);
        return day == now.Date.AddDays(-1) ? Strings.Get("MpChatYesterday") : ShortDate.Format(at);
    }

    internal static string TimeOf(long atMs)
        => DateTimeOffset.FromUnixTimeMilliseconds(atMs).LocalDateTime.ToString("HH:mm");

    internal static List<MessageRow> Rows(IReadOnlyList<DirectMessage> messages, string? me)
    {
        var rows = new List<MessageRow>(messages.Count);
        for (var i = 0; i < messages.Count; i++)
        {
            var day = DayOf(messages[i]);
            rows.Add(new MessageRow(messages[i], messages[i].FromId == me,
                i == 0 || DayOf(messages[i - 1]) != day ? day : null,
                i == 0 || !Together(messages[i - 1], messages[i]),
                i == messages.Count - 1 || !Together(messages[i], messages[i + 1])));
        }
        return rows;
    }

    private static DateTime DayOf(DirectMessage m) => DateTimeOffset.FromUnixTimeMilliseconds(m.CreatedAt).LocalDateTime.Date;

    private static bool Together(DirectMessage a, DirectMessage b)
        => a.FromId == b.FromId && DayOf(a) == DayOf(b) && b.CreatedAt - a.CreatedAt < GroupGap.TotalMilliseconds;

    /// <summary>The two lists as one, each message once and in order: a page, a live message and the
    /// answer to a send can all bring the same one.</summary>
    internal static List<DirectMessage> Merge(IEnumerable<DirectMessage> have, IEnumerable<DirectMessage>? more)
        => have.Concat(more ?? Enumerable.Empty<DirectMessage>())
            .GroupBy(m => m.Id).Select(g => g.First()).OrderBy(m => m.Id).ToList();

    /// <summary>The list after one more message: the conversation moves up, or appears.</summary>
    /// <param name="reading">The player has that conversation in front of them: nothing is unread.</param>
    internal static List<MessageConversation> WithMessage(IEnumerable<MessageConversation>? list, SocialPerson other,
        DirectMessage message, string? me, bool reading)
    {
        var known = Ordered(list);
        var c = known.FirstOrDefault(x => x.UserId == other.UserId);
        if (c == null)
        {
            c = new MessageConversation { UserId = other.UserId };
            known.Add(c);
        }
        c.Login = other.Login ?? c.Login;
        c.DisplayName = other.DisplayName ?? c.DisplayName;
        c.AvatarUrl = other.AvatarUrl ?? c.AvatarUrl;
        if (message.Id > c.LastId)
        {
            c.LastId = message.Id;
            c.LastFrom = message.FromId;
            c.LastBody = message.Body;
            c.LastAt = message.CreatedAt;
            c.Unread = message.FromId == me || reading ? 0 : c.Unread + 1;
        }
        return Ordered(known);
    }

    /// <summary>
    /// What a new private message does. With its conversation in front of the player, nothing: it is
    /// already there. "Do not disturb" and a running game are not decided here — they belong to the
    /// pop-ups' own routing (<c>ToastRouting</c>) and to the ambient sounds.
    /// </summary>
    internal static MessageAlert ForMessage(bool reading) => new(Card: !reading, Sound: !reading);

    /// <summary>What a new line of the global chat does. One of the player's own, or of somebody they
    /// blocked, does nothing: it is not counted as unread either, because it is not drawn.</summary>
    internal static ChatLineNotice ForChatLine(bool own, bool blocked, bool namesMe)
        => own || blocked ? ChatLineNotice.None : namesMe ? ChatLineNotice.Mention : ChatLineNotice.Blip;

    /// <summary>What a mention does: nothing from somebody blocked; no card with the chat in front of
    /// the player, where the line is already marked, but the sound still says it is for them.</summary>
    internal static MessageAlert ForMention(bool blocked, bool watchingChat)
        => blocked ? default : new(Card: !watchingChat, Sound: true);

    /// <summary>Why a message did not go, as the player reads it.</summary>
    internal static string RefusalKey(string? code) => code switch
    {
        "dm_you_blocked" => "DmErrYouBlocked",
        "dm_you_are_off" => "DmErrYouAreOff",
        "dm_refused" => "DmErrRefused",
        "dm_waiting" => "DmErrWaiting",
        "dm_too_many_people" => "DmErrTooManyPeople",
        "dm_muted" => "DmErrMuted",
        "rate_limited" => "DmErrTooFast",
        "not_found" => "DmErrNotFound",
        _ => "DmErrFailed",
    };
}
