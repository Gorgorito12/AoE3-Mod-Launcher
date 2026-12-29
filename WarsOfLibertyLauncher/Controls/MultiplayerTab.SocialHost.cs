using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// What the Friends window (design 141) knows of the launcher around it: the rooms the list has, each
/// player's badge, rating and record, and the ways into a room. The tab already holds all of it for its
/// own pages; nothing here is asked of the server but the rooms list.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>What the previews put in place of the live answers.</summary>
    private SocialHost? _previewSocialHost;

    internal SocialHost SocialHost => _previewSocialHost ?? new()
    {
        Mine = MyOwnRoom,
        RoomOf = FriendRoomOf,
        FactsOf = FactsOf,
        BadgeTip = badge => RankBadgeTips.Text(badge, CommunityStatsView.RequiredDecided(_communityStats)),
        Me = () => _session?.CurrentUser is { } me
            ? new SocialPerson { UserId = me.Id, Login = me.DiscordUsername, DisplayName = string.IsNullOrWhiteSpace(me.DisplayName) ? me.DiscordUsername : me.DisplayName, AvatarUrl = me.AvatarUrl }
            : null,
        Online = () => _globalOnlineUsers.Where(u => !string.IsNullOrEmpty(u.UserId) && u.UserId != _session?.CurrentUser?.Id).Select(PersonOf).ToList(),
        Search = PlayerSearch(),
        PlayedWith = PlayedWith,
        ModIcon = id => ResolveRoomModIcon(ModRegistry.Find(id)),
        ModPicture = id => MainWindow.TryLoadTileImage(ModRegistry.Find(id)?.ResolveHeroSources().FirstOrDefault(), MainWindow.StripDecodeWidth),
        Config = _config,
        OpenProfile = p => OpenProfileOf(p.UserId, MessagesView.NameOf(p), p.Login, p.AvatarUrl),
        Invite = InviteFriend,
        Invited = WasInvited,
        SinceInvited = id => _invitedAt.TryGetValue(id, out var at) ? Environment.TickCount64 - at : null,
        // Its questions and refusals are said in the tab, so the launcher comes to the front first.
        JoinRoom = id =>
        {
            _bringMultiplayerToFront?.Invoke();
            _ = JoinByLobbyIdAsync(id);
        },
        TellMe = room => ToggleRoomAlert(room.Id, room.Title, room.ModId, room.InGame ? RoomAlertKind.MatchEnds : RoomAlertKind.SeatFrees),
        Told = _roomAlerts.Has,
        TellOnline = AskOnline,
        ToldOnline = id => _config is { } c && OnlineWaits.Has(c.FriendOnlineAsked, _session?.CurrentUser?.Id, id),
        OpenRoom = people =>
        {
            _bringMultiplayerToFront?.Invoke();
            return CreateRoomAsync(friends: true, invite: people);
        },
        Searching = () => IsQuickMatchSearching,
        History = () => _historyRows,
        AskHistory = AskHistoryForFriends,
        CanRematch = CanRematch,
        Rematch = RematchFromFriendsAsync,
        Live = id => _session!.Api.GetLobbyLiveAsync(id),
        MatchBadge = MatchBadgeOf,
        Ended = id => _friendResults.Of(id, DateTime.UtcNow),
        RankGuide = (kind, over) => ShowRankGuide(kind, over),
        LeaveRoom = () => _ = LeaveRoomAsync("the Friends window"),
        RefreshRooms = RefreshRoomsForFriends,
    };

    /// <summary>The Friends window opened (<paramref name="now"/>) or its 5-s tick came.</summary>
    private void RefreshRoomsForFriends(bool now)
    {
        AskFriendResults();
        var signedIn = _session?.Status == MultiplayerSession.SessionStatus.SignedIn;
        var pagePolls = _roomsListTimer?.IsEnabled == true && RoomsPageRefresh.ShouldPollList(signedIn, _activeSubtab == Subtab.Rooms,
            _lobbyWindow != null, LauncherIsActive(), IsHostWindowMinimized());
        var since = _lastRoomsRenderedAt is { } at ? DateTime.Now - at : TimeSpan.MaxValue;
        if (now ? signedIn : RoomsPageRefresh.ShouldPollForFriends(signedIn, FriendsWindowShowing(), pagePolls, since, _lobbiesChangedSeen, Services.ForegroundApp.IsThisLauncher()))
            _ = RefreshRoomsListAsync(quiet: true);
        // At its own pace: the window names the ping of a friend's room.
        if (signedIn && !pagePolls) MaybeMeasureHostPings();
    }

    /// <summary>The Friends window is open and can be seen, so what it shows of the rooms is kept fresh
    /// even with another page of the launcher on screen.</summary>
    private bool FriendsWindowShowing() => _socialWindow is { WindowState: not WindowState.Minimized };

    private OwnRoom? MyOwnRoom()
    {
        if (_session?.CurrentLobbyId is not { Length: > 0 } id) return null;
        var watching = _roomMembers.Count - RoomPlayerCount();
        var seats = RoomFormats.SeatsOf(_currentLobbyMaxPlayers, _currentLobbySpectatorSlots, _roomMembers.Count, watching);
        var title = CurrentRoomTitle;
        return new OwnRoom(
            new FriendRoom(id, string.IsNullOrWhiteSpace(title) ? ResolveModDisplayName(_currentLobbyModId ?? "") : title!.Trim(),
                FriendRoom.KindText(_currentLobbyIsCompetitive, _currentLobbyMaxPlayers, _currentLobbySpectatorSlots),
                seats.PlayersSeated, seats.PlayerSeats, InGame: _matchPhase != MatchPhase.Lobby, null, null, CanJoin: false, _currentLobbyModId ?? ""),
            CurrentLobbyFriendsOnly() ? Strings.Get("FrRoomFriends") : _currentLobbyIsPrivate == true ? Strings.Get("FrRoomPassword") : "",
            Alone: _roomMembers.Count <= 1);
    }

    /// <summary>A room of the list as the friends show it. "Join" is offered exactly where the rooms
    /// page offers it.</summary>
    private FriendRoom? FriendRoomOf(string id)
    {
        if (id == _session?.CurrentLobbyId) return MyOwnRoom()?.Room;
        return _lastBrowserList?.FirstOrDefault(l => l.Id == id) is not { } lobby ? null
            : FriendRoom.Of(lobby, RoomActionRule.Decide(RoomFactsOf(lobby)) == RoomAction.Join, HostPingFactsFor(lobby).LastMs, DateTime.UtcNow);
    }

    /// <summary>
    /// A player's badge and rating, from the presence list while they are connected and from the ranking
    /// otherwise, and the record against them from the player's own. A rating still being placed stays
    /// out: it is its owner's alone (<see cref="RatingLookFor"/>).
    /// </summary>
    private PersonFacts FactsOf(string userId)
    {
        var h2h = _cachedStanding?.Ladders?.Default?.HeadToHead?.FirstOrDefault(e => string.Equals(e.UserId, userId, StringComparison.Ordinal));
        var (badge, elo) = userId == _session?.CurrentUser?.Id ? (MyBadge(), null) : StandingOf(userId);
        return new PersonFacts(badge, elo, h2h?.Wins ?? 0, h2h?.Losses ?? 0);
    }

    /// <summary>The badge somebody wears in a match under way: the ladder's it is played on, and the one
    /// they chose in a casual match.</summary>
    private ShownBadge? MatchBadgeOf(string userId, RoomFormat? format)
        => _globalOnlineUsers.FirstOrDefault(u => string.Equals(u.UserId, userId, StringComparison.Ordinal)) is { } u
            ? BadgeOf(format, u.BadgeMode, u.LadderRank, u.Rating, u.LadderRankTeam, u.RatingTeam, u.GamesPlayed, u.GamesPlayedTeam)
            : format is null or RoomFormat.OneVOne ? StandingOf(userId).Badge : null;

    private (ShownBadge? Badge, double? Elo) StandingOf(string userId)
    {
        if (_globalOnlineUsers.FirstOrDefault(u => string.Equals(u.UserId, userId, StringComparison.Ordinal)) is { } u)
        {
            var badge = ChatAuthorBadge(userId, u.Login);
            var (rating, rd, games, flag, team) = RatingForLadder(badge, u.Rating, u.Rd, u.RatingTeam, u.RdTeam, u.GamesPlayed, u.GamesPlayedTeam, u.InPlacement, u.InPlacementTeam);
            return (badge, RatingLookFor(isViewer: false, team, rd, games, flag) == RatingDisplay.Look.Number ? rating : null);
        }
        // The table only has who is placed, so its rating is everybody's to see.
        return CommunityStatsView.Rows(_communityStats).FirstOrDefault(r => string.Equals(r.UserId, userId, StringComparison.Ordinal)) is { } row
            ? (BadgeOf(null, null, row.Rank, row.Rating, null, null, row.GamesPlayed), row.Rating) : (null, null);
    }

    /// <summary>Whom the player met, from the history when it was read and from the 1v1 record, which
    /// comes with the standing: the latest first, with how many games. Nothing is fetched for it.</summary>
    private IReadOnlyList<(SocialPerson Person, int Games)> PlayedWith()
    {
        var me = _session?.CurrentUser?.Id;
        var people = new List<SocialPerson>();
        var games = new Dictionary<string, int>(StringComparer.Ordinal);
        void Met(string id, string name, string? login, string? avatar, int times)
        {
            if (string.IsNullOrEmpty(id) || id == me) return;
            if (!games.TryGetValue(id, out var known)) people.Add(new SocialPerson { UserId = id, DisplayName = name, Login = login, AvatarUrl = avatar });
            games[id] = Math.Max(known, times);
        }
        foreach (var other in (_historyRows ?? Array.Empty<MatchHistoryRow>()).SelectMany(r => r.Participants).ToList())
            Met(other.UserId, other.DisplayName, other.DiscordUsername, other.AvatarUrl, games.GetValueOrDefault(other.UserId) + 1);
        foreach (var e in (_cachedStanding?.Ladders?.Default?.HeadToHead ?? new List<HeadToHeadEntry>()).OrderByDescending(e => e.LastAt, StringComparer.Ordinal))
            Met(e.UserId, e.DisplayName, null, e.AvatarUrl, e.Games);
        return people.Select(p => (p, games[p.UserId])).ToList();
    }

    // ------------------------------------------------------------------- who was invited

    /// <summary>Who was called to a room, and to which: another room starts from nobody.</summary>
    private readonly HashSet<string> _invitedPeople = new(StringComparer.Ordinal);
    private string? _invitedPeopleTo;

    /// <summary>When each was last invited, whatever the room: the other launcher counts its minute by
    /// who invites, not by where to.</summary>
    private readonly Dictionary<string, long> _invitedAt = new(StringComparer.Ordinal);

    private bool WasInvited(string userId) => _invitedPeopleTo == _session?.CurrentLobbyId && _invitedPeople.Contains(userId);

    private void MarkInvited(string userId, string lobbyId)
    {
        if (_invitedPeopleTo != lobbyId) _invitedPeople.Clear();
        _invitedPeopleTo = lobbyId;
        _invitedPeople.Add(userId);
        _invitedAt[userId] = Environment.TickCount64;
        _socialWindow?.RefreshPresence();
    }

    /// <summary>The invitation did not arrive: they can be called again.</summary>
    private void UnmarkInvited(string userId)
    {
        _invitedAt.Remove(userId);
        if (!_invitedPeople.Remove(userId)) return;
        _socialWindow?.RefreshPresence();
        _inviteList?.Refresh();
    }
}
