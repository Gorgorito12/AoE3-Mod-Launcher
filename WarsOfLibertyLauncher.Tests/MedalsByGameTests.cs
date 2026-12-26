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
/// Design 157: every game has its own medals, and a profile opens them on the game its player holds most in.
/// It used to open on the viewer's Library, and with The Asian Dynasties there everybody seemed to have none.
/// </summary>
[Collection("wpf-and-language")]
public class MedalsByGameTests
{
    private const string Wol = ModRegistry.WolId, Tad = ModRegistry.StockAoe3Id;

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

        public object? Call(string name) => typeof(MultiplayerTab).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Tab, null);

        /// <summary>These answers have just arrived, so none of them is asked for again.</summary>
        public void Has(string who, params AchievementsResponse[] answers)
        {
            foreach (var r in answers)
            {
                Cache.Arrived(who, r.Mod, r);
                Cache.Get(who, r.Mod).AskedUtc = DateTime.UtcNow;
            }
        }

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

    /// <summary>What a player who has 31 in Wars of Liberty and 3 in The Asian Dynasties sends, most played first.</summary>
    private static readonly AchievementModCount[] Both = { Count(Tad, 3, 61), Count(Wol, 31, 101) };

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

    /// <summary>The spec's measures: 52 tall, 8 between chips, 12 to the card, the bar of 56 x 4, and in the
    /// summary a bar never under 40 whatever the game's name.</summary>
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
        Assert.Equal(2, chips.Count);
        Rect Box(FrameworkElement e) => e.TransformToAncestor(body).TransformBounds(new Rect(e.RenderSize));
        Assert.All(chips, c => Assert.Equal(52, c.ActualHeight));
        Assert.Equal(8, Box(chips[1]).Left - Box(chips[0]).Right, 1);
        var card = Under<Border>(body).Single(b => Equals(b.Tag, "AchvHead"));
        Assert.Equal(12, Box(card).Top - Box(chips[0]).Bottom, 1);
        Assert.Equal(Box(card).Left, Box(chips[0]).Left, 1);
        Assert.All(chips, c => Assert.Contains(Under<Border>(c), b => b.ActualWidth == 56 && b.ActualHeight == 4));
        // A screen reader hears the game, how many, and which one is up.
        Assert.StartsWith("Wars of Liberty, 26 de 101 medallas, ", AutomationProperties.GetName(chips[0]));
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
