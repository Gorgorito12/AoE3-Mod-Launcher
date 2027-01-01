using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// From playing to observing and back without leaving the room, and asking the host for a seat when
/// there is none (design 172, B). Until 2027-01-01 whoever wanted the other role had to leave and come
/// back in, if the room still had a seat of that kind.
///
/// <para>As with the teams, the server does it and the room is drawn as it says: what is pressed only
/// locks the row until the answer comes. None of it is shown by a server that did not say
/// <c>room_roles</c>.</para>
/// </summary>
public partial class MultiplayerTab
{
    private bool _roomServerRoles;

    /// <summary>Something was pressed and the server has not answered yet.</summary>
    private bool _roleAsked;
    private bool _roleFromKeyboard;
    private int _roleTurn;

    /// <summary>When the viewer's own question runs out; null while there is none.</summary>
    private DateTime? _watchAskUntil;

    /// <summary>How the viewer's last question ended, "declined" or "expired": the row says it.</summary>
    private string? _watchAnswer;

    /// <summary>Who asks the viewer, the host, for a seat: the oldest first, one on screen.</summary>
    private readonly List<(string UserId, DateTime Until)> _watchRequests = new();
    private DateTime _watchAnsweredAt;
    private string? _watchRequestSeen;

    /// <summary>The figure of the question on screen, rewritten each second where it stands.</summary>
    private (TextBlock Figure, DateTime Until)? _watchClock;
    private DispatcherTimer? _watchTimer;

    /// <summary>As long as the server keeps a question (<c>WATCH_TTL_MS</c>).</summary>
    private static readonly TimeSpan WatchAskLasts = TimeSpan.FromSeconds(30);

    /// <summary>The next question comes up where the last one was answered: a double click must not
    /// answer both.</summary>
    private static readonly TimeSpan WatchAnswerRest = TimeSpan.FromMilliseconds(700);

    internal const string SeatButtonId = "RoomSeat:";
    internal const string WatchRequestTag = "RoomWatchRequest";

    private RoomSeats SeatsNow() => new(
        Roles: _roomServerRoles,
        Fixed: InTournamentRoom || _roomTournament != null || QuickSearchAlone || _currentLobbyMatchmaking,
        Open: CurrentRoomStage() == RoomStage.Room && _roomResult == null,
        Host: RoomViewerIsHost(),
        Watches: RoomViewerWatches(),
        PlayingSeats: RoomPlayingSeats(), Playing: RoomPlayerCount(),
        WatchSeats: _currentLobbySpectatorSlots, Watching: _roomMembers.Values.Count(IsObserver));

    /// <summary>Nothing of one room's questions may reach the next one, nor outlive the connection: the
    /// server ends them when the socket goes.</summary>
    private void ResetRoomRoles()
    {
        _roleAsked = false;
        _watchAskUntil = null;
        _watchAnswer = null;
        _watchRequests.Clear();
        _watchRequestSeen = null;
        _watchClock = null;
        _watchTimer?.Stop();
        _watchTimer = null;
    }

    // ------------------------------------------------------------------ what the server says

    /// <summary>Somebody plays now, or observes. Also the answer to the viewer's own press.</summary>
    private void HandleMemberRole(JsonElement json)
    {
        if (TextOf(json, "user_id") is not { Length: > 0 } id || TextOf(json, "role") is not { } role) return;
        TakeRole(id, role, json.TryGetProperty("team", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : null);
    }

    private void TakeRole(string userId, string role, int? team)
    {
        if (!_roomMembers.TryGetValue(userId, out var m)) return;
        var mine = IsRoomViewer(userId);
        var watched = IsObserver(m);
        m.Role = role;
        m.Team = team is 1 or 2 ? team : null;
        if (m.Ready)
        {
            _readyEpoch++;
            NoteReadyTaken(userId);
            m.Ready = false;
        }
        if (mine)
        {
            _roleAsked = false;
            _watchAskUntil = null;
            _watchAnswer = null;
        }
        if (IsObserver(m) != watched)
        {
            ForgetSwapWith(userId);
            LightRows(userId);
            AppendChatSystem(Strings.Format(IsObserver(m) ? "RoomChatNowWatches" : "RoomChatNowPlays", MemberName(m)));
        }
        FollowTeamDraft();
        RenderRoomMembers();
        // The rest of the window speaks to whoever plays, or to whoever observes.
        if (InDemoRoom) RefreshRoomView();
        else RenderRoomPanel();
        if (mine)
        {
            RefreshRoomLanCard();
            TellRoomLanEntry();
            KeepRoleFocus();
        }
        // The one who was missing may be the one who stopped playing.
        MaybeAutoStartOnAllReady();
    }

    /// <summary>Somebody asks the host for a seat to observe.</summary>
    private void HandleWatchRequested(JsonElement json)
    {
        if (TextOf(json, "from") is not { Length: > 0 } from) return;
        _watchRequests.RemoveAll(r => r.UserId == from);
        _watchRequests.Add((from, DateTime.UtcNow + WatchAskLasts));
        RenderRoomMembers();
        FlashRoomIfAway();
    }

    /// <summary>How a question goes: to whoever asked, and to the host that it is over.</summary>
    private void HandleWatchState(JsonElement json)
    {
        if (TextOf(json, "from") is not { Length: > 0 } from) return;
        var state = TextOf(json, "state");
        if (IsRoomViewer(from))
        {
            _roleAsked = false;
            _watchAskUntil = state == "waiting" ? DateTime.UtcNow + WatchAskLasts : null;
            _watchAnswer = state is "declined" or "expired" ? state : null;
            if (_watchAnswer != null) FlashRoomIfAway();
        }
        else _watchRequests.RemoveAll(r => r.UserId == from);
        RenderRoomMembers();
        if (IsRoomViewer(from)) KeepRoleFocus();
    }

    /// <summary>What was pressed is off while the server answers and something else when it has: the
    /// keyboard goes to what took its place, unless it has gone somewhere else meanwhile.</summary>
    private void KeepRoleFocus()
    {
        if (!_roleFromKeyboard) return;
        _roleFromKeyboard = false;
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;
        FocusRoomControl("RoomWatch");
        FocusRoomControl(SeatButtonId);
    }

    /// <summary>A refusal of a role or of a seat, said in the chat as the teams' are. The codes it shares
    /// with them are its own only while something pressed here waits for an answer.</summary>
    private bool HandleRoleError(string code, JsonElement json)
    {
        var text = code switch
        {
            "room_fixed" => Strings.Get("RoomRoleErrFixed"),
            "host_plays" => Strings.Get("RoomRoleErrHost"),
            "no_watch_seat" => Strings.Get("RoomRoleErrNoWatch"),
            "no_play_seat" => Strings.Get("RoomRoleErrNoPlay"),
            "watch_seat_free" => Strings.Get("RoomRoleErrFree"),
            "watch_full" => Strings.Get("RoomRoleErrWatchFull"),
            "room_full_size" => Strings.Get("RoomRoleErrFullSize"),
            "members_need_update" => OldLaunchersText(UserIdsIn(json)),
            "watch_needs_update" => Strings.Format("RoomRoleErrHostOld", NameOfMember(_roomHostUserId)),
            "watch_wait" => Strings.Format("RoomRoleErrWait", DetailNumber(json, "retry_after")),
            "game_in_progress" when _roleAsked => Strings.Get("RoomRoleErrStarted"),
            "team_full" when _roleAsked => Strings.Get("MpTeamErrTeamFull"),
            // Whoever asked left while the host was saying yes: the chat already said so.
            "not_in_room" when !_teamSaving => "",
            _ => null,
        };
        if (text == null) return false;
        _roleAsked = false;
        if (text.Length > 0) AppendChatSystem(text);
        RenderRoomMembers();
        return true;
    }

    private static JsonElement DetailsOf(JsonElement json)
        => json.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Object ? d : default;

    private static int DetailNumber(JsonElement json, string name)
        => DetailsOf(json) is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty(name, out var v)
           && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    private static List<string> UserIdsIn(JsonElement json)
        => DetailsOf(json) is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("user_ids", out var ids) && ids.ValueKind == JsonValueKind.Array
            ? ids.EnumerateArray().Select(i => i.GetString() ?? "").Where(i => i.Length > 0).ToList() : new();

    // ------------------------------------------------------------------ what is pressed

    private async Task TakeRoomSeatAsync(bool watch, int? team = null)
    {
        if (_roleAsked || RoomViewerId is not { } me) return;
        if (InDemoRoom)
        {
            TakeRole(me, watch ? "spectator" : "player", team);
            return;
        }
        await AskRoleAsync(s => s.SendSetRoleAsync(watch ? "spectator" : "player", team), "set_role");
    }

    private async Task AskForWatchSeatAsync()
    {
        if (_roleAsked) return;
        if (InDemoRoom)
        {
            _watchAnswer = null;
            _watchAskUntil = DateTime.UtcNow + WatchAskLasts;
            RenderRoomMembers();
            return;
        }
        await AskRoleAsync(s => s.SendAskWatchAsync(), "ask_watch");
    }

    /// <summary>The row is off until the server answers, or until it plainly will not.</summary>
    private async Task AskRoleAsync(Func<LobbyWebSocket, Task> send, string what)
    {
        _roleAsked = true;
        _roleFromKeyboard = System.Windows.Input.Keyboard.FocusedElement is Button;
        var turn = ++_roleTurn;
        RenderRoomMembers();
        await SendRoomMoveAsync(send, what);
        await Task.Delay(TimeSpan.FromSeconds(8));
        if (turn != _roleTurn || !_roleAsked) return;
        _roleAsked = false;
        AppendChatSystem(Strings.Get("RoomSetErrNoAnswer"), ChatSeverity.Warning);
        RenderRoomMembers();
    }

    private async Task WithdrawWatchAskAsync()
    {
        _watchAskUntil = null;
        RenderRoomMembers();
        if (!InDemoRoom) await SendRoomMoveAsync(s => s.SendWatchCancelAsync(), "watch_cancel");
    }

    private async Task AnswerWatchAskAsync(string userId, bool accept)
    {
        // It goes at once: a second press must not answer it twice, nor answer the next one.
        if (_watchRequests.RemoveAll(r => r.UserId == userId) == 0) return;
        _watchAnsweredAt = DateTime.UtcNow;
        RenderRoomMembers();
        if (_watchRequests.Count > 0)
            _ = Task.Delay(WatchAnswerRest).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(RenderRoomMembers)), TaskScheduler.Default);
        if (InDemoRoom)
        {
            if (!accept) return;
            _currentLobbyMaxPlayers++;
            _currentLobbySpectatorSlots++;
            AppendChatSystem(Strings.Format("RoomChatSeatOpened", NameOfMember(_roomHostUserId)));
            TakeRole(userId, "spectator", null);
            return;
        }
        await SendRoomMoveAsync(s => s.SendWatchAnswerAsync(userId, accept), "watch_answer");
    }

    // ------------------------------------------------------------------ the group

    /// <summary>The observers under the players, with how many seats there are, and the one that is free
    /// or the way to ask for it (87k, 172). In a team room two of them stand side by side.</summary>
    private void AddObserverGroup(Panel host)
    {
        _watchClock = null;
        var room = SeatsNow();
        if (!RoomSeatRule.ShowsGroup(room)) return;
        var observers = _roomMembers.Values.Where(IsObserver).ToList();
        var seats = Math.Max(_currentLobbySpectatorSlots, observers.Count);
        host.Children.Add(BuildRosterGroupHead(Strings.Get("RoomObservers"), ObserverSeatsText(observers.Count, seats),
            Strings.Get("RoomObserverTip"), null));
        // Which team to pick in the game, under the name of whoever it is for.
        var pick = room.Watches ? BuildPickNotice(RoomShowsTeams() && TeamsCompact) : null;
        if (RoomShowsTeams() && observers.Count == 2)
        {
            host.Children.Add(TwoColumns(TeamsCompact ? 16 : 24, BuildMemberRow(observers[0]), BuildMemberRow(observers[1])));
            if (pick != null) host.Children.Add(pick);
        }
        else
            foreach (var m in observers)
            {
                host.Children.Add(BuildMemberRow(m));
                if (pick != null && IsRoomViewer(m.UserId)) host.Children.Add(pick);
            }

        if (BuildWatchRequest(room) is { } request) host.Children.Add(request);
        else if (BuildWatchRow(room) is { } row) host.Children.Add(row);
        // Nobody asked and there is nowhere to observe from: whoever can change that is told where.
        else if (seats == 0 && room.Host && room.Open && RoomEdits && CanChangeRoom())
        {
            var where = TeamText(Strings.Format("RoomWatchNobody", Strings.Get("RoomSetTitleBar")), "SetBodySize", "#A8BCD2");
            where.TextWrapping = TextWrapping.Wrap;
            where.Margin = new Thickness(0, 4, 0, 4);
            host.Children.Add(where);
        }
        KeepWatchClock();
    }

    internal static string ObserverSeatsText(int observers, int seats)
        => seats == 0 ? Strings.Get("RoomObserverNoSeats")
            : Strings.Format(seats == 1 ? "RoomObserverSeat" : "RoomObserverSeats", observers, seats);

    private FrameworkElement? BuildWatchRow(RoomSeats room)
    {
        var hostName = NameOfMember(_roomHostUserId);
        var row = RoomSeatRule.RowFor(room);
        if (row is RoomWatchRow.AskNone or RoomWatchRow.AskTaken && _watchAskUntil is { } until)
        {
            var wait = SeatWords(Strings.Format("RoomWatchAsked", hostName), Strings.Get("RoomWatchAskedWait"));
            var figure = WatchFigure("SetBodySize", until);
            figure.Margin = new Thickness(7, 0, 0, 0);
            ((WrapPanel)wait.Children[1]).Children.Add(figure);
            return SeatBox(wait, SeatAction("RoomWatchWithdraw", primary: false, () => _ = WithdrawWatchAskAsync()));
        }
        switch (row)
        {
            case RoomWatchRow.Free:
                return BuildSeatButton(EyeMark(16, "#A8CBF8", 2), Strings.Get("RoomWatchFree"), LeavesMyPlace(), Strings.Get("RoomWatchTake"),
                    "watch", () => _ = TakeRoomSeatAsync(watch: true));
            case RoomWatchRow.FreeQuiet:
                return RosterRow(SeatDisc(null), TeamText(Strings.Get("RoomWatchFree"), "RoomGroupSize", "#A8BCD2"), null, gap: 12);
            case RoomWatchRow.AskNone or RoomWatchRow.AskTaken:
                var (title, under) = _watchAnswer switch
                {
                    "declined" => (Strings.Format("RoomWatchDeclined", hostName), Strings.Get("RoomWatchAgain")),
                    "expired" => (Strings.Format("RoomWatchExpired", hostName), Strings.Get("RoomWatchAgain")),
                    _ when row == RoomWatchRow.AskTaken => (Strings.Get("RoomWatchTaken"), Strings.Format("RoomWatchTakenHost", hostName)),
                    _ => (Strings.Get("RoomWatchNone"), Strings.Format("RoomWatchNoneHost", hostName)),
                };
                return SeatBox(SeatWords(title, under),
                    SeatAction("RoomWatchAsk", primary: true, () => _ = AskForWatchSeatAsync()));
            default:
                return null;
        }
    }

    private string LeavesMyPlace()
        => RoomShowsTeams() && RoomViewerId is { } me && _roomMembers.TryGetValue(me, out var self) && self.Team is { } team
            ? Strings.Format("RoomWatchLeavesTeam", team) : Strings.Get("RoomWatchLeavesSeat");

    /// <summary>The place somebody observing may take: in a team, with whom they would play.</summary>
    private FrameworkElement? BuildPlaySeat(int? team = null, IReadOnlyList<RoomMemberEntry>? mates = null)
    {
        if (!RoomSeatRule.MayPlay(SeatsNow())) return null;
        return team == null
            ? BuildSeatButton(PlusMark(), Strings.Get("RoomPlayFree"), Strings.Get("RoomPlayFreeSub"), Strings.Get("RoomPlayTake"),
                "play", () => _ = TakeRoomSeatAsync(watch: false))
            : BuildSeatButton(PlusMark(), Strings.Get("RoomPlayFreeTeam"),
                mates is { Count: > 0 } ? Strings.Format("RoomPlayWith", NameList.Join(mates.Select(MemberName).ToList())) : Strings.Get("RoomFreeTeam"),
                Strings.Get("RoomPlayTake"), "play" + team, () => _ = TakeRoomSeatAsync(watch: false, team));
    }

    /// <summary>The oldest question, inside the group it is about. Blue, like whatever else the room asks
    /// of the viewer.</summary>
    private FrameworkElement? BuildWatchRequest(RoomSeats room)
    {
        if (!room.Host || !room.Open || _watchRequests.Count == 0) return null;
        var (userId, until) = _watchRequests[0];
        if (!_roomMembers.TryGetValue(userId, out var m)) return null;
        var name = MemberName(m);

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = TeamText(Strings.Format("RoomWatchWants", name), "FontSizeBody", "#FFFFFF", strong: true);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(title, System.Windows.Automation.AutomationLiveSetting.Assertive);
        words.Children.Add(title);
        words.Children.Add(new TextBlock
        {
            Text = RoomShowsTeams() && m.Team is { } team ? Strings.Format("RoomWatchWantsTeam", team) : Strings.Get("RoomWatchWantsSeat"),
            Margin = new Thickness(0, 3, 0, 0),
            FontSize = (double)Application.Current.FindResource("DialogBodySize"),
            Foreground = Solid("#DCE7F5"),
            TextWrapping = TextWrapping.Wrap,
        });

        var (face, _) = BuildTeamFace(m);
        face.VerticalAlignment = VerticalAlignment.Center;
        face.Margin = new Thickness(0, 0, 12, 0);
        var figure = WatchFigure("DialogBodySize", until);
        figure.Margin = new Thickness(12, 0, 0, 0);
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(face);
        top.Children.Add(WithColumn(words, 1));
        top.Children.Add(WithColumn(figure, 2));

        var no = Named(TeamButton(Strings.Get("RoomSwapNo"), "RoomSmallButton", 34, 13, "SetBodySize"), "RoomWatchNo");
        no.Click += (_, _) => _ = AnswerWatchAskAsync(userId, accept: false);
        var yes = Named(TeamButton(Strings.Get("RoomSwapAccept"), "RoomBlueButton", 34, 14, "SetBodySize"), "RoomWatchYes");
        yes.Margin = new Thickness(8, 0, 0, 0);
        yes.Click += (_, _) => _ = AnswerWatchAskAsync(userId, accept: true);
        no.IsEnabled = yes.IsEnabled = DateTime.UtcNow - _watchAnsweredAt >= WatchAnswerRest;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
            Children = { no, yes },
        };

        var box = new Border
        {
            Child = new StackPanel { Children = { top, buttons } },
            Tag = WatchRequestTag,
            Margin = new Thickness(0, 6, 0, 8),
            Padding = new Thickness(14, 13, 14, 14),
            CornerRadius = new CornerRadius(11),
            Background = Solid("#9E1C4679"),
            BorderBrush = Solid("#995AA2F5"),
            BorderThickness = new Thickness(1),
        };
        // It may come up below what the column shows. Once: after that the scroll is the host's. Counted
        // when it happens, because a second repaint can throw this box away before it is on screen.
        if (_watchRequestSeen != userId)
            box.Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!box.IsVisible || _watchRequestSeen == userId) return;
                _watchRequestSeen = userId;
                box.BringIntoView();
            }), DispatcherPriority.Background);
        return box;
    }

    // ------------------------------------------------------------------ the pieces

    /// <summary>A seat to press: the whole box, not only what looks like the button in it.</summary>
    private FrameworkElement BuildSeatButton(FrameworkElement mark, string title, string under, string word, string id, Action press)
    {
        var take = new Border
        {
            Child = TeamText(word, "SetBodySize", "#FFFFFF", strong: true),
            Height = 32,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(12, 0, 0, 0),
            CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Center,
        };
        take.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("BorderBrush")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1),
        });
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var disc = SeatDisc(mark);
        disc.Margin = new Thickness(0, 0, 12, 0);
        line.Children.Add(disc);
        line.Children.Add(WithColumn(SeatWords(title, under), 1));
        line.Children.Add(WithColumn(take, 2));
        var button = new Button
        {
            Content = line,
            Style = (Style)Application.Current.FindResource("RoomSeatButton"),
            IsEnabled = !_roleAsked,
        };
        button.Click += (_, _) => press();
        return Named(button, SeatButtonId + id, $"{word}: {title}. {under}");
    }

    private static Viewbox PlusMark() => new() { Width = 16, Height = 16, Child = TeamMark("M10,4 v12 M4,10 h12", 20, 1.7, "#A8CBF8") };

    private static Grid SeatDisc(FrameworkElement? mark)
    {
        var disc = new Grid { Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Center };
        disc.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Stroke = Solid(mark == null ? "#80A8BCD2" : "#99A8BCD2"), StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 3, 2 },
        });
        if (mark != null) disc.Children.Add(mark);
        return disc;
    }

    private static StackPanel SeatWords(string title, string under)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = TeamText(title, "RoomGroupSize", "#FFFFFF", strong: true);
        name.TextWrapping = TextWrapping.Wrap;
        words.Children.Add(name);
        var says = TeamText(under, "SetBodySize", "#C3D2E5");
        says.TextWrapping = TextWrapping.Wrap;
        words.Children.Add(new WrapPanel { Margin = new Thickness(0, 2, 0, 0), Children = { says } });
        return words;
    }

    private Button SeatAction(string wordKey, bool primary, Action press)
    {
        var button = TeamButton(Strings.Get(wordKey), primary ? "RoomBlueButton" : "RoomSmallButton", 32, primary ? 14 : 13, "SetBodySize");
        button.IsEnabled = !_roleAsked;
        button.Margin = new Thickness(12, 0, 0, 0);
        button.Click += (_, _) => press();
        return Named(button, wordKey);
    }

    private static Border SeatBox(FrameworkElement words, Button action)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(words);
        line.Children.Add(WithColumn(action, 1));
        return new Border
        {
            Child = line,
            MinHeight = 56,
            Margin = new Thickness(0, 6, 0, 8),
            Padding = new Thickness(12, 6, 10, 6),
            CornerRadius = new CornerRadius(10),
            Background = Solid("#0AFFFFFF"),
            BorderBrush = Solid("#1AFFFFFF"),
            BorderThickness = new Thickness(1),
        };
    }

    // ------------------------------------------------------------------ the time a question has left

    private TextBlock WatchFigure(string sizeKey, DateTime until)
    {
        var figure = TeamText(WatchTimeLeft(until, DateTime.UtcNow), sizeKey, "#8CBCF5", strong: true, mono: true);
        _watchClock = (figure, until);
        return figure;
    }

    /// <summary>"0:27". It stays at zero until the server says that the question ended.</summary>
    internal static string WatchTimeLeft(DateTime until, DateTime now)
    {
        var left = Math.Max(0, (int)Math.Ceiling((until - now).TotalSeconds));
        return $"{left / 60}:{left % 60:00}";
    }

    private void KeepWatchClock()
    {
        if (_watchClock == null)
        {
            _watchTimer?.Stop();
            _watchTimer = null;
            return;
        }
        if (_watchTimer != null) return;
        _watchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _watchTimer.Tick += (_, _) =>
        {
            if (_lobbyWindow == null || _watchClock is not { } clock)
            {
                _watchTimer?.Stop();
                _watchTimer = null;
                return;
            }
            clock.Figure.Text = WatchTimeLeft(clock.Until, DateTime.UtcNow);
            // A sample room has nobody to say that it ended.
            if (InDemoRoom && DateTime.UtcNow >= clock.Until && _watchAskUntil != null)
            {
                _watchAskUntil = null;
                _watchAnswer = "expired";
                RenderRoomMembers();
            }
        };
        _watchTimer.Start();
    }
}
