using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Teams chosen in the room (design handoff 55h). In a room of 4 or 6 seats each player picks
/// Team 1 or Team 2 — the host may move anybody — and the roster becomes two columns with the
/// players who have not picked in a NO TEAM box under them. A competitive room also shows the
/// SERVER's odds, the warning that the game's teams must match, and why Start is still locked.
///
/// <para>The server decides every part of it: who may move whom (<c>forbidden</c>,
/// <c>team_full</c>), when a competitive room may start (<c>start_*</c>, in the same order as
/// <see cref="StartGate"/>), and the odds (Glicko). The launcher only draws them and sends
/// <c>set_team</c> / <c>move_player</c>.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The <c>Tag</c>s of the team panel's parts, so the tests find them.</summary>
    internal const string TeamColumnTag = "RoomTeamColumn";
    internal const string NoTeamBoxTag = "RoomNoTeamBox";
    internal const string SidesLockedTag = "RoomSidesLocked";

    /// <summary>
    /// The playing seats, or 0 when the capacity is not known yet. The observers' seats come off,
    /// as on the server (<c>playingSeatsOf</c>): a room of four with two watching seats is a 1v1, and
    /// counting them made the roster show a free seat nobody could play in.
    /// </summary>
    private int RoomPlayingSeats()
        => TryGetCurrentLobbyMaxPlayers(out var max) ? Math.Max(0, max - Math.Max(0, _currentLobbySpectatorSlots)) : 0;

    /// <summary>Whether the viewer is in the room to watch, not to play.</summary>
    private bool RoomViewerWatches()
        => RoomViewerId is { } me && _roomMembers.TryGetValue(me, out var m) && IsObserver(m);

    /// <summary>Whether the match of this room is one we watch, not one of ours.</summary>
    private bool WatchesALiveMatch()
        => RoomMatchState.IsOnlyWatching(RoomViewerWatches(), _roomMatchLive, ResultContext() != null);

    /// <summary>
    /// The match we were watching is over, and its room with it. There is no result of ours to wait for:
    /// until 2026-12-31 the observer was left before "Working out the result…" for ever or, with the game
    /// already closed, in a dead room that offered to reopen it.
    ///
    /// <para>The game is let go before the room is: leaving a room closes the game that was opened for it,
    /// and the observer may still be reading the final score.</para>
    /// </summary>
    private void EndWatching(string why)
    {
        ExitInGamePhase();
        _session?.DropClosedLobby($"the match we were watching is over ({why})");
        CloseLobbyWindow();
        _activityFetchedUtc = DateTime.MinValue;
        _matchesStale = true;
        _ = MpAlertOverlay.NoticeAsync(
            TabRootGrid, Strings.Get("MpWatchOverTitle"), Strings.Get("MpWatchOverBody"), Strings.Get("MpAlertOk"));
        _ = RefreshRoomsListAsync();
    }

    private static bool IsObserver(RoomMemberEntry m) => string.Equals(m.Role, "spectator", StringComparison.Ordinal);

    /// <summary>Whether this room has teams: 4 or 6 seats, casual or competitive.</summary>
    internal bool RoomHasTeams() => StartGate.HasTeams(RoomPlayingSeats());

    /// <summary>Whether the roster is drawn by teams. Only a competitive room: there the sides decide
    /// the result, while a casual room of four is four people (design 87a).</summary>
    internal bool RoomShowsTeams() => RoomHasTeams() && _currentLobbyIsCompetitive && _roomTournament == null;

    /// <summary>The room's players, spectators left out — a spectator has no team and no seat.</summary>
    private IEnumerable<RoomMemberEntry> RoomPlayers()
        => _roomMembers.Values.Where(m => !IsObserver(m));

    private static string MemberName(RoomMemberEntry m)
        => string.IsNullOrEmpty(m.Login) ? m.UserId : m.Login;

    /// <summary>
    /// Why a competitive room may not start yet, in the server's order. Casual rooms never block.
    /// The server checks again when Start is pressed; this is the explanation, not the guard.
    /// </summary>
    internal StartGate.Verdict CurrentStartGate()
        => StartGate.Evaluate(
            _currentLobbyIsCompetitive,
            RoomPlayingSeats(),
            RoomPlayers().Select(m => new StartGate.Player(m.UserId, MemberName(m), m.Team)).ToList());

    /// <summary>Whether the host's Start may be pressed: the gate is open, or the match already
    /// started and Start reads "reopen the game".</summary>
    private bool StartGateAllows() => _roomMatchLive || CurrentStartGate().CanStart;

    /// <summary>The sentence under the teams: why Start is locked, or — in a team room — that
    /// everything is ready. Null when there is nothing to say.</summary>
    internal string? StartGateText(StartGate.Verdict verdict)
    {
        // Searching alone, the waiting box already says what is missing, and why it is fine.
        if (QuickSearchAlone) return null;
        string Blocked(string detail) => Strings.Get("MpStartBlockedPrefix") + " " + detail;
        return verdict.Reason switch
        {
            StartGate.Reason.MissingPlayers => Blocked(Strings.Format("MpStartBlockedPlayers", verdict.Have, verdict.Need)),
            StartGate.Reason.PlayerWithoutTeam => Blocked(Strings.Format(
                verdict.WithoutTeam!.Count == 1 ? "MpStartBlockedNoTeam" : "MpStartBlockedNoTeamPl",
                NameList.Join(verdict.WithoutTeam!))),
            StartGate.Reason.UnevenTeams => Blocked(Strings.Format("MpStartBlockedUneven", verdict.Team1, verdict.Team2)),
            _ => RoomHasTeams() && _currentLobbyIsCompetitive ? Strings.Get("MpStartReady") : null,
        };
    }

    // ------------------------------------------------------------------ the panel

    /// <summary>Whether this room takes the controls of design 162: the server said <c>room_edit</c>.
    /// Without it the host keeps the 1 | 2 of design 55h beside every player.</summary>
    private bool RoomEdits => _roomServerEdits || (_demoRoomSample?.Edits ?? false);

    private bool _roomServerEdits;

    /// <summary>The window is small: two lines per player instead of three.</summary>
    private bool TeamsCompact => _lobbyWindow?.TeamCompact == true;

    /// <summary>
    /// The players of a team room (design 162, A): Team 1 and Team 2 side by side, whoever has no team
    /// under them, and then ONE line, either what the teams will do inside the game or whatever is
    /// being asked of the viewer. The chance of winning is in the header's card, with the points. While
    /// the host moves players the whole panel is his editor. Observers keep their own rows.
    /// </summary>
    private void RenderTeamPanel(Panel host)
    {
        var compact = TeamsCompact;
        if (_teamDraft is { } draft)
        {
            host.Children.Add(BuildTeamEditor(draft, compact));
            AddObserverGroup(host);
            return;
        }

        var players = RoomPlayers().ToList();
        var seats = StartGate.TeamSize(RoomPlayingSeats());
        host.Children.Add(TwoColumns(compact ? 16 : 24,
            BuildTeamColumn(1, players.Where(p => p.Team == 1).ToList(), seats, compact),
            BuildTeamColumn(2, players.Where(p => p.Team == 2).ToList(), seats, compact)));

        var without = players.Where(p => p.Team is not (1 or 2)).ToList();
        if (without.Count > 0) host.Children.Add(BuildNoTeamBox(without, compact));

        // A tournament room: each team IS an entrant of the bracket, seated by the server.
        if (_roomTeamsLocked)
        {
            host.Children.Add(new TextBlock
            {
                Text = Strings.Get("MpTeamSidesLockedNote"),
                Tag = SidesLockedTag,
                Margin = new Thickness(0, 8, 0, 0),
                FontSize = (double)Application.Current.FindResource("MpMetaSize"),
                Foreground = (Brush)Application.Current.FindResource("MpRankMutedText"),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        if (BuildTeamBar(compact) is { } bar) host.Children.Add(bar);
        // With somebody observing, everybody picks their team by hand: one line says it, never both.
        else if ((!SomebodyObserves() ? BuildTeamNotice(players, seats, compact) : RoomViewerWatches() ? null : BuildPickNotice(compact)) is { } notice)
            host.Children.Add(notice);

        AddObserverGroup(host);
    }

    /// <summary>Two halves of the same width with a gap between them.</summary>
    private static Grid TwoColumns(double gap, FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(left);
        grid.Children.Add(WithColumn(right, 2));
        return grid;
    }

    /// <summary>The stripe that says whose colour this is: Team 1 blue, Team 2 red, nobody's grey.</summary>
    private static Border TeamStripe(int team) => new()
    {
        Width = 3,
        Height = 14,
        CornerRadius = new CornerRadius(2),
        Margin = new Thickness(0, 0, 9, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Background = team switch
        {
            1 => (Brush)Application.Current.FindResource("MpTeam1"),
            2 => (Brush)Application.Current.FindResource("MpTeam2"),
            _ => Solid("#61779A"),
        },
    };

    private static TextBlock TeamText(string text, string sizeKey, string hex, bool strong = false, bool mono = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = (double)Application.Current.FindResource(sizeKey),
            Foreground = Solid(hex),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (strong) tb.FontWeight = FontWeights.SemiBold;
        if (mono) tb.FontFamily = (FontFamily)Application.Current.FindResource("MonoFont");
        return tb;
    }

    /// <summary>A drawn mark with round ends: the design's own strokes, never a character.</summary>
    private static System.Windows.Shapes.Path TeamMark(string data, double size, double thickness, string? hex)
    {
        var mark = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Width = size,
            Height = size,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (hex != null) mark.Stroke = Solid(hex);
        else mark.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1),
        });
        return mark;
    }

    private const string SwapMark = "M1.5,4.5 h10 M8.8,1.8 l2.7,2.7 -2.7,2.7 M12.5,9.5 h-10 M5.2,6.8 L2.5,9.5 l2.7,2.7";
    private const string EditMark = "M2.2,2.6 v8.8 M11.8,2.6 v8.8 M4.8,5.3 h4.4 M7.6,3.7 L9.2,5.3 7.6,6.9 M9.2,9.2 h-4.4 M6.4,7.6 l-1.6,1.6 1.6,1.6";
    private const string ShuffleMark = "M1.5,4.2 h2.3 c1.3,0 2.1,0.6 2.8,1.7 l1.9,3 c0.7,1.1 1.5,1.7 2.8,1.7 h3 M1.5,10.6 h2.3 c1,0 1.7,-0.4 2.3,-1.1 M8.6,5.9 c0.6,-1 1.5,-1.7 2.7,-1.7 h3 M12.5,2.1 l2,2.1 -2,2.1 M12.5,8.5 l2,2.1 -2,2.1";
    private const string CrossMark = "M2.5,8 h11 M9,3.5 L13.5,8 9,12.5";

    /// <summary>A button with a drawn mark before its word, or the mark alone.</summary>
    private static Button TeamButton(string? word, string style, double height, double pad, string sizeKey,
        FrameworkElement? mark = null, double gap = 6)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (mark != null) line.Children.Add(mark);
        if (word != null) line.Children.Add(new TextBlock
        {
            Text = word,
            Margin = new Thickness(mark == null ? 0 : gap, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        return new Button
        {
            Content = line,
            Style = (Style)Application.Current.FindResource(style),
            Height = height,
            MinWidth = 0,
            Padding = new Thickness(pad, 0, pad, 0),
            FontSize = (double)Application.Current.FindResource(sizeKey),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>What a screen reader says of it, and the name the tests and the focus find it by.</summary>
    private static T Named<T>(T element, string id, string? name = null) where T : FrameworkElement
    {
        System.Windows.Automation.AutomationProperties.SetAutomationId(element, id);
        if (name != null) System.Windows.Automation.AutomationProperties.SetName(element, name);
        return element;
    }

    /// <summary>One team: its name and average ELO, "your team" or the way in, the players, and a
    /// row for each seat still free.</summary>
    private FrameworkElement BuildTeamColumn(int team, IReadOnlyList<RoomMemberEntry> members, int seats, bool compact)
    {
        var average = TeamAverage(members);
        // No average while a teammate's rating is withheld from this viewer: beside his partner's
        // visible number, the average gives the hidden one straight back.
        var averageHidden = members.Any(TeamRatingHiddenFromViewer);
        var figure = !averageHidden && average is int a ? Strings.Format(compact ? "RoomTeamAvgShort" : "RoomTeamAvg", a) : null;

        FrameworkElement? right = null;
        if (members.Any(m => IsRoomViewer(m.UserId)))
            right = TeamText(Strings.Get("RoomTeamMine"), "SetControlSize", "#9FD0F5", strong: true);
        else if (CurrentRoomStage() == RoomStage.Room && !_roomTeamsLocked && !SwapPending
                 && RoomViewerId is { } viewer && _roomMembers.ContainsKey(viewer) && !RoomViewerWatches()
                 && members.Count < Math.Max(1, seats))
        {
            var join = TeamButton(Strings.Get("RoomTeamJoin"), "RoomSmallButton", compact ? 22 : 26, compact ? 10 : 12, "SetControlSize");
            join.ToolTip = TooltipHelper.Wrap(Strings.Format("RoomTeamJoinTip", team));
            join.Click += (_, _) => _ = PickTeamAsync(viewer, team);
            right = Named(join, "RoomTeamJoin:" + team, Strings.Format("RoomTeamJoinTip", team));
        }

        var stack = new StackPanel();
        stack.Children.Add(BuildTeamHead(team, Strings.Format("RoomTeamName", team), figure,
            averageHidden ? Strings.Get("MpTeamAvgHiddenPlacementTip") : null, right, compact ? 24 : 28));
        foreach (var m in members) stack.Children.Add(BuildTeamRow(m, compact));
        for (var free = members.Count; free < seats; free++)
            stack.Children.Add((free == members.Count ? BuildPlaySeat(team, members) : null) ?? BuildFreeSeatRow(compact));
        return new Border { Child = stack, Tag = TeamColumnTag };
    }

    private static Grid BuildTeamHead(int team, string name, string? figure, string? figureTip, FrameworkElement? right, double height)
    {
        var head = new Grid { MinHeight = height, Margin = new Thickness(0, 0, 0, 4) };
        for (var i = 0; i < 4; i++)
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        head.Children.Add(TeamStripe(team));
        head.Children.Add(WithColumn(TeamText(name, "DialogBodySize", "#DCE7F5", strong: true), 1));
        if (!string.IsNullOrEmpty(figure))
        {
            var text = TeamText(figure!, "SetControlSize", "#8C9CB1");
            text.Margin = new Thickness(9, 0, 9, 0);
            if (figureTip != null) text.ToolTip = TooltipHelper.Wrap(figureTip);
            head.Children.Add(WithColumn(text, 2));
        }
        if (right != null) head.Children.Add(WithColumn(right, 3));
        return head;
    }

    /// <summary>The players who have not picked a team, one line each and two to a row.</summary>
    private FrameworkElement BuildNoTeamBox(IReadOnlyList<RoomMemberEntry> members, bool compact)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var head = BuildTeamHead(0, Strings.Get("RoomTeamNone"), null, null, null, 24);
        head.Margin = default;
        stack.Children.Add(head);
        for (var i = 0; i < members.Count; i += 2)
            stack.Children.Add(TwoColumns(compact ? 16 : 24, BuildNoTeamRow(members[i], compact),
                i + 1 < members.Count ? BuildNoTeamRow(members[i + 1], compact) : new Border()));
        return new Border { Child = stack, Tag = NoTeamBoxTag };
    }

    /// <summary>The badge the member wears in this room, on the edge of the photo. Every face keeps the
    /// room of a team badge, so the names line up whatever each one wears.</summary>
    private (FrameworkElement Face, Action<FrameworkElement>? Light) BuildTeamFace(RoomMemberEntry m)
    {
        var name = MemberName(m);
        var avatarUrl = !string.IsNullOrEmpty(m.AvatarUrl) ? m.AvatarUrl
            : IsRoomViewer(m.UserId) ? _session?.CurrentUser?.AvatarUrl : null;
        var avatar = BuildAvatarDisc(name, avatarUrl, RosterFaceSize);
        (Border Slot, Func<FrameworkElement> Lit)? badge = MemberBadge(m) is { } worn ? BuildListBadge(worn, RosterBadgeWidth, m.UserId) : null;
        var face = RankedFace.Build(avatar, RosterFaceSize, badge?.Slot, RosterBadgeWidth, BadgeKind.Team);
        AttachProfileLink(face, m.UserId, name, m.Login, avatarUrl, keyboard: false);
        return (face, badge is { } light ? row => LightBadgeOnHover(row, light.Slot, light.Lit) : null);
    }

    /// <summary>The name in a team's row, to the same place as the photo beside it.</summary>
    private void LinkRoomName(TextBlock name, RoomMemberEntry m)
        => AttachProfileLink(name, m.UserId, MemberName(m), m.Login, !string.IsNullOrEmpty(m.AvatarUrl) ? m.AvatarUrl
            : IsRoomViewer(m.UserId) ? _session?.CurrentUser?.AvatarUrl : null);

    /// <summary>The line at the top of a row, its light, and what is in it.</summary>
    private FrameworkElement TeamRowFrame(RoomMemberEntry? m, FrameworkElement content, double minHeight, double pad)
    {
        var frame = new Grid { MinHeight = minHeight, Tag = m?.UserId };
        // Behind the content and never around it, so the fade does not blur a letter. It reaches 8 px
        // past both sides, as the design's shadow does.
        if (m != null && BuildRowLight(m.UserId) is { } light) frame.Children.Add(light);
        frame.Children.Add(new Border
        {
            Child = content,
            Padding = new Thickness(0, pad, 0, pad),
            BorderBrush = Solid("#0FFFFFFF"),
            BorderThickness = new Thickness(0, 1, 0, 0),
        });
        return frame;
    }

    /// <summary>
    /// One player of a team (design 162, A): the name with what the viewer may do about him, the team
    /// rating with his state, and his place with the ping. The small window keeps the first two and
    /// puts the ping's bars beside the state.
    /// </summary>
    private FrameworkElement BuildTeamRow(RoomMemberEntry m, bool compact)
    {
        var isMe = IsRoomViewer(m.UserId);
        var isHost = string.Equals(m.UserId, _roomHostUserId, StringComparison.Ordinal);
        var swap = SwapOfferFor(m);
        // With the swap button beside it, the small window has no room for "host": the name comes first.
        var tags = MemberTags(isMe, isHost && !(compact && swap != RoomSwapOffer.None && !isMe));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, -4, 0, -4) };
        if (!RoomEdits && IsRoomViewerHost() && !isMe && !_roomTeamsLocked && CurrentRoomStage() == RoomStage.Room)
            actions.Children.Add(BuildTeamPicker(m));
        if (swap != RoomSwapOffer.None) actions.Children.Add(BuildSwapButton(m, swap, compact));
        if (BuildKickButton(m, isMe, isHost) is { } kick)
        {
            kick.Margin = new Thickness(actions.Children.Count > 0 ? 10 : 0, 0, 0, 0);
            actions.Children.Add(Named(kick, "RoomKick:" + m.UserId, Strings.Format("MpConfirmKickBody", MemberName(m))));
        }

        var state = MemberState(m, isMe, out var dim);
        var rating = TeamRowDetail(m, compact, out var placed);
        var ping = PeerPingCell(m, isMe, figure: !compact);

        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = NameWithTags(MemberName(m), tags);
        LinkRoomName((TextBlock)title.Children[0], m);
        lines.Children.Add(Sides(title, actions.Children.Count > 0 ? actions : null));
        if (compact)
        {
            var second = new ShrinkRow { Gap = 8, Margin = new Thickness(0, 3, 0, 0) };
            ShrinkRow.SetShrinks(rating, true);
            if (rating.Inlines.Count > 0) second.Children.Add(rating);
            second.Children.Add(state);
            if (ping != null) second.Children.Add(ping);
            lines.Children.Add(second);
        }
        else
        {
            var second = Sides(rating, state);
            second.Margin = new Thickness(0, 3, 0, 0);
            lines.Children.Add(second);
            var place = TeamText(placed ? PlaceText(m) : "", "SetControlSize", "#8C9CB1");
            var third = Sides(place, ping);
            third.Margin = new Thickness(0, 3, 0, 0);
            lines.Children.Add(third);
        }

        var (face, light) = BuildTeamFace(m);
        face.Margin = new Thickness(0, 0, 11, 0);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(face);
        grid.Children.Add(WithColumn(lines, 1));
        var row = TeamRowFrame(m, grid, compact ? 55 : 74, compact ? 6 : 8);
        light?.Invoke(row);
        if (dim) grid.Opacity = .6;
        return row;
    }

    /// <summary>A line with something at each end. The left one is cut before the two touch.</summary>
    private static Grid Sides(FrameworkElement left, FrameworkElement? right)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(left);
        if (right != null)
        {
            if (right.Margin.Left < 8) right.Margin = new Thickness(8, right.Margin.Top, right.Margin.Right, right.Margin.Bottom);
            right.HorizontalAlignment = HorizontalAlignment.Right;
            line.Children.Add(WithColumn(right, 1));
        }
        return line;
    }

    private static ShrinkRow NameWithTags(string name, string tags, string tagHex = "#8C9CB1")
    {
        var line = new ShrinkRow { Gap = 8 };
        var who = TeamText(name, "FontSizeBody", "#F0F5FB", strong: true);
        ShrinkRow.SetShrinks(who, true);
        line.Children.Add(who);
        if (tags.Length > 0) line.Children.Add(TeamText(tags, "SetControlSize", tagHex));
        return line;
    }

    /// <summary>"Place 11 · 27 matches" on the team ladder. Nobody has a place below its bar, and a
    /// server that did not say leaves the line empty: 0 is never printed.</summary>
    private static string PlaceText(RoomMemberEntry m)
        => m.LadderRankTeam is > 0 and var place
            ? m.GamesPlayedTeam switch
            {
                > 1 and var games => Strings.Format("RoomRowPlace", place, games),
                1 => Strings.Format("RoomRowPlaceOne", place),
                _ => Strings.Format("RoomRowPlaceBare", place),
            }
            : "";

    /// <summary>One player without a team: one line, with the host's 1 | 2 to put him on one.</summary>
    private FrameworkElement BuildNoTeamRow(RoomMemberEntry m, bool compact)
    {
        var isMe = IsRoomViewer(m.UserId);
        var isHost = string.Equals(m.UserId, _roomHostUserId, StringComparison.Ordinal);
        var line = new ShrinkRow { Gap = 8 };
        var who = TeamText(MemberName(m), "FontSizeBody", "#F0F5FB", strong: true);
        ShrinkRow.SetShrinks(who, true);
        LinkRoomName(who, m);
        line.Children.Add(who);
        if (MemberTags(isMe, isHost) is { Length: > 0 } tags) line.Children.Add(TeamText(tags, "SetControlSize", "#8C9CB1"));
        var rating = TeamRowDetail(m, bare: true, out _);
        // Beside the host's 1 | 2 and "remove", the small window has room for the name and no more.
        // And a "ready" goes under the name in any window: on its line it left "M…" of a name.
        FrameworkElement words = line;
        if (m.Ready)
        {
            var under = new StackPanel { Orientation = Orientation.Horizontal };
            if (rating.Inlines.Count > 0)
            {
                rating.Margin = new Thickness(0, 0, 10, 0);
                under.Children.Add(rating);
            }
            under.Children.Add(RosterState(Strings.Get("RoomStReady"), "#7FE0A8", "#4FD68A"));
            words = new StackPanel { Children = { line, under } };
        }
        else if (rating.Inlines.Count > 0 && compact)
            words = new StackPanel { Children = { line, rating } };
        else if (rating.Inlines.Count > 0) line.Children.Add(rating);

        var right = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
        void Add(FrameworkElement piece)
        {
            piece.Margin = new Thickness(right.Children.Count > 0 ? 10 : 0, 0, 0, 0);
            right.Children.Add(piece);
        }
        if (IsRoomViewerHost() && !isMe && !_roomTeamsLocked && CurrentRoomStage() == RoomStage.Room) Add(BuildTeamPicker(m));
        if (BuildKickButton(m, isMe, isHost) is { } kick)
            Add(Named(kick, "RoomKick:" + m.UserId, Strings.Format("MpConfirmKickBody", MemberName(m))));

        var (face, light) = BuildTeamFace(m);
        face.Margin = new Thickness(0, 0, 11, 0);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(face);
        grid.Children.Add(WithColumn(Sides(words, right.Children.Count > 0 ? right : null), 1));
        foreach (FrameworkElement piece in grid.Children) piece.VerticalAlignment = VerticalAlignment.Center;
        var row = TeamRowFrame(m, grid, 40, 0);
        light?.Invoke(row);
        return row;
    }

    /// <summary>A seat nobody took, with the code that fills it.</summary>
    private FrameworkElement BuildFreeSeatRow(bool compact)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(TeamText(Strings.Get("RoomFreeSeat"), "FontSizeBody", "#A8BCD2", strong: true));
        if (!compact)
        {
            var under = TeamText(Strings.Get("RoomFreeTeam"), "SetControlSize", "#8C9CB1");
            under.Margin = new Thickness(0, 3, 0, 0);
            words.Children.Add(under);
        }
        // Dashed, unlike the seat of a casual room: the design's own sign for "nobody yet" here.
        var disc = new System.Windows.Shapes.Ellipse
        {
            Width = RosterFaceSize, Height = RosterFaceSize,
            Stroke = Solid("#73A8BCD2"), StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 3, 2 },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var face = new Border
        {
            Child = disc,
            Width = RankedFace.WidthOf(RosterFaceSize, RosterBadgeWidth, BadgeKind.Team),
            Margin = new Thickness(0, 0, 11, 0),
        };
        var grid = new Grid();
        for (var i = 0; i < 3; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        grid.Children.Add(face);
        grid.Children.Add(WithColumn(words, 1));
        if (!_roomTeamsLocked && CurrentRoomStage() == RoomStage.Room && BuildCopyCodeButton(compact) is { } copy)
        {
            copy.Height = 26;
            copy.Padding = new Thickness(10, 0, 10, 0);
            copy.Margin = new Thickness(8, 0, 0, 0);
            grid.Children.Add(WithColumn(copy, 2));
        }
        return TeamRowFrame(null, grid, compact ? 40 : 74, 0);
    }

    /// <summary>"1534? ELO · Industrial": the team rating with its placement "?" and the age it stands
    /// for. Nothing for a rating nobody sent (never a 1500 nobody earned) and, for somebody else still
    /// being placed on the team ladder, "In placement 2/5" where his number would be.</summary>
    /// <param name="bare">The number alone, for a row with no width to spare.</param>
    /// <param name="placed">Whether his place on the ladder may be said too: not while he is being placed.</param>
    private TextBlock TeamRowDetail(RoomMemberEntry m, bool bare, out bool placed)
    {
        placed = false;
        var tb = TeamText("", "SetControlSize", "#A8BCD2");
        tb.Inlines.Clear();
        var (rating, look, games, required) = TeamRatingOf(m);
        if (look == RatingDisplay.Look.HiddenPlacement)
        {
            tb.Inlines.Add(new Run(RatingDisplay.PlacementLabel(games, required, shortForm: bare)));
            tb.Tag = HiddenPlacementTag;
            tb.ToolTip = TooltipHelper.Wrap(HiddenPlacementTip(games, required));
            return tb;
        }
        if (rating is not double r) return tb;
        tb.Inlines.Add(new Run(PlacementView.RatingText(r))
        {
            FontFamily = (FontFamily)Application.Current.FindResource("MonoFont"),
            Foreground = Solid("#C3D2E5"),
        });
        placed = look != RatingDisplay.Look.Provisional;
        if (!placed) tb.Inlines.Add(new Run("?") { Foreground = (Brush)Application.Current.FindResource("MpCaution") });
        if (bare) return tb;
        tb.Inlines.Add(new Run(" ELO"));
        if (placed && MemberBadge(m) is { Kind: BadgeKind.Team } worn)
            tb.Inlines.Add(new Run(" \u00B7 " + Strings.Get(RankAges.NameKey(worn.Age))));
        return tb;
    }

    /// <summary>
    /// The team rating a row shows and how it reads for this viewer (<see cref="RatingDisplay.LookFor"/>),
    /// with the counts the "In placement 2/5" label needs. The rating is null whenever there is no
    /// number to draw — including somebody else still being placed, whose number is not drawn even
    /// if an older server sent it.
    /// </summary>
    private (double? Rating, RatingDisplay.Look Look, int? Games, int Required) TeamRatingOf(RoomMemberEntry m)
    {
        double? rating = m.RatingTeam;
        double? rd = m.RdTeam;
        int? games = m.GamesPlayedTeam;
        var isViewer = IsRoomViewer(m.UserId);
        if (rating == null && isViewer && (_demoRoomStanding ?? _cachedStanding) is { } mine)
        {
            rating = mine.RatingTeam;
            rd ??= mine.RdTeam;
            games ??= mine.GamesPlayedTeam;
        }
        var required = PlacementRequiredShown(team: true);
        var look = RatingLookFor(isViewer, team: true, rd, games, m.InPlacementTeam);
        if (look == RatingDisplay.Look.HiddenPlacement) return (null, look, games, required);
        return RatingDisplay.ShouldShow(rating) ? (rating, look, games, required) : (null, look, games, required);
    }

    /// <summary>The mean of the shown team ratings, rounded; null when nobody's is known. The caller
    /// hides it while a teammate's rating is withheld from the viewer (see BuildTeamColumn).</summary>
    private int? TeamAverage(IReadOnlyList<RoomMemberEntry> members)
    {
        var known = members.Select(m => TeamRatingOf(m).Rating).Where(r => r.HasValue).Select(r => r!.Value).ToList();
        return known.Count == 0 ? null : (int)Math.Round(known.Average());
    }

    private bool IsRoomViewer(string userId)
        => RoomViewerId is { } me && string.Equals(userId, me, StringComparison.Ordinal);

    /// <summary>The 1 | 2 picker of one row.</summary>
    private FrameworkElement BuildTeamPicker(RoomMemberEntry m)
    {
        // Never in a tournament room: the server seated everybody on his entrant's side.
        var mayChange = _matchPhase == MatchPhase.Lobby
                        && !_roomTeamsLocked
                        && (IsRoomViewer(m.UserId) || IsRoomViewerHost());
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var team in new[] { 1, 2 })
        {
            var b = new Button
            {
                Content = team.ToString(),
                Style = (Style)Application.Current.FindResource("MpTeamPick"),
                Tag = m.Team == team ? (team == 1 ? "t1" : "t2") : null,
                IsEnabled = mayChange,
                Margin = new Thickness(team == 2 ? 2 : 0, 0, 0, 0),
                ToolTip = TooltipHelper.Wrap(_roomTeamsLocked
                    ? Strings.Get("MpTeamPickLockedTip")
                    : Strings.Format("MpTeamPickTip", team)),
            };
            var target = m.UserId;
            var chosen = team;
            b.Click += (_, _) => _ = PickTeamAsync(target, chosen);
            row.Children.Add(b);
        }
        return PickerTray(row);
    }

    /// <summary>The dark tray the 1 and the 2 sit in.</summary>
    private static Border PickerTray(UIElement row) => new()
    {
        Child = row,
        Tag = "TeamPicker",
        Padding = new Thickness(2),
        CornerRadius = new CornerRadius(7),
        Background = (Brush)Application.Current.FindResource("MpGuideSegmentTray"),
        VerticalAlignment = VerticalAlignment.Center,
    };

    // ------------------------------------------------------------------ a casual room's own side

    /// <summary>A casual room of four or six, where two teams are possible but nobody has to pick.</summary>
    private bool CasualRoomCanHaveTeams()
        => !_currentLobbyIsCompetitive && _roomTournament == null && RoomPlayingSeats() is 4 or 6;

    /// <summary>Whether this player is offered the 1 and the 2 on his own row: only where his game would
    /// act on it. For anybody else the mark would do nothing, and in a casual room nothing asks for it.</summary>
    private bool MayMarkCasualTeam()
        => CasualRoomCanHaveTeams() && CurrentRoomStage() == RoomStage.Room
           && RoomViewerId is { } me && _roomMembers.TryGetValue(me, out var self) && GamePutsOnTeam(self) == true;

    private string? CasualTeamMark(RoomMemberEntry m)
        => CasualRoomCanHaveTeams() && m.Team is 1 or 2 ? Strings.Format("RoomTeamName", m.Team) : null;

    /// <summary>The 1 and the 2 of the viewer's own row in a casual room. The one that is on goes off
    /// when pressed again: there, no side is as good an answer as either.</summary>
    private Border BuildCasualTeamPicker(RoomMemberEntry m)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var team in new[] { 1, 2 })
        {
            var says = Strings.Format("RoomCasualPickTip", team);
            var pick = new Button
            {
                Content = team.ToString(),
                Style = (Style)Application.Current.FindResource("MpTeamPick"),
                Tag = m.Team == team ? (team == 1 ? "t1" : "t2") : null,
                Margin = new Thickness(team == 2 ? 2 : 0, 0, 0, 0),
                ToolTip = TooltipHelper.Wrap(says),
            };
            var chosen = team;
            pick.Click += (_, _) => _ = PickTeamAsync(m.UserId, m.Team == chosen ? null : chosen);
            row.Children.Add(Named(pick, "RoomMyTeam:" + team, says));
        }
        return PickerTray(row);
    }

    private bool IsRoomViewerHost()
        => RoomViewerId is { } me && string.Equals(me, _roomHostUserId, StringComparison.Ordinal);

    /// <summary>
    /// Asks the server to put a player on a team: <c>set_team</c> for yourself, <c>move_player</c>
    /// for somebody else (host only). The roster changes when the server's <c>member_team</c>
    /// arrives, never before — a refused move must not leave the room showing a team nobody has.
    /// A sample room has no server, so there the change is drawn at once.
    /// </summary>
    /// <param name="team">Null leaves the team, which only a casual room offers.</param>
    internal async System.Threading.Tasks.Task PickTeamAsync(string userId, int? team)
    {
        if (!_roomMembers.TryGetValue(userId, out var member) || member.Team == team) return;

        if (_demoRoomWindow != null && ReferenceEquals(_lobbyWindow, _demoRoomWindow))
        {
            member.Team = team;
            if (team != null && RoomShowsTeams()) LightRows(userId);
            RenderRoomMembers();
            return;
        }

        var socket = _session?.RoomSocket;
        if (socket == null) return;
        try
        {
            if (IsRoomViewer(userId)) await socket.SendSetTeamAsync(team);
            else await socket.SendMovePlayerAsync(userId, team);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"MultiplayerTab.PickTeam: {ex.Message}");
        }
    }

    /// <summary>The server moved a player (<c>member_team</c>); everybody, the mover included,
    /// hears it.</summary>
    private void HandleMemberTeam(JsonElement json)
    {
        if (!json.TryGetProperty("user_id", out var u) || u.GetString() is not { Length: > 0 } userId) return;
        int? team = json.TryGetProperty("team", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : null;
        if (_roomMembers.TryGetValue(userId, out var entry))
        {
            var before = entry.Team;
            entry.Team = team is 1 or 2 ? team : null;
            if (entry.Team != null && entry.Team != before) LightRows(userId);
        }
        FollowTeamDraft();
        RenderRoomMembers();
        RenderStartButtonGate();
        // The side may be what was missing: with everybody ready before the teams were drawn, the room
        // said "it starts by itself" and waited for the host's button.
        MaybeAutoStartOnAllReady();
    }

    /// <summary>
    /// A refusal of a team change or of Start, in words. Returns false when the code is not one of
    /// these. A <c>start_*</c> refusal also stops the local 2-second fallback countdown that
    /// <see cref="BeginHostStart"/> arms — without that the match would start anyway.
    /// </summary>
    private bool HandleTeamOrStartError(string code, JsonElement json)
    {
        // A refusal of a move: the save that waits for it is told, anything else goes to the chat.
        if (TeamRefusalText(code, json) is { } refusal)
        {
            if (_teamSaving) TeamSaveFailed(refusal);
            else AppendChatSystem(refusal);
            return true;
        }
        switch (code)
        {
            case "start_missing_players":
            case "start_player_without_team":
            case "start_uneven_teams":
                _startRefused = true;
                _autoStartInFlight = false;
                AppendChatSystem(StartRefusalText(code, json) ?? Strings.Get("MpStartBlockedPrefix"));
                RenderStartButtonGate();
                return true;
            default:
                return false;
        }
    }

    private string? TeamRefusalText(string code, JsonElement json) => code switch
    {
        "team_full" => Strings.Get("MpTeamErrTeamFull"),
        "forbidden" => Strings.Get("MpTeamErrForbidden"),
        "game_in_progress" => Strings.Get("MpTeamErrInGame"),
        "tournament_side_locked" => Strings.Get("MpTeamErrSideLocked"),
        "team_not_supported" => Strings.Get("RoomTeamsNotSupported"),
        "teams_not_full" => StartRefusalText("start_missing_players", json),
        "swap_busy" => Strings.Get("RoomSwapBusy"),
        "swap_wait" => Strings.Format("RoomSwapWait", NameOfMember(_swapPressed)),
        "swap_needs_update" => Strings.Format("RoomSwapOldTip", NameOfMember(_swapPressed)),
        // Somebody left while he was being moved: the roster that follows says it.
        "not_in_room" or "bad_team" or "spectator_no_team" when _teamSaving => Strings.Get("RoomSetErrNoAnswer"),
        _ => null,
    };

    /// <summary>The server's start refusal, worded from ITS details (names looked up in the
    /// roster), so the chat says exactly what the server judged.</summary>
    private string? StartRefusalText(string code, JsonElement json)
    {
        var d = json.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Object
            ? details : default;
        int Num(string name) => d.ValueKind == JsonValueKind.Object && d.TryGetProperty(name, out var v)
                                 && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        var verdict = code switch
        {
            "start_missing_players" => new StartGate.Verdict(StartGate.Reason.MissingPlayers, Have: Num("have"), Need: Num("need")),
            "start_uneven_teams" => new StartGate.Verdict(StartGate.Reason.UnevenTeams, Team1: Num("team1"), Team2: Num("team2")),
            _ => new StartGate.Verdict(StartGate.Reason.PlayerWithoutTeam, WithoutTeam: NamesOf(d)),
        };
        return StartGateText(verdict);

        List<string> NamesOf(JsonElement e)
        {
            var names = new List<string>();
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("user_ids", out var ids) && ids.ValueKind == JsonValueKind.Array)
                foreach (var id in ids.EnumerateArray())
                    if (id.GetString() is { } uid)
                        names.Add(_roomMembers.TryGetValue(uid, out var m) ? MemberName(m) : uid);
            return names;
        }
    }

    /// <summary>A Start the server refused; the fallback countdown checks it.</summary>
    private bool _startRefused;

    /// <summary>The host's Start: enabled only while the gate is open (Lobby phase only — the
    /// countdown owns the button as Cancel).</summary>
    private void RenderStartButtonGate()
    {
        if (_lobbyWindow == null || _matchPhase != MatchPhase.Lobby) return;
        RefreshRoomView();
    }

    // ------------------------------------------------------------------ the countdown (55i)

    /// <summary>The line-ups of the countdown: user id → team, as the server froze them at Start.</summary>
    private Dictionary<string, int>? _countdownTeams;

    /// <summary>The rating preview's countdown card: drawn as if counting, with no timer behind
    /// it — a real countdown ends by launching the game.</summary>
    private bool _previewCountdown;

    /// <summary>The rating preview's result cards (55j) are on screen in a sample room.</summary>
    private bool _previewResult;

    /// <summary>
    /// The <c>teams</c> of a <c>game_countdown</c> frame: <c>{"user id": 1 | 2}</c>, or null when
    /// the frame has none (a 1v1, a room whose teams were not chosen here, an older server).
    /// </summary>
    internal static Dictionary<string, int>? ParseCountdownTeams(JsonElement frame)
    {
        if (!frame.TryGetProperty("teams", out var teams) || teams.ValueKind != JsonValueKind.Object) return null;
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var p in teams.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.Number && p.Value.GetInt32() is 1 or 2)
                map[p.Name] = p.Value.GetInt32();
        return map.Count > 0 ? map : null;
    }

    /// <summary>The two sides' names for the countdown card, in roster order; null unless both
    /// sides have somebody — a card naming one team would be no reminder at all.</summary>
    internal (IReadOnlyList<string> Team1, IReadOnlyList<string> Team2)? TeamCountdownSides()
    {
        if (_countdownTeams == null) return null;
        string NameOf(string id) => _roomMembers.TryGetValue(id, out var m) ? MemberName(m) : id;
        var ordered = _countdownTeams.Keys
            .OrderBy(id => _roomMembers.Keys.ToList().IndexOf(id) is var i && i >= 0 ? i : int.MaxValue)
            .ToList();
        var one = ordered.Where(id => _countdownTeams[id] == 1).Select(NameOf).ToList();
        var two = ordered.Where(id => _countdownTeams[id] == 2).Select(NameOf).ToList();
        return one.Count > 0 && two.Count > 0 ? (one, two) : null;
    }

    private const string FootGood = "#7FE0A8", FootPick = "#F0DCAE";

    /// <summary>
    /// What the viewer has to do inside the game, on the card that counts down (design 162, D): nothing,
    /// when his game takes its own place, or the team to pick. Under it, the reason to trust it or the
    /// name of whoever still picks by hand. Who goes on which team is in the panel below.
    /// </summary>
    private void RenderTeamCountdown()
    {
        if (_lobbyWindow is not { } w || _countdownTeams is not { } teams) return;
        w.TeamCountdownLabel.Text = Strings.Get("MpCountdownOpening");
        var me = RoomViewerId is { } id && _roomMembers.TryGetValue(id, out var self) ? self : null;
        if (me != null && IsObserver(me) && TeamToPickWithObservers() is { } watching)
        {
            var mine = _countdownStep == CountdownStep.MyGame;
            w.TeamCountdownLabel.Text = Strings.Get(mine ? "RoomCdLabelMine" : "RoomCdLabelPlayers");
            w.TeamCountdownTitle.Text = Strings.Format("RoomCdPick", watching);
            Foot(Strings.Get(mine ? "RoomWatchMineWhy" : "RoomCdThenMine"), "#C3D2E5");
            return;
        }
        // Nobody of this match: no team to be told about.
        if (me == null || !teams.TryGetValue(me.UserId, out var team))
        {
            w.TeamCountdownTitle.Text = Strings.Get("MpCountdownTitle");
            Foot("", FootGood);
            return;
        }
        var puts = GamePutsOnTeam(me) == true;
        w.TeamCountdownTitle.Text = Strings.Format(puts ? "RoomCdPuts" : "RoomCdPick", team);
        var notice = NoticeOf(RoomPlayers(), teams);
        if (!puts)
        {
            // Only a rated match is lost over it.
            Foot(_currentLobbyIsCompetitive ? Strings.Format("RoomCdMismatch", PlaysWith(notice)) : "", FootPick);
            return;
        }
        if (_currentLobbyIsCompetitive && !notice.Good) Foot(NoticeText(notice), FootPick);
        else Foot(IsRoomViewerHost() && GameOpensTheSeats
            ? Strings.Format("RoomCdSeats", RoomGameSeats()) : Strings.Get("RoomCdNothing"), FootGood);

        void Foot(string text, string hex)
        {
            w.TeamCountdownFoot.Text = text;
            w.TeamCountdownFoot.Foreground = Solid(hex);
            w.TeamCountdownFoot.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
