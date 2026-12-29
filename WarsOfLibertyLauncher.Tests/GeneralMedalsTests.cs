using System.IO;
using System.Net;
using System.Text.Json;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Design 169: one list for the medals of every mod, and each mod with its own. The lists are the server's:
/// <c>Fixtures/medal-lists.json</c> is printed from its <c>src/achievements/catalog.ts</c>, the ones of now and
/// the ones of before, with the kind of each medal.
/// </summary>
[Collection("wpf-and-language")]
public class GeneralMedalsTests
{
    private const string General = ProfileMedalsView.General;

    /// <summary>What the server can tell of a match that was not recorded.</summary>
    private static readonly HashSet<string> WithoutARecording = new()
    {
        "played", "distinct_days_played", "day_played", "distinct_months_played", "same_opponent_played", "distinct_opponents", "host",
    };

    /// <summary>Kinds that ask for other medals.</summary>
    private static readonly HashSet<string> AboutMedals = new() { "whole_group", "whole_mod", "collector", "every_group" };

    private static readonly Dictionary<string, Dictionary<string, Dictionary<string, string>>> Lists =
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, Dictionary<string, string>>>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "medal-lists.json")))!;

    private static AchievementsResponse Sent(string when, string list)
    {
        var groups = Lists[when][list].Select(g => new AchievementGroup
        {
            Id = g.Key,
            Items = g.Value.Split(' ').Select(i => i.Split(':')).Select(i => new AchievementItem
            {
                Id = i[0], Tiers = i[1] == "promotion" ? Enumerable.Range(1, 5).Select(n => new AchievementTier { Tier = n }).ToList() : null,
            }).ToList(),
        }).ToList();
        return new AchievementsResponse { Mod = list, Groups = groups, Total = groups.Sum(g => g.Items.Sum(i => i.Tiers?.Count ?? 1)) };
    }

    private static IEnumerable<(string Id, string Kind)> Every => Lists.Values.SelectMany(l => l.Values).SelectMany(g => g.Values)
        .SelectMany(line => line.Split(' ')).Select(i => i.Split(':')).Select(i => (i[0], i[1])).Distinct();

    // ---------------------------------------------------------------- the recording

    /// <summary>The design's table: how many need the match recorded, how many do without, and the ones about
    /// other medals, which say nothing.</summary>
    [Theory]
    [InlineData("legacy", "wol", 88, 10, 3, 101)]
    [InlineData("legacy", "aoe3-tad", 56, 4, 1, 61)]
    [InlineData("legacy", "improvement-mod", 51, 7, 1, 59)]
    [InlineData("now", General, 55, 10, 2, 67)]
    [InlineData("now", "wol", 34, 3, 2, 39)]
    [InlineData("now", "aoe3-tad", 17, 3, 1, 21)]
    [InlineData("now", "improvement-mod", 5, 3, 1, 9)]
    public void TheNoticeCountsBothMarks(string when, string list, int needed, int free, int none, int total)
    {
        var sent = Sent(when, list);
        Assert.Equal((needed, free), MedalRecording.Count(sent));
        Assert.Equal(none, sent.Groups!.SelectMany(g => g.Items).Count(i => MedalRecording.NoteKey(i.Id) == null));
        Assert.Equal(total, sent.Total);
    }

    /// <summary>The launcher knows each medal by its name and the server by its kind: a new one of a kind that
    /// needs no recording would say here that it does.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheMarkSaysWhatTheServerDoes()
    {
        Assert.All(Every, m => Assert.True(
            MedalRecording.NoteKey(m.Id) == (AboutMedals.Contains(m.Kind) ? null
                : WithoutARecording.Contains(m.Kind) ? "AchvNoRecordingNeeded" : "AchvRecordingNeeded"), $"{m.Id} is {m.Kind}"));
    }

    // ---------------------------------------------------------------- the samples and the words

    [Theory]
    [InlineData(General, "24/67")]
    [InlineData("wol", "10/39")]
    [InlineData("aoe3-tad", "2/21")]
    [InlineData("improvement-mod", "1/9")]
    public void TheSamplesAreTheServersLists(string list, string count)
    {
        var sample = AchievementsDemoData.Of(AchievementsDemoData.ManyGames(), list);
        Assert.Equal(Sent("now", list).Groups!.Select(g => g.Id + ": " + string.Join(" ", g.Items.Select(i => i.Id))),
            sample.Groups!.Select(g => g.Id + ": " + string.Join(" ", g.Items.Select(i => i.Id))));
        Assert.Equal(count, $"{sample.Earned}/{sample.Total}");
        Assert.Equal(sample.Earned, sample.Mods!.Single(m => m.Mod == list).Earned);
        // With nothing won, the same medals.
        Assert.Equal((0, sample.Total), ((int, int))(AchievementsDemoData.Of(AchievementsDemoData.NoMedals(), list) is var none ? (none.Earned!.Value, none.Total) : default));
    }

    [Fact]
    public void EveryMedalTheServerHasSaysItselfInBothLanguages()
    {
        foreach (var lang in new[] { Strings.LangEn, Strings.LangEs })
        {
            Assert.All(Every, m => Assert.NotEqual("Achv_" + m.Id, Strings.GetIn(lang, "Achv_" + m.Id)));
            Assert.All(Every, m => Assert.NotEqual("AchvCond_" + m.Id, Strings.GetIn(lang, "AchvCond_" + m.Id)));
            Assert.All(Lists["now"].Values.SelectMany(l => l.Keys).Distinct(), g => Assert.NotEqual("AchvGroup_" + g, Strings.GetIn(lang, "AchvGroup_" + g)));
        }
    }

    /// <summary>A server of before has Living Legend in every game, asking for that game's medals.</summary>
    [Fact]
    public void LivingLegendAsksForTheMedalsOfTheListItIsIn() => In(Strings.LangEs, () =>
    {
        const string general = "Gana tres de cada cuatro medallas generales", game = "Gana tres de cada cuatro medallas de este juego";
        var item = new AchievementItem { Id = "living_legend" };
        Assert.Equal(general, AchievementsView.Tile(item, 7, General).Line);
        Assert.Equal(game, AchievementsView.Tile(item, 7, "wol").Line);
        Assert.Equal(general, AchievementsView.Announce(new MedalRef { Id = "living_legend" }, General).Line);
        Assert.Equal(game, AchievementsView.Announce(new MedalRef { Id = "living_legend" }, "aoe3-tad").Line);
    });

    // ---------------------------------------------------------------- the bell and the celebration

    private static readonly MedalRef Slayer = new() { Id = "giant_slayer", Metal = "g", Name = "Giant Slayer", EarnedAt = "2026-12-29T10:00:00Z" };

    [Fact]
    public void AGeneralMedalIsAnnouncedAsGeneral() => In(Strings.LangEs, () =>
    {
        Assert.Equal("Matagigantes · Generales", AchievementsView.NoticeBody(new[] { Slayer }, General).ToString());
        Assert.Equal("3 medallas generales nuevas", AchievementsView.NoticeBody(new[] { Slayer, Slayer, Slayer }, General).ToString());
        Assert.Equal("Medalla de oro · 24 de 67 generales", AchievementsView.MedalLine(Slayer, 24, 67, General));
        // A mod's, as always.
        Assert.Equal("Matagigantes · Wars of Liberty", AchievementsView.NoticeBody(new[] { Slayer }, "wol").ToString());
        Assert.Equal("2 medallas nuevas en Wars of Liberty", AchievementsView.NoticeBody(new[] { Slayer, Slayer }, "wol").ToString());
        Assert.Equal("Medalla de oro · 10 de 39 en Wars of Liberty", AchievementsView.MedalLine(Slayer, 10, 39, "wol"));
    });

    [Fact]
    public void ItsNoticeWearsTheLaunchersIcon()
    {
        static NotificationItem Medal(string list) => new() { Kind = NotificationKind.AchievementUnlocked, ModId = list };
        Assert.True(NotificationView.WearsTheLaunchersIcon(Medal(General)));
        Assert.False(NotificationView.WearsTheLaunchersIcon(Medal("wol")));
        Assert.True(NotificationView.WearsTheLaunchersIcon(new NotificationItem { Kind = NotificationKind.LauncherUpdate }));
        // The panel's filter still has it with the other medals.
        Assert.True(NotificationView.Passes(NotificationFilter.Mods, NotificationKind.AchievementUnlocked));
    }

    /// <summary>It is the id of a list and of nothing else.</summary>
    [Fact]
    public void TheGeneralListIsNoMod()
    {
        Assert.Null(ModRegistry.Find(General));
        Assert.DoesNotContain(ModRegistry.All, m => m.Id == General);
    }

    // ---------------------------------------------------------------- what is asked of the server

    [Fact]
    public void TheLauncherSaysThatItKnowsTheGeneralList()
    {
        Assert.Contains("achievements_general", LobbyWebSocket.HelloFeatures);
        // A server of before knows only this one.
        Assert.Contains("achievements", LobbyWebSocket.HelloFeatures);
    }

    [Theory]
    [InlineData("", "/users/p1/achievements?general=1")]
    [InlineData("wol", "/users/p1/achievements?general=1&mod=wol")]
    [InlineData(General, "/users/p1/achievements?general=1&mod=%2A")]
    public async Task EveryRequestAsksForTheListsOfNow(string list, string path)
    {
        using var listener = new HttpListener();
        int port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var asked = Task.Run(async () =>
        {
            var c = await listener.GetContextAsync();
            var answer = System.Text.Encoding.UTF8.GetBytes("""{"mod":"*","total":67,"earned":1,"mods":[{"mod":"*","earned":1,"total":67,"latest_at":"2026-12-28 10:00:00"}]}""");
            c.Response.ContentType = "application/json";
            await c.Response.OutputStream.WriteAsync(answer);
            c.Response.Close();
            return c.Request.RawUrl;
        });
        using var api = new LobbyApiClient($"http://127.0.0.1:{port}");
        var r = await api.GetAchievementsAsync("p1", list);
        Assert.Equal(path, (await asked)!.Replace("mod=*", "mod=%2A"));
        Assert.Equal("2026-12-28 10:00:00", Assert.Single(r.Mods!).LatestAt);
    }

    private static int FreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        try { return ((IPEndPoint)probe.LocalEndpoint).Port; }
        finally { probe.Stop(); }
    }

    /// <summary>Asked for with no list named, an answer is kept under the one it brings, and is as fresh as
    /// the asking: it is not asked for again at once.</summary>
    [Fact]
    public void AnAnswerIsKeptUnderTheListItBrings()
    {
        var cache = new AchievementsCache();
        var now = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
        var first = cache.Get("me", "");
        Assert.True(cache.NeedsFetch(first, now));
        first.AskedUtc = now;
        cache.Arrived("me", "", new AchievementsResponse { Mod = General, Total = 67 });
        Assert.Equal(67, cache.Peek("me", General)?.Total);
        Assert.Null(cache.Peek("me", ""));
        Assert.False(cache.NeedsFetch(cache.Get("me", General), now.AddSeconds(1)));

        // A medal won while it was on its way: what arrives is already old.
        first.Stale = true;
        cache.Arrived("me", "", new AchievementsResponse { Mod = General, Total = 67 });
        Assert.True(cache.NeedsFetch(cache.Get("me", General), now.AddSeconds(1)));
    }

    private static void In(string language, Action body)
    {
        var previous = Strings.Language;
        try
        {
            Strings.SetLanguage(language);
            body();
        }
        finally { Strings.SetLanguage(previous); }
    }
}
