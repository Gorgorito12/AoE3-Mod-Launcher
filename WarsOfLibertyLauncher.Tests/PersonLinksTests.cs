using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Whoever is on the screen can be pressed (design 164): the photo and the name over a message,
/// the boxes of an open room and the small ranking; and a badge outside Ranking is part of its player.</summary>
[Collection("wpf-and-language")]
public class PersonLinksTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Run(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try { body(); }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>A tab somebody is signed in to, with no server behind it.</summary>
    internal static MultiplayerTab SignedIn(bool friends = true, StackPanel? profile = null)
    {
        var tab = new MultiplayerTab { ProfileBodyOverride = profile ?? new StackPanel() };
        var config = SessionRefreshTests.SignedIn("http://127.0.0.1:9", "token", DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 7 * 86_400);
        typeof(MultiplayerTab).GetField("_config", Private)!.SetValue(tab, config);
        typeof(MultiplayerTab).GetField("_session", Private)!.SetValue(tab, new MultiplayerSession(config));
        if (friends) tab.PreviewSocial();
        return tab;
    }

    private static object? Call(MultiplayerTab tab, string method, params object?[] args)
        => typeof(MultiplayerTab).GetMethod(method, Private)!.Invoke(tab, args);

    private static T Field<T>(MultiplayerTab tab, string name) => (T)typeof(MultiplayerTab).GetField(name, Private)!.GetValue(tab)!;

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        foreach (var under in Walk(child)) yield return under;
    }

    private static List<Button> Buttons(DependencyObject root, string id)
        => Walk(root).OfType<Button>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith(id, StringComparison.Ordinal)).ToList();

    private static int Badges(DependencyObject root) => Walk(root).OfType<FrameworkElement>().Count(e => e.Tag is RankAge);
    private static void Press(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static string Line(string who, string body, long at = 1000)
        => $"{{\"id\":\"{who}{at}\",\"userId\":\"{who}\",\"login\":\"{who}\",\"body\":\"{body}\",\"at\":{at}}}";

    private static string Player(string id, double rating = 1850, int rank = 4)
        => $"{{\"userId\":\"{id}\",\"login\":\"{id}\",\"avatarUrl\":null,\"rating\":{rating},\"rd\":60,\"ladderRank\":{rank},\"gamesPlayed\":40}}";

    private static string State(string lines, string online = "", string? authors = null)
        => $"{{\"online\":1,\"onlineUsers\":[{online}],\"history\":[{lines}],\"chat_reply\":true{(authors == null ? "" : ",\"authors\":[" + authors + "]")}}}";

    // ---- The photo and the name ----

    /// <summary>THE ONE THAT MATTERS: the photo, its badge and the name are one button to the person's menu,
    /// with the time and "Reply" out of it. A line that goes on repeats nothing.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ThePhotoAndTheNameAreOneButton() => Run(() =>
    {
        var tab = SignedIn();
        Call(tab, "RenderGlobalChatState", Json(State(Line("ana", "hola") + "," + Line("ana", "alguien?", 2000), Player("ana"))));
        var who = Assert.Single(Buttons(tab.GlobalChatPanel, "ChatWho:"));
        Assert.Single(Walk(who).OfType<Grid>(), g => Equals(g.Tag, RankedFace.FaceTag));
        Assert.Equal(1, Badges(who));
        Assert.Equal("ana", Assert.Single(Walk(who).OfType<TextBlock>(), t => t.Text == "ana").Text);
        Assert.DoesNotContain(Walk(who).OfType<Button>().Skip(1), b => Equals(b.Tag, ChatReply.LinkTag));
        Assert.Equal(2, Walk(tab.GlobalChatPanel).OfType<Button>().Count(b => Equals(b.Tag, ChatReply.LinkTag)));
        Assert.Equal(Strings.Format("FrMoreFor", "ana"), AutomationProperties.GetName(who));
        Assert.True(who.Focusable && who.IsTabStop);
    });

    /// <summary>Over either, both: the ring on the photo, and the name underlined and white. The ring takes
    /// no room, so nothing moves.</summary>
    [Fact]
    public void OverEitherBothLightUp() => Run(() =>
    {
        var tab = SignedIn();
        Call(tab, "RenderGlobalChatState", Json(State(Line("ana", "hola"), Player("ana"))));
        var who = Assert.Single(Buttons(tab.GlobalChatPanel, "ChatWho:"));
        var ring = Assert.Single(Walk(who).OfType<System.Windows.Shapes.Ellipse>(), e => Equals(e.Tag, ChatWho.RingTag));
        var name = Assert.Single(Walk(who).OfType<TextBlock>(), t => t.Text == "ana");
        tab.GlobalChatPanel.Measure(new Size(280, double.PositiveInfinity));
        var before = who.DesiredSize;

        who.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        Assert.Equal(Visibility.Visible, ring.Visibility);
        Assert.Equal(TextDecorations.Underline, name.TextDecorations);
        tab.GlobalChatPanel.Measure(new Size(280, double.PositiveInfinity));
        Assert.Equal(before, who.DesiredSize);

        who.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
        Assert.Equal(Visibility.Hidden, ring.Visibility);
        Assert.Null(name.TextDecorations);
    });

    /// <summary>Your own messages open your profile, and so does everybody's theirs on a server that keeps
    /// no friends, where there is no menu.</summary>
    [Fact]
    public void YoursOpensYourProfileAndWithoutFriendsTheirs() => Run(() =>
    {
        var tab = SignedIn();
        Call(tab, "RenderGlobalChatState", Json(State(Line("me", "hola"))));
        var mine = Assert.Single(Buttons(tab.GlobalChatPanel, "ChatWho:me"));
        Assert.Equal("Tu perfil", AutomationProperties.GetName(mine));
        Press(mine);
        Assert.False(tab.ProfileShowsOther);
        Assert.NotEmpty(((Panel)tab.ProfileBodyOverride!).Children);

        var old = SignedIn(friends: false);
        Call(old, "RenderGlobalChatState", Json(State(Line("ana", "hola"))));
        Press(Assert.Single(Buttons(old.GlobalChatPanel, "ChatWho:ana")));
        Assert.True(old.ProfileShowsOther);
    });

    /// <summary>The first messages are drawn before the friends are read, and their photos went on opening the
    /// profile for as long as the launcher was open.</summary>
    [Fact]
    public void WhenTheFriendsArriveTheMessagesAlreadyThereHaveTheMenu() => Run(() =>
    {
        var tab = SignedIn(friends: false);
        Call(tab, "RenderGlobalChatState", Json(State(Line("ana", "hola"))));
        Assert.NotEqual(Strings.Format("FrMoreFor", "ana"), AutomationProperties.GetName(Assert.Single(Buttons(tab.GlobalChatPanel, "ChatWho:ana"))));
        tab.PreviewSocial("a", _ => null);
        Assert.Equal(Strings.Format("FrMoreFor", "ana"), AutomationProperties.GetName(Assert.Single(Buttons(tab.GlobalChatPanel, "ChatWho:ana"))));
    });

    /// <summary>Nobody signed in and no friends: the photo and the name as they were, and no button.</summary>
    [Fact]
    public void WhatLeadsNowhereIsNotAButton() => Run(() =>
    {
        var tab = new MultiplayerTab();
        Call(tab, "RenderGlobalChatState", Json(State(Line("ana", "hola"), Player("ana"))));
        Assert.Empty(Buttons(tab.GlobalChatPanel, "ChatWho:"));
        Assert.Contains(Walk(tab.GlobalChatPanel).OfType<TextBlock>(), t => t.Text == "ana");
        Assert.Equal(1, Badges(tab.GlobalChatPanel));
    });

    // ---- The badge of whoever is not there ----

    [Fact]
    public void AnAuthorWhoLeftKeepsTheirBadgeAndIsInNoList() => Run(() =>
    {
        var tab = SignedIn();
        Call(tab, "RenderGlobalChatState", Json(State(Line("ana", "hola") + "," + Line("beto", "chau", 2000), Player("ana"), Player("beto", 1500, 9))));
        Assert.Equal(2, Badges(tab.GlobalChatPanel));
        var online = Field<List<MultiplayerTab.OnlinePlayer>>(tab, "_globalOnlineUsers");
        Assert.DoesNotContain(online, u => u.UserId == "beto");

        // Ana leaves, and the chat is drawn again.
        Call(tab, "ParseOnlineUsers", Json("{\"onlineUsers\":[]}"));
        Call(tab, "RenderGlobalChatState", Json(State(Line("ana", "hola"))));
        Assert.Equal(1, Badges(tab.GlobalChatPanel));
        Assert.Empty(online);
    });

    /// <summary>A server that sends no authors: a badge for the connected, and none for the rest.</summary>
    [Fact]
    public void AnOlderServerDrawsWhatItDrew() => Run(() =>
    {
        var tab = SignedIn();
        Call(tab, "RenderGlobalChatState", Json(State(Line("ana", "hola") + "," + Line("beto", "chau", 2000), Player("ana"))));
        Assert.Equal(1, Badges(tab.GlobalChatPanel));
    });

    // ---- The boxes and the rows ----

    private static LobbySummary Room() => new()
    {
        Id = "ROOM0001", Title = "Sala", ModId = "wol", MaxPlayers = 4, CurrentPlayers = 2, Status = "open",
        Host = new LobbyHost { Id = "ana", DisplayName = "Ana", Rating = 1850, Rd = 60, LadderRank = 4, GamesPlayed = 40 },
    };

    [Fact]
    public void TheWholeBoxOfAPlayerOpensTheirProfile() => Run(() =>
    {
        var tab = SignedIn();
        var room = Room();
        var box = (FrameworkElement)Call(tab, "BuildCrewMember", room.Host, room)!;
        var press = Assert.Single(Buttons(box, "Person:"));
        Assert.Equal(1, Badges(press));
        Assert.True(Walk(press).OfType<System.Windows.Shapes.Path>().Any(), "the host's crown is outside the button");
        Assert.NotNull(press.ContextMenu);
        Assert.True(press.IsTabStop);
        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.Equal(34, box.DesiredSize.Height, 1);
        Press(press);
        Assert.True(tab.ProfileShowsOther);
    });

    /// <summary>"Invite" stays its own, beside the box's button and not inside it, and the words end before
    /// it: a button in a button takes the other's press.</summary>
    [Fact]
    public void InviteIsBesideTheBoxAndNotInIt() => Run(() =>
    {
        var tab = SignedIn();
        var line = (FrameworkElement)Call(tab, "BuildInvitations", new List<LobbyHost> { Room().Host! })!;
        var host = new Grid { Width = 500 };
        host.Children.Add(line);
        host.Measure(new Size(500, 200));
        host.Arrange(new Rect(0, 0, 500, 200));
        host.UpdateLayout();
        var press = Assert.Single(Buttons(line, "Person:"));
        var invite = Assert.Single(Buttons(line, "RoomInvite:"));
        Assert.DoesNotContain(invite, Walk(press));
        var words = Walk(press).OfType<TextBlock>().Max(t => t.TranslatePoint(new Point(t.ActualWidth, 0), host).X);
        Assert.True(words + 6 <= invite.TranslatePoint(new Point(0, 0), host).X, "the name runs under the button");
        // The box reaches past "Invite", so both are seen as one.
        Assert.True(press.TranslatePoint(new Point(press.ActualWidth, 0), host).X >= invite.TranslatePoint(new Point(invite.ActualWidth, 0), host).X + 4);
    });

    [Fact]
    public void EveryRowOfTheSmallRankingOpensItsPlayer() => Run(() =>
    {
        var tab = SignedIn();
        typeof(MultiplayerTab).GetField("_communityStats", Private)!.SetValue(tab, StatsDemoData.Community());
        var row = StatsDemoData.Community().Leaderboard[0];
        var built = (DependencyObject)Call(tab, "BuildStripLeaderboardRow", row, false)!;
        var press = Assert.Single(Buttons(built, "Person:"));
        Assert.NotNull(press.ContextMenu);
        Assert.Equal(1, Badges(press));
        Press(press);
        Assert.True(tab.ProfileShowsOther);
    });

    // ---- The badges ----

    /// <summary>
    /// Outside Ranking no badge opens the guide: it covered the press on the player it belongs to. Its words
    /// stay. Read off every place that builds one, so a new one is caught too.
    /// </summary>
    [Fact]
    public void NoBadgeOutsideRankingHasAPressOfItsOwn() => Run(() =>
    {
        var tab = SignedIn();
        typeof(MultiplayerTab).GetField("_communityStats", Private)!.SetValue(tab, StatsDemoData.Community());
        var shown = new ShownBadge(BadgeKind.Solo, RankAge.Industrial, 5, null, 0);
        foreach (var badge in new[]
        {
            (FrameworkElement)Call(tab, "BuildShownBadge", shown, 24.0, "seed")!,
            (FrameworkElement)Call(tab, "BuildRankBadgeFor", RankAge.Industrial, 5, 24.0, "seed")!,
        })
        {
            Assert.NotEqual(Cursors.Hand, badge.Cursor);
            Assert.NotNull(badge.ToolTip);
            badge.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
            Assert.DoesNotContain(tab.TabRootGrid.Children.OfType<FrameworkElement>(), e => Equals(e.Tag, "MpContentOverlay"));
        }
    });
}
