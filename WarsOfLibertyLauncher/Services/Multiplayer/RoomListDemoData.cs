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
        /// <summary>Not in the prototype: 86a with two rooms for friends only, a friend's and a
        /// stranger's.</summary>
        Friends,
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
            "teams" => Scenario.Teams,
            "mention" => Scenario.Mention,
            "mentioned" => Scenario.Mentioned,
            "friends" => Scenario.Friends,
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

    internal const string Wol = "wol";
    internal const string HundredDays = "hundred-days";
    internal const string Improvement = "improvement-mod";
    internal const string OtherVersionId = "DEMO86V5";

    /// <summary>Seven rooms: Join, Join (password), Install mod, See match, Check my copy, Watch/Full
    /// (observers), and Full.</summary>
    internal static List<LobbySummary> Rooms(DateTime now)
    {
        LobbySummary Room(string id, string title, string mod, bool competitive, int current, int max,
            string host, double? rating, int minutes, string status = "open", bool isPrivate = false,
            int spectatorSlots = 0, int spectators = 0, int? placementPlayed = null, int startedMinutes = 0,
            int rules = LanAutoStartArgs.Standard)
        {
            return new LobbySummary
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
                    // The rooms row wears the host's badge again (2026-11-10): a place that follows
                    // the rating, none while placing or with no rating.
                    LadderRank = placementPlayed != null || rating is not double r ? null : r >= 1600 ? 4 : r >= 1400 ? 9 : 22,
                    LadderRankTeam = placementPlayed != null || rating is not double rt ? null : rt >= 1600 ? 6 : rt >= 1400 ? 12 : 25,
                },
            };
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
