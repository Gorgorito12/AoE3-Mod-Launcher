using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What two players are to each other, seen by the one at this PC.</summary>
internal enum FriendState { None, Incoming, Outgoing, Friend }

/// <summary>Where a connected player is: the presence list's own words, and the room they are in.</summary>
internal readonly record struct PlayerPresence(string Status, string? LobbyId)
{
    internal bool InGame => Status == "in_game";
    internal bool InRoom => Status == "in_room";
}

/// <summary>The headings of the friends list, in the order they are drawn.</summary>
internal enum FriendGroup { Requests, InGame, InRoom, Online, Offline, Sent, Blocked }

/// <summary>What can be done about a person, in the order a menu lists it.</summary>
internal enum PersonAction { Accept, Decline, JoinRoom, Invite, Write, Profile, AddFriend, CancelRequest, RemoveFriend, Block, Unblock }

/// <summary>
/// The rules of the friends, with no window: how the list is grouped, what may be done about each
/// person, and which of their comings and goings are worth a card.
/// </summary>
internal static class FriendsView
{
    /// <summary>A friend who drops and comes back inside this time is not announced again.</summary>
    internal static readonly TimeSpan OnlineCardGap = TimeSpan.FromMinutes(10);

    internal static FriendState ParseState(string? state) => state switch
    {
        "friends" => FriendState.Friend,
        "incoming" => FriendState.Incoming,
        "outgoing" => FriendState.Outgoing,
        _ => FriendState.None,
    };

    internal static FriendGroup GroupOf(PlayerPresence? presence) => presence switch
    {
        null => FriendGroup.Offline,
        { InGame: true } => FriendGroup.InGame,
        { InRoom: true } => FriendGroup.InRoom,
        _ => FriendGroup.Online,
    };

    /// <summary>The groups that have somebody, each by name.</summary>
    internal static List<(FriendGroup Group, List<SocialPerson> People)> Groups(SocialHub hub)
    {
        var groups = new SortedDictionary<FriendGroup, List<SocialPerson>>();
        void Put(FriendGroup g, IEnumerable<SocialPerson> people)
        {
            foreach (var p in people)
            {
                if (!groups.TryGetValue(g, out var list)) groups[g] = list = new();
                list.Add(p);
            }
        }
        Put(FriendGroup.Requests, hub.Incoming);
        foreach (var f in hub.Friends) Put(GroupOf(hub.PresenceOf(f.UserId)), new[] { f });
        Put(FriendGroup.Sent, hub.Outgoing);
        Put(FriendGroup.Blocked, hub.Blocked);
        return groups.Select(g => (g.Key, g.Value.OrderBy(MessagesView.NameOf, StringComparer.CurrentCultureIgnoreCase).ToList())).ToList();
    }

    internal static string GroupKey(FriendGroup group) => group switch
    {
        FriendGroup.Requests => "FrGroupRequests",
        FriendGroup.InGame => "FrGroupInGame",
        FriendGroup.InRoom => "FrGroupInRoom",
        FriendGroup.Online => "FrGroupOnline",
        FriendGroup.Offline => "FrGroupOffline",
        FriendGroup.Sent => "FrGroupSent",
        _ => "FrGroupBlocked",
    };

    /// <summary>
    /// What may be done about somebody. A blocked player can be unblocked and looked at, nothing
    /// else. Inviting needs a room of the player's own and somebody who is not playing; joining
    /// needs theirs, still waiting, and none of the player's own.
    /// </summary>
    internal static List<PersonAction> Actions(FriendState state, bool blocked, PlayerPresence? presence, string? myRoom)
    {
        var actions = new List<PersonAction>();
        if (blocked) return new() { PersonAction.Unblock, PersonAction.Profile };
        if (state == FriendState.Incoming)
        {
            actions.Add(PersonAction.Accept);
            actions.Add(PersonAction.Decline);
        }
        if (CanJoin(presence, myRoom)) actions.Add(PersonAction.JoinRoom);
        if (CanInvite(presence, myRoom)) actions.Add(PersonAction.Invite);
        actions.Add(PersonAction.Write);
        actions.Add(PersonAction.Profile);
        if (state == FriendState.None) actions.Add(PersonAction.AddFriend);
        if (state == FriendState.Outgoing) actions.Add(PersonAction.CancelRequest);
        if (state == FriendState.Friend) actions.Add(PersonAction.RemoveFriend);
        actions.Add(PersonAction.Block);
        return actions;
    }

    internal static bool CanJoin(PlayerPresence? presence, string? myRoom)
        => presence is { InRoom: true } p && !string.IsNullOrEmpty(p.LobbyId) && string.IsNullOrEmpty(myRoom);

    internal static bool CanInvite(PlayerPresence? presence, string? myRoom)
        => presence is { InGame: false } p && !string.IsNullOrEmpty(myRoom) && p.LobbyId != myRoom;

    /// <summary>The one that gets the button beside the name; the rest are in the menu.</summary>
    internal static PersonAction? Main(IReadOnlyCollection<PersonAction> actions)
    {
        foreach (var a in new[] { PersonAction.Unblock, PersonAction.Accept, PersonAction.JoinRoom, PersonAction.Invite, PersonAction.AddFriend })
            if (actions.Contains(a)) return a;
        return null;
    }

    internal static string ActionKey(PersonAction action) => "FrDo" + action;

    /// <summary>The line under a name: where they are, after what is between the two.</summary>
    internal static string StatusText(FriendState state, bool blocked, PlayerPresence? presence, bool brief)
    {
        if (blocked) return Strings.Get("DmBlocked");
        var where = presence switch
        {
            null => Strings.Get(brief ? "FrOffline" : "DmOffline"),
            { InGame: true } => Strings.Get("FrInGame"),
            { InRoom: true } => Strings.Get("FrInRoom"),
            _ => Strings.Get("DmOnline"),
        };
        return state switch
        {
            FriendState.Outgoing => Strings.Get("FrAsked") + " · " + where,
            FriendState.Incoming => Strings.Get("FrAsksYou"),
            _ => where,
        };
    }

    /// <summary>Why a request did not go, as the player reads it.</summary>
    internal static string RefusalKey(string? code) => code switch
    {
        "friend_you_blocked" => "FrErrYouBlocked",
        "friend_refused" => "FrErrRefused",
        "friend_wait" => "FrErrWait",
        // The server's names (friend_*_limit), and the ones the design step used.
        "friend_limit" or "friend_too_many" => "FrErrTooMany",
        "friend_pending_limit" or "friend_too_many_pending" => "FrErrTooManyPending",
        "friend_daily_limit" or "friend_too_many_today" or "rate_limited" => "FrErrTooManyToday",
        "not_found" => "DmErrNotFound",
        _ => "DmActionFailed",
    };
}

/// <summary>
/// Which friends just connected. The first list is who was already there; after that a friend is
/// announced when they appear, once per <see cref="FriendsView.OnlineCardGap"/>, so a bad connection
/// is not a string of cards.
/// </summary>
internal sealed class FriendArrivals
{
    private HashSet<string>? _seen;
    private readonly Dictionary<string, DateTime> _told = new(StringComparer.Ordinal);

    /// <summary>The socket dropped or the player signed out: the next list is a first one again.</summary>
    internal void Forget() => _seen = null;

    internal List<string> Arrived(IEnumerable<string> online, Func<string, bool> isFriend, DateTime now)
    {
        var here = new HashSet<string>(online, StringComparer.Ordinal);
        var before = _seen;
        _seen = here;
        var arrived = new List<string>();
        foreach (var id in here)
        {
            if (!isFriend(id)) continue;
            var fresh = before != null && !before.Contains(id)
                        && !(_told.TryGetValue(id, out var at) && now - at < FriendsView.OnlineCardGap);
            // Being here counts as told: leaving and coming straight back is the same visit.
            _told[id] = now;
            if (fresh) arrived.Add(id);
        }
        return arrived;
    }
}
