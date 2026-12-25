using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Achievements (design 121, docs/design/design_logros): how a tile reads, where a new medal is shown,
/// when the medals are asked for again, and that the section, the card and the notice build.
/// The server decides every medal; what is pinned here is the launcher drawing it honestly — a
/// rating medal never says "0 / 1600", a game the launcher does not know still reads as words, and
/// a celebration never floats over a game.
/// </summary>
[Collection("wpf-and-language")]
public class AchievementsTests
{
    // ---------------------------------------------------------------- the medals of a rank

    /// <summary>
    /// A rank's medal has the rank's name, in both languages, and asks for exactly the ELO at which
    /// the badge changes. If a cut ever moves, this is where the medals stop matching the badges.
    /// </summary>
    [Fact]
    public void ARankMedalIsWonAtTheEloOfItsRankAndCarriesItsName()
    {
        var items = AchievementsDemoData.WolExtended().Groups!.SelectMany(g => g.Items!).ToList();
        var elo = items.Where(i => i.Goal is >= 1000 && i.Ladder != null && i.Id != "grandmaster").ToList();
        Assert.Equal(RankMedals.Ids.OrderBy(i => i), elo.Select(i => i.Id).OrderBy(i => i));
        foreach (var item in elo)
        {
            var rank = RankMedals.RankOf(item.Id)!.Value;
            Assert.Equal(RankAges.FloorOf(rank), item.Goal!.Value);
            foreach (var lang in new[] { "en", "es" })
            {
                string badge = Strings.GetIn(lang, RankAges.NameKey(rank));
                Assert.StartsWith(badge + " ", Strings.GetIn(lang, "Achv_" + item.Id));
                Assert.Contains(badge, Strings.GetIn(lang, "AchvCond_" + item.Id));
                Assert.Contains(item.Goal.Value.ToString(), Strings.GetIn(lang, "AchvCond_" + item.Id));
            }
        }
        Assert.Null(RankMedals.EnamelOf("grandmaster"));
    }

    /// <summary>Industrial (1400) is below the 1500 everybody starts at: measured from 1500 its ring
    /// came out full for a player who had not reached it.</summary>
    [Theory]
    [InlineData(1300, 0.5)]
    [InlineData(1399, 0.995)]
    [InlineData(1150, 0.0)]
    public void ARankBelowTheStartingEloFillsItsRingFromTheRankBefore(int elo, double share)
        => Assert.Equal(share, AchievementsView.Tile(Item("elite", 1400, elo, null, "default"), 2).Progress, 3);

    // ---------------------------------------------------------------- tiles

    private static AchievementItem Item(string id, int? goal = null, int? value = null, string? earned = null, string? ladder = null)
        => new() { Id = id, Icon = "trophy", Metal = "s", Name = "Server " + id, Condition = "Server condition", Goal = goal, Value = value, EarnedAt = earned, Ladder = ladder };

    [Fact]
    public void AnEarnedMedalShowsItsDate()
    {
        var t = AchievementsView.Tile(Item("conqueror", 50, 50, "2026-03-02T18:00:00Z"), 0);
        Assert.Equal(MedalTileState.Earned, t.State);
        Assert.False(string.IsNullOrEmpty(t.Foot));
        Assert.Equal(-1, t.Progress);
    }

    [Fact]
    public void ACountUnderWayShowsValueOverGoal()
    {
        var t = AchievementsView.Tile(Item("veteran", 100, 26), 0);
        Assert.Equal(MedalTileState.Progress, t.State);
        Assert.Equal("26 / 100", t.Foot);
        Assert.Equal(0.26, t.Progress, 2);
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_ARatingMedalWithNoRatingIsLockedNeverZero()
    {
        // In placement, or a number the server withholds from another player: never "0 / 1600".
        var t = AchievementsView.Tile(Item("contender", 1600, null, null, "default"), 2);
        Assert.Equal(MedalTileState.Locked, t.State);
        Assert.DoesNotContain("/", t.Foot);
    }

    [Fact]
    public void ARatingMedalFillsItsRingFrom1500()
    {
        var t = AchievementsView.Tile(Item("legend", 1800, 1650, null, "default"), 2);
        Assert.Equal(MedalTileState.Progress, t.State);
        Assert.Equal((1650 - 1500) / 300.0, t.Progress, 3);
    }

    [Fact]
    public void AYesNoMedalNotWonIsLocked()
    {
        var t = AchievementsView.Tile(Item("phoenix"), 1);
        Assert.Equal(MedalTileState.Locked, t.State);
    }

    [Fact]
    public void PromotionNamesItsAgeAndTheNextOne()
    {
        var previous = Strings.Language;
        Strings.SetLanguage(Strings.LangEn);
        try
        {
            var item = new AchievementItem
            {
                Id = "promotion", Icon = "promotion", Name = "Promotion", Condition = "c",
                Tiers = AchievementsView.PromotionAges.Select((a, i) => new AchievementTier
                {
                    Tier = i + 1, Key = a.Key, EarnedAt = i < 3 ? "2026-08-13T18:00:00Z" : null,
                }).ToList(),
            };
            var t = AchievementsView.Tile(item, 1);
            Assert.Equal(MedalTileState.Earned, t.State);
            Assert.Equal(RankAge.Industrial, t.Age);
            Assert.Contains("Industrial", t.Name);
            Assert.Contains("Imperial", t.Line);
            Assert.Equal(3, t.Pips.Count(p => p != null));
            Assert.Equal(5, t.Pips.Count);
        }
        finally { Strings.SetLanguage(previous); }
    }

    [Fact]
    public void AnIdThisLauncherDoesNotKnowReadsAsTheServersWords()
    {
        var t = AchievementsView.Tile(Item("a_medal_from_the_future", 3, 1), 0);
        Assert.Equal("Server a_medal_from_the_future", t.Name);
        Assert.Equal("Server condition", t.Line);
    }

    [Fact]
    public void EveryMedalOfTheSamplesHasANameAndAConditionInBothLanguages()
    {
        foreach (var r in new[] { AchievementsDemoData.Wol(), AchievementsDemoData.Tad(), AchievementsDemoData.WolExtended() })
        {
            foreach (var item in r.Groups!.SelectMany(g => g.Items))
            {
                foreach (var lang in new[] { Strings.LangEn, Strings.LangEs })
                {
                    Assert.NotEqual("Achv_" + item.Id, Strings.GetIn(lang, "Achv_" + item.Id));
                    Assert.NotEqual("AchvCond_" + item.Id, Strings.GetIn(lang, "AchvCond_" + item.Id));
                }
            }
            foreach (var g in r.Groups!)
                Assert.NotEqual("AchvGroup_" + g.Id, Strings.GetIn(Strings.LangEs, "AchvGroup_" + g.Id));
        }
    }

    [Fact]
    public void TheSamplesAreTheDesignsCounts()
    {
        // 121a / 121c: 40 and 41 medals ("Promotion" gives one per age).
        Assert.Equal(40, AchievementsDemoData.Wol().Total);
        Assert.Equal(41, AchievementsDemoData.Tad().Total);
        Assert.Equal(15, AchievementsDemoData.Wol().Earned);
        Assert.Equal(36, AchievementsDemoData.Wol().Groups!.Sum(g => g.Items.Count));
        Assert.Equal(37, AchievementsDemoData.Tad().Groups!.Sum(g => g.Items.Count));
    }

    [Fact]
    public void TheExtendedSampleIsTheServersCatalogue()
    {
        // The server's Wars of Liberty since 2026-12-21: 97 achievements, 101 medals, in eleven groups.
        var r = AchievementsDemoData.WolExtended();
        Assert.Equal(101, r.Total);
        Assert.Equal(97, r.Groups!.Sum(g => g.Items.Count));
        Assert.Equal(11, r.Groups!.Count);
        Assert.Equal("feats", r.Groups![^1].Id);
        Assert.All(r.Groups![^1].Items, i => Assert.Equal("p", i.Metal));
        Assert.Equal(r.Groups!.SelectMany(g => g.Items).Count(), r.Groups!.SelectMany(g => g.Items).Select(i => i.Id).Distinct().Count());
        Assert.Contains(r.Groups!, g => g.Id == "historical_wars" && g.Items.Count == 17);
        Assert.Equal("26/101", $"{r.Earned}/{r.Total}");
    }

    [Fact]
    public void PlatinumIsInTheLegendOnlyWhereThereIsPlatinum()
    {
        // The design's sheets keep their three metals; a game with a feat shows the fourth.
        Assert.Equal(new[] { "b", "s", "g" }, AchievementsView.Legend(AchievementsDemoData.Wol()).Select(x => x.Metal));
        Assert.Equal(new[] { "b", "s", "g" }, AchievementsView.Legend(AchievementsDemoData.Tad()).Select(x => x.Metal));
        Assert.Equal(new[] { "b", "s", "g", "p" }, AchievementsView.Legend(AchievementsDemoData.WolExtended()).Select(x => x.Metal));
    }

    [Fact]
    public void PlatinumIsItsOwnMetalAndNeverReadsAsSilver()
    {
        Assert.NotEqual(Medal.MetalOf("s").Main, Medal.MetalOf("p").Main);
        Assert.NotEqual(Medal.MetalOf("b").Main, Medal.MetalOf("p").Main);
        Assert.Equal(8, Medal.Enamels.Length);
        var feat = new MedalRef { Id = "grandmaster", Metal = "p", Name = "Grandmaster", Condition = "Reach 1900 ELO in 1v1" };
        foreach (var lang in new[] { Strings.LangEn, Strings.LangEs })
            Assert.NotEqual("AchvMetalPlatinum", Strings.GetIn(lang, "AchvMetalPlatinum"));
        Assert.Contains(Strings.Get("AchvMetalPlatinum"), AchievementsView.MedalLine(feat, 52, 72, "Wars of Liberty"));
    }

    [Fact]
    public void APlatinumCardHasItsOwnLightAndStillStopsEveryClock()
    {
        Assert.Same(AchievementUnlockOverlay.Accent.Platinum, AchievementUnlockOverlay.Accent.For("p"));
        Assert.Same(AchievementUnlockOverlay.Accent.Gold, AchievementUnlockOverlay.Accent.For("g"));
        Assert.Same(AchievementUnlockOverlay.Accent.Gold, AchievementUnlockOverlay.Accent.For(null));
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var host = new Grid();
            var model = new AchievementUnlockOverlay.Model(new Medal.Look("climb", 7, true, "p"), "Grandmaster",
                "Reach 1900 ELO in 1v1", "Platinum medal · 52 of 72 in Wars of Liberty", Medal.Hex(Medal.MetalOf("p").Main));
            int before = AchievementUnlockOverlay.LiveClocks;
            var close = AchievementUnlockOverlay.Show(host, model, () => { }, reducedEffects: false);
            Assert.True(AchievementUnlockOverlay.LiveClocks > before);
            close();
            Assert.Equal(before, AchievementUnlockOverlay.LiveClocks);
            Assert.Empty(host.Children);
        });
        Assert.Null(error);
    }

    [Fact]
    public void AGroupCountsAchievementsAndPromotionAsOne()
    {
        var group = new AchievementGroup
        {
            Id = "streaks_ranking",
            Items = new()
            {
                Item("unstoppable", earned: "2026-08-12T18:00:00Z"),
                new AchievementItem
                {
                    Id = "promotion",
                    Tiers = Enumerable.Range(1, 5).Select(i => new AchievementTier { Tier = i, EarnedAt = i <= 2 ? "x" : null }).ToList(),
                },
            },
        };
        Assert.Equal("2/2", AchievementsView.GroupCount(group));
    }

    [Fact]
    public void TheDateIsInTheLaunchersLanguage()
    {
        var previous = Strings.Language;
        try
        {
            Strings.SetLanguage(Strings.LangEn);
            var en = AchievementsView.ShortDate("2026-03-02T18:00:00Z");
            Strings.SetLanguage(Strings.LangEs);
            var es = AchievementsView.ShortDate("2026-03-02T18:00:00Z");
            Assert.StartsWith("Mar 2", en);
            Assert.StartsWith("2 mar", es);
            Assert.Equal("", AchievementsView.ShortDate("not a date"));
        }
        finally { Strings.SetLanguage(previous); }
    }

    // ---------------------------------------------------------------- where a new medal shows

    [Theory]
    [InlineData(1, true, false, false, AchievementCelebration.Surface.Card)]
    [InlineData(1, false, false, false, AchievementCelebration.Surface.Notice)]
    [InlineData(1, true, true, false, AchievementCelebration.Surface.Notice)]
    [InlineData(3, true, false, false, AchievementCelebration.Surface.Notice)]
    [InlineData(1, true, false, true, AchievementCelebration.Surface.BellOnly)]
    [InlineData(2, false, true, true, AchievementCelebration.Surface.BellOnly)]
    [InlineData(0, true, false, false, AchievementCelebration.Surface.BellOnly)]
    public void THE_ONE_THAT_MATTERS_NothingFloatsOverAGame(int medals, bool looking, bool inRoom, bool game,
        AchievementCelebration.Surface expected)
        => Assert.Equal(expected, AchievementCelebration.Decide(medals, looking, inRoom, game));

    // ---------------------------------------------------------------- when they are asked for

    [Fact]
    public void TheCacheAsksOnceThenAgainWhenStale()
    {
        var cache = new AchievementsCache();
        var now = DateTime.UtcNow;
        var e = cache.Get("me", "WoL");
        Assert.True(cache.NeedsFetch(e, now));
        e.Loading = true;
        Assert.False(cache.NeedsFetch(e, now));
        e.Loading = false;
        e.Response = new AchievementsResponse();
        e.AskedUtc = now;
        Assert.False(cache.NeedsFetch(e, now.AddSeconds(5)));
        Assert.True(cache.NeedsFetch(e, now + AchievementsCache.StaleAfter));
        cache.MarkStale("me");
        Assert.True(cache.NeedsFetch(cache.Get("me", "wol"), now));
    }

    [Fact]
    public void AFailedReadWaitsBeforeAskingAgain()
    {
        var cache = new AchievementsCache();
        var now = DateTime.UtcNow;
        var e = cache.Get("me", "wol");
        e.Failed = true;
        e.AskedUtc = now;
        Assert.False(cache.NeedsFetch(e, now.AddSeconds(1)));
        Assert.True(cache.NeedsFetch(e, now + AchievementsCache.RetryAfterFailure));
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_AServerWithoutAchievementsIsNotAskedAgain()
    {
        var cache = new AchievementsCache { Unsupported = true };
        Assert.False(cache.NeedsFetch(cache.Get("me", "wol"), DateTime.UtcNow));
    }

    [Fact]
    public void MarkingOnePlayerStaleLeavesTheOthersAlone()
    {
        var cache = new AchievementsCache();
        var now = DateTime.UtcNow;
        foreach (var who in new[] { "me", "rival" })
        {
            var e = cache.Get(who, "wol");
            e.Response = new AchievementsResponse();
            e.AskedUtc = now;
        }
        cache.MarkStale("me");
        Assert.True(cache.NeedsFetch(cache.Get("me", "wol"), now));
        Assert.False(cache.NeedsFetch(cache.Get("rival", "wol"), now));
    }

    // ---------------------------------------------------------------- the bell

    [Fact]
    public void TheBellSaysAMedalOnceAndRingsNoBalloon()
    {
        var config = new LauncherConfig();
        var center = new NotificationCenter(config, persist: () => { });
        int balloons = 0;
        center.ToastRequested += (_, _) => balloons++;
        Assert.True(center.RaiseAchievements("wol", new[] { "wol|duelist|0" }, "t", "b"));
        Assert.False(center.RaiseAchievements("wol", new[] { "WOL|duelist|0" }, "t", "b"));
        Assert.True(center.RaiseAchievements("wol", new[] { "wol|duelist|0", "wol|gladiator|0" }, "t", "b"));
        Assert.Equal(0, balloons);
        Assert.Equal(2, center.Items.Count(i => i.Kind == NotificationKind.AchievementUnlocked));
    }

    private static MedalRef Earned(string id, int tier = 0) => new() { Id = id, Tier = tier, Metal = "g", Icon = "climb", Name = id };

    /// <summary>
    /// The server keeps a medal "unseen" until the launcher marks it seen. When that call failed, the
    /// next start brought it back and the card was shown a second time, the bell alone staying quiet.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AMedalStillUnseenAfterARestartIsNotCelebratedAgain()
    {
        var config = new LauncherConfig();
        var notice = new AchievementUnlockNotice("wol", new[] { Earned("duelist") }, 1, 40, "me");
        var before = new NotificationCenter(config, persist: () => { });
        Assert.NotNull(AchievementCelebration.OnlyUnsaid(notice, before.HasSaidAchievement));
        before.RaiseAchievements("wol", new[] { AchievementCelebration.KeyOf(notice, notice.Medals[0]) }, "t", "b");

        var after = new NotificationCenter(config, persist: () => { });
        Assert.Null(AchievementCelebration.OnlyUnsaid(notice, after.HasSaidAchievement));

        // One already said beside a new one: only the new one, and the next tier is a new medal.
        var mixed = notice with { Medals = new[] { Earned("duelist"), Earned("duelist", 1), Earned("gladiator") } };
        var left = AchievementCelebration.OnlyUnsaid(mixed, after.HasSaidAchievement);
        Assert.Equal(new[] { "duelist#1", "gladiator#0" }, left!.Medals.Select(m => $"{m.Id}#{m.Tier}"));
    }

    [Fact]
    public void AnotherAccountOnTheSamePcIsToldOfItsOwnMedal()
    {
        var center = new NotificationCenter(new LauncherConfig(), persist: () => { });
        var mine = new AchievementUnlockNotice("wol", new[] { Earned("duelist") }, 1, 40, "me");
        center.RaiseAchievements("wol", new[] { AchievementCelebration.KeyOf(mine, mine.Medals[0]) }, "t", "b");
        Assert.NotNull(AchievementCelebration.OnlyUnsaid(mine with { UserId = "other" }, center.HasSaidAchievement));
    }

    // ---------------------------------------------------------------- what is drawn

    [Fact]
    public void EveryPictogramParsesAndAnUnknownOneFallsBackToTheShield()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            foreach (var icon in new[] { "sword", "trophy", "flame", "shield", "flag", "compass", "bolt", "crown", "star",
                                          "clock", "target", "climb", "phoenix", "cap", "globe", "hands", "bracket",
                                          "feather", "people", "check", "host", "promotion" })
            {
                var g = Application.Current.TryFindResource(Medal.IconKey(icon)) as Geometry;
                Assert.NotNull(g);
                Assert.False(g!.Bounds.IsEmpty, icon);
            }
            Assert.Equal("AchvIconShield", Medal.IconKey("promotion"));
            Assert.Null(Application.Current.TryFindResource(Medal.IconKey("no_such_icon")));
            var drawn = Medal.Pictogram("no_such_icon", 20, "#FFFFFF");
            Assert.NotNull(drawn);
        });
        Assert.Null(error);
    }

    [Fact]
    public void AMedalBuildsAtEverySizeTheDesignUses()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            // Under the name, on the notice, on a tile and on the card (docs/design/design_medallas).
            foreach (var size in new[] { 34.0, 54, 64, 120 })
            {
                var box = Medal.BoxOf(size);
                foreach (var look in new[]
                         {
                             new Medal.Look("trophy", 2, true, "g"),
                             new Medal.Look("climb", 7, true, "p"),
                             new Medal.Look("sword", 1, true, "b", Art: "war_triple_alliance"),
                             new Medal.Look("crown", 1, false, "s", Art: "war_franco_prussian"),
                             new Medal.Look("sword", 1, true, "b", Art: "a_war_from_the_future"),
                             new Medal.Look("climb", 1, false, "s", null, 0.4),
                             new Medal.Look("shield", 1, true, "b", RankAge.Imperial),
                             new Medal.Look("cap", 6, false),
                             new Medal.Look("climb", 2, true, "g", Art: "legend"),
                             new Medal.Look("climb", 3, true, "g", Art: "high_command"),
                             new Medal.Look("climb", 3, false, "g", null, 0.4, "high_command"),
                         })
                {
                    var medal = Medal.Build(look, size);
                    medal.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Assert.Equal(box.Width, medal.DesiredSize.Width, 1);
                    Assert.Equal(box.Height, medal.DesiredSize.Height, 1);
                }
            }
            Assert.Equal(Medal.RimKind.Progress, Medal.RimOf(new Medal.Look("x", 0, false, Progress: 0.5)));
            Assert.Equal(Medal.RimKind.Faint, Medal.RimOf(new Medal.Look("x", 0, false)));
            Assert.Equal(Medal.RimKind.Age, Medal.RimOf(new Medal.Look("x", 0, true, Age: RankAge.Colonial)));
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The medal of a rank is the badge itself: its picture, one shield in 1v1 and two in Teams, the
    /// rank's own number and never a place. It stays inside the room every medal has, so a Sovereign's
    /// rays do not reach the tile's text or the medal beside it.
    /// </summary>
    [Fact]
    public void TheMedalOfARankIsItsBadge()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            foreach (var id in RankMedals.Ids)
            foreach (bool earned in new[] { true, false })
            {
                var rank = RankMedals.RankOf(id)!.Value;
                bool team = RankMedals.IsTeam(id);
                foreach (var size in new[] { 34.0, 54, 64, 120 })
                {
                    var medal = Medal.Build(new Medal.Look("climb", 2, earned, "g", Art: id), size, celebrated: size == 120);
                    var parts = Tree(medal).ToList();
                    Assert.Single(parts, p => p.Tag is RankBadge.Layer.Art);
                    Assert.Equal(team ? 1 : 0, parts.Count(p => p.Tag is RankBadge.Layer.Back));
                    Assert.Equal(RankGuideCard.NumeralOf(rank), parts.OfType<TextBlock>().First(p => p.Tag is RankBadge.Layer.Numeral).Text);
                    // Nobody wears it, so nothing may take it for a player's badge.
                    Assert.DoesNotContain(parts, p => p.Tag is RankAge or RankBadge.TeamBadgeTag);

                    var extent = RankBadge.MedalExtent(rank, team, Math.Round(size * (team ? 0.76 : 0.9)));
                    var box = Medal.BoxOf(size);
                    Assert.True(extent.Height <= box.Height, $"{id} at {size}: {extent.Height} in {box.Height}");
                    Assert.True(extent.Width <= box.Width + size * 0.2, $"{id} at {size}: {extent.Width} in {box.Width}");
                }
            }
        });
        Assert.Null(error);

        static IEnumerable<FrameworkElement> Tree(DependencyObject root)
        {
            if (root is FrameworkElement e) yield return e;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
                foreach (var inner in Tree(child)) yield return inner;
        }
    }

    [Fact]
    public void TheShapeSaysTheMetal()
    {
        Assert.Equal(Medal.Plate.None, Medal.PlateOf(new Medal.Look("cap", 0, true, "b")));
        Assert.Equal(Medal.Plate.Laurel, Medal.PlateOf(new Medal.Look("cap", 0, true, "s")));
        Assert.Equal(Medal.Plate.Cross, Medal.PlateOf(new Medal.Look("cap", 0, true, "g")));
        Assert.Equal(Medal.Plate.Star, Medal.PlateOf(new Medal.Look("cap", 0, true, "p")));
        // Not earned it keeps its shape: grey is what says "not yet".
        Assert.Equal(Medal.Plate.Star, Medal.PlateOf(new Medal.Look("cap", 0, false, "p")));
        // "Promotion" is a laurel whatever its age.
        Assert.Equal(Medal.Plate.Laurel, Medal.PlateOf(new Medal.Look("promotion", 1, false, "b")));
        Assert.Equal(Medal.Plate.Laurel, Medal.PlateOf(new Medal.Look("shield", 1, true, "g", RankAge.Imperial)));
    }

    [Fact]
    public void TheLaurelIsGreyUntilWonAndThenTheOneOfItsAge()
    {
        Assert.Equal("silver", Medal.LaurelOf(new Medal.Look("cap", 0, true, "s")));
        Assert.Equal("unearned", Medal.LaurelOf(new Medal.Look("cap", 0, false, "s")));
        Assert.Equal("unearned", Medal.LaurelOf(new Medal.Look("cap", 0, false, "s", Progress: 0.4)));
        // Promotion's next step is not won yet, whatever age it leads to.
        Assert.Equal("unearned", Medal.LaurelOf(new Medal.Look("shield", 1, false, "g", RankAge.Imperial)));
        foreach (var (age, name) in new[]
                 {
                     (RankAge.Colonial, "colonial"), (RankAge.Fortress, "fortress"), (RankAge.Industrial, "industrial"),
                     (RankAge.Imperial, "imperial"), (RankAge.Sovereign, "sovereign"),
                 })
            Assert.Equal(name, Medal.LaurelOf(new Medal.Look("shield", 1, true, "b", age)));
    }

    /// <summary>The leaves reach past the plate, and the medal's bitmap must have room for them.</summary>
    [Fact]
    public void EveryLaurelLoadsAndItsLeavesFitTheMedalsBitmap()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            foreach (var name in new[] { "silver", "colonial", "fortress", "industrial", "imperial", "sovereign", "unearned" })
            {
                var picture = AchievementPictures.Laurel(name, AchievementPictures.LaurelSide)!;
                Assert.Equal((AchievementPictures.LaurelSide, AchievementPictures.LaurelSide), (picture.PixelWidth, picture.PixelHeight));
                var inked = InkOf(picture);
                foreach (var size in new[] { 34.0, 54, 64, 120 })
                {
                    double w = Medal.BoxOf(size).Width;
                    var at = Medal.LaurelRect(w);
                    Assert.Equal(w / 2, at.X + at.Width / 2, 6);
                    Assert.Equal(w / 2, at.Y + at.Height / 2, 6);
                    double left = at.X + at.Width * inked.X, right = at.X + at.Width * inked.Right;
                    Assert.True(left >= -Medal.PadOf(false) && right <= w + Medal.PadOf(false), $"{name} at {size}: {left}..{right} of {w}");
                }
            }
            Assert.Null(AchievementPictures.Laurel("no_such_laurel", 100));
        });
        Assert.Null(error);

        // The part of the picture that is not see-through, as shares of its side.
        static Rect InkOf(System.Windows.Media.Imaging.BitmapSource picture)
        {
            var bgra = new System.Windows.Media.Imaging.FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
            int side = bgra.PixelWidth;
            var data = new byte[side * side * 4];
            bgra.CopyPixels(data, side * 4, 0);
            int x0 = side, x1 = 0, y0 = side, y1 = 0;
            for (int i = 0; i < side * side; i++)
            {
                if (data[i * 4 + 3] < 8) continue;
                x0 = Math.Min(x0, i % side); x1 = Math.Max(x1, i % side + 1);
                y0 = Math.Min(y0, i / side); y1 = Math.Max(y1, i / side + 1);
            }
            return new Rect((double)x0 / side, (double)y0 / side, (double)(x1 - x0) / side, (double)(y1 - y0) / side);
        }
    }

    [Fact]
    public void TheCoinIsInsideItsBoxAtEverySize()
    {
        foreach (var size in new[] { 34.0, 54, 64, 120 })
        {
            var box = Medal.BoxOf(size);
            var centre = Medal.CoinCentre(size);
            Assert.Equal(box.Width / 2, centre.X, 1);
            Assert.InRange(centre.Y - size / 2, 0, box.Height);
            Assert.InRange(centre.Y + size / 2, 0, box.Height);
        }
    }

    // ---------------------------------------------------------------- the wars' paintings

    [Fact]
    public void EveryPaintingHasItsPictureAndItsCreditInBothLanguages()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            Assert.Equal(16, AchievementArt.Ids.Count);
            foreach (var id in AchievementArt.Ids)
            {
                foreach (var earned in new[] { true, false })
                {
                    Assert.NotNull(AchievementPictures.Coin(id, earned, 96));
                    Assert.NotNull(AchievementPictures.Scene(id, earned, 236));
                }
                foreach (var lang in new[] { Strings.LangEn, Strings.LangEs })
                    Assert.NotEqual("AchvArt_" + id, Strings.GetIn(lang, "AchvArt_" + id));
                var art = AchievementArt.Of(id)!;
                // The crop never leaves the picture from top to bottom.
                Assert.InRange(art.CentreY - art.Diameter / 2, -0.001, 1);
                Assert.InRange(art.CentreY + art.Diameter / 2, 0, 1.001);
            }
        });
        Assert.Null(error);
    }

    [Fact]
    public void EveryWarOfTheSampleHasAPaintingAndNothingElseDoes()
    {
        var wars = AchievementsDemoData.WolExtended().Groups!.SelectMany(g => g.Items).Select(i => i.Id)
            .Where(id => id.StartsWith("war_", StringComparison.Ordinal)).OrderBy(x => x);
        Assert.Equal(AchievementArt.Ids.OrderBy(x => x), wars);
        Assert.Null(AchievementArt.Of("a_war_from_the_future"));
        Assert.Null(AchievementArt.CreditOf("a_war_from_the_future"));
        Assert.Null(AchievementArt.Of(null));
    }

    [Theory]
    [InlineData(2.0, 1.0, 0, .25, 0, .5, 1)]     // a wide picture in a square: the left half
    [InlineData(2.0, 1.0, 1, .25, .5, .5, 1)]    // the right half
    [InlineData(1.0, 2.0, .5, 0, 0, 1, .5)]      // a square in a wide band: the top half
    [InlineData(1.0, 1.0, .5, .5, 0, 1, 1)]
    public void ABandKeepsTheFocusOfThePainting(double picture, double box, double fx, double fy, double x, double w, double h)
    {
        var r = ScenePicture.Window(picture, box, fx, fy);
        Assert.Equal(x, r.X, 3);
        Assert.Equal(w, r.Width, 3);
        Assert.Equal(h, r.Height, 3);
    }

    [Fact]
    public void AWarsCardShowsItsPaintingAndNamesItAndHasNoRays()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            AchievementUnlockOverlay.Model Card(string? art) => new(new Medal.Look("sword", 1, true, "b", Art: art), "n", "l", "m", Colors.Gold)
            {
                Credit = AchievementArt.CreditOf(art),
            };
            var host = new Grid();
            var close = AchievementUnlockOverlay.Show(host, Card("war_triple_alliance"), () => { }, reducedEffects: false);
            var all = Walk(host).ToList();
            Assert.Single(all.OfType<ScenePicture>());
            Assert.Contains("Pedro Am\u00e9rico", all.OfType<TextBlock>().Single(t => Equals(t.Tag, "AchievementCredit")).Text);
            int withPainting = AchievementUnlockOverlay.LiveClocks;
            close();

            // A war with no painting in this launcher is the ordinary card.
            close = AchievementUnlockOverlay.Show(host, Card("a_war_from_the_future"), () => { }, reducedEffects: false);
            all = Walk(host).ToList();
            Assert.Empty(all.OfType<ScenePicture>());
            Assert.DoesNotContain(all.OfType<TextBlock>(), t => Equals(t.Tag, "AchievementCredit"));
            Assert.True(AchievementUnlockOverlay.LiveClocks > withPainting);
            close();
        });
        Assert.Null(error);
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheProfileDrawsTheSectionInBothLanguages()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                foreach (var lang in new[] { Strings.LangEn, Strings.LangEs })
                {
                    Strings.SetLanguage(lang);
                    var tab = new MultiplayerTab();
                    var body = new StackPanel();
                    tab.ProfileBodyOverride = body;
                    tab.ShowDemoElo("profile:achievements");
                    body.Measure(new Size(980, double.PositiveInfinity));
                    body.Arrange(new Rect(0, 0, 980, body.DesiredSize.Height));

                    var all = Walk(body).ToList();
                    Assert.Single(all.OfType<Border>(), b => Equals(b.Tag, "AchvHead"));
                    Assert.Equal(7, all.OfType<StackPanel>().Count(p => p.Tag is string s && s.StartsWith("AchvGroup:")));
                    Assert.Equal(36, all.OfType<Border>().Count(b => b.Tag is string s && s.StartsWith("AchvTile:")));
                    // No raw string key anywhere.
                    foreach (var text in all.OfType<TextBlock>().Select(t => t.Text))
                        Assert.False(text.StartsWith("Achv", StringComparison.Ordinal), text);
                }
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    [Fact]
    public void TheTadSampleDrawsItsOwnGroups()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            var body = new StackPanel();
            tab.ProfileBodyOverride = body;
            tab.ShowDemoElo("profile:achievements-tad");
            var all = Walk(body).ToList();
            Assert.Contains(all.OfType<StackPanel>(), p => Equals(p.Tag, "AchvGroup:room_rules"));
            Assert.Equal(37, all.OfType<Border>().Count(b => b.Tag is string s && s.StartsWith("AchvTile:")));
        });
        Assert.Null(error);
    }

    [Fact]
    public void TheExtendedSampleDrawsEveryMedalInBothLanguages()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            string previous = Strings.Language;
            try
            {
                foreach (var lang in new[] { Strings.LangEn, Strings.LangEs })
                {
                    Strings.SetLanguage(lang);
                    var tab = new MultiplayerTab();
                    var body = new StackPanel();
                    tab.ProfileBodyOverride = body;
                    tab.ShowDemoElo("profile:achievements-more");
                    var all = Walk(body).ToList();
                    Assert.Contains(all.OfType<StackPanel>(), p => Equals(p.Tag, "AchvGroup:historical_wars"));
                    Assert.Contains(all.OfType<StackPanel>(), p => Equals(p.Tag, "AchvGroup:feats"));
                    Assert.Equal(97, all.OfType<Border>().Count(b => b.Tag is string s && s.StartsWith("AchvTile:")));
                    Assert.Contains(all.OfType<TextBlock>(), t => t.Text == Strings.Get("AchvMetalPlatinumShort"));
                    foreach (var text in all.OfType<TextBlock>().Select(t => t.Text))
                        Assert.False(text.StartsWith("Achv", StringComparison.Ordinal), text);
                }
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheCardStopsEveryClockItStarted()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var host = new Grid();
            var model = new AchievementUnlockOverlay.Model(new Medal.Look("climb", 1, true, "g"), "Giant Slayer",
                "Beat someone with 200 more ELO", "Gold medal · 15 of 40 in Wars of Liberty", Colors.Gold);
            int before = AchievementUnlockOverlay.LiveClocks;
            var close = AchievementUnlockOverlay.Show(host, model, () => { }, reducedEffects: false);
            Assert.True(AchievementUnlockOverlay.LiveClocks > before);
            Assert.Equal(Visibility.Visible, host.Visibility);
            close();
            Assert.Equal(before, AchievementUnlockOverlay.LiveClocks);
            Assert.Empty(host.Children);
            Assert.Equal(Visibility.Collapsed, host.Visibility);
            close(); // twice is harmless
        });
        Assert.Null(error);
    }

    [Fact]
    public void WithTheEffectsReducedNothingMoves()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var host = new Grid();
            var model = new AchievementUnlockOverlay.Model(new Medal.Look("climb", 1, true, "g"), "n", "l", "m", Colors.Gold);
            int before = AchievementUnlockOverlay.LiveClocks;
            var close = AchievementUnlockOverlay.Show(host, model, () => { }, reducedEffects: true);
            Assert.Equal(before, AchievementUnlockOverlay.LiveClocks);
            close();
        });
        Assert.Null(error);
    }

    [Fact]
    public void TheSmallNoticeWearsTheMedalAndTheGoldButton()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var opts = new AppToast.ToastOptions(AppToast.ToastTone.Gold, AppToast.ToastIcon.Check, "Giant Slayer",
                "Beat someone with 200 more ELO",
                new[] { new AppToast.ToastAction("View", AppToast.ToastButton.Gold, () => { }) },
                Subtitle: "Achievement unlocked", Medal: new Medal.Look("climb", 1, true, "g"));
            var card = AppToast.Build(opts, () => { });
            var all = Walk(card).ToList();
            var tile = all.OfType<FrameworkElement>().Single(e => Equals(e.Tag, "ToastTile"));
            // As wide as every other tile, so the texts of a stack of notices line up.
            Assert.Equal(AppToast.TileSize, tile.Width);
            Assert.InRange(Medal.BoxOf(AppToast.MedalTileSize).Width, 1, tile.Width + .5);
            Assert.Contains(all.OfType<TextBlock>(), t => t.Text == "ACHIEVEMENT UNLOCKED");
            Assert.Contains(all.OfType<Button>(), b => Equals(b.Tag, AppToast.ToastButton.Gold));
            // Design 142: like any other notice, it can be closed without looking at the medal.
            Assert.Contains(all.OfType<Button>(), b => Equals(b.Tag, AppToast.ToastCloseTag));
        });
        Assert.Null(error);
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in Walk(child)) yield return d;
    }
}
