using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Going from one room to another without leaving the first by hand (<see cref="JoinPrecheck"/>):
/// what is asked, when the old room is left, and what is said on both sides of it.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>Where the room window stood when the player changed rooms, so the next one opens there
    /// instead of in the middle of the screen. Taken by the next <c>OpenLobbyWindow</c>.</summary>
    private (Rect Bounds, bool Maximized)? _nextRoomPlace;

    private JoinPrecheck.RoomFacts CurrentRoomFacts()
    {
        var others = Math.Max(0, _roomMembers.Count - 1);
        var meWatching = _session?.CurrentUser is { } me && _roomMembers.TryGetValue(me.Id, out var mine)
                         && string.Equals(mine.Role, "spectator", StringComparison.Ordinal);
        var players = Math.Clamp(RoomPlayerCount() - (meWatching ? 0 : 1), 0, others);
        var over = _matchPhase == MatchPhase.Result;
        var playing = _matchPhase is MatchPhase.Starting or MatchPhase.InGame or MatchPhase.AwaitingResult;
        return new JoinPrecheck.RoomFacts(
            IsInLobby: _session?.IsInLobby == true,
            HasLobbyId: _session?.CurrentLobbyId != null,
            MatchInProgress: playing,
            ResultHold: ResultHoldActive(),
            MatchOver: over,
            RoomStillPlaying: _roomMatchLive && !playing && !over,
            Tournament: InTournamentRoom,
            Matched: _currentLobbyMatchmaking,
            Host: _isHostInCurrentRoom,
            OtherPlayers: players,
            Observers: others - players);
    }

    /// <summary>
    /// May the player change the room he is in for another? Asks when somebody else would lose by it,
    /// refuses during a match, and leaves NOTHING yet: true with him still inside. False stops the join.
    /// </summary>
    /// <param name="asked">He already said yes: only a match that began meanwhile stops him now.</param>
    private async Task<bool> MayChangeRoomAsync(bool asked = false)
    {
        var s = _session;
        if (s == null) return false;

        var facts = CurrentRoomFacts();
        switch (JoinPrecheck.Decide(facts))
        {
            case JoinPrecheck.Decision.Proceed:
            case JoinPrecheck.Decision.Move:
                return true;

            case JoinPrecheck.Decision.SelfHeal:
                // No id means no room, so there is nothing to ask about and nothing the
                // server still believes. Clear it and carry on — silently for the player,
                // loudly in the log, because reaching this state at all is a defect.
                DiagnosticLog.Write(
                    $"JoinRoom: session claimed a room with no id (Lobby={s.Lobby}, phase={_matchPhase}) "
                    + "— clearing the stale state before joining.");
                await s.LeaveCurrentLobbyAsync(why: "self-heal before a join");
                // The match phase drifted from the same room, so it is no more trustworthy
                // than the session state was; left alone it would paint the new room with a
                // countdown or a result overlay it never had.
                _matchPhase = MatchPhase.Lobby;
                ClearPendingResult();
                SetResultPhase(RoomMatchState.ResultPhase.None);
                return true;

            case JoinPrecheck.Decision.BlockedInMatch:
                DiagnosticLog.Write($"JoinRoom: refused, room {s.CurrentLobbyId} is in phase {_matchPhase}.");
                await MpAlertOverlay.NoticeAsync(
                    TabRootGrid,
                    Strings.Get("MpJoinBlockedInMatchTitle"),
                    Strings.Get("MpJoinBlockedInMatchBody"),
                    Strings.Get("MpAlertOk"));
                return false;

            default:
                if (asked) return true;
                var loss = JoinPrecheck.LossOf(facts);
                var yes = await MpAlertOverlay.ConfirmAsync(
                    TabRootGrid,
                    Strings.Get("MpMoveTitle"),
                    MoveQuestion(loss, OldRoomName(), facts.OtherPlayers + facts.Observers),
                    Strings.Get("MpMoveYes"),
                    Strings.Get("MpMoveNo"),
                    danger: false);
                DiagnosticLog.Write($"JoinRoom: asked before leaving {s.CurrentLobbyId} ({loss}) — {(yes ? "yes" : "no")}.");
                return yes;
        }
    }

    /// <summary>What the question says, by what leaving would cost.</summary>
    internal static string MoveQuestion(JoinPrecheck.Loss loss, string room, int others) => loss switch
    {
        JoinPrecheck.Loss.RoomStillPlaying => Strings.Format("MpMoveStillPlaying", room),
        JoinPrecheck.Loss.TournamentMatch => Strings.Format("MpMoveTournament", room),
        JoinPrecheck.Loss.MatchedRival => Strings.Format("MpMoveMatched", room),
        JoinPrecheck.Loss.RoomClosed => Strings.Format("MpMoveCloses", room),
        _ => others == 1 ? Strings.Format("MpMoveHostOne", room) : Strings.Format("MpMoveHostSeveral", room, others),
    };

    /// <summary>The room the player is in, as the texts of a change name it.</summary>
    private string OldRoomName() => string.IsNullOrWhiteSpace(CurrentRoomTitle)
        ? Strings.Get("MpRoomTitleGeneric")
        : CurrentRoomTitle!.Trim();

    /// <summary>Leave the current room on the way to another. Its window remembers where it stood.</summary>
    private async Task LeaveForAnotherRoomAsync(string why)
    {
        if (_session == null) return;
        if (_lobbyWindow is { } w)
        {
            var bounds = w.WindowState == WindowState.Normal ? new Rect(w.Left, w.Top, w.ActualWidth, w.ActualHeight) : w.RestoreBounds;
            _nextRoomPlace = (bounds, w.WindowState == WindowState.Maximized);
            // The answer was given in the tab: the window's own question would be a second one.
            w.SuppressLeaveConfirm();
        }
        // Choosing a room by hand is the end of the search that waited in this one, and he knows it.
        if (_qmStage == QuickMatchStage.Waiting && _qmLobbyId == _session.CurrentLobbyId) EndQuickMatch("the player went to another room");
        await _session.LeaveCurrentLobbyAsync(why: why);
        // Leaving queued the pass that closes the old window and clears what the tab knew of the room.
        // On a busy launcher the caller could go on before it, and it would clear the NEW room's facts.
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Normal);
    }

    /// <summary>The new room's window, where the last one was.</summary>
    private void PlaceRoomWindow(LobbyWindow w)
    {
        if (_nextRoomPlace is not { } place) return;
        _nextRoomPlace = null;
        if (place.Bounds.IsEmpty || place.Bounds.Width <= 0 || place.Bounds.Height <= 0) return;
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        (w.Left, w.Top, w.Width, w.Height) = (place.Bounds.Left, place.Bounds.Top, place.Bounds.Width, place.Bounds.Height);
        if (place.Maximized) w.WindowState = WindowState.Maximized;
    }

    /// <summary>
    /// Clear the way for something that opens a room of its own (the quick match, a one-click room, a
    /// bracket slot): asked if it must be, and left. False when it must not go on.
    /// </summary>
    private async Task<bool> EnsureNotInAnotherRoomAsync()
    {
        if (!await MayChangeRoomAsync()) return false;
        if (_session?.IsInLobby == true) await LeaveForAnotherRoomAsync("going to another room");
        return true;
    }

    /// <summary>
    /// Before "Create" is sent. A host's old room is left first: the server closes whatever the creator
    /// still hosts, with everybody inside it, while leaving hands it to the next player. A guest's is
    /// left by entering the new one, so a refused creation keeps him where he was.
    /// </summary>
    /// <returns>Why it cannot be created now, or null.</returns>
    private async Task<string?> LeaveOwnRoomBeforeCreatingAsync()
    {
        if (_session?.IsInLobby != true) return null;
        var facts = CurrentRoomFacts();
        if (JoinPrecheck.Decide(facts) == JoinPrecheck.Decision.BlockedInMatch) return Strings.Get("MpJoinBlockedInMatchBody");
        if (facts.Host) await LeaveForAnotherRoomAsync("creating another room");
        return null;
    }

    /// <summary>Make the room's mod the active one. False, with the reason on screen, when it cannot be.</summary>
    private async Task<bool> SwitchToRoomModAsync(LobbySummary lobby, ModProfile target)
    {
        if (ReferenceEquals(target, _getActiveProfile?.Invoke())) return true;
        // MainWindow runs the same path the Play-tab tiles use (LoadModProfile), including the
        // busy-state pre-flight (an install in progress or a running game blocks the switch).
        if (_switchActiveMod == null || !_switchActiveMod(target))
        {
            await MpAlertOverlay.NoticeAsync(
                TabRootGrid,
                Strings.Get("MpNoticeSwitchFailedTitle"),
                Strings.Format("MpNoticeSwitchFailedBody", target.DisplayName),
                Strings.Get("MpAlertOk"));
            return false;
        }
        DiagnosticLog.Write($"JoinRoom: auto-switched active mod to '{target.Id}' to match lobby '{lobby.Id}'");
        return true;
    }

    /// <summary>Why the join failed, and where that leaves the player when he came from another room.</summary>
    private string JoinFailedText(Exception ex, string? leftRoom)
    {
        var why = JoinErrorText(ex);
        if (leftRoom != null) return why + " " + Strings.Format("MpMoveLeftBoth", leftRoom);
        return _session?.IsInLobby == true ? why + " " + Strings.Format("MpMoveStayed", OldRoomName()) : why;
    }
}
