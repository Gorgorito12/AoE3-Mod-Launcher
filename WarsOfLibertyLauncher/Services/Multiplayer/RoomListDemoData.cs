using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The rooms list of design 86, with nothing behind it: seven rooms that between them reach every
/// action and every heading, the chat and the players beside them, and the five states of the
/// page (86a-86e). Pure and WPF-free, so what each sample is FOR is pinned by tests.
/// </summary>
internal static class RoomListDemoData
{
    /// <summary>The page states the prototype draws.</summary>
    internal enum Scenario
    {
        /// <summary>86a: rooms, the chat open.</summary>
        Rooms,
        /// <summary>86b: no rooms, the chat folded.</summary>
        Empty,
        /// <summary>86c: the list still loading.</summary>
        Loading,
        /// <summary>86d: the list could not be loaded.</summary>
        Error,
        /// <summary>86e: no connection to the server.</summary>
        Offline,
        /// <summary>Not in the prototype: a ranked 2v2 hosted by a player of every rank, so the
        /// double badge can be looked at in the list, the chat and the players.</summary>
        Teams,
        /// <summary>Not in the prototype: 86a with "@" being typed, so its list is open.</summary>
        Mention,
        /// <summary>Not in the prototype: 86a with a chat line that names the player.</summary>
        Mentioned,
        /// <summary>Not in the prototype: 86a with answers in the chat, one of them to the player,
        /// and another being written.</summary>
        Reply,
        /// <summary>Not in the prototype: 86a with two rooms for friends only, a friend's and a
        /// stranger's.</summary>
        Friends,
        /// <summary>Design 150d: 86a with a room of the sample's own player, waiting.</summary>
        Mine,
        /// <summary>Design 151: 86a with the exhibition under way, two against two.</summary>
        Live,
        /// <summary>Design 172: the sample's player observes a room, waiting and then under way; and every kind of
        /// room that can be observed.</summary>
        Watching,
        WatchingLive,
        /// <summary>Design 164e and 164f: 86a with the community's activity still loading, and with it failed.</summary>
        ActivityLoading,
        ActivityFailed,
    }

    /// <summary><c>86a</c>..<c>86e</c>, or a word (<c>empty</c>, <c>loading</c>…). Anything else is 86a.</summary>
    internal static Scenario Parse(string? name)
    {
        var n = (name ?? "").Trim().ToLowerInvariant();
        return n switch
        {
            "86b" or "empty" => Scenario.Empty,
            "86c" or "loading" => Scenario.Loading,
            "86d" or "error" => Scenario.Error,
            "86e" or "offline" => Scenario.Offline,
            "activity-loading" => Scenario.ActivityLoading,
            "activity-failed" => Scenario.ActivityFailed,
            "teams" => Scenario.Teams,
            "mention" => Scenario.Mention,
            "mentioned" => Scenario.Mentioned,
            "reply" => Scenario.Reply,
            "friends" => Scenario.Friends,
            "mine" => Scenario.Mine,
            "live" => Scenario.Live,
            "watching" => Scenario.Watching,
            "watching-live" => Scenario.WatchingLive,
            _ => Scenario.Rooms,
        };
    }

    /// <summary>The chat is folded in 86b, the laptop sample, and open everywhere else.</summary>
    internal static bool ChatFolded(Scenario s) => s == Scenario.Empty;

    /// <summary>The mods the sample treats as installed: Hundred Days is not, so its room offers
    /// "Install mod".</summary>
    internal static bool IsInstalled(string modId)
        => !string.Equals(modId, HundredDays, StringComparison.OrdinalIgnoreCase);

    /// <summary>The one room whose version differs from the sample's copy.</summary>
    internal static bool VersionDiffers(string lobbyId) => lobbyId == OtherVersionId;

    /// <summary>The sample copy's fingerprint, and the one every room but the odd one carries.</summary>
    internal const string MyHash = "DEMO-SAME-VERSION";

    /// <summary>The sample's own internet ping, said once above the list.</summary>
    internal const double PingMs = 62;

    /// <summary>
    /// The sample's ping to each host over Radmin, so every state of the PING cell can be seen
    /// without a server: a figure, slow, no answer (-1) and a host not on Radmin (null).
    /// </summary>
    internal static int? HostPingMs(string lobbyId) => lobbyId switch
    {
        "DEMO86K1" => 38,
        // A room behind a password shows its ping too, as the server publishes it (2026-11-14).
        "DEMO86P3" => 74,
        "DEMO86N2" => 162,
        "DEMO86R1" => 51,
        OtherVersionId => -1,
        "DEMO86X2" => 96,
        _ => null,
    };

    /// <summary>Who looks at the sample: rated, so the list can say how each game looks for them.</summary>
    internal const string ViewerId = "demo-me";
    internal static LobbyHost Viewer { get; } = Person("Gorgorito12", 1612, ViewerId);

    /// <summary>The friends of the sample's player, the ones <see cref="PreviewSocialApi"/> lists.</summary>
    internal static bool IsFriend(string? id) => id is "demo-Kaiser" or "demo-Malinche" or "demo-Bicorne" or "demo-Aluclown";

    /// <summary>The viewer's 1v1 record against somebody of the sample.</summary>
    internal static (int Wins, int Losses)? RecordAgainst(string id) => id switch
    {
        "demo-Kaiser" => (2, 3),
        "demo-Rioplatense" => (1, 1),
        "demo-El Taita" => (3, 0),
        _ => (0, 0),
    };

    /// <summary>The five matches behind the record against Kaiser, the latest first.</summary>
    internal static List<MatchHistoryRow> PastMatches(DateTime now)
    {
        MatchHistoryRow M(int i, string map, bool won, int daysAgo) => new()
        {
            Id = "demo-past-" + i,
            ModId = Wol,
            MapName = map,
            PlayerCount = 2,
            StartedAt = now.AddDays(-daysAgo).AddMinutes(-25).ToString("yyyy-MM-dd HH:mm:ss"),
            EndedAt = now.AddDays(-daysAgo).ToString("yyyy-MM-dd HH:mm:ss"),
            Result = won ? 1 : 0,
            Participants = new List<MatchHistoryParticipant>
            {
                new() { UserId = ViewerId, DisplayName = "Gorgorito12", Result = won ? 1 : 0 },
                new() { UserId = "demo-Kaiser", DisplayName = "Kaiser", Result = won ? 0 : 1 },
            },
        };
        return new List<MatchHistoryRow>
        {
            M(0, "ESOC_Florida", false, 3), M(1, "ESOC_Yukon", true, 5), M(2, "ESOC_Hudson Bay", false, 9),
            M(3, "ESOC_Florida", false, 16), M(4, "ESOC_Baja California", true, 21),
        };
    }

    /// <summary>Somebody looking for a rival with the quick match: a row of the list that is not a room.</summary>
    internal static QueueSearcher Searching(DateTime now) => new()
    {
        TicketId = "demo-siux",
        UserId = "demo-Siux",
        DisplayName = "Siux",
        ModId = Wol,
        ModCombinedHash = MyHash,
        Kind = "casual",
        QueuedAt = now.AddMinutes(-3).ToString("yyyy-MM-dd HH:mm:ss"),
        Rating = 1344,
        Rd = 80,
        GamesPlayed = 40,
        LadderRank = PlaceOf(1344),
    };

    /// <summary>A place on the ladder that goes with a rating.</summary>
    internal static int PlaceOf(double rating) => rating >= 1600 ? 4 : rating >= 1400 ? 9 : 22;

    /// <summary>A player of the sample with their badge.</summary>
    private static ListedMember Person(string name, double rating, string? id = null) => new()
    {
        Id = id ?? "demo-" + name,
        DiscordUsername = name,
        DisplayName = name,
        Rating = rating,
        RatingTeam = rating,
        Rd = 80,
        RdTeam = 80,
        GamesPlayed = 40,
        GamesPlayedTeam = 40,
        InPlacement = false,
        InPlacementTeam = false,
        LadderRank = PlaceOf(rating),
        LadderRankTeam = rating >= 1600 ? 6 : rating >= 1400 ? 12 : 25,
    };

    /// <summary>Who is in each room besides its host. The last one of the exhibition only watches.</summary>
    private static IEnumerable<ListedMember> OthersIn(string roomId)
    {
        ListedMember[] some = roomId switch
        {
            "DEMO86P3" => new[] { Person("El Taita", 1262), Person("Toltec", 1256) },
            "DEMO86N2" => new[] { Person("Lautaro", 1377) },
            "DEMO86R1" => new[] { Person("UnstoppableStreletsy", 1588) },
            "DEMO86X2" => new[] { Person("Boyero", 1183), Person("Tamerlán", 1498), Person("Quilmes", 1322), Person("Perico", 1090) },
            "DEMO86T8" => new[]
            {
                Person("Hidalgo", 1241), Person("Cazadora", 1366), Person("Baquiano", 1147), Person("Milenka", 1419),
                Person("Ariete", 1208), Person("Nahuel", 1290), Person("Churrasco", 1032),
            },
            _ => Array.Empty<ListedMember>(),
        };
        if (roomId == "DEMO86X2") some[^1].Role = "spectator";
        return some;
    }

    /// <summary>The host as one of the room's own list, as the server names them.</summary>
    private static ListedMember HostAsMember(LobbyHost h) => new()
    {
        Id = h.Id, DiscordUsername = h.DiscordUsername, DisplayName = h.DisplayName, Rating = h.Rating, RatingTeam = h.RatingTeam, Rd = h.Rd, RdTeam = h.RdTeam,
        GamesPlayed = h.GamesPlayed, GamesPlayedTeam = h.GamesPlayedTeam, InPlacement = h.InPlacement, InPlacementTeam = h.InPlacementTeam,
        LadderRank = h.LadderRank, LadderRankTeam = h.LadderRankTeam,
    };

    internal const string Wol = "wol";
    internal const string HundredDays = "hundred-days";
    internal const string Improvement = "improvement-mod";
    internal const string OtherVersionId = "DEMO86V5";

    /// <summary>Seven rooms: Join, Join (password), Install mod, Tell me, Check my copy, Watch/Full
    /// (observers), and Full.</summary>
    internal static List<LobbySummary> Rooms(DateTime now)
    {
        LobbySummary Room(string id, string title, string mod, bool competitive, int current, int max,
            string host, double? rating, int minutes, string status = "open", bool isPrivate = false,
            int spectatorSlots = 0, int spectators = 0, int? placementPlayed = null, int startedMinutes = 0,
            int rules = LanAutoStartArgs.Standard)
        {
            var room = new LobbySummary
            {
                Id = id,
                Title = title,
                ModId = mod,
                ModCombinedHash = id == OtherVersionId ? "DEMO-OTHER-VERSION" : MyHash,
                Competitive = competitive,
                GameRules = rules,
                CurrentPlayers = current,
                MaxPlayers = max,
                SpectatorSlots = spectatorSlots,
                SpectatorsPresent = spectators,
                IsPrivate = isPrivate,
                Status = status,
                CreatedAt = now.AddMinutes(-minutes).ToString("yyyy-MM-dd HH:mm:ss"),
                StartedAt = status == "in_game" ? now.AddMinutes(-startedMinutes).ToString("yyyy-MM-dd HH:mm:ss") : null,
                Host = new LobbyHost
                {
                    Id = "demo-" + host,
                    DiscordUsername = host,
                    DisplayName = host,
                    Rating = rating,
                    RatingTeam = rating,
                    Rd = 80,
                    RdTeam = 80,
                    GamesPlayed = placementPlayed ?? 40,
                    GamesPlayedTeam = placementPlayed ?? 40,
                    InPlacement = placementPlayed != null,
                    InPlacementTeam = placementPlayed != null,
                    // A place that follows the rating; 0 while being placed, as the server sends it.
                    LadderRank = placementPlayed != null ? 0 : rating is not double r ? null : r >= 1600 ? 4 : r >= 1400 ? 9 : 22,
                    LadderRankTeam = placementPlayed != null ? 0 : rating is not double rt ? null : rt >= 1600 ? 6 : rt >= 1400 ? 12 : 25,
                },
            };
            room.Members = OthersIn(id).Prepend(HostAsMember(room.Host!)).ToList();
            return room;
        }

        return new List<LobbySummary>
        {
            Room("DEMO86K1", "WoL 1v1 · mapas ESOC", Wol, true, 1, 2, "Kaiser", 1630, 4),
            Room("DEMO86P3", "Práctica 3v3 de la casa", Wol, false, 3, 6, "Rioplatense", 1288, 7, isPrivate: true),
            // Two rooms with rules other than Standard, so the chip can be seen. Never on a Wars of
            // Liberty room: that mod offers no treaties.
            Room("DEMO86N2", "Napoleónicas 2v2", HundredDays, false, 2, 4, "Malinche", null, 3, placementPlayed: 3,
                rules: LanAutoStartArgs.Treaty20),
            Room("DEMO86R1", "Revancha", Wol, true, 2, 2, "Almirante", 1402, 20, status: "in_game", startedMinutes: 14),
            Room(OtherVersionId, "Mapas nuevos 1v1", Wol, true, 1, 2, "Bicorne", 1318, 2),
            Room("DEMO86X2", "Exhibición 2v2", Wol, false, 5, 6, "Aluclown", 1541, 9, spectatorSlots: 2, spectators: 1),
            Room("DEMO86T8", "Todos contra todos", Improvement, false, 8, 8, "Zanjón", 1190, 12,
                rules: LanAutoStartArgs.KingOfTheHill),
        };
    }

    /// <summary><see cref="Rooms"/> with Kaiser's and Rioplatense's for their friends only: the first is
    /// a friend of the sample's player (<see cref="PreviewSocialApi"/>), the second is not.</summary>
    internal static List<LobbySummary> FriendRooms(DateTime now)
    {
        var rooms = Rooms(now);
        foreach (var r in rooms.Where(r => r.Id is "DEMO86K1" or "DEMO86P3"))
        {
            r.FriendsOnly = true;
            r.IsPrivate = false;
        }
        return rooms;
    }

    /// <summary>Somebody with few team matches, or none: no rating is sent, only how many.</summary>
    private static ListedMember NewToTeams(string name, double rating, int games)
    {
        var p = Person(name, rating);
        (p.RatingTeam, p.RdTeam, p.LadderRankTeam, p.GamesPlayedTeam, p.InPlacementTeam) = (games > 0 ? null : 1500, null, 0, games, games > 0);
        return p;
    }

    /// <summary><see cref="Rooms"/> with the exhibition being played, so the two teams can be seen, and a
    /// ranked 2v2 whose four players are at every stage of the team ladder.</summary>
    internal static List<LobbySummary> LiveRooms(DateTime now)
    {
        var rooms = Rooms(now);
        var live = rooms.First(r => r.Id == "DEMO86X2");
        live.Status = "in_game";
        live.StartedAt = now.AddMinutes(-18).ToString("yyyy-MM-dd HH:mm:ss");
        var players = live.Members!.Where(m => m.Role == "player").ToList();
        for (var i = 0; i < players.Count; i++) players[i].Team = i < 2 ? 1 : 2;
        var four = new List<ListedMember> { NewToTeams("Bicorne", 1318, 2), NewToTeams("Lautaro", 1377, 0), Person("Cuzco", 1455), Person("Siux", 1344) };
        for (var i = 0; i < 4; i++) four[i].Team = i < 2 ? 1 : 2;
        rooms.Add(new LobbySummary
        {
            Id = "DEMO86L4", Title = "Wars of Liberty · Ranked 2v2", ModId = Wol, ModCombinedHash = MyHash, Competitive = true, CurrentPlayers = 4, MaxPlayers = 4,
            Status = "in_game", CreatedAt = now.AddMinutes(-6).ToString("yyyy-MM-dd HH:mm:ss"), StartedAt = now.AddMinutes(-2).ToString("yyyy-MM-dd HH:mm:ss"),
            Host = four[0], Members = four,
        });
        return rooms;
    }

    /// <summary>The list of design 172: the room the viewer observes, one with a seat left to observe, one
    /// full in every way, one whose seat to observe is free with everybody there, and ordinary ones.</summary>
    internal static List<LobbySummary> WatchedRooms(DateTime now, bool playing)
    {
        LobbySummary Room(string id, string title, bool competitive, int seats, int watch, int minutes, ListedMember[] players, params ListedMember[] watching)
        {
            foreach (var w in watching) w.Role = "spectator";
            return new LobbySummary
            {
                Id = id, Title = title, ModId = Wol, ModCombinedHash = MyHash, Competitive = competitive, MaxPlayers = seats + watch, SpectatorSlots = watch,
                CurrentPlayers = players.Length + watching.Length, SpectatorsPresent = watching.Length, Status = "open", Host = players[0],
                CreatedAt = now.AddMinutes(-minutes).ToString("yyyy-MM-dd HH:mm:ss"), Members = players.Concat(watching).ToList(),
            };
        }
        var mine = Room("DEMO172A", "Wars of Liberty · Casual", false, 2, 1, 22, new[] { Person("Kaiser", 1630), Person("Tordo", 1694) }, Person("Gorgorito12", 1612, ViewerId));
        if (playing) (mine.Status, mine.StartedAt) = ("in_game", now.AddMinutes(-21).AddSeconds(-53).ToString("yyyy-MM-dd HH:mm:ss"));
        return new List<LobbySummary>
        {
            mine,
            Room("DEMO172B", "Equipos de Bicorne", false, 4, 2, 4, new[] { Person("Bicorne", 1318), Person("Almirante", 1402), Person("Charrúa", 1498), Person("Cuzco", 1455) }, Person("Malinche", 1210)),
            Room("DEMO172C", "Sin prisa", false, 2, 2, 6, new[] { Person("Boyero", 1183), Person("Quilmes", 1322) }, Person("Bruma", 1240), Person("Ombú", 1277)),
            Room("DEMO172D", "Wars of Liberty · Ranked 1v1", true, 2, 1, 2, new[] { Person("Aluclown", 1541), Person("El Taita", 1262) }),
            Room("DEMO172E", "Wars of Liberty · Ranked 3v3", true, 6, 1, 9, new[] { Person("Zanjón", 1190), Person("Lautaro", 1377), Person("Hidalgo", 1241), Person("Nahuel", 1290), Person("Milenka", 1419), Person("Perico", 1090) }, Person("Tamerlán", 1498)),
            Room("DEMO172F", "Wars of Liberty · Ranked 1v1", true, 2, 0, 1, new[] { Person("Siux", 1344) }),
        };
    }

    /// <summary><see cref="Rooms"/> with one more: the sample player's own, casual, for four, just opened.</summary>
    internal static List<LobbySummary> WithMyRoom(DateTime now)
    {
        var rooms = Rooms(now);
        rooms.Insert(0, new LobbySummary
        {
            Id = "DEMO86ME", Title = "Partida de la noche", ModId = Wol, ModCombinedHash = MyHash, CurrentPlayers = 1, MaxPlayers = 4, Status = "open",
            CreatedAt = now.AddSeconds(-132).ToString("yyyy-MM-dd HH:mm:ss"), Host = Viewer, Members = new List<ListedMember> { HostAsMember(Viewer) },
        });
        return rooms;
    }

    /// <summary>The seven hosts of the <see cref="Scenario.Teams"/> sample, lowest rank first: the
    /// team rating, the place, and how many rated team games.</summary>
    internal static IReadOnlyList<(string Login, double Rating, int Rank, int Games)> TeamHosts { get; } = new[]
    {
        ("Malinche", 1500.0, 0, 0),
        ("Bicorne", 1500.0, 0, 2),
        ("Rioplatense", 1150.0, 31, 40),
        ("Zanjón", 1288.0, 22, 40),
        ("Almirante", 1541.0, 12, 40),
        ("Aluclown", 1702.0, 4, 40),
        ("Kaiser", 1823.0, 1, 40),
    };

    /// <summary>A ranked 2v2 hosted by each of <see cref="TeamHosts"/>.</summary>
    internal static List<LobbySummary> TeamRooms(DateTime now)
    {
        var rooms = new List<LobbySummary>();
        foreach (var (login, rating, rank, games) in TeamHosts)
        {
            rooms.Add(new LobbySummary
            {
                Id = "DEMOTEAM" + rooms.Count,
                Title = "WoL 2v2 · " + login,
                ModId = Wol,
                ModCombinedHash = MyHash,
                Competitive = true,
                CurrentPlayers = 3,
                MaxPlayers = 4,
                Status = "open",
                CreatedAt = now.AddMinutes(-rooms.Count - 1).ToString("yyyy-MM-dd HH:mm:ss"),
                Host = new LobbyHost
                {
                    Id = "demo-" + login,
                    DiscordUsername = login,
                    DisplayName = login,
                    RatingTeam = rating,
                    RdTeam = 80,
                    GamesPlayedTeam = games,
                    LadderRankTeam = rank,
                },
            });
        }
        return rooms;
    }

    /// <summary>The community's latest matches, for the middle card under the list.</summary>
    internal static List<CommunityMatch> RecentMatches(DateTime now)
    {
        CommunityMatch M(int i, string a, string b, string map, int minutes, int hoursAgo) => new()
        {
            Id = "demo86m" + i,
            ModId = Wol,
            MapName = map,
            DurationSeconds = minutes * 60,
            Competitive = true,
            ReportedAt = now.AddHours(-hoursAgo).ToString("o"),
            Participants = new List<MatchHistoryParticipant>
            {
                new() { UserId = "demo-" + a, DisplayName = a, Result = 1 },
                new() { UserId = "demo-" + b, DisplayName = b, Result = 0 },
            },
        };
        return new List<CommunityMatch>
        {
            M(0, "Kaiser", "UnstoppableStreletsy", "ESOC_Florida", 24, 22),
            M(1, "Aluclown", "El Taita", "ESOC_Yukon", 27, 26),
            M(2, "Kaiser", "UnstoppableStreletsy", "ESOC_Hudson Bay", 31, 50),
        };
    }

    /// <summary>The players on line beside the list.</summary>
    internal static IReadOnlyList<(string Login, double Rating, string Status)> Online { get; } = new[]
    {
        ("Kaiser", 1630.0, "online"),
        ("Aluclown", 1541.0, "in_game"),
        ("Rioplatense", 1288.0, "online"),
        ("Malinche", 1210.0, "online"),
        ("Bicorne", 1318.0, "online"),
        ("Siux", 1344.0, "online"),
        ("Cuzco", 1455.0, "online"),
        ("Charrúa", 1498.0, "online"),
    };

    /// <summary>The global chat: who said what, how many minutes ago.</summary>
    internal static IReadOnlyList<(string Login, string Body, int MinutesAgo)> Chat { get; } = new[]
    {
        ("Kaiser", "¿Alguien para un 1v1 en mapas ESOC?", 9),
        ("Malinche", "En un rato abro un 2v2 de Hundred Days", 6),
        ("Bicorne", "Subí mapas nuevos, prueben", 3),
        ("Rioplatense", "La práctica de 3v3 tiene contraseña: pídanla por privado", 1),
    };
}
