using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// "‹ Back to Matches" (design 168 F). What is kept and forgotten is <see cref="ReturnTrail"/>'s; here is
/// what each page has to have put back: what was filtered, what was open and how far down.
/// </summary>
public partial class MultiplayerTab
{
    private readonly ReturnTrail _trail = new();

    /// <summary>The way back, for the window that holds the tab: its Library shows the same button.</summary>
    internal ReturnTrail Trail => _trail;

    /// <summary>The Library as it is, while it is what is on screen.</summary>
    private Func<ReturnStop?>? _libraryStop;

    /// <summary>
    /// Follows a link to another page: what is on screen is kept to come back to, and the launcher's own
    /// window comes to the front when the link was somewhere else, as in a profile.
    /// </summary>
    private void Jump(Action go)
    {
        _trail.Leave(_libraryStop?.Invoke() ?? CapturePage());
        // The page is under it, and it lets nothing be pressed there.
        _myTeams?.Close();
        if (!IsVisible || Window.GetWindow(this) is { IsActive: false }) _bringMultiplayerToFront?.Invoke();
        go();
    }

    /// <summary>Back to the page before the last link. False when there is none.</summary>
    internal bool GoBack()
    {
        if (_trail.Last is not { } stop) return false;
        if (stop.Page != ReturnPage.Library && !IsVisible) _bringMultiplayerToFront?.Invoke();
        return _trail.Back();
    }

    private void ReturnButton_Click(object sender, RoutedEventArgs e) => GoBack();

    /// <summary>Once what was just drawn has its size: before that there is nowhere to scroll to.</summary>
    private void WhenLaidOut(Action then) => Dispatcher.BeginInvoke(then, DispatcherPriority.Loaded);

    // ---------------------------------------------------------------- the pages

    private ReturnStop CapturePage() => _activeSubtab switch
    {
        Subtab.Tournaments => CaptureTournaments(),
        Subtab.Ranking when _rankingMode == RankingMode.Matches => CaptureMatches(),
        Subtab.Ranking => CaptureRanking(),
        Subtab.Stats => CaptureStats(),
        _ => CaptureRooms(),
    };

    private void ShowPage(Subtab page)
    {
        _activeSubtab = page;
        UpdateSubtabHighlights();
        RefreshFromSession();
    }

    private ReturnStop CaptureRooms()
    {
        var (search, filter, open, at) = (RoomSearchBox.Text, _roomFilter, _openRoomId, RoomsListScroll.VerticalOffset);
        return new(ReturnPage.Rooms, () =>
        {
            (_roomFilter, _openRoomId) = (filter, open);
            // Its own handler draws the list again.
            RoomSearchBox.Text = search;
            ShowRooms();
            RerenderRoomsFromCache();
            WhenLaidOut(() => RoomsListScroll.ScrollToVerticalOffset(at));
        });
    }

    private ReturnStop CaptureTournaments()
    {
        var (id, detail, tie, filter, search, listOpen) = (_selectedTournamentId, _tournamentDetail, _selectedMatchId, _tournamentFilter, _tournamentQuery, _tournamentListOpen);
        TournamentTab? tab = id != null && _tournamentTabs.TryGetValue(id, out var t) ? t : null;
        int? round = id != null && _tournamentRound.TryGetValue(id, out var r) ? r : null;
        var at = _bracketScroll is { } b ? new Point(b.HorizontalOffset, b.VerticalOffset) : default;
        return new(id == null ? ReturnPage.Tournaments : ReturnPage.Tournament, () =>
        {
            (_selectedTournamentId, _tournamentDetail, _selectedMatchId) = (id, detail, tie);
            (_tournamentFilter, _tournamentQuery, _tournamentListOpen) = (filter, search, listOpen);
            if (id != null && tab is { } was) _tournamentTabs[id] = was;
            if (id != null && round is { } on) _tournamentRound[id] = on;
            ShowPage(Subtab.Tournaments);
            RenderTournamentsTab();
            _ = RefreshTournamentsAsync();
            WhenLaidOut(() =>
            {
                _bracketScroll?.ScrollToHorizontalOffset(at.X);
                _bracketScroll?.ScrollToVerticalOffset(at.Y);
            });
        });
    }

    private ReturnStop CaptureRanking()
    {
        var (mode, month, friends) = (_rankingMode, _rankingMonthShown, _rankingFriends);
        var (rows, latest, highlights) = (RankingRowsScroll.VerticalOffset, RankingHistoryScroll.VerticalOffset, RankingHighlightsView.VerticalOffset);
        return new(mode == RankingMode.Highlights ? ReturnPage.Highlights : ReturnPage.Ranking, () =>
        {
            (_rankingMode, _rankingMonthShown, _rankingFriends) = (mode, month, friends);
            ShowPage(Subtab.Ranking);
            WhenLaidOut(() =>
            {
                RankingRowsScroll.ScrollToVerticalOffset(rows);
                RankingHistoryScroll.ScrollToVerticalOffset(latest);
                RankingHighlightsView.ScrollToVerticalOffset(highlights);
            });
        });
    }

    private ReturnStop CaptureMatches()
    {
        var asked = MatchesQuery;
        var items = _matchesItems.ToList();
        var (cursor, total, loaded, fetched, stale, demoAt) = (_matchesCursor, _matchesTotal, _matchesLoaded, _matchesFetchedUtc, _matchesStale, _matchesDemoOffset);
        double at = MatchesScroll.VerticalOffset;
        return new(ReturnPage.Matches, () =>
        {
            (_matchesQuery, _matchesReplayOnly, _matchesModId, _matchesSort) = (asked.Query, asked.ReplayOnly, asked.ModId, asked.Sort);
            (_matchesDays, _matchesKind, _matchesDecidedOnly, _matchesMap, _matchesCiv) = (asked.Days, asked.Kind, asked.DecidedOnly, asked.Map, asked.Civ);
            MatchesSearchBox.Text = asked.Query;
            _matchesSearchTimer?.Stop();
            // The pages that were read, as they were: asked for again they would be the first one alone, and
            // the place on the list would be gone. An answer on its way is to another question.
            _matchesGeneration++;
            _matchesItems.Clear();
            _matchesItems.AddRange(items);
            (_matchesCursor, _matchesTotal, _matchesLoaded, _matchesFetchedUtc, _matchesStale, _matchesDemoOffset) = (cursor, total, loaded, fetched, stale, demoAt);
            _matchesLoading = false;
            _matchesFailure = null;
            _matchesPaintKey = null;
            _rankingMode = RankingMode.Matches;
            ShowPage(Subtab.Ranking);
            WhenLaidOut(() => MatchesScroll.ScrollToVerticalOffset(at));
        });
    }

    private ReturnStop CaptureStats()
    {
        var chosen = (_statsModId, _statsMode, _statsCivOpen, _statsRival, _statsHomeOffset);
        var shown = (_statsAsList, _statsListAll, _statsOwnVersion, _statsSameSide, _statsCompare, _statsSort, _statsSortDescending, _statsMapsExpanded);
        var data = (_statsCommunity, _civStats, _matchups, _deckStats, _statsGames);
        var read = (_statsCommunityFetchedUtc, _civStatsFetchedUtc, _matchupsFetchedUtc, _deckStatsFetchedUtc);
        double at = StatsScroll.VerticalOffset;
        return new(_statsCivOpen == null ? ReturnPage.Stats : ReturnPage.Civ, () =>
        {
            (_statsModId, _statsMode, _statsCivOpen, _statsRival, _statsHomeOffset) = chosen;
            (_statsAsList, _statsListAll, _statsOwnVersion, _statsSameSide, _statsCompare, _statsSort, _statsSortDescending, _statsMapsExpanded) = shown;
            (_statsCommunity, _civStats, _matchups, _deckStats, _statsGames) = data;
            (_statsCommunityFetchedUtc, _civStatsFetchedUtc, _matchupsFetchedUtc, _deckStatsFetchedUtc) = read;
            _statsLoadFailed = _civStatsFailed = _matchupsFailed = _deckStatsFailed = false;
            _activeSubtab = Subtab.Stats;
            UpdateSubtabHighlights();
            RefreshFromSession();
            RenderStatsTab();
            ScrollStatsTo(at);
            WhenLaidOut(() => StatsScroll.ScrollToVerticalOffset(at));
            // What had not arrived when the page was left, and what is old by now.
            RefreshStatsForMod();
            if (_statsCivOpen is { } civ) _ = EnsureStatsCivAsync(civ);
        });
    }

    // ---------------------------------------------------------------- the button on the line of the tabs

    private const double RoomSearchWidth = 280, RoomSearchNarrowest = 190;

    private void ShowReturn()
    {
        ReturnButton.Say(_trail.Label);
        FitReturn();
    }

    /// <summary>
    /// With its words where there is room between the tabs and what is at the right; the arrow alone where
    /// there is not; and where not even that fits, the search gives it the room. Everything is worked out
    /// from the width of the bar, which none of it changes.
    /// </summary>
    private void FitReturn()
    {
        double bar = SubBar.ActualWidth - SubBar.Padding.Left - SubBar.Padding.Right;
        if (bar <= 0) return;
        double search = RoomSearchWidth;
        if (ReturnButton.Visibility == Visibility.Visible)
        {
            SubtabsRow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            CreateRoomButton.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bool tools = RoomSearchField.Visibility == Visibility.Visible;
            var (whole, arrow) = ReturnButton.Widths();
            double room = bar - SubtabsRow.DesiredSize.Width - ReturnButton.Margin.Left;
            if (tools) room -= CreateRoomButton.DesiredSize.Width + RoomSearchWidth + RoomSearchField.Margin.Right + ReturnGap;
            ReturnButton.Shape(words: room >= whole);
            if (tools && room < arrow) search = Math.Max(RoomSearchNarrowest, RoomSearchWidth - (arrow - room));
            ReturnButton.Margin = new Thickness(12, 0, tools ? ReturnGap : 0, 0);
        }
        if (RoomSearchField.Width != search) RoomSearchField.Width = search;
    }

    private const double ReturnGap = 10;
}
