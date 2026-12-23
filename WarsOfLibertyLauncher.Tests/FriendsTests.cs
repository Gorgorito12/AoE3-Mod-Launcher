using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Friends: how they are listed, what may be done about each, and what is announced.</summary>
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

    [Fact]
    public void TheListGoesFromWhatWaitsForAnAnswerToWhoIsNotThere()
    {
        var groups = FriendsView.Groups(Hub());
        Assert.Equal(new[] { FriendGroup.Requests, FriendGroup.InGame, FriendGroup.InRoom, FriendGroup.Online, FriendGroup.Offline, FriendGroup.Sent, FriendGroup.Blocked },
            groups.Select(g => g.Group));
        Assert.Equal(new[] { "Bicorne", "TercioViejo" }, groups.Single(g => g.Group == FriendGroup.Offline).People.Select(MessagesView.NameOf));
        Assert.Empty(FriendsView.Groups(Hub("d")));
    }

    [Fact]
    public void AFriendsRoomIsOneClickAwayUnlessThePlayerIsInOne()
    {
        Assert.Equal(PersonAction.JoinRoom, FriendsView.Main(FriendsView.Actions(FriendState.Friend, false, Waiting, null)));
        var fromMine = FriendsView.Actions(FriendState.Friend, false, Waiting, "MINE");
        Assert.DoesNotContain(PersonAction.JoinRoom, fromMine);
        Assert.Equal(PersonAction.Invite, FriendsView.Main(fromMine));
        // Already in it, or playing, there is nothing to invite them to.
        Assert.DoesNotContain(PersonAction.Invite, FriendsView.Actions(FriendState.Friend, false, Waiting, "R1"));
        Assert.DoesNotContain(PersonAction.Invite, FriendsView.Actions(FriendState.Friend, false, Playing, "MINE"));
        Assert.DoesNotContain(PersonAction.JoinRoom, FriendsView.Actions(FriendState.Friend, false, Playing, null));
        // A tournament's private room comes with no id.
        Assert.DoesNotContain(PersonAction.JoinRoom, FriendsView.Actions(FriendState.Friend, false, new PlayerPresence("in_room", null), null));
    }

    [Fact]
    public void WhatIsOfferedFollowsWhatIsBetweenTheTwo()
    {
        Assert.Contains(PersonAction.AddFriend, FriendsView.Actions(FriendState.None, false, Idle, null));
        Assert.Contains(PersonAction.CancelRequest, FriendsView.Actions(FriendState.Outgoing, false, null, null));
        Assert.Contains(PersonAction.RemoveFriend, FriendsView.Actions(FriendState.Friend, false, null, null));
        Assert.Equal(PersonAction.Accept, FriendsView.Main(FriendsView.Actions(FriendState.Incoming, false, Waiting, null)));
        Assert.Equal(new[] { PersonAction.Unblock, PersonAction.Profile }, FriendsView.Actions(FriendState.None, true, Waiting, null));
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
        Assert.Equal(RoomAction.SeeMatch, RoomActionRule.Decide(new RoomRowFacts(false, true, RoomOffer.Join, true, false, ShutOut: true)));
        Assert.Equal(RoomAction.OpenMine, RoomActionRule.Decide(new RoomRowFacts(true, false, RoomOffer.Join, true, false, ShutOut: true)));
    }

    private static void Run(Action body) => Assert.Null(DialogXamlTests.RunOnStaThread(body));

    [Fact]
    public void ARequestIsAnsweredFromTheList() => Run(() =>
    {
        var hub = Hub();
        var w = new SocialWindow(hub);
        w.LoadAsync(tab: SocialWindow.FriendsTab).GetAwaiter().GetResult();
        Assert.Equal(Visibility.Visible, w.CenterCard.Visibility);
        w.RunAsync(PersonAction.Accept, P("Cuzco")).GetAwaiter().GetResult();
        Assert.True(hub.IsFriend("demo-Cuzco"));
        Assert.DoesNotContain(FriendGroup.Requests, FriendsView.Groups(hub).Select(g => g.Group));
    });

    [Fact]
    public void WithOnlyMessagesToReadTheWindowOpensOnThem() => Run(() =>
    {
        var hub = Hub();
        var w = new SocialWindow(hub);
        w.LoadAsync().GetAwaiter().GetResult();
        Assert.Equal(SocialWindow.FriendsTab, w.Tab);   // a request waits
        hub.RemoveFriendAsync(P("Cuzco")).GetAwaiter().GetResult();
        var again = new SocialWindow(hub);
        again.LoadAsync().GetAwaiter().GetResult();
        Assert.Equal(SocialWindow.MessagesTab, again.Tab);
    });

    [Fact]
    public void InvitingMarksWhoWasCalledAndLeavesOutWhoIsPlaying() => Run(() =>
    {
        SocialPerson? called = null;
        var d = new InviteDialog(new[] { new InviteCandidate(P("Kaiser"), Idle, true), new InviteCandidate(P("Siux"), Playing, false) }, false, p => called = p);
        Button[] Buttons() => d.ListPanel.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<Button>()).ToArray();
        Assert.Single(Buttons()).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal("demo-Kaiser", called?.UserId);
        Assert.False(Buttons().Single().IsEnabled);
    });
}
