using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The rooms of design 162, with the prototype's people, so each state can be held up against its
/// picture. The chances and the points were worked out with the server's own formula
/// (<c>src/elo/glicko2.ts</c>) by the design; nothing here is invented, and a line-up the design did
/// not work out has none.
/// </summary>
public static partial class RoomDemoData
{
    private sealed record Person162(string Id, string Name, int Rating, int Place, int Games, int Ping);

    private static readonly Person162[] People162 =
    {
        new("demo-gorgo", "Gorgo", 1480, 11, 27, 45),
        new("demo-kaiser", "Kaiser", 1300, 19, 22, 42),
        new("demo-valkiria", "Valkiria", 1700, 2, 64, 38),
        new("demo-lautaro", "Lautaro", 1560, 7, 48, 51),
        new("demo-tordo", "Tordo", 1590, 5, 31, 64),
        new("demo-halcon", "Halcón", 1410, 14, 19, 47),
    };

    /// <summary>Gorgo's side by name, his chance, and what he and Kaiser stand to win and lose.</summary>
    private static readonly (string Side, int Pct, int Win, int Loss, int KaiserWin, int KaiserLoss)[] Odds162 =
    {
        ("Gorgo+Valkiria", 71, 8, -20, 20, -8),
        ("Gorgo+Lautaro", 53, 13, -15, 15, -13),
        ("Gorgo+Kaiser", 21, 22, -6, 22, -6),
        ("Gorgo+Lautaro+Valkiria", 69, 9, -20, 20, -9),
        ("Gorgo+Kaiser+Valkiria", 46, 15, -13, 15, -13),
        ("Gorgo+Kaiser+Lautaro", 34, 19, -9, 19, -9),
        ("Gorgo+Tordo+Valkiria", 71, 8, -20, 20, -8),
        ("Gorgo+Lautaro+Tordo", 60, 11, -17, 17, -11),
        ("Gorgo+Kaiser+Tordo", 37, 18, -10, 18, -10),
        ("Gorgo+Halcón+Valkiria", 56, 12, -16, 16, -12),
        ("Gorgo+Halcón+Lautaro", 44, 16, -12, 12, -16),
        ("Gorgo+Halcón+Kaiser", 23, 22, -6, 22, -6),
        ("Gorgo+Halcón+Tordo", 46, 15, -13, 13, -15),
    };

    private static (string Side, int Pct, int Win, int Loss, int KaiserWin, int KaiserLoss)? Line162(
        IReadOnlyDictionary<string, int?> teams)
    {
        if (!teams.TryGetValue("demo-gorgo", out var his) || his == null) return null;
        var mine = teams.Where(p => p.Value == his).Select(p => p.Key).ToHashSet();
        if (mine.Count * 2 != teams.Count || teams.Any(p => p.Value is not (1 or 2))) return null;
        foreach (var line in Odds162)
        {
            var names = line.Side.Split('+');
            if (names.Length == mine.Count && names.All(n => People162.Any(p => p.Name == n && mine.Contains(p.Id)))) return line;
        }
        return null;
    }

    /// <summary>The server's odds for these teams, or null where the design has none.</summary>
    internal static RoomOdds? OddsOf(IReadOnlyDictionary<string, int?> teams)
    {
        if (Line162(teams) is not { } line) return null;
        var one = teams["demo-gorgo"] == 1 ? line.Pct : 100 - line.Pct;
        return new RoomOdds { Mode = "team", Teams = new Dictionary<string, int> { ["1"] = one, ["2"] = 100 - one } };
    }

    /// <summary>What the viewer stands to win and lose with these teams.</summary>
    internal static RoomStake? StakeOf(IReadOnlyDictionary<string, int?> teams, string? viewer)
    {
        if (Line162(teams) is not { } line) return null;
        var kaiser = viewer == "demo-kaiser";
        if (!kaiser && viewer != "demo-gorgo") return null;
        var before = kaiser ? 1300 : 1480;
        var sameSide = teams["demo-gorgo"] == teams[viewer!];
        return new RoomStake
        {
            Mode = "team", Before = before,
            WinAfter = before + (kaiser ? line.KaiserWin : line.Win),
            LossAfter = before + (kaiser ? line.KaiserLoss : line.Loss),
            WinPct = sameSide ? line.Pct : 100 - line.Pct,
        };
    }

    /// <summary>The evenest of the line-ups the design worked out, for a shuffle with no server behind.</summary>
    internal static IReadOnlyDictionary<string, int?> Shuffled(IReadOnlyList<string> ids)
    {
        var best = Odds162
            .Select(l => l.Side.Split('+').Select(n => People162.First(p => p.Name == n).Id).ToHashSet())
            .Where(side => side.Count * 2 == ids.Count && side.All(ids.Contains))
            .Select(side => ids.ToDictionary(id => id, id => (int?)(side.Contains(id) ? 1 : 2)))
            .OrderBy(teams => Math.Abs(Line162(teams)!.Value.Pct - 50))
            .FirstOrDefault();
        return best ?? ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => (int?)(x.i % 2 + 1));
    }

    private static Sample Design162(string id)
    {
        var big = id == "162-3v3";
        var guest = id is "162-guest" or "162-waiting-answer" or "162-hand" or "162-countdown-hand" or "162-changed";
        var even = new Dictionary<string, int> { ["Gorgo"] = 1, ["Lautaro"] = 1, ["Valkiria"] = 2, ["Kaiser"] = 2 };
        var uneven = big
            ? new Dictionary<string, int> { ["Gorgo"] = 1, ["Lautaro"] = 1, ["Valkiria"] = 1, ["Kaiser"] = 2, ["Tordo"] = 2, ["Halcón"] = 2 }
            : new Dictionary<string, int> { ["Gorgo"] = 1, ["Valkiria"] = 1, ["Lautaro"] = 2, ["Kaiser"] = 2 };
        var watched = id == "170-countdown";
        var started = watched || id is "162-countdown" or "162-countdown-hand" or "162-playing" or "162-waiting" or "162-result";
        var teams = id is "162-none" or "162-changed" ? new() : started || id == "162-even" ? even : uneven;
        var inside = id == "162-coming" ? 2 : big ? 6 : 4;
        var seats = People162.Take(inside).Select(p => new Seat
        {
            UserId = p.Id, Login = p.Name, IsHost = p.Name == "Gorgo", Ready = started,
            Rating = p.Rating, RatingTeam = p.Rating, GamesPlayed = 40, GamesPlayedTeam = p.Games,
            LadderRank = p.Place, LadderRankTeam = p.Place, BadgeMode = "team", Ping = p.Ping,
            Team = teams.TryGetValue(p.Name, out var t) && id != "162-coming" ? t : null,
            // Whoever has no helper picks his team in the game.
            ByHand = p.Name == (guest ? id is "162-hand" or "162-countdown-hand" ? "Kaiser" : "" : id == "162-someone" ? "Lautaro" : ""),
            OldLauncher = id == "162-old-launcher" && p.Name == "Lautaro",
        }).ToList();
        if (watched) seats.Add(new Seat { UserId = "demo-tordo", Login = "Tordo", Observer = true });
        var placed = seats.Where(s => !s.Observer).ToDictionary(s => s.UserId, s => s.Team);
        var viewer = guest ? "demo-kaiser" : "demo-gorgo";
        var chat = new List<ChatSample>();
        foreach (var who in seats.Where(s => s.UserId != "demo-gorgo")) chat.Add(new(null, who.Login + " entró en la sala."));
        if (inside >= 4)
        {
            chat.Add(new("Valkiria", "Buenas. ¿Cómo hacemos los equipos?", Today(20, 31)));
            chat.Add(new("Lautaro", "Así queda muy disparejo", Today(20, 31)));
        }
        if (started) chat.Add(new(null, "Gorgo sorteó los equipos. Quedaron parejos: 53 % contra 47 %."));
        var casual = id is "162-casual" or "162-changed";
        return new Sample
        {
            Name = id, Code = "7K2M", RoomName = "Equipos de Gorgo", Seats = big ? 6 : 4, Competitive = !casual,
            SpectatorSlots = watched ? 1 : 0, Players = seats, ViewerId = viewer, Edits = id != "162-old-server", MyPing = 5, Chat = chat,
            Odds = casual ? null : OddsOf(placed), Stake = casual ? null : StakeOf(placed, viewer),
            SwapAskedBy = id == "162-asked" ? "demo-kaiser" : null,
            SwapAskedOf = id == "162-waiting-answer" ? "demo-valkiria" : null,
            FriendsOnly = id == "162-casual",
            JustChanged = id == "162-changed",
            Stage = id switch
            {
                "162-countdown" or "162-countdown-hand" or "170-countdown" => RoomStage.Countdown,
                "162-playing" => RoomStage.InGame,
                "162-waiting" => RoomStage.ResultWaiting,
                "162-result" => RoomStage.ResultRated,
                _ => null,
            },
            Result = id == "162-result"
                ? new MatchOutcomeView(MatchVerdict.Win, "wol", "ESOC Baja California", 38 * 60, 4, 1480, 1493, null, null, 15, 12, 60,
                    RecordingPath: "Record Game 12.age3Yrec", RatingMode: "team", EnteredRank: 10, LadderSize: 42,
                    FormatLabelKey: "MpFormat2v2", WinExpected: 53)
                : null,
        };
    }

    private static readonly string[] Names162 =
    {
        "162-coming", "162-none", "162", "162-even", "162-guest", "162-asked", "162-waiting-answer", "162-someone", "162-hand",
        "162-countdown", "162-countdown-hand", "162-playing", "162-waiting", "162-result", "162-3v3", "162-casual", "162-changed",
        "162-old-server", "162-old-launcher", "170-countdown",
    };
}
