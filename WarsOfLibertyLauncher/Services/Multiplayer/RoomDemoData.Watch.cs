using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>The sample rooms of design 172: what a room shows while somebody only observes it, with the
/// prototype's people. The viewer is always Gorgo.</summary>
public static partial class RoomDemoData
{
    private sealed record Person172(string Id, string Name, int Elo, int Place, int Games, int Ping);

    private static readonly Person172[] People172 =
    {
        new("demo-kaiser", "Kaiser", 1630, 6, 52, 38),
        new("demo-tordo", "Tordo", 1694, 3, 58, 42),
        new("demo-lautaro", "Lautaro", 1646, 5, 48, 51),
        new("demo-valkiria", "Valkiria", 1712, 2, 64, 47),
        new("demo-gorgo", "Gorgo", 1612, 8, 39, 5),
        new("demo-halcon", "Halcón", 1541, 14, 19, 47),
    };

    private static readonly string[] Names172 =
    {
        "172-watch", "172-copies", "172-copy-not-ready", "172-seat", "172-count", "172-count-mine", "172-game", "172-closed", "172-host",
        "172-teams", "172-ranked", "172-ranked-teams", "172-ranked-teams-play", "172-ranked-teams-count", "172-ranked-teams-count-mine",
        // The seat and the permission.
        "172-play", "172-play-teams", "172-play-ranked", "172-play-ranked-teams", "172-ask", "172-ask-taken", "172-ask-ranked-teams",
        "172-asked", "172-declined", "172-expired", "172-host-free", "172-host-none", "172-host-asked", "172-host-asked-teams",
        "172-two", "172-old-server",
    };

    private static RoomCopy[] Copies172(bool second) => new RoomCopy[]
    {
        new("normal", "WoL normal", "1.2.0e", @"D:\Juegos\WoL normal", !second, new(false, RoomLanAvailability.Available, true)),
        new("observador", "WoL observador", "1.2.0e", @"D:\Juegos\WoL observador", second, new(true, RoomLanAvailability.NotSetUp, true)),
        new("antigua", "WoL antigua", "1.1.9", @"E:\Mods\WoL antigua", false, new(false, RoomLanAvailability.Available, false)),
    };

    private static Sample Design172(string id)
    {
        var ranked = id.Contains("-ranked") || id == "172-host-asked-teams" || id == "172-two";
        var teams = id.Contains("-teams") || id == "172-two";
        var counting = id.Contains("-count");
        var playing = id is "172-game" or "172-closed";
        // Who does not play, and who is still to come. In the rooms of the permission the viewer plays.
        var seatsToWatch = id is "172-ask" or "172-asked" or "172-declined" or "172-expired" or "172-host-none" or "172-host-asked" or "172-host-asked-teams" ? 0
            : id == "172-two" ? 2 : 1;
        var gorgoPlays = id.StartsWith("172-play", System.StringComparison.Ordinal) || id.StartsWith("172-ask", System.StringComparison.Ordinal)
            || id is "172-declined" or "172-expired" or "172-old-server" || id.StartsWith("172-host-", System.StringComparison.Ordinal);
        string[] watches = id switch
        {
            "172-ranked-teams-play" or "172-ask-taken" or "172-ask-ranked-teams" => new[] { "Halcón" },
            "172-two" => new[] { "Gorgo", "Halcón" },
            _ when gorgoPlays => System.Array.Empty<string>(),
            _ => new[] { "Gorgo" },
        };
        var names = id switch
        {
            "172-seat" => new[] { "Kaiser" },
            "172-ranked-teams" => new[] { "Kaiser", "Lautaro", "Valkiria" },
            "172-ranked-teams-play" => new[] { "Kaiser", "Lautaro", "Valkiria", "Gorgo" },
            _ when gorgoPlays => teams ? new[] { "Kaiser", "Lautaro", "Valkiria", "Gorgo" } : new[] { "Kaiser", "Gorgo" },
            _ when teams => new[] { "Kaiser", "Lautaro", "Valkiria", "Tordo" },
            _ => new[] { "Kaiser", "Tordo" },
        };
        var host = id.StartsWith("172-host", System.StringComparison.Ordinal) ? "Gorgo" : "Kaiser";
        var seats = names.Concat(watches).Select(name =>
        {
            var p = People172.First(x => x.Name == name);
            return new Seat
            {
                UserId = p.Id, Login = p.Name, IsHost = name == host, Observer = watches.Contains(name),
                Ready = !watches.Contains(name) && (counting || playing || name is "Kaiser" or "Lautaro" or "Valkiria"),
                Rating = p.Elo, RatingTeam = p.Elo, GamesPlayed = p.Games, GamesPlayedTeam = p.Games,
                LadderRank = p.Place, LadderRankTeam = p.Place, BadgeMode = teams ? "team" : "1v1", Ping = p.Ping,
                Team = ranked && teams && !watches.Contains(name) ? name is "Kaiser" or "Lautaro" ? 1 : 2 : null,
            };
        }).ToList();
        var chat = new List<ChatSample> { new(null, $"{host} abrió la sala.") };
        foreach (var s in seats.Where(s => !s.IsHost)) chat.Add(new(null, s.Login + " entró en la sala."));
        if (host == "Kaiser")
        {
            chat.Add(new("Kaiser", "¿Jugamos ya?", Today(9, 12)));
            chat.Add(new("Gorgo", "Dame un momento", Today(9, 13)));
        }
        return new Sample
        {
            Name = id, Code = "7K2M", RoomName = !ranked ? "Wars of Liberty · Casual" : teams ? "Wars of Liberty · Ranked 2v2" : "Wars of Liberty · Ranked 1v1",
            Seats = teams ? 4 : 2, Competitive = ranked, SpectatorSlots = seatsToWatch, Players = seats, ViewerId = "demo-gorgo",
            Edits = true, MyPing = 5, Chat = chat, Roles = id != "172-old-server",
            WatchAskedLeft = id == "172-asked" ? 27 : null,
            WatchAnswer = id is "172-declined" or "172-expired" ? id[4..] : null,
            WatchRequests = id == "172-host-asked" ? new[] { "demo-kaiser" } : id == "172-host-asked-teams" ? new[] { "demo-valkiria", "demo-lautaro" } : System.Array.Empty<string>(),
            Odds = ranked && teams && names.Length == 4 ? new RoomOdds { Mode = "team", Teams = new Dictionary<string, int> { ["1"] = 47, ["2"] = 53 } } : null,
            Stake = id == "172-ranked-teams-play" ? new RoomStake { Mode = "team", Before = 1612, WinAfter = 1625, LossAfter = 1597, WinPct = 53 } : null,
            Stage = counting ? RoomStage.Countdown : id == "172-game" ? RoomStage.InGame : id == "172-closed" ? RoomStage.GameClosed : null,
            Copies = id is "172-copies" or "172-copy-not-ready" or "172-count" or "172-count-mine" or "172-game" ? Copies172(second: id == "172-copy-not-ready") : System.Array.Empty<RoomCopy>(),
            Counting = counting ? new CountdownNow(id.EndsWith("mine", System.StringComparison.Ordinal) ? CountdownStep.MyGame : CountdownStep.Match,
                id.EndsWith("mine", System.StringComparison.Ordinal) ? 9 : 3) : null,
        };
    }
}
