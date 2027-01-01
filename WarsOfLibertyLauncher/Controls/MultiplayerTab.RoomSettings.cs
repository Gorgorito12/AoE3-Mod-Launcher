using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The room changes while it is open (design 162, F): its name, kind, seats, rules and who may come
/// in. The host decides it in the window the room was created with; everybody else sees it happen in
/// place, with a line saying what changed.
///
/// <para><b>The room's own values win over the list's.</b> <c>GET /lobbies</c> was where a room read
/// its seats from, and that list is a snapshot from before the change: a 2v2 turned casual went on
/// being drawn with four seats until the next poll. From the first frame that states the shape on,
/// only the frames are believed (<see cref="_roomShapeStated"/>).</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The server stated this room's seats and kind itself.</summary>
    private bool _roomShapeStated;

    /// <summary>What the last change of the room was, for the blue line; null once it is read.</summary>
    private string? _roomChange;

    /// <summary>When the server last took "ready" off the viewer and off anybody. The frames that take
    /// it off arrive before the one that says why, so by then nobody looks ready any more.</summary>
    private DateTime _myReadyTaken, _anyReadyTaken;

    private static readonly TimeSpan ReadyTakenRecently = TimeSpan.FromSeconds(3);

    /// <summary>The settings window, while it waits for the server: null for "saved", or why not.</summary>
    private TaskCompletionSource<string?>? _roomSettingsWait;

    private void NoteReadyTaken(string userId)
    {
        _anyReadyTaken = DateTime.UtcNow;
        if (IsRoomViewer(userId)) _myReadyTaken = _anyReadyTaken;
    }

    /// <summary>"Competitive · 2v2" or "Casual · 4 players", with the seats for watching.</summary>
    private static string RoomKindText(bool competitive, RoomFormat format, int seats, int observers)
    {
        var kind = !competitive ? Strings.Format("RoomModeCasual", seats)
            : RoomFormats.LabelKey(format) is { } label ? Strings.Format("RoomModeComp", Strings.Get(label))
            : Strings.Get("MpRoomCompetitiveBadge");
        return kind
               + (observers == 1 ? Strings.Get("RoomModeObserver")
                   : observers > 1 ? Strings.Format("RoomModeObservers", observers) : "");
    }

    private string CurrentRoomKindText()
        => RoomKindText(_currentLobbyIsCompetitive, CurrentRoomFormat(), RoomPlayingSeats(), _currentLobbySpectatorSlots);

    /// <summary>What a <c>room_state</c> says of the room itself. An older server says none of it, and
    /// then the room is what the list or the create answer said, as always.</summary>
    private void TakeRoomShape(WsRoomState state)
    {
        _roomServerEdits = state.RoomEdit == true;
        _roomServerRoles = state.RoomRoles == true;
        ResetRoomRoles();
        if (state.MaxPlayers is not { } seats || seats <= 0) return;
        TakeShape(state.Title, seats, state.SpectatorSlots ?? _currentLobbySpectatorSlots,
            state.Competitive ?? _currentLobbyIsCompetitive, state.GameRules ?? _currentLobbyRulesStated,
            state.FriendsOnly ?? _currentLobbyFriendsOnly, state.IsPrivate ?? _currentLobbyIsPrivate);
    }

    private void TakeShape(string? title, int maxPlayers, int spectatorSlots, bool competitive, int? rules,
        bool friendsOnly, bool? isPrivate)
    {
        _roomShapeStated = true;
        _currentLobbyMaxPlayers = maxPlayers;
        _currentLobbySpectatorSlots = spectatorSlots;
        _currentLobbyIsCompetitive = competitive;
        _currentLobbyFriendsOnly = friendsOnly;
        _currentLobbyIsPrivate = isPrivate;
        // After the kind, which decides whether the rules are the room's to choose.
        SetRoomRules(rules, _currentLobbyGameRules);
        if (!string.IsNullOrWhiteSpace(title) && !InDemoRoom) _session?.SetCurrentLobbyTitle(title);
    }

    /// <summary>
    /// The host changed the room. Everybody still inside keeps his window, his chat and what he was
    /// writing: only what the change touches is drawn again.
    /// </summary>
    private void HandleRoomSettingsChanged(JsonElement json)
    {
        if (JsonSerializer.Deserialize<WsRoomSettings>(json.GetRawText()) is { } set) TakeRoomSettings(set);
    }

    private void TakeRoomSettings(WsRoomSettings set)
    {
        var wasCompetitive = _currentLobbyIsCompetitive;
        var changed = set.Changed.ToHashSet(StringComparer.Ordinal);
        TakeShape(set.Title, set.MaxPlayers, set.SpectatorSlots, set.Competitive, set.GameRules, set.FriendsOnly, set.IsPrivate);
        if (set.Teams != null)
            foreach (var (id, team) in set.Teams)
                if (_roomMembers.TryGetValue(id, out var m)) m.Team = team is 1 or 2 ? team : null;
        var recently = DateTime.UtcNow - ReadyTakenRecently;
        var iWasReady = set.ReadyCleared && _myReadyTaken > recently;
        var anyWasReady = set.ReadyCleared && _anyReadyTaken > recently;
        if (set.ReadyCleared)
        {
            foreach (var (id, m) in _roomMembers)
            {
                if (!m.Ready) continue;
                m.Ready = false;
                _readyEpoch++;
                anyWasReady = true;
                if (IsRoomViewer(id)) iWasReady = true;
            }
        }

        var kind = changed.Contains("competitive") || changed.Contains("max_players") || changed.Contains("spectator_slots");
        var rules = changed.Contains("game_rules");
        var kindText = CurrentRoomKindText();
        // One seat more for somebody who asked to observe (design 172): the same game for everybody else,
        // which is why nobody has to say ready again. A change of the host's always takes it off.
        var seatOpened = kind && !set.ReadyCleared;
        var lines = new List<string>();
        if (seatOpened) lines.Add(Strings.Format("RoomChatSeatOpened", NameOfMember(set.By ?? _roomHostUserId)));
        else if (kind) lines.Add(Strings.Format("RoomChatKind", kindText));
        // A rated room plays Standard by definition: saying it again would only add a line.
        if (rules && (!set.Competitive || !kind))
            lines.Add(Strings.Format("RoomChatRules", Strings.Get(LanAutoStartArgs.RulesLabelKey(set.GameRules)).TrimEnd('.')));
        if (lines.Count > 0 && anyWasReady) lines[^1] += " " + Strings.Get("RoomChatReadyAgain");
        if (changed.Contains("friends_only") || changed.Contains("password"))
            lines.Add(Strings.Format("RoomChatAccess", Strings.Get(set.FriendsOnly ? "RoomChatAccessFriends"
                : set.IsPrivate ? "RoomChatAccessPassword" : "RoomChatAccessEveryone")));
        foreach (var line in lines) AppendChatSystem(line);

        // The new name has a frame of its own, which already said it.
        if ((kind || rules) && !seatOpened && !IsRoomViewerHost())
        {
            _roomChange = RoomChangeText(NameOfMember(set.By ?? _roomHostUserId), kind, kindText,
                Strings.Get(LanAutoStartArgs.RulesLabelKey(set.GameRules)), wasCompetitive, set.Competitive, iWasReady);
            FlashRoomIfAway();
        }

        FollowTeamDraft();
        _roomSettingsWait?.TrySetResult(null);
        DiagnosticLog.Write($"Room: settings changed ({string.Join(",", set.Changed)}) - competitive={set.Competitive}, seats={set.MaxPlayers}, watching={set.SpectatorSlots}, rules={set.GameRules}");
        RenderRoomMembers();
        // A sample room has no session behind it, and the panel would take its window away.
        if (InDemoRoom) RefreshRoomView();
        else RenderRoomPanel();
        // The rules decide what the automatic entry sends, and the kind whether it is anybody's choice.
        RefreshRoomLanCard();
        TellRoomLanEntry();
    }

    /// <summary>"Gorgo changed the room to Casual · 4 players. It no longer counts for ELO. Mark ready
    /// again." The last part only for a player who had said he was.</summary>
    internal static string RoomChangeText(string host, bool kind, string kindText, string rulesName,
        bool wasCompetitive, bool competitive, bool wasReady)
    {
        var parts = new List<string>
        {
            kind ? Strings.Format("RoomSetChanged", host, kindText) : Strings.Format("RoomChatRules", rulesName.TrimEnd('.')),
        };
        if (competitive != wasCompetitive) parts.Add(Strings.Get(competitive ? "RoomSetCountsNow" : "RoomSetCountsNoMore"));
        if (wasReady) parts.Add(Strings.Get("RoomSetReadyYou"));
        return string.Join(" ", parts);
    }

    /// <summary>Whether the host may change this room now: before the countdown, and never a room
    /// somebody else decided (a tournament's or a quick match).</summary>
    private bool CanChangeRoom()
        => RoomViewerIsHost() && _roomResult == null && !InTournamentRoom && !QuickSearchAlone && !_currentLobbyMatchmaking;

    /// <summary>The button beside the name: the room's settings where the server lets them change, and
    /// only while nobody has started; the pencil that renames, as before, everywhere else.</summary>
    private void RefreshRoomChangeButton(LobbyWindow w)
    {
        var may = CanChangeRoom();
        var settings = may && RoomEdits && CurrentRoomStage() == RoomStage.Room;
        w.RoomSettingsButton.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        w.RenameRoomButton.Visibility = may && !RoomEdits ? Visibility.Visible : Visibility.Collapsed;
        if (settings) _roomSettingsDialog?.PeopleChanged();
        else _roomSettingsDialog?.Withdraw();
    }

    private CreateLobbyDialog? _roomSettingsDialog;

    private void OpenRoomSettings()
    {
        if (_lobbyWindow == null || _roomSettingsDialog != null) return;
        // The room's mod is installed, or the viewer would not be its host.
        if (NewRoomSettingsDialog() is not { } dialog) return;
        dialog.Owner = _lobbyWindow;
        _roomSettingsDialog = dialog;
        try { dialog.ShowDialog(); }
        finally { _roomSettingsDialog = null; }
    }

    /// <summary>Its own method so a test builds the window the host gets.</summary>
    private CreateLobbyDialog? NewRoomSettingsDialog()
    {
        if (_session is not { } session || !CanChangeRoom() || ModRegistry.Find(_currentLobbyModId ?? "") is not { } mod) return null;
        var before = CurrentRoomSettings();
        return new CreateLobbyDialog(session, new[] { mod }, mod, _ => Task.FromResult(""), BuildCopyInfo, _ => Task.CompletedTask,
            config: _config,
            friends: _social != null || InDemoRoom || before.Access == RoomAccess.Friends,
            edit: new RoomSettingsSession(before, PeopleInRoom,
                room => RoomKindText(room.Competitive, room.Kind, room.PlayingSeats, room.SpectatorSlots),
                SaveRoomSettingsAsync));
    }

    private RoomSettingsPeople PeopleInRoom()
    {
        var players = RoomPlayers().ToList();
        // A launcher from before this would go on showing the old room.
        var old = _roomMembers.Values.Where(m => !m.RoomEdit && !IsRoomViewer(m.UserId)).Select(m => m.UserId).ToList();
        return new RoomSettingsPeople(players.Count, _roomMembers.Count - players.Count,
            players.Count(p => p.Team == 1), players.Count(p => p.Team == 2), old.Count == 0 ? null : OldLaunchersText(old));
    }

    private RoomSettingsState CurrentRoomSettings()
    {
        var hasPassword = _demoRoomSample is { } sample && !_roomShapeStated ? sample.Password
            : TryGetCurrentLobbyHasPassword(out var has) && has;
        return new RoomSettingsState(_roomTitle, _currentLobbyIsCompetitive ? CurrentRoomFormat() : RoomFormat.Casual,
            RoomPlayingSeats(), _currentLobbySpectatorSlots, _currentLobbyGameRules,
            _currentLobbyFriendsOnly ? RoomAccess.Friends : hasPassword ? RoomAccess.Password : RoomAccess.Everyone);
    }

    /// <summary>
    /// A refusal of <c>room_settings</c>, in words, for the window that asked. False when no window
    /// waits: the same codes answer other things then.
    /// </summary>
    private bool HandleRoomSettingsError(string code, JsonElement json)
    {
        if (_roomSettingsWait is not { Task.IsCompleted: false } waiting) return false;
        var details = json.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Object ? d : default;
        int Num(string name) => details.ValueKind == JsonValueKind.Object && details.TryGetProperty(name, out var v)
                                 && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        string? why = code switch
        {
            "settings_too_fast" => Strings.Get("RoomSetErrTooFast"),
            "room_fixed" => Strings.Get("RoomSetErrFixed"),
            "game_in_progress" => Strings.Get("RoomSetErrStarted"),
            "forbidden" => Strings.Get("MpTeamErrForbidden"),
            "room_too_small" => Strings.Format("RoomSetTooSmall", Num("have"), Num("need")),
            "members_need_update" => OldLaunchersText(IdsOf(details)),
            "bad_title" => Strings.Get("MpRenameFailed"),
            "internal" => Strings.Get("RoomSetErrNoAnswer"),
            _ => null,
        };
        if (why == null) return false;
        waiting.TrySetResult(why);
        return true;

        static List<string> IdsOf(JsonElement e)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("user_ids", out var ids) && ids.ValueKind == JsonValueKind.Array
                ? ids.EnumerateArray().Select(i => i.GetString() ?? "").Where(i => i.Length > 0).ToList() : new();
    }

    private string OldLaunchersText(IReadOnlyList<string> userIds)
        => Strings.Format(userIds.Count == 1 ? "RoomSetOldLauncher" : "RoomSetOldLauncherPl",
            NameList.Join(userIds.Select(id => NameOfMember(id)).ToList()));

    /// <summary>Sends the change and waits for the server's word: null when it was kept, or why not.</summary>
    private async Task<string?> SaveRoomSettingsAsync(RoomSettingsRequest request)
    {
        if (InDemoRoom)
        {
            TakeRoomSettings(DemoSettings(request));
            return null;
        }
        if (_session?.RoomSocket is not { } socket) return Strings.Get("RoomSetErrNoAnswer");
        var wait = _roomSettingsWait = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await socket.SendRoomSettingsAsync(request);
            var first = await Task.WhenAny(wait.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            return first == wait.Task ? await wait.Task : Strings.Get("RoomSetErrNoAnswer");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"MultiplayerTab.SaveRoomSettings: {ex.Message}");
            return Strings.Get("RoomSetErrNoAnswer");
        }
        finally
        {
            if (ReferenceEquals(_roomSettingsWait, wait)) _roomSettingsWait = null;
        }
    }

    /// <summary>What the server would answer, for a sample room.</summary>
    private WsRoomSettings DemoSettings(RoomSettingsRequest r)
    {
        var changed = new List<string>();
        void Say(bool said, string name) { if (said) changed.Add(name); }
        Say(r.Title != null, "title");
        Say(r.MaxPlayers != null, "max_players");
        Say(r.SpectatorSlots != null, "spectator_slots");
        Say(r.Competitive != null, "competitive");
        Say(r.GameRules != null, "game_rules");
        Say(r.FriendsOnly != null, "friends_only");
        Say(r.Password != null, "password");
        var competitive = r.Competitive ?? _currentLobbyIsCompetitive;
        var seats = (r.MaxPlayers ?? _currentLobbyMaxPlayers) - (r.SpectatorSlots ?? _currentLobbySpectatorSlots);
        var keep = competitive && RoomPlayers().Count(p => p.Team == 1) <= seats / 2 && RoomPlayers().Count(p => p.Team == 2) <= seats / 2;
        if (r.Title != null) _roomTitle = r.Title;
        return new WsRoomSettings
        {
            Title = r.Title ?? _roomTitle,
            MaxPlayers = r.MaxPlayers ?? _currentLobbyMaxPlayers,
            SpectatorSlots = r.SpectatorSlots ?? _currentLobbySpectatorSlots,
            Competitive = competitive,
            GameRules = competitive ? LanAutoStartArgs.Standard : r.GameRules ?? _currentLobbyGameRules,
            FriendsOnly = r.FriendsOnly ?? _currentLobbyFriendsOnly,
            IsPrivate = r.Password == null ? _currentLobbyIsPrivate == true : r.Password.Length > 0,
            Changed = changed,
            ReadyCleared = changed.Any(c => c is "max_players" or "spectator_slots" or "competitive" or "game_rules"),
            Teams = RoomPlayers().ToDictionary(p => p.UserId, p => keep || r.MaxPlayers == null ? p.Team : null),
            By = RoomViewerId,
        };
    }
}
