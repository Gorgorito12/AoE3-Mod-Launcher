using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The medal in big and the painting of a war (design 169, A to C).</summary>
[Collection("wpf-and-language")]
public class MedalDetailTests
{
    private static readonly AchievementGroup Steps = new() { Id = "first_steps", Enamel = 0 };

    private static AchievementItem Item(string id, string metal = "b", int? goal = null, int? value = null, string? earned = null,
        MedalMatch? match = null, string? ladder = null) => new()
        { Id = id, Icon = "sword", Metal = metal, Name = id, Condition = "c", Goal = goal, Value = value, EarnedAt = earned, Match = match, Ladder = ladder };

    private static MedalDetail Of(AchievementItem item, bool them = false) => MedalDetailView.Of(item, Steps, ProfileMedalsView.General, them);

    private static void In(string language, Action check)
    {
        string before = Strings.Language;
        try
        {
            Strings.SetLanguage(language);
            check();
        }
        finally { Strings.SetLanguage(before); }
    }

    // ---------------------------------------------------------------- the rows

    [Fact]
    public void AMedalWonSaysWhenAndInWhichMatch() => In(Strings.LangEs, () =>
    {
        var d = Of(Item("baptism_of_fire", earned: "2026-03-04T18:00:00Z", match: new() { Id = "m1", Map = "Texas", Against = new() { "Lautaro" } }));
        Assert.StartsWith("Medalla de bronce · ", d.Kind);
        Assert.Equal(("Ganada el 4 mar 2026", "Contra Lautaro, en Texas", "m1"), (d.WonOn, d.WonIn, d.MatchId));
        Assert.Null(d.Bar);
        Assert.Null(d.Recording);
        Assert.Empty(d.Ranks);
    });

    /// <summary>An older server, or a match that is gone: the day and nothing else.</summary>
    [Fact]
    public void WithoutItsMatchOnlyTheDayIsSaid() => In(Strings.LangEn, () =>
    {
        var d = Of(Item("baptism_of_fire", earned: "2026-03-04T18:00:00Z"));
        Assert.Equal(("Earned on Mar 4, 2026", null, null), (d.WonOn, d.WonIn, d.MatchId));
    });

    [Theory]
    [InlineData(Strings.LangEs, "Con Valkiria, contra Kaiser y Tordo, en Texas", "Contra Kaiser y Tordo", "En Texas")]
    [InlineData(Strings.LangEn, "With Valkiria, against Kaiser and Tordo, on Texas", "Against Kaiser and Tordo", "On Texas")]
    public void AMatchIsSaidWithWhatThereIs(string language, string team, string noMap, string onlyMap) => In(language, () =>
    {
        List<string> with = new() { "Valkiria" }, against = new() { "Kaiser", "Tordo" };
        Assert.Equal(team, MedalDetailView.WonIn(new() { Map = "Texas", With = with, Against = against }));
        Assert.Equal(noMap, MedalDetailView.WonIn(new() { Against = against }));
        Assert.Equal(onlyMap, MedalDetailView.WonIn(new() { Map = "Texas" }));
        Assert.Null(MedalDetailView.WonIn(new() { Id = "m" }));
    });

    [Theory]
    [InlineData(85, false, "Llevas 85 de 100", "Te faltan 15")]
    [InlineData(99, false, "Llevas 99 de 100", "Te falta 1")]
    [InlineData(84, true, "Lleva 84 de 100", "Le faltan 16")]
    [InlineData(99, true, "Lleva 99 de 100", "Le falta 1")]
    public void OneUnderWaySaysHowFarItIs(int value, bool them, string has, string left) => In(Strings.LangEs, () =>
    {
        var d = Of(Item("veteran", "s", 100, value), them);
        Assert.Equal((has, left, value / 100d), (d.Bar!.Has, d.Bar.Left, d.Bar.Share));
        // Another player's says nothing of recording: it is advice for whoever is still to win it.
        Assert.Equal(them ? null : "AchvNoRecordingNeeded", d.Recording);
        Assert.Null(d.WonOn);
    });

    [Fact]
    public void ARatingIsTheHighestOne_AndAWithheldOneSaysNothing() => In(Strings.LangEs, () =>
    {
        var d = Of(Item("legend", "g", 1800, 1612, ladder: "default"));
        Assert.Equal(("Lo más alto: 1612 ELO", "Te faltan 188"), (d.Bar!.Has, d.Bar.Left));
        Assert.Null(Of(Item("legend", "g", 1800, ladder: "default"), them: true).Bar);
        Assert.Null(Of(Item("legend", "g", 1800, 0, ladder: "default")).Bar);
    });

    [Fact]
    public void AMedalByRanksListsTheFive_AndHasNoDayOfItsOwn() => In(Strings.LangEs, () =>
    {
        var item = Item("promotion", "s");
        item.Icon = "promotion";
        item.Tiers = AchievementsView.PromotionAges.Select((a, i) => new AchievementTier
        { Tier = i + 1, Key = a.Key, EarnedAt = i < 3 ? "2026-04-01T18:00:00Z" : null }).ToList();
        var d = Of(item);
        Assert.Equal(5, d.Ranks.Count);
        Assert.Equal(("Colonial", "1 abr 2026", true), (d.Ranks[0].Name, d.Ranks[0].When, d.Ranks[0].Won));
        Assert.Equal(("Sin ganar", false), (d.Ranks[4].When, d.Ranks[4].Won));
        Assert.Equal((null, null, null), (d.WonOn, d.Recording, d.Bar));
    });

    [Fact]
    public void AWarStillToWinNeedsTheRecording_AndShowsItsPainting() => In(Strings.LangEs, () =>
    {
        var d = Of(Item("war_pacific"));
        Assert.Equal("AchvRecordingNeeded", d.Recording);
        Assert.Equal(AchievementArt.CreditOf("war_pacific"), d.Painting);
        // About other medals: no match gives it.
        Assert.Null(Of(Item("historian")).Recording);
        Assert.Null(Of(Item("veteran")).Painting);
    });

    // ---------------------------------------------------------------- the arrows

    [Fact]
    public void TheArrowsFollowThePageAndGoRound()
    {
        string[] ids = { "a", "war_1812", "b", "war_pacific" };
        Assert.Equal("war_1812", MedalDetailView.Step(ids, "a", 1, paintings: false));
        Assert.Equal("war_pacific", MedalDetailView.Step(ids, "a", -1, paintings: false));
        Assert.Equal("a", MedalDetailView.Step(ids, "war_pacific", 1, paintings: false));
        // Between paintings, the medals without one are passed over.
        Assert.Equal("war_pacific", MedalDetailView.Step(ids, "war_1812", 1, paintings: true));
        Assert.Equal("war_1812", MedalDetailView.Step(ids, "war_pacific", 1, paintings: true));
        Assert.Equal("war_1812", MedalDetailView.Step(new[] { "war_1812" }, "war_1812", 1, paintings: true));
    }

    // ---------------------------------------------------------------- the flight

    [Fact]
    public void ThePaintingLeavesExactlyFromWhereItWas()
    {
        // A strip of 400 x 212 at (350, 280), showing part of a picture twice as wide as it is high.
        var share = ScenePicture.Window(2, 400d / 212, .5, .4);
        var whole = PaintingFlight.Whole(new Rect(64, 44, 972, 600), 2);
        Assert.Equal(new Rect(64, 101, 972, 486), whole);
        var (scale, at, cut) = PaintingFlight.Fit(new(new Rect(350, 280, 400, 212), share, 16), whole);
        // What is not cut, put in its place, is the strip.
        Assert.Equal(350, at.X + cut.X * scale, 6);
        Assert.Equal(280, at.Y + cut.Y * scale, 6);
        Assert.Equal(400, cut.Width * scale, 6);
        Assert.Equal(212, cut.Height * scale, 6);
    }

    // ---------------------------------------------------------------- on the page

    private static void OnPage(Action<MultiplayerTab, StackPanel, Grid> check, string scene = "profile:achievements-general")
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            bool reduced = RankBadge.ReducedEffects;
            try
            {
                RankBadge.SetReducedEffects(true);
                var body = new StackPanel();
                var host = new Grid { Width = 1100, Height = 760, Visibility = Visibility.Collapsed };
                var tab = new MultiplayerTab { ProfileBodyOverride = body, ProfilePopupOverride = host };
                tab.ShowDemoElo(scene);
                check(tab, body, host);
            }
            finally { RankBadge.SetReducedEffects(reduced); }
        });
        Assert.Null(error);
    }

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T hit) yield return hit;
            foreach (var inner in All<T>(child)) yield return inner;
        }
    }

    private static string? Tagged(Grid host, string prefix)
        => All<FrameworkElement>(host).Select(e => e.Tag as string).FirstOrDefault(t => t?.StartsWith(prefix, StringComparison.Ordinal) == true)?[prefix.Length..];

    [Fact]
    public void EveryTileIsPressed_AndEscapeTakesTheMedalAway() => OnPage((tab, body, host) =>
    {
        var tiles = All<PressTile>(body).ToList();
        Assert.Equal(All<Border>(body).Count(b => b.Tag is string t && t.StartsWith("AchvTile:")), tiles.Count);
        Assert.All(tiles, t => Assert.True(t.Focusable));
        Assert.False(tab.MedalKey(Key.Escape));

        tiles[1].Press();
        Assert.Equal(Visibility.Visible, host.Visibility);
        string first = tab.MedalInView.Medal!;
        Assert.Equal(first, Tagged(host, "MedalCard:"));
        Assert.True(tab.MedalKey(Key.Left));
        Assert.NotEqual(first, tab.MedalInView.Medal);
        Assert.True(tab.MedalKey(Key.Right));
        Assert.Equal(first, tab.MedalInView.Medal);
        Assert.True(tab.MedalKey(Key.Escape));
        Assert.Null(tab.MedalInView.Medal);
        Assert.Empty(host.Children);
        Assert.Equal(Visibility.Collapsed, host.Visibility);
    });

    /// <summary>Escape on the painting goes back one step: the profile's own Escape never hears it.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_EscapeFromThePaintingGoesBackToTheMedalOfThatPainting() => OnPage((tab, body, host) =>
    {
        var wars = All<Button>(body).First(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "ProfileAchievements:Game:wol");
        wars.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        tab.OpenMedal("war_triple_alliance");
        Assert.Equal("war_triple_alliance", Tagged(host, "MedalCard:"));
        tab.SeePainting(fromThumb: false);
        Assert.Equal(("war_triple_alliance", true), tab.MedalInView);
        Assert.Equal("war_triple_alliance", Tagged(host, "MedalPainting:"));

        Assert.True(tab.MedalKey(Key.Right));
        string other = tab.MedalInView.Medal!;
        Assert.NotEqual("war_triple_alliance", other);
        Assert.NotNull(AchievementArt.Of(other));
        Assert.Equal(other, Tagged(host, "MedalPainting:"));

        Assert.True(tab.MedalKey(Key.Escape));
        Assert.Equal((other, false), tab.MedalInView);
        Assert.Equal(other, Tagged(host, "MedalCard:"));
        Assert.Null(Tagged(host, "MedalPainting:"));
        Assert.True(tab.MedalKey(Key.Escape));
        Assert.Null(tab.MedalInView.Medal);
    });

    [Fact]
    public void TheMatchOfAMedalIsInTheHistory() => OnPage((tab, _, host) =>
    {
        tab.OpenMedal("baptism_of_fire");
        var see = All<Button>(host).Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "Medal:Match");
        see.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Null(tab.MedalInView.Medal);
        Assert.Empty(host.Children);
    });

    /// <summary>What was drawn goes when it is closed: a big painting is a few megabytes.</summary>
    [Fact]
    public void ClosedItKeepsNoPaintingAlive() => OnPage((tab, body, host) =>
    {
        tab.ShowDemoElo("profile:achievements-more");
        var held = Look(tab);
        for (int i = 0; i < 5 && held.IsAlive; i++)
        {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.False(held.IsAlive);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference Look(MultiplayerTab tab)
        {
            tab.OpenMedal("war_opium");
            tab.SeePainting(fromThumb: true);
            Assert.True(tab.MedalInView.Painting);
            var picture = new WeakReference(AchievementPictures.Scene("war_opium", true, AchievementPictures.FileHeight));
            tab.MedalKey(Key.Escape);
            tab.CloseMedal();
            return picture;
        }
    });
}
