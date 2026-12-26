using System;
using System.Linq;
using System.Reflection;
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

/// <summary>
/// The rank badge outside the Ranking table (docs/design/design_insignias_rango, 45c): the room's roster
/// puts it beside each avatar. The refusal is the point: a <c>ladder_rank</c> the server did not
/// send must draw NO badge, never a Discovery one — that would tell a player on the ladder that
/// they are not. The rooms LIST wears the host's badge again since 2026-11-10 (the maintainer's call
/// over design 86), with the same refusal: no place from the server, no badge.
/// </summary>
[Collection("wpf-and-language")]
public class RoomBadgesTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void TheRoomsRowWearsTheBadgeOnlyWhenTheServerSaidWhere()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            Assert.Empty(Badges(RoomCard(ladderRank: null)));
            Assert.Single(Badges(RoomCard(ladderRank: 0)));   // Discovery: a badge with no numeral
            Assert.Single(Badges(RoomCard(ladderRank: 3)));
        });
        Assert.Null(error);
    }

    [Fact]
    public void TheRosterRowWearsTheBadgeOnlyWhenTheServerSaidWhere()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            Assert.Empty(Badges(MemberRow(tab, ladderRank: null)));

            var badge = Assert.Single(Badges(MemberRow(tab, ladderRank: 7)));
            Assert.Equal(RankAge.Fortress, badge.Tag);   // 1383
            Assert.Equal(MultiplayerTab.RosterBadgeWidth, badge.Width);
        });
        Assert.Null(error);
    }

    [Fact]
    public void TheDetailLineNamesTheAgeOnlyWhenItIsKnown()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            var fortress = Strings.Get(RankAges.NameKey(RankAge.Fortress));
            Assert.EndsWith(" · " + fortress, DetailLine(tab, ladderRank: 7));
            Assert.DoesNotContain(fortress, DetailLine(tab, ladderRank: null));
        });
        Assert.Null(error);
    }

    /// <summary>
    /// 45d, the global players panel. A badge only when the server sent the place — 0 draws
    /// Discovery, absent draws nothing — and a row carrying one is no taller than a row without.
    /// </summary>
    [Fact]
    public void ThePlayersPanelBadgeFollowsTheServerAndDoesNotGrowTheRow()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            var users = (System.Collections.IList)typeof(MultiplayerTab)
                .GetField("_globalOnlineUsers", Private)!.GetValue(tab)!;
            users.Add(new MultiplayerTab.OnlinePlayer("u1", "ranked", null, "idle", 1450.0, 80.0, 3));
            users.Add(new MultiplayerTab.OnlinePlayer("u2", "newcomer", null, "idle", 1500.0, 350.0, 0));
            users.Add(new MultiplayerTab.OnlinePlayer("u3", "unknown", null, "idle", 1500.0, 80.0, null));
            typeof(MultiplayerTab).GetMethod("RenderPlayersPanel", Private)!.Invoke(tab, null);

            var panel = tab.PlayersPanel;
            panel.Measure(new Size(260, double.PositiveInfinity));
            panel.Arrange(new Rect(0, 0, 260, panel.DesiredSize.Height));

            var rows = panel.Children.OfType<Grid>().ToList();
            FrameworkElement RowOf(string login) => rows.Single(r => Walk(r).OfType<TextBlock>().Any(t => t.Text == login));
            Assert.Equal(RankAge.Industrial, Assert.Single(Badges(RowOf("ranked"))).Tag);
            Assert.Equal(RankAge.Discovery, Assert.Single(Badges(RowOf("newcomer"))).Tag);
            Assert.Empty(Badges(RowOf("unknown")));
            Assert.Equal(RowOf("unknown").ActualHeight, RowOf("ranked").ActualHeight, 1);
        });
        Assert.Null(error);
    }

    /// <summary>The three dots fit in the row they stand in (design 163).</summary>
    [Fact]
    public void TheDotsOfAPlayerDoNotGrowTheRow()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            var users = (System.Collections.IList)typeof(MultiplayerTab)
                .GetField("_globalOnlineUsers", Private)!.GetValue(tab)!;
            users.Add(new MultiplayerTab.OnlinePlayer("u1", "ranked", null, "idle", 1450.0, 80.0, 3));
            double Height()
            {
                typeof(MultiplayerTab).GetMethod("RenderPlayersPanel", Private)!.Invoke(tab, null);
                var panel = tab.PlayersPanel;
                panel.Measure(new Size(260, double.PositiveInfinity));
                panel.Arrange(new Rect(0, 0, 260, panel.DesiredSize.Height));
                return Assert.Single(panel.Children.OfType<Grid>()).ActualHeight;
            }
            var before = Height();
            tab.PreviewSocial();
            Assert.Equal(before, Height(), 1);
            Assert.Equal(MultiplayerTab.PlayersRowHeight, before, 1);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// A list badge glows like the Ranking table's (the maintainer, 2026-12-22): the brighter
    /// picture over a still light of its age, embers lit from Imperial up. It stays still, so a list
    /// costs nothing, and its row lights it while the pointer is on it, and puts it back after.
    /// The rooms list and the room's roster here; the chat and the players panel use the same
    /// builder.
    /// </summary>
    [Fact]
    public void AListBadgeGlowsAndLightsWhileThePointerIsOnItsRow()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = true;
            try
            {
                var tab = new MultiplayerTab();
                foreach (var row in new[] { RoomCard(ladderRank: 3), MemberRow(tab, 3) })
                {
                    var slot = (Border)Walk(row).OfType<FrameworkElement>()
                        .Single(e => Equals(e.Tag, MultiplayerTab.ListBadgeSlotTag));
                    var still = (FrameworkElement)slot.Child;
                    Assert.Equal(0, RankBadge.AnimationCount(still));
                    var age = (RankAge)still.Tag;
                    var layers = Walk(still).OfType<FrameworkElement>().ToList();
                    Assert.Equal(RankBadgeTiming.HaloOf(age).Opacity,
                        layers.Single(e => Equals(e.Tag, RankBadge.Layer.Halo)).Opacity);
                    var art = (Image)layers.Single(e => Equals(e.Tag, RankBadge.Layer.Art));
                    Assert.Same(RankBadgeImages.Vivid(age, still.Width).Source, art.Source);
                    Assert.Equal(still.Height, slot.Height);

                    row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
                    var lit = (FrameworkElement)slot.Child;
                    Assert.NotSame(still, lit);
                    Assert.True(RankBadge.AnimationCount(lit) > 0);
                    row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
                    Assert.Same(still, slot.Child);
                }
            }
            finally { RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The host of a ranked 2v2 wears TWO shields, wider than one. The row kept a flat 30 px for the
    /// badge and WPF cut its right side off, whatever the rank (the maintainer's capture,
    /// 2026-12-21). Nothing may clip it, and it keeps its distance from the photo and the name.
    /// </summary>
    [Fact]
    public void ATeamBadgeInTheRoomsListIsNotCut()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            // Through the list: the widest badge in it decides the place every row keeps.
            var tab = new MultiplayerTab();
            var rooms = RoomListDemoData.TeamRooms(DateTime.UtcNow).ToList();
            typeof(MultiplayerTab).GetMethod("RenderRoomRows", Private)!.Invoke(tab, new object?[] { rooms });
            foreach (var lobby in rooms)
            {
                var card = KeyedPanel.FindById(tab.RoomsListPanel, "RoomRow:" + lobby.Id)!;
                card.Measure(new Size(1200, 60));
                card.Arrange(new Rect(0, 0, 1200, 60));
                card.UpdateLayout();

                var badge = Assert.Single(Walk(card).OfType<FrameworkElement>(), e => e.Tag is RankBadge.TeamBadgeTag);
                for (DependencyObject? e = badge; e is FrameworkElement f && !ReferenceEquals(f, card); e = LogicalTreeHelper.GetParent(e))
                {
                    Assert.Null(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(f));
                    Assert.False(f.ClipToBounds);
                }

                var name = Walk(card).OfType<TextBlock>().Single(t => t.Text == lobby.Host!.DisplayName);
                double Left(FrameworkElement e) => e.TranslatePoint(new Point(0, 0), card).X;
                Assert.True(Left(name) - (Left(badge) + badge.ActualWidth) >= 8, lobby.Title);
            }
        });
        Assert.Null(error);
    }

    /// <summary>A Sovereign's rays reach a third of its width past the badge's box: in the chat they
    /// were on the player's name. The gap grows with the rank's ornaments and never shrinks.</summary>
    [Theory]
    [InlineData(14, 6)]
    [InlineData(19, 7)]
    [InlineData(22, 10)]
    [InlineData(24, 8)]
    public void NoRanksOrnamentsReachTheTextBesideIt(double width, double gap)
    {
        foreach (var age in Enum.GetValues<RankAge>())
        {
            var o = RankBadgeArt.Overhang(age, width);
            var left = RankBadgeArt.GapToText(age, width, gap);
            Assert.True(left >= gap);
            Assert.True(left - Math.Max(o.Left, o.Right) >= RankBadgeArt.ClearOfText, age.ToString());
        }
        Assert.Equal(gap, RankBadgeArt.GapToText(RankAge.Discovery, width, gap));
    }

    /// <summary>Two players one under the other: the crown of the lower one stays off the badge of
    /// the upper one, whatever their ranks (2 px of margin between rows).</summary>
    [Fact]
    public void NoRanksCrownReachesTheRowAboveInThePlayersPanel()
    {
        foreach (var age in Enum.GetValues<RankAge>())
        {
            var w = MultiplayerTab.PlayersBadgeWidth;
            var o = RankBadgeArt.Overhang(age, w);
            Assert.True(w * 7 / 6 + o.Top + o.Bottom <= MultiplayerTab.PlayersRowHeight + 2, age.ToString());
        }
    }

    // ── helpers ──

    private static FrameworkElement RoomCard(int? ladderRank)
    {
        var tab = new MultiplayerTab();
        var lobby = new LobbySummary
        {
            Id = "abc123",
            Title = "Sala de prueba",
            ModId = "wol",
            MaxPlayers = 2,
            Status = "open",
            Host = new LobbyHost { Id = "u1", DiscordUsername = "host", LadderRank = ladderRank, Rating = 1450, GamesPlayed = 20 },
        };
        return (FrameworkElement)typeof(MultiplayerTab)
            .GetMethod("BuildRoomCard", Private)!
            .Invoke(tab, new object[] { lobby, 0 })!;
    }

    private static object Member(int? ladderRank)
    {
        var type = typeof(MultiplayerTab).GetNestedType("RoomMemberEntry", BindingFlags.NonPublic)!;
        var m = Activator.CreateInstance(type, nonPublic: true)!;
        type.GetProperty("UserId")!.SetValue(m, "u2");
        type.GetProperty("Login")!.SetValue(m, "rival");
        type.GetProperty("Rating")!.SetValue(m, 1383.0);
        type.GetProperty("Rd")!.SetValue(m, 80.0);
        type.GetProperty("LadderRank")!.SetValue(m, ladderRank);
        return m;
    }

    private static FrameworkElement MemberRow(MultiplayerTab tab, int? ladderRank)
        => (FrameworkElement)typeof(MultiplayerTab)
            .GetMethod("BuildMemberRow", Private)!
            .Invoke(tab, new[] { Member(ladderRank) })!;

    private static string DetailLine(MultiplayerTab tab, int? ladderRank)
        => (string)typeof(MultiplayerTab)
            .GetMethod("MemberDetailLine", Private)!
            .Invoke(tab, new[] { Member(ladderRank) })!;

    /// <summary>Every badge in the element's logical tree — a badge's root carries its age as Tag.</summary>
    private static FrameworkElement[] Badges(DependencyObject root)
        => Walk(root).OfType<FrameworkElement>().Where(e => e.Tag is RankAge).ToArray();

    private static System.Collections.Generic.IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in Walk(child)) yield return d;
    }
}
