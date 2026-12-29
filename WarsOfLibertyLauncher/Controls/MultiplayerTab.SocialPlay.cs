using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// What the Friends window does with the rest of the launcher (design 168): how a friend's match ended,
/// telling when one of them connects, the matches of the two and playing one again. The rules are in
/// <see cref="FriendResults"/>, <see cref="OnlineWaits"/> and <see cref="TalkMatches"/>.
/// </summary>
public partial class MultiplayerTab
{
    // ------------------------------------------------------------------- how their matches end

    private readonly FriendResults _friendResults = new();

    /// <summary>The rooms whose result is still to be asked for. They wait here while nobody can see it.</summary>
    private readonly HashSet<string> _resultsToAsk = new(StringComparer.Ordinal);

    /// <summary>
    /// Asks how those matches ended, each once: with the launcher minimized and Friends closed nobody
    /// would read it, so it waits until somebody can. What comes too soon is asked again when the server
    /// says that match is stored (<c>matches_changed</c>), never on a timer.
    /// </summary>
    private void AskFriendResults()
    {
        if (_resultsToAsk.Count == 0 || _session?.Status != MultiplayerSession.SessionStatus.SignedIn) return;
        if (IsHostWindowMinimized() && !FriendsWindowShowing()) return;
        var rooms = _resultsToAsk.ToList();
        _resultsToAsk.Clear();
        foreach (var room in rooms) _ = AskFriendResultAsync(room);
    }

    private async Task AskFriendResultAsync(string roomId)
    {
        var me = _session?.CurrentUser?.Id;
        if (await ReadRoomEndingAsync(roomId, open: false) is not { } live || _session?.CurrentUser?.Id != me) return;
        if (!_friendResults.Answered(roomId, live, me, DateTime.UtcNow)) return;
        DiagnosticLog.Write($"Friends: the match of {roomId} ended and is news.");
        _socialWindow?.RefreshPresence();
    }

    // ------------------------------------------------------------------- tell me when they come

    private void AskOnline(SocialPerson person)
    {
        if (_config is not { } config || _session?.CurrentUser?.Id is not { } me) return;
        OnlineWaits.Toggle(config.FriendOnlineAsked, me, person.UserId);
        config.Save();
        DiagnosticLog.Write($"Friends: notice of {person.UserId} connecting {(OnlineWaits.Has(config.FriendOnlineAsked, me, person.UserId) ? "asked for" : "taken back")}.");
        _socialWindow?.RefreshPresence();
    }

    /// <summary>The friends the player asked about who are here now, each on a card. It answers the player,
    /// so "Do not disturb" does not keep it back.</summary>
    /// <returns>Who was told about.</returns>
    private List<string> TellWhoCame(SocialHub hub)
    {
        if (_config is not { FriendOnlineAsked.Count: > 0 } config || _session?.CurrentUser?.Id is not { } me) return new List<string>();
        var here = _globalOnlineUsers.Select(u => u.UserId).ToHashSet(StringComparer.Ordinal);
        var came = OnlineWaits.Came(config.FriendOnlineAsked, me, here.Contains, id => hub.IsFriend(id) && !hub.IsBlocked(id), out var changed);
        if (changed) config.Save();
        foreach (var id in came)
            if (hub.Friends.FirstOrDefault(f => f.UserId == id) is { } person) _showAppToast?.Invoke(FriendOnlineToast(person, ToastCause.Answer));
        return came;
    }

    private AppToast.ToastOptions FriendOnlineToast(SocialPerson person, ToastCause cause)
        => new(AppToast.ToastTone.Info, AppToast.ToastIcon.Info, Strings.Format("FrCardOnline", MessagesView.NameOf(person)), Strings.Get("FrCardOnlineBody"),
            new[] { new AppToast.ToastAction(Strings.Get("FrCardWrite"), AppToast.ToastButton.Solid, () => OpenSocialFromCard(person)) },
            AutoDismissMs: 6000, Cause: cause, Person: ToastPersonOf(person.UserId, MessagesView.NameOf(person), person.AvatarUrl));

    // ------------------------------------------------------------------- the matches of the two

    /// <summary>How old the history may be when a conversation is opened.</summary>
    private static readonly TimeSpan TalkHistoryMaxAge = TimeSpan.FromMinutes(5);

    private void AskHistoryForFriends()
    {
        if (_historyRows == null || _historyStale || DateTime.UtcNow - _historyFetchedUtc > TalkHistoryMaxAge) _ = RefreshHistoryAsync();
    }

    /// <summary>The mod of that match is on this PC, so the same room can be opened again.</summary>
    private bool CanRematch(MatchHistoryRow row) => ModRegistry.Find(row.ModId) is { } mod && !string.IsNullOrEmpty(GetInstallPath(mod));

    private async Task RematchFromFriendsAsync(SocialPerson person, MatchHistoryRow row)
    {
        if (_session?.Api == null || _computeModFingerprint == null || ModRegistry.Find(row.ModId) is not { } mod) return;
        if (!string.IsNullOrEmpty(_session.CurrentLobbyId) || IsQuickMatchSearching || RefusedForLauncherUpdate("start a rematch")) return;
        _bringMultiplayerToFront?.Invoke();
        ShowRooms();
        if (!await EnsureSessionOutlastsMatchAsync()) return;
        var competitive = row.Competitive == true;
        var rules = LanAutoStartArgs.EffectiveRules(row.GameRules ?? LanAutoStartArgs.Standard, competitive, mod.NoTreatyRules);
        var title = RoomTitleProposal.Propose(mod.DisplayName, competitive, competitive ? RoomFormat.OneVOne : RoomFormat.Casual, QuickMatchTitleMax);
        await OpenRematchRoomAsync(mod, title, seats: 2, competitive, rules, new RematchInvite(person.UserId, MessagesView.NameOf(person), FactsOf(person.UserId).Elo, person.AvatarUrl));
    }

    /// <summary>The room of a rematch, and the invitation to it. Shared by the result card and the
    /// conversation: with the invitation refused it is an ordinary open room on the list.</summary>
    private async Task OpenRematchRoomAsync(ModProfile mod, string title, int seats, bool competitive, int rules, RematchInvite rival)
    {
        try
        {
            var hash = await _computeModFingerprint!(mod);
            var created = await _session!.Api.CreateLobbyAsync(new CreateLobbyRequest
            {
                Title = title,
                ModId = mod.Id,
                ModCombinedHash = hash,
                MaxPlayers = seats,
                SpectatorSlots = 0,
                Password = null,
                Competitive = competitive,
                GameRules = rules,
            });
            await EnterCreatedRoomAsync(created, mod.Id, title, seats, isPrivate: false,
                isCompetitive: created.Competitive, spectatorSlots: created.SpectatorSlots,
                competitiveDowngraded: false, gameRules: created.GameRules ?? rules);
        }
        catch (Exception ex)
        {
            _createdLobbyId = null;
            DiagnosticLog.Write($"Rematch: the room could not be created - {ex.Message}");
            ShowRematchFailed();
            return;
        }

        _rematchInvited = rival;
        RenderRoomMembers();
        AppendChatSystem(Strings.Format("RoomChatInvited", rival.Login));
        SendInvite(rival.UserId, rival.Login);
    }
}
