using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>How a friend's match ended.</summary>
/// <param name="Side">Who won or lost with them, them included.</param>
/// <param name="Against">The names of the other side.</param>
internal sealed record FriendResult(string UserId, string RoomId, string Title, string ModId, bool Won, IReadOnlyList<string> Side, IReadOnlyList<string> Against,
    int? Minutes, DateTime EndedUtc)
{
    /// <summary>"Rematch \u00B7 against Siux \u00B7 24 min".</summary>
    internal string Says(params string[] more) => FriendsView.Dotted(new[]
    {
        Title, Against.Count == 0 ? "" : Strings.Format("FrVersus", FriendResults.Names(Against)), Minutes is { } m ? Strings.Format("MpWatchMinutes", m) : "",
    }.Concat(more).ToArray());
}

/// <summary>
/// How the friends' matches end (design 168): whose match is over, whose result is still to be asked,
/// and what is still news. Fed with each presence list; whoever asks the server is the tab. Pure.
/// </summary>
internal sealed class FriendResults
{
    /// <summary>For how long an ending is worth saying.</summary>
    internal static readonly TimeSpan News = TimeSpan.FromMinutes(15);

    /// <summary>A match that left no result in this long will leave none.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromHours(3);

    private readonly Dictionary<string, string> _playing = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Room, DateTime Since)> _owed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FriendResult> _ended = new(StringComparer.Ordinal);

    internal void Clear()
    {
        _playing.Clear();
        _owed.Clear();
        _ended.Clear();
    }

    /// <summary>A presence list came. Answers the rooms whose match a friend just left: each is asked for
    /// its result once.</summary>
    internal List<string> Left(IEnumerable<string> friends, Func<string, PlayerPresence?> where, DateTime nowUtc)
    {
        var rooms = new List<string>();
        foreach (var id in friends)
        {
            var at = where(id);
            var room = at?.LobbyId;
            _playing.TryGetValue(id, out var was);
            if (was != null && !(at is { InGame: true } && (room == null || room == was)))
            {
                _playing.Remove(id);
                _owed[id] = (was, nowUtc);
                if (!rooms.Contains(was)) rooms.Add(was);
            }
            if (at is { InGame: true } && !string.IsNullOrEmpty(room) && room != was)
            {
                _playing[id] = room!;
                // The match before this one is no longer news, whatever became of it.
                _ended.Remove(id);
                if (_owed.TryGetValue(id, out var old) && old.Room != was) _owed.Remove(id);
            }
            else if (at is { InRoom: true } && _ended.TryGetValue(id, out var ended) && ended.RoomId != room) _ended.Remove(id);
        }
        foreach (var id in _owed.Where(o => nowUtc - o.Value.Since > Patience).Select(o => o.Key).ToList()) _owed.Remove(id);
        foreach (var id in _ended.Where(e => nowUtc - e.Value.EndedUtc > News).Select(e => e.Key).ToList()) _ended.Remove(id);
        return rooms;
    }

    /// <summary>The server announced a match of these people: the rooms whose result was asked too soon.</summary>
    internal List<string> StillOwed(IEnumerable<string> users)
        => users.Where(_owed.ContainsKey).Select(u => _owed[u].Room).Distinct().ToList();

    /// <summary>What the server says of a room now. True when there is something new to say. With no winner
    /// kept, or with this player in the match (their own line is in the conversation), nothing is said.</summary>
    internal bool Answered(string roomId, LobbyLiveResponse live, string? me, DateTime nowUtc)
    {
        var players = live.Result?.Players ?? new List<LobbyLiveResultPlayer>();
        if (players.Count == 0) return false;
        var news = false;
        foreach (var id in _owed.Where(o => o.Value.Room == roomId).Select(o => o.Key).ToList())
        {
            _owed.Remove(id);
            if (Of(id, roomId, live, players, me, nowUtc) is not { } ended || nowUtc - ended.EndedUtc > News) continue;
            _ended[id] = ended;
            news = true;
        }
        return news;
    }

    private static FriendResult? Of(string id, string roomId, LobbyLiveResponse live, List<LobbyLiveResultPlayer> players, string? me, DateTime nowUtc)
    {
        if (players.FirstOrDefault(p => p.Id == id) is not { } self || players.Any(p => p.Id == me)) return null;
        bool? won = self.Result >= .999 ? true : self.Result <= .001 ? false : null;
        if (won == null) return null;
        var together = players.Count > 2 && self.Team is > 0;
        var side = players.Where(p => p.Id == id || (together && p.Team == self.Team)).ToList();
        var ended = RoomAgeFormat.ParseCreatedUtc(live.Result?.EndedAt) ?? nowUtc;
        return new FriendResult(id, roomId, string.IsNullOrWhiteSpace(live.Title) ? "" : live.Title!.Split(" \u00B7 ", 2)[0].Trim(), live.ModId ?? "", won.Value,
            side.Select(p => p.Id).ToList(), players.Except(side).Select(p => (p.DisplayName ?? "").Trim()).Where(n => n.Length > 0).ToList(),
            live.Result?.DurationSeconds is > 0 and var s ? Math.Max(1, (int)Math.Round(s / 60.0)) : null, ended);
    }

    /// <summary>What is still news of somebody, or null.</summary>
    internal FriendResult? Of(string userId, DateTime nowUtc)
        => _ended.TryGetValue(userId, out var ended) && nowUtc - ended.EndedUtc <= News ? ended : null;

    /// <summary>The rows of "Just played": two friends who played together share one, and against each other
    /// they have one each.</summary>
    internal static List<(List<SocialPerson> People, FriendResult Result)> Rows(IEnumerable<SocialPerson> friends, Func<string, FriendResult?> of)
    {
        var rows = new List<(List<SocialPerson> People, FriendResult Result)>();
        foreach (var f in friends)
        {
            if (of(f.UserId) is not { } ended) continue;
            var at = rows.FindIndex(r => r.Result.RoomId == ended.RoomId && r.Result.EndedUtc == ended.EndedUtc && r.Result.Side.Contains(f.UserId));
            if (at >= 0) rows[at].People.Add(f);
            else rows.Add((new List<SocialPerson> { f }, ended));
        }
        return rows.OrderByDescending(r => r.Result.EndedUtc).ToList();
    }

    /// <summary>"Siux", "Siux and Boyero", "Siux, Boyero and Lautaro".</summary>
    internal static string Names(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " " + Strings.Get("FrAnd") + " " + names[^1],
    };
}
