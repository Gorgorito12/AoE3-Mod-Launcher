using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The rating preview (design handoff 55): every scene has a name the Settings list and
/// <c>--demo-elo=&lt;scene&gt;</c> share, the sample is coherent across screens, and the ranking
/// scene draws what 55a draws.
/// </summary>
[Collection("wpf-and-language")]
public class EloPreviewTests
{
    [Fact]
    public void EverySceneHasANameThatComesBackAsItself_AndALabel()
    {
        foreach (var scene in EloDemoData.Scenes)
        {
            Assert.Equal(scene, EloDemoData.SceneByName(EloDemoData.NameOf(scene)));
            Assert.Equal(scene, EloDemoData.SceneByName(EloDemoData.NameOf(scene).ToUpperInvariant()));
            var key = EloDemoData.LabelKeyOf(scene);
            Assert.NotEqual(key, Strings.GetIn(Strings.LangEs, key));
            Assert.NotEqual(key, Strings.GetIn(Strings.LangEn, key));
        }
        Assert.Equal(EloPreviewScene.Ranking, EloDemoData.SceneByName(null));
        Assert.Equal(EloPreviewScene.Ranking, EloDemoData.SceneByName("nope"));
    }

    /// <summary>
    /// The sample is ONE community: the viewer is ranked in 1v1 and placing in teams on the
    /// ranking AND on the profile, so two screens of the preview never contradict each other.
    /// </summary>
    [Fact]
    public void TheViewerIsTheSamePlayerOnEveryScreen()
    {
        var stats = StatsDemoData.Community();
        Assert.Contains(stats.Leaderboard, r => r.UserId == EloDemoData.ViewerId);
        Assert.DoesNotContain(stats.LeaderboardTeam!, r => r.UserId == EloDemoData.ViewerId);
        var placing = Assert.Single(stats.LeaderboardTeamPlacement!, r => r.UserId == EloDemoData.ViewerId);

        var profile = EloDemoData.Profile();
        Assert.Equal(EloDemoData.ViewerId, profile.User.Id);
        var mine = stats.Leaderboard.First(r => r.UserId == EloDemoData.ViewerId);
        Assert.Equal(mine.Rank, profile.Standing.Ladders!.Default!.LadderRank);
        // The table's PEAK and the Profile's "Peak" are the same number on the same day.
        Assert.Equal(mine.RatingPeak, profile.Standing.Ladders.Default.RatingPeak);
        Assert.Equal(mine.RatingPeakAt, profile.Standing.Ladders.Default.RatingPeakAt);
        // A peak is never under the rating it is the peak of.
        Assert.All(stats.Leaderboard.Concat(stats.LeaderboardTeam!), r => Assert.True(r.RatingPeak >= r.Rating));
        Assert.Equal(placing.PlacementPlayed, profile.Standing.Ladders.Team!.PlacementPlayed);
        Assert.Equal(placing.PlacementPlayed, profile.Standing.Ladders.Team.PlacementResults!.Count);
    }

    /// <summary>The placement rows come in the server's order: most matches first, then by name.</summary>
    [Fact]
    public void ThePlacementSampleIsInTheServersOrder()
    {
        foreach (var team in new[] { false, true })
        {
            var rows = StatsDemoData.DemoPlacement(team);
            var ordered = rows.OrderByDescending(r => r.PlacementPlayed)
                .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
            Assert.Equal(ordered.Select(r => r.UserId), rows.Select(r => r.UserId));
        }
    }

    /// <summary>
    /// 55a as design 93 draws it: the first three on the podium and the rest in the table, the
    /// viewer's own row marked "YOU", the streak pills from 3, INACTIVE on an inactive player, and
    /// the placement rows after them; the summary counts the whole ladder.
    /// </summary>
    [Fact]
    public void TheRankingSceneDrawsTheHandoffsStates()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            // No window: the rows are built synchronously, and a window shown here would end the
            // test application for the snapshot harness that runs after this class's other tests.
            {
                var tab = new MultiplayerTab();
                tab.ShowDemoElo("ranking");
                tab.Measure(new Size(1440, 1000));
                tab.Arrange(new Rect(0, 0, 1440, 1000));

                var rows = tab.RankingBody.Children.OfType<Border>().ToList();
                var ranked = rows.Where(b => b.Tag is LeaderboardRow).ToList();
                // The players being placed are tiles in a grid of their own (design 107).
                var placing = tab.RankingBody.Children.OfType<Panel>()
                    .Where(p => Equals(p.Tag, MultiplayerTab.PlacementTilesTag))
                    .SelectMany(p => p.Children.OfType<Border>()).Where(b => b.Tag is PlacementRow).ToList();
                var table = StatsDemoData.DemoLadder().Skip(RankingGroups.PodiumPlaces).ToList();
                Assert.Equal(table.Count, ranked.Count);
                Assert.Equal(StatsDemoData.DemoPlacement().Count, placing.Count);
                Assert.Equal(RankingGroups.PodiumPlaces, Walk(tab.RankingPodiumHost).OfType<FrameworkElement>()
                    .Count(e => Equals(e.Tag, MultiplayerTab.PodiumCardTag)));

                var mine = Assert.Single(ranked, b => ((LeaderboardRow)b.Tag).UserId == EloDemoData.ViewerId);
                Assert.NotNull(mine.Background);
                Assert.Contains(Texts(mine), t => t == Strings.Get("MpRankYouTag"));

                // The PEAK column (2026-10-28): headed, and the viewer's own peak in his row.
                Assert.Contains(Texts(tab.RankingHeaderHost), t => t == Strings.Get("MpRankColPeak"));
                Assert.Contains(Texts(mine), t => t == "1720");

                var pills = ranked.Count(b => Tagged(b, "StreakPill"));
                Assert.Equal(table.Count(r => r.Streak >= 3), pills);
                Assert.Equal(table.Count(r => r.Inactive == true),
                    ranked.Count(b => Tagged(b, "InactiveTag")));

                // The summary is built from runs (its figures are in another face), so its Text is empty.
                var summary = string.Concat(tab.RankingSubtitleText.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
                Assert.Contains(StatsDemoData.DemoLadder().Count.ToString(), summary);
                Assert.Contains(StatsDemoData.DemoPlacement().Count.ToString(), summary);
            }
        });
        Assert.Null(error);
    }

    /// <summary>55c: with nobody ranked, the box takes the ranked rows' place and the placement rows follow.</summary>
    [Fact]
    public void ThePlacementSceneIsTheNobodyRankedBox()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            // No window: the rows are built synchronously, and a window shown here would end the
            // test application for the snapshot harness that runs after this class's other tests.
            {
                var tab = new MultiplayerTab();
                tab.ShowDemoElo("placement");
                tab.Measure(new Size(1440, 1000));
                tab.Arrange(new Rect(0, 0, 1440, 1000));

                var children = tab.RankingBody.Children.OfType<Border>().ToList();
                Assert.Equal("RankingEmptyPlacement", children[0].Tag);
                // Design 107: the headings name the RANKED rows' columns, so with nobody ranked
                // there are none; there is no podium.
                Assert.Empty(tab.RankingHeaderHost.Children);
                Assert.Equal(Visibility.Collapsed, tab.RankingPodiumHost.Visibility);

                // Everybody being placed is a tile saying "6/10".
                var tiles = tab.RankingBody.Children.OfType<Panel>()
                    .Single(p => Equals(p.Tag, MultiplayerTab.PlacementTilesTag)).Children.OfType<Border>().ToList();
                Assert.NotEmpty(tiles);
                foreach (var b in tiles)
                {
                    var p = (PlacementRow)b.Tag;
                    Assert.Contains(AllText(b), t => t.Contains(
                        Strings.Format("MpPlacementProgressShort", p.PlacementPlayed, p.PlacementRequired)));
                }
            }
        });
        Assert.Null(error);
    }

    // --------------------------------------------------------------- the profile (55d-55f)

    /// <summary>Builds the real profile page for a sample, into a panel rather than a window.</summary>
    private static StackPanel ProfileOf(MultiplayerTab tab, EloProfileSample sample)
    {
        var body = new StackPanel { Width = 1200 };
        tab.ProfileBodyOverride = body;
        tab.ShowDemoEloProfile(sample);
        body.Measure(new Size(1200, double.PositiveInfinity));
        body.Arrange(new Rect(0, 0, 1200, body.DesiredSize.Height));
        return body;
    }

    private static Border EloCard(DependencyObject root)
        => Walk(root).OfType<Border>().Single(b => Equals(b.Tag, MultiplayerTab.EloCardTag));

    private static List<string> HeaderText(DependencyObject root)
        => AllText(Walk(root).OfType<Grid>().Single(b => Equals(b.Tag, "ProfileHeader")));

    private static void Press(DependencyObject root, string id)
        => Walk(root).OfType<Button>().Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == id)
            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static void ProfileInSpanish(Action<MultiplayerTab> body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try { body(new MultiplayerTab()); }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// 140a: one ladder on show and the other in its cell. In 1v1 the figure, what it moved over the curve,
    /// the peak and the low, the record and the streaks; in Teams, placing 2/5: the "?", five cells and what
    /// is left. The rivals belong to the ladder on show, three of them until asked for all.
    /// </summary>
    [Fact]
    public void TheProfileShowsOneLadder_AndTheOtherInItsCell() => ProfileInSpanish(tab =>
    {
        var body = ProfileOf(tab, EloDemoData.Profile() with { History = EloDemoData.History() });
        var solo = AllText(EloCard(body));
        Assert.Contains(solo, t => t == "1612");
        Assert.Contains(solo, t => t.StartsWith("M\u00e1ximo "));
        Assert.Contains(solo, t => t.StartsWith("M\u00ednimo "));
        Assert.Contains(solo, t => t == Strings.Get("MpProfileCellLongest"));
        // The rated record: 15-11 is 58 %.
        Assert.Contains(solo, t => t == "15\u201311  58 %");
        Assert.Contains(solo, t => t == "26 decididas");
        Assert.Contains(solo, t => t == "2/5");
        Assert.Single(Walk(EloCard(body)).OfType<RatingCurveChart>());
        Assert.False(Tagged(EloCard(body), "PlacementSegments"));

        // The header names where the player stands in each mode.
        Assert.Contains(HeaderText(body), t => t == "Equipos: en posicionamiento");

        int Rivals() => Walk(body).OfType<Grid>().Count(b => b.Tag is HeadToHeadEntry);
        Assert.Equal(ProfileModeView.RivalsFolded, Rivals());
        // Unfolding lists everybody the server sent.
        Press(body, "Profile:Rivals");
        Assert.Equal(6, Rivals());

        Press(body, "Profile:Mode:1");
        var team = AllText(EloCard(body));
        Assert.Contains(team, t => t == "1534?");
        Assert.Contains(team, t => t == "ELO provisional");
        Assert.Contains(team, t => t.StartsWith("Te quedan 3 partidas para tener ELO en Equipos."));
        Assert.True(Tagged(EloCard(body), "PlacementSegments"));
        Assert.DoesNotContain(team, t => t.StartsWith("M\u00e1ximo "));
        Assert.Empty(Walk(EloCard(body)).OfType<RatingCurveChart>());
        // And 1v1 is the one in the cell now.
        Assert.Contains(team, t => t == "1612");
    });

    /// <summary>Placing in 1v1 (6/10, own results coloured) and nothing yet in teams.</summary>
    [Fact]
    public void APlayerStillPlacingSeesTheQuestionMarkAndNoPeak() => ProfileInSpanish(tab =>
    {
        var body = ProfileOf(tab, EloDemoData.ProfilePlacing());
        var solo = AllText(EloCard(body));
        Assert.Contains(solo, t => t == "1490?");
        Assert.True(Tagged(EloCard(body), "PlacementSegments"));
        Assert.DoesNotContain(solo, t => t.StartsWith("M\u00e1ximo "));
        Assert.Contains(solo, t => t == Strings.Get("MpProfileCellNoGames"));
        Assert.Contains(HeaderText(body), t => t == Strings.Format("MpHeroPlacing", 6, 10, "1v1"));

        Press(body, "Profile:Mode:1");
        Assert.Contains(AllText(EloCard(body)), t => t.StartsWith("Todav\u00eda no tienes partidas por equipos puntuadas."));
    });

    /// <summary>Nothing rated anywhere: the sentence, and never a 1500 nobody earned.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_NoRatedMatchClaimsNoRating() => ProfileInSpanish(tab =>
    {
        var body = ProfileOf(tab, EloDemoData.ProfileNoGames());
        Assert.Contains(AllText(EloCard(body)), t => t == Strings.Get("MpProfileEloNone"));
        Assert.Contains(HeaderText(body), t => t == Strings.Get("MpHeroNoGames"));
        Assert.DoesNotContain(AllText(body), t => t.Contains("1500"));
        Assert.Contains(AllText(body), t => t == Strings.Get("MpProfileRivalsNone"));
    });

    /// <summary>Inactive keeps its record and shows the notice; a streak that ran out for lack of play says so,
    /// with the date it ended.</summary>
    [Fact]
    public void InactiveAndAnExpiredStreakSayWhy() => ProfileInSpanish(tab =>
    {
        var body = ProfileOf(tab, EloDemoData.ProfileLimits());
        Assert.True(Tagged(EloCard(body), "InactiveNotice"));
        Assert.Contains(HeaderText(body), t => t == Strings.Format("MpHeroOffTable", "1v1"));
        Assert.Contains(AllText(EloCard(body)), t => t == "15\u201311  58 %");
        Press(body, "Profile:Mode:1");
        Assert.False(Tagged(EloCard(body), "InactiveNotice"));
        Assert.Contains(AllText(EloCard(body)), t => t == "14\u20138  64 %");
        string head = Strings.Get("MpProfileStreakExpired").Split('{')[0];
        Assert.Contains(AllText(EloCard(body)), t => t.StartsWith(head));
    });

    /// <summary>
    /// An older backend sends no per-ladder standing: the 1v1 figure is put together from the top-level
    /// fields, which carry the record. There is nothing to switch to, and nothing the old payload did not
    /// carry (no streaks).
    /// </summary>
    [Fact]
    public void AnOlderBackendsProfileStillStatesTheRecord() => ProfileInSpanish(tab =>
    {
        var sample = EloDemoData.Profile();
        sample.Standing.Ladders = null;
        var body = ProfileOf(tab, sample);
        var solo = AllText(EloCard(body));
        Assert.Contains(solo, t => t == "15\u201311  58 %");
        Assert.DoesNotContain(solo, t => t == Strings.Get("MpProfileCellNow"));
        Assert.DoesNotContain(Walk(body).OfType<Button>(),
            b => System.Windows.Automation.AutomationProperties.GetAutomationId(b).StartsWith("Profile:Mode:"));
    });

    // --------------------------------------------------------------- rooms (55g-55h)

    /// <summary>A tab with a session whose room window is built but never shown.</summary>
    internal static MultiplayerTab RoomTab()
    {
        var tab = new MultiplayerTab { SuppressLobbyShow = true };
        tab.UseSessionForTests(new MultiplayerSession(new LauncherConfig()));
        return tab;
    }

    /// <summary>
    /// 55g: under the two players of a competitive 1v1, the SERVER's chance in one sentence and a
    /// bar; the rival's line carries "your record 9-2"; the heading names the format.
    /// </summary>
    [Fact]
    public void TheOneVersusOneRoomShowsTheServersOddsAndTheBalance()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try
            {
                var tab = RoomTab();
                tab.ShowDemoElo("room1v1");
                var w = tab.LobbyWindowForTests;
                Assert.NotNull(w);

                Assert.Equal("JUGADORES", w!.PlayersListHeader.Text);

                // The chance of winning lives in WHAT'S AT STAKE now (2026-11-18), once: this sample
                // has the server's odds and no stake (an older server), so the bar and its line.
                // Since design 116 it is the header card's band: mine and the rival's.
                Assert.Contains(AllText(w.RoomStakeCard), t => t == "62 %");
                Assert.Contains(AllText(w.RoomStakeCard), t => t == "38 %");
                Assert.DoesNotContain(AllText(w.RoomMembersPanel), t => t.Contains("62 %"));

                var lines = AllText(w.RoomMembersPanel);
                Assert.Contains(lines, t => t.Contains("tu balance 9\u20132"));
                // The balance is about the OTHER player: never on my own row.
                Assert.Single(lines, t => t.Contains("tu balance"));
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// 55h: a full competitive 2v2 with one player still to pick — two columns, the NO TEAM box,
    /// the odds card, the warning, and the reason Start is locked naming who has to pick.
    /// The host may move anybody, so every picker is live; a "?" marks the viewer's own placing
    /// rating. Bai Yu Feng is placing too, so HIS row has no number, only his progress — a rating
    /// still being placed is its owner's alone — and the odds are withheld while anybody in the
    /// room is placing, or the percentage would give his number back.
    /// </summary>
    [Fact]
    public void TheTeamRoomShowsBothColumnsTheOddsAndWhyStartIsLocked()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try
            {
                var tab = RoomTab();
                tab.ShowDemoElo("roomteams");
                var w = tab.LobbyWindowForTests;
                Assert.NotNull(w);
                Assert.Equal("EQUIPOS", w!.PlayersListHeader.Text);
                // Everybody inside, the one who has not picked too: four people hold the four seats.
                Assert.Equal("4 / 4", w.RoomPlayersCount.Text);

                var panel = w.RoomMembersPanel;
                var columns = Walk(panel).OfType<Border>().Where(b => Equals(b.Tag, MultiplayerTab.TeamColumnTag)).ToList();
                Assert.Equal(2, columns.Count);
                Assert.Equal(2, Walk(columns[0]).OfType<Grid>().Count(g => g.Tag is string id && id.StartsWith("demo-")));
                Assert.Equal(1, Walk(columns[1]).OfType<Grid>().Count(g => g.Tag is string id && id.StartsWith("demo-")));
                Assert.Contains(AllText(columns[0]), t => t.StartsWith("1534?"));

                var none = Walk(panel).OfType<Border>().Single(b => Equals(b.Tag, MultiplayerTab.NoTeamBoxTag));
                Assert.Contains(AllText(none), t => t == "Bai Yu Feng");
                // Somebody else still placing: his progress where his number would be, never the number.
                var bai = StatsDemoData.DemoPlacement(team: true).First(r => r.DisplayName == "Bai Yu Feng");
                Assert.Contains(AllText(none), t => t.StartsWith(
                    RatingDisplay.PlacementLabel(bai.PlacementPlayed, StatsDemoData.PlacementTeam, shortForm: true)));
                Assert.DoesNotContain(AllText(none), t => t.Contains(PlacementView.RatingText(bai.Rating!.Value)));

                // Why Start is locked is the footer's, and it names who has to pick.
                Assert.Equal("No se puede empezar: Bai Yu Feng todav\u00eda no eligi\u00f3 equipo.", w.RoomFooterSub.Text);

                // No odds while a side is incomplete: there is no match to give them on.
                Assert.DoesNotContain(AllText(w.RoomStakeCard), t => t.Contains('%'));

                tab.PickTeamAsync("demo-Bai Yu Feng", 2).GetAwaiter().GetResult();
                panel = w.RoomMembersPanel;

                // Withheld while anybody in the room is placing (the viewer and Bai both are), and said
                // where the chance would be: on the header's card, not among the players.
                Assert.Contains(AllText(w.RoomStakeCard), t => t == Strings.Get("StakeHiddenPlacementTeam"));
                Assert.DoesNotContain(AllText(w.RoomStakeCard).Concat(AllText(panel)), t => t.Contains("57"));

                // The host may move everybody: every picker is live.
                Assert.All(Walk(panel).OfType<Button>().Where(b => b.Content is "1" or "2"), b => Assert.True(b.IsEnabled));
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Picking a team in the sample moves the player at once (a sample has no server); once
    /// everybody is on a side and the sides are even, the reason says everything is ready.
    /// </summary>
    [Fact]
    public void PickingTheLastTeamUnlocksStart()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try
            {
                var tab = RoomTab();
                tab.ShowDemoElo("roomteams");
                Assert.False(tab.CurrentStartGate().CanStart);
                tab.PickTeamAsync("demo-Bai Yu Feng", 2).GetAwaiter().GetResult();
                Assert.True(tab.CurrentStartGate().CanStart);
                var w = tab.LobbyWindowForTests!;
                Assert.DoesNotContain(Walk(w.RoomMembersPanel).OfType<Border>(), b => Equals(b.Tag, MultiplayerTab.NoTeamBoxTag));
                Assert.Equal(Strings.Get("RoomFtTeamsFull"), w.RoomFooterTitle.Text);
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// In the narrow room window the host's row has the team picker and "remove" beside a name: the
    /// name gives way with an ellipsis. It was measured without a limit and cut mid-letter. The width
    /// is what the panel has in the smallest window (design 162: 514 less its padding).
    /// </summary>
    [Fact]
    public void ALongNameInATeamRoomEndsInAnEllipsis_NotCutByItsRow()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RoomTab();
            tab.ShowDemoElo("roomteams");
            var panel = tab.LobbyWindowForTests!.RoomMembersPanel;
            panel.Measure(new System.Windows.Size(488, double.PositiveInfinity));
            panel.Arrange(new System.Windows.Rect(0, 0, 488, panel.DesiredSize.Height));
            var name = Walk(panel).OfType<TextBlock>().Single(x => x.Text == "Geaf_Argento");
            var row = (FrameworkElement)name.Parent;
            Assert.True(row.ActualWidth < 100, $"the row has room to spare ({row.ActualWidth}): this proves nothing");
            Assert.True(name.ActualWidth <= row.ActualWidth, $"name {name.ActualWidth} in a row of {row.ActualWidth}");
        });
        Assert.Null(error);
    }

    /// <summary>A casual room of four is four people (87a): one list, no sides, nothing locked.</summary>
    [Fact]
    public void ACasualRoomOfFourIsOneListWithNoSides()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RoomTab();
            var sample = EloDemoData.RoomTeams();
            var casual = new RoomDemoData.Sample
            {
                Name = "casual-teams", Code = sample.Code, RoomName = sample.RoomName, Seats = 4,
                Competitive = false, Players = sample.Players, Odds = sample.Odds,
                ViewerId = sample.ViewerId, ViewerStanding = sample.ViewerStanding,
            };
            tab.ShowSampleRoom(casual);
            var panel = tab.LobbyWindowForTests!.RoomMembersPanel;
            Assert.DoesNotContain(Walk(panel).OfType<Border>(), b => Equals(b.Tag, MultiplayerTab.TeamColumnTag));
            Assert.DoesNotContain(Walk(tab.LobbyWindowForTests!.RoomStakeCard).OfType<Border>(), b => Equals(b.Tag, MultiplayerTab.OddsHiddenPlacementTag));
            Assert.True(tab.CurrentStartGate().CanStart);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Design 162: a team room counts down on a card above its teams, which stay in sight, and the card
    /// says the one thing this player has to do in the game. He has no helper here, so he picks by hand.
    /// </summary>
    [Fact]
    public void TheTeamCountdownSaysWhichTeamToPick_WithTheTeamsInSight()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try
            {
                var tab = RoomTab();
                tab.ShowDemoElo("countdown");
                var w = tab.LobbyWindowForTests!;
                Assert.Equal(Visibility.Visible, w.TeamCountdownOverlay.Visibility);
                Assert.Equal(Visibility.Collapsed, w.CountdownOverlay.Visibility);
                Assert.Equal(Visibility.Visible, w.LobbyLeftColumn.Visibility);
                Assert.Equal("Elige el equipo 1 en el juego", w.TeamCountdownTitle.Text);
                Assert.Equal("Juegas con Geaf_Argento. Si quedan en equipos distintos, la partida no contar\u00e1.", w.TeamCountdownFoot.Text);
                Assert.Equal(2, Walk(w.RoomMembersPanel).OfType<Border>().Count(b => Equals(b.Tag, MultiplayerTab.TeamColumnTag)));
                Assert.DoesNotContain(Walk(w.RoomMembersPanel).OfType<Button>(), b => b.IsVisible || b.Content is "1" or "2");
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// What the launch tells the game: this player's team, the one frozen at Start or, in a casual room
    /// where not everybody has one, his own mark; and for the host's game, the room's seats.
    /// </summary>
    [Theory]
    [InlineData("162-countdown", 1, true, 4)]        // the host, with the teams frozen
    [InlineData("162-countdown-hand", 2, true, 4)]   // whoever joins
    [InlineData("162-3v3", 1, true, 6)]
    [InlineData("162-casual", 1, true, 4)]           // his own mark
    [InlineData("162-changed", null, false, 4)]      // a casual room where nobody marked one
    [InlineData("87a", null, false, null)]           // a room without teams
    public void TheGameIsToldTheTeamAndTheSeatsOfTheRoom(string sample, int? team, bool anyTeam, int? seats)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RoomTab();
            var room = RoomDemoData.ByName(sample);
            tab.ShowSampleRoom(room);
            Assert.Equal(team, tab.MyGameTeam());
            Assert.Equal(anyTeam, tab.SomebodyHasATeam());
            Assert.Equal(seats ?? room.Seats, tab.RoomGameSeats());
        });
        Assert.Null(error);
    }

    /// <summary>With an observer in the room the game deals the teams again on every arrival, so nobody's is
    /// asked for, nobody is promised it, and the chat says which one to pick.</summary>
    [Fact]
    public void WithAnObserverNobodysTeamIsAskedForAndEachIsToldWhichToPick()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RoomTab();
            tab.ShowSampleRoom(RoomDemoData.ByName("162-casual"));
            Assert.Equal(1, tab.MyGameTeam());
            Assert.Null(tab.PickTeamWithObservers());

            tab.AddObserverForTests("zz-observer");
            Assert.Null(tab.MyGameTeam());
            Assert.True(tab.SomebodyHasATeam());
            Assert.Equal(Strings.Format("MpChatObserversPick", 1), tab.PickTeamWithObservers());

            // The line reaches the chat, and the card stops saying that the game does it.
            tab.ShowSampleRoom(RoomDemoData.ByName("170-countdown"));
            var w = tab.LobbyWindowForTests!;
            Assert.Contains(Walk(w.ChatLogPanel).OfType<TextBox>(), t => t.Text == Strings.Format("MpChatObserversPick", 1));
            Assert.Equal(Strings.Format("RoomCdPick", 1), w.TeamCountdownTitle.Text);

            tab.ShowSampleRoom(RoomDemoData.ByName("162-changed"));
            tab.AddObserverForTests("zz-observer");
            Assert.Equal(Strings.Get("MpChatObserversPickAny"), tab.PickTeamWithObservers());
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Design 172: a room says from the start which team to pick in the game when somebody observes, and a
    /// room with nobody observing says nothing new.
    /// </summary>
    [Theory]
    [InlineData("172-watch", "Tú observas: en el juego, elige el equipo\u00A03.")]
    [InlineData("172-teams", "Tú observas: en el juego, elige el equipo\u00A03.")]
    [InlineData("172-ranked-teams", "Tú observas: en el juego, elige el equipo\u00A03.")]
    [InlineData("172-ranked-teams-play", "Hay un observador: en el juego, tú eliges el equipo\u00A02. Si alguien queda en otro, la partida no cuenta.")]
    [InlineData("172-ranked-teams-count", null)]   // the countdown's card says it bigger
    [InlineData("87b", null)]
    [InlineData("162", null)]
    public void TheTeamToPickIsSaidBeforeTheCountdown(string sample, string? words)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage(Strings.LangEs);
                var tab = RoomTab();
                tab.ShowSampleRoom(RoomDemoData.ByName(sample));
                var notices = Walk(tab.LobbyWindowForTests!.RoomMembersPanel).OfType<Border>().Where(b => Equals(b.Tag, MultiplayerTab.PickNoticeTag)).ToList();
                if (words == null) Assert.Empty(notices);
                else Assert.Contains(words, AllText(Assert.Single(notices)));
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>In the match the observer's row says that he watches it and his footer leaves the room; the
    /// players' rows are the ones of always (design 172).</summary>
    [Fact]
    public void InTheMatchTheObserverIsToldThatHeWatches()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage(Strings.LangEs);
                var tab = RoomTab();
                tab.ShowSampleRoom(RoomDemoData.ByName("172-game"));
                var w = tab.LobbyWindowForTests!;
                var rows = AllText(w.RoomMembersPanel).ToList();
                Assert.Contains("Observa la partida", rows);
                Assert.Equal(2, rows.Count(t => t == Strings.Get("RoomStPlaying")));
                Assert.Equal(Visibility.Visible, w.LeaveRoomButton.Visibility);
                Assert.NotEqual(Visibility.Visible, w.InGameCancelButton.Visibility);
                Assert.Contains("Observas la partida", AllText(w.RoomFooter));
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>Somebody ready who has no team yet keeps their name: with "ready" on the same line as the
    /// host's 1 | 2 and "remove", it read "M…".</summary>
    [Fact]
    public void WhoeverIsReadyWithoutATeamKeepsTheirName()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RoomTab();
            tab.ShowSampleRoom(RoomDemoData.ByName("87d"));
            var box = Walk(tab.LobbyWindowForTests!.RoomMembersPanel).OfType<Border>().Single(b => Equals(b.Tag, MultiplayerTab.NoTeamBoxTag));
            box.Measure(new System.Windows.Size(560, double.PositiveInfinity));
            box.Arrange(new System.Windows.Rect(0, 0, 560, box.DesiredSize.Height));
            var name = Walk(box).OfType<TextBlock>().Single(t => t.Text == "Malinche");
            var given = name.ActualWidth;
            name.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(given >= name.DesiredSize.Width - 0.5, $"{given} of {name.DesiredSize.Width}");
            Assert.Contains(AllText(box), t => t == Strings.Get("RoomStReady"));
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The teams with the keyboard alone (design 162): every button of the panel takes the focus with Tab
    /// and has a name to be read, in the room, with a swap asked, arranging the teams and in a casual room.
    /// </summary>
    [Theory]
    [InlineData("162", false)]
    [InlineData("162", true)]
    [InlineData("162-asked", false)]
    [InlineData("162-guest", false)]
    [InlineData("162-casual", false)]
    public void EveryButtonOfTheTeamsIsReachedWithTheKeyboard(string sample, bool arranging)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RoomTab();
            tab.ShowSampleRoom(RoomDemoData.ByName(sample));
            var panel = tab.LobbyWindowForTests!.RoomMembersPanel;
            Button? Named(string id) => Walk(tab.LobbyWindowForTests!).OfType<Button>()
                .FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == id);
            if (arranging)
            {
                Named("RoomEditTeams")!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.NotNull(Named("RoomEditSave"));
            }
            var buttons = Walk(panel).OfType<Button>().Where(b => b.Visibility == Visibility.Visible).ToList();
            Assert.NotEmpty(buttons);
            Assert.All(buttons, b =>
            {
                Assert.True(b.Focusable && b.IsTabStop, $"{b.Content} is not reached with Tab");
                var name = System.Windows.Automation.AutomationProperties.GetName(b);
                Assert.True(!string.IsNullOrWhiteSpace(name) || b.Content is string { Length: > 0 }
                    || Walk(b).OfType<TextBlock>().Any(t => t.Text.Length > 0), "a button with nothing to read");
            });
        });
        Assert.Null(error);
    }

    /// <summary>The countdown frame's teams: ids to 1 or 2; anything else is no line-up at all.</summary>
    [Fact]
    public void TheCountdownFramesTeamsAreReadOrIgnored()
    {
        using var withTeams = System.Text.Json.JsonDocument.Parse(
            "{\"type\":\"game_countdown\",\"duration_ms\":5000,\"teams\":{\"a\":1,\"b\":2,\"c\":3}}");
        var teams = MultiplayerTab.ParseCountdownTeams(withTeams.RootElement);
        Assert.NotNull(teams);
        Assert.Equal(new[] { "a", "b" }, teams!.Keys.OrderBy(k => k));
        using var none = System.Text.Json.JsonDocument.Parse("{\"type\":\"game_countdown\",\"teams\":null}");
        Assert.Null(MultiplayerTab.ParseCountdownTeams(none.RootElement));
        using var old = System.Text.Json.JsonDocument.Parse("{\"type\":\"game_countdown\"}");
        Assert.Null(MultiplayerTab.ParseCountdownTeams(old.RootElement));
    }

    /// <summary>
    /// 55j: the five cases. A streak shows the pill; the anti-farm win shows "40 %" beside the
    /// delta and the sentence after "+5 (40 %):"; the teams that did not match name the game's
    /// sides; the new-account loss reads "—" and NO PUNTUADA; the finished placement names the
    /// place.
    /// </summary>
    [Fact]
    public void TheResultCardSaysWhatEachCaseIs()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try
            {
                var cases = EloDemoData.ResultCases();
                Assert.Equal(new[]
                {
                    ResultCase.Streak, ResultCase.AntiFarm, ResultCase.Unrated, ResultCase.Unrated,
                    ResultCase.PlacementDone,
                }, cases.Select(c => c.Case));

                var streak = MatchResultCard.BuildCaseCard(cases[0]);
                Assert.True(Tagged(streak, "StreakPill"));
                Assert.Contains(AllText(streak), t => t == "contra Siux \u00B7 1v1");
                Assert.Contains(AllText(streak), t => t == "1598 \u2192 1612");

                var farm = AllText(MatchResultCard.BuildCaseCard(cases[1]));
                Assert.Contains(farm, t => t == "40 %");
                Assert.Contains(farm, t => t.StartsWith("+5 (40 %): 8.\u00aa victoria seguida contra este rival."));

                var mismatch = MatchResultCard.BuildCaseCard(cases[2]);
                Assert.True(Tagged(mismatch, "UnratedTag"));
                Assert.Contains(AllText(mismatch), t => t == "Gorgorito12 y Geaf_Argento contra Lincoln y Bai Yu Feng \u00B7 2v2");
                Assert.Contains(AllText(mismatch), t => t.EndsWith("(en el juego: Gorgorito12 y Lincoln contra Geaf_Argento y Bai Yu Feng)."));

                var fresh = AllText(MatchResultCard.BuildCaseCard(cases[3]));
                Assert.Contains(fresh, t => t == Strings.Get("MpDash"));
                Assert.Contains(fresh, t => t == "Esta partida no cont\u00f3 para el ELO (cuenta nueva y partida muy corta).");

                var placed = MatchResultCard.BuildCaseCard(cases[4]);
                Assert.Contains(AllText(placed), t => t == "Entras en la tabla en el puesto 7.");
                Assert.Contains(Walk(placed).OfType<FrameworkElement>(), e => e.Tag is RankAge);
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>The anti-farm LOSER's line names who beat him and how many times.</summary>
    [Fact]
    public void TheAntiFarmLoserIsToldWhoBeatHimAndHowOften()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try
            {
                var lost = new MatchOutcomeView(MatchVerdict.Loss, "wol", null, 1200, 2, 1616, 1612,
                    "Pedro", null, 0, 0, 90)
                { EloFactor = 0.4, FarmStreak = 8, FarmRivalNames = "Pedro" };
                Assert.Equal(ResultCase.AntiFarm, lost.Case);
                Assert.Contains(AllText(MatchResultCard.BuildCaseCard(lost)),
                    t => t.StartsWith("-4 (40 %): Pedro te gan\u00f3 8 veces seguidas."));
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Match by match, open: the anti-farm win shows "· 40 %" beside "+5"; the 2v2 that did not count names the
    /// rivals, says so and why, and has no rating move; the tournament's game names its round and never shows a
    /// percentage; the unreadable match says what could not be read; the casual one says who won all the same.
    /// </summary>
    [Fact]
    public void TheHistoryRowsSayWhatEachMatchWas() => ProfileInSpanish(tab =>
    {
        var rows = EloDemoData.History();
        Border Card(int i) => tab.BuildHistoryRow(rows[i], EloDemoData.ViewerId, open: true);

        var farmed = Card(0);
        var farmedText = AllText(farmed);
        Assert.Contains(farmedText, t => t == "+5");
        Assert.Contains(Walk(farmed).OfType<TextBlock>(),
            t => Equals(t.Tag, MultiplayerTab.HistoryFarmTag) && t.Text == "\u00B7 40 %");
        Assert.Contains(farmedText, t => t == "Aluclown");
        Assert.Contains(farmedText, t => t == "Competitiva · 1v1");
        Assert.Contains(farmedText, t => t == "1607 \u2192 1612");
        Assert.Contains(farmedText, t => t == "Great Plains");
        Assert.Contains(farmedText, t => t == "19 min");
        // The panel's foot has the hour the match started, no span.
        var hour = MatchHistoryView.FormatStart(MatchHistoryView.ParseLocal(rows[0].StartedAt), null, Strings.Culture)!;
        Assert.Contains(farmedText, t => t.EndsWith(" \u00B7 " + hour));
        Assert.DoesNotContain(farmedText, t => t.Contains(" \u2013 "));
        Assert.False(Tagged(farmed, MultiplayerTab.HistoryUncountedTag));

        var plain = Card(1);
        Assert.False(Tagged(plain, MultiplayerTab.HistoryFarmTag));
        Assert.Contains(AllText(plain), t => t == "+14");
        // Closed, a row says none of its players' changes.
        Assert.DoesNotContain(AllText(tab.BuildHistoryRow(rows[1], EloDemoData.ViewerId)), t => t == "-14");
        Assert.Contains(AllText(plain), t => t == "-14");

        var mismatch = Card(2);
        var mismatchText = AllText(mismatch);
        Assert.True(Tagged(mismatch, MultiplayerTab.HistoryUncountedTag));
        Assert.Contains(mismatchText, t => t == "No cont\u00f3");
        Assert.Contains(mismatchText, t => t == "Pedro y Sara");
        Assert.Contains(mismatchText, t => t == "Competitiva · 2v2");
        Assert.Contains(mismatchText, t => t == "Los equipos del juego no coincidieron con los de la sala.");
        Assert.DoesNotContain(mismatchText, t => t.Contains('\u2192'));

        Assert.Contains(AllText(Card(3)),
            t => t == "Esta partida no cont\u00f3 para el ELO (cuenta nueva y partida muy corta).");

        var cup = Card(4);
        var cupText = AllText(cup);
        Assert.True(Tagged(cup, MultiplayerTab.HistoryTournamentTag));
        Assert.False(Tagged(cup, MultiplayerTab.HistoryUncountedTag));
        Assert.False(Tagged(cup, MultiplayerTab.HistoryFarmTag));
        Assert.Contains(cupText, t => t == "Torneo · 1v1");
        Assert.Contains(cupText, t => t == "Copa de septiembre, semifinal");
        Assert.Contains(cupText, t => t == "1602 \u2192 1593");

        Assert.Contains(AllText(Card(5)), t => t == "No se pudo leer el resultado: Record Game estaba desactivado.");

        var casualText = AllText(Card(6));
        Assert.Contains(casualText, t => t == "Casual · 2v2");
        Assert.Contains(casualText, t => t == "con Siux");
        Assert.Contains(casualText, t => t == "Sin ELO");
        Assert.Equal("V", ((TextBlock)Walk(Card(6)).OfType<Border>().First(b => Equals(b.Tag, MultiplayerTab.HistoryMarkTag)).Child).Text);

        // A placement match says how far it was, and never the rating it built.
        var placing = AllText(tab.BuildHistoryRow(rows[7], EloDemoData.ViewerId));
        Assert.Contains(placing, t => t == "2/5");
        Assert.DoesNotContain(placing, t => t.Contains('\u2192'));
    });

    /// <summary>
    /// A tournament game the anti-farm rule would have touched still never shows a percentage —
    /// the server never applies it to a bracket game, and 55k says so in as many words.
    /// </summary>
    [Fact]
    public void ATournamentCardNeverShowsAPercentage()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            var cup = EloDemoData.History()[4];
            cup.Result = 1;
            cup.RatingBefore = 1593;
            cup.RatingAfter = 1598;
            cup.EloFactor = 0.4;
            Assert.False(Tagged(tab.BuildHistoryRow(cup, EloDemoData.ViewerId), MultiplayerTab.HistoryFarmTag));
        });
        Assert.Null(error);
    }

    /// <summary>No odds from the server, no card: the launcher never works a probability out.</summary>
    [Fact]
    public void WithoutTheServersOddsThereIsNoCard()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RoomTab();
            tab.ShowSampleRoom(RoomDemoData.OneVOne());
            var w = tab.LobbyWindowForTests;
            Assert.NotNull(w);
            Assert.DoesNotContain(AllText(w!.RoomStakeCard), t => t.Contains('%') || t.StartsWith("+"));
        });
        Assert.Null(error);
    }

    // --------------------------------------------------------------- snapshots

    /// <summary>
    /// Renders the preview's scenes to PNG, in both languages and at a wide and a narrow width, for
    /// the handoff's screenshots. Does nothing unless <c>AOE3ML_ELO_PREVIEW_SNAPSHOTS</c> names a
    /// folder, like the tournament preview's snapshots.
    /// </summary>
    [Fact]
    public void Snapshots()
    {
        var folder = Environment.GetEnvironmentVariable("AOE3ML_ELO_PREVIEW_SNAPSHOTS");
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        var only = Environment.GetEnvironmentVariable("AOE3ML_ELO_PREVIEW_SCENES");

        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            // ONE window for everything: closing the last window ends the test application.
            var window = OffscreenWindow(1440, 1000);
            window.Show();
            try
            {
                foreach (var language in new[] { "es", "en" })
                {
                    var previous = Strings.Language;
                    Strings.SetLanguage(language);
                    try
                    {
                        // The profile's four samples (55d-55f), drawn into a panel in this window.
                        if (string.IsNullOrWhiteSpace(only)
                            || only.Split(',').Contains("profile", StringComparer.OrdinalIgnoreCase))
                        {
                            foreach (var (tag, sample) in new (string, Func<EloProfileSample>)[]
                                     {
                                         ("main", EloDemoData.Profile),
                                         ("placing", EloDemoData.ProfilePlacing),
                                         ("nogames", EloDemoData.ProfileNoGames),
                                         ("limits", EloDemoData.ProfileLimits),
                                         ("history", () => EloDemoData.Profile() with { History = EloDemoData.History() }),
                                         ("refund", () =>
                                         {
                                             var s = EloDemoData.Profile();
                                             s.Standing.Refunds = new List<RefundNotice> { EloDemoData.Refund() };
                                             return s;
                                         }),
                                     })
                            {
                                foreach (var (w, h0, size) in new[] { (1040.0, 1500.0, "wide"), (560.0, 1700.0, "narrow") })
                                {
                                    var h = h0;
                                    window.Width = w;
                                    window.Height = h;
                                    var body = new StackPanel { Margin = new Thickness(20) };
                                    window.Content = new Border
                                    {
                                        Background = (Brush)Application.Current.FindResource("MpAppBg"),
                                        Child = body,
                                    };
                                    var tab = new MultiplayerTab { ProfileBodyOverride = body };
                                    tab.ShowDemoEloProfile(sample());
                                    if (tag == "history")
                                    {
                                        // Its own section, opened from its tab.
                                        Press(body, "ProfileTab:History");
                                    }
                                    Settle(window);
                                    Settle(window);
                                    Save(window, Path.Combine(folder, $"{language}-profile-{tag}-{size}.png"));
                                }
                            }
                        }

                        foreach (var scene in EloDemoData.Scenes)
                        {
                            var name = EloDemoData.NameOf(scene);
                            // The profile scenes are drawn above, into this window.
                            if (scene is EloPreviewScene.Profile or EloPreviewScene.Refund or EloPreviewScene.History) continue;
                            if (!string.IsNullOrWhiteSpace(only)
                                && !only.Split(',').Contains(name, StringComparer.OrdinalIgnoreCase)) continue;

                            // The room scenes: the room window is built unshown and its content
                            // moved into this one.
                            if (scene is EloPreviewScene.Room1v1 or EloPreviewScene.RoomTeams
                                or EloPreviewScene.Countdown or EloPreviewScene.Result)
                            {
                                var roomTab = RoomTab();
                                roomTab.ShowDemoElo(name);
                                var lw = roomTab.LobbyWindowForTests;
                                if (lw == null) continue;
                                var content = (UIElement)lw.Content;
                                lw.Content = null;
                                window.Width = 980;
                                window.Height = 700;
                                window.Content = new Border
                                {
                                    Background = (Brush)Application.Current.FindResource("MpAppBg"),
                                    Child = content,
                                };
                                Settle(window);
                                Settle(window);
                                Save(window, Path.Combine(folder, $"{language}-{name}.png"));
                                continue;
                            }
                            if (!string.IsNullOrWhiteSpace(only)
                                && !only.Split(',').Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                            foreach (var (w, h, tag) in new[] { (1440.0, 1000.0, "wide"), (1100.0, 900.0, "narrow") })
                            {
                                window.Width = w;
                                window.Height = h;
                                var tab = new MultiplayerTab();
                                window.Content = tab;
                                if (tag == "narrow") tab.RankingWidthOverride = 540;
                                tab.ShowDemoElo(name);
                                Settle(window);
                                Settle(window);
                                Save(window, Path.Combine(folder, $"{language}-{name}-{tag}.png"));
                                if (scene is EloPreviewScene.Ranking)
                                {
                                    // The Teams side: the double shield, the viewer placing 2/5.
                                    tab.RankingModeTeam.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                                    Settle(window);
                                    Save(window, Path.Combine(folder, $"{language}-{name}-teams-{tag}.png"));
                                }
                            }
                            if (scene is EloPreviewScene.Ranking)
                            {
                                // A maximised window: the table fills the page and the rating bars
                                // take the surplus, so each name stays beside its own figure.
                                window.Width = 2000;
                                window.Height = 1000;
                                var wide = new MultiplayerTab();
                                window.Content = wide;
                                wide.ShowDemoElo(name);
                                Settle(window);
                                Settle(window);
                                Save(window, Path.Combine(folder, $"{language}-{name}-full.png"));

                                // A short window scrolled to the foot: the viewer's own row is out of
                                // sight, so the pinned copy shows — on the list's columns.
                                window.Width = 1440;
                                window.Height = 560;
                                var shortTab = new MultiplayerTab();
                                window.Content = shortTab;
                                shortTab.ShowDemoElo(name);
                                Settle(window);
                                shortTab.RankingRowsScroll.ScrollToEnd();
                                Settle(window);
                                Settle(window);
                                Save(window, Path.Combine(folder, $"{language}-{name}-pinned.png"));
                            }
                        }
                    }
                    finally { Strings.SetLanguage(previous); }
                }
            }
            finally
            {
                // Empty it while the window is alive, so whatever it held is UNLOADED: a room's
                // title bar subscribes to the language change on Loaded and only unsubscribes on
                // Unloaded, and left subscribed it would be called from the next test's thread.
                window.Content = null;
                Settle(window);
                window.Close();
            }
        });
        Assert.Null(error);
    }

    // --------------------------------------------------------------- helpers

    internal static Window OffscreenWindow(double width, double height) => new()
    {
        Width = width,
        Height = height,
        WindowStyle = WindowStyle.None,
        ShowInTaskbar = false,
        ShowActivated = false,
        Left = -30000,
        Top = -30000,
    };

    /// <summary>Everything the dispatcher has queued — layout passes, Loaded handlers.</summary>
    internal static void Settle(Window window)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.ContextIdle,
            new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        window.UpdateLayout();
    }

    internal static void Save(Window window, string file)
    {
        var target = (FrameworkElement)window.Content;
        var bmp = new RenderTargetBitmap(
            Math.Max(1, (int)target.ActualWidth), Math.Max(1, (int)target.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(target);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(file);
        png.Save(fs);
    }

    private static bool Tagged(DependencyObject root, string tag)
        => Walk(root).OfType<FrameworkElement>().Any(e => Equals(e.Tag, tag));

    private static System.Collections.Generic.IEnumerable<string> Texts(DependencyObject root)
        => Walk(root).OfType<TextBlock>().Select(t => t.Text);

    /// <summary>Every TextBlock's shown text, Runs included (a Run-built block's Text is empty).</summary>
    private static List<string> AllText(DependencyObject root)
        => Walk(root).OfType<TextBlock>().Select(RevealText.PlainTextOf).ToList();

    private static System.Collections.Generic.IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in Walk(child)) yield return d;
    }
}
