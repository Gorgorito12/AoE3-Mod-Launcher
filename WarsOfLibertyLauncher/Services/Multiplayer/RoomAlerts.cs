using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What a room's bell waits for.</summary>
internal enum RoomAlertKind
{
    /// <summary>The match under way to end.</summary>
    MatchEnds,
    /// <summary>A seat to be free.</summary>
    SeatFrees,
}

/// <param name="Open">The room is still there with a seat free, so it can be joined from the notice.</param>
internal sealed record RoomAlertNews(string RoomId, string Title, string ModId, RoomAlertKind Kind, bool Open);

/// <summary>
/// "Tell me when it ends" and "Tell me if a seat frees" (design 150): the rooms the player asked
/// about, and which of them just changed. Each is told once and forgotten. In memory only: a room
/// does not outlive an evening. Pure.
/// </summary>
internal sealed class RoomAlerts
{
    private readonly Dictionary<string, (RoomAlertKind Kind, string Title, string ModId)> _asked = new(StringComparer.Ordinal);

    /// <summary>Something is being waited for, so the list is worth reading even minimized.</summary>
    internal bool Any => _asked.Count > 0;

    internal bool Has(string roomId) => _asked.ContainsKey(roomId);

    /// <summary>What a room's bell would wait for; null when there is nothing to wait for.</summary>
    internal static RoomAlertKind? KindFor(RoomAction action) => action switch
    {
        RoomAction.TellMe => RoomAlertKind.MatchEnds,
        RoomAction.Full => RoomAlertKind.SeatFrees,
        _ => null,
    };

    /// <summary>Ask, or take it back. Answers whether it is asked now.</summary>
    internal bool Toggle(string roomId, string title, string modId, RoomAlertKind kind)
    {
        if (_asked.Remove(roomId)) return false;
        _asked[roomId] = (kind, title, modId);
        return true;
    }

    internal void Clear() => _asked.Clear();

    /// <summary>
    /// What happened to the rooms asked about, read from a new list. A match has ended when its room is
    /// back in the lobby or gone. A seat is free when the room has one to play in: until then it is
    /// waited for, through a match too, and a room that closed is forgotten without a word.
    /// </summary>
    internal IReadOnlyList<RoomAlertNews> Read(IReadOnlyList<LobbySummary> rooms)
    {
        if (_asked.Count == 0) return Array.Empty<RoomAlertNews>();
        var news = new List<RoomAlertNews>();
        foreach (var (id, asked) in _asked.ToList())
        {
            var room = rooms.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.Ordinal));
            var playing = room?.Status == "in_game";
            var seat = room != null && !playing && !room.Matchmaking
                       && RoomFormats.SeatsOf(room.MaxPlayers, room.SpectatorSlots, room.CurrentPlayers, room.SpectatorsPresent) is var s
                       && s.PlayersSeated < s.PlayerSeats;
            if (asked.Kind == RoomAlertKind.MatchEnds ? playing : room != null && !seat) continue;
            _asked.Remove(id);
            if (asked.Kind == RoomAlertKind.MatchEnds || seat)
                news.Add(new RoomAlertNews(id, room?.Title ?? asked.Title, asked.ModId, asked.Kind, seat));
        }
        return news;
    }
}
