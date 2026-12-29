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

/// <summary>The headings of the friends list, in the order they are drawn. The requests are not one of
/// them: each is a card above the list, because it waits for an answer.</summary>
internal enum FriendGroup { Now, Online, Offline, Others, Sent, Blocked }

/// <summary>What can be done about a person, in the order a menu lists it. <see cref="TellMe"/> is
/// offered beside a match, a full room or somebody who is away, and <see cref="Cheer"/> beside a match
/// they just won: neither is ever in a menu.</summary>
internal enum PersonAction
{
    Accept, Decline, JoinRoom, TellMe, Invite,
    /// <summary>Open a room for friends and call them to it.</summary>
    Play,
    Write,
    /// <summary>Write "well played" to them, without sending it.</summary>
    Cheer,
    Profile, AddFriend, CancelRequest, RemoveFriend, Block, Unblock,
}

/// <summary>What a person's menu says about calling them to the player's room (design 163).</summary>
internal enum MenuInvite
{
    /// <summary>Nothing: there is no room to come to, or they are in it.</summary>
    None,
    /// <summary>The invitation, switched off with "playing": it would be lost.</summary>
    Playing,
    /// <summary>"Invited", switched off: a second one would not be shown yet.</summary>
    Sent,
    Send,
}

/// <summary>Somebody's room or match, with the words the friends show of it.</summary>
/// <param name="Kind">"Ranked 1v1", or "Casual".</param>
/// <param name="Playing">How long they have been at it ("14 min"); null for a room, or when unknown.</param>
/// <param name="CanJoin">What the rooms page itself decides (<see cref="RoomActionRule"/>): a full room, one for
/// others' friends or another version of the mod is not offered here either.</param>
internal sealed record FriendRoom(string Id, string Title, string Kind, int Seated, int Seats, bool InGame, string? Playing, long? PingMs, bool CanJoin, string ModId)
{
    /// <summary>The title as far as its first " · ": beside a name there is no room for the rest.</summary>
    internal string ShortTitle => Title.Split(" \u00B7 ", 2)[0].Trim();

    internal string SeatsText => Strings.Format("FrSeats", Seated, Seats);

    internal static FriendRoom Of(LobbySummary lobby, bool canJoin, long? pingMs, DateTime nowUtc)
    {
        var seats = RoomFormats.SeatsOf(lobby.MaxPlayers, lobby.SpectatorSlots, lobby.CurrentPlayers, lobby.SpectatorsPresent);
        var inGame = lobby.Status == "in_game";
        return new(lobby.Id, string.IsNullOrWhiteSpace(lobby.Title) ? Strings.Get("FrInRoom") : lobby.Title.Trim(),
            KindText(lobby.Competitive, lobby.MaxPlayers, lobby.SpectatorSlots), seats.PlayersSeated, seats.PlayerSeats, inGame,
            inGame && RoomAgeFormat.ParseCreatedUtc(lobby.StartedAt) is { } at ? RoomAgeFormat.Compact(nowUtc - at) : null,
            pingMs, canJoin && !inGame, lobby.ModId);
    }

    internal static string KindText(bool competitive, int maxPlayers, int spectatorSlots)
    {
        if (!competitive) return Strings.Get("FrKindCasual");
        var format = RoomFormats.LabelKey(RoomFormats.Resolve(true, maxPlayers, spectatorSlots));
        return Strings.Format("FrKindRanked", format == null ? "" : Strings.Get(format)).Trim();
    }
}

/// <summary>The room this player is in.</summary>
/// <param name="Access">Who may enter, as part of a sentence ("friends only"); empty when anybody may.</param>
/// <param name="Alone">Nobody else is in it, so leaving it closes it. With others inside it goes on,
/// under another host.</param>
internal sealed record OwnRoom(FriendRoom Room, string Access, bool Alone);

/// <summary>What is known of a player beyond their name. Every part may be missing, and then it is not
/// drawn: a badge nobody sent, a rating still being placed (it is its owner's alone), no match between them.</summary>
internal sealed record PersonFacts(ShownBadge? Badge = null, double? Elo = null, int Wins = 0, int Losses = 0)
{
    internal int Games => Wins + Losses;
}

/// <summary>What the second line of a person says: the newest thing, first.</summary>
internal enum FriendLineKind { Unread, Room, Won, Lost, Game, Said, Place }

/// <param name="Tail">What is written after the text and never cut: the seats of a room.</param>
internal sealed record FriendLine(FriendLineKind Kind, string Text, string Tail = "", string When = "", int Unread = 0);

/// <summary>The strip between somebody's name and the conversation: what there is to do with them now.</summary>
/// <param name="Room">It is about a room, so it carries the mod's icon.</param>
/// <param name="ModId">Whose icon; null for the player's own room.</param>
/// <param name="Done">Already done, with a tick instead of a button.</param>
/// <param name="Match">The match under way that this is about: it unfolds under the strip (design 168).</param>
/// <param name="Unfolded">What <paramref name="Body"/> says while it is unfolded: the minutes are down there.</param>
/// <param name="Full">It is about a room with no seat left, so the bell waits for one.</param>
internal sealed record FriendStrip(bool Room, string Title, string Body, PersonAction Main, PersonAction? Second = null, bool Done = false, string? ModId = null,
    string? Match = null, string Unfolded = "", bool Full = false);

/// <summary>What else the strip depends on, besides the two and their rooms.</summary>
/// <param name="MayOpen">This player can open a room now: they are in none and look for no rival.</param>
/// <param name="ToldOnline">They are told of every friend who connects, so there is nothing to ask for.</param>
/// <param name="Rematch">"Rematch" is in sight in the conversation: a second button would do nearly the same.</param>
/// <param name="Ended">How their last match ended, while it is news.</param>
internal readonly record struct StripMore(bool MayOpen = false, bool ToldOnline = true, bool Rematch = false, FriendResult? Ended = null);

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
        { InGame: true } or { InRoom: true } => FriendGroup.Now,
        _ => FriendGroup.Online,
    };

    /// <summary>Folded until the player opens them: nobody comes to the window for these.</summary>
    internal static bool FoldedAtFirst(FriendGroup group) => group is FriendGroup.Sent or FriendGroup.Blocked;

    internal static List<SocialPerson> ByName(IEnumerable<SocialPerson> people)
        => people.OrderBy(MessagesView.NameOf, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>
    /// The groups that have somebody. Friends by name, the ones in a room before the ones playing,
    /// because a room can be joined; the conversations with anybody else, the newest first.
    /// </summary>
    /// <param name="open">Whose conversation is on screen: with nothing said yet, and no other place in
    /// the list, they get a line among the conversations, so the choice is seen.</param>
    internal static List<(FriendGroup Group, List<SocialPerson> People)> Groups(SocialHub hub, SocialPerson? open = null)
    {
        var friends = ByName(hub.Friends).ToLookup(f => GroupOf(hub.PresenceOf(f.UserId)));
        bool Elsewhere(SocialPerson p) => hub.StateOf(p.UserId) != FriendState.None || hub.IsBlocked(p.UserId);
        var others = hub.Conversations.Where(c => !Elsewhere(c)).Cast<SocialPerson>().ToList();
        if (open != null && !Elsewhere(open) && others.All(o => o.UserId != open.UserId)) others.Insert(0, open);
        var groups = new List<(FriendGroup Group, List<SocialPerson> People)>
        {
            (FriendGroup.Now, friends[FriendGroup.Now].OrderBy(f => hub.PresenceOf(f.UserId) is { InGame: true } ? 1 : 0).ToList()),
            (FriendGroup.Online, friends[FriendGroup.Online].ToList()),
            (FriendGroup.Offline, friends[FriendGroup.Offline].ToList()),
            (FriendGroup.Others, others),
            (FriendGroup.Sent, ByName(hub.Outgoing)),
            (FriendGroup.Blocked, ByName(hub.Blocked)),
        };
        groups.RemoveAll(g => g.People.Count == 0);
        return groups;
    }

    internal static string GroupKey(FriendGroup group) => "FrGroup" + group;

    /// <summary>A name that answers a search: anywhere in it, whatever the case or the accents.</summary>
    internal static bool Matches(SocialPerson person, string query)
        => Strings.Culture.CompareInfo.IndexOf(MessagesView.NameOf(person), query.Trim(),
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>
    /// The line under a name in the list. What they wrote and was not read comes before where they are,
    /// and that before the last thing said: it is the order in which it stops being true. Of somebody
    /// blocked, only that they are.
    /// </summary>
    /// <param name="mine">The room this player is in: whoever is in it too is said to be.</param>
    /// <param name="ended">How their last match ended, while it is news.</param>
    internal static FriendLine LineOf(bool blocked, PlayerPresence? presence, MessageConversation? said, FriendRoom? room, DateTime now,
        FriendRoom? mine = null, FriendResult? ended = null)
    {
        if (blocked) return new(FriendLineKind.Place, Strings.Get("DmBlocked"));
        if (said is { Unread: > 0 }) return new(FriendLineKind.Unread, MessagesView.Preview(said), When: MessagesView.When(said.LastAt, now), Unread: said.Unread);
        if (presence is { InRoom: true } && mine != null && presence.Value.LobbyId == mine.Id) return new(FriendLineKind.Room, Strings.Get("FrInYourRoom"));
        if (ended != null) return new(ended.Won ? FriendLineKind.Won : FriendLineKind.Lost, Strings.Format(ended.Won ? "FrWonAgo" : "FrLostAgo", RoomAgeFormat.Coarse(now.ToUniversalTime() - ended.EndedUtc)));
        // Which room is the list's to say, and it can be a moment behind the presence.
        if (presence is { InRoom: true })
            return room is { InGame: false } r ? new(FriendLineKind.Room, r.ShortTitle, " \u00B7 " + r.SeatsText) : new(FriendLineKind.Room, Strings.Get("FrInRoom"));
        if (presence is { InGame: true })
            return new(FriendLineKind.Game, Strings.Get("FrInGame"), room?.Playing is { } ago ? " \u00B7 " + ago : "");
        if (!string.IsNullOrEmpty(said?.LastBody)) return new(FriendLineKind.Said, MessagesView.Preview(said));
        return new(FriendLineKind.Place, PlaceText(false, presence, brief: true));
    }

    /// <summary>
    /// The strip of a conversation, or null when there is nothing to do but write. One at a time, the
    /// one that matters most first: a block, a request to answer, their room, the match they just ended,
    /// the player's own room, their match, a room of theirs with no seat, that they are there or not
    /// (design 168), and last what the two are to each other.
    /// </summary>
    /// <param name="mine">The player's own room, or null.</param>
    internal static FriendStrip? StripOf(string name, FriendState state, bool blocked, PlayerPresence? presence,
        FriendRoom? room, FriendRoom? mine, bool invited, int games, StripMore more = default)
    {
        if (blocked) return new(false, Strings.Format("FrStripBlocked", name), Strings.Get("FrStripBlockedBody"), PersonAction.Unblock);
        var played = games switch { <= 0 => "", 1 => Strings.Get("FrPlayedOnce"), _ => Strings.Format("FrPlayed", games) };
        if (state == FriendState.Incoming)
            return new(false, Strings.Format("FrCardRequest", name), played, PersonAction.Accept, PersonAction.Decline);
        if (CanJoin(presence, mine, room))
            return new(true, room!.Title, Dotted(room.Kind, Players(room), Ping(room)), PersonAction.JoinRoom, ModId: room.ModId);
        var canPlay = CanPlay(state, presence, mine, more.MayOpen);
        if (more.Ended is { } ended)
        {
            PersonAction? next = CanInvite(presence, mine) ? PersonAction.Invite : canPlay ? PersonAction.Play : null;
            if (next != null || ended.Won)
                return new(true, Strings.Format(ended.Won ? "FrWon" : "FrLost", name), ended.Says(), next ?? PersonAction.Cheer,
                    ended.Won && next != null ? PersonAction.Cheer : null, Done: next == PersonAction.Invite && invited, ModId: ended.ModId);
        }
        if (CanInvite(presence, mine))
            return new(true, Strings.Get("FrMyRoom"), Dotted(mine!.Title, Players(mine)), PersonAction.Invite, Done: invited, ModId: mine.ModId);
        if (presence is { InGame: true } && room != null && room.Id != mine?.Id)
            return new(true, room.Title, Dotted(room.Kind, room.Playing == null ? Strings.Get("FrInGame") : Strings.Format("FrInGameFor", room.Playing)),
                PersonAction.TellMe, ModId: room.ModId, Match: room.Id, Unfolded: room.Kind);
        if (mine == null && presence is { InRoom: true } && room is { InGame: false } && room.Seated >= room.Seats)
            return new(true, room.Title, Dotted(room.Kind, Strings.Format("FrRoomFull", room.Seated, room.Seats)), PersonAction.TellMe, ModId: room.ModId, Full: true);
        if (canPlay && !more.Rematch)
            return new(false, Strings.Format("FrStripOnline", name), Strings.Get("FrStripOnlineBody"), PersonAction.Play);
        if (state == FriendState.Friend && presence == null && !more.ToldOnline)
            return new(false, Strings.Format("FrStripOffline", name), Strings.Get("FrStripOfflineBody"), PersonAction.TellMe);
        return state switch
        {
            FriendState.Outgoing => new(false, Strings.Get("FrAsked"), Strings.Get("FrStripAskedBody"), PersonAction.CancelRequest),
            FriendState.None => new(false, Strings.Format("FrStripStranger", name), played.Length > 0 ? played : Strings.Get("FrStripStrangerBody"), PersonAction.AddFriend),
            _ => null,
        };
    }

    internal static string Players(FriendRoom room) => Strings.Format("FrSeatsPlayers", room.Seated, room.Seats);
    internal static string Ping(FriendRoom room) => room.PingMs is { } ms ? ms + " ms" : "";

    /// <summary>The parts there are, with a dot between them.</summary>
    internal static string Dotted(params string[] parts) => string.Join(" \u00B7 ", parts.Where(p => p.Length > 0));

    /// <summary>The short words of an action, for a button beside what it is about; the menus use the
    /// long ones (<see cref="ActionKey"/>).</summary>
    internal static string ButtonKey(PersonAction action) => "FrBtn" + action;

    /// <summary>
    /// What may be done about somebody. A blocked player can be unblocked and looked at, nothing
    /// else. Inviting needs a room of the player's own and somebody who is not playing; joining
    /// needs theirs, one the rooms page would let the player into, and none of the player's own. A room
    /// can be opened for a friend who is there and in none (<see cref="CanPlay"/>).
    /// </summary>
    internal static List<PersonAction> Actions(FriendState state, bool blocked, PlayerPresence? presence, FriendRoom? mine, FriendRoom? room, bool mayOpen = false)
    {
        var actions = new List<PersonAction>();
        if (blocked) return new() { PersonAction.Unblock, PersonAction.Profile };
        if (state == FriendState.Incoming)
        {
            actions.Add(PersonAction.Accept);
            actions.Add(PersonAction.Decline);
        }
        if (CanJoin(presence, mine, room)) actions.Add(PersonAction.JoinRoom);
        if (CanInvite(presence, mine)) actions.Add(PersonAction.Invite);
        if (CanPlay(state, presence, mine, mayOpen)) actions.Add(PersonAction.Play);
        actions.Add(PersonAction.Write);
        actions.Add(PersonAction.Profile);
        if (state == FriendState.None) actions.Add(PersonAction.AddFriend);
        if (state == FriendState.Outgoing) actions.Add(PersonAction.CancelRequest);
        if (state == FriendState.Friend) actions.Add(PersonAction.RemoveFriend);
        actions.Add(PersonAction.Block);
        return actions;
    }

    internal static bool CanJoin(PlayerPresence? presence, FriendRoom? mine, FriendRoom? room)
        => presence is { InRoom: true } && room is { CanJoin: true } && mine == null;

    /// <summary>Not to a room whose match has started: there is nothing left to come to.</summary>
    internal static bool CanInvite(PlayerPresence? presence, FriendRoom? mine)
        => presence is { InGame: false } p && mine is { InGame: false } && p.LobbyId != mine.Id;

    /// <summary>Open a room and call them: a friend who is there and in no room, with this player in none.</summary>
    internal static bool CanPlay(FriendState state, PlayerPresence? presence, FriendRoom? mine, bool mayOpen)
        => mayOpen && mine == null && state == FriendState.Friend && presence is { InGame: false, InRoom: false };

    /// <summary>For how long another launcher drops a second invitation from the same player without
    /// showing it.</summary>
    internal const long InviteAgainMs = 60_000;

    /// <summary>
    /// The menu's invitation (design 163): <see cref="CanInvite"/>, and why not where there is a room to
    /// come to. Only the menu asks: what is switched off must never become a profile's big button, which
    /// is what <see cref="Actions"/> decides.
    /// </summary>
    /// <param name="sinceInvitedMs">Since this player last invited them, or null.</param>
    internal static MenuInvite InviteInMenu(PlayerPresence? presence, FriendRoom? mine, long? sinceInvitedMs)
        => presence is not { } p || mine is not { InGame: false } || p.LobbyId == mine.Id ? MenuInvite.None
            : p.InGame ? MenuInvite.Playing
            : sinceInvitedMs < InviteAgainMs ? MenuInvite.Sent
            : MenuInvite.Send;

    /// <summary>The menu's own order: the invitation that cannot be sent stands where the one that can does.</summary>
    internal static List<PersonAction> MenuActions(IEnumerable<PersonAction> actions, MenuInvite invite)
    {
        var menu = actions.Where(a => a != PersonAction.Invite).ToList();
        var write = menu.IndexOf(PersonAction.Write);
        if (invite != MenuInvite.None && write >= 0) menu.Insert(write, PersonAction.Invite);
        return menu;
    }

    /// <summary>The one that gets the button beside the name; the rest are in the menu. Never
    /// <see cref="PersonAction.Play"/>: a profile is looked at, and its big button would open a room.</summary>
    internal static PersonAction? Main(IReadOnlyCollection<PersonAction> actions)
    {
        foreach (var a in new[] { PersonAction.Unblock, PersonAction.Accept, PersonAction.JoinRoom, PersonAction.Invite, PersonAction.AddFriend })
            if (actions.Contains(a)) return a;
        return null;
    }

    internal static string ActionKey(PersonAction action) => "FrDo" + action;

    /// <summary>Where somebody is. What the two are to each other is the strip's to say.</summary>
    internal static string PlaceText(bool blocked, PlayerPresence? presence, bool brief) => presence switch
    {
        _ when blocked => Strings.Get("DmBlocked"),
        null => Strings.Get(brief ? "FrOffline" : "DmOffline"),
        { InGame: true } => Strings.Get("FrInGame"),
        { InRoom: true } => Strings.Get("FrInRoom"),
        _ => Strings.Get("DmOnline"),
    };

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
