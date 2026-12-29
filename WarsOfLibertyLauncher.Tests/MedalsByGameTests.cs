using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Design 169: a profile opens its medals on the general list, which comes before the games. Design 157, which
/// is what a server without that list still gets: every game has its own medals, and they open on the one its
/// player holds most in. They used to open on the viewer's Library, and with The Asian Dynasties there
/// everybody seemed to have none.
/// </summary>
[Collection("wpf-and-language")]
public class MedalsByGameTests
{
    private const string Wol = ModRegistry.WolId, Tad = ModRegistry.StockAoe3Id, General = ProfileMedalsView.General;

    // ---------------------------------------------------------------- the rules

    private static AchievementModCount Count(string mod, int earned, int total = 59) => new() { Mod = mod, Earned = earned, Total = total };

    private static IReadOnlyList<MedalGame> Games(params AchievementModCount[] mods) => ProfileMedalsView.Games(mods, m => m != "unknown");

    [Fact]
    public void TheyOpenOnTheGameWithTheMostMedals()
    {
        Assert.Equal("wol", ProfileMedalsView.OpeningGame(Games(Count("tad", 3), Count("wol", 31)), "tad"));
        // The server sends the most played first, and that settles a tie.
        Assert.Equal("tad", ProfileMedalsView.OpeningGame(Games(Count("tad", 3), Count("wol", 3)), "wol"));
        // Nobody opens on a game chosen by an order when there is nothing won: the Library's, as before.
        Assert.Equal("wol", ProfileMedalsView.OpeningGame(Games(Count("tad", 0), Count("wol", 0)), "wol"));
        Assert.Equal("wol", ProfileMedalsView.OpeningGame(ProfileMedalsView.Games(null, _ => true), "wol"));
        // A game this launcher does not know has no page to open.
        Assert.Equal("tad", ProfileMedalsView.OpeningGame(Games(Count("unknown", 50), Count("tad", 3)), "wol"));
    }

    /// <summary>The general list is always the first and always the one opened, with or without medals in it,
    /// wherever the server puts it.</summary>
    [Fact]
    public void TheGeneralListComesFirst()
    {
        var games = Games(Count("tad", 3), Count("wol", 31), Count(General, 2, 67));
        Assert.Equal(new[] { General, "wol", "tad" }, games.Select(g => g.Mod));
        Assert.Equal(General, ProfileMedalsView.OpeningGame(games, "tad"));
        Assert.Equal(General, ProfileMedalsView.OpeningGame(Games(Count(General, 0, 67), Count("wol", 3)), "tad"));
        Assert.Equal(36, ProfileMedalsView.Held(games));
    }

    /// <summary>With seven games it is one of the four chips (three in the narrow window) and never the one
    /// that gives way, whatever is being read.</summary>
    [Theory]
    [InlineData(false, General, "*abc", "defg")]
    [InlineData(false, "c", "*abc", "defg")]
    [InlineData(false, "f", "*abf", "cdeg")]
    [InlineData(false, "z", "*abz", "cdefg")]
    [InlineData(true, General, "*ab", "cdefg")]
    [InlineData(true, "g", "*ag", "bcdef")]
    public void TheGeneralListIsNeverHidden(bool narrow, string reading, string shown, string left)
    {
        var all = Games(Enumerable.Range(0, 7).Select(i => Count(((char)('a' + i)).ToString(), 20 - i)).Append(Count(General, 1, 67)).ToArray());
        var chips = ProfileMedalsView.Chips(all, all.FirstOrDefault(g => g.Is(reading)) ?? new MedalGame(reading, 0, 9), narrow);
        Assert.Equal(shown, string.Concat(chips.Shown.Select(g => g.Mod)));
        Assert.Equal(left, string.Concat(chips.Left.Select(g => g.Mod)));
    }

    /// <summary>Seven games named a to g, the most medals first.</summary>
    [Theory]
    [InlineData(1, false, "a", "a", "")]
    [InlineData(3, false, "a", "abc", "")]
    [InlineData(4, false, "a", "abcd", "")]
    [InlineData(5, false, "a", "abcd", "e")]
    [InlineData(7, false, "a", "abcd", "efg")]
    [InlineData(7, false, "f", "abcf", "deg")]
    [InlineData(1, true, "a", "a", "")]
    [InlineData(3, true, "a", "abc", "")]
    [InlineData(4, true, "a", "abc", "d")]
    [InlineData(7, true, "g", "abg", "cdef")]
    // Read with nothing won in it: a chip while it is read, in the last place when they do not fit.
    [InlineData(1, false, "z", "az", "")]
    [InlineData(4, false, "z", "abcz", "d")]
    public void TheOneBeingReadIsAlwaysOnScreen(int games, bool narrow, string reading, string shown, string left)
    {
        var all = Games(Enumerable.Range(0, games).Select(i => Count(((char)('a' + i)).ToString(), 20 - i)).ToArray());
        var chips = ProfileMedalsView.Chips(all, all.FirstOrDefault(g => g.Is(reading)) ?? new MedalGame(reading, 0, 59), narrow);
        Assert.Equal(shown, string.Concat(chips.Shown.Select(g => g.Mod)));
        Assert.Equal(left, string.Concat(chips.Left.Select(g => g.Mod)));
    }

    [Fact]
    public void OnlyTheGamesWithAChipAreCounted()
        => Assert.Equal(35, ProfileMedalsView.Held(Games(Count("wol", 31), Count("unknown", 40), Count("tad", 3), Count("aod", 1))));

    // ---------------------------------------------------------------- the page

    private static AchievementsResponse Answer(string mod, params AchievementModCount[]? mods)
    {
        var own = mods?.FirstOrDefault(m => m.Mod == mod);
        int earned = own?.Earned ?? 0;
        return new AchievementsResponse
        {
            Mod = mod, Earned = earned, Total = own?.Total ?? 59, Mods = mods?.ToList(),
            Groups = new()
            {
                new()
                {
                    Id = "first_steps", Name = "First steps",
                    Items = new()
                    {
                        new() { Id = "first_blood", Icon = "crown", EarnedAt = earned > 0 ? "2026-10-01T10:00:00Z" : null },
                        new() { Id = mod == Wol && earned > 0 ? "war_crimean" : "veteran", Icon = "crown", EarnedAt = earned > 1 ? "2026-10-02T10:00:00Z" : null },
                    },
                },
            },
        };
    }

    /// <summary>A profile with its answers in place, The Asian Dynasties in the Library and nobody to ask.</summary>
    private sealed class Rig
    {
        public readonly MultiplayerTab Tab = new() { SuppressLobbyShow = true };
        public readonly StackPanel Body = new() { Width = 1100 };
        public readonly AchievementsCache Cache;
        private readonly bool _window;

        /// <param name="window">Draws in the profile's own window (never shown) and not in a panel.</param>
        public Rig(bool signedIn = false, bool window = false)
        {
            _window = window;
            if (!window) Tab.ProfileBodyOverride = Body;
            Set("_getActiveProfile", (Func<ModProfile?>)(() => ModRegistry.Find(Tad)));
            Cache = (AchievementsCache)Get("_achv")!;
            foreach (var id in new[] { "p1", "p2" })
            {
                var entry = ((ProfileCache)Get("_profileCache")!).Get(id, DateTime.UtcNow);
                entry.Standing = Standing();
                entry.History = new();
                entry.AskedUtc = DateTime.UtcNow;
            }
            if (!signedIn) return;
            var session = new MultiplayerSession(new LauncherConfig());
            typeof(MultiplayerSession).GetProperty(nameof(MultiplayerSession.CurrentUser))!
                .SetValue(session, new LobbyUserSummary { Id = "me", DisplayName = "Gorgo", DiscordUsername = "gorgo" });
            Tab.UseSessionForTests(session);
            Set("_achvSessionUser", "me");
            Set("_cachedStanding", Standing());
            Set("_isRefreshingHistory", true);
        }

        private static EloSnapshot Standing() => new()
        {
            Rating = 1500, GamesPlayed = 40,
            Ladders = new LadderStandings { Default = new LadderStanding { Rating = 1500, GamesPlayed = 40, PlacementPlayed = 10, PlacementRequired = 10, LadderRank = 3, LadderSize = 20 } },
        };

        public object? Get(string name) => typeof(MultiplayerTab).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Tab);

        public void Set(string name, object? value) => typeof(MultiplayerTab).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Tab, value);

        public object? Call(string name) => typeof(MultiplayerTab).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!.Invoke(Tab, null);

        /// <summary>These answers have just arrived, so none of them is asked for again.</summary>
        public void Has(string who, params AchievementsResponse[] answers)
        {
            foreach (var r in answers)
            {
                Cache.Arrived(who, r.Mod, r);
                Cache.Get(who, r.Mod).AskedUtc = DateTime.UtcNow;
            }
        }

        /// <summary>What the page has wanted of a player so far, as "who|list".</summary>
        public IEnumerable<string> Asked(string who) => ((Dictionary<string, AchievementsCache.Entry>)typeof(AchievementsCache)
            .GetField("_entries", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Cache)!).Keys.Where(k => k.StartsWith(who + "|", StringComparison.Ordinal));

        /// <summary>On its way: nothing is asked for and nothing arrives.</summary>
        public void Awaits(string who, string mod) => Cache.Get(who, mod).Loading = true;

        public void OpenMedalsOf(string who)
        {
            Tab.OpenProfileOf(who, "Kaiser", "kaiser");
            Draw("ProfileTab:Achievements");
        }

        public void Draw(string button) => Click(All<Button>().Single(b => AutomationProperties.GetAutomationId(b) == button));

        public DependencyObject Page => _window ? (ProfileWindow)Get("_profileWindow")! : Body;

        public IEnumerable<T> All<T>() where T : DependencyObject => Under<T>(Page);

        public List<string> Words => All<TextBlock>().Select(RevealText.PlainTextOf).ToList();

        /// <summary>Everything the page says: what is written, the tooltips and what a screen reader hears.</summary>
        public IEnumerable<string> Said => Words.Concat(All<FrameworkElement>().SelectMany(e => new[] { AutomationProperties.GetName(e), Tip(e.ToolTip) }));

        private static string Tip(object? tip) => tip switch
        {
            ToolTip t => Tip(t.Content),
            TextBlock t => RevealText.PlainTextOf(t),
            _ => tip as string ?? "",
        };

        /// <summary>The games on screen, the one being read in brackets.</summary>
        public string Chips => string.Join(" ", All<Button>()
            .Select(b => (Id: AutomationProperties.GetAutomationId(b), On: Equals(b.Tag, "MedalGame:on")))
            .Where(b => b.Id.StartsWith("ProfileAchievements:Game", StringComparison.Ordinal))
            .Select(b => b.Id == "ProfileAchievements:Games" ? "more" : b.On ? $"[{b.Id.Split(':')[2]}]" : b.Id.Split(':')[2]));

        public string TabWords => RevealText.PlainTextOf((TextBlock)All<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "ProfileTab:Achievements").Content);
    }

    private static IEnumerable<T> Under<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T found) yield return found;
            foreach (var deeper in Under<T>(child)) yield return deeper;
        }
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void InSpanish(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage(Strings.LangEs);
                body();
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>What a player who has 31 in Wars of Liberty and 3 in The Asian Dynasties sends, most played first.
    /// This server is from before design 169.</summary>
    private static readonly AchievementModCount[] Both = { Count(Tad, 3, 61), Count(Wol, 31, 101) };

    /// <summary>The same player from a server of now.</summary>
    private static readonly AchievementModCount[] All = { Count(General, 24, 67), Count(Tad, 2, 21), Count(Wol, 10, 39) };

    /// <summary>The Library has The Asian Dynasties, and the first request names no list.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheyOpenOnTheGeneralList() => InSpanish(() =>
    {
        var rig = new Rig();
        rig.Tab.OpenProfileOf("p1", "Kaiser", "kaiser");
        Assert.Equal(new[] { "p1|" }, rig.Asked("p1"));
        rig.Has("p1", Answer(General, All));
        rig.OpenMedalsOf("p1");
        Assert.Equal($"[{General}] {Wol} {Tad}", rig.Chips);
        Assert.Equal("Logros\u00a036", rig.TabWords);
        Assert.Contains("24 de 67 medallas generales", rig.Words);
        Assert.Contains("Suman sus partidas de todos los mods.", rig.Words);
        Assert.Contains("Generales", rig.Words);
        Assert.Contains("24/67", rig.Words);
        Assert.Single(rig.All<Border>(), b => Equals(b.Tag, "MedalGamesRule"));

        rig.Has("p1", Answer(Tad, All));
        rig.Draw("ProfileAchievements:Game:" + Tad);
        Assert.Equal($"{General} {Wol} [{Tad}]", rig.Chips);
        Assert.Equal("Logros\u00a036", rig.TabWords);
        Assert.Contains(rig.Words, w => w.StartsWith("2 de 21 medallas en ", StringComparison.Ordinal));
        Assert.Contains("Solo cuentan las partidas en este mod.", rig.Words);
    });

    [Fact]
    public void TheSummaryShowsTheGeneralOnes() => InSpanish(() =>
    {
        var rig = new Rig();
        rig.Has("p1", Answer(General, All));
        rig.Tab.OpenProfileOf("p1", "Kaiser", "kaiser");
        var card = rig.All<Border>().Single(b => Equals(b.Tag, MultiplayerTab.MedalsCardTag));
        Assert.Contains(Under<TextBlock>(card), t => Equals(t.Tag, "ProfileMedals:Game") && t.Text == "Generales");
        Assert.Contains(Under<TextBlock>(card), t => t.Text == "24/67");
    });

    /// <summary>The server's name for the list is an asterisk, and nobody ever reads it: not in the medals, the
    /// summary or the chips, nor hears it.</summary>
    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public void TheListsIdIsNeverWritten(string language) => InSpanish(() =>
    {
        Strings.SetLanguage(language);
        var rig = new Rig(signedIn: true);
        rig.Has("me", Answer(General, All), Answer(Wol, All));
        rig.Tab.ShowAchievements(null);
        Assert.Contains(rig.Said, w => w.Contains(Strings.Get("AchvGeneralName"), StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Said, w => w.Contains('*'));
        rig.Draw("ProfileAchievements:Game:" + Wol);
        Assert.DoesNotContain(rig.Said, w => w.Contains('*'));
        rig.Draw("ProfileTab:Overview");
        Assert.DoesNotContain(rig.Said, w => w.Contains('*'));
    });

    /// <summary>A server of before has no such list: nothing on the page is of design 169.</summary>
    [Fact]
    public void WithoutTheGeneralListThePageIsTheOneOfBefore() => InSpanish(() =>
    {
        var rig = new Rig(signedIn: true);
        rig.Has("me", Answer(Tad, Both), Answer(Wol, Both));
        // A notice kept in the bell from another server: that list is not asked for.
        rig.Tab.ShowAchievements(General);
        Assert.Equal(Wol, rig.Call("AchvModId"));
        Assert.Equal($"[{Wol}] {Tad}", rig.Chips);
        Assert.Contains("31 de 101 medallas en Wars of Liberty", rig.Words);
        Assert.DoesNotContain(rig.All<TextBlock>(), t => Equals(t.Tag, "AchvHead:Counts"));
        Assert.DoesNotContain(rig.All<Border>(), b => Equals(b.Tag, "MedalGamesRule"));
    });

    /// <summary>The notice of a general medal, pressed before anything is known of the player: it is asked for
    /// with no list named, and opens where the medal is when the answer comes.</summary>
    [Fact]
    public void TheNoticeOfAGeneralMedalOpensOnItsList() => InSpanish(() =>
    {
        var rig = new Rig(signedIn: true);
        rig.Awaits("me", "");
        rig.Tab.ShowAchievements(General);
        Assert.Equal(new[] { "me|" }, rig.Asked("me"));
        Assert.Contains(Strings.Get("AchvLoading"), rig.Words);
        rig.Has("me", Answer(General, All));
        rig.Draw("ProfileTab:Achievements");
        Assert.Equal($"[{General}] {Wol} {Tad}", rig.Chips);
        Assert.Contains("Suman tus partidas de todos los mods.", rig.Words);
    });

    /// <summary>Who has not played yet has no game in the counts: the Library's stands beside the general list,
    /// and how many it has comes from its own answer.</summary>
    [Fact]
    public void WithoutAGameTheLibrarysStandsBesideTheGeneralList() => InSpanish(() =>
    {
        var rig = new Rig();
        rig.Has("p1", Answer(General, Count(General, 0, 67)));
        rig.OpenMedalsOf("p1");
        Assert.Equal($"[{General}] {Tad} more", rig.Chips);
        Assert.Equal("Logros", rig.TabWords);
        Assert.Contains("0/67", rig.Words);
        rig.Has("p1", Answer(Tad, Count(General, 0, 67), Count(Tad, 0, 21)));
        rig.Draw("ProfileTab:Achievements");
        Assert.Contains("0/21", rig.Words);
    });

    /// <summary>The corner of a medal says whether the match has to be recorded, on the player's own page alone:
    /// the notice that says what the two marks are is not on anybody else's.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyMyOwnMedalsAreMarked(bool own) => InSpanish(() =>
    {
        var rig = new Rig(signedIn: own);
        rig.Has(own ? "me" : "p1", AchievementsDemoData.General());
        if (own) rig.Tab.ShowAchievements(null);
        else rig.OpenMedalsOf("p1");
        var tiles = rig.All<Border>().Where(b => b.Tag is string s && s.StartsWith("AchvTile:", StringComparison.Ordinal)).ToDictionary(b => ((string)b.Tag)[9..]);
        string? Mark(string id) => Under<Image>(tiles[id]).Select(i => i.Tag as string).SingleOrDefault(t => t?.StartsWith("RecordingMark:", StringComparison.Ordinal) == true)?[14..];
        Assert.Equal(own ? "AchvNoRecordingNeeded" : null, Mark("veteran"));
        Assert.Equal(own ? "AchvRecordingNeeded" : null, Mark("conqueror"));
        Assert.Equal(own ? "Veterano. Suma aunque la partida no se grabe." : "Veterano", AutomationProperties.GetName(tiles["veteran"]));
        // Every medal has it but the ones about other medals.
        Assert.Equal(own ? 65 - 4 : 0, tiles.Keys.Count(id => Mark(id) != null));
        if (!own) return;
        Assert.Contains("55 necesitan grabar la partida", rig.Words);
        Assert.Contains("10 suman sin grabarla", rig.Words);
        // The tile answers the mouse: its tooltip says the same with more words.
        Assert.All(Under<Image>(tiles["veteran"]).Where(i => i.Tag is string t && t.StartsWith("RecordingMark:", StringComparison.Ordinal)), i => Assert.False(i.IsHitTestVisible));
    });

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheLibrarysGameNeverHidesTheMedals() => InSpanish(() =>
    {
        var rig = new Rig();
        // The first answer is asked for the Library's game, and tells that the page belongs to the other one.
        rig.Has("p1", Answer(Tad, Both));
        rig.OpenMedalsOf("p1");
        Assert.Equal($"[{Wol}] {Tad}", rig.Chips);
        Assert.Equal("Logros\u00a034", rig.TabWords);
        // Never the wrong game's medals first.
        Assert.Contains(Strings.Get("AchvLoading"), rig.Words);
        Assert.DoesNotContain(rig.All<Border>(), b => Equals(b.Tag, "AchvHead"));

        rig.Has("p1", Answer(Wol, Both));
        rig.Draw("ProfileTab:Achievements");
        Assert.Contains("31 de 101 medallas en Wars of Liberty", rig.Words);
        Assert.Contains("31/101", rig.Words);
        Assert.Contains("3/61", rig.Words);

        // The other game: the same chips, the same number on the tab, and its own medals.
        rig.Draw("ProfileAchievements:Game:" + Tad);
        Assert.Equal($"{Wol} [{Tad}]", rig.Chips);
        Assert.Equal("Logros\u00a034", rig.TabWords);
        Assert.Contains(rig.Words, w => w.StartsWith("3 de 61 medallas en ", StringComparison.Ordinal));
    });

    [Fact]
    public void TheSummaryReadsTheSameGameAndNamesIt() => InSpanish(() =>
    {
        var rig = new Rig();
        rig.Has("p1", Answer(Tad, Both), Answer(Wol, Both));
        rig.Tab.OpenProfileOf("p1", "Kaiser", "kaiser");
        var card = rig.All<Border>().Single(b => Equals(b.Tag, MultiplayerTab.MedalsCardTag));
        Assert.Contains(Under<TextBlock>(card), t => Equals(t.Tag, "ProfileMedals:Game") && t.Text == "Wars of Liberty");
        Assert.Contains(Under<TextBlock>(card), t => t.Text == "31/101");
    });

    /// <summary>The chips are the way out of a game that does not load, so they stay while it does not.</summary>
    [Fact]
    public void TheGamesStayWhileOneLoadsAndWhenItFails() => InSpanish(() =>
    {
        var rig = new Rig();
        rig.Has("p1", Answer(Wol, Both));
        rig.Awaits("p1", Tad);
        rig.OpenMedalsOf("p1");
        rig.Draw("ProfileAchievements:Game:" + Tad);
        Assert.Equal($"{Wol} [{Tad}]", rig.Chips);
        Assert.Contains(Strings.Get("AchvLoading"), rig.Words);

        rig.Cache.Get("p1", Tad).Loading = false;
        rig.Cache.Get("p1", Tad).Failed = true;
        rig.Draw("ProfileTab:Achievements");
        Assert.Equal($"{Wol} [{Tad}]", rig.Chips);
        Assert.Contains(Strings.Get("AchvFailed"), rig.Words);
        Assert.Contains(rig.All<Button>(), b => Equals(b.Content, Strings.Get("AchvRetry")));
    });

    [Fact]
    public void TheGameChosenOnOneProfileDoesNotFollowToTheNext() => InSpanish(() =>
    {
        var rig = new Rig();
        foreach (var who in new[] { "p1", "p2" }) rig.Has(who, Answer(Tad, Both), Answer(Wol, Both));
        rig.OpenMedalsOf("p1");
        rig.Draw("ProfileAchievements:Game:" + Tad);
        Assert.Equal($"{Wol} [{Tad}]", rig.Chips);
        rig.OpenMedalsOf("p2");
        Assert.Equal($"[{Wol}] {Tad}", rig.Chips);
    });

    /// <summary>The notice of a medal leads to the game it was won in: from nothing open, from one's own
    /// profile and from somebody else's. Drawing any other game first would ask the server for it.</summary>
    [Theory]
    [InlineData("closed")]
    [InlineData("own")]
    [InlineData("other")]
    public void AMedalsNoticeOpensOnItsGame(string from) => InSpanish(() =>
    {
        var rig = new Rig(signedIn: true, window: from == "closed");
        rig.Has("me", Answer(Tad, Both));
        rig.Awaits("me", Wol);
        if (from == "own") rig.Tab.OpenProfileOf("me", null);
        if (from == "other") rig.Tab.OpenProfileOf("p2", "Kaiser", "kaiser");
        Assert.Equal(from == "other", rig.Tab.ProfileShowsOther);

        rig.Tab.ShowAchievements(Tad);
        Assert.False(rig.Tab.ProfileShowsOther);
        Assert.Equal($"{Wol} [{Tad}]", rig.Chips);
        Assert.Contains(rig.Words, w => w.StartsWith("3 de 61 medallas en ", StringComparison.Ordinal));
        if (from == "closed") rig.Tab.CloseProfileWindow();
    });

    [Fact]
    public void AMedalWonMeanwhileDoesNotTurnThePage() => InSpanish(() =>
    {
        var rig = new Rig();
        var even = new[] { Count(Tad, 3, 61), Count(Wol, 3, 101) };
        rig.Has("p1", Answer(Tad, even), Answer(Wol, even));
        rig.OpenMedalsOf("p1");
        Assert.Equal($"[{Tad}] {Wol}", rig.Chips);
        var after = new[] { Count(Tad, 3, 61), Count(Wol, 4, 101) };
        rig.Has("p1", Answer(Tad, after), Answer(Wol, after));
        rig.Draw("ProfileTab:Achievements");
        Assert.Equal($"{Wol} [{Tad}]", rig.Chips);
        // Opened again, it is the one with the most.
        rig.OpenMedalsOf("p1");
        Assert.Equal($"[{Wol}] {Tad}", rig.Chips);
    });

    [Fact]
    public void AGameChosenInDecksIsNotChosenHere() => InSpanish(() =>
    {
        var rig = new Rig();
        var none = new[] { Count(Tad, 0, 61), Count(Wol, 0, 101) };
        rig.Has("p1", Answer(Tad, none), Answer(Wol, none));
        rig.Set("_profileDeckModId", Wol);
        rig.OpenMedalsOf("p1");
        Assert.Equal($"[{Tad}] {Wol}", rig.Chips);
        Assert.Equal("Logros", rig.TabWords);
    });

    /// <summary>An older server names no cover, and the picture is then the last war won. That one belongs to
    /// the profile, not to the game somebody is looking at.</summary>
    [Fact]
    public void AnotherGameDoesNotChangeThePictureBehindTheName() => InSpanish(() =>
    {
        var rig = new Rig(signedIn: true);
        rig.Has("me", Answer(Tad, Both), Answer(Wol, Both));
        rig.Tab.ShowAchievements(null);
        Assert.Equal("war_crimean", rig.Call("CoverNow"));
        rig.Draw("ProfileAchievements:Game:" + Tad);
        Assert.Equal("war_crimean", rig.Call("CoverNow"));
    });

    [Fact]
    public void AServerThatDoesNotCountByGameLeavesTheLibrarys() => InSpanish(() =>
    {
        var rig = new Rig();
        var alone = Answer(Tad, Both);
        alone.Mods = null;
        rig.Has("p1", alone);
        rig.OpenMedalsOf("p1");
        Assert.Equal($"[{Tad}] more", rig.Chips);
        Assert.Equal("Logros\u00a03", rig.TabWords);
        Assert.Contains(Strings.Get("AchvOtherGames"), rig.Words);
    });

    [Fact]
    public void PrivateMedalsHaveNoGames() => InSpanish(() =>
    {
        var rig = new Rig();
        rig.Has("p1", new AchievementsResponse { Mod = Tad, Total = 61, Hidden = "private" });
        rig.OpenMedalsOf("p1");
        Assert.Equal("", rig.Chips);
        Assert.Contains(Strings.Get("AchvPrivateThem"), rig.Words);
    });

    /// <summary>The notice of what counts is on the player's own page, with or without medals, and not on
    /// somebody else's. It took the place of a line that promised a medal for the first match, which is not
    /// so in The Asian Dynasties.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 3)]
    [InlineData(false, 3)]
    public void OnlyMyOwnPageSaysWhatCounts(bool own, int earned) => InSpanish(() =>
    {
        var rig = new Rig(signedIn: own);
        rig.Has(own ? "me" : "p1", Answer(Tad, Count(Tad, earned, 61)));
        if (own) rig.Tab.ShowAchievements(null);
        else rig.OpenMedalsOf("p1");
        Assert.Equal(own, rig.Words.Contains(Strings.Get("MedalNoticeTitle")));
        Assert.DoesNotContain(Strings.Get("MedalCountsBody"), rig.Words);
    });

    // ---------------------------------------------------------------- the drawing

    /// <summary>The spec's measures: 52 tall, 8 between chips, 12 to the card, the bar of 56 x 4, a line of
    /// 1 x 30 with 12 on each side after the general list, and in the summary a bar never under 40 whatever the
    /// game's name.</summary>
    [Theory]
    [InlineData(1100)]
    [InlineData(780)]
    public void TheChipsStandAsDrawn(double width) => InSpanish(() =>
    {
        var tab = new MultiplayerTab();
        var body = new StackPanel { Width = width };
        tab.ProfileBodyOverride = body;
        tab.ShowDemoElo("profile");
        void Lay()
        {
            body.Measure(new Size(width, double.PositiveInfinity));
            body.Arrange(new Rect(0, 0, width, body.DesiredSize.Height));
            body.UpdateLayout();
        }
        Lay();
        var name = Under<TextBlock>(body).Single(t => Equals(t.Tag, "ProfileMedals:Game"));
        Assert.True(name.ActualWidth > 30, $"the game's name has {name.ActualWidth:0.#}");
        Assert.True(((FrameworkElement)((NameWithTail)name.Parent).Children[1]).ActualWidth >= 40);

        Click(Under<Button>(body).Single(b => AutomationProperties.GetAutomationId(b) == "ProfileTab:Achievements"));
        Lay();
        var chips = Under<Button>(body).Where(b => b.Tag is string s && s.StartsWith("MedalGame", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, chips.Count);
        Rect Box(FrameworkElement e) => e.TransformToAncestor(body).TransformBounds(new Rect(e.RenderSize));
        Assert.All(chips, c => Assert.Equal(52, c.ActualHeight));
        var rule = Box(Under<Border>(body).Single(b => Equals(b.Tag, "MedalGamesRule")));
        Assert.Equal(new Size(1, 30), rule.Size);
        Assert.Equal((12d, 12d), (Math.Round(rule.Left - Box(chips[0]).Right, 1), Math.Round(Box(chips[1]).Left - rule.Right, 1)));
        Assert.Equal(Box(chips[0]).Top + 26, rule.Top + 15, 1);
        // The last one goes down to another line in the narrow window.
        if (Box(chips[2]).Top == Box(chips[1]).Top) Assert.Equal(8, Box(chips[2]).Left - Box(chips[1]).Right, 1);
        else Assert.Equal((Box(chips[0]).Left, 8d), (Box(chips[2]).Left, Math.Round(Box(chips[2]).Top - Box(chips[0]).Bottom, 1)));
        Assert.DoesNotContain(chips.Skip(1), c => c.Parent is StackPanel);
        var card = Under<Border>(body).Single(b => Equals(b.Tag, "AchvHead"));
        Assert.Equal(12, Box(card).Top - Box((FrameworkElement)Under<Button>(body).Last(b => AutomationProperties.GetAutomationId(b).StartsWith("ProfileAchievements:Game", StringComparison.Ordinal))).Bottom, 1);
        Assert.Equal(Box(card).Left, Box(chips[0]).Left, 1);
        Assert.All(chips, c => Assert.Contains(Under<Border>(c), b => b.ActualWidth == 56 && b.ActualHeight == 4));
        // A screen reader hears the game, how many, and which one is up.
        Assert.StartsWith("Generales, 24 de 67 medallas, ", AutomationProperties.GetName(chips[0]));
        Assert.Equal("Wars of Liberty, 10 de 39 medallas", AutomationProperties.GetName(chips[1]));
        Assert.DoesNotContain(Strings.Get("AchvGameShown"), AutomationProperties.GetName(chips[1]));
    });

    /// <summary>The menu says under each name how many, keeps the order it is given and has no groups.</summary>
    [Fact]
    public void TheMenuOfTheOtherGamesSaysHowMany() => InSpanish(() =>
    {
        var mods = new[] { ModRegistry.Find(Tad)!, ModRegistry.Find(Wol)! };
        ModProfile? picked = null;
        var popup = ModSearchPopup.Build(new Button(), mods, _ => true, null, _ => null, _ => default, m => picked = m,
            noteOf: m => m.Id == Tad ? "1 de 59 medallas" : Strings.Get("AchvGameNone"));
        var rows = Under<Button>(popup.Child).ToList();
        Assert.Equal(mods.Select(m => m.DisplayName), rows.Select(r => Under<TextBlock>(r).First().Text));
        Assert.Equal(new[] { "1 de 59 medallas", "Sin medallas todavía" }, rows.Select(r => Under<TextBlock>(r).Last().Text));
        Assert.DoesNotContain(Under<TextBlock>(popup.Child), t => RevealText.PlainTextOf(t).StartsWith(Strings.Get("NtGroupInstalled"), StringComparison.Ordinal));
        Click(rows[1]);
        Assert.Equal(Wol, picked?.Id);
    });
}
