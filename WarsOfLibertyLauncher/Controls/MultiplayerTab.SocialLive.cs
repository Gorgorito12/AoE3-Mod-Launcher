using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Friends and private messages against the real server: the copy is read when the global socket
/// says hello, kept up to date by its frames, and dropped at sign-out. A server without friends
/// answers 404 and the tab then draws none of it (<see cref="Social"/> stays null).
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>Whose friends <see cref="_social"/> holds, when they came from the server.</summary>
    private string? _socialFor;

    /// <summary>Counts the reads, so an answer that comes back after a newer one started is dropped.</summary>
    private int _socialLoads;

    private readonly FriendArrivals _friendArrivals = new();

    /// <summary>The global chat's lines as they came, so they can be drawn again without somebody who
    /// was just blocked.</summary>
    private readonly List<JsonElement> _globalChatLines = new();

    private const int KeptGlobalChatLines = 300;

    /// <summary>Who was blocked when the chat was last drawn.</summary>
    private string _chatBlockedStamp = "";

    /// <summary>Reads the player's friends, conversations and settings. On the first read of a
    /// sign-in the hub is made; after that the same one is read again.</summary>
    private async Task LoadSocialAsync()
    {
        if (_session is not { Status: MultiplayerSession.SessionStatus.SignedIn } session
            || session.CurrentUser?.Id is not { Length: > 0 } me) return;
        var load = ++_socialLoads;
        var hub = _social is { } kept && _socialFor == me ? kept : new SocialHub(session.Api, me, OnlinePresence);
        try
        {
            await hub.LoadAsync();
        }
        catch (LobbyApiException ex) when (ex.Status == 404)
        {
            if (load != _socialLoads) return;
            DiagnosticLog.Write("Friends: this server has none (GET /social is 404); nothing of them is drawn.");
            ForgetSocial();
            return;
        }
        catch (Exception ex) when (ex is LobbyApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            // Kept as it was: a hub already shown stays, and the next hello reads it again.
            DiagnosticLog.Write($"Friends: the list could not be read: {ex.Message}");
            return;
        }
        if (load != _socialLoads || _session?.CurrentUser?.Id != me) return;
        _socialFor = me;
        SetSocial(hub);
        // A server with friends (2026-12-23) announces every change of the rooms (2026-11-11). Waiting for
        // the first announcement kept a quiet evening, with nobody opening a room, asking every 5 s.
        if (_liveChannelUp && !_lobbiesChangedSeen) SetLobbiesChangedSeen(true);
        // The list as it is now is the first one: whoever is in it was here before the friends were read.
        OnFriendsPresence();
        await MoveInviteOptOutAsync(hub);
    }

    /// <summary>Signed out, or another account: nothing of the last one stays on screen.</summary>
    private void ForgetSocial()
    {
        _socialLoads++;
        _socialFor = null;
        _friendArrivals.Forget();
        _invitedRooms.Clear();
        _roomAlerts.Clear();
        if (_socialWindow is { } open)
        {
            _socialWindow = null;
            open.Close();
        }
        SetSocial(null);
    }

    /// <summary>
    /// "Receive invitations" used to be a switch of this PC. With friends the server decides, so a
    /// player who had it off starts at "Nobody" there; the switch is then turned back on, both so
    /// this happens once and so it stops dropping what the server lets through.
    /// </summary>
    private async Task MoveInviteOptOutAsync(SocialHub hub)
    {
        if (_config is not { ReceiveInvites: false } config) return;
        if (hub.Settings.InvitesFrom is not (null or SocialSettings.All)) return;
        if (!await TrySaveSocialAsync(hub, new SocialSettings { InvitesFrom = SocialSettings.None })) return;
        config.ReceiveInvites = true;
        config.Save();
        DiagnosticLog.Write("Friends: invitations were off on this PC; the server now takes them from nobody.");
    }

    /// <summary>Where a connected player is, from the presence list. Null: not connected, or
    /// appearing offline.</summary>
    private PlayerPresence? OnlinePresence(string userId)
    {
        foreach (var u in _globalOnlineUsers)
            if (string.Equals(u.UserId, userId, StringComparison.Ordinal)) return new PlayerPresence(u.Status, u.LobbyId);
        return null;
    }

    // ------------------------------------------------------------------- frames

    private void HandleDirectMessageFrame(JsonElement json)
    {
        if (_social is not { } hub) return;
        var frame = json.Deserialize<DirectMessageFrame>();
        if (frame?.Message is not { } message || frame.From is not { UserId.Length: > 0 } from) return;
        // The server sends nothing from somebody blocked; a block made a moment ago may cross it.
        if (hub.IsBlocked(from.UserId)) return;
        var reading = _socialWindow?.IsReading(from.UserId) == true;
        hub.OnMessage(from, message, reading);
        _socialWindow?.Receive(message, from.UserId);
        var alert = MessagesView.ForMessage(reading);
        // Ambient, like the card's cause: "Do not disturb" silences both.
        if (alert.Sound) SoundService.Play(SoundService.SoundKind.Notification, ambient: true);
        if (!alert.Card) return;
        var name = MessagesView.NameOf(from);
        _showAppToast?.Invoke(new AppToast.ToastOptions(
            AppToast.ToastTone.Info, AppToast.ToastIcon.Info, Strings.Format("DmCardTitle", name), message.Body,
            Array.Empty<AppToast.ToastAction>(),
            Cause: ToastCause.News,
            Person: ToastPersonOf(from.UserId, name, from.AvatarUrl),
            OnOpen: () => OpenSocialFromCard(from),
            Reply: new AppToast.ToastReply(text => ReplyFromCardAsync(hub, from, message.Id, text)),
            Key: "dm-" + from.UserId));
    }

    /// <summary>
    /// The answer written on the card. What it answers was read on that card, so it is marked read
    /// first, while it is still the newest. Returns why it was not sent, or null.
    /// </summary>
    private async Task<string?> ReplyFromCardAsync(SocialHub hub, SocialPerson person, long answered, string text)
    {
        try { await hub.ReadAsync(person.UserId, answered); }
        catch (Exception ex) when (ex is LobbyApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Messages: not marked read from the card: {ex.Message}");
        }
        try
        {
            // The conversation may be open behind the card: it shows what was just sent.
            if (await hub.SendAsync(person, text) is { } sent) _socialWindow?.Receive(sent, person.UserId);
            return null;
        }
        catch (LobbyApiException ex)
        {
            DiagnosticLog.Write($"Messages: the card's reply was refused ({ex.Code}).");
            return Strings.Get(MessagesView.RefusalKey(ex.Code));
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Messages: the card's reply did not go: {ex.Message}");
            return Strings.Get("DmErrFailed");
        }
    }

    private void HandleFriendUpdateFrame(JsonElement json)
    {
        if (_social is not { } hub) return;
        var frame = json.Deserialize<FriendUpdateFrame>();
        if (frame?.User is not { UserId.Length: > 0 } person) return;
        var before = hub.OnFriendUpdate(frame);
        var now = FriendsView.ParseState(frame.State);
        // Only the two things the player is waiting to hear: being asked, and being accepted. An
        // ending is never announced (whoever ended it is not told on either).
        var asked = now == FriendState.Incoming && before != FriendState.Incoming;
        if (!asked && !(now == FriendState.Friend && before == FriendState.Outgoing)) return;
        SoundService.Play(SoundService.SoundKind.Notification, ambient: true);
        _showAppToast?.Invoke(asked ? FriendRequestToast(hub, person) : new AppToast.ToastOptions(
            AppToast.ToastTone.Info, AppToast.ToastIcon.Info,
            Strings.Format("FrCardAccepted", MessagesView.NameOf(person)), Strings.Get("FrCardAcceptedBody"),
            new[] { new AppToast.ToastAction(Strings.Get("FrCardWrite"), AppToast.ToastButton.Solid, () => OpenSocialFromCard(person)) },
            Cause: ToastCause.News, Person: ToastPersonOf(person.UserId, MessagesView.NameOf(person), person.AvatarUrl)));
    }

    /// <summary>A friend request, answered on the card itself: it then says what became of it. A click
    /// elsewhere on it opens the conversation with them, which asks the same.</summary>
    private AppToast.ToastOptions FriendRequestToast(SocialHub hub, SocialPerson person)
    {
        var name = MessagesView.NameOf(person);
        async Task<AppToast.ToastAnswer> Answer(PersonAction action, string done)
        {
            var refused = await SocialActions.RunAsync(action, person, hub, SocialHost, null, _ => { });
            return refused == null ? new AppToast.ToastAnswer(true, done) : new AppToast.ToastAnswer(false, Body: refused);
        }
        return new AppToast.ToastOptions(
            AppToast.ToastTone.Info, AppToast.ToastIcon.Info, Strings.Format("FrCardRequest", name), null,
            new[]
            {
                new AppToast.ToastAction(Strings.Get("MtToastDecline"), AppToast.ToastButton.Solid, () => { },
                    Settle: () => Answer(PersonAction.Decline, Strings.Get("FrCardDeclined"))),
                new AppToast.ToastAction(Strings.Get("MtToastAccept"), AppToast.ToastButton.Action, () => { },
                    Settle: () => Answer(PersonAction.Accept, Strings.Format("FrCardAccepted", name))),
            },
            Cause: ToastCause.News,
            Person: ToastPersonOf(person.UserId, name, person.AvatarUrl),
            OnOpen: () => OpenSocialFromCard(person),
            Key: "friend-" + person.UserId);
    }

    private void OpenSocialFromCard(SocialPerson person)
    {
        // The click can come from the desktop card, with the launcher minimised or in the tray.
        _bringMultiplayerToFront?.Invoke();
        OpenSocial(person);
    }

    /// <summary>A presence list arrived: the Friends window's places, and a card for each friend who
    /// just connected (none for whoever was there before this launcher looked).</summary>
    private void OnFriendsPresence()
    {
        // Whether the rival of the player's own match is there, on the tournament's page.
        _repaintRivalOnline?.Invoke();
        if (_social is not { } hub || _demoRooms || _eloPreviewPlayers) return;
        _socialWindow?.RefreshPresence();
        FriendsPresenceChanged?.Invoke();
        var arrived = _friendArrivals.Arrived(_globalOnlineUsers.Select(u => u.UserId), hub.IsFriend, DateTime.UtcNow);
        if (arrived.Count == 0 || !(_config?.NotifyFriendOnline ?? true)) return;
        foreach (var id in arrived)
        {
            var person = hub.Friends.FirstOrDefault(f => f.UserId == id);
            if (person == null) continue;
            // No sound: a friend connecting is the least of the news (the plan's own words).
            _showAppToast?.Invoke(new AppToast.ToastOptions(
                AppToast.ToastTone.Info, AppToast.ToastIcon.Info, Strings.Format("FrCardOnline", MessagesView.NameOf(person)), Strings.Get("FrCardOnlineBody"),
                new[] { new AppToast.ToastAction(Strings.Get("FrCardWrite"), AppToast.ToastButton.Solid, () => OpenSocialFromCard(person)) },
                AutoDismissMs: 6000, Cause: ToastCause.News,
                Person: ToastPersonOf(person.UserId, MessagesView.NameOf(person), person.AvatarUrl)));
        }
    }

    // ------------------------------------------------------------------- the global chat

    private void KeepGlobalChatLine(JsonElement line)
    {
        _globalChatLines.Add(line.Clone());
        if (_globalChatLines.Count > KeptGlobalChatLines) _globalChatLines.RemoveRange(0, _globalChatLines.Count - KeptGlobalChatLines);
    }

    /// <summary>Who were friends when the rooms were last drawn.</summary>
    private string _roomsFriendsStamp = "";

    /// <summary>
    /// The friends were read, or one came or went: a room for its host's friends opens or closes
    /// to this player, so the rows are drawn again from the list already fetched. Without it a row
    /// drawn before the friends arrived kept saying the room was closed to a friend.
    /// </summary>
    private void RedrawFriendsRoomsIfFriendsChanged()
    {
        var stamp = _social == null ? "" : string.Join(",", _social.Friends.Select(p => p.UserId).OrderBy(id => id, StringComparer.Ordinal));
        if (stamp == _roomsFriendsStamp) return;
        _roomsFriendsStamp = stamp;
        // Their mark beside a name, "With friends" and its count, and the rooms that are for friends only.
        RerenderRoomsFromCache();
    }

    /// <summary>Somebody was blocked or unblocked: the chat is drawn again from what came, so their
    /// lines go, or come back.</summary>
    private void RedrawGlobalChatIfBlocksChanged()
    {
        var stamp = _social == null ? "" : string.Join(",", _social.Blocked.Select(p => p.UserId).OrderBy(id => id, StringComparer.Ordinal));
        if (stamp == _chatBlockedStamp) return;
        _chatBlockedStamp = stamp;
        if (!_globalChatRendered || _globalChatLines.Count == 0) return;
        var lines = _globalChatLines.ToList();
        _globalChatLines.Clear();
        GlobalChatPanel.Children.Clear();
        _lastGlobalChatAuthor = null;
        _lastGlobalChatDate = null;
        foreach (var line in lines) AppendGlobalChatLine(line, scroll: false);
        UpdateGlobalChatEmptyHint();
        ScrollGlobalChatToEnd();
    }
}
