using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Moving players between the two teams (design 162, B and C): "Swap" beside somebody of the other
/// team, "Edit teams" (the panel turns into an editor and everything is saved at once) and "Shuffle
/// teams".
///
/// <para>The server does all of it. The room is never drawn as this launcher expects it to end up,
/// only as the server says it is: a refused change must not leave teams on screen nobody has. That
/// is also why the chances of the teams being put together are asked for (<c>preview_teams</c>) and
/// never worked out here.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>What the host is putting together; null while nobody edits.</summary>
    private TeamDraft? _teamDraft;

    /// <summary>The line-up last asked about, and the server's answer to it.</summary>
    private string? _teamPreviewKey;
    private (int Team1, int Team2)? _teamPreviewOdds;

    /// <summary>A save on its way: "Save" is off until the server answers.</summary>
    private bool _teamSaving;
    private int _teamSaveTurn;

    /// <summary>Whoever the viewer asked, until it ends one way or another.</summary>
    private string? _swapAskedOf;

    /// <summary>Whoever asked the viewer.</summary>
    private string? _swapAskedBy;

    /// <summary>Whoever just said yes, until the viewer has read it.</summary>
    private string? _swapAcceptedBy;

    /// <summary>The last person the viewer pressed "Swap" on, to name them in a refusal.</summary>
    private string? _swapPressed;

    /// <summary>Rows with the light of a move, and until when.</summary>
    private readonly Dictionary<string, DateTime> _rowLitUntil = new(StringComparer.Ordinal);

    /// <summary>The last "shuffled" or "edited" line of the chat: the next one takes its place.</summary>
    private FrameworkElement? _teamChatLine;

    /// <summary>How long a row stays lit in its new place.</summary>
    internal static readonly TimeSpan RowLight = TimeSpan.FromSeconds(1.8);

    private bool SwapPending => _swapAskedOf != null || _swapAskedBy != null;

    /// <summary>A room for show, with no server behind: what is pressed is drawn at once.</summary>
    private bool InDemoRoom => _demoRoomWindow != null && ReferenceEquals(_lobbyWindow, _demoRoomWindow);

    /// <summary>Nothing of one room's moves may reach the next one.</summary>
    private void ResetRoomMoves()
    {
        CloseTeamEditor();
        _swapAskedOf = _swapAskedBy = _swapAcceptedBy = _swapPressed = null;
        _rowLitUntil.Clear();
        _teamChatLine = null;
        _roomChange = null;
        _roomShapeStated = false;
        _roomServerEdits = false;
        _roomServerRoles = false;
        ResetRoomRoles();
        _myReadyTaken = _anyReadyTaken = default;
        _roomSettingsWait?.TrySetResult(Strings.Get("RoomSetErrNoAnswer"));
    }

    /// <summary>Whoever leaves takes with him what was being asked of him, or what he was asking.</summary>
    private void ForgetSwapWith(string userId)
    {
        if (_swapAskedOf == userId) _swapAskedOf = null;
        if (_swapAskedBy == userId) _swapAskedBy = null;
        if (_swapAcceptedBy == userId) _swapAcceptedBy = null;
    }

    /// <summary>Escape leaves the editor. False when there is none open, so the key goes on its way.</summary>
    private bool CancelTeamEditorFromKeyboard()
    {
        if (_teamDraft == null) return false;
        LeaveTeamEditor();
        return true;
    }

    // ------------------------------------------------------------------ swapping places

    private RoomSwapOffer SwapOfferFor(RoomMemberEntry m)
    {
        int? mine = RoomViewerId is { } me && _roomMembers.TryGetValue(me, out var self) ? self.Team : null;
        return RoomSwapRule.For(RoomEdits,
            open: CurrentRoomStage() == RoomStage.Room && _teamDraft == null,
            _roomTeamsLocked, IsRoomViewerHost(), mine, m.Team,
            onTheirTeam: RoomPlayers().Count(p => p.Team == m.Team),
            teamSize: StartGate.TeamSize(RoomPlayingSeats()),
            SwapPending, theyCanAnswer: m.RoomEdit);
    }

    private Button BuildSwapButton(RoomMemberEntry m, RoomSwapOffer offer, bool compact)
    {
        // The small window has no room for the host's word beside "Remove"; a guest has no "Remove".
        var iconOnly = compact && offer == RoomSwapOffer.Swap;
        var button = TeamButton(iconOnly ? null : Strings.Get("RoomSwap"), "RoomSmallButton", compact ? 24 : 26,
            iconOnly ? 0 : 10, "SetControlSize", TeamMark(SwapMark, 14, 1.5, null));
        if (iconOnly) button.Width = 30;
        var says = Strings.Format(offer switch
        {
            RoomSwapOffer.Swap => "RoomSwapTip",
            RoomSwapOffer.Ask => "RoomSwapAskTip",
            _ => "RoomSwapOldTip",
        }, MemberName(m));
        button.ToolTip = TooltipHelper.Wrap(says);
        button.IsEnabled = offer != RoomSwapOffer.NeedsUpdate;
        ToolTipService.SetShowOnDisabled(button, true);
        button.Click += (_, _) => _ = SwapWithAsync(m.UserId);
        return Named(button, "RoomSwap:" + m.UserId, says);
    }

    /// <summary>The host's click moves both at once; anybody else's asks. It is one frame: the
    /// server knows which of the two it is.</summary>
    private async Task SwapWithAsync(string userId)
    {
        _swapPressed = userId;
        if (InDemoRoom)
        {
            if (IsRoomViewerHost()) DemoSwap(RoomViewerId!, userId);
            else { _swapAskedOf = userId; _swapAcceptedBy = null; RenderRoomMembers(); }
            return;
        }
        await SendRoomMoveAsync(s => s.SendSwapTeamsAsync(userId), "swap_teams");
    }

    private async Task AnswerSwapAsync(bool accept)
    {
        if (_swapAskedBy is not { } from) return;
        // The question goes at once: a second press must not answer the next one.
        _swapAskedBy = null;
        RenderRoomMembers();
        if (InDemoRoom)
        {
            if (accept) DemoSwap(from, RoomViewerId!);
            return;
        }
        await SendRoomMoveAsync(s => s.SendSwapAnswerAsync(from, accept), "swap_answer");
    }

    private async Task CancelSwapAsync()
    {
        _swapAskedOf = null;
        RenderRoomMembers();
        if (!InDemoRoom) await SendRoomMoveAsync(s => s.SendSwapCancelAsync(), "swap_cancel");
    }

    private async Task SendRoomMoveAsync(Func<LobbyWebSocket, Task> send, string what)
    {
        if (_session?.RoomSocket is not { } socket) return;
        try { await send(socket); }
        catch (Exception ex) { DiagnosticLog.Write($"MultiplayerTab.{what}: {ex.Message}"); }
    }

    private static string? TextOf(JsonElement json, string name)
        => json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private string NameOfMember(string? userId)
        => userId != null && _roomMembers.TryGetValue(userId, out var m) ? MemberName(m) : userId ?? "?";

    /// <summary>Somebody asks the viewer to swap.</summary>
    private void HandleSwapRequested(JsonElement json)
    {
        if (TextOf(json, "from") is not { Length: > 0 } from) return;
        _swapAskedBy = from;
        _swapAcceptedBy = null;
        RenderRoomMembers();
        FlashRoomIfAway();
    }

    /// <summary>How a request is going, said to whoever asked; and to whoever was asked, only that it
    /// is over when he did not end it himself.</summary>
    private void HandleSwapState(JsonElement json)
    {
        var state = TextOf(json, "state");
        if (TextOf(json, "from") is { } from)
        {
            if (string.Equals(from, _swapAskedBy, StringComparison.Ordinal))
            {
                _swapAskedBy = null;
                RenderRoomMembers();
            }
            return;
        }
        if (TextOf(json, "to") is not { Length: > 0 } to) return;
        if (state == "waiting")
        {
            _swapAskedOf = to;
            _swapAcceptedBy = null;
            RenderRoomMembers();
            return;
        }
        _swapAskedOf = null;
        switch (state)
        {
            case "accepted":
                _swapAcceptedBy = to;
                FlashRoomIfAway();
                break;
            case "declined":
                AppendChatSystem(Strings.Format("RoomSwapDeclined", NameOfMember(to)));
                break;
            case "expired":
                AppendChatSystem(Strings.Format("RoomSwapExpired", NameOfMember(to)));
                break;
        }
        RenderRoomMembers();
    }

    private void FlashRoomIfAway()
    {
        if (_lobbyWindow is { IsActive: false } away && !SuppressLobbyShow) WindowFlash.UntilForeground(away);
    }

    // ------------------------------------------------------------------ several at once

    /// <summary>Whether the host may rearrange the teams at this moment.</summary>
    private bool CanEditTeams()
        => RoomEdits && RoomShowsTeams() && !_roomTeamsLocked && IsRoomViewerHost()
           && CurrentRoomStage() == RoomStage.Room;

    private IEnumerable<KeyValuePair<string, int?>> TeamsOnScreen()
        => RoomPlayers().Select(p => new KeyValuePair<string, int?>(p.UserId, p.Team));

    private void OpenTeamEditor()
    {
        if (!CanEditTeams()) return;
        _teamDraft = new TeamDraft(TeamsOnScreen(), StartGate.TeamSize(RoomPlayingSeats()));
        _teamPreviewKey = null;
        _teamPreviewOdds = null;
        _teamSaving = false;
        RenderRoomMembers();
        FocusRoomControl("RoomMove:");
    }

    /// <summary>Forgets what was being put together. Whoever calls it draws the room.</summary>
    private void CloseTeamEditor()
    {
        _teamDraft = null;
        _teamPreviewKey = null;
        _teamPreviewOdds = null;
        _teamSaving = false;
    }

    private void LeaveTeamEditor()
    {
        CloseTeamEditor();
        RenderRoomMembers();
        FocusRoomControl("RoomEditTeams");
    }

    /// <summary>
    /// The room changed under the draft: somebody came in, left or was moved, or it is no longer a
    /// room to rearrange. Called before every drawing that follows such a frame.
    /// </summary>
    private void FollowTeamDraft()
    {
        if (_teamDraft is not { } draft) return;
        if (!CanEditTeams())
        {
            CloseTeamEditor();
            return;
        }
        draft.Follow(TeamsOnScreen(), StartGate.TeamSize(RoomPlayingSeats()));
        AskTeamPreview();
    }

    private void ChangeDraft(Action<TeamDraft> change)
    {
        if (_teamDraft is not { } draft || _teamSaving) return;
        change(draft);
        AskTeamPreview();
        RenderRoomMembers();
    }

    /// <summary>Asks how the teams would do, once per line-up and only when both are whole.</summary>
    private void AskTeamPreview()
    {
        if (_teamDraft is not { Note: TeamDraftNote.Complete } draft) return;
        var key = draft.Key;
        if (string.Equals(key, _teamPreviewKey, StringComparison.Ordinal)) return;
        _teamPreviewKey = key;
        _teamPreviewOdds = null;
        if (InDemoRoom) _teamPreviewOdds = WinOddsView.ForTeams(RoomDemoData.OddsOf(draft.Teams));
        else _ = SendRoomMoveAsync(s => s.SendPreviewTeamsAsync(draft.Teams), "preview_teams");
    }

    private void HandleTeamsPreview(JsonElement json)
    {
        var answer = JsonSerializer.Deserialize<WsTeamsSet>(json.GetRawText());
        // A late answer is about teams the host has already changed again.
        if (answer == null || _teamDraft is not { } draft || TeamDraft.KeyOf(answer.Teams) != draft.Key) return;
        _teamPreviewOdds = WinOddsView.ForTeams(new RoomOdds { Teams = answer.Odds });
        RenderRoomMembers();
    }

    private async Task SaveTeamsAsync()
    {
        if (_teamDraft is not { CanSave: true } draft || _teamSaving) return;
        if (InDemoRoom)
        {
            DemoTeams(draft.Teams, "edit");
            return;
        }
        _teamSaving = true;
        var turn = ++_teamSaveTurn;
        RenderRoomMembers();
        await SendRoomMoveAsync(s => s.SendSetTeamsAsync(draft.Teams), "set_teams");
        await Task.Delay(TimeSpan.FromSeconds(8));
        if (turn == _teamSaveTurn && _teamSaving) TeamSaveFailed(Strings.Get("RoomSetErrNoAnswer"));
    }

    /// <summary>The save did not go through: the draft stays as it was, to try again.</summary>
    private void TeamSaveFailed(string why)
    {
        _teamSaving = false;
        AppendChatSystem(why, ChatSeverity.Warning);
        RenderRoomMembers();
    }

    private async Task ShuffleTeamsAsync()
    {
        if (InDemoRoom)
        {
            DemoTeams(RoomDemoData.Shuffled(RoomPlayers().Select(p => p.UserId).ToList()), "shuffle");
            return;
        }
        await SendRoomMoveAsync(s => s.SendShuffleTeamsAsync(), "shuffle_teams");
    }

    /// <summary>
    /// The teams changed at once: a shuffle, the host's save or a swap. The players were moved
    /// already by the <c>member_team</c> frames before it; what this one adds is why, and how even
    /// they came out.
    /// </summary>
    private void HandleTeamsSet(JsonElement json)
    {
        if (JsonSerializer.Deserialize<WsTeamsSet>(json.GetRawText()) is { } set) TakeTeams(set);
    }

    private void TakeTeams(WsTeamsSet set)
    {
        foreach (var (id, team) in set.Teams)
            if (_roomMembers.TryGetValue(id, out var m)) m.Team = team is 1 or 2 ? team : null;
        if (set.How == "swap") LightRows(set.By, set.With);
        else if (set.Same) LightRows(set.Teams.Keys.ToArray());
        // The host's own save landed, or somebody else rearranged the room under him.
        if (set.How == "edit" && _teamDraft != null && string.Equals(set.By, RoomViewerId, StringComparison.Ordinal)) CloseTeamEditor();
        else FollowTeamDraft();
        SayTeams(set);
        RenderRoomMembers();
        RenderStartButtonGate();
    }

    private void SayTeams(WsTeamsSet set)
    {
        var by = NameOfMember(set.By);
        if (set.How == "swap")
        {
            AppendChatSystem(Strings.Format("RoomChatSwap", by, NameOfMember(set.With)));
            return;
        }
        var odds = WinOddsView.ForTeams(new RoomOdds { Teams = set.Odds });
        var text = TeamsSentence(set.How == "shuffle", set.Same, by, odds);
        if (_teamChatLine is { } before && _lobbyWindow?.ChatLogPanel is { } log) log.Children.Remove(before);
        _teamChatLine = AppendChatRow(DateTime.Now, isSystem: true, null, null, text, ChatSeverity.Info);
    }

    /// <summary>"Gorgo shuffled the teams. They came out even: 53% against 47%." Up to 60 % for the
    /// favourite is even; past it, the best that could be done with these players.</summary>
    internal static string TeamsSentence(bool shuffled, bool same, string by, (int Team1, int Team2)? odds)
    {
        if (odds is not { } o)
            return Strings.Format(!shuffled ? "RoomChatEdit" : same ? "RoomChatShuffleSameShort" : "RoomChatShuffle", by);
        var key = !shuffled ? "RoomChatEditOdds"
            : same ? "RoomChatShuffleSame"
            : Math.Max(o.Team1, o.Team2) <= 60 ? "RoomChatShuffleEven" : "RoomChatShuffleBest";
        return Strings.Format(key, by, o.Team1, o.Team2);
    }

    // ------------------------------------------------------------------ the light of a move

    private void LightRows(params string?[] userIds)
    {
        var until = DateTime.UtcNow + RowLight;
        foreach (var id in userIds)
            if (id != null) _rowLitUntil[id] = until;
    }

    /// <summary>The blue behind a row: while one of the two waits for the other's answer, or just
    /// after he moved. Null for any other row, and for a move when animations are off.</summary>
    private FrameworkElement? BuildRowLight(string userId)
    {
        var waiting = userId == _swapAskedOf || userId == _swapAskedBy;
        var left = _rowLitUntil.TryGetValue(userId, out var until) ? until - DateTime.UtcNow : TimeSpan.Zero;
        if (!waiting && (left <= TimeSpan.Zero || !RankBadge.AnimationsEnabled)) return null;
        var light = new Border
        {
            Background = Solid("#332F7FE0"),
            Margin = new Thickness(-8, 0, -8, 0),
            CornerRadius = new CornerRadius(4),
            IsHitTestVisible = false,
        };
        if (!waiting)
            light.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(.35)) { BeginTime = left });
        return light;
    }

    // ------------------------------------------------------------------ the line under the teams

    /// <summary>
    /// The blue line: whatever is being asked of the viewer, or what just changed for him. One at a
    /// time, the question first. It takes the place of the notice about the game's teams.
    /// </summary>
    private FrameworkElement? BuildTeamBar(bool compact)
    {
        var bar = TeamBarNow(compact);
        var says = bar == null ? null : string.Join("|", _swapAskedBy, _swapAskedOf, _roomChange, _swapAcceptedBy);
        // Under a list that scrolls it could start below what is seen, and it is what the player has to
        // read. Once: after that the scroll is his.
        if (bar != null && says != _teamBarSeen)
            bar.Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(bar.BringIntoView), System.Windows.Threading.DispatcherPriority.Background);
        _teamBarSeen = says;
        return bar;
    }

    private string? _teamBarSeen;

    private FrameworkElement? TeamBarNow(bool compact)
    {
        if (_swapAskedBy is { } from)
        {
            var mine = RoomViewerId is { } me && _roomMembers.TryGetValue(me, out var self) ? self.Team : null;
            return TeamBar(Strings.Format("RoomSwapWants", NameOfMember(from), 3 - (mine ?? 1)), compact,
                BarButton("RoomSwapAccept", primary: true, "RoomSwapYes", () => _ = AnswerSwapAsync(true)),
                BarButton("RoomSwapNo", primary: false, "RoomSwapNo", () => _ = AnswerSwapAsync(false)));
        }
        if (_swapAskedOf is { } to)
            return TeamBar(Strings.Format("RoomSwapAsked", NameOfMember(to)), compact,
                BarButton("RoomEditCancel", primary: false, "RoomSwapCancel", () => _ = CancelSwapAsync()));
        if (_roomChange is { } change)
            return TeamBar(change, compact, BarButton("RoomSetGotIt", primary: false, "RoomChangeGotIt", () =>
            {
                _roomChange = null;
                RenderRoomMembers();
            }));
        if (_swapAcceptedBy is { } yes && CurrentRoomStage() == RoomStage.Room
            && RoomViewerId is { } viewer && _roomMembers.TryGetValue(viewer, out var moved) && moved.Team is { } team)
            return TeamBar(Strings.Format("RoomSwapAccepted", NameOfMember(yes), team), compact,
                BarButton("RoomSetGotIt", primary: false, "RoomSwapGotIt", () =>
                {
                    _swapAcceptedBy = null;
                    RenderRoomMembers();
                }));
        return null;
    }

    private static Button BarButton(string wordKey, bool primary, string id, Action press)
    {
        var button = TeamButton(Strings.Get(wordKey), primary ? "RoomBlueButton" : "RoomSmallButton", 28,
            primary ? 13 : 12, "SetBodySize");
        button.Click += (_, _) => press();
        return Named(button, id);
    }

    internal const string TeamBarTag = "RoomTeamBar";
    internal const string TeamNoticeTag = "RoomTeamNotice";

    private static Border TeamBar(string text, bool compact, params Button[] buttons)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(BarWords(text, "#E4EEFB"));
        foreach (var button in buttons)
        {
            button.Margin = new Thickness(8, 0, 0, 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(WithColumn(button, grid.ColumnDefinitions.Count - 1));
        }
        return BarFrame(grid, TeamBarTag, "#292F7FE0", "#7382AFFF", new Thickness(14, 3, 4, 3), compact ? 6 : 10);
    }

    private static TextBlock BarWords(string text, string hex)
    {
        var words = TeamText(text, "SetBodySize", hex, strong: true);
        words.TextWrapping = TextWrapping.Wrap;
        words.TextTrimming = TextTrimming.None;
        System.Windows.Automation.AutomationProperties.SetLiveSetting(words, System.Windows.Automation.AutomationLiveSetting.Polite);
        return words;
    }

    private static Border BarFrame(UIElement child, string tag, string fill, string rim, Thickness padding, double above) => new()
    {
        Child = child,
        Tag = tag,
        MinHeight = 36,
        Margin = new Thickness(0, above, 0, 0),
        Padding = padding,
        CornerRadius = new CornerRadius(11),
        Background = Solid(fill),
        BorderBrush = Solid(rim),
        BorderThickness = new Thickness(1),
    };

    /// <summary>
    /// What will happen to the teams INSIDE the game (design 162, D): green when everybody's game
    /// takes its place by itself, amber with the names of whoever has to pick it. Only once both
    /// teams are whole: before that nobody knows what to tell whom.
    /// </summary>
    private FrameworkElement? BuildTeamNotice(IReadOnlyList<RoomMemberEntry> players, int seats, bool compact)
    {
        if (CurrentRoomStage() is not (RoomStage.Room or RoomStage.InGame or RoomStage.GameClosed) || _roomResult != null) return null;
        if (seats <= 0 || players.Count(p => p.Team == 1) != seats || players.Count(p => p.Team == 2) != seats) return null;
        var notice = NoticeOf(players);
        var good = notice.Good;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        FrameworkElement mark = good
            ? new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M9,1 L3,9 H7 L5,15 L12,6 H8 Z"),
                Stretch = Stretch.Uniform, Width = 8, Height = 11, Fill = Solid("#7FE0A8"),
            }
            : new TextBlock
            {
                Text = "i", FontWeight = FontWeights.Bold, Foreground = Solid("#E6B455"),
                FontSize = (double)Application.Current.FindResource("DialogBodySize"),
            };
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, 10, 0);
        grid.Children.Add(mark);
        grid.Children.Add(WithColumn(BarWords(NoticeText(notice), good ? "#BFEBD1" : "#F0DCAE"), 1));
        return BarFrame(grid, TeamNoticeTag, good ? "#144FD68A" : "#14E6B455", good ? "#474FD68A" : "#4DE6B455",
            new Thickness(14, 7, 14, 7), compact ? 6 : 8);
    }

    internal const string PickNoticeTag = "RoomPickNotice";

    /// <summary>
    /// Which team this viewer picks in the game, said while there is time to read it: until 2027-01-01 it
    /// only came up in the chat once the countdown was running. Null when nobody observes, when there is
    /// nothing to pick, and while the countdown's card says it bigger. It goes with the people it is for: a
    /// player reads it under the players, and somebody who observes under their own row (the maintainer,
    /// 2027-01-01: between the two groups nobody could tell whom it spoke to).
    /// </summary>
    private FrameworkElement? BuildPickNotice(bool compact)
    {
        if (_roomResult != null || CurrentRoomStage() == RoomStage.Countdown && TeamCountdownSides() != null) return null;
        var watches = RoomViewerWatches();
        if (TeamToPickWithObservers() is not { } team) return null;
        // A ranked team match takes no "either": without a team there, the room does not even start.
        if (team == 0 && _currentLobbyIsCompetitive) return null;
        var several = !watches && _roomMembers.Values.Count(IsObserver) > 1;
        var words = watches ? Strings.Format("RoomPickWatcher", team)
            : team == 0 ? Strings.Get(several ? "RoomPickPlayerAnyPl" : "RoomPickPlayerAny")
            : Strings.Format(several ? "RoomPickPlayerPl" : "RoomPickPlayer", team);
        if (!watches && RoomShowsTeams()) words += " " + Strings.Get("RoomPickCounts");
        var line = BarWords(words, "#F0DCAE");
        line.FontWeight = FontWeights.Normal;
        return BarFrame(line, PickNoticeTag, "#14E6B455", "#4DE6B455", new Thickness(12, 7, 12, 7), compact ? 6 : 8);
    }

    /// <param name="frozen">The teams of the match that is starting, which are the ones that count then.</param>
    private RoomTeamNotice NoticeOf(IEnumerable<RoomMemberEntry> players, IReadOnlyDictionary<string, int>? frozen = null)
    {
        int? TeamOf(RoomMemberEntry p) => frozen == null ? p.Team : frozen.TryGetValue(p.UserId, out var t) ? t : null;
        return RoomTeamNotice.For(players.Where(p => TeamOf(p) is 1 or 2)
            .Select(p => new RoomTeamNotice.Player(MemberName(p), IsRoomViewer(p.UserId), TeamOf(p)!.Value, GamePutsOnTeam(p))).ToList());
    }

    internal static string NoticeText(RoomTeamNotice notice) => notice.Kind switch
    {
        RoomTeamNoticeKind.Everyone => Strings.Get("RoomDllEveryone"),
        RoomTeamNoticeKind.Me => Strings.Format("RoomDllMe", notice.Team, PlaysWith(notice)),
        RoomTeamNoticeKind.One => Strings.Format("RoomDllOne", notice.Names[0], notice.Team, PlaysWith(notice)),
        _ => Strings.Format("RoomDllSeveral", NameList.Join(notice.Names)),
    };

    /// <summary>"with Lautaro", "with you" or "with Lautaro and you": a name says better than a number which
    /// team is meant.</summary>
    private static string PlaysWith(RoomTeamNotice notice) => (notice.Mates.Count > 0, notice.WithViewer) switch
    {
        (true, true) => Strings.Format("RoomWithNamesAndYou", string.Join(", ", notice.Mates)),
        (true, false) => Strings.Format("RoomWithNames", NameList.Join(notice.Mates)),
        (false, true) => Strings.Get("RoomWithYou"),
        _ => Strings.Get("RoomWithTeam"),
    };

    // ------------------------------------------------------------------ the editor

    internal const string TeamEditorTag = "RoomTeamEditor";

    private FrameworkElement BuildTeamEditor(TeamDraft draft, bool compact)
    {
        var players = RoomPlayers().ToList();
        var gap = compact ? 16 : 24;
        var stack = new StackPanel();
        stack.Children.Add(TwoColumns(gap, Column(1), Column(2)));

        var without = players.Where(p => draft.TeamOf(p.UserId) == null).ToList();
        if (without.Count > 0)
        {
            var head = TeamText(Strings.Get("RoomTeamNone"), "DialogBodySize", "#DCE7F5", strong: true);
            head.Margin = new Thickness(0, 10, 0, 0);
            stack.Children.Add(head);
            for (var i = 0; i < without.Count; i += 2)
                stack.Children.Add(TwoColumns(gap, Loose(without[i]), i + 1 < without.Count ? Loose(without[i + 1]) : new Border()));
        }

        var over = draft.OverTeam != 0;
        stack.Children.Add(BarFrame(BarWords(DraftSentence(draft), over ? "#FFE3BC" : "#E4EEFB"), TeamBarTag,
            over ? "#1FF5BD76" : "#292F7FE0", over ? "#80F5BD76" : "#7382AFFF", new Thickness(14, 7, 14, 7), 10));
        return new Border { Child = stack, Tag = TeamEditorTag };

        FrameworkElement Column(int team)
        {
            var on = players.Where(p => draft.TeamOf(p.UserId) == team).ToList();
            var column = new StackPanel();
            var head = new Grid { MinHeight = 26 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(TeamStripe(team));
            head.Children.Add(WithColumn(TeamText(Strings.Format("RoomTeamName", team), "DialogBodySize", "#DCE7F5", strong: true), 1));
            head.Children.Add(WithColumn(TeamText(Strings.Format("RoomEditCount", on.Count, draft.TeamSize), "SetBodySize",
                on.Count > draft.TeamSize ? "#F5BD76" : "#A8BCD2", strong: true), 2));
            column.Children.Add(head);
            foreach (var m in on) column.Children.Add(Mover(m, team));
            for (var free = on.Count; free < draft.TeamSize; free++) column.Children.Add(Missing());
            return column;
        }

        FrameworkElement Mover(RoomMemberEntry m, int team)
        {
            var says = Strings.Format("RoomEditMoveTip", MemberName(m), 3 - team);
            var line = EditorLine(m);
            var arrow = TeamMark(CrossMark, 16, 1.8, "#8CBCF5");
            arrow.Margin = new Thickness(11, 0, 0, 0);
            if (team == 2)
            {
                arrow.RenderTransformOrigin = new Point(.5, .5);
                arrow.RenderTransform = new ScaleTransform(-1, 1);
            }
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(WithColumn(arrow, line.ColumnDefinitions.Count - 1));
            var button = new Button
            {
                Content = line,
                Style = (Style)Application.Current.FindResource("RoomMovePlayer"),
                Tag = draft.Moved(m.UserId) ? "moved" : null,
                Margin = new Thickness(0, 6, 0, 0),
                ToolTip = TooltipHelper.Wrap(says),
            };
            button.Click += (_, _) => ChangeDraft(d => d.Cross(m.UserId));
            return Named(button, "RoomMove:" + m.UserId, says);
        }

        FrameworkElement Loose(RoomMemberEntry m)
        {
            var line = EditorLine(m);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var team in new[] { 1, 2 })
            {
                var says = Strings.Format("RoomEditPutTip", MemberName(m), team);
                var pick = new Button
                {
                    Content = team.ToString(),
                    Style = (Style)Application.Current.FindResource("MpTeamPick"),
                    Margin = new Thickness(team == 2 ? 2 : 0, 0, 0, 0),
                    ToolTip = TooltipHelper.Wrap(says),
                };
                var chosen = team;
                pick.Click += (_, _) => ChangeDraft(d => d.Move(m.UserId, chosen));
                row.Children.Add(Named(pick, $"RoomPut{team}:{m.UserId}", says));
            }
            var tray = PickerTray(row);
            tray.Margin = new Thickness(11, 0, 0, 0);
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(WithColumn(tray, line.ColumnDefinitions.Count - 1));
            return new Border
            {
                Child = line,
                Height = 44,
                Margin = new Thickness(0, 6, 0, 0),
                Padding = new Thickness(8, 0, 10, 0),
                CornerRadius = new CornerRadius(9),
                Background = Solid("#0EFFFFFF"),
                BorderBrush = Solid("#1AFFFFFF"),
                BorderThickness = new Thickness(1),
            };
        }

        static FrameworkElement Missing()
        {
            var box = new Grid { Height = 44, Margin = new Thickness(0, 6, 0, 0) };
            box.Children.Add(new System.Windows.Shapes.Rectangle
            {
                RadiusX = 9, RadiusY = 9,
                Stroke = Solid("#5CA8BCD2"), StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 4, 3 },
            });
            var words = TeamText(Strings.Get("RoomEditMissing"), "SetBodySize", "#A8BCD2");
            words.HorizontalAlignment = HorizontalAlignment.Center;
            box.Children.Add(words);
            return box;
        }
    }

    /// <summary>Face, name with who this is, and the rating: the line of a player being moved.</summary>
    private Grid EditorLine(RoomMemberEntry m)
    {
        var (face, _) = BuildTeamFace(m);
        // The whole plate moves the player: the face opens no profile and the badge no guide here.
        face.IsHitTestVisible = false;
        face.Margin = new Thickness(0, 0, 11, 0);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(face);
        line.Children.Add(WithColumn(NameWithTags(MemberName(m),
            MemberTags(IsRoomViewer(m.UserId), isHost: false), "#A8BCD2"), 1));
        var rating = TeamRowDetail(m, bare: true, out _);
        rating.SetResourceReference(TextBlock.FontSizeProperty, "SetBodySize");
        rating.Margin = new Thickness(8, 0, 0, 0);
        line.Children.Add(WithColumn(rating, 2));
        return line;
    }

    /// <summary>What the line under the two teams says of the draft.</summary>
    private string DraftSentence(TeamDraft draft) => draft.Note switch
    {
        TeamDraftNote.PlaceEverybody => Strings.Get("RoomEditPlace"),
        TeamDraftNote.TooMany => draft.OverBy == 1
            ? Strings.Format("RoomEditOverOne", draft.OverTeam, 3 - draft.OverTeam)
            : Strings.Format("RoomEditOver", draft.OverTeam, draft.OverBy, 3 - draft.OverTeam),
        TeamDraftNote.StillWithout => draft.WithoutTeam == 1
            ? Strings.Get("RoomEditWithoutOne") : Strings.Format("RoomEditWithout", draft.WithoutTeam),
        TeamDraftNote.Complete when _teamPreviewOdds is { } o => Strings.Format("RoomEditPreview", o.Team1, o.Team2),
        TeamDraftNote.Complete or TeamDraftNote.Ready => Strings.Get("RoomEditReady"),
        _ => Strings.Get("RoomEditClick"),
    };

    // ------------------------------------------------------------------ the head of the panel

    /// <summary>
    /// The line over the teams: what the panel is, how many are in, whether this player's game goes
    /// in by itself, his connection, and what the host may do with the teams.
    /// </summary>
    private void RefreshTeamHead(LobbyWindow w)
    {
        var teams = RoomShowsTeams();
        var compact = TeamsCompact;
        var editing = teams && _teamDraft != null;
        w.RoomPlayersHead.MinHeight = teams ? 34 : 0;
        w.RoomPlayersHead.Margin = new Thickness(0, 0, 0, teams ? compact ? 4 : 8 : 0);
        w.PlayersListHeader.Text = Strings.Get(editing ? "RoomEditTitle" : teams ? "RoomPanelTeams" : "RoomPanelPlayers");
        w.RoomPlayersCount.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        RefreshLanPill(w);

        var tools = w.RoomTeamTools;
        tools.Children.Clear();
        void Add(Button button)
        {
            button.Margin = new Thickness(tools.Children.Count == 0 ? 10 : 8, 0, 0, 0);
            tools.Children.Add(button);
        }
        if (_teamDraft is { } draft && editing)
        {
            var cancel = TeamButton(Strings.Get("RoomEditCancel"), "RoomSmallButton", 32, 13, "DialogBodySize");
            cancel.Click += (_, _) => LeaveTeamEditor();
            Add(Named(cancel, "RoomEditCancel"));
            var save = TeamButton(Strings.Get("RoomEditSave"), "RoomBlueButton", 32, 17, "DialogBodySize");
            save.IsEnabled = draft.CanSave && !_teamSaving;
            save.Click += (_, _) => _ = SaveTeamsAsync();
            Add(Named(save, "RoomEditSave"));
        }
        else if (teams && CanEditTeams())
        {
            var inside = RoomPlayers().Count();
            var missing = Math.Max(0, RoomPlayingSeats() - inside);
            var size = compact ? "SetBodySize" : "DialogBodySize";
            var (height, pad) = compact ? (32, 10) : (34, 12);
            if (inside > 1)
            {
                var edit = TeamButton(Strings.Get("RoomEditTeams"), "RoomToolButton", height, pad, size, TeamMark(EditMark, 14, 1.5, "#8CBCF5"), 7);
                edit.ToolTip = TooltipHelper.Wrap(Strings.Get("RoomEditTeamsTip"));
                edit.Click += (_, _) => OpenTeamEditor();
                Add(Named(edit, "RoomEditTeams"));
            }
            var word = missing > 0
                ? Strings.Format(compact ? "RoomShuffleMissingShort" : "RoomShuffleMissing", missing)
                : Strings.Get(compact ? "RoomShuffleShort" : "RoomShuffle");
            var shuffle = TeamButton(word, "RoomToolButton", height, pad, size, TeamMark(ShuffleMark, 16, 1.6, "#8CBCF5"), 7);
            shuffle.ToolTip = TooltipHelper.Wrap(Strings.Get("RoomShuffleTip"));
            shuffle.IsEnabled = missing == 0;
            shuffle.Click += (_, _) => _ = ShuffleTeamsAsync();
            Add(Named(shuffle, "RoomShuffleTeams"));
        }
        tools.Visibility = tools.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshMyPing(w);
    }

    /// <summary>The viewer's connection: in words where there is width for them, and not at all while
    /// the head is the editor's.</summary>
    private void RefreshMyPing(LobbyWindow w)
    {
        var teams = RoomShowsTeams();
        FillMyPing(w.RoomMyPingText, _teamDraft != null ? null : _myPingShown,
            teams && (TeamsCompact || IsRoomViewerHost()) ? "RmPingMs" : "RmMyPing");
    }

    private double? _myPingShown;

    // ------------------------------------------------------------------ the keyboard

    /// <summary>
    /// Every frame of the room builds its rows again, and the one with the keyboard goes with them.
    /// The control that takes its place, found by the same name, gets the keyboard back: a player
    /// moved with Enter keeps it on the other side too.
    /// </summary>
    private void KeepingRoomFocus(Action draw)
    {
        var panel = _lobbyWindow?.RoomPlayersPanel;
        var id = panel != null && Keyboard.FocusedElement is FrameworkElement f && panel.IsAncestorOf(f)
            ? System.Windows.Automation.AutomationProperties.GetAutomationId(f) : "";
        draw();
        if (id.Length > 0) FocusRoomControl(id);
    }

    /// <summary>Gives the keyboard to the first control of the players' panel whose name starts so.</summary>
    private void FocusRoomControl(string idStart)
    {
        if (_lobbyWindow?.RoomPlayersPanel is not { } panel || !panel.IsVisible) return;
        Find(panel)?.Focus();

        UIElement? Find(DependencyObject at)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            {
                var child = VisualTreeHelper.GetChild(at, i);
                if (child is UIElement { Focusable: true, IsEnabled: true } e
                    && System.Windows.Automation.AutomationProperties.GetAutomationId(e).StartsWith(idStart, StringComparison.Ordinal)) return e;
                if (Find(child) is { } found) return found;
            }
            return null;
        }
    }

    // ------------------------------------------------------------------ a sample room

    private void DemoSwap(string one, string other)
    {
        var teams = TeamsOnScreen().ToDictionary(p => p.Key, p => p.Value);
        (teams[one], teams[other]) = (teams[other], teams[one]);
        TakeDemoTeams(new WsTeamsSet { Teams = teams, By = one, With = other, How = "swap" });
    }

    private void DemoTeams(IReadOnlyDictionary<string, int?> teams, string how)
        => TakeDemoTeams(new WsTeamsSet
        {
            Teams = teams.ToDictionary(p => p.Key, p => p.Value),
            By = RoomViewerId,
            How = how,
            Same = how == "shuffle" && TeamDraft.KeyOf(teams) == TeamDraft.KeyOf(TeamsOnScreen()),
        });

    private void TakeDemoTeams(WsTeamsSet set)
    {
        _roomOdds = RoomDemoData.OddsOf(set.Teams);
        _roomStake = RoomDemoData.StakeOf(set.Teams, RoomViewerId);
        set.Odds = _roomOdds?.Teams;
        TakeTeams(set);
    }
}
