using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Who is in a listed room and how many seats are free (design 150). Pure.
///
/// <para>A server that sends <see cref="LobbySummary.Members"/> names everybody. An older one names
/// only the host: the rest are whoever the presence list says is in that room, and the others are
/// counted without a name (<see cref="Unknown"/>), never left out and never drawn as a free seat.</para>
/// </summary>
/// <param name="Players">Who plays, the host first. Whoever only watches is not here.</param>
/// <param name="Unknown">Seats taken by somebody the launcher cannot name.</param>
/// <param name="Free">Seats to play in that are free.</param>
/// <param name="Seats">Seats to play in.</param>
internal sealed record RoomPeople(IReadOnlyList<LobbyHost> Players, int Unknown, int Free, int Seats)
{
    internal int Seated => Players.Count + Unknown;

    /// <summary>Who is in the room only to observe (design 172), apart from everything above: they take none
    /// of the seats to play.</summary>
    internal IReadOnlyList<LobbyHost> Watchers { get; init; } = Array.Empty<LobbyHost>();

    /// <summary>Observers the server counted and did not name.</summary>
    internal int UnknownWatching { get; init; }

    /// <summary>Seats to observe, taken or not.</summary>
    internal int WatchSeats { get; init; }

    internal int Watching => Watchers.Count + UnknownWatching;
    internal int FreeToWatch => Math.Max(0, WatchSeats - Watching);

    /// <param name="known">Players the presence list places in the room; read only when the server
    /// did not send the members.</param>
    internal static RoomPeople Of(LobbySummary room, IEnumerable<LobbyHost> known)
    {
        var seats = RoomFormats.SeatsOf(room.MaxPlayers, room.SpectatorSlots, room.CurrentPlayers, room.SpectatorsPresent);
        var hostId = room.Host?.Id;
        var players = new List<LobbyHost>();
        var watchers = new List<LobbyHost>();
        if (room.Members is { } members)
        {
            watchers.AddRange(members.Where(m => m.Role == "spectator"));
            players.AddRange(members.Where(m => m.Role != "spectator").OrderByDescending(m => m.Id == hostId));
        }
        else
        {
            if (room.Host != null) players.Add(room.Host);
            players.AddRange(known.Where(k => !string.IsNullOrEmpty(k.Id) && k.Id != hostId).Take(Math.Max(0, seats.PlayersSeated - 1)));
        }
        // The count and the names come from the same answer but not from the same instant.
        var seated = Math.Max(seats.PlayersSeated, players.Count);
        return new RoomPeople(players, seated - players.Count, Math.Max(0, seats.PlayerSeats - seated), seats.PlayerSeats)
        {
            Watchers = watchers,
            UnknownWatching = Math.Max(0, seats.Watching - watchers.Count),
            WatchSeats = Math.Max(seats.WatchSeats, watchers.Count),
        };
    }

    /// <summary>
    /// The room the viewer is in, by its own roster: that one is live, while the list is not read
    /// behind the room's window. Whoever the list already describes keeps what it says of them.
    /// </summary>
    /// <param name="watching">Who observes, by that same roster.</param>
    internal RoomPeople WithRoster(IReadOnlyList<LobbyHost> roster, IReadOnlyList<LobbyHost>? watching = null)
    {
        watching ??= Array.Empty<LobbyHost>();
        if (roster.Count == 0 && watching.Count == 0) return this;
        LobbyHost Known(LobbyHost r) => Players.Concat(Watchers).FirstOrDefault(p => p.Id == r.Id) ?? r;
        var players = roster.Select(Known).ToList();
        return new RoomPeople(players, 0, Math.Max(0, Seats - players.Count), Math.Max(Seats, players.Count))
        {
            Watchers = watching.Select(Known).ToList(),
            WatchSeats = Math.Max(WatchSeats, watching.Count),
        };
    }

    /// <summary>The two teams, when the server says which one everybody is in. Null otherwise: a team
    /// with somebody missing from it would be a wrong one.</summary>
    internal (IReadOnlyList<LobbyHost> One, IReadOnlyList<LobbyHost> Two)? Sides()
    {
        if (Unknown > 0) return null;
        var one = Players.Where(p => p is ListedMember { Team: 1 }).ToList();
        var two = Players.Where(p => p is ListedMember { Team: 2 }).ToList();
        return Players.Count > 2 && one.Count > 0 && two.Count > 0 && one.Count + two.Count == Players.Count ? (one, two) : null;
    }

    /// <summary>Display name, else the Discord login, else a dash.</summary>
    internal static string NameOf(LobbyHost? person)
    {
        var name = person?.DisplayName;
        if (string.IsNullOrWhiteSpace(name) || name == "-") name = person?.DiscordUsername;
        return string.IsNullOrWhiteSpace(name) || name == "-" ? "—" : name!;
    }
}
