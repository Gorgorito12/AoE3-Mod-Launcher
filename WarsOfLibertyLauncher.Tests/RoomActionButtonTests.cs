using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The rooms list's one action per row, as design 150 draws it: green for the room you can join, the
/// solid blue only for the room that is theirs, and a slate button for anything else, a full room
/// among them: since design 172 it offers to tell you when a seat frees instead of saying "Full". The rule is <see cref="RoomActionRule"/>; these
/// check that the row paints what it decides.
/// </summary>
[Collection("wpf-and-language")]
public class RoomActionButtonTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private static LobbySummary Room(string id, int max, int current, string status = "open", string mod = "wol") => new()
    {
        Id = id,
        Title = "Sala " + id,
        ModId = mod,
        MaxPlayers = max,
        CurrentPlayers = current,
        Status = status,
        Host = new LobbyHost { Id = "someone-else", DiscordUsername = "host-" + id },
    };

    private static MultiplayerTab TabWithModInstalled(bool installed = true)
    {
        var tab = new MultiplayerTab();
        var config = new LauncherConfig();
        if (installed) config.GetState("wol").InstallPath = @"C:\Games\Wars of Liberty";
        typeof(MultiplayerTab).GetField("_config", Private)!.SetValue(tab, config);
        return tab;
    }

    private static Border Card(MultiplayerTab tab, LobbySummary lobby)
        => (Border)typeof(MultiplayerTab).GetMethod("BuildRoomCard", Private)!.Invoke(tab, new object[] { lobby, 0 })!;

    private static Button? ActionOf(Border card, LobbySummary lobby)
        => Descendants(card).OfType<Button>().SingleOrDefault(b => ReferenceEquals(b.Tag, lobby));

    private static object Res(string key) => Application.Current.FindResource(key);

    /// <summary>"Unirse" is the green one, so the rooms you can enter stand out, and "Ver sala" the only
    /// blue one.</summary>
    [Fact]
    public void EachRoomOffersWhatTheRuleSays_InItsOwnButton()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = TabWithModInstalled();

            var open = Room("OPEN0001", max: 4, current: 2);
            var join = ActionOf(Card(tab, open), open)!;
            Assert.Same(Res("RmListButtonJoin"), join.Style);
            Assert.Same(Res("RmRowButtonJoin"), ((Style)join.Style).BasedOn);
            Assert.Equal(Strings.Get("RmActJoin"), join.Content);
            Assert.True(join.IsEnabled);

            var game = Room("GAME0001", max: 2, current: 2, status: "in_game");
            var see = ActionOf(Card(tab, game), game)!;
            Assert.Same(Res("RmListButton"), see.Style);
            Assert.Equal(Strings.Get("RmActTellMe"), Words(see));
            Assert.Equal(Strings.Get("RmBellEnds"), Tip(see));
            Assert.True(see.IsEnabled);
            // Pressed, it says so and offers to take it back.
            see.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var told = ActionOf(Card(tab, game), game)!;
            Assert.Equal(Strings.Get("RmBellOn"), told.Content);
            Assert.Equal(Strings.Get("RmBellOff"), Tip(told));

            var other = Room("HDAY0001", max: 4, current: 1, mod: "hundred-days");
            var install = ActionOf(Card(tab, other), other)!;
            Assert.Equal(Strings.Get("RmActInstall"), install.Content);
            Assert.True(install.IsEnabled);
        });
        Assert.Null(error);
    }

    private static string Words(Button b) => b.Content as string ?? ((Panel)b.Content).Children.OfType<TextBlock>().Single().Text;

    private static string? Tip(Button b) => b.ToolTip as string ?? (b.ToolTip as TextBlock)?.Text ?? ((b.ToolTip as ContentControl)?.Content as TextBlock)?.Text;

    /// <summary>A full room offers the notice a match does, for when a seat frees (design 172). Its seats
    /// already say that it is full.</summary>
    [Fact]
    public void AFullRoomOffersToTellWhenASeatFrees()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = TabWithModInstalled();
            var full = Room("FULL0001", max: 4, current: 4);
            var ask = ActionOf(Card(tab, full), full)!;
            Assert.Equal(Strings.Get("RmActTellMe"), Words(ask));
            Assert.Equal(Strings.Get("RmBellSeat"), Tip(ask));
            ask.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(Strings.Get("RmBellOn"), ActionOf(Card(tab, full), full)!.Content);
        });
        Assert.Null(error);
    }

    /// <summary>The captions fit the action column in both languages, at every size of the list and of the
    /// text: 98 px in the smallest window.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_EveryCaptionFitsTheActionColumn()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                foreach (var language in new[] { "es", "en" })
                foreach (var text in new[] { 1, 1.25 })
                {
                    Strings.SetLanguage(language);
                    TextScale.Apply(text);
                    var column = RoomsTableLayout.Resolve(780 * text, text, ping: true).Columns.Single(c => c.Column == RoomColumn.Action).FixedWidth!.Value;
                    foreach (var action in Enum.GetValues<RoomAction>().Where(a => a != RoomAction.FriendsOnly))
                    {
                        var b = new Button
                        {
                            Style = (Style)Res(action == RoomAction.OpenMine ? "RmListButtonPrimary" : "RmListButton"),
                            Content = Strings.Get(RoomActionRule.CaptionKey(action)),
                        };
                        Fits(b);
                        if (action != RoomAction.TellMe) continue;
                        foreach (var asked in new[] { false, true })
                        {
                            MultiplayerTab.DressTellMe(b, asked);
                            Fits(b);
                        }
                    }
                    // My own search: past the column on purpose, never cut and never over the seats.
                    var stop = (Button)typeof(MultiplayerTab).GetMethod("BuildSearcherAction", Private)!
                        .Invoke(new MultiplayerTab(), new object[] { new QueueSearcher { TicketId = "t" }, RoomAction.OpenMine })!;
                    Assert.Equal(Strings.Get("QcStop"), stop.Content);
                    Fits(stop);
                    Assert.Equal(new Thickness(-MultiplayerTab.StopReach, 0, 0, 0), stop.Margin);
                    void Fits(Button b)
                    {
                        b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Assert.True(b.DesiredSize.Width <= column,
                            $"'{Words(b)}' ({language}, {text}) needs {b.DesiredSize.Width:0.#} px; the cell is {column:0.#}.");
                    }
                }
            }
            finally { Strings.SetLanguage(previous); TextScale.Apply(1); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The list is grouped under the design's three headings, in its order, and every row sits
    /// under the heading its own action belongs to.
    /// </summary>
    [Fact]
    public void TheListIsGroupedUnderTheThreeHeadingsInOrder()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = TabWithModInstalled();
            var rooms = new List<LobbySummary>
            {
                Room("FULL0001", max: 4, current: 4),
                Room("GAME0001", max: 2, current: 2, status: "in_game"),
                Room("OPEN0001", max: 4, current: 2),
            };
            typeof(MultiplayerTab).GetField("_lastBrowserList", Private)!.SetValue(tab, rooms);
            typeof(MultiplayerTab).GetMethod("RenderRoomRows", Private)!.Invoke(tab, new object?[] { rooms });

            var order = tab.RoomsListPanel.Children.OfType<FrameworkElement>()
                .Select(e => e.Tag switch
                {
                    LobbySummary l => l.Id,
                    string s => s,
                    _ => "?",
                })
                .ToList();
            Assert.Equal(new[]
            {
                "RoomGroup:" + RoomGroup.CanEnter, "OPEN0001",
                "RoomGroup:" + RoomGroup.InGame, "GAME0001",
                "RoomGroup:" + RoomGroup.Unavailable, "FULL0001",
            }, order);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Design 104a: a row wears the colour of its GROUP - green if you can enter, blue in a match,
    /// amber if not available - as its rim and as a tint, and no row is left grey.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_EveryRowWearsItsGroupsColour()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = TabWithModInstalled();
            var cases = new (LobbySummary Room, string Rim, string Tint)[]
            {
                (Room("OPEN0001", max: 4, current: 2), "RmGroupOpenRim", "RmRowTintOpen"),
                (Room("GAME0001", max: 2, current: 2, status: "in_game"), "RmGroupLiveRim", "RmRowTintLive"),
                (Room("FULL0001", max: 4, current: 4), "RmGroupOffRim", "RmRowTintOff"),
            };
            foreach (var (room, rim, tint) in cases)
            {
                var card = Card(tab, room);
                Assert.Same(tab.FindResource("RmRowCard"), card.Style);
                Assert.Same(Res(rim), card.BorderBrush);
                Assert.Equal(new Thickness(1), card.BorderThickness);
                var layer = Descendants(card).OfType<Border>().Single(b => Equals(b.Tag, "RoomTint"));
                Assert.Same(Res(tint), layer.Background);
            }
        });
        Assert.Null(error);
    }

    /// <summary>A password room's chip is purple (2026-11-14), the colour a password room wears in
    /// the create dialog and the room: it had gone grey with the other quiet chips.</summary>
    [Fact]
    public void ThePasswordChipIsPurple()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = TabWithModInstalled();
            var room = Room("PASS0001", max: 4, current: 2);
            room.IsPrivate = true;
            var card = Card(tab, room);
            var label = Descendants(card).OfType<TextBlock>()
                .Single(t => t.Text == Localization.Strings.Get("RmChipPassword"));
            var chip = (Border)((Panel)label.Parent).Parent;
            Assert.Same(Res("MpPrivateText"), label.Foreground);
            Assert.Same(Res("MpPrivateBg"), chip.Background);
            Assert.Same(Res("MpPrivateRim"), chip.BorderBrush);
            var dot = ((Panel)label.Parent).Children.OfType<System.Windows.Shapes.Ellipse>().Single();
            Assert.Same(Res("MpPrivate"), dot.Fill);
        });
        Assert.Null(error);
    }

    /// <summary>Four signal bars (104a): up to 60 ms all four, under 100 three, up to 150 two,
    /// slower one, and none for a ping that was not measured.</summary>
    [Theory]
    [InlineData(38, 4)]
    [InlineData(60, 4)]
    [InlineData(61, 3)]
    [InlineData(120, 3)]
    [InlineData(121, 2)]
    [InlineData(200, 2)]
    [InlineData(201, 1)]
    [InlineData(900, 1)]
    public void ThePingLightsTheDesignsBars(int ms, int bars)
    {
        Assert.Equal(bars, MultiplayerTab.LitBars(HostPingKind.Answered, ms));
        Assert.Equal(0, MultiplayerTab.LitBars(HostPingKind.NoAnswer, ms));
        Assert.Equal(0, MultiplayerTab.LitBars(HostPingKind.Answered, null));
    }

    /// <summary>A face for whoever is in, a mark for whoever the server did not name and a dashed circle for
    /// every free seat, with the count under them. A room bigger than the list draws says "+N".</summary>
    [Fact]
    public void SeatsAreFacesAndTheGapsAreCounted()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = TabWithModInstalled();
            (StackPanel Faces, string Count) Of(LobbySummary room)
            {
                var card = Card(tab, room);
                return (Descendants(card).OfType<StackPanel>().Single(p => Equals(p.Tag, "RoomSeats")),
                    Descendants(card).OfType<TextBlock>().Single(b => Equals(b.Tag, "RoomCount")).Text);
            }
            static int Free(StackPanel faces) => Descendants(faces).OfType<System.Windows.Shapes.Ellipse>().Count(e => Equals(e.Tag, "FreeSeat"));

            // The table of a list nobody has measured yet draws three.
            var (faces, count) = Of(Room("OPEN0001", max: 2, current: 1));
            Assert.Equal((2, 1), (faces.Children.Count, Free(faces)));
            Assert.Equal("1/2 · " + Strings.Get("RmMissingOne"), count);

            (faces, count) = Of(Room("OPEN0002", max: 6, current: 3));
            Assert.Equal((4, 0), (faces.Children.Count, Free(faces)));
            Assert.Equal("+3", faces.Children.OfType<TextBlock>().Single().Text);
            Assert.Equal("3/6 · " + Strings.Format("RmMissingMany", 3), count);

            Assert.Equal("4/4", Of(Room("FULL0001", max: 4, current: 4)).Count);
            // A match that lost a player is not looking for one.
            Assert.Equal("1/2", Of(Room("GAME0001", max: 2, current: 1, status: "in_game")).Count);
        });
        Assert.Null(error);
    }

    /// <summary>A row MEASURES 47 high, or 58 on a tall screen, with a 34-px icon: the minimum alone would
    /// not show a row that grows past it.</summary>
    [Theory]
    [InlineData(false, 47)]
    [InlineData(true, 58)]
    public void ARowMeasuresWhatTheDesignSays(bool roomy, double height)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = TabWithModInstalled();
            typeof(MultiplayerTab).GetField("_roomsHeight", Private)!.SetValue(tab, new RoomsHeight(roomy, false));
            var team = Room("TEAM0001", max: 4, current: 2);
            team.Host!.LadderRankTeam = 1;
            foreach (var room in new[] { Room("OPEN0001", max: 4, current: 2), Room("GAME0001", max: 2, current: 2, status: "in_game"), team })
            {
                var card = Card(tab, room);
                // Their line height is set as they are loaded (ModDialogChrome.SetTightLine).
                foreach (var text in Descendants(card).OfType<TextBlock>().ToList()) text.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                card.Measure(new Size(1200, double.PositiveInfinity));
                var measured = card.DesiredSize.Height - card.Margin.Bottom;
                Assert.True(Math.Abs(measured - height) <= 0.5, $"{room.Id} measures {measured:0.##}: "
                    + string.Join(" ", Descendants(card).OfType<FrameworkElement>().Where(e => e.DesiredSize.Height > 13).Select(e => $"{e.GetType().Name}[{e.Tag}]{e.DesiredSize.Height:0.#}")));
                Assert.Equal(34, Descendants(card).OfType<Border>().First(b => b.Width == MultiplayerTab.RoomIconSize).Height);
            }
        });
        Assert.Null(error);
    }

    /// <summary>No row carries an Effect: a shadow over text takes ClearType from every letter under it, and
    /// design 150 has none behind the rows either.</summary>
    [Fact]
    public void NoRowCarriesAnEffect()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = TabWithModInstalled();
            var card = Card(tab, Room("OPEN0001", max: 4, current: 2));
            Assert.Null(card.Effect);
            Assert.DoesNotContain(Descendants(card).OfType<FrameworkElement>(), e => e.Effect != null);
        });
        Assert.Null(error);
    }
}
