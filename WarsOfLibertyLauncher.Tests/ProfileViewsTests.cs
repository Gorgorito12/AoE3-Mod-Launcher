using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// What the profile says, apart from how it draws it (designs 140 and 153): the header's
/// words, the cover, the history's chips and stretches, the two civilization tables and the streak.
/// </summary>
[Collection("wpf-and-language")]
public class ProfileViewsTests : IDisposable
{
    private readonly string _before = Strings.Language;

    public ProfileViewsTests() => Strings.SetLanguage(Strings.LangEs);

    public void Dispose() => Strings.SetLanguage(_before);

    private const string Me = "me";
    private static readonly DateTime Today = new(2026, 10, 29, 22, 0, 0);

    private static LadderStanding On(int rank, double rating, int games = 40) => new()
    {
        Rating = rating, GamesPlayed = games, LadderRank = rank, LadderSize = 24,
        PlacementPlayed = 10, PlacementRequired = 10,
    };

    private static LadderStanding Placing(int played, int required) => new()
    {
        Rating = 1520, GamesPlayed = played, LadderRank = 0, PlacementPlayed = played, PlacementRequired = required,
    };

    private static ProfileHero Hero(LadderStanding? solo, LadderStanding? team = null, bool hidden = false,
        IReadOnlyList<LeaderboardRow>? table = null, bool them = false)
        => ProfileHeroView.For(new LadderStandings { Default = solo, Team = team }, hidden, them,
            _ => null, _ => table, t => t ? 5 : 10);

    // ---------------------------------------------------------------- the header

    [Fact]
    public void TheHeaderSaysThePlaceAndHowFarTheNextBadgeIs()
    {
        var table = Enumerable.Range(1, 12).Select(i => new LeaderboardRow { Rank = i, UserId = "p" + i, Rating = 1800 - i * 25 }).ToList();
        var hero = Hero(On(8, 1577), Placing(2, 5), table: table);
        Assert.Equal(RankAge.Industrial, hero.Age);
        Assert.Equal("Puesto 8 de 24 en 1v1", hero.Line);
        Assert.Equal("Puesto 8 de 24 · 1577 ELO", hero.ShortLine);
        Assert.Equal(RankAge.Imperial, hero.Next!.NextAge);
        Assert.Equal(23, hero.Next.Points);
        // Seven stand above; 1775 to 1625 are Imperial already, so none of them is in the way.
        Assert.Equal(0, hero.Places);
        Assert.Equal("Equipos: en posicionamiento", hero.Other!.Text);
        Assert.Null(hero.Other.Age);
    }

    /// <summary>The places are the players between this one and the cut, and nothing is said when the table
    /// does not reach that far: a number made up from half a list would be wrong.</summary>
    [Fact]
    public void ThePlacesAreThePlayersInBetween_OrNothing()
    {
        var table = new[] { 1700, 1650, 1590, 1585, 1577 }
            .Select((r, i) => new LeaderboardRow { Rank = i + 1, Rating = r }).ToList();
        Assert.Equal(2, ProfileHeroView.PlacesTo(table, 5, 1600));
        Assert.Equal(0, ProfileHeroView.PlacesTo(table, 9, 1600));
        Assert.Equal(0, ProfileHeroView.PlacesTo(null, 5, 1600));
        Assert.Equal(0, ProfileHeroView.PlacesTo(table, 5, null));
    }

    [Fact]
    public void AtTheTopThereIsNoNextBadge()
    {
        var first = Hero(On(1, 1900));
        Assert.Null(first.Next);
        Assert.Equal(1, first.Fill);
        Assert.Equal("Primero de la clasificación", first.Note);
        Assert.Equal("El rango más alto que hay", Hero(On(2, 1850)).Note);
    }

    [Fact]
    public void SomebodyBeingPlacedHasNoPlaceYet()
    {
        var hero = Hero(Placing(6, 10));
        Assert.Equal(RankAge.Discovery, hero.Age);
        Assert.Equal("Posicionamiento 6 de 10 en 1v1", hero.Line);
        Assert.Equal(.6, hero.Fill);
        Assert.Equal("Te faltan 4 partidas para tener puesto", hero.Note);
        Assert.Equal("Le falta 1 partida para tener puesto", Hero(Placing(9, 10), them: true).Note);

        var nobody = Hero(null);
        Assert.Equal(RankAge.Nomad, nobody.Age);
        Assert.Null(nobody.Fill);
        Assert.Null(nobody.Other);
    }

    /// <summary>
    /// THE ONE THAT MATTERS. A rating kept private leaves no trace in somebody else's header: no badge (its
    /// age is a range of ELO), no place, no other ladder.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_APrivateRatingLeavesNoTrace()
    {
        var hero = Hero(On(8, 1577), On(3, 1640), hidden: true);
        Assert.Null(hero.Age);
        Assert.Equal(0, hero.Place);
        Assert.Null(hero.Fill);
        Assert.Null(hero.Next);
        Assert.Null(hero.Other);
        Assert.DoesNotContain(new[] { hero.Title, hero.Line, hero.ShortLine }, t => t.Any(char.IsDigit));
    }

    [Fact]
    public void TheHeaderSpeaksForTheLadderWithAPlace()
    {
        Assert.False(ProfileHeroView.SpeaksForTeams(new LadderStandings { Default = On(8, 1577), Team = On(2, 1700) }));
        Assert.True(ProfileHeroView.SpeaksForTeams(new LadderStandings { Default = Placing(3, 10), Team = On(2, 1700) }));
        Assert.True(ProfileHeroView.SpeaksForTeams(new LadderStandings { Team = Placing(3, 5) }));
        Assert.False(ProfileHeroView.SpeaksForTeams(new LadderStandings { Default = Placing(3, 10), Team = Placing(3, 5) }));
        Assert.False(ProfileHeroView.SpeaksForTeams(new LadderStandings()));
    }

    [Fact]
    public void OffTheTableForNotPlayingKeepsTheRankAndSaysWhy()
    {
        // As the server sends it: no place at all, and the reason.
        var idle = On(8, 1577);
        idle.LadderRank = null;
        idle.Inactive = true;
        idle.OffTable = "inactive";
        var hero = Hero(idle);
        Assert.Equal(RankAge.Industrial, hero.Age);
        Assert.Equal("Fuera de la tabla de 1v1 por inactividad", hero.Line);
        Assert.Equal(0, hero.Places);
        Assert.Equal(RankAge.Imperial, hero.Next!.NextAge);
        Assert.Null(hero.Note);
        idle.OffTable = null;
        Assert.Null(Hero(idle).Age);
    }

    // ---------------------------------------------------------------- the cover

    private static AchievementsResponse Medals(params (string Id, string? At)[] items) => new()
    {
        Mod = "wol",
        Groups = new List<AchievementGroup>
        {
            new() { Id = "historical_wars", Items = items.Select(i => new AchievementItem { Id = i.Id, EarnedAt = i.At }).ToList() },
        },
    };

    private static EloSnapshot Snapshot(string json) => JsonSerializer.Deserialize<EloSnapshot>(json)!;

    [Fact]
    public void TheServerSaysWhichCover_AndAnOlderOneMeansTheLastWarWon()
    {
        var medals = Medals(("war_crimean", "2026-09-01T10:00:00Z"), ("war_napoleonic", "2026-10-20T10:00:00Z"), ("war_pacific", null));
        Assert.Equal("war_crimean", ProfileCoverView.Shown(Snapshot("{\"profile_cover_shown\":\"war_crimean\"}"), medals, own: false));
        Assert.Null(ProfileCoverView.Shown(Snapshot("{\"profile_cover_shown\":null}"), medals, own: false));
        Assert.Equal("war_napoleonic", ProfileCoverView.Shown(Snapshot("{}"), medals, own: true));
        // A war this launcher has no painting for yet.
        Assert.Null(ProfileCoverView.Shown(Snapshot("{\"profile_cover_shown\":\"war_of_tomorrow\"}"), medals, own: true));
    }

    /// <summary>
    /// THE ONE THAT MATTERS. The server withholds the cover of somebody whose rating is private,
    /// because it names a medal. Guessing it from another answer would undo that.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AWithheldCoverIsNotGuessed()
    {
        var medals = Medals(("war_napoleonic", "2026-10-20T10:00:00Z"));
        Assert.Null(ProfileCoverView.Shown(Snapshot("{\"rating_private\":true}"), medals, own: false));
        Assert.Equal("war_napoleonic", ProfileCoverView.Shown(Snapshot("{\"rating_private\":true}"), medals, own: true));
    }

    [Fact]
    public void ThePickerOffersEveryPainting_TheWonOnesFirst()
    {
        var standing = Snapshot("{\"profile_cover\":\"auto\",\"profile_cover_shown\":\"war_crimean\",\"profile_covers_won\":[\"war_crimean\",\"war_pacific\"]}");
        Assert.True(ProfileCoverView.CanChoose(standing));
        Assert.False(ProfileCoverView.CanChoose(Snapshot("{}")));
        var all = ProfileCoverView.All(standing);
        Assert.Equal(AchievementArt.Ids.Count(), all.Count);
        Assert.Equal(new[] { "war_crimean", "war_pacific" }, all.Take(2).Select(c => c.Id));
        Assert.All(all.Take(2), c => Assert.True(c.Won));
        Assert.All(all.Skip(2), c => Assert.False(c.Won));
        Assert.Equal("war_crimean", Assert.Single(all, c => c.Shown).Id);
    }

    [Fact]
    public void AModIsACoverToo_AndTheUsualPictureIsMarkedWhileNoneIsUp()
    {
        const string mod = "mod:hundred-days";
        var chosen = Snapshot($"{{\"profile_cover\":\"{mod}\",\"profile_cover_shown\":\"{mod}\",\"profile_covers_won\":[\"war_crimean\"],\"profile_cover_mods\":true}}");
        Assert.Equal(mod, ProfileCoverView.Shown(chosen, null, own: false));
        Assert.Equal("hundred-days", ProfileCoverView.ModOf(mod));
        Assert.Null(ProfileCoverView.ModOf("war_crimean"));
        Assert.DoesNotContain(ProfileCoverView.All(chosen), c => c.Shown);

        var known = new[] { ("wol", "Wars of Liberty"), ("hundred-days", "Hundred Days") };
        string Up(EloSnapshot s, params (string, string)[] mods) => Assert.Single(ProfileCoverView.Mods(s, mods, "wol"), m => m.Shown).Id;
        Assert.Equal("hundred-days", Up(chosen, known));
        // Chosen on another PC whose catalog has it: here the usual picture is what is drawn.
        Assert.Equal("wol", Up(chosen, known[0]));
        Assert.Equal("wol", Up(Snapshot("{\"profile_cover\":\"auto\",\"profile_cover_shown\":null}"), known));
        var war = Snapshot("{\"profile_cover\":\"auto\",\"profile_cover_shown\":\"war_crimean\"}");
        Assert.DoesNotContain(ProfileCoverView.Mods(war, known, "wol"), m => m.Shown);
        Assert.False(ProfileCoverView.CanChooseMods(war));
        Assert.True(ProfileCoverView.CanChooseMods(chosen));
    }

    /// <summary>Folded to a row, a group still shows the one that is up: it takes the last place.</summary>
    [Fact]
    public void TheOneThatIsUpIsNeverFoldedAway()
    {
        var all = Enumerable.Range(1, 9).ToList();
        IReadOnlyList<int> Row(int up, bool open = false) => ProfileCoverView.Folded(all.Select(i => new WarCover(i.ToString(), true, i == up)).ToList(), c => c.Shown, 4, open)
            .Select(c => int.Parse(c.Id)).ToList();
        Assert.Equal(new[] { 1, 2, 3, 4 }, Row(2));
        Assert.Equal(new[] { 1, 2, 3, 7 }, Row(7));
        Assert.Equal(new[] { 1, 2, 3, 4 }, Row(0));
        Assert.Equal(all, Row(7, open: true));
    }

    // ---------------------------------------------------------------- the history

    private static MatchHistoryRow Match(string id, DateTime local, double result, bool rated = true, string mode = "default",
        string? civ = "British", params (string Id, int Team, string Civ)[] others)
    {
        if (others.Length == 0) others = new[] { ("kaiser", 1, "Russians") };
        var row = new MatchHistoryRow
        {
            Id = id, Result = result, Rated = rated, RatingMode = rated ? mode : null, Civ = civ,
            StartedAt = local.ToUniversalTime().ToString("O"), EndedAt = local.AddMinutes(30).ToUniversalTime().ToString("O"),
            Participants = new List<MatchHistoryParticipant> { new() { UserId = Me, DisplayName = "Yo", Team = 0, Civ = civ } },
        };
        row.Participants.AddRange(others.Select(o => new MatchHistoryParticipant { UserId = o.Id, DisplayName = o.Id, Team = o.Team, Civ = o.Civ }));
        return row;
    }

    private static List<MatchHistoryRow> Sample() => new()
    {
        Match("a", Today.AddHours(-1), 1),
        Match("b", Today.AddDays(-1), 0, others: ("siux", 1, "French")),
        Match("c", Today.AddDays(-3), 1, mode: "team", civ: "French",
            others: new[] { ("siux", 0, "Germans"), ("kaiser", 1, "Russians"), ("geaf", 1, "Russians") }),
        Match("d", Today.AddDays(-40), .5, rated: false),
        Match("e", new DateTime(2025, 12, 3), 0),
    };

    /// <summary>A competitive match that did not count is still competitive; one nobody knows about is only
    /// under "all".</summary>
    [Fact]
    public void AMatchIsInTheChipOfTheRoomItWasPlayedIn()
    {
        var rows = Sample();
        rows[3].Competitive = true;
        rows[3].UnratedReason = "no_decided_result";
        var cup = Match("cup", Today, 1);
        cup.Tournament = new MatchTournamentRef { Name = "Copa de septiembre" };
        var casual = Match("casual", Today, 1, rated: false);
        casual.Competitive = false;
        var older = Match("older", Today, 1, rated: false);
        older.UnratedReason = "not_competitive";
        rows.AddRange(new[] { cup, casual, older, Match("unknown", Today, .5, rated: false) });
        int Of(HistoryKind k) => ProfileHistoryView.Filter(rows, k, null, Me).Count;
        Assert.Equal((9, 4, 1, 1, 2), (Of(HistoryKind.All), Of(HistoryKind.Solo), Of(HistoryKind.Teams), Of(HistoryKind.Cup), Of(HistoryKind.Casual)));
        Assert.Equal("Competitiva · 1v1", ProfileHistoryView.KindText(rows[3]));
        Assert.Equal("Casual · 1v1", ProfileHistoryView.KindText(casual));
        Assert.Equal("1v1", ProfileHistoryView.KindText(rows[^1]));
    }

    /// <summary>Every word has to be there, and in no accent or capital; the player's own name is in every
    /// match and finds none by itself.</summary>
    [Fact]
    public void TheSearchLooksAtWhoWhatAndWhere()
    {
        var rows = Sample();
        rows[1].MapName = "ESOC_Florida";
        rows[1].Participants![1].DisplayName = "Ramón";
        rows[4].Tournament = new MatchTournamentRef { Name = "Copa de otoño" };
        string Found(string search) => string.Join(",", ProfileHistoryView.Filter(rows, HistoryKind.All, null, Me, search).Select(r => r.Id));
        Assert.Equal("b", Found("ramon"));
        Assert.Equal("b", Found("  FLORIDA  french "));
        Assert.Equal("", Found("florida russians"));
        Assert.Equal("e", Found("otono"));
        Assert.Equal("c", Found("germans"));
        Assert.Equal("", Found("yo"));
        Assert.Equal("a,b,c,d,e", Found(" "));
    }

    private static MatchHistoryRow Moved(MatchHistoryRow row, double before, double after)
    {
        (row.RatingBefore, row.RatingAfter) = (before, after);
        return row;
    }

    /// <summary>
    /// The strip and the headings add up what the matches moved, each ladder by itself, and never what the
    /// placement did.
    /// </summary>
    [Fact]
    public void TwoLaddersAreNeverAddedUp()
    {
        var placing = Moved(Match("p", Today, 1), 1500, 1600);
        placing.PlacementIndex = 3;
        var rows = new List<MatchHistoryRow>
        {
            Moved(Match("a", Today, 1), 1593, 1612), Moved(Match("b", Today, 0), 1612, 1606),
            Moved(Match("t", Today, 1, mode: "team"), 1500, 1520), placing,
        };
        var sum = ProfileHistoryView.SummaryOf(rows, Me, hidden: false)!;
        Assert.Equal((3, 1, 13, "en 1v1"), (sum.Wins, sum.Losses, sum.Elo, sum.EloNote));
        Assert.Null(sum.Percent);
        Assert.Equal("+13 en 1v1, +20 en equipos", Assert.Single(ProfileHistoryView.Stretches(rows, 99, Today)).Moves.Words);
        Assert.Equal((20, "en equipos"), (ProfileHistoryView.SummaryOf(rows.Skip(2).ToList(), Me, false)!.Elo, ProfileHistoryView.SummaryOf(rows.Skip(2).ToList(), Me, false)!.EloNote));
        // In somebody else's page with a private rating, no figure at all.
        var hidden = ProfileHistoryView.SummaryOf(rows, Me, hidden: true)!;
        Assert.Null(hidden.Elo);
        Assert.DoesNotContain(hidden.EloNote, char.IsDigit);
        Assert.Null(ProfileHistoryView.SummaryOf(new List<MatchHistoryRow>(), Me, false));
    }

    [Fact]
    public void WhatAMatchWasWorthSaysWhyWhenItIsNothing()
    {
        HistoryWorth Worth(MatchHistoryRow row) => ProfileHistoryView.WorthOf(row, Me, team => team ? 5 : 10);
        var won = Worth(Moved(Match("a", Today, 1), 1593, 1612));
        Assert.Equal(("+19", HistoryWorthTone.Gain, true), (won.Figure, won.Tone, won.Digits));
        Assert.Contains("1612", won.Note);

        var casual = Match("c", Today, 1, rated: false);
        casual.Competitive = false;
        Assert.Equal(("Sin ELO", HistoryWorthTone.Quiet), (Worth(casual).Figure, Worth(casual).Tone));

        var unread = Match("u", Today, .5, rated: false);
        (unread.Competitive, unread.UnratedReason) = (true, "no_decided_result");
        Assert.Equal((Strings.Get("MpHistoryNotCounted"), HistoryWorthTone.Amber), (Worth(unread).Figure, Worth(unread).Tone));
        Assert.False(string.IsNullOrEmpty(Worth(unread).Tip));

        var placing = Moved(Match("p", Today, 1, mode: "team"), 1500, 1534);
        placing.PlacementIndex = 2;
        Assert.Equal("2/5", Worth(placing).Figure);
        Assert.DoesNotContain("1534", Worth(placing).Note + Worth(placing).Tip);
    }

    /// <summary>
    /// THE ONE THAT MATTERS. The rank beside a rival comes from the ELO the server sent, and from nothing
    /// else: without it (placing, private, or a match that did not count) there is no badge.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ARivalWithoutAnEloHasNoRank()
    {
        var row = Match("a", Today, 1);
        Assert.Null(ProfileHistoryView.RivalRank(row, Me));
        row.Participants![1].RatingBefore = 1642.4;
        Assert.Equal(new HistoryRivalRank(RankAge.Imperial, 1642), ProfileHistoryView.RivalRank(row, Me));
        row.Participants[1].InPlacement = true;
        Assert.Null(ProfileHistoryView.RivalRank(row, Me));

        var teams = Sample()[2];
        foreach (var p in teams.Participants!) p.RatingBefore = 1642;
        Assert.Null(ProfileHistoryView.RivalRank(teams, Me));
    }

    [Fact]
    public void ARowSaysWhoPlayedBesideWhom()
    {
        var teams = Sample()[2];
        Assert.Equal("kaiser y geaf", ProfileHistoryView.Rivals(teams, Me));
        Assert.Equal("con siux", ProfileHistoryView.Beside(teams, Me));
        Assert.Equal(new[] { "French", "Germans" }, ProfileHistoryView.CivsOf(teams, Me, mine: true));
        Assert.Equal(new[] { "Russians", "Russians" }, ProfileHistoryView.CivsOf(teams, Me, mine: false));
        Assert.Equal("", ProfileHistoryView.Beside(Sample()[0], Me));
        var (day, hour) = ProfileHistoryView.WhenLines(Sample()[0], Today);
        Assert.Equal("hoy", day);
        Assert.NotEqual("", hour);
        Assert.Equal("3 dic", ProfileHistoryView.WhenLines(Sample()[4], Today).Day);
    }

    /// <summary>A rival is somebody from the OTHER side: an ally of one match is not "against Siux".</summary>
    [Fact]
    public void AnAllyIsNotARival()
    {
        var rows = Sample();
        List<string> Ids(HistoryPick pick) => ProfileHistoryView.Filter(rows, HistoryKind.All, pick, Me).Select(r => r.Id).ToList();
        Assert.Equal(new[] { "b" }, Ids(new HistoryPick(HistoryPickKind.Rival, "siux", "Siux")));
        Assert.Equal(new[] { "a", "c", "d", "e" }, Ids(new HistoryPick(HistoryPickKind.Rival, "kaiser", "Kaiser")));
        Assert.Equal(new[] { "c" }, Ids(new HistoryPick(HistoryPickKind.Civ, "french", "Franceses")));
        Assert.Equal(new[] { "b" }, Ids(new HistoryPick(HistoryPickKind.RivalCiv, "French", "Franceses")));
        Assert.Equal("Con Franceses", new HistoryPick(HistoryPickKind.Civ, "French", "Franceses").Label);
        Assert.Equal("Contra Kaiser", new HistoryPick(HistoryPickKind.Rival, "kaiser", "Kaiser").Label);
    }

    /// <summary>The count over a month is of the month, not of the part of it on screen.</summary>
    [Fact]
    public void AStretchCountsWhatIsNotOnScreenToo()
    {
        var rows = Enumerable.Range(0, 20).Select(i => Match("m" + i, Today.AddDays(-2 - i), i % 4 == 0 ? 0 : 1)).ToList();
        var shown = ProfileHistoryView.Stretches(ProfileHistoryView.Filter(rows, HistoryKind.All, null, Me), ProfileHistoryView.Page, Today);
        var october = Assert.Single(shown);
        Assert.Equal("Octubre", october.Title);
        Assert.Equal(ProfileHistoryView.Page, october.Rows.Count);
        Assert.Equal("15 victorias, 5 derrotas", october.Tally);
    }

    [Fact]
    public void TheStretchesAreTodayYesterdayAndMonths_AndABadDateIsKept()
    {
        var rows = Sample();
        rows.Add(new MatchHistoryRow { Id = "x", StartedAt = "whenever", Result = 1 });
        var shown = ProfileHistoryView.Stretches(ProfileHistoryView.Filter(rows, HistoryKind.All, null, Me), 99, Today);
        Assert.Equal(new[] { "Hoy", "Ayer", "Octubre", "Septiembre", "Diciembre 2025", "Fecha desconocida" }, shown.Select(s => s.Title));
        Assert.Equal("1 victoria, 0 derrotas", shown[0].Tally);
        Assert.Equal(6, shown.Sum(s => s.Rows.Count));
    }

    [Fact]
    public void OnlyTodayAndYesterdayCarryTheHour()
    {
        var rows = Sample();
        Assert.StartsWith("hoy, ", ProfileHistoryView.WhenText(rows[0], Today));
        Assert.StartsWith("ayer, ", ProfileHistoryView.WhenText(rows[1], Today));
        Assert.Equal(ShortDate.Format(Today.AddDays(-3)), ProfileHistoryView.WhenText(rows[2], Today)); // with its year, once it is another
        Assert.Equal("", ProfileHistoryView.WhenText(new MatchHistoryRow { StartedAt = "whenever" }, Today));
    }

    [Fact]
    public void AMatchIsNamedByItsRivals()
    {
        var rows = Sample();
        Assert.Equal("Contra kaiser", ProfileHistoryView.Versus(rows[0], Me));
        Assert.Equal("Contra kaiser y geaf", ProfileHistoryView.Versus(rows[2], Me));
        Assert.Equal("4 jugadores", ProfileHistoryView.Versus(new MatchHistoryRow { PlayerCount = 4 }, Me));
    }

    // ---------------------------------------------------------------- civilizations

    [Fact]
    public void TheSecondTableIsTheSameMatchesFromTheOtherSide()
    {
        var rows = Sample();
        var mine = ProfileCivsView.Mine(rows, CivOrder.Played);
        Assert.Equal(new[] { "British", "French" }, mine.Select(r => r.Civ));

        var against = ProfileCivsView.Against(rows, Me, CivOrder.Played);
        // Two Russians on the other side of one match are one match against Russians.
        var russians = Assert.Single(against, r => r.Civ == "Russians");
        Assert.Equal((4, 2, 1), (russians.Played, russians.Wins, russians.Losses));
        Assert.DoesNotContain(against, r => r.Civ == "Germans");
    }

    [Fact]
    public void APercentageNobodySeesDoesNotSortFirst()
    {
        var rows = new List<MatchHistoryRow> { Match("one", Today, 1, civ: "Dutch") };
        rows.AddRange(Enumerable.Range(0, 6).Select(i => Match("r" + i, Today, i < 3 ? 1 : 0, civ: "British")));
        Assert.Equal(new[] { "British", "Dutch" }, ProfileCivsView.Mine(rows, CivOrder.Percent).Select(r => r.Civ));
    }

    // ---------------------------------------------------------------- medals

    [Fact]
    public void TheBestThreeAreTheLatestOfEachMetal()
    {
        AchievementItem Item(string id, string metal, string? at) => new() { Id = id, Metal = metal, EarnedAt = at };
        var r = new AchievementsResponse
        {
            Mod = "wol",
            Groups = new List<AchievementGroup>
            {
                new()
                {
                    Id = "g", Enamel = 2,
                    Items =
                    {
                        Item("p1", "p", null), Item("g1", "g", "2026-09-01"), Item("g2", "g", "2026-10-01"),
                        Item("s1", "s", "2026-10-02"), Item("b1", "b", "2026-10-03"), Item("b2", "b", "2026-08-03"),
                    },
                },
            },
        };
        Assert.Equal(new[] { "g2", "g1", "s1" }, ProfileMedalsView.Best(r).Select(x => x.Item.Id));
        Assert.Equal(new[] { "p:0/1", "g:2/2", "s:1/1", "b:2/2" },
            ProfileMedalsView.Metals(r).Select(m => $"{m.Metal}:{m.Won}/{m.Total}"));
        Assert.Equal(5, ProfileMedalsView.Keep(r.Groups[0], MedalFilter.Won).Count);
        Assert.Equal("p1", Assert.Single(ProfileMedalsView.Keep(r.Groups[0], MedalFilter.ToWin)).Id);
        Assert.Empty(ProfileMedalsView.Best(null));
    }

    /// <summary>All 68 medals before the first paint were 0.4 s of nothing on screen.</summary>
    [Theory]
    [InlineData(new[] { 8, 9, 16, 12 }, 4, true, 2)]   // 2 + 3 rows fill the window
    [InlineData(new[] { 30, 9 }, 4, true, 1)]
    [InlineData(new[] { 3, 2 }, 4, true, 2)]           // a short page is drawn whole
    [InlineData(new[] { 8, 9, 16, 12 }, 4, false, 4)]  // scrolled down, a shorter page would jump
    [InlineData(new int[0], 4, true, 0)]
    public void TheMedalsInViewAreDrawnFirst(int[] sizes, int columns, bool fromTheTop, int expected)
        => Assert.Equal(expected, ProfileMedalsView.DrawnAtOnce(sizes, columns, fromTheTop));

    // ---------------------------------------------------------------- the streak

    [Fact]
    public void TheStreaksPipsAreItsOwnMode()
    {
        var rows = new List<MatchHistoryRow>
        {
            Match("a", Today, 1), Match("t", Today.AddDays(-1), 0, mode: "team"), Match("b", Today.AddDays(-2), 1),
            Match("x", Today.AddDays(-2), .5, rated: false), Match("c", Today.AddDays(-5), 0),
        };
        var now = ProfileStreakView.For(new LadderStanding { StreakCurrent = 2 }, rows, team: false);
        Assert.Equal(3, now.Pips.Count);
        Assert.Equal(new[] { (false, false), (true, true), (true, true) }, now.Pips.Select(p => (p.Won, p.Inside)));
        Assert.Equal("victorias desde el " + ShortDate.Format(Today.AddDays(-2)), now.Note);

        // Longer than the history kept: no date is claimed.
        Assert.Equal("victorias", ProfileStreakView.For(new LadderStanding { StreakCurrent = 9 }, rows, team: false).Note);
        Assert.Equal("la cortó la derrota del " + ShortDate.Format(Today.AddDays(-1)), ProfileStreakView.For(new LadderStanding(), rows, team: true).Note);
        Assert.Null(ProfileStreakView.For(new LadderStanding(), null, team: false).Note);
    }
}
