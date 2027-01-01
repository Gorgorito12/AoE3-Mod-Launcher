using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The rooms card (design 150): its title with the filters, and the one renderer of what is under them.
/// The list is drawn by key (<see cref="KeyedPanel"/>): it is read again every few seconds, and a row whose
/// facts did not change keeps its element, and with it the pointer, the focus, the open room and a password
/// half typed.
/// </summary>
public partial class MultiplayerTab
{
    // ---- Its size ----

    /// <summary>
    /// The columns, faces and gaps of the list as it is on screen, from
    /// <see cref="RoomsTableLayout"/>. The headings and every row read this one, so they cannot drift
    /// apart. It ALWAYS holds a usable table: rows can be built from a cached answer before the card has
    /// been measured.
    /// </summary>
    private RoomsTable _roomTable = RoomsTableLayout.Resolve(900, 1, ping: false);

    /// <summary>Counts the tables, so a row's key changes with its columns.</summary>
    private int _roomTableEpoch;

    /// <summary>Whether <see cref="ApplyRoomColumns"/> has measured the card yet. False makes the next call
    /// draw whatever it finds.</summary>
    private bool _roomColumnsApplied;

    /// <summary>What depends on the card's width besides the columns: how much the open room says.</summary>
    private int _roomWidthClass;

    /// <summary>How tall the window is, as far as the rows care.</summary>
    private RoomsHeight _roomsHeight;

    private double RoomsCardWidth() => RoomsBlock?.ActualWidth ?? 0;

    /// <summary>A row's height and the gap under it: roomier on a tall screen.</summary>
    private double RoomRowHeight => (double)FindResource(_roomsHeight.Roomy ? "MpRoomRowHeightTall" : "MpRoomRowHeight");
    private double RoomRowSpacing => _roomsHeight.Roomy ? 6 : 4;

    /// <summary>
    /// Pick the columns for the card's width and, when the answer changed, draw the rows again. Only then:
    /// dragging the window's edge raises this per pixel. The width is the card's own, already in the units
    /// <see cref="UiScale"/> lays this tab out in, and nothing the list holds can change it.
    /// </summary>
    private void ApplyRoomColumns()
    {
        var width = RoomsCardWidth();
        if (width <= 0) return;   // not laid out yet; the next SizeChanged will do it

        var resolved = RoomsTableLayout.Resolve(width, TextScale.CurrentFactor, HostPingColumnShown, _roomColumnsApplied ? _roomTable : null);
        var widthClass = RoomsTableLayout.WidthClass(width, _roomColumnsApplied ? _roomWidthClass : null);
        SetVisibility(RoomsUpdatedText, RoomsTableLayout.SaysWhenUpdated(width));
        FitRadminNotice(width);
        if (_roomColumnsApplied && resolved.SameAs(_roomTable) && widthClass == _roomWidthClass) return;

        if (!_roomColumnsApplied || !resolved.SameAs(_roomTable)) _roomTableEpoch++;
        _roomColumnsApplied = true;
        _roomTable = resolved;
        _roomWidthClass = widthClass;
        RerenderRoomsFromCache();
    }

    /// <summary>The page's height decides the rows' (47 or 58), the cards' padding and whether the last
    /// matches of an open room are shown at once. The page is as tall as the window lets it, whatever is in
    /// it, so this cannot answer itself.</summary>
    private void ApplyRoomsHeight()
    {
        if (!(RoomsView.ActualHeight > 0)) return;
        var now = RoomsHeight.Of(RoomsView.ActualHeight + RoomsHeight.Chrome, _roomsHeight);
        if (now == _roomsHeight) return;
        _roomsHeight = now;
        PadRoomsCard();
        _quickCardKey = null;
        RerenderRoomsFromCache();
        RenderQuickCard();
        QueueActivityLayout();
    }

    /// <summary>The card's own padding (design 150): 14 at the sides, and little above and below the list.</summary>
    private void PadRoomsCard()
        => RoomsBlock.Padding = _roomsHeight.Roomy ? new Thickness(14, 11, 14, 8) : new Thickness(14, 8, 14, 3);

    // ---- The list ----

    /// <summary>The Radmin notice is one line (design 150): on a narrow card its link says "Help". With the
    /// assistant turned off in the settings there is no link.</summary>
    private void FitRadminNotice(double width)
    {
        RadminShowStepsButton.Content = Strings.Get(width is > 0 and < 900 ? "RmRadminHelpShort" : "RmRadminHelp");
        AutomationProperties.SetName(RadminShowStepsButton, Strings.Get("RmRadminHelp"));
    }

    private readonly KeyedPanel _roomPieces = new();

    /// <summary>The filter chosen over the list. Not saved: it is a look, not a preference.</summary>
    private RoomFilter _roomFilter;

    /// <summary>The row a typed code draws is on screen, so the list has something to redraw even before the
    /// first answer.</summary>
    private bool _codeRowShown;

    /// <summary>
    /// THE ONE renderer of the rooms list, for an answer of the server and for everything done here
    /// (typing, a filter, opening a room, a new width).
    ///
    /// <para>There used to be two, and they disagreed: the network path built the rows without the search,
    /// so a poll threw away whatever somebody had typed the moment any room changed.</para>
    /// </summary>
    private void RenderRoomRows(IReadOnlyList<LobbySummary>? all)
    {
        var code = _roomCodeQuery;
        _codeRowShown = false;
        if (all == null && code == null)
        {
            // Nothing read yet, and the typed code is gone: back to what the list was saying.
            if (_offlineMode || _roomsFetchFailed) ShowRoomsProblem(offline: _offlineMode);
            else ShowRoomGhosts();
            return;
        }

        _myRoomRowKey = MyRoomRowKey();
        // A list to draw means the problem message, if any, is over.
        RoomsErrorBox.Visibility = Visibility.Collapsed;
        // The players searching in the server's queue are rows too, under the same rule (Matchmaking.cs).
        var rooms = (all ?? Array.Empty<LobbySummary>()).Concat(SearcherRows()).ToList();
        ForgetGoneRooms(rooms);

        var offered = RoomFilterRule.Offered(_social != null || _demoRooms);
        if (!offered.Contains(_roomFilter)) _roomFilter = RoomFilter.All;
        // By what the viewer can DO (RoomActionRule.Rank), in the server's order inside each rank: the
        // sort is stable. Search and filter first, then rank.
        var ordered = RoomSearchFilter.Apply(rooms, _roomsQuery, id => ResolveModDisplayName(id))
            .Where(l => RoomFilterRule.Keeps(_roomFilter, l, FriendInside))
            .Select(l => (Room: l, Action: RoomActionRule.Decide(RoomFactsOf(l))))
            .OrderBy(x => RoomActionRule.Rank(x.Action))
            .ToList();

        // A listed room whose id IS the code is already on screen with its own Join; a second row for it
        // would be the same door drawn twice.
        if (code != null && ordered.Any(x => string.Equals(x.Room.Id, code, StringComparison.OrdinalIgnoreCase))) code = null;
        _codeRowShown = code != null;

        var empty = rooms.Count == 0 && code == null;
        SetVisibility(RoomsSectionHeader, rooms.Count > 0);
        SetVisibility(RoomsEmptyState, empty);
        RoomsListPanel.TwoColumns = _roomTable.TwoColumns;

        // Names line up under each other, so the badge's place is the same on every row.
        _hostBadges = ordered.Any(x => x.Room.Host is { } h && BadgeInRoom(h, x.Room)?.Kind == BadgeKind.Team) ? BadgeKind.Team : BadgeKind.Solo;

        var pieces = new List<Piece>();
        if (code != null) pieces.Add(new(KeyedPanel.KeyOf("code", code, _offlineMode), () => RoomsFlowPanel.Full(BuildJoinCodeRow(code))));
        if (ordered.Count == 0 && rooms.Count > 0 && code == null)
            pieces.Add(new(KeyedPanel.KeyOf("none", _roomsQuery, rooms.Count), () => RoomsFlowPanel.Full(BuildNoneFound(rooms.Count))));
        RoomGroup? group = null;
        foreach (var (lobby, action) in ordered)
        {
            var g = RoomActionRule.GroupOf(action);
            if (g != group)
            {
                var count = ordered.Count(o => RoomActionRule.GroupOf(o.Action) == g);
                var first = group == null;
                pieces.Add(new(KeyedPanel.KeyOf("group", g, count, first, _roomTableEpoch), () => BuildRoomGroupHeading(g, count, first)));
                group = g;
            }
            pieces.Add(new(RowKey(lobby, action), () => BuildRoomCard(lobby, 0)));
            if (lobby.Id == _openRoomId) pieces.Add(new(OpenRoomKey(lobby, action), () => BuildOpenRoom(lobby, action)));
        }
        if (empty) RefreshRoomsEmptyText();
        _roomPieces.Redraw(RoomsListPanel, pieces);
        RoomsShown = ordered.Count;
        DrawRoomFilters(rooms, offered);
        RenderQuickCard();

        // Rooms the filter hid were still SEEN: without this, clearing the search would flash every one of
        // them as new. After the rows are built, so a genuinely new room in this very pass still flashes.
        foreach (var l in rooms)
            if (!string.IsNullOrEmpty(l.Id)) _knownRoomIds.Add(l.Id);

        // The column's split depends on how many rows there are now (57b keeps four).
        QueueActivityLayout();
    }

    /// <summary>How many rooms the list shows, for the split of the column: its children are headings and
    /// panels too.</summary>
    internal int RoomsShown { get; private set; }

    /// <summary>
    /// Draw the list again from what is in hand, with no request: a letter typed, a filter, a room opened.
    /// The render signature is left alone, so the next quiet poll can still skip its work.
    /// </summary>
    private void RerenderRoomsFromCache()
    {
        // Nothing fetched yet: the ghosts (or the sign-in gate) are what belongs on screen — EXCEPT a
        // typed code, whose row needs no list at all, and taking that row away again. A private room is
        // never in the list, which is the usual reason somebody has a code.
        if (_lastBrowserList == null && _roomCodeQuery == null && !_codeRowShown) return;
        // Offline the card says so instead of rooms it cannot keep current (86e); a code still has its row,
        // disabled.
        if (_offlineMode && _roomCodeQuery == null)
        {
            ShowRoomsProblem(offline: true);
            return;
        }
        RenderRoomRows(_lastBrowserList);
    }

    /// <summary>A room that closed takes its open panel, its clocks and its ping with it.</summary>
    private void ForgetGoneRooms(IReadOnlyList<LobbySummary> rooms)
    {
        var there = rooms.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in _roomTicks.Keys.Where(id => !there.Contains(id)).ToList()) _roomTicks.Remove(id);
        foreach (var id in _hostPingCells.Keys.Where(id => !there.Contains(id)).ToList()) _hostPingCells.Remove(id);
        if (_openRoomId == null || there.Contains(_openRoomId)) return;
        _openRoomId = null;
        _pastShown = null;
        _passwordProblemKey = null;
        _passwordField = null;
    }

    /// <summary>Whether somebody the viewer knows, or the viewer, is in a room: what "With friends" keeps.</summary>
    private bool FriendInside(LobbySummary lobby)
        => RoomFactsOf(lobby).Mine || PeopleOf(lobby) is var people && people.Players.Concat(people.Watchers).Any(p => IsFriendInRooms(p.Id));

    /// <summary>Everything a row shows, for its key. Its minutes are not here: they are written in place
    /// (<see cref="RoomTick"/>).</summary>
    private string RowKey(LobbySummary lobby, RoomAction action)
    {
        var facts = RoomFactsOf(lobby);
        var people = PeopleOf(lobby);
        var searcher = (lobby as QueueSearcherRow)?.Searcher;
        return KeyedPanel.KeyOf("row", RoomSignature(lobby), action, facts, searcher?.Kind, searcher?.Rating, _roomTableEpoch, RoomRowHeight, _hostBadges,
            TextScale.CurrentFactor, RankBadge.ReducedEffects, lobby.Id == _openRoomId, _roomAlerts.Has(lobby.Id),
            string.Join(",", people.Players.Select(p => p.Id + (IsFriendInRooms(p.Id) ? "+" : ""))),
            string.Join(",", people.Watchers.Select(p => p.Id)), people.UnknownWatching, people.FreeToWatch, ResolveRoomModIcon(ModRegistry.Find(lobby.ModId)) != null);
    }

    // ---- Its header ----

    private readonly Dictionary<RoomFilter, (RadioButton Button, TextBlock Name, TextBlock Count)> _roomFilterButtons = new();

    /// <summary>The filters with how many rooms each keeps, counted over the whole list and never over the
    /// search. The buttons are made once and written in place, so the one under the pointer stays there.</summary>
    private void DrawRoomFilters(IReadOnlyList<LobbySummary> rooms, IReadOnlyList<RoomFilter> offered)
    {
        var counts = RoomFilterRule.Counts(rooms, FriendInside);
        foreach (var filter in Enum.GetValues<RoomFilter>())
        {
            if (!_roomFilterButtons.TryGetValue(filter, out var made))
            {
                var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
                var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0), FontFamily = MonoFont, FontWeight = FontWeights.SemiBold };
                count.SetResourceReference(TextBlock.FontSizeProperty, "RmCountSize");
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(name);
                line.Children.Add(count);
                var button = new RadioButton { Content = line, GroupName = "RoomFilters", Margin = new Thickness(_roomFilterButtons.Count == 0 ? 0 : 2, 0, 0, 0) };
                button.SetResourceReference(StyleProperty, "RmFilterButton");
                AutomationProperties.SetAutomationId(button, "RoomFilter:" + filter);
                button.Checked += (_, _) =>
                {
                    if (_roomFilter == filter) return;
                    _roomFilter = filter;
                    RerenderRoomsFromCache();
                };
                RoomsFilters.Children.Add(button);
                _roomFilterButtons[filter] = made = (button, name, count);
            }
            var label = Strings.Get(RoomFilterRule.LabelKey(filter));
            var on = filter == _roomFilter;
            if (made.Name.Text != label) made.Name.Text = label;
            made.Count.Text = counts[filter].ToString(Strings.Culture);
            made.Count.Foreground = Rm(on ? "RmFilterCountOn" : "RmFilterCount");
            AutomationProperties.SetName(made.Button, Strings.Format("RmFilterName", label, counts[filter]));
            SetVisibility(made.Button, offered.Contains(filter));
            if (made.Button.IsChecked != on) made.Button.IsChecked = on;
        }
    }

    /// <summary>A search or a filter that leaves nothing says so and gives the way back. An empty list would
    /// read as "there are no rooms".</summary>
    private FrameworkElement BuildNoneFound(int rooms)
    {
        var words = RoomText(string.IsNullOrWhiteSpace(_roomsQuery) ? Strings.Get("RmNone") : Strings.Format("RmNoneQuery", _roomsQuery.Trim()),
            "RmNoneSize", "RmTextStrong", FontWeights.SemiBold);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        var clear = new Button { Content = rooms == 1 ? Strings.Get("RmNoneClearOne") : Strings.Format("RmNoneClear", rooms), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        clear.SetResourceReference(StyleProperty, "RmListButton");
        AutomationProperties.SetAutomationId(clear, "RoomsShowAll");
        clear.Click += (_, _) => ShowAllRooms();
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        box.Children.Add(words);
        box.Children.Add(clear);
        return new Grid { MinHeight = 120, Children = { box } };
    }

    private void ShowAllRooms()
    {
        _roomFilter = RoomFilter.All;
        // Clearing the box draws the list; with nothing typed, only the filter changed.
        if (RoomSearchBox.Text.Length > 0) RoomSearchBox.Text = "";
        else RerenderRoomsFromCache();
    }

    private void RoomSearchClear_Click(object sender, RoutedEventArgs e)
    {
        RoomSearchBox.Text = "";
        RoomSearchBox.Focus();
    }

    /// <summary>
    /// "Join the room SJMD9J6W": the first row when what is typed is a room's code. Drawn whether or not
    /// the room is in the list: a private one never is, and that is the usual reason somebody has a code.
    /// </summary>
    private Border BuildJoinCodeRow(string code)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var mark = RoomText("#", "RmListTitleSize", "MpActionText", FontWeights.Bold, mono: true);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        grid.Children.Add(new Border { Width = RoomIconSize, Height = RoomIconSize, CornerRadius = new CornerRadius(8), Background = Rm("RmCodeTile"), Child = mark });

        var title = RoomText("", "RmNameSize", "RmTextStrong", FontWeights.SemiBold);
        // The sentence is split at its {0} so the code can be in the figures' font inside it: two half
        // sentences could not be translated.
        var parts = Strings.Get("MpRoomsJoinCodeRow").Split(new[] { "{0}" }, 2, StringSplitOptions.None);
        if (parts[0].Length > 0) title.Inlines.Add(new Run(parts[0]));
        title.Inlines.Add(new Run(code) { FontFamily = MonoFont });
        if (parts.Length > 1 && parts[1].Length > 0) title.Inlines.Add(new Run(parts[1]));
        var hint = RoomText(Strings.Get("MpRoomsJoinCodeHint"), "RmSmallSize", "RmTextLabel");
        hint.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        words.Children.Add(title);
        words.Children.Add(hint);
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);

        // Offline it is disabled, with the reason on its tooltip.
        var join = new Button { Content = Strings.Get("RmActJoin"), IsEnabled = !_offlineMode, ToolTip = _offlineMode ? _offlineNeedsInternet : null };
        join.SetResourceReference(StyleProperty, "RmListButtonPrimary");
        AutomationProperties.SetAutomationId(join, "RoomJoinCode");
        join.Click += (_, _) => SubmitRoomCode(code);
        Grid.SetColumn(join, 2);
        grid.Children.Add(join);
        return new Border
        {
            Child = grid, MinHeight = 47, Margin = new Thickness(0, 0, 0, 9), Padding = new Thickness(9, 4, 9, 4), CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1), Background = Rm("RmCodeBg"), BorderBrush = Rm("RmCodeRim"), Tag = "JoinCodeRow",
        };
    }

    // ---- What stands in for the list ----

    /// <summary>Empty the list of rooms and of everything that depends on them, before a message or the
    /// ghosts take its place.</summary>
    private void ClearRoomList()
    {
        _roomPieces.Forget(RoomsListPanel);
        RoomsListPanel.TwoColumns = false;
        RoomsShown = 0;
        _roomTicks.Clear();
        _hostPingCells.Clear();
        RoomsEmptyState.Visibility = Visibility.Collapsed;
        RoomsErrorBox.Visibility = Visibility.Collapsed;
        SetVisibility(RoomsSectionHeader, false);
    }

    /// <summary>"Loading rooms…", while the first answer is on its way.</summary>
    private void ShowRoomGhosts()
    {
        ClearRoomList();
        foreach (var ghost in BuildRoomGhosts()) RoomsListPanel.Children.Add(ghost);
        RoomsShown = GhostShares.Length;
    }

    /// <summary>
    /// The list could not be loaded, or there is no connection (86d / 86e): the rows and the empty notice
    /// give way to one centred message with Retry, and offline with the way to what still works. The next
    /// successful load takes it down.
    /// </summary>
    private void ShowRoomsProblem(bool offline)
    {
        ClearRoomList();
        RoomsErrorTitle.Text = Strings.Get(offline ? "RmOfflineTitle" : "RmErrorTitle");
        RoomsErrorTitle.Foreground = Rm(offline ? "RmTextStrong" : "RmPingSlow");
        RoomsErrorText.Text = Strings.Get(offline ? "RmOfflineBody" : "RmErrorBody");
        RoomsErrorRetry.Content = Strings.Get("RmRetry");
        RoomsErrorLibrary.Content = Strings.Get("QcLibrary");
        SetVisibility(RoomsErrorLibrary, offline);
        RoomsErrorBox.Visibility = Visibility.Visible;
        UpdateRoomsUpdatedLabel();
        QueueActivityLayout();
    }

    private void RoomsErrorLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (_getActiveProfile?.Invoke() is { } mod) GoToLibrary(mod);
    }
}
