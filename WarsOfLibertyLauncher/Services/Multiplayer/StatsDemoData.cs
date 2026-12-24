using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// A community's worth of fabricated statistics, so the STATS tab can be looked at.
///
/// <para>Sibling of <see cref="TournamentDemoData"/> and it exists for a sharper version of the
/// same problem. A bracket at least becomes visible once sixteen people play fifteen games; the
/// full civilization table needs <b>hundreds of rated matches carrying a civilization</b>, and
/// this community has none at all yet — the launcher only started recording them. So the filled
/// state of this page could not be judged today by any amount of playing, and the redesign of
/// it would have shipped unseen.</para>
///
/// <para>Pure and WPF-free, like the tournament fixture, so its shape can be pinned by tests.
/// The map names deliberately carry pack prefixes, because turning
/// <c>ESOC_Fertile Crescent</c> into a name and a label is one of the things being looked
/// at.</para>
/// </summary>
internal static partial class StatsDemoData
{
    /// <summary>How long a window the fabricated totals claim to cover. Matches the server's
    /// own <c>ACTIVITY_WINDOW_DAYS</c>, so the header reads as it would in life.</summary>
    private const int WindowDays = 30;

    /// <summary>
    /// A second mod with a handful of matches, and it is the point of the whole fixture.
    ///
    /// <para><b>One mod cannot demonstrate a per-mod filter.</b> With a single mod in the data
    /// a broken filter and a working one draw exactly the same page, so the thing this
    /// preview exists to check would be unverifiable. These rows are small on purpose: a
    /// second mod that looked like the first would hide an off-by-one just as well.</para>
    /// </summary>
    internal const string SecondModId = "improvement-mod";

    internal const string PrimaryModId = "wol";

    private static readonly (string Map, int Matches)[] SecondModMaps =
    {
        ("ESOC_Yucatan", 5),
        ("Great_Plains", 2),
        ("Bayou", 1),
    };

    private static readonly (string Civ, int Played, int Wins, int Losses)[] SecondModCivs =
    {
        ("Chinos", 6, 4, 2),
        ("Otomanos", 5, 2, 3),
        ("Rusos", 2, 1, 1),
    };

    /// <summary>
    /// The team ladder, and only for the first mod.
    ///
    /// <para><b>That asymmetry is the fixture.</b> The switch is supposed to disappear for a mod
    /// with no team games, and a preview where both mods had them could not show that happening.
    /// Picking the second mod with the switch on Teams also exercises the fallback, which is the
    /// one path that is otherwise invisible until a real community hits it.</para>
    /// </summary>
    internal static bool HasTeamData(string? modId)
        => !IsSecond(modId);

    /// <summary>The version this launcher would have installed, and the one before it. The server sends a
    /// row per civilization AND per version, and the page adds them up unless it is asked for one.</summary>
    internal const string VersionNow = "demo", VersionBefore = "demo-old";

    /// <summary>What the preview says is installed here. Nothing for the second mod, so the choice of
    /// version can be seen both there and gone.</summary>
    internal static string? InstalledVersion(string? modId) => IsSecond(modId) ? null : VersionNow;

    private static bool IsSecond(string? modId) => string.Equals(modId, SecondModId, System.StringComparison.OrdinalIgnoreCase);
    private static bool IsTeam(string? mode) => string.Equals(mode, "team", System.StringComparison.Ordinal);

    /// <summary>The placement lengths (rating v3): 10 rated matches in 1v1, 5 in teams.</summary>
    internal const int PlacementDefault = 10;
    internal const int PlacementTeam = 5;

    /// <summary>
    /// A ladder for the Clasificación page (design 55a) and its rank badges. Rating v3: ordered by
    /// ELO, highest first; everybody on it has finished placement (10 rated matches in 1v1, 5 in
    /// teams). Twelve players, the count the design draws, with the states the page has to show:
    /// a flame streak (3+), a plain one (1-2), none, an INACTIVE player who keeps his place, and
    /// the viewer's own row (<see cref="ViewerId"/>).
    /// </summary>
    internal static List<LeaderboardRow> DemoLadder(bool team = false)
    {
        // Peak: the highest ELO since placement, never under the rating — equal to it for a player
        // at his best right now. The viewer's 1720 is the "Peak" his Profile prints.
        var players = team
            ? new (string Name, double Rating, int Wins, int Losses, int Streak, bool Inactive, double Peak)[]
            {
                ("Kaiser", 1702, 14, 6, 4, false, 1730),
                ("Geaf_Argento", 1655, 11, 7, 0, false, 1671),
                ("Lincoln", 1598, 9, 6, 2, false, 1622),
                ("Siux", 1561, 8, 8, 1, false, 1561),
                ("Menelik", 1530, 5, 4, 0, true, 1575),
                ("Alucard", 1488, 6, 9, 0, false, 1519),
            }
            : new (string Name, double Rating, int Wins, int Losses, int Streak, bool Inactive, double Peak)[]
            {
                ("Geaf_Argento", 1823, 41, 19, 6, false, 1851),
                ("Aluclown", 1771, 38, 24, 0, false, 1802),
                ("NathanR06", 1744, 22, 13, 3, false, 1744),
                ("Gommiustan", 1702, 30, 21, 1, false, 1739),
                ("Kaiser", 1688, 19, 14, 0, true, 1760),
                ("Gorgorito12", 1612, 15, 11, 2, false, ViewerPeak),
                ("UnstoppableStreletsy", 1590, 18, 17, 0, false, 1633),
                ("El Taita", 1574, 12, 12, 0, true, 1648),
                ("Maluma", 1548, 14, 16, 4, false, 1561),
                ("Siux", 1520, 11, 13, 0, false, 1587),
                ("Alucard", 1497, 9, 14, 1, false, 1530),
                ("Jose Bareiro", 1455, 8, 17, 0, false, 1502),
            };
        var now = System.DateTime.UtcNow;
        return players.Select((p, i) => new LeaderboardRow
        {
            TopCivs = TopCivsOf(p.Name, p.Wins + p.Losses, i),
            Rank = i + 1,
            UserId = "demo-" + p.Name,
            DiscordUsername = p.Name,
            DisplayName = p.Name,
            Rating = p.Rating,
            Rd = 70 + i * 4,
            GamesPlayed = p.Wins + p.Losses,
            Wins = p.Wins,
            Losses = p.Losses,
            RatedWins = p.Wins,
            RatedLosses = p.Losses,
            Streak = p.Streak,
            Inactive = p.Inactive,
            LastRatedAt = (p.Inactive ? now.AddDays(-34 - i) : now.AddDays(-1 - i % 3))
                .ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            RatingPeak = p.Peak,
            RatingPeakAt = (!team && "demo-" + p.Name == ViewerId
                    ? ViewerPeakAt(now)
                    : now.AddDays(-9 - i * 11))
                .ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
        }).ToList();
    }

    /// <summary>The three civilizations a player uses the most: most of their matches with the first. The
    /// viewer's first is the one the page marks as theirs.</summary>
    private static List<PlayerTopCiv> TopCivsOf(string name, int games, int place)
    {
        var civs = "demo-" + name == ViewerId
            ? new[] { "Argentines", "Mexicans", "Ethiopians" }
            : Enumerable.Range(0, 3).Select(k => CivsNow[(place * 3 + k * 5) % 16].Civ).Distinct().ToArray();
        return civs.Select((c, k) => new PlayerTopCiv { Civ = c, Played = System.Math.Max(1, games * (5 - 2 * k) / 9) }).ToList();
    }

    /// <summary>The viewer's 1v1 peak and the day he reached it — the ladder's row and the
    /// Profile's "Peak" read these same two, so the two screens of the preview agree.</summary>
    internal const double ViewerPeak = 1720;

    internal static System.DateTime ViewerPeakAt(System.DateTime now)
        => new(now.Year, 8, 12, 20, 0, 0, System.DateTimeKind.Utc);

    /// <summary>The viewer the preview draws as "you" — one ranked row and one placement row
    /// would contradict each other, so the viewer is ranked in 1v1 and placing in teams.</summary>
    internal const string ViewerId = "demo-Gorgorito12";

    /// <summary>
    /// The players still being placed (design 55a): at the end of the same table, most matches
    /// first, then by name — the server's order. One of them is on a streak, so the dimmed pill
    /// shows.
    /// </summary>
    internal static List<PlacementRow> DemoPlacement(bool team = false)
    {
        var players = team
            ? new (string Name, double Rating, int Played, int Streak)[]
            {
                ("Bai Yu Feng", 1520, 2, 2),
                ("Gorgorito12", 1534, 2, 0),
                ("Kanchay", 1490, 1, 0),
            }
            : new (string Name, double Rating, int Played, int Streak)[]
            {
                ("Menelik", 1490, 6, 3),
                ("Kanchay", 1561, 4, 0),
                ("Lincoln", 1402, 2, 0),
            };
        int required = team ? PlacementTeam : PlacementDefault;
        return players.Select(p => new PlacementRow
        {
            UserId = "demo-" + p.Name,
            DiscordUsername = p.Name,
            DisplayName = p.Name,
            Rating = p.Rating,
            Rd = 260,
            PlacementPlayed = p.Played,
            PlacementRequired = required,
            Streak = p.Streak,
        }).ToList();
    }

    internal static CommunityStats Community(string? modId = null, string? mode = null)
    {
        bool second = IsSecond(modId), team = IsTeam(mode);
        var maps = second ? SecondModMaps : Maps;
        // MORE than the maps add up to, and that gap is a real state worth drawing: a match whose
        // recording could not be read carries no map name at all. The team ladder is a tenth of the
        // community, and it has to DIFFER: with the same totals under both switches, a mode that
        // never reached /stats/community would draw an identical page and pass.
        int matches = second ? maps.Sum(m => m.Matches) + 2 : team ? 34 : 325;

        return new CommunityStats
        {
            GeneratedAt = "",
            MinDecided = PlacementDefault,
            PlacementRequired = new PlacementRequirement { Default = PlacementDefault, Team = PlacementTeam },
            Leaderboard = DemoLadder(),
            RankedPlayers = DemoLadder().Count,
            LeaderboardPlacement = DemoPlacement(),
            PlacementPlayers = DemoPlacement().Count,
            LeaderboardTeam = DemoLadder(team: true),
            RankedPlayersTeam = DemoLadder(team: true).Count,
            // The server hides placed players with no rated match in N days (2026-11-18). 60 here,
            // past the 30 of the INACTIVE tag, so the sample's tagged rows can still be listed.
            InactiveHidden = 3, InactiveHiddenTeam = 1, InactiveDays = 60, InactiveDaysTeam = 60,
            LeaderboardTeamPlacement = DemoPlacement(team: true),
            PlacementPlayersTeam = DemoPlacement(team: true).Count,
            RecentMatches = new List<CommunityMatch>(),
            Mod = modId ?? PrimaryModId,
            Mode = team ? "team" : "default",
            Totals = new CommunityTotals
            {
                WindowDays = WindowDays,
                // Only 2v2 and 3v3, never 4v4: the server refuses to rate an eight-player
                // match as a team game, so it never carries the mode this page is scoped to.
                // A fixture with a 4v4 in it would be showing a row real data cannot produce.
                TeamFormats = team
                    ? new List<FormatCount>
                    {
                        new() { Players = 4, Matches = 25 },
                        new() { Players = 6, Matches = 9 },
                    }
                    : new List<FormatCount>(),
                Matches = matches,
                // About four in five count. A fixture where nearly none did would put the
                // card in a state no healthy community is ever in, and one where all of them
                // did would leave it with nothing to say.
                Rated = second ? 7 : team ? 30 : 281,
                UnratedTopReason = "no_decided_result",
                UnratedTopReasonMatches = second ? 2 : team ? 3 : 31,
                MatchesPerDay = BuildPerDay(second, team),
                PlayersWindowDays = 7,
                Players = second ? 4 : team ? 19 : 37,
                // Team games are played on fewer maps, and the counts have to fit inside the
                // smaller total above rather than contradict it on the same screen.
                TopMaps = maps.Take(team ? 4 : maps.Length)
                    .Select((m, i) => new MapCount
                    {
                        Map = m.Map,
                        Matches = team ? System.Math.Max(1, m.Matches / 6) : m.Matches,
                    }).ToList(),
                TopMap = maps[0].Map,
                TopMapMatches = team ? System.Math.Max(1, maps[0].Matches / 6) : maps[0].Matches,
            },
            Activity = new ActivityBuckets
            {
                Source = "lobbies_created",
                WindowDays = WindowDays,
                Timezone = "UTC",
                Total = ByHour.Sum(),
                Hours = ByHour.Select((c, h) => new ActivityHour
                {
                    Hour = h,
                    Count = second ? c / 4 : c,
                }).ToList(),
            },
        };
    }

    private static List<DayCount> BuildPerDay(bool second, bool team)
    {
        var today = System.DateTime.UtcNow.Date;
        var days = new List<DayCount>();
        for (int i = 0; i < PerDay.Length; i++)
        {
            int n = team ? TeamPerDay[i] : second ? PerDay[i] / 12 : PerDay[i];
            // Days with nothing are simply absent, exactly as the server sends them.
            if (n <= 0) continue;
            days.Add(new DayCount
            {
                Day = today.AddDays(i - PerDay.Length + 1).ToString("yyyy-MM-dd"),
                Matches = n,
            });
        }
        return days;
    }

    /// <summary>The filled civilization table, a row per civilization and per version.</summary>
    internal static CivStatsResponse CivStats(string? modId = null, string? mode = null)
    {
        bool second = IsSecond(modId), team = IsTeam(mode);
        CivStatEntry Row(string version, string civ, int played, int wins, int losses, int minutes) => new()
        {
            ModId = modId ?? PrimaryModId, ModVersion = version, Civ = civ, Played = played, Wins = wins, Losses = losses, AvgSeconds = minutes * 60,
        };

        var rows = second
            ? SecondModCivs.Select(c => Row(VersionNow, c.Civ, c.Played, c.Wins, c.Losses, 17))
            : (team ? TeamCivsNow : CivsNow).Select(c => Row(VersionNow, c.Civ, c.Played, c.Wins, c.Losses, c.Minutes))
                .Concat((team ? TeamCivsBefore : CivsBefore).Select(c => Row(VersionBefore, c.Civ, c.Played, c.Wins, c.Losses, c.Minutes)));

        return new CivStatsResponse
        {
            GeneratedAt = "",
            Mod = modId ?? PrimaryModId,
            Mode = team ? "team" : "default",
            // COUNTED by the server, not derived by halving rows: a civilization can fail to resolve for
            // one side of a match and not the other.
            RatedMatchesWithCiv = second ? 9 : team ? 74 : 486,
            RatedMatches = second ? 13 : team ? 80 : 512,
            Civs = rows.ToList(),
        };
    }

    /// <summary>
    /// The empty civilization table, which is the state this community is ACTUALLY in.
    ///
    /// <para>9a of the handoff. Kept as a scenario of its own because the empty state is not a
    /// degenerate case here, it is today: the explanation it carries is the whole content of
    /// that half of the page for the next few months.</para>
    /// </summary>
    internal static CivStatsResponse NoCivStats(string? modId = null) => new()
    {
        GeneratedAt = "",
        Mod = modId ?? PrimaryModId,
        RatedMatchesWithCiv = 0,
        RatedMatches = 34,
        Civs = new List<CivStatEntry>(),
    };

    /// <summary>
    /// Civilization against civilization, a row per pair and per version. In team games also who was played
    /// WITH, which is another set of pairs: a preview that repeated one in the other would hide a query
    /// joining on the wrong side.
    /// </summary>
    internal static MatchupsResponse Matchups(string? modId = null, string? mode = null)
    {
        bool second = IsSecond(modId), team = IsTeam(mode);
        MatchupEntry Pair(string version, (string A, string B, int Played, int WinsA, int LossesA) p) => new()
        {
            ModId = modId ?? PrimaryModId, ModVersion = version, CivA = p.A, CivB = p.B, Played = p.Played, WinsA = p.WinsA, LossesA = p.LossesA,
        };

        var rivals = second
            ? new[] { Pair(VersionNow, ("Chinos", "Otomanos", 3, 2, 1)) }
            : team ? TeamPairs.Select(p => Pair(VersionNow, p))
            : PairsNow.Select(p => Pair(VersionNow, p)).Concat(PairsBefore.Select(p => Pair(VersionBefore, p)));
        return new MatchupsResponse
        {
            GeneratedAt = "",
            Mode = team ? "team" : "default",
            Matchups = rivals.ToList(),
            Allies = team && !second ? TeamAllies.Select(p => Pair(VersionNow, p)).ToList() : new List<MatchupEntry>(),
        };
    }

    /// <summary>
    /// A community the size of the real one: 45 civilizations and the server's cap of 600 pairs,
    /// split across two versions of the mod as the server sends them (one row per pair AND per
    /// version). It is what made the Statistics page slow and endless, so it is what the page is
    /// measured and tested against (<c>--demo-stats=big</c>).
    /// </summary>
    internal static MatchupsResponse BigMatchups(string? modId = null)
    {
        var civs = CivsNow.Take(15).Select(c => c.Civ)
            .Concat(Enumerable.Range(1, 30).Select(i => "Civilization" + i))
            .ToList();
        var rows = new List<MatchupEntry>();
        int n = 0;
        for (int a = 0; a < civs.Count && rows.Count < 600; a++)
        for (int b = a + 1; b < civs.Count && rows.Count < 600; b++)
        {
            n++;
            int played = 1 + (n * 7919) % 23;
            int wins = (n * 31) % (played + 1);
            rows.Add(new MatchupEntry
            {
                ModId = modId ?? PrimaryModId,
                ModVersion = n % 2 == 0 ? "demo-a" : "demo-b",
                CivA = civs[a],
                CivB = civs[b],
                Played = played,
                WinsA = wins,
                LossesA = played - wins,
            });
        }
        return new MatchupsResponse { GeneratedAt = "", Mode = "default", Matchups = rows, Allies = new List<MatchupEntry>() };
    }

    /// <summary>
    /// Which cards people BRING. Never "play": no recording carries the card that was played,
    /// and the launcher and the backend both say so in those words.
    /// </summary>
    internal static DeckStatsResponse Decks(string? modId = null)
    {
        bool second = IsSecond(modId);
        var cards = second
            ? new (string Civ, string Card, int Players)[]
            {
                ("Chinos", "YPHCExpandedTradingPost", 2),
                ("Chinos", "HCAdmirality", 1),
                ("Otomanos", "HCAdmirality", 1),
                ("Otomanos", "HCShipBalloons", 1),
            }
            // Real cards of real civilizations: an invented name could only ever draw a grey tile, with
            // no picture, no number and no age.
            : DeckCards.SelectMany(d => d.Cards.Select(c => (d.Civ, c.Card, c.Players)));

        return new DeckStatsResponse
        {
            GeneratedAt = "",
            Mod = modId ?? PrimaryModId,
            // Counted, never summed from the rows: one person carries many cards, so adding
            // the column up would report a multiple of the real headcount.
            Contributors = second ? 2 : 29,
            Cards = cards.Select(c => new DeckCardEntry
            {
                ModId = modId ?? PrimaryModId,
                Civ = c.Civ,
                Card = c.Card,
                Players = c.Players,
            }).ToList(),
        };
    }

    /// <summary>The player's own decks of a civilization, for the comparison: two cards in three of the
    /// ones its players repeat, for the civilizations the viewer plays.</summary>
    internal static IReadOnlyCollection<string>? OwnCards(string? modId, string civ)
    {
        if (IsSecond(modId)) return null;
        // The page names it as the mod does, or by its internal name while the mod's names are unread.
        var inner = civ == "Argentines" ? "Argentineans" : civ;
        return inner is "Argentineans" or "Mexicans" or "Ethiopians"
            ? DeckCards.First(d => d.Civ == inner).Cards.Where((_, i) => i % 3 != 1).Select(c => c.Card).ToList()
            : null;
    }

    /// <summary>Matches of a civilization with a recording, latest first: the opponents are whoever it met.</summary>
    internal static IReadOnlyList<CommunityMatch> Games(string? modId, string civ)
    {
        if (IsSecond(modId)) return System.Array.Empty<CommunityMatch>();
        var now = System.DateTime.UtcNow;
        var players = new[] { "Gorgorito12", "Aluclown", "Siux", "Malinche", "Kaiser", "El Taita" };
        return PairsNow.Where(p => p.A == civ || p.B == civ).Take(4).Select((p, i) => new CommunityMatch
        {
            Id = $"demo-watch-{civ}-{i}",
            ModId = modId ?? PrimaryModId,
            MapName = Maps[i].Map,
            DurationSeconds = 1100 + i * 170,
            ReportedAt = now.AddDays(-i).AddMinutes(-20).ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            Competitive = true,
            Rated = true,
            HasReplay = true,
            ReplayExpiresAt = now.AddDays(12 - i).ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            ReplaySizeBytes = 1_400_000 + i * 220_000,
            Participants = new List<MatchHistoryParticipant>
            {
                Player(players[i], p.A, 1),
                Player(players[(i + 1) % players.Length], p.B, 0),
            },
        }).ToList();

        static MatchHistoryParticipant Player(string name, string civ, double result) => new()
        {
            UserId = "demo-" + name, DiscordUsername = name, DisplayName = name, Civ = civ, Result = result,
        };
    }
}
