using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The states of design 168 for the previews of the Friends window (<c>--preview-dialog=friends:n</c>…):
/// n = "Right now" with everything in it, o = a match under way in its conversation, p = the matches of
/// the two and "Rematch", q = a team match that goes on too long with somebody gone, r = one with no
/// forecast, s = somebody who just won, t = a full room, u = somebody away, v = more friends connected
/// than fit without a search, w = the player's own room with somebody inside.
/// </summary>
internal static class PreviewSocialPlay
{
    private const string Id = "demo-";
    internal const string Match = "DEMO86R1", FullRoom = "DEMO86T8", OwnRoom = "DEMOMINE";

    internal static bool Has(string variant) => variant is [>= 'n' and <= 'w'];

    internal static IEnumerable<string> MoreFriends(string variant) => variant switch
    {
        "n" or "w" => new[] { "Cuzco", "Siux", "Rioplatense" },
        "v" => new[] { "Cuzco", "Siux", "Rioplatense" }.Concat(Enumerable.Range(1, 9).Select(i => "Jugador" + i)),
        _ => Array.Empty<string>(),
    };

    internal static string? Opens(string variant) => variant switch
    {
        "o" or "q" or "r" => "Aluclown",
        "p" or "s" => "Malinche",
        "t" => "Bicorne",
        "u" => "TercioViejo",
        _ => null,
    };

    /// <summary>Whoever is somewhere else than in the other previews.</summary>
    internal static bool Moves(string variant, string userId, out PlayerPresence? at)
    {
        at = (variant, userId) switch
        {
            ("n" or "v", Id + "Kaiser" or Id + "Siux" or Id + "Cuzco") => new("idle", null),
            ("n" or "t", Id + "Bicorne") => new("in_room", FullRoom),
            ("w", Id + "Kaiser") => new("in_room", OwnRoom),
            ("w", Id + "Siux") => new("idle", null),
            ("v", _) when userId.StartsWith(Id + "Jugador", StringComparison.Ordinal) => new("idle", null),
            _ => null,
        };
        return at != null;
    }

    internal static FriendResult? Ended(string variant, string userId, DateTime nowUtc) => (variant, userId) switch
    {
        ("n", Id + "Rioplatense") => new(userId, "X1", "Revancha", "wol", true, new[] { userId }, new[] { "Siux" }, 24, nowUtc.AddMinutes(-1)),
        ("n", Id + "Malinche" or Id + "Cuzco") => new(userId, "X2", "Napole\u00F3nicas 2v2", "wol", false, new[] { Id + "Malinche", Id + "Cuzco" }, new[] { "Lautaro", "Boyero" }, 38, nowUtc.AddMinutes(-6)),
        ("s", Id + "Malinche") => new(userId, "X1", "Revancha", "wol", true, new[] { userId }, new[] { "Siux" }, 24, nowUtc.AddMinutes(-1)),
        _ => null,
    };

    internal static Task<LobbyLiveResponse> Live(string variant, DateTime nowUtc)
    {
        static LobbyLiveMember Who(string name, double rating, int team, int games = 40)
            => new() { Id = Id + name, DisplayName = name, Role = "guest", Team = team, Rating = rating, RatingTeam = rating, GamesPlayed = games, GamesPlayedTeam = games };
        var team = variant == "q";
        return Task.FromResult(new LobbyLiveResponse
        {
            Id = Match, Title = "Revancha", ModId = "wol", Competitive = true, MaxPlayers = team ? 4 : 2, SpectatorSlots = 0, Status = "in_game", Phase = "playing",
            StartedAt = nowUtc.AddMinutes(team ? -31 : -14).ToString("yyyy-MM-ddTHH:mm:ssZ"), UsualSeconds = (team ? 24 : 22) * 60,
            Members = team
                ? new() { Who("Aluclown", 1541, 1), Who("Boyero", 1183, 1), Who("Almirante", 1402, 2), Who("Lautaro", 1377, 2) }
                : new() { Who("Aluclown", 1541, 1), Who("Almirante", variant == "r" ? 0 : 1402, 2, games: variant == "r" ? 4 : 40) },
            Left = team ? new() { Id + "Boyero" } : new(),
            Odds = team ? new RoomOdds { Mode = "team", Teams = new() { ["1"] = 46, ["2"] = 54 } }
                : variant == "r" ? new RoomOdds { HiddenReason = "placement" }
                : new RoomOdds { Players = new() { [Id + "Aluclown"] = 75, [Id + "Almirante"] = 25 } },
            HeadToHead = team || variant == "r" ? null : new() { A = Id + "Almirante", B = Id + "Aluclown", AWins = 2, BWins = 3 },
        });
    }

    /// <summary>The player's own matches: with Malinche every kind there is, and three with Kaiser.</summary>
    internal static List<MatchHistoryRow> History(DateTime nowUtc)
    {
        var rows = new List<MatchHistoryRow>();
        void Played(string with, int minutesAgo, string map, int minutes, bool won, double? delta = null, bool competitive = true, bool together = false)
        {
            MatchHistoryParticipant One(string id, int team, bool wins) => new() { UserId = id, DisplayName = id.Replace(Id, ""), Team = team, Result = wins ? 1 : 0 };
            var people = new List<MatchHistoryParticipant> { One(PreviewSocialApi.Me, 1, won), One(Id + with, together ? 1 : 2, together ? won : !won) };
            if (together) people.AddRange(new[] { One(Id + "Lautaro", 2, !won), One(Id + "Boyero", 2, !won) });
            rows.Add(new MatchHistoryRow
            {
                Id = "PM" + rows.Count, ModId = "wol", MapName = map, DurationSeconds = minutes * 60, PlayerCount = people.Count, Participants = people,
                EndedAt = nowUtc.AddMinutes(-minutesAgo).ToString("yyyy-MM-ddTHH:mm:ssZ"), Team = 1, Result = won ? 1 : 0,
                Competitive = competitive, Rated = competitive, UnratedReason = competitive ? null : "not_competitive", RatingMode = together ? "team" : "default",
                RatingBefore = delta == null ? null : 1600, RatingAfter = delta == null ? null : 1600 + delta,
            });
        }
        const int day = 24 * 60;
        Played("Malinche", 43, "Patagonia", 24, won: true, delta: 9);
        Played("Kaiser", day, "Patagonia", 31, won: true, delta: 12);
        Played("Malinche", day + 20, "Andes", 41, won: true, delta: 6, together: true);
        Played("Malinche", 3 * day, "Great Plains", 18, won: false, competitive: false);
        Played("Kaiser", 4 * day, "Sonora", 22, won: false, delta: -10);
        Played("Kaiser", 6 * day, "Andes", 27, won: false, delta: -9);
        return rows;
    }
}
