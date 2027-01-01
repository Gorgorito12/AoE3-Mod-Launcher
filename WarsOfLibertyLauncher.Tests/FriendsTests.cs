using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Friends (design 141): how they are listed, what each line says, what may be done about each,
/// and what is announced.</summary>
[Collection("wpf-and-language")]
public class FriendsTests
{
    private static readonly PlayerPresence Idle = new("idle", null);
    private static readonly PlayerPresence Waiting = new("in_room", "R1");
    private static readonly PlayerPresence Playing = new("in_game", "R2");

    private static SocialHub Hub(string variant = "a")
    {
        var hub = new SocialHub(new PreviewSocialApi(variant, DateTimeOffset.Now), PreviewSocialApi.Me, PreviewSocialApi.Presence);
        hub.LoadAsync().GetAwaiter().GetResult();
        return hub;
    }

    private static SocialPerson P(string name) => new() { UserId = "demo-" + name, DisplayName = name };

    private static FriendRoom Room(string id, bool canJoin = true, bool inGame = false)
        => new(id, "WoL 1v1 · mapas ESOC", "Casual", 1, 2, inGame, inGame ? "14 min" : null, 38, canJoin, "wol");

    private static readonly FriendRoom Theirs = Room("R1");
    private static readonly FriendRoom Mine = Room("MINE", canJoin: false);

    [Fact]
    public void TheListGoesFromWhatWaitsForAnAnswerToWhoIsNotThere()
    {
        var groups = FriendsView.Groups(Hub());
        Assert.Equal(new[] { FriendGroup.Now, FriendGroup.Online, FriendGroup.Offline, FriendGroup.Others, FriendGroup.Sent, FriendGroup.Blocked },
            groups.Select(g => g.Group));
        List<string> In(FriendGroup group) => groups.Single(g => g.Group == group).People.Select(MessagesView.NameOf).ToList();
        // Kaiser waits in a room, which can be joined; Aluclown plays, though the alphabet has them first.
        Assert.Equal(new[] { "Kaiser", "Aluclown" }, In(FriendGroup.Now));
        Assert.Equal(new[] { "Bicorne", "TercioViejo" }, In(FriendGroup.Offline));
        Assert.Equal(new[] { "Rioplatense" }, In(FriendGroup.Others));
        Assert.Empty(FriendsView.Groups(Hub("d")));
        // Somebody new, opened from the search: with nothing said yet they still have a line.
        Assert.Equal("Siux", MessagesView.NameOf(FriendsView.Groups(Hub(), P("Siux")).Single(g => g.Group == FriendGroup.Others).People[0]));
    }

    [Fact]
    public void AFriendsRoomIsOneClickAwayUnlessThePlayerIsInOne()
    {
        Assert.Equal(PersonAction.JoinRoom, FriendsView.Main(FriendsView.Actions(FriendState.Friend, false, Waiting, null, Theirs)));
        var fromMine = FriendsView.Actions(FriendState.Friend, false, Waiting, Mine, Theirs);
        Assert.DoesNotContain(PersonAction.JoinRoom, fromMine);
        Assert.Equal(PersonAction.Invite, FriendsView.Main(fromMine));
        // Already in it, or playing, there is nothing to invite them to; nor once the match started.
        Assert.False(FriendsView.CanInvite(Waiting, Theirs));
        Assert.False(FriendsView.CanInvite(Playing, Mine));
        Assert.False(FriendsView.CanInvite(Idle, Mine with { InGame = true }));
        // Where the rooms page would not let the player in, neither does this: full, another version.
        Assert.False(FriendsView.CanJoin(Waiting, null, Theirs with { CanJoin = false }));
        // A tournament's private room comes with no id, and one the list does not have yet is not known.
        Assert.False(FriendsView.CanJoin(new PlayerPresence("in_room", null), null, null));
        Assert.False(FriendsView.CanJoin(Playing, null, Theirs));
    }

    [Fact]
    public void TheSecondLineSaysTheNewestThingFirst()
    {
        var now = DateTime.Now;
        var said = new MessageConversation { UserId = "a", LastFrom = "a", LastBody = "hola", LastAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), Unread = 2 };
        var read = new MessageConversation { UserId = "a", LastFrom = "a", LastBody = "hola", LastAt = said.LastAt };
        Assert.Equal((FriendLineKind.Unread, 2), (FriendsView.LineOf(false, Waiting, said, Theirs, now).Kind, FriendsView.LineOf(false, Waiting, said, Theirs, now).Unread));
        var room = FriendsView.LineOf(false, Waiting, read, Theirs, now);
        // The title is cut at its first dot and the seats come apart, so they are never cut.
        Assert.Equal((FriendLineKind.Room, "WoL 1v1", " · " + Strings.Format("FrSeats", 1, 2)), (room.Kind, room.Text, room.Tail));
        Assert.Equal((FriendLineKind.Game, " · 14 min"), (FriendsView.LineOf(false, Playing, read, Room("R2", inGame: true), now).Kind, FriendsView.LineOf(false, Playing, read, Room("R2", inGame: true), now).Tail));
        Assert.Equal((FriendLineKind.Said, "hola"), (FriendsView.LineOf(false, Idle, read, null, now).Kind, FriendsView.LineOf(false, Idle, read, null, now).Text));
        Assert.Equal(FriendLineKind.Place, FriendsView.LineOf(false, Idle, null, null, now).Kind);
        Assert.Equal(Strings.Get("DmBlocked"), FriendsView.LineOf(true, Waiting, said, Theirs, now).Text);
        // The list can be a moment behind: a room nobody knows yet is still a room.
        Assert.Equal(Strings.Get("FrInRoom"), FriendsView.LineOf(false, Waiting, read, null, now).Text);
    }

    [Fact]
    public void TheStripIsAboutTheOneThingThatMattersMost()
    {
        FriendStrip? Strip(FriendState state, PlayerPresence? at, FriendRoom? room = null, FriendRoom? mine = null, bool blocked = false, bool invited = false, int games = 0,
            bool mayOpen = true, bool told = false, bool rematch = false, FriendResult? ended = null)
            => FriendsView.StripOf("Kaiser", state, blocked, at, room, mine, invited, games, new StripMore(mayOpen, told, rematch, ended));
        Assert.Equal(PersonAction.Unblock, Strip(FriendState.None, Waiting, Theirs, blocked: true)?.Main);
        var asks = Strip(FriendState.Incoming, Waiting, Theirs, games: 12);
        Assert.Equal((PersonAction.Accept, PersonAction.Decline, Strings.Format("FrPlayed", 12)), (asks!.Main, asks.Second, asks.Body));
        Assert.Equal(PersonAction.JoinRoom, Strip(FriendState.Friend, Waiting, Theirs)?.Main);
        Assert.Equal((PersonAction.Invite, false), (Strip(FriendState.Friend, Waiting, Theirs, Mine)!.Main, Strip(FriendState.Friend, Waiting, Theirs, Mine)!.Done));
        Assert.True(Strip(FriendState.Friend, Idle, mine: Mine, invited: true)!.Done);
        Assert.Equal(PersonAction.TellMe, Strip(FriendState.Friend, Playing, Room("R2", inGame: true))?.Main);
        Assert.Equal(PersonAction.CancelRequest, Strip(FriendState.Outgoing, null)?.Main);
        Assert.Equal(PersonAction.AddFriend, Strip(FriendState.None, Idle)?.Main);

        // Design 168: with every friend there is something to do.
        Assert.Equal(PersonAction.Play, Strip(FriendState.Friend, Idle)?.Main);
        // Not in a room or looking for a rival, nor with "Rematch" already in sight.
        Assert.Null(Strip(FriendState.Friend, Idle, mayOpen: false));
        Assert.Null(Strip(FriendState.Friend, Idle, rematch: true));
        var away = Strip(FriendState.Friend, null)!;
        Assert.Equal((PersonAction.TellMe, false), (away.Main, away.Room));
        // They are told of every friend who connects: there is nothing to ask for.
        Assert.Null(Strip(FriendState.Friend, null, told: true));
        // A full room waits for a seat; one of another version is not offered at all.
        var full = Strip(FriendState.Friend, Waiting, Theirs with { CanJoin = false, Seated = 2 })!;
        Assert.Equal((PersonAction.TellMe, true), (full.Main, full.Full));
        Assert.Null(Strip(FriendState.Friend, Waiting, Theirs with { CanJoin = false }));
        // Their match unfolds from the strip.
        Assert.Equal("R2", Strip(FriendState.Friend, Playing, Room("R2", inGame: true))!.Match);

        var won = new FriendResult("demo-Kaiser", "R9", "Revancha", "wol", true, new[] { "demo-Kaiser" }, new[] { "Siux" }, 24, DateTime.UtcNow);
        var after = Strip(FriendState.Friend, Idle, ended: won)!;
        Assert.Equal((PersonAction.Play, PersonAction.Cheer), (after.Main, after.Second));
        // To the player's own room, when there is one; and nobody is congratulated on a defeat.
        Assert.Equal((PersonAction.Invite, PersonAction.Cheer), (Strip(FriendState.Friend, Idle, mine: Mine, ended: won)!.Main, Strip(FriendState.Friend, Idle, mine: Mine, ended: won)!.Second));
        Assert.Equal((PersonAction.Play, null), (Strip(FriendState.Friend, Idle, ended: won with { Won = false })!.Main, Strip(FriendState.Friend, Idle, ended: won with { Won = false })!.Second));
        // Whoever left after winning can still be told so.
        Assert.Equal(PersonAction.Cheer, Strip(FriendState.Friend, null, ended: won)!.Main);
    }

    [Fact]
    public void ANameIsFoundWhateverItsCaseAndAccents()
    {
        Assert.True(FriendsView.Matches(P("Zanjón"), " jon"));
        Assert.False(FriendsView.Matches(P("Zanjón"), "jan"));
    }

    [Fact]
    public void WhatIsOfferedFollowsWhatIsBetweenTheTwo()
    {
        Assert.Contains(PersonAction.AddFriend, FriendsView.Actions(FriendState.None, false, Idle, null, null));
        Assert.Contains(PersonAction.CancelRequest, FriendsView.Actions(FriendState.Outgoing, false, null, null, null));
        Assert.Contains(PersonAction.RemoveFriend, FriendsView.Actions(FriendState.Friend, false, null, null, null));
        Assert.Equal(PersonAction.Accept, FriendsView.Main(FriendsView.Actions(FriendState.Incoming, false, Waiting, null, Theirs)));
        Assert.Equal(new[] { PersonAction.Unblock, PersonAction.Profile }, FriendsView.Actions(FriendState.None, true, Waiting, null, Theirs));
    }

    [Fact]
    public void AcceptingMakesFriendsAndBlockingEndsIt()
    {
        var hub = Hub();
        var before = hub.Waiting;
        Assert.Equal(FriendState.Friend, hub.AddFriendAsync(P("Cuzco")).GetAwaiter().GetResult());
        Assert.Equal(before - 1, hub.Waiting);
        hub.BlockAsync(P("Kaiser")).GetAwaiter().GetResult();
        Assert.False(hub.IsFriend("demo-Kaiser"));
        Assert.True(hub.IsBlocked("demo-Kaiser"));
        hub.UnblockAsync(P("Kaiser")).GetAwaiter().GetResult();
        Assert.Equal(FriendState.None, hub.StateOf("demo-Kaiser"));
    }

    [Fact]
    public void AFrameOfTheServerSaysWhatChanged()
    {
        var hub = Hub();
        var changes = 0;
        hub.Changed += () => changes++;
        Assert.Equal(FriendState.Outgoing, hub.OnFriendUpdate(new FriendUpdateFrame { User = P("Almirante"), State = "friends" }));
        Assert.True(hub.IsFriend("demo-Almirante"));
        Assert.Equal(FriendState.None, hub.OnFriendUpdate(new FriendUpdateFrame { User = P("Siux"), State = "incoming" }));
        Assert.Equal(FriendState.Incoming, hub.StateOf("demo-Siux"));
        hub.OnFriendUpdate(new FriendUpdateFrame { User = P("Siux"), State = "none" });
        Assert.Equal(FriendState.None, hub.StateOf("demo-Siux"));
        Assert.Equal(3, changes);
    }

    [Fact]
    public void WhoWasAlreadyThereIsNotAnnouncedNorIsABadConnection()
    {
        var arrivals = new FriendArrivals();
        var at = new DateTime(2026, 12, 22, 20, 0, 0);
        bool Friend(string id) => id != "stranger";
        Assert.Empty(arrivals.Arrived(new[] { "a" }, Friend, at));
        Assert.Equal(new[] { "b" }, arrivals.Arrived(new[] { "a", "b", "stranger" }, Friend, at.AddMinutes(1)));
        Assert.Empty(arrivals.Arrived(new[] { "a" }, Friend, at.AddMinutes(2)));
        Assert.Empty(arrivals.Arrived(new[] { "a", "b" }, Friend, at.AddMinutes(5)));
        Assert.Empty(arrivals.Arrived(new[] { "a" }, Friend, at.AddMinutes(6)));
        Assert.Equal(new[] { "b" }, arrivals.Arrived(new[] { "a", "b" }, Friend, at.AddMinutes(30)));
        // The player's own connection came back: the list is a first one again.
        arrivals.Forget();
        Assert.Empty(arrivals.Arrived(new[] { "a", "b", "c" }, Friend, at.AddMinutes(60)));
    }

    [Fact]
    public void EveryActionStateAndRefusalHasItsWords()
    {
        Assert.All(Enum.GetValues<PersonAction>(), a => Assert.NotEqual(FriendsView.ActionKey(a), Strings.Get(FriendsView.ActionKey(a))));
        Assert.All(Enum.GetValues<PersonAction>(), a => Assert.NotEqual(FriendsView.ButtonKey(a), Strings.Get(FriendsView.ButtonKey(a))));
        Assert.All(Enum.GetValues<FriendGroup>(), g => Assert.NotEqual(FriendsView.GroupKey(g), Strings.Get(FriendsView.GroupKey(g))));
        var codes = new[] { "friend_you_blocked", "friend_refused", "friend_wait", "friend_too_many", "friend_too_many_pending", "friend_too_many_today", "not_found", "anything" };
        var keys = codes.Select(FriendsView.RefusalKey).ToList();
        Assert.Equal(codes.Length, keys.Distinct().Count());
        Assert.All(keys, k => Assert.NotEqual(k, Strings.Get(k)));
    }

    [Fact]
    public void ARoomForFriendsHasNoButtonForAStranger()
    {
        Assert.Equal(RoomAction.FriendsOnly, RoomActionRule.Decide(new RoomRowFacts(false, false, RoomOffer.Join, true, false, ShutOut: true)));
        Assert.Equal(RoomGroup.Unavailable, RoomActionRule.GroupOf(RoomAction.FriendsOnly));
        Assert.Equal(RoomAction.TellMe, RoomActionRule.Decide(new RoomRowFacts(false, true, RoomOffer.Join, true, false, ShutOut: true)));
        Assert.Equal(RoomAction.OpenMine, RoomActionRule.Decide(new RoomRowFacts(true, false, RoomOffer.Join, true, false, ShutOut: true)));
    }

    private static void Run(Action body) => Assert.Null(DialogXamlTests.RunOnStaThread(body));

    /// <summary>The window, its people found by the id a script would use.</summary>
    private static T? Find<T>(DependencyObject under, string id) where T : FrameworkElement
    {
        foreach (var child in LogicalTreeHelper.GetChildren(under).OfType<FrameworkElement>())
        {
            if (child is T it && AutomationProperties.GetAutomationId(child) == id) return it;
            if (Find<T>(child, id) is { } found) return found;
        }
        return null;
    }

    private static void Press(DependencyObject under, string id)
        => Find<Button>(under, id)!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static SocialWindow Open(SocialHub hub, SocialHost? host = null, SocialPerson? with = null)
    {
        var w = new SocialWindow(hub, host);
        w.LoadAsync(with).GetAwaiter().GetResult();
        return w;
    }

    [Fact]
    public void ARequestIsAnsweredFromTheList() => Run(() =>
    {
        var hub = Hub();
        var w = Open(hub);
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (w.HomePane.Visibility, w.TalkPane.Visibility));
        Press(w.RailRows, "Accept:demo-Cuzco");
        Assert.True(hub.IsFriend("demo-Cuzco"));
        Assert.Null(Find<Button>(w.RailRows, "Accept:demo-Cuzco"));
        Assert.NotNull(Find<Button>(w.RailRows, "Person:demo-Cuzco"));
    });

    [Fact]
    public void JoinGoesToTheirRoomFromTheListAndFromTheCard() => Run(() =>
    {
        var joined = new List<string>();
        var w = Open(Hub(), new SocialHost { RoomOf = id => Room(id, inGame: id == "DEMO86R1"), JoinRoom = joined.Add });
        Press(w.RailRows, "JoinRoom:demo-Kaiser");
        Press(w.HomeRows, "JoinRoom:demo-Kaiser");
        Assert.Equal(new[] { "DEMO86K1", "DEMO86K1" }, joined);
        Assert.Null(Find<Button>(w.RailRows, "JoinRoom:demo-Aluclown"));
        // With nobody to tell it: no button that does nothing.
        Assert.Null(Find<Button>(w.HomeRows, "TellMe:demo-Aluclown"));
    });

    [Fact]
    public void InvitingTurnsTheButtonIntoATickAndLeavesTheRestAsItWas() => Run(() =>
    {
        var called = new HashSet<string>();
        var own = new OwnRoom(Mine, "", Alone: true);
        var w = Open(Hub(), new SocialHost { Mine = () => own, RoomOf = id => Room(id), Invite = p => called.Add(p.UserId), Invited = called.Contains, LeaveRoom = () => { } });
        var bicorne = Find<Button>(w.RailRows, "Person:demo-Bicorne");
        Assert.Null(Find<Button>(w.RailRows, "JoinRoom:demo-Kaiser"));
        Press(w.RailRows, "Invite:demo-Kaiser");
        w.RefreshPresence();
        Assert.Equal(new[] { "demo-Kaiser" }, called);
        Assert.Null(Find<Button>(w.RailRows, "Invite:demo-Kaiser"));
        Assert.Null(Find<Button>(w.HomeRows, "Invite:demo-Kaiser"));
        Assert.Equal(Strings.Get("FrCloseRoom"), Find<Button>(w.HomeRows, "LeaveRoom")!.Content);
        // Drawn again every 5 s, a row whose words did not change is the same element: under the
        // pointer, half pressed or with the focus, it stays so.
        Assert.Same(bicorne, Find<Button>(w.RailRows, "Person:demo-Bicorne"));
        own = own with { Alone = false };
        w.RefreshPresence();
        Assert.Equal(Strings.Get("FrLeaveRoom"), Find<Button>(w.HomeRows, "LeaveRoom")!.Content);
    });

    [Fact]
    public void AGroupFoldsAndThePeopleOfAnotherAreLeftAlone() => Run(() =>
    {
        var w = Open(Hub());
        Assert.Null(Find<Button>(w.RailRows, "Person:demo-Zanjón"));
        Press(w.RailRows, "Group:Blocked");
        Assert.NotNull(Find<Button>(w.RailRows, "Person:demo-Zanjón"));
        Press(w.RailRows, "Group:Offline");
        Assert.Null(Find<Button>(w.RailRows, "Person:demo-Bicorne"));
        Assert.NotNull(Find<Button>(w.RailRows, "Person:demo-Kaiser"));
    });

    [Fact]
    public void TheSearchFindsFriendsAndWhoeverIsConnectedAndOffersToAddOnlyAStranger() => Run(() =>
    {
        var hub = Hub();
        var w = Open(hub, new SocialHost { Online = () => new[] { P("Siux"), P("Kaiser") } });
        w.SearchEntry.Text = "si";
        Assert.NotNull(Find<Button>(w.RailRows, "AddFriend:demo-Siux"));
        w.SearchEntry.Text = "a";
        Assert.NotNull(Find<Button>(w.RailRows, "Person:demo-Kaiser"));
        Assert.Null(Find<Button>(w.RailRows, "AddFriend:demo-Kaiser"));
        Assert.NotNull(Find<Button>(w.RailRows, "Person:demo-Almirante"));
        Assert.Null(Find<Button>(w.RailRows, "AddFriend:demo-Almirante"));   // asked already
        Assert.Null(Find<Button>(w.RailRows, "AddFriend:demo-Zanjón"));      // blocked
        w.SearchEntry.Text = "si";
        Press(w.RailRows, "AddFriend:demo-Siux");
        Assert.Equal(FriendState.Outgoing, hub.StateOf("demo-Siux"));
        Assert.Null(Find<Button>(w.RailRows, "AddFriend:demo-Siux"));
        w.SearchEntry.Text = "";
        Assert.NotNull(Find<Button>(w.RailRows, "Group:Now"));
    });

    [Fact]
    public void WithNoFriendsItOffersWhomThePlayerMet() => Run(() =>
    {
        var hub = Hub("d");
        var w = Open(hub, new SocialHost { PlayedWith = () => new[] { (P("Kaiser"), 19), (P("Cuzco"), 1) } });
        Press(w.HomeRows, "AddFriend:demo-Kaiser");
        Assert.Equal(FriendState.Outgoing, hub.StateOf("demo-Kaiser"));
        // Asked, they stay with the answer to the click instead of vanishing under it.
        Assert.Null(Find<Button>(w.HomeRows, "AddFriend:demo-Kaiser"));
        Assert.NotNull(Find<Button>(w.HomeRows, "AddFriend:demo-Cuzco"));
    });

    [Fact]
    public void TheAccountPanelSavesWhatIsPressed() => Run(() =>
    {
        var hub = Hub();
        var w = Open(hub);
        w.OpenAccount();
        Press(w.AccountRows, "State:offline");
        Assert.True(hub.Settings.AppearOffline);
        Press(w.AccountRows, "Segment:messages:friends");
        Press(w.AccountRows, "Segment:invites:none");
        Assert.Equal((SocialSettings.Friends, SocialSettings.None), (hub.Settings.MessagesFrom, hub.Settings.InvitesFrom));
        Assert.Equal("active", Find<Button>(w.AccountRows, "Segment:invites:none")!.Tag);
    });

    /// <summary>"Write to you" left its last word out in English: the three choices beside it take the room.
    /// 60 is what the audit measures in the open window.</summary>
    [Fact]
    public void TheWordsBesideTheChoicesAreReadWhole() => Run(() =>
    {
        var was = Strings.Language;
        try
        {
            foreach (var language in new[] { Strings.LangEn, Strings.LangEs })
            {
                Strings.SetLanguage(language);
                var w = Open(Hub());
                w.OpenAccount();
                var titles = w.AccountRows.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<TextBlock>()).Where(t => Grid.GetColumnSpan(t) == 1).ToList();
                Assert.Equal(2, titles.Count);
                Assert.All(titles, t =>
                {
                    t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Assert.True(t.DesiredSize.Width <= 60, $"{t.Text}: {t.DesiredSize.Width:0.0}");
                });
            }
        }
        finally { Strings.SetLanguage(was); }
    });

    /// <summary>The card is part of the window (design 152g): the gear opens and closes it, and so do a
    /// click on the darkened rest and Escape, which then does nothing else.</summary>
    [Fact]
    public void TheAccountCardClosesFromTheGearTheDarkAndEscape() => Run(() =>
    {
        var w = Open(Hub());
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.False(w.AccountOpen);
        Click(w.AccountButton);
        Assert.True(w.AccountOpen);
        Assert.NotEmpty(w.AccountRows.Children);
        Click(w.AccountButton);
        Assert.False(w.AccountOpen);
        Assert.Empty(w.AccountRows.Children);
        Click(w.AccountButton);
        Click(w.AccountShade);
        Assert.False(w.AccountOpen);
        // Not in front of a list that is not there.
        var loading = new SocialWindow(Hub());
        loading.OpenAccount();
        Assert.False(loading.AccountOpen);
    });

    /// <summary>A long name fills its row, and at 125 % the row lost its right line: 12 and 10 px of margin
    /// are not a whole number of pixels there.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void NothingInTheListLosesASideOnAnyScale(double scale) => Run(() =>
    {
        // A name cut short takes the whole row only when its last letter happens to fit: several, then.
        foreach (var letter in new[] { "W", ".", "l", "Ab " })
        {
            var w = Open(Hub("b"));
            var content = (FrameworkElement)w.Content;
            w.Content = null;
            foreach (var name in TextBlocksIn(w.RailRows).Where(t => t.Text.StartsWith("WWW", StringComparison.Ordinal)))
                name.Text = string.Concat(Enumerable.Repeat(letter, 200));
            var host = new Border { Child = content, UseLayoutRounding = true };
            System.Windows.Media.TextOptions.SetTextFormattingMode(host, System.Windows.Media.TextFormattingMode.Display);
            ScaledLayout.Lay(host, scale, 1040, 720);
            Assert.True(w.RailRows.ActualHeight > 0, "the list was not laid out");
            Assert.Empty(WarsOfLibertyLauncher.Services.LayoutAudit.Audit(host, "friends").Where(f => f.Kind is "EDGE" or "BADGE").Select(f => $"{letter}: {f.Where} {f.Detail}"));
        }
    });

    /// <summary>It stays open beside the settings, and went on in the old language until it was opened again.</summary>
    [Fact]
    public void ANewLanguageReachesTheOpenWindow() => Run(() =>
    {
        var w = Open(Hub());
        var was = Strings.Language;
        try
        {
            Strings.SetLanguage(was == Strings.LangEs ? Strings.LangEn : Strings.LangEs);
            w.ChangeLanguage();
            Assert.Equal(Strings.Get("FrTitle"), w.Title);
            Assert.Equal(Strings.Get("FrSearch"), w.SearchPlaceholder.Text);
            Assert.Contains(w.RailRows.Children.OfType<FrameworkElement>().SelectMany(TextsIn), t => t.StartsWith(Strings.Get("FrGroupOnline"), StringComparison.OrdinalIgnoreCase));
        }
        finally { Strings.SetLanguage(was); }
    });

    private static IEnumerable<string> TextsIn(DependencyObject under) => TextBlocksIn(under).Select(t => t.Text);

    private static IEnumerable<TextBlock> TextBlocksIn(DependencyObject under)
        => (under is TextBlock t ? new[] { t } : Array.Empty<TextBlock>())
            .Concat(LogicalTreeHelper.GetChildren(under).OfType<DependencyObject>().SelectMany(TextBlocksIn));

    /// <summary>With "Nobody" the player cannot write either, which the word alone does not say.</summary>
    [Fact]
    public void ClosingTheMessagesSaysItShutsBothWays() => Run(() =>
    {
        var w = Open(Hub());
        w.OpenAccount();
        bool Says() => w.AccountRows.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<TextBlock>()).Any(t => t.Text == Strings.Get("FrWhoNeither"));
        Assert.False(Says());
        Press(w.AccountRows, "Segment:messages:none");
        Assert.True(Says());
        Press(w.AccountRows, "Segment:messages:friends");
        Assert.False(Says());
    });

    /// <summary>A friend's match is told about, not watched (design 152): from "In a match" and from the
    /// conversation, with one answer for the two.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TellMeIsAskedAndTakenBackFromBothPlaces() => Run(() =>
    {
        var alerts = new RoomAlerts();
        SocialWindow? w = null;
        var host = new SocialHost
        {
            RoomOf = id => Room(id, inGame: id == "DEMO86R1"), Told = alerts.Has,
            TellMe = r =>
            {
                alerts.Toggle(r.Id, r.Title, r.ModId, RoomAlertKind.MatchEnds);
                w!.RefreshPresence();
            },
        };
        w = Open(Hub(), host);
        string Said(DependencyObject under) => AutomationProperties.GetName(Find<Button>(under, "TellMe:demo-Aluclown")!);
        Assert.StartsWith(Strings.Get("RmActTellMe"), Said(w.HomeRows));
        Press(w.HomeRows, "TellMe:demo-Aluclown");
        Assert.True(alerts.Has("DEMO86R1"));
        Assert.StartsWith(Strings.Get("RmBellOn"), Said(w.HomeRows));
        w.OpenAsync(P("Aluclown")).GetAwaiter().GetResult();
        Assert.StartsWith(Strings.Get("RmBellOn"), Said(w.StripCard));
        Press(w.StripCard, "TellMe:demo-Aluclown");
        Assert.False(alerts.Any);
        Assert.StartsWith(Strings.Get("RmActTellMe"), Said(w.StripCard));
    });

    /// <summary>What the two tiles of the title bar say in full (design 152j).</summary>
    [Fact]
    public void TheBarSaysWhoIsOnlineAndWhatIsNew()
    {
        Assert.Equal(Strings.Get("FrTitle"), MainWindow.BarTip("FrTitle", 0, 0));
        Assert.Equal(Strings.Get("FrTitle") + " · " + Strings.Format("FrButtonTipOnline", 3) + " · " + Strings.Format("FrButtonTipNew", 4), MainWindow.BarTip("FrTitle", 3, 4));
        Assert.Equal(Strings.Get("NotifBellTooltip") + " · " + Strings.Format("FrButtonTipNew", 1), MainWindow.BarTip("NotifBellTooltip", 0, 1));
        // Only friends are counted, and only those who are there.
        Assert.Equal(3, Hub().OnlineFriends);
        Assert.Equal(0, Hub("d").OnlineFriends);
    }

    [Fact]
    public void TheInviteListMarksWhoWasCalledAndLeavesOutWhoIsPlaying() => Run(() =>
    {
        var called = new HashSet<string>();
        var list = new InviteList(new Button(), new[] { new InviteCandidate(P("Kaiser"), Idle, true), new InviteCandidate(P("Siux"), Playing, false) },
            new SocialHost { Invite = p => called.Add(p.UserId), Invited = called.Contains });
        Assert.Null(list.Search);
        // A button left without a background is WPF's light grey, and the names are white.
        Assert.All(list.Rows.Children.OfType<Button>(), row => Assert.Equal(System.Windows.Media.Brushes.Transparent, row.Background));
        Assert.False(Find<Button>(list.Rows, "Invite:demo-Siux")!.IsHitTestVisible);
        Press(list.Rows, "Invite:demo-Siux");
        Press(list.Rows, "Invite:demo-Kaiser");
        Assert.Equal(new[] { "demo-Kaiser" }, called);
        Assert.False(Find<Button>(list.Rows, "Invite:demo-Kaiser")!.IsHitTestVisible);
        // The server refused it: they can be called again.
        called.Clear();
        list.Refresh();
        Assert.True(Find<Button>(list.Rows, "Invite:demo-Kaiser")!.IsHitTestVisible);
    });

    /// <summary>
    /// The players list has one button a row, three dots that open the person's menu, in a room and out
    /// of one (asked for by the maintainer, 2026-12-26). It was a message in one place and an invite in
    /// the other, and the rest was behind a right click.
    /// </summary>
    [Fact]
    public void EveryPlayerOfTheListHasTheMenuInARoomAndOutOfOne() => Run(() =>
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var tab = new MultiplayerTab();
        tab.PreviewSocial();
        var users = (System.Collections.IList)typeof(MultiplayerTab).GetField("_globalOnlineUsers", any)!.GetValue(tab)!;
        users.Add(new MultiplayerTab.OnlinePlayer("demo-Kaiser", "Kaiser", null, "in_room", null, null, null));
        users.Add(new MultiplayerTab.OnlinePlayer("demo-Aluclown", "Aluclown", null, "in_game", null, null, null));
        typeof(MultiplayerTab).GetMethod("RenderPlayersPanel", any)!.Invoke(tab, null);
        var rows = tab.PlayersPanel.Children.OfType<Grid>().ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.StartsWith("PersonMenu:", AutomationProperties.GetAutomationId(Assert.Single(row.Children.OfType<Button>()))));
        // The right click stays.
        Assert.All(rows, row => Assert.NotNull(row.ContextMenu));

        // 28 x 22 (design 163), and it says whose menu it is.
        var dots = rows[0].Children.OfType<Button>().Single();
        Assert.Equal((28.0, 22.0, new Thickness(4, 0, 2, 0)), (dots.Width, dots.Height, dots.Margin));
        Assert.Equal(Strings.Format("FrMoreFor", "Aluclown"), AutomationProperties.GetName(dots));
        // Open, the dots stay blue and the row is marked; closed, neither is.
        var mark = rows[0].Children.OfType<Border>().First();
        Assert.Null(mark.Background);
        rows[0].ContextMenu!.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
        Assert.Equal("open", dots.Tag);
        Assert.Same(Application.Current.FindResource("RowMenuMark"), mark.Background);
        rows[0].ContextMenu!.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
        Assert.Null(dots.Tag);
        Assert.Null(mark.Background);

        // Pressed, the menu hangs 4 px under the dots with its right edge on theirs, or over them.
        var places = MultiplayerTab.UnderItsRightEdge(new Size(250, 200), new Size(28, 22), default);
        Assert.Equal(new[] { new Point(-222, 26), new Point(-222, -204) }, places.Select(place => place.Point));
    });

    /// <summary>Nobody has a menu of themselves, and a server without friends has none at all: there the
    /// invite keeps its icon.</summary>
    [Fact]
    public void TheOwnRowHasNoButtonAndWithoutFriendsTheInviteStays() => Run(() =>
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var tab = new MultiplayerTab();
        Assert.Null(tab.PersonMenu(P("Kaiser")));
        var users = (System.Collections.IList)typeof(MultiplayerTab).GetField("_globalOnlineUsers", any)!.GetValue(tab)!;
        users.Add(new MultiplayerTab.OnlinePlayer("demo-Kaiser", "Kaiser", null, "idle", null, null, null));
        typeof(MultiplayerTab).GetMethod("RenderPlayersPanel", any)!.Invoke(tab, null);
        var row = Assert.Single(tab.PlayersPanel.Children.OfType<Grid>());
        Assert.Empty(row.Children.OfType<Button>());
        Assert.Null(row.ContextMenu);
        Assert.Equal(4, Grid.GetColumn(row.Children.OfType<UIElement>().Last()));
        tab.PreviewSocial();
        Assert.Null(tab.PersonMenu(new SocialPerson { UserId = PreviewSocialApi.Me }));
    });

    /// <summary>The five cases of design 163, and that none of them changes what a profile's big button
    /// may be.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheMenuInvitesOrSaysWhyNot()
    {
        static MenuInvite Of(PlayerPresence? where, FriendRoom? mine, long? since = null) => FriendsView.InviteInMenu(where, mine, since);
        Assert.Equal(MenuInvite.None, Of(Idle, null));
        Assert.Equal(MenuInvite.None, Of(Playing, null));
        Assert.Equal(MenuInvite.None, Of(Idle, Mine with { InGame = true }));
        Assert.Equal(MenuInvite.None, Of(new PlayerPresence("in_room", "MINE"), Mine));
        Assert.Equal(MenuInvite.None, Of(null, Mine));
        Assert.Equal(MenuInvite.Playing, Of(Playing, Mine));
        Assert.Equal(MenuInvite.Playing, Of(Playing, Mine, 1_000));
        Assert.Equal(MenuInvite.Sent, Of(Idle, Mine, 59_000));
        Assert.Equal(MenuInvite.Send, Of(Idle, Mine, 61_000));
        Assert.Equal(MenuInvite.Send, Of(Waiting, Mine));

        foreach (var state in Enum.GetValues<FriendState>())
            Assert.NotEqual(PersonAction.Invite, FriendsView.Main(FriendsView.Actions(state, false, Playing, Mine, null)));

        // Always just before the message, whether it can be sent or not.
        var idle = FriendsView.Actions(FriendState.Incoming, false, Idle, Mine, null);
        var playing = FriendsView.Actions(FriendState.Incoming, false, Playing, Mine, null);
        var order = new[] { PersonAction.Accept, PersonAction.Decline, PersonAction.Invite, PersonAction.Write, PersonAction.Profile, PersonAction.Block };
        Assert.Equal(order, FriendsView.MenuActions(idle, MenuInvite.Send));
        Assert.Equal(order, FriendsView.MenuActions(playing, MenuInvite.Playing));
        Assert.Equal(order.Where(a => a != PersonAction.Invite), FriendsView.MenuActions(playing, MenuInvite.None));
        // Somebody blocked is not invited, however they are.
        Assert.DoesNotContain(PersonAction.Invite, FriendsView.MenuActions(FriendsView.Actions(FriendState.None, true, Playing, Mine, null), MenuInvite.Playing));
    }

    [Fact]
    public void WhatCannotBeSentIsSwitchedOffAndSaysWhy() => Run(() =>
    {
        SocialHub With(PlayerPresence where)
        {
            var hub = new SocialHub(new PreviewSocialApi("a", DateTimeOffset.Now), PreviewSocialApi.Me, _ => where);
            hub.LoadAsync().GetAwaiter().GetResult();
            return hub;
        }
        var ran = new List<PersonAction>();
        MenuItem First(PlayerPresence where, long? since)
        {
            var menu = new ContextMenu();
            SocialActions.Fill(menu, P("Kaiser"), With(where), new SocialHost { Mine = () => new OwnRoom(Mine, "", Alone: true), SinceInvited = _ => since }, ran.Add);
            return menu.Items.OfType<MenuItem>().First();
        }
        var send = First(Idle, null);
        Assert.Equal((Strings.Get("FrDoInvite"), true, ""), ((string)send.Header, send.IsEnabled, send.InputGestureText));
        send.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(new[] { PersonAction.Invite }, ran);
        var playing = First(Playing, null);
        Assert.Equal((Strings.Get("FrDoInvite"), false, Strings.Get("FrInvitePlaying")), ((string)playing.Header, playing.IsEnabled, playing.InputGestureText));
        var sent = First(Idle, 59_000);
        Assert.Equal((Strings.Get("FrInviteSent"), false, ""), ((string)sent.Header, sent.IsEnabled, sent.InputGestureText));
    });

    /// <summary>"Write" on a tournament's page starts the message (design 155m): it is not sent, and it
    /// never takes the place of what the player was writing to that person.</summary>
    [Fact]
    public void AStartedMessageNeverReplacesTheirOwnWords() => Run(() =>
    {
        const string start = "Hola, nos toca jugar en Copa (Octavos). ¿Cuándo puedes?";
        var w = Open(Hub());
        w.OpenAsync(P("Kaiser"), start).GetAwaiter().GetResult();
        Assert.Equal(start, w.Entry.Text);
        w.Entry.Text = "mío";
        w.OpenAsync(P("Kaiser"), start).GetAwaiter().GetResult();
        Assert.Equal("mío", w.Entry.Text);
        // Also after looking at somebody else's conversation.
        w.OpenAsync(P("Malinche")).GetAwaiter().GetResult();
        Assert.Equal("", w.Entry.Text);
        w.OpenAsync(P("Kaiser"), start).GetAwaiter().GetResult();
        Assert.Equal("mío", w.Entry.Text);
    });

    [Fact]
    public void ManyPeopleGetASearch() => Run(() =>
    {
        var people = Enumerable.Range(0, InviteList.SearchFrom).Select(i => new InviteCandidate(P("Jugador" + i), Idle, false)).ToList();
        var list = new InviteList(new Button(), people, new SocialHost());
        list.Search!.Text = "dor3";
        Assert.Single(list.Rows.Children.OfType<Button>());
    });
}
