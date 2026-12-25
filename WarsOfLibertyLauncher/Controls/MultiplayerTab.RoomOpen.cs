using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A room opened under its own row (design 150): who is in it, what the viewer's record against them is,
/// the password field when it has one, and what can be done besides entering. It has no "Join" of its own:
/// the row's button, right above, is still the one that acts.
///
/// <para>One room is open at a time. It stays open through every refresh of the list, and while a filter
/// hides its row; it is forgotten when the room is gone.</para>
/// </summary>
public partial class MultiplayerTab
{
    private string? _openRoomId;

    /// <summary>"Last matches" as the player left it in this open room. Null leaves it to the window's
    /// height (<see cref="RoomsHeight.Past"/>).</summary>
    private bool? _pastShown;

    private readonly RoomAlerts _roomAlerts = new();

    /// <summary>What the password field answers under itself: nothing yet, nothing typed, or not that one.</summary>
    private string? _passwordProblemKey;

    /// <summary>The open room's field, kept while the panel around it is drawn again: a password half
    /// typed must survive somebody else entering the room.</summary>
    private (string RoomId, PasswordBox Box, Grid Words, TextBlock Hint)? _passwordField;

    /// <summary>The last join was refused for the password typed here (<see cref="JoinLobbyCoreAsync"/>).</summary>
    private bool _lastJoinWrongPassword;

    // ---- Opening and closing ----

    /// <summary>The room a first click fell on, for the second one: the list may have moved in between.</summary>
    private string? _clickedRoomId;

    /// <summary>
    /// A click anywhere on a row opens or closes it, and a double click presses its button, unless that one
    /// asks to be told when a match ends: two quick clicks to look inside would set or drop the notice.
    /// Heard on the list and not on each row, because the first click draws the row again. The buttons and
    /// the names that open a profile keep their own clicks.
    /// </summary>
    private void OnRoomsListClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount >= 2)
        {
            if (_clickedRoomId is { } id && !IsBeingPlayed(id)) PressRoomButton(id);
            return;
        }
        _clickedRoomId = RowUnder(e.OriginalSource as DependencyObject)?.Id;
        if (_clickedRoomId != null) ToggleRoom(_clickedRoomId);
    }

    private bool IsBeingPlayed(string roomId)
        => _lastBrowserList?.FirstOrDefault(r => r.Id == roomId) is { } room && RoomActionRule.Decide(RoomFactsOf(room)) == RoomAction.TellMe;

    /// <summary>The room whose row an element is part of. A panel is not a row.</summary>
    private LobbySummary? RowUnder(DependencyObject? at)
    {
        for (; at != null && !ReferenceEquals(at, RoomsListPanel); at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is ButtonBase) return null;
            if (at is Border { Tag: LobbySummary room }) return room;
        }
        return null;
    }

    /// <summary>What the row's own button does, through the button, so a double click can never do
    /// something the button would not.</summary>
    private void PressRoomButton(string roomId)
    {
        var id = roomId.StartsWith("q:", StringComparison.Ordinal) ? "SearcherAction:" + roomId[2..] : "RoomAction:" + roomId;
        if (KeyedPanel.FindById(RoomsListPanel, id) is Button { IsEnabled: true } button) button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private void ToggleRoom(string roomId)
    {
        _openRoomId = _openRoomId == roomId ? null : roomId;
        _pastShown = null;
        _passwordProblemKey = null;
        _passwordField = null;
        RerenderRoomsFromCache();
        if (_openRoomId == null) return;
        LoadPastMatchesOnce();
        // After the layout of the new panel: its whole height first, then its row in case both do not fit.
        Dispatcher.BeginInvoke(() =>
        {
            KeyedPanel.FindById(RoomsListPanel, "RoomPanel:" + roomId)?.BringIntoView();
            // Moved by now: asked from where it was, the row undid the first one.
            RoomsListPanel.UpdateLayout();
            KeyedPanel.FindById(RoomsListPanel, "RoomRow:" + roomId)?.BringIntoView();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>The viewer's own matches, for "the last one, 3 days ago": read once, the first time a room
    /// is opened, unless the Profile already did.</summary>
    private bool _pastMatchesAsked;

    private async void LoadPastMatchesOnce()
    {
        if (_demoRooms || _pastMatchesAsked || _historyRows != null || _session?.Status != MultiplayerSession.SessionStatus.SignedIn) return;
        _pastMatchesAsked = true;
        try
        {
            await RefreshHistoryAsync();
            if (_historyRows != null) RerenderRoomsFromCache();
            else _pastMatchesAsked = false;
        }
        catch (Exception ex)
        {
            _pastMatchesAsked = false;
            DiagnosticLog.Write($"Rooms: the matches against a room's players could not be read — {ex.Message}");
        }
    }

    // ---- The password ----

    /// <summary>"Join" on a room with a password: it opens the room with the cursor in the field, and joins
    /// once there is something in it.</summary>
    private async void JoinWithPassword(LobbySummary lobby, Button button)
    {
        if (_openRoomId != lobby.Id)
        {
            ToggleRoom(lobby.Id);
            _ = Dispatcher.BeginInvoke(FocusPassword, System.Windows.Threading.DispatcherPriority.Input);
            return;
        }
        var typed = _passwordField is { } f && f.RoomId == lobby.Id ? f.Box.Password : "";
        if (typed.Length == 0)
        {
            ShowPasswordProblem("RmPwMissing");
            return;
        }
        if (_demoRooms)
        {
            DemoRoomsSay(Strings.Get(RoomActionRule.CaptionKey(RoomAction.Join)));
            return;
        }
        button.IsEnabled = false;
        try
        {
            await JoinLobbyCoreAsync(lobby, password: typed);
            if (_lastJoinWrongPassword) ShowPasswordProblem("RmPwWrong");
        }
        finally { button.IsEnabled = true; }
    }

    private void ShowPasswordProblem(string key)
    {
        _passwordProblemKey = key;
        RerenderRoomsFromCache();
        FocusPassword();
    }

    private void FocusPassword()
    {
        if (_passwordField is not { } field) return;
        field.Box.Focus();
        field.Box.SelectAll();
    }

    private FrameworkElement BuildPasswordField(LobbySummary lobby)
    {
        if (_passwordField is not { } kept || kept.RoomId != lobby.Id)
        {
            var fresh = new PasswordBox { VerticalAlignment = VerticalAlignment.Center };
            fresh.SetResourceReference(FrameworkElement.StyleProperty, "DialogBarePassword");
            fresh.SetResourceReference(Control.FontSizeProperty, "RmHostSize");
            AutomationProperties.SetAutomationId(fresh, "RoomPassword");
            AutomationProperties.SetName(fresh, Strings.Get("RmPwPlaceholder"));
            fresh.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                PressRoomButton(lobby.Id);
            };
            var hint = RoomText("", "RmHostSize", "RmGroupCount");
            hint.IsHitTestVisible = false;
            fresh.PasswordChanged += (_, _) => hint.Visibility = fresh.Password.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            var inner = new Grid { Margin = new Thickness(8, 0, 0, 0) };
            inner.Children.Add(hint);
            inner.Children.Add(fresh);
            _passwordField = kept = (lobby.Id, fresh, inner, hint);
        }
        var words = kept.Words;
        (words.Parent as Panel)?.Children.Remove(words);
        kept.Hint.Text = Strings.Get("RmPwPlaceholder");

        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(SocialParts.Icon("M6 9V6.8a4 4 0 0 1 8 0V9M4.8 9h10.4v7H4.800z", 14, "#CBA7F2", 1.7));
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        var field = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        field.Children.Add(new Border
        {
            Child = line, MinHeight = 34, Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Background = Rm("RmPasswordBg"), BorderBrush = Rm("RmPasswordRim"),
        });
        if (_passwordProblemKey is { } problem)
        {
            var words2 = RoomText(Strings.Get(problem), "RmSmallSize", "RmPingBad");
            words2.Margin = new Thickness(0, 4, 0, 0);
            words2.Tag = "PasswordProblem";
            field.Children.Add(words2);
        }
        return field;
    }

    // ---- The panel ----

    /// <summary>Everything the panel of a room shows, for its key: with none of it changed the panel keeps
    /// its element, and with it the focus and the pointer.</summary>
    private string OpenRoomKey(LobbySummary lobby, RoomAction action)
    {
        var people = PeopleOf(lobby);
        var past = PastOf(lobby, people);
        return KeyedPanel.KeyOf("panel", RowKey(lobby, action), PastShown(), _passwordProblemKey, _roomWidthClass,
            past?.Played, past?.Recent.Count,
            string.Join(",", people.Players.Select(p => RecordAgainst(p.Id) is { } r ? $"{r.Wins}-{r.Losses}" : "")),
            string.Join(",", FreeToInvite(lobby, people).Select(p => p.Id + InvitedToRoom(p.Id))));
    }

    private bool PastShown() => _pastShown ?? _roomsHeight.Past;

    /// <summary>How many of the last matches fit on their one line.</summary>
    private int PastCount() => _roomWidthClass switch { 3 => 5, 2 => 4, _ => 3 };

    private FrameworkElement BuildOpenRoom(LobbySummary lobby, RoomAction action)
    {
        var searcher = (lobby as QueueSearcherRow)?.Searcher;
        var people = PeopleOf(lobby);
        var facts = RoomFactsOf(lobby);
        var flow = new FlexPanel { GapX = 18, GapY = 10 };

        var past = PastOf(lobby, people);
        var chance = people.Seats == 2 && !facts.InGame && !facts.Mine && action != RoomAction.Full && ForYouOf(lobby, people, facts) is { Kind: RoomForYouKind.Odds } o ? o.Value : (int?)null;
        if (chance is int c) flow.Add(BuildDuel(lobby, people.Players[0], c), basis: 480, grow: true, most: 820);
        else if (facts.InGame && people.Sides() is { } sides) flow.Add(BuildSides(lobby, sides.One, sides.Two));
        else if (!(searcher != null && facts.Mine)) flow.Add(BuildCrew(lobby, people));

        var side = new FlexPanel { GapX = 8, GapY = 8, VerticalAlignment = VerticalAlignment.Center };
        var words = BuildRoomWords(lobby, action, people, facts, past);
        // A match with nothing to say about it leaves its line to who is playing.
        var quiet = facts.InGame && words.Inlines.Count == 0;
        if (quiet) side.HorizontalAlignment = HorizontalAlignment.Right;
        else side.Add(words, basis: TextScale.Widened(150), grow: true);
        if (action == RoomAction.Join && lobby.IsPrivate) side.Add(BuildPasswordField(lobby), basis: TextScale.Widened(250));
        // The match's own bell is the row's button, right above.
        if (searcher == null && RoomAlerts.KindFor(action) == RoomAlertKind.SeatFrees) side.Add(BuildBell(lobby));
        if (past is { Recent.Count: > 1 } && people.Seats == 2)
        {
            var toggle = RoomPanelButton(Strings.Get(PastShown() ? "RmPastHide" : "RmPastShow"), null, "RoomPast:" + lobby.Id);
            toggle.Click += (_, _) =>
            {
                _pastShown = !PastShown();
                RerenderRoomsFromCache();
            };
            side.Add(toggle);
        }
        if (!facts.Mine && lobby.Host is { } h && _social != null && IsFriend(h.Id) || _demoRooms && !facts.Mine && RoomListDemoData.IsFriend(lobby.Host?.Id))
            side.Add(BuildWriteButton(lobby.Host!));
        if (side.Children.Count > 0) flow.Add(side, basis: !quiet ? 400 : _roomWidthClass == 1 ? 36 : 160, grow: true);

        if (past is { Recent.Count: > 1 } && people.Seats == 2 && PastShown())
            flow.Add(BuildPastMatches(past), basis: 10000, grow: true);
        var free = FreeToInvite(lobby, people);
        if (free.Count > 0) flow.Add(BuildInvitations(free), basis: 10000, grow: true);

        var panel = new Border
        {
            Child = flow,
            // The rim's 2 come out of the design's 11 / 14 / 12.
            Padding = new Thickness(12, 11, 12, 10),
            Margin = new Thickness(0, 0, 0, 5),
            CornerRadius = new CornerRadius(0, 0, 12, 12),
            BorderThickness = new Thickness(2, 0, 2, 2),
            BorderBrush = Rm("RmOpenRim"),
        };
        panel.SetResourceReference(Border.BackgroundProperty, "GlassWell");
        AutomationProperties.SetAutomationId(panel, "RoomPanel:" + lobby.Id);
        return RoomsFlowPanel.Full(panel);
    }

    /// <summary>The viewer against the one other player: both faces, the chance between them and a bar cut
    /// where it falls.</summary>
    private FrameworkElement BuildDuel(LobbySummary lobby, LobbyHost rival, int chance)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(BuildDuelist(lobby, ViewerInRooms()!, right: false));
        var other = BuildDuelist(lobby, rival, right: true);
        Grid.SetColumn(other, 2);
        line.Children.Add(other);

        var figures = new Grid();
        figures.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        figures.ColumnDefinitions.Add(new ColumnDefinition());
        figures.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        figures.Children.Add(RoomText(chance + " %", "RmOddsSize", "RmTextStrong", FontWeights.Bold, mono: true));
        var word = RoomText(Strings.Get(RoomForYouView.WordKey(chance)), "RmButtonSize", "RmTextHost", FontWeights.SemiBold);
        word.HorizontalAlignment = HorizontalAlignment.Center;
        word.Margin = new Thickness(8, 0, 8, 0);
        Grid.SetColumn(word, 1);
        figures.Children.Add(word);
        var theirs = RoomText(100 - chance + " %", "RmRowNameSize", "RmTextLabel", FontWeights.SemiBold, mono: true);
        Grid.SetColumn(theirs, 2);
        figures.Children.Add(theirs);

        var bar = new Grid { Height = 6, Margin = new Thickness(0, 6, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(chance, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - chance, GridUnitType.Star) });
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Rm("RmOddsMine") });
        var rest = new Border { CornerRadius = new CornerRadius(3), Background = Rm("RmOddsRest") };
        Grid.SetColumn(rest, 2);
        bar.Children.Add(rest);
        var middle = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 18, 0), Background = Brushes.Transparent,
            ToolTip = TooltipHelper.Wrap(Strings.Get("RmForYouOddsTip")), Tag = "RoomDuel",
        };
        middle.Children.Add(figures);
        middle.Children.Add(bar);
        Grid.SetColumn(middle, 1);
        line.Children.Add(middle);
        return line;
    }

    private FrameworkElement BuildDuelist(LobbySummary lobby, LobbyHost p, bool right)
    {
        var name = RoomPeople.NameOf(p);
        var side = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            FlowDirection = right ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        };
        void Put(FrameworkElement e, double gap)
        {
            // The mirror is for the order of the three, never for what is in them.
            e.FlowDirection = FlowDirection.LeftToRight;
            e.VerticalAlignment = VerticalAlignment.Center;
            e.Margin = right ? new Thickness(0, 0, gap, 0) : new Thickness(gap, 0, 0, 0);
            var box = new Border { Child = e, FlowDirection = FlowDirection.LeftToRight };
            side.Children.Add(box);
        }
        var face = BuildAvatarDisc(name, p.AvatarUrl, 34, letterSize: 14);
        var badge = BadgeInRoom(p, lobby);
        Put(RankedFace.Build(face, 34, badge is { } worn ? BuildListBadge(worn, 24, "room-duel-" + p.Id).Slot : null, 24, mirrored: right), 0);
        var words = new StackPanel { MaxWidth = TextScale.Widened(150) };
        words.Children.Add(RoomText(name, "RmRowHostSize", "RmTextStrong", FontWeights.SemiBold));
        if (SeenOf(p, RanksAsTeam(lobby)).Rating is double elo)
        {
            var under = RoomText(PlacementView.RatingText(elo) + " ELO", "RmSmallSize", "RmTextLabel");
            under.Margin = new Thickness(0, 1, 0, 0);
            words.Children.Add(under);
        }
        if (right) foreach (var t in words.Children.OfType<TextBlock>()) t.HorizontalAlignment = HorizontalAlignment.Right;
        Put(words, RankedFace.GapAfter(badge, 24, 8));
        LinkToProfile(p, face, words);
        return side;
    }

    /// <summary>The photo and the name of somebody in the list open their profile.</summary>
    private void LinkToProfile(LobbyHost p, params FrameworkElement[] places)
    {
        if (_demoRooms) return;
        foreach (var place in places) AttachProfileLink(place, p.Id, RoomPeople.NameOf(p), p.DiscordUsername, p.AvatarUrl);
    }

    /// <summary>Everybody in, one box each, and how many seats are left.</summary>
    private FrameworkElement BuildCrew(LobbySummary lobby, RoomPeople people)
    {
        var line = new FlexPanel { GapX = 6, GapY = 6, VerticalAlignment = VerticalAlignment.Center };
        foreach (var p in people.Players) line.Add(BuildCrewMember(p, lobby));
        for (var i = 0; i < people.Unknown; i++)
        {
            var face = BuildUnknownFace(22);
            face.ToolTip = TooltipHelper.Wrap(Strings.Get("RmSeatUnknown"));
            line.Add(new Border { Child = face, MinHeight = 34, Padding = new Thickness(7, 0, 7, 0), CornerRadius = new CornerRadius(9), Background = Rm("RmPersonBox") });
        }
        if (people.Free > 0)
        {
            var words = RoomText(people.Free == 1 ? Strings.Get("RmFreeSeatsOne") : Strings.Format("RmFreeSeatsMany", people.Free), "RmButtonSize", "RmTextLabel");
            words.Margin = new Thickness(9, 0, 11, 0);
            var box = new Grid { MinHeight = 34, Tag = "FreeSeats" };
            box.Children.Add(new System.Windows.Shapes.Rectangle
            {
                RadiusX = 9, RadiusY = 9, Stroke = Rm("RmFreeBoxRim"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 },
            });
            box.Children.Add(words);
            line.Add(box);
        }
        return line;
    }

    /// <summary>A box of <see cref="BuildCrew"/>: who, the crown of the host and their ELO.</summary>
    private Border BuildCrewMember(LobbyHost p, LobbySummary lobby)
    {
        var box = BuildPersonBox(p, lobby, "RmPersonBox");
        var words = (StackPanel)box.Child;
        if (p.Id == lobby.Host?.Id && lobby is not QueueSearcherRow)
        {
            var crown = SocialParts.Icon("M3.5 14.5l-1-8 4.5 3.5 3-5.5 3 5.5 4.5-3.5-1 8z", 12, "#E6C06A", 1.6);
            crown.Margin = new Thickness(6, 0, 0, 0);
            crown.ToolTip = TooltipHelper.Wrap(Strings.Get("RmHost"));
            words.Children.Add(crown);
        }
        if (SeenOf(p, RanksAsTeam(lobby)).Rating is double elo)
        {
            var number = RoomText(PlacementView.RatingText(elo), "RmCountSize", "RmTextLabel", FontWeights.Medium, mono: true);
            number.Margin = new Thickness(9, 0, 0, 0);
            words.Children.Add(number);
        }
        return box;
    }

    /// <summary>A team match under way (design 151): who plays with whom, side by side, and one team under
    /// the other in a narrow window.</summary>
    private FrameworkElement BuildSides(LobbySummary lobby, params IReadOnlyList<LobbyHost>[] teams)
    {
        var stacked = _roomWidthClass < 2;
        Panel all = stacked ? new StackPanel { VerticalAlignment = VerticalAlignment.Center } : new FlexPanel { GapX = 20, GapY = 8, VerticalAlignment = VerticalAlignment.Center };
        var names = teams.Select((_, i) => RoomText(Strings.Format("RoomTeamName", i + 1), "RmSmallSize", "RmTextLabel", FontWeights.SemiBold)).ToList();
        foreach (var name in names)
        {
            name.Margin = new Thickness(0, 0, 3, 0);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }
        // One under the other, both teams start at the same place: a 2 is wider than a 1.
        var widest = names.Max(n => n.DesiredSize.Width) - 3;
        if (stacked) names.ForEach(n => n.MinWidth = widest);
        for (var i = 0; i < teams.Length; i++)
        {
            var line = new FlexPanel { GapX = 6, GapY = 6, Tag = "RoomSide" };
            if (stacked && i > 0) line.Margin = new Thickness(0, 8, 0, 0);
            line.Add(names[i]);
            foreach (var p in teams[i]) line.Add(BuildCrewMember(p, lobby));
            all.Children.Add(line);
        }
        return all;
    }

    /// <summary>A face, a badge and a name in a box 34 high.</summary>
    private Border BuildPersonBox(LobbyHost p, LobbySummary lobby, string fillKey)
    {
        var name = RoomPeople.NameOf(p);
        var words = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var face = BuildAvatarDisc(name, p.AvatarUrl, 22, letterSize: 9);
        var badge = BadgeInRoom(p, lobby);
        words.Children.Add(RankedFace.Build(face, 22, badge is { } worn ? BuildListBadge(worn, 20, "room-crew-" + p.Id).Slot : null, 20));
        var text = RoomText(name, "RmButtonSize", "RmTextStrong", FontWeights.SemiBold);
        text.Margin = new Thickness(RankedFace.GapAfter(badge, 20, 6), 0, 0, 0);
        text.MaxWidth = TextScale.Widened(170);
        words.Children.Add(text);
        LinkToProfile(p, face, text);
        return new Border { Child = words, MinHeight = 34, Padding = new Thickness(7, 0, 11, 0), CornerRadius = new CornerRadius(9), Background = Rm(fillKey), Tag = "RoomPerson:" + p.Id };
    }

    /// <summary>The one line of words: what is in the way of entering, or the viewer's record against who
    /// is inside.</summary>
    private TextBlock BuildRoomWords(LobbySummary lobby, RoomAction action, RoomPeople people, RoomRowFacts facts, VersusView.Summary? past)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Rm("RmTextLabel"), VerticalAlignment = VerticalAlignment.Center, Tag = "RoomWords" };
        text.SetResourceReference(TextBlock.FontSizeProperty, "RmButtonSize");
        ModDialogChrome.SetTightLine(1.45, text);
        void Say(string? words, string? brush = null)
        {
            if (string.IsNullOrEmpty(words)) return;
            if (text.Inlines.Count > 0) text.Inlines.Add(new Run(" "));
            text.Inlines.Add(brush == null ? new Run(words) : new Run(words) { Foreground = Rm(brush), FontWeight = FontWeights.SemiBold });
        }
        if (action == RoomAction.InstallMod)
        {
            Say(Strings.Format("RmBoxNoMod", ResolveModDisplayName(lobby.ModId)) + ".", "RmGroupOffText");
            Say(Strings.Get("RmBoxNoModBody"));
        }
        else if (action == RoomAction.CheckMyCopy)
        {
            Say(Strings.Get("RmBoxCopy") + ".", "RmGroupOffText");
            Say(Strings.Get("RmBoxCopyBody"));
        }
        if (facts.Mine)
        {
            Say(Strings.Get(lobby is QueueSearcherRow ? "RmLineSearching" : !IsHostedByMe(lobby) ? "RmLineInside" : people.Free == 0 ? "RmLineMineFull" : "RmLineMine"));
            return text;
        }
        if (people.Seats == 2 && people.Players.Count == 1)
        {
            var name = RoomPeople.NameOf(people.Players[0]);
            if (RecordAgainst(people.Players[0].Id) is not { } r) return text;
            if (r.Wins + r.Losses == 0)
            {
                if (past is not { Played: > 0 }) Say(Strings.Get("RmVersusNever"), "RmTextHost");
                return text;
            }
            Say(Strings.Format("RmVersus", name, r.Wins, r.Losses), "RmTextHost");
            if (past?.Recent.FirstOrDefault(m => m.ViewerWon.HasValue) is { } last && WhenPlayed(last.Match) is { } when)
                Say(Strings.Format(last.ViewerWon == true ? "RmVersusWon" : "RmVersusLost", RelativeDay.Format(when, DateTimeOffset.Now)));
            return text;
        }
        var met = people.Players.Select(p => (Name: RoomPeople.NameOf(p), Record: RecordAgainst(p.Id))).Where(x => x.Record is { } r && r.Wins + r.Losses > 0)
            .Select(x => $"{x.Name} {x.Record!.Value.Wins}–{x.Record!.Value.Losses}").ToList();
        if (met.Count > 0) Say(Strings.Format("RmVersusMany", string.Join(" · ", met)), "RmTextHost");
        return text;
    }

    /// <summary>The viewer's 1v1 record against somebody, from their own standing. Null while that is not
    /// known, which is not the same as never having played.</summary>
    private (int Wins, int Losses)? RecordAgainst(string? userId)
    {
        if (string.IsNullOrEmpty(userId) || userId == ViewerInRooms()?.Id) return null;
        if (_demoRooms) return RoomListDemoData.RecordAgainst(userId);
        if (_cachedStanding?.Ladders?.Default?.HeadToHead is not { } all) return null;
        var one = all.FirstOrDefault(e => string.Equals(e.UserId, userId, StringComparison.Ordinal));
        return (one?.Wins ?? 0, one?.Losses ?? 0);
    }

    /// <summary>The viewer's latest matches against the one other player of a 1v1 room, from their own
    /// history page.</summary>
    private VersusView.Summary? PastOf(LobbySummary lobby, RoomPeople people)
    {
        if (people.Seats != 2 || people.Players.Count != 1 || people.Players[0].Id == ViewerInRooms()?.Id) return null;
        return VersusView.For(_demoRooms ? RoomListDemoData.PastMatches(DateTime.UtcNow) : _historyRows, ViewerInRooms()?.Id, people.Players[0].Id, PastCount());
    }

    private static DateTimeOffset? WhenPlayed(MatchHistoryRow match)
        => RoomAgeFormat.ParseCreatedUtc(string.IsNullOrEmpty(match.EndedAt) ? match.StartedAt : match.EndedAt) is DateTime at ? new DateTimeOffset(at, TimeSpan.Zero) : null;

    private FrameworkElement BuildPastMatches(VersusView.Summary past)
    {
        var line = new UniformGrid { Rows = 1, Columns = PastCount(), Margin = new Thickness(-3, 0, -3, 0), Tag = "PastMatches" };
        foreach (var (match, won) in past.Recent.Select(m => (m.Match, m.ViewerWon)))
        {
            var words = new Grid { VerticalAlignment = VerticalAlignment.Center };
            words.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            words.ColumnDefinitions.Add(new ColumnDefinition());
            words.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (won is bool w)
                words.Children.Add(RoomText(Strings.Get(w ? "RmPastWon" : "RmPastLost"), "RmSmallSize", w ? "RmTextGreen" : "RmPingBad", FontWeights.SemiBold));
            var map = RoomText(LocalMatchView.PrettyMap(match.MapName), "RmSmallSize", "RmTextHost");
            map.Margin = new Thickness(won == null ? 0 : 8, 0, 8, 0);
            Grid.SetColumn(map, 1);
            words.Children.Add(map);
            if (WhenPlayed(match) is { } at)
            {
                var when = RoomText(AgoFrom(at.UtcDateTime) ?? "", "RmSmallSize", "RmTextLabel");
                Grid.SetColumn(when, 2);
                words.Children.Add(when);
            }
            line.Children.Add(new Border { Child = words, MinHeight = 30, Margin = new Thickness(3, 0, 3, 0), Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(8), Background = Rm("RmRowBg") });
        }
        return line;
    }

    // ---- Its buttons ----

    /// <summary>A quiet button of the panel, 34 high, with a drawn mark when it has one.</summary>
    private static Button RoomPanelButton(string words, FrameworkElement? mark, string id)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (mark != null) line.Children.Add(mark);
        if (words.Length > 0)
        {
            var text = new TextBlock { Text = words, Margin = new Thickness(mark == null ? 0 : 7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(text);
        }
        var button = new Button { Content = line, Height = 34, VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(FrameworkElement.StyleProperty, "RmListButton");
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, words);
        return button;
    }

    /// <summary>"Tell me if a seat frees": one notice, once.</summary>
    private Button BuildBell(LobbySummary lobby)
    {
        var on = _roomAlerts.Has(lobby.Id);
        var bell = SocialParts.Icon(SocialParts.BellIcon, 15, on ? "#7FE0A8" : "#DCE7F5", 1.6);
        var button = RoomPanelButton(Strings.Get(on ? "RmBellOn" : "RmBellSeat"), bell, "RoomBell:" + lobby.Id);
        if (on) button.Foreground = Rm("RmTextGreen");
        button.ToolTip = TooltipHelper.Wrap(Strings.Get("RmBellTip"));
        button.Click += (_, _) => ToggleRoomAlert(lobby.Id, lobby.Title, lobby.ModId, RoomAlertKind.SeatFrees);
        return button;
    }

    /// <summary>Ask to be told about a room, or take it back.</summary>
    private void ToggleRoomAlert(string roomId, string title, string modId, RoomAlertKind kind)
    {
        var asked = _roomAlerts.Toggle(roomId, title, modId, kind);
        DiagnosticLog.Write($"Rooms: notice about {roomId} ({kind}) {(asked ? "asked for" : "taken back")}.");
        RoomAlertsChanged();
    }

    /// <summary>The button is in two places, the room's row and the Friends window, and says the same in both.</summary>
    private void RoomAlertsChanged()
    {
        RerenderRoomsFromCache();
        _socialWindow?.RefreshPresence();
    }

    private Button BuildWriteButton(LobbyHost host)
    {
        var words = Strings.Format("RmWriteTo", RoomPeople.NameOf(host));
        var mark = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M20 2H4c-1.100 0-1.990.9-1.990 2L2 22l4-4h14c1.100 0 2-.9 2-2V4c0-1.100-.9-2-2-2zM9 11H7V9h2v2zm4 0h-2V9h2v2zm4 0h-2V9h2v2z"),
            Fill = Rm("RmTextHost"), Stretch = Stretch.Uniform, Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center,
        };
        // Between 900 and 1100 the words would send the button to a line of its own.
        var spelled = _roomWidthClass != 1;
        var button = RoomPanelButton(spelled ? words : "", mark, "RoomWrite:" + host.Id);
        AutomationProperties.SetName(button, words);
        button.ToolTip = TooltipHelper.Wrap(words);
        button.Click += (_, _) =>
        {
            if (_demoRooms) DemoRoomsSay(words);
            else OpenSocialFromCard(new SocialPerson { UserId = host.Id, Login = host.DiscordUsername, DisplayName = RoomPeople.NameOf(host), AvatarUrl = host.AvatarUrl });
        };
        return button;
    }

    // ---- Who to call to the viewer's own room ----

    /// <summary>How many free players a room of the viewer's names. The whole list is under "Invite", in the
    /// room's window.</summary>
    internal const int FreeShown = 3;

    /// <summary>Connected, in no room and in no game, friends first: who to call to the room the viewer is
    /// waiting in. Nobody for any other room.</summary>
    private IReadOnlyList<LobbyHost> FreeToInvite(LobbySummary lobby, RoomPeople people)
    {
        if (lobby is QueueSearcherRow || people.Free == 0 || lobby.Status == "in_game" || !IsHostedByMe(lobby)) return Array.Empty<LobbyHost>();
        if (!_demoRooms && lobby.Id != _session?.CurrentLobbyId) return Array.Empty<LobbyHost>();
        var inside = people.Players.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        return FreePlayers().Where(u => !inside.Contains(u.UserId)).Take(FreeShown).Select(HostLike).ToList();
    }

    /// <summary>Who is connected and could come to a room now, friends first.</summary>
    private IEnumerable<OnlinePlayer> FreePlayers()
    {
        var me = ViewerInRooms()?.Id;
        return _globalOnlineUsers.Where(u => !string.IsNullOrEmpty(u.UserId) && u.UserId != me && u.Status == "idle" && string.IsNullOrEmpty(u.LobbyId))
            .OrderByDescending(u => IsFriendInRooms(u.UserId));
    }

    private FrameworkElement BuildInvitations(IReadOnlyList<LobbyHost> free)
    {
        var line = new FlexPanel { GapX = 6, GapY = 6 };
        line.Add(RoomText(Strings.Get("RmFreeNow"), "RmButtonSize", "RmTextLabel"));
        var solo = new LobbySummary { MaxPlayers = 2 };
        foreach (var p in free)
        {
            var box = BuildPersonBox(p, solo, "RmRowBg");
            box.Padding = new Thickness(8, 0, 5, 0);
            var end = BuildInviteEnd(p, 26);
            end.Margin = new Thickness(6, 0, 0, 0);
            ((StackPanel)box.Child).Children.Add(end);
            line.Add(box);
        }
        return line;
    }

    /// <summary>"Invite", or "Invited" once they were called.</summary>
    private FrameworkElement BuildInviteEnd(LobbyHost p, double height)
    {
        if (InvitedToRoom(p.Id))
        {
            var done = RoomText(Strings.Get("RmInvited"), "RmSmallSize", "RmTextGreen", FontWeights.SemiBold);
            done.Margin = new Thickness(6, 0, 6, 0);
            return done;
        }
        var button = new Button { Content = Strings.Get("RmInvite"), Height = height, Padding = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(FrameworkElement.StyleProperty, "RmListButton");
        button.SetResourceReference(Control.FontSizeProperty, "RmSmallSize");
        AutomationProperties.SetAutomationId(button, "RoomInvite:" + p.Id);
        AutomationProperties.SetName(button, Strings.Format("RmInviteName", RoomPeople.NameOf(p)));
        button.Click += (_, _) => _ = InviteFromRoomsAsync(p);
        return button;
    }
}
