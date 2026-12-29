using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The profile's History (designs 140 and 153): which matches, four figures about them, and the matches in
/// stretches of time, each a line that opens in place with who played, what it cost each of them and the
/// recording.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The <c>Tag</c> of the section, of a match's reason for not counting and of its "· 40 %".</summary>
    internal const string ProfileHistoryTag = "ProfileHistory", HistoryReasonTag = "HistoryReason", HistoryFarmTag = "HistoryFarmPct",
        HistoryUncountedTag = "HistoryUncounted", HistoryTournamentTag = "HistoryTournament", HistoryStripTag = "HistoryStrip",
        HistoryMarkTag = "HistoryMark", HistoryKindTag = "HistoryKind", HistoryRankTag = "HistoryRank", HistoryOlderTag = "HistoryOlder";

    private HistoryKind _historyKind;
    private HistoryPick? _historyPick;
    private string _historySearch = "";
    private int _historyTake = ProfileHistoryView.Page;

    /// <summary>The box of the search, one for as long as the launcher runs: the page is rebuilt whole on every
    /// datum, and a new box would lose what is half written, the caret and the focus.</summary>
    private TextBox? _historySearchBox;

    /// <summary>Draws the chips, the strip and the list again on the page that is up, and nothing else.</summary>
    private Action? _historyFill;

    /// <summary>The match that is open, and how to close its row without drawing the page again.</summary>
    private string? _historyOpen;

    private Action? _historyClose;

    /// <summary>Set by whoever led here: the open match is brought into view once the page is laid out.</summary>
    private bool _historyReveal;

    /// <summary>The History, on what a card was about.</summary>
    private void OpenHistory(HistoryPick? pick = null)
    {
        ShowAllHistory();
        _historyPick = pick;
        OpenProfileSection(ProfileSection.History);
    }

    /// <summary>The History with one match open.</summary>
    private void OpenHistoryMatch(string matchId)
    {
        ShowHistoryMatch(matchId);
        OpenProfileSection(ProfileSection.History);
    }

    private void ShowHistoryMatch(string matchId)
    {
        ShowAllHistory();
        _historyOpen = matchId;
        _historyReveal = true;
        // Every one the server sends, for the match can be the last: they may not be here yet.
        _historyTake = VersusView.HistoryPageSize;
    }

    /// <summary>
    /// A match somebody was led to is not in the page that is here. That page can be older than the match,
    /// so it is asked for again, once; and when it is still not there the History stays with nothing open,
    /// and says why when it was asked for by name.
    /// </summary>
    private void LookForHistoryMatch(IReadOnlyList<MatchHistoryRow> rows)
    {
        if (!_historyReveal || _historyOpen is not { } wanted || rows.Any(r => r.Id == wanted)) return;
        // One on its way is as new as another would be.
        if (HistoryOnItsWay)
        {
            _historyAskedFor = wanted;
            return;
        }
        if (_historyAskedFor != wanted && !ConnectivityState.IsOffline)
        {
            _historyAskedFor = wanted;
            AskHistoryAgain();
            // After this drawing, which is what called it.
            Dispatcher.BeginInvoke(new Action(() => { if (_historyOpen == wanted) RenderProfileTab(); }), System.Windows.Threading.DispatcherPriority.Background);
            return;
        }
        _historyOpen = null;
        _historyReveal = false;
        _historyOlder = _historySaysOlder;
    }

    private bool HistoryOnItsWay => _renderingOtherProfile
        ? _profileOther is { } other && _profileCache.Get(other.Id, DateTime.UtcNow).Loading : _isRefreshingHistory;

    /// <summary>The match the page was asked for again for.</summary>
    private string? _historyAskedFor;

    /// <summary>Whether to say that a match is older than what is kept, and that it is being said.</summary>
    private bool _historySaysOlder, _historyOlder;

    /// <summary>No filter, no search and nothing open.</summary>
    private void ShowAllHistory()
    {
        _historyKind = HistoryKind.All;
        _historyPick = null;
        _historySearch = "";
        _historyOpen = null;
        _historyReveal = false;
        _historyAskedFor = null;
        _historySaysOlder = _historyOlder = false;
        _historyTake = ProfileHistoryView.Page;
    }

    private void RenderProfileHistory(Panel page)
    {
        var host = new StackPanel { Tag = ProfileHistoryTag };
        page.Children.Add(host);
        _historyClose = null;
        _historyFill = null;

        if (_historyReveal && HistoryOnItsWay) _historyAskedFor = _historyOpen;
        var state = MatchHistoryView.SectionFor(_historyRows, _historyError, _isRefreshingHistory);
        if (state is HistorySection.Loading or HistorySection.Error || _historyRows is not { Count: > 0 } rows)
        {
            bool failed = state == HistorySection.Error;
            var stack = new StackPanel();
            stack.Children.Add(StatsProse(Strings.Get(state == HistorySection.Loading ? "MpHistoryLoading"
                // The exception's own text is in the log; on screen it would be nothing a player can act on.
                : failed ? "MpHistoryLoadFailed"
                : _renderingOtherProfile ? "MpProfileNoMatchesThem" : "MpHistoryEmpty"), "StatsBodySize"));
            if (failed) stack.Children.Add(ProfileRetry(AskHistoryAgain));
            host.Children.Add(ProfileGlass(stack, new Thickness(18, 16, 18, 16)));
            return;
        }
        EnsureProfileFlags();
        LookForHistoryMatch(rows);
        if (_historyOlder)
        {
            var older = StatsProse(Strings.Get("LinkMatchOlder"), "StatsProseSize", "StatsNote");
            older.Margin = new Thickness(2, 0, 0, 10);
            older.Tag = HistoryOlderTag;
            host.Children.Add(older);
        }

        // Everything the list is drawn from is taken now: it is drawn again on every letter of the search, and
        // by then the page's fields may be those of another player (TryRenderOtherProfile puts them back).
        var meId = ProfileViewerId;
        bool wide = ProfileLayout.HistoryWide(ProfileContentWidth, TextScale.CurrentFactor), own = !_renderingOtherProfile;
        bool hidden = !own && _cachedStanding?.RatingPrivate == true;
        var chips = new WrapPanel();
        var results = new StackPanel();
        host.Children.Add(BuildHistoryHead(chips, wide, own));
        host.Children.Add(results);

        void Fill()
        {
            var filtered = FillHistoryChips(chips, rows, meId);
            results.Children.Clear();
            _historyClose = null;
            FillHistoryResults(results, rows, filtered, meId, wide, own, hidden);
        }
        _historyFill = Fill;
        Fill();
    }

    /// <summary>The chips and, at the end of their line, the search; under them where the window is narrow.</summary>
    private FrameworkElement BuildHistoryHead(WrapPanel chips, bool wide, bool own)
    {
        var search = BuildHistorySearch(own);
        if (!wide)
        {
            var stack = new StackPanel();
            stack.Children.Add(chips);
            search.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(search);
            return stack;
        }
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(chips);
        search.Width = TextScale.Widened(236);
        search.Margin = new Thickness(12, 0, 0, 0);
        search.VerticalAlignment = VerticalAlignment.Top;
        line.Children.Add(WithColumn(search, 1));
        return line;
    }

    private Border BuildHistorySearch(bool own)
    {
        if (_historySearchBox is not { } box)
        {
            _historySearchBox = box = new TextBox { VerticalAlignment = VerticalAlignment.Center, MaxLength = 60 };
            box.SetResourceReference(StyleProperty, "WindowInputText");
            box.SetResourceReference(FontSizeProperty, "StatsProseSize");
            AutomationProperties.SetAutomationId(box, "Profile:History:Search");
            box.TextChanged += (_, _) =>
            {
                if (box.Text == _historySearch) return;
                _historySearch = box.Text;
                _historyTake = ProfileHistoryView.Page;
                _historyFill?.Invoke();
            };
            box.PreviewKeyDown += (_, e) =>
            {
                // Escape clears the search before it closes the window.
                if (e.Key != System.Windows.Input.Key.Escape || box.Text.Length == 0) return;
                e.Handled = true;
                box.Clear();
            };
        }
        (box.Parent as Panel)?.Children.Remove(box);
        if (box.Text != _historySearch) box.Text = _historySearch;
        AutomationProperties.SetName(box, Strings.Get(own ? "MpHistorySearchName" : "MpHistorySearchNameThem"));

        var line = new Grid();
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        line.Children.Add(SocialParts.Icon("M9 3.5a5.5 5.5 0 1 0 0 11a5.5 5.5 0 0 0 0-11M13.2 13.2l3.6 3.6", 13, "#7E93AF", 1.7));
        var hint = StatsText(Strings.Get("MpHistorySearch"), "StatsProseSize", "StatsNote", FontWeights.Normal);
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        hint.IsHitTestVisible = false;
        // The box draws its letters two units in, and the hint stands where they will be.
        hint.Margin = new Thickness(9, 0, 0, 0);
        box.Margin = new Thickness(7, 0, 0, 0);
        line.Children.Add(WithColumn(hint, 1));
        line.Children.Add(WithColumn(box, 1));
        var cross = new Path { Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"), StrokeThickness = 1.4, Width = 8, Height = 8 };
        cross.SetResourceReference(Shape.StrokeProperty, "StatsProse");
        var clear = new Button { Content = cross, Width = 20, Height = 20, ToolTip = TooltipHelper.Wrap(Strings.Get("MpHistorySearchClear")) };
        clear.SetResourceReference(StyleProperty, "MpBareButton");
        AutomationProperties.SetName(clear, Strings.Get("MpHistorySearchClear"));
        AutomationProperties.SetAutomationId(clear, "Profile:History:SearchClear");
        clear.Click += (_, _) =>
        {
            box.Clear();
            box.Focus();
        };
        line.Children.Add(WithColumn(clear, 2));
        void Say()
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            clear.Visibility = box.Text.Length == 0 ? Visibility.Hidden : Visibility.Visible;
        }
        // The box outlives this shell: the handler goes with it.
        TextChangedEventHandler told = (_, _) => Say();
        box.TextChanged += told;
        line.Unloaded += (_, _) => box.TextChanged -= told;
        Say();

        var shell = new Border
        {
            Child = line, MinHeight = Math.Round(32 * Math.Max(1, TextScale.CurrentFactor)), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 0, 6, 0), Cursor = System.Windows.Input.Cursors.IBeam,
        };
        shell.SetResourceReference(StyleProperty, "ProfileSearchShell");
        shell.MouseLeftButtonDown += (_, _) => box.Focus();
        return shell;
    }

    /// <summary>The kinds with how many matches each would leave, and what a card asked for as a chip that comes
    /// off.</summary>
    private IReadOnlyList<MatchHistoryRow> FillHistoryChips(WrapPanel chips, IReadOnlyList<MatchHistoryRow> rows, string? meId)
    {
        chips.Children.Clear();
        var picked = ProfileHistoryView.Filter(rows, HistoryKind.All, _historyPick, meId, _historySearch);
        void Choose(HistoryKind kind, HistoryPick? pick)
        {
            (_historyKind, _historyPick) = (kind, pick);
            _historyTake = ProfileHistoryView.Page;
            _historyFill?.Invoke();
        }
        foreach (var kind in ProfileHistoryView.Chips)
        {
            int count = kind == HistoryKind.All ? picked.Count : picked.Count(r => ProfileHistoryView.KindOf(r) == kind);
            string name = Strings.Get("MpHistoryKind" + kind);
            var words = new TextBlock();
            words.Inlines.Add(new Run(name));
            var number = new Run("\u00a0\u00a0" + count.ToString(CultureInfo.InvariantCulture)) { FontWeight = FontWeights.Normal };
            number.SetResourceReference(TextElement.ForegroundProperty, "ProfileTabCount");
            words.Inlines.Add(number);
            var chip = new Button { Content = words, Tag = _historyKind == kind ? "active" : null, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(13, 0, 13, 0) };
            chip.SetResourceReference(StyleProperty, "ProfileFilterChip");
            AutomationProperties.SetName(chip, name);
            AutomationProperties.SetAutomationId(chip, "Profile:History:" + kind);
            chip.Click += (_, _) => Choose(kind, _historyPick);
            chips.Children.Add(chip);
        }
        if (_historyPick is { } pick)
        {
            var inside = new StackPanel { Orientation = Orientation.Horizontal };
            inside.Children.Add(StatsText(pick.Label, "StatsProseSize", "ProfileGold", FontWeights.SemiBold));
            var cross = new Path { Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"), StrokeThickness = 1.4, Width = 8, Height = 8, Margin = new Thickness(9, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            cross.SetResourceReference(Shape.StrokeProperty, "ProfileGold");
            inside.Children.Add(cross);
            var chip = new Button { Content = inside, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(13, 0, 12, 0), ToolTip = TooltipHelper.Wrap(Strings.Get("MpHistoryPickClear")) };
            chip.SetResourceReference(StyleProperty, "ProfileFilterChip");
            chip.SetResourceReference(BackgroundProperty, "ProfileGoldFill");
            chip.SetResourceReference(BorderBrushProperty, "ProfileGoldRim");
            AutomationProperties.SetName(chip, pick.Label + ". " + Strings.Get("MpHistoryPickClear"));
            AutomationProperties.SetAutomationId(chip, "Profile:History:Pick");
            chip.Click += (_, _) => Choose(_historyKind, null);
            chips.Children.Add(chip);
        }
        return ProfileHistoryView.Filter(picked, _historyKind, null, meId);
    }

    private void FillHistoryResults(Panel host, IReadOnlyList<MatchHistoryRow> rows, IReadOnlyList<MatchHistoryRow> filtered, string? meId,
        bool wide, bool own, bool hidden)
    {
        if (ProfileHistoryView.SummaryOf(filtered, meId, hidden) is not { } summary)
        {
            var none = new StackPanel();
            none.Children.Add(StatsProse(Strings.Get("MpHistoryNone"), "StatsBodySize"));
            var all = ProfileLink("History:Reset", Strings.Get("MpHistoryNoneAll"), () => OpenHistory());
            all.HorizontalAlignment = HorizontalAlignment.Left;
            all.Margin = new Thickness(0, 8, 0, 0);
            none.Children.Add(all);
            var empty = ProfileGlass(none, new Thickness(18, 16, 18, 16));
            empty.Margin = new Thickness(0, 12, 0, 0);
            host.Children.Add(empty);
            return;
        }
        host.Children.Add(BuildHistoryStrip(summary, wide));

        foreach (var stretch in ProfileHistoryView.Stretches(filtered, _historyTake, DateTime.Today))
        {
            var head = new Grid { Margin = new Thickness(2, 16, 2, 8) };
            foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            head.Children.Add(StatsText(stretch.Title, "StatsBodySize", "StatsFigure", FontWeights.SemiBold));
            var rule = new Border { Height = 1, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            rule.SetResourceReference(Border.BackgroundProperty, "StatsHeadRule");
            head.Children.Add(WithColumn(rule, 1));
            head.Children.Add(WithColumn(StatsText(stretch.Tally, "StatsNoteSize", "StatsProse", FontWeights.Normal), 2));
            if (stretch.Moves.Words is { Length: > 0 } moved)
            {
                var points = StatsMono(moved, "StatsNoteSize", stretch.Moves.Down ? "StatsLoss" : "StatsWin", FontWeights.SemiBold);
                points.Margin = new Thickness(12, 0, 0, 0);
                head.Children.Add(WithColumn(points, 3));
            }
            host.Children.Add(head);
            foreach (var row in stretch.Rows)
            {
                var line = BuildHistoryRow(row, meId, wide, row.Id == _historyOpen, own);
                line.Margin = new Thickness(0, 0, 0, 6);
                host.Children.Add(line);
                if (_historyReveal && row.Id == _historyOpen)
                {
                    _historyReveal = false;
                    Dispatcher.BeginInvoke(new Action(() => line.BringIntoView()), System.Windows.Threading.DispatcherPriority.Loaded);
                }
            }
        }

        int left = filtered.Count - _historyTake;
        if (left > 0)
        {
            int next = Math.Min(left, ProfileHistoryView.Page);
            var more = new Button
            {
                Content = next == 1 ? Strings.Get("MpHistoryMoreOne") : Strings.Format("MpHistoryMore", next),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0), MinWidth = 0, Padding = new Thickness(13, 0, 13, 0),
            };
            more.SetResourceReference(StyleProperty, "WindowSecondaryButton");
            AutomationProperties.SetAutomationId(more, "Profile:History:More");
            more.Click += (_, _) =>
            {
                _historyTake += ProfileHistoryView.Page;
                _historyFill?.Invoke();
            };
            host.Children.Add(more);
        }
        else if (filtered.Count == rows.Count && rows.Count >= VersusView.HistoryPageSize)
        {
            var end = StatsProse(Strings.Format("MpHistoryLimit", rows.Count), "StatsNoteSize", "StatsNote");
            end.HorizontalAlignment = HorizontalAlignment.Center;
            end.Margin = new Thickness(0, 10, 0, 0);
            host.Children.Add(end);
        }
    }

    /// <summary>Four figures about the matches the filters leave.</summary>
    private static Border BuildHistoryStrip(HistorySummary sum, bool wide)
    {
        var grid = new Grid();
        double[] parts = wide ? new[] { 1.5, 1, .8, 1.1 } : new[] { 1.3, .85, .8, 1.3 };
        foreach (double part in parts) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
        void Cell(string key, FrameworkElement value, FrameworkElement? beside = null, FrameworkElement? rest = null)
        {
            int at = grid.Children.Count;
            var line = new Grid { MinHeight = Math.Round(21 * Math.Max(1, TextScale.CurrentFactor)) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // What is beside the figure gives way before the figure does.
            var pair = beside == null ? value : new NameWithTail { Children = { value, beside } };
            Grid.SetColumnSpan(pair, rest == null ? 2 : 1);
            line.Children.Add(pair);
            if (rest != null) line.Children.Add(WithColumn(rest, 1));
            var stack = new StackPanel();
            var label = StatsText(Strings.Get(key), "StatsNoteSize", "StatsProse", FontWeights.Normal);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            stack.Children.Add(label);
            line.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(line);
            var cell = new Border { Child = stack, Padding = new Thickness(at == 0 ? 0 : 16, 0, at == parts.Length - 1 ? 0 : 12, 0), BorderThickness = new Thickness(at == 0 ? 0 : 1, 0, 0, 0) };
            cell.SetResourceReference(Border.BorderBrushProperty, "StatsHeadRule");
            grid.Children.Add(WithColumn(cell, at));
        }
        static TextBlock Beside(TextBlock words)
        {
            words.Margin = new Thickness(9, 0, 0, 0);
            return words;
        }

        FrameworkElement? bar = null;
        if (sum.Wins + sum.Losses > 0)
        {
            bar = SplitBar(sum.Wins, sum.Losses, 6);
            bar.MaxWidth = 120 + 9;
            // Under a MaxWidth a stretched element is centred in the room left; a panel of its own keeps it left.
            var slot = new Grid { Margin = new Thickness(9, 0, 0, 0) };
            slot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = 120 });
            slot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            slot.Children.Add(bar);
            bar = slot;
        }
        Cell("MpHistorySumRecord", ProfileFigure(sum.Wins + "–" + sum.Losses, "StatsStrong"),
            sum.Percent is { } percent ? Beside(StatsMono(percent + " %", "StatsProseSize", ProfilePercentInk(percent), FontWeights.SemiBold)) : null, bar);
        Cell("MpHistorySumElo", ProfileFigure(RatingDisplay.FormatDelta(sum.Elo) ?? Strings.Get("MpDash"), sum.Elo is { } elo ? elo >= 0 ? "StatsWin" : "StatsLoss" : "StatsNote"),
            Beside(StatsText(sum.EloNote, "StatsNoteSize", "StatsNote", FontWeights.Normal)));
        Cell("MpHistorySumLength", ProfileFigure(sum.Minutes is { } minutes ? Strings.Format("MpHistoryMinutes", minutes) : Strings.Get("MpDash"), sum.Minutes == null ? "StatsNote" : "StatsStrong"));
        var map = StatsText(sum.Map ?? Strings.Get("MpDash"), "StatsRowNameSize", sum.Map == null ? "StatsNote" : "StatsStrong", FontWeights.SemiBold);
        map.TextTrimming = TextTrimming.CharacterEllipsis;
        if (sum.Map != null) map.ToolTip = TooltipHelper.Wrap(sum.Map);
        Cell("MpHistorySumMap", map, sum.Map == null ? null : Beside(StatsText(
            sum.MapMatches == 1 ? Strings.Get("MpHistorySumMapMatchesOne") : Strings.Format("MpHistorySumMapMatches", sum.MapMatches), "StatsNoteSize", "StatsNote", FontWeights.Normal)));

        var strip = ProfileGlass(grid, new Thickness(16, 11, 16, 11));
        strip.Margin = new Thickness(0, 12, 0, 0);
        strip.Tag = HistoryStripTag;
        return strip;
    }

    // ---------------------------------------------------------------- one match

    /// <summary>
    /// One match: its line, and under it, while it is open, who played and the recording.
    ///
    /// <para>The letter is there whenever the result is known; its box is filled only when the match counted for
    /// the rating. Never "Draw": 0.5 means the outcome could not be read, and the reason is the server's own.</para>
    /// </summary>
    /// <param name="wide">The names of the civilizations go beside their flags.</param>
    /// <param name="own">The page is the viewer's own, so the player's side is "yours".</param>
    internal Border BuildHistoryRow(MatchHistoryRow row, string? meId, bool? wide = null, bool open = false, bool own = true)
    {
        bool names = wide ?? ProfileLayout.HistoryWide(ProfileContentWidth, TextScale.CurrentFactor);
        double text = Math.Max(1, TextScale.CurrentFactor), gap = names ? 16 : 13;
        var line = new Grid();
        void Add(FrameworkElement cell, GridLength width)
        {
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            cell.Margin = new Thickness(line.ColumnDefinitions.Count == 1 ? 0 : gap, 0, 0, 0);
            line.Children.Add(WithColumn(cell, line.ColumnDefinitions.Count - 1));
        }
        GridLength Fixed(double width) => new(Math.Round(width * text) + gap);
        static GridLength Share(double part) => new(part, GridUnitType.Star);
        Add(BuildVerdictMark(row, 32), GridLength.Auto);
        Add(BuildHistoryRivals(row, meId, names), Share(names ? 1.5 : 1.6));
        Add(BuildHistoryCivs(row, meId, names), names ? Share(1) : Fixed(46));
        Add(TwoLines(StatsText(LocalMatchView.PrettyMap(row.MapName), "StatsProseSize", "StatsFigure", FontWeights.Medium),
            StatsText(Minutes(row) ?? "", "StatsNoteSize", "StatsNote", FontWeights.Normal), 4), Share(names ? .8 : .85));
        Add(BuildHistoryWorth(row, meId), Fixed(names ? 104 : 100));
        var (day, hour) = ProfileHistoryView.WhenLines(row, DateTime.Today);
        // "yesterday" and "10:48 PM" are longer than what the design has room for.
        double when = Strings.Language == Strings.LangEs ? names ? 52 : 48 : names ? 62 : 58;
        Add(TwoLines(StatsText(day, "StatsProseSize", "StatsFigure", FontWeights.Medium), StatsMono(hour, "StatsDeckCountSize", "StatsNote", FontWeights.Normal), 4, right: true), Fixed(when));
        var turn = new RotateTransform(open ? 180 : 0);
        var chevron = new Path
        {
            Data = Geometry.Parse("M0,0 L5,5 L10,0"), StrokeThickness = 1.6, Width = 10, Height = 6, Stretch = Stretch.None,
            VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5), RenderTransform = turn,
        };
        chevron.SetResourceReference(Shape.StrokeProperty, "StatsNote");
        Add(chevron, GridLength.Auto);

        var head = StatsSoftButton("Profile:Match:" + row.Id, ProfileHistoryView.Versus(row, meId), line, 11);
        head.MinHeight = Math.Round(60 * text);
        head.Padding = new Thickness(14, 0, 14, 0);
        head.ToolTip = TooltipHelper.Wrap(Strings.Get("MpHistoryOpenTip"));

        var stack = new StackPanel();
        stack.Children.Add(head);
        var card = new Border { Child = stack, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1) };

        void Dress(bool isOpen)
        {
            turn.Angle = isOpen ? 180 : 0;
            card.SetResourceReference(Border.BackgroundProperty, isOpen ? "ProfileRowOpenFill" : "ProfileRowFill");
            card.SetResourceReference(Border.BorderBrushProperty, isOpen ? "ProfileRowOpenRim" : "ProfileCardRim");
            AutomationProperties.SetItemStatus(head, isOpen ? "open" : "");
        }
        void Close()
        {
            while (stack.Children.Count > 1) stack.Children.RemoveAt(1);
            Dress(false);
        }
        void Open()
        {
            stack.Children.Add(BuildHistoryPanel(row, meId, own));
            Dress(true);
            _historyClose = Close;
        }

        // In place, so the page keeps its scroll and the row its focus.
        head.Click += (_, _) =>
        {
            bool closing = _historyOpen == row.Id;
            var before = _historyClose;
            _historyClose = null;
            _historyOpen = closing ? null : row.Id;
            before?.Invoke();
            if (!closing) Open();
        };
        if (open) Open();
        else Dress(false);
        return card;
    }

    /// <summary>Two texts one over the other, each cut by itself.</summary>
    private static StackPanel TwoLines(TextBlock over, TextBlock under, double gap, bool right = false)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var words in new[] { over, under })
        {
            if (words.Text.Length == 0) continue;
            words.TextTrimming = TextTrimming.CharacterEllipsis;
            if (right) words.HorizontalAlignment = HorizontalAlignment.Right;
            if (stack.Children.Count > 0) words.Margin = new Thickness(0, gap, 0, 0);
            stack.Children.Add(words);
        }
        return stack;
    }

    /// <summary>W or L, filled when the match counted for the rating; a dash when nobody could read who won.</summary>
    private static Border BuildVerdictMark(MatchHistoryRow row, double size)
    {
        var verdict = MatchOutcomeView.Classify(row.Result);
        bool won = verdict == MatchVerdict.Win, lost = verdict == MatchVerdict.Loss, counted = ProfileHistoryView.Counted(row);
        var letter = StatsText(won ? Strings.Get("MpPlacementWinShort") : lost ? Strings.Get("MpPlacementLossShort") : "–",
            "StatsRowNameSizeCompact", won ? "StatsWin" : lost ? "StatsLoss" : "StatsSoft", FontWeights.Bold);
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        double corner = size >= 32 ? 9 : 8;
        size = Math.Round(size * Math.Max(1, TextScale.CurrentFactor));
        var mark = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(corner), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Child = letter, Tag = HistoryMarkTag };
        if (counted || !(won || lost)) mark.SetResourceReference(Border.BackgroundProperty, won ? "ProfileGainFill" : lost ? "ProfileLossFill" : "StatsChipFill");
        mark.SetResourceReference(Border.BorderBrushProperty, won ? "ProfileGainRim" : lost ? "ProfileLossRim" : "StatsChipRim");
        mark.ToolTip = TooltipHelper.Wrap(Strings.Get(won ? "MpResultWin" : lost ? "MpResultLoss" : "MpHistoryNoResult"));
        return mark;
    }

    /// <summary>Who was against: the photos, the names with the rank they had in a 1v1, and under them the kind
    /// of match with who played beside the player, or the tournament.</summary>
    private FrameworkElement BuildHistoryRivals(MatchHistoryRow row, string? meId, bool wide)
    {
        var cell = new Grid { VerticalAlignment = VerticalAlignment.Center };
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cell.ColumnDefinitions.Add(new ColumnDefinition());
        var faces = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var rival in ProfileHistoryView.RivalsOf(row, meId).Where(p => ProfileHistoryView.NameOf(p).Length > 0).Take(wide ? 3 : 2))
        {
            var face = BuildAvatarDisc(ProfileHistoryView.NameOf(rival), rival.AvatarUrl, 32);
            if (faces.Children.Count > 0)
            {
                // A ring of the row's own dark keeps each photo apart from the one it covers.
                var over = new Grid { Margin = new Thickness(-8, -2, -2, -2) };
                over.Children.Add(new Ellipse { Width = 36, Height = 36, Fill = Solid("#0F1A2B") });
                over.Children.Add(face);
                faces.Children.Add(over);
            }
            else faces.Children.Add(face);
        }
        if (faces.Children.Count > 0) faces.Margin = new Thickness(0, 0, 11, 0);
        cell.Children.Add(faces);

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = StatsText(ProfileHistoryView.Rivals(row, meId), "StatsRowNameSize", "StatsStrong", FontWeights.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (ProfileHistoryView.RivalRank(row, meId) is { } rank)
        {
            string tip = Strings.Format("MpHistoryRankTip", Strings.Get(RankAges.NameKey(rank.Age)), rank.Elo);
            var tail = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Margin = new Thickness(7, 0, 0, 0), Tag = HistoryRankTag, ToolTip = TooltipHelper.Wrap(tip) };
            var badge = RankBadge.BuildFor(new ShownBadge(BadgeKind.Solo, rank.Age, 0, null, 0), 17, "history-" + row.Id, animated: false, halo: true);
            badge.VerticalAlignment = VerticalAlignment.Center;
            // The row is as tall as the design draws it: the badge does not make its line taller.
            badge.Margin = new Thickness(0, -3, 0, -3);
            tail.Children.Add(badge);
            var elo = StatsMono(rank.Elo.ToString(CultureInfo.InvariantCulture), "StatsNoteSize", "StatsProse", FontWeights.Medium);
            elo.Margin = new Thickness(5, 0, 0, 0);
            tail.Children.Add(elo);
            words.Children.Add(new NameWithTail { Children = { name, tail } });
        }
        else words.Children.Add(name);

        string beside = ProfileHistoryView.Beside(row, meId);
        var kind = BuildKindChip(row);
        if (kind != null || beside.Length > 0)
        {
            var line = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            if (kind != null) line.Children.Add(kind);
            if (beside.Length > 0)
            {
                var with = StatsText(beside, "StatsNoteSize", "StatsProse", FontWeights.Normal);
                with.TextTrimming = TextTrimming.CharacterEllipsis;
                if (kind != null) with.Margin = new Thickness(8, 0, 0, 0);
                with.ToolTip = TooltipHelper.Wrap(beside);
                if (row.Tournament != null) with.Tag = HistoryTournamentTag;
                line.Children.Add(WithColumn(with, 1));
            }
            words.Children.Add(line);
        }
        cell.Children.Add(WithColumn(words, 1));
        return cell;
    }

    /// <summary>"Competitive · 1v1" in gold, "Casual · 2v2" in grey, "Tournament · 1v1" in blue. Null when
    /// nothing is known of it.</summary>
    private static Border? BuildKindChip(MatchHistoryRow row)
    {
        string text = ProfileHistoryView.KindText(row);
        if (text.Length == 0) return null;
        string tone = ProfileHistoryView.KindOf(row) switch
        {
            HistoryKind.Solo or HistoryKind.Teams => "ProfileKindRanked",
            HistoryKind.Cup => "ProfileKindCup",
            _ => "ProfileKindCasual",
        };
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Shape.FillProperty, tone + "Dot");
        line.Children.Add(dot);
        line.Children.Add(StatsText(text, "StatsLabelSize", tone + "Text", FontWeights.SemiBold));
        var chip = new Border
        {
            Child = line, MinHeight = Math.Round(18 * Math.Max(1, TextScale.CurrentFactor)), CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Tag = HistoryKindTag,
        };
        chip.SetResourceReference(Border.BackgroundProperty, tone + "Fill");
        chip.SetResourceReference(Border.BorderBrushProperty, tone + "Rim");
        return chip;
    }

    /// <summary>The rival's photo and "Against Kaiser". Nobody named, no photo.</summary>
    private FrameworkElement BuildRivalCell(MatchHistoryRow row, string versus, double size, string sizeKey, string? meId = null)
    {
        var cell = new Grid();
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cell.ColumnDefinitions.Add(new ColumnDefinition());
        var rival = ProfileHistoryView.RivalsOf(row, meId ?? ProfileViewerId).FirstOrDefault(p => ProfileHistoryView.NameOf(p).Length > 0);
        if (rival != null)
        {
            var face = BuildAvatarDisc(ProfileHistoryView.NameOf(rival), rival.AvatarUrl, size);
            face.VerticalAlignment = VerticalAlignment.Center;
            face.Margin = new Thickness(0, 0, 9, 0);
            cell.Children.Add(face);
        }
        var name = StatsText(versus, sizeKey, "StatsStrong", FontWeights.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        cell.Children.Add(WithColumn(name, 1));
        return cell;
    }

    private static string? RivalCiv(MatchHistoryRow row, string? meId)
        => ProfileHistoryView.RivalsOf(row, meId).Select(p => p.Civ?.Trim()).FirstOrDefault(c => !string.IsNullOrEmpty(c));

    /// <summary>The player's flag and the rival's, side by side.</summary>
    private FrameworkElement BuildFlagPair(MatchHistoryRow row, double width, double height, string? meId = null)
    {
        var pair = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var civ in new[] { row.Civ?.Trim(), RivalCiv(row, meId ?? ProfileViewerId) })
        {
            if (ProfileCivFlag(row.ModId, civ, width, height) is not { } flag) continue;
            flag.Margin = new Thickness(pair.Children.Count == 0 ? 0 : 6, 0, 0, 0);
            flag.ToolTip = TooltipHelper.Wrap(civ!);
            pair.Children.Add(flag);
        }
        return pair;
    }

    /// <summary>The flags of the player's side over those of the other, with their names where there is
    /// room.</summary>
    private FrameworkElement BuildHistoryCivs(MatchHistoryRow row, string? meId, bool names)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (bool mine in new[] { true, false })
        {
            var civs = ProfileHistoryView.CivsOf(row, meId, mine);
            if (civs.Count == 0) continue;
            string said = NameList.Join(civs);
            var line = new Grid { Background = Brushes.Transparent, ToolTip = TooltipHelper.Wrap(mine ? said : Strings.Format("MpHistoryAgainstCivs", said)) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            var flags = new StackPanel { Orientation = Orientation.Horizontal };
            // Three of them in the narrow column take the room of two.
            var (width, height, between) = !names && civs.Count > 2 ? (14d, 9d, 2d) : (20d, 13d, 6d);
            foreach (string civ in civs)
            {
                if (ProfileCivFlag(row.ModId, civ, width, height) is not { } flag) continue;
                flag.Margin = new Thickness(flags.Children.Count == 0 ? 0 : between, 0, 0, 0);
                flags.Children.Add(flag);
            }
            line.Children.Add(flags);
            if (names || flags.Children.Count == 0)
            {
                var name = StatsText(said, mine ? "StatsProseSize" : "StatsNoteSize", mine ? "StatsFigure" : "StatsNote", mine ? FontWeights.Medium : FontWeights.Normal);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                if (flags.Children.Count > 0) name.Margin = new Thickness(6, 0, 0, 0);
                line.Children.Add(WithColumn(name, 1));
            }
            if (stack.Children.Count > 0) line.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(line);
        }
        return stack;
    }

    /// <summary>"Competitive 1v1", or the tournament and its round, as the words of a line.</summary>
    private static IEnumerable<Run> HistoryModeRuns(MatchHistoryRow row)
    {
        if (row.Tournament is { } cup)
        {
            var (name, round) = MatchModeView.TournamentParts(cup, (key, n) => Strings.Format(key, n));
            yield return MatchModeLabelRun(name ?? Strings.Get("MpHistTournament"), row.Competitive, tournament: true);
            if (round != null) yield return new Run(", " + round);
        }
        else if (MatchModeView.Label(row.Competitive, ProfileHistoryView.FormatOf(row), Strings.Get) is { } label)
            yield return MatchModeLabelRun(label[..1] + label[1..].ToLower(Strings.Culture), row.Competitive);
    }

    private static string? Minutes(MatchHistoryRow row)
        => row.DurationSeconds >= 60 ? Strings.Format("MpHistoryMinutes", row.DurationSeconds / 60) : null;

    /// <summary>"1v1 · ESOC Florida", "Casual 2v2 · Great Plains", with whatever of it is known: competitive is
    /// the usual, so only the other kinds say what they were.</summary>
    private static string KindAndMap(MatchHistoryRow row)
    {
        string? kind = ProfileHistoryView.KindOf(row) switch
        {
            HistoryKind.Cup => Strings.Get("MpHistoryKindCupOne"),
            HistoryKind.Casual => Strings.Get("MpHistoryKindCasualOne"),
            _ => null,
        };
        string what = string.Join(" ", new[] { kind, ProfileHistoryView.FormatOf(row) }.Where(p => !string.IsNullOrEmpty(p)));
        return string.Join(" · ", new[] { what, LocalMatchView.PrettyMap(row.MapName) }.Where(p => p.Length > 0));
    }

    private HistoryWorth WorthOf(MatchHistoryRow row, string? meId) => ProfileHistoryView.WorthOf(row, meId, PlacementRequiredShown);

    /// <summary>The first line of what a match was worth: the points, how far a placement is, or that it did not
    /// count, with the discount of the anti-farm rule, which a tournament never has.</summary>
    private static FrameworkElement WorthFigure(MatchHistoryRow row, HistoryWorth worth, string size)
    {
        string ink = worth.Tone switch
        {
            HistoryWorthTone.Gain => "StatsWin",
            HistoryWorthTone.Loss => "StatsLoss",
            HistoryWorthTone.Amber => "ProfileAmber",
            _ => "StatsNote",
        };
        var figure = worth.Digits ? StatsMono(worth.Figure, size, ink, FontWeights.SemiBold) : StatsText(worth.Figure, "StatsProseSize", ink, FontWeights.SemiBold);
        if (!worth.Digits) figure.Tag = HistoryUncountedTag;
        if (!string.IsNullOrEmpty(worth.Tip)) figure.ToolTip = TooltipHelper.Wrap(worth.Tip);
        figure.HorizontalAlignment = HorizontalAlignment.Right;
        if (MatchHistoryView.FarmFactorShown(row) is not { } factor) return figure;
        var both = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        both.Children.Add(figure);
        var farm = StatsMono(AntiFarmView.HistorySuffix(factor), "StatsLabelSize", "ProfileAmber", FontWeights.SemiBold);
        farm.Tag = HistoryFarmTag;
        farm.Margin = new Thickness(5, 0, 0, 0);
        both.Children.Add(farm);
        return both;
    }

    /// <summary>What the match did to the rating, over from where to where or why it did nothing.</summary>
    private FrameworkElement BuildHistoryWorth(MatchHistoryRow row, string? meId)
    {
        var worth = WorthOf(row, meId);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(WorthFigure(row, worth, "StatsBandSize"));
        if (worth.Note.Length == 0) return stack;
        var note = worth.Tone is HistoryWorthTone.Gain or HistoryWorthTone.Loss
            ? StatsMono(worth.Note, "StatsDeckCountSize", "StatsNote", FontWeights.Normal)
            : StatsText(worth.Note, "StatsNoteSize", "StatsNote", FontWeights.Normal);
        note.HorizontalAlignment = HorizontalAlignment.Right;
        note.TextTrimming = TextTrimming.CharacterEllipsis;
        note.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(note);
        return stack;
    }

    /// <summary>The same in one line, for the Summary's latest matches.</summary>
    private FrameworkElement BuildDeltaCell(MatchHistoryRow row) => WorthFigure(row, WorthOf(row, ProfileViewerId), "StatsBandSize");

    // ---------------------------------------------------------------- the open match

    private FrameworkElement BuildHistoryPanel(MatchHistoryRow row, string? meId, bool own)
    {
        bool rated = MatchHistoryView.IsRated(row);
        // Aligned with the names of the line above: past the verdict.
        var stack = new StackPanel { Margin = new Thickness(Math.Round(32 * Math.Max(1, TextScale.CurrentFactor)) + 24, 2, 14, 14) };
        if (!rated)
        {
            var reason = StatsProse(Strings.Get(MatchHistoryView.UnratedReasonKey(row)), "StatsProseSize", "ProfileReasonText");
            reason.Tag = HistoryReasonTag;
            var box = new Border { Child = reason, Padding = new Thickness(12, 7, 12, 7), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
            box.SetResourceReference(Border.BackgroundProperty, "ProfileReasonFill");
            box.SetResourceReference(Border.BorderBrushProperty, "ProfileReasonRim");
            stack.Children.Add(box);
        }

        var players = MatchParticipantsView.Build(row.Participants, meId, rated: row.Rated == true);
        if (players.Count > 0) stack.Children.Add(BuildHistorySides(row, players, own));

        // The recording on the left; the game, the kind of room and the hour on the right.
        var foot = new Grid { Margin = new Thickness(0, 12, 0, 0), MinHeight = 20 };
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        // Only when the server says there IS one. ReplayObjectKey is not a reason to show it: that was the
        // old upload, and its route is gone.
        if (row.HasReplay == true)
        {
            var download = new Button
            {
                Name = "DownloadReplayButton", MinWidth = 0, Padding = new Thickness(13, 0, 13, 0),
                Content = Strings.Get(IsReplaySaved(row.Id) ? "MpHistoryShowReplay" : "MpHistoryDownloadReplay"),
                ToolTip = TooltipHelper.Wrap(Strings.Get("MpHistoryDownloadReplayTip")),
            };
            download.SetResourceReference(StyleProperty, "WindowSecondaryButton");
            var saved = StatsText(Strings.Format("MpHistorySavedIn", ResolveModDisplayName(row.ModId)), "StatsNoteSize", "StatsNote", FontWeights.Normal);
            saved.TextTrimming = TextTrimming.CharacterEllipsis;
            saved.MaxWidth = Math.Round(260 * TextScale.CurrentFactor);
            saved.Margin = new Thickness(12, 0, 0, 0);
            void Say() => saved.Visibility = IsReplaySaved(row.Id) ? Visibility.Visible : Visibility.Collapsed;
            Say();
            download.Click += async (_, _) =>
            {
                await DownloadHistoryReplayAsync(row, download);
                Say();
            };
            foot.Children.Add(download);
            foot.Children.Add(WithColumn(saved, 1));
        }
        var hour = MatchHistoryView.FormatStart(MatchHistoryView.ParseLocal(row.StartedAt), MatchHistoryView.ParseLocal(row.EndedAt), Strings.Culture);
        // The line gives way before the button does: it is as long as the tournament's name.
        var facts = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 0, 0, 0), Tag = HistoryFactsTag };
        facts.SetResourceReference(TextBlock.FontSizeProperty, "StatsNoteSize");
        facts.SetResourceReference(TextBlock.ForegroundProperty, "StatsNote");
        foreach (var run in HistoryModeRuns(row)) facts.Inlines.Add(run);
        if (row.Tournament is { } cup && MayOpenTournament(cup.Id)) LinkTournament(facts, facts.Inlines.FirstInline, cup, row.Id);
        void Fact(Run? run)
        {
            if (string.IsNullOrEmpty(run?.Text)) return;
            if (facts.Inlines.Count > 0) facts.Inlines.Add(new Run(" · "));
            facts.Inlines.Add(run);
        }
        var map = new Run(LocalMatchView.PrettyMap(row.MapName)) { FontWeight = FontWeights.SemiBold };
        map.SetResourceReference(TextElement.ForegroundProperty, "StatsFigure");
        Fact(map);
        if (MayOpenMap(row.MapName)) LinkMap(facts, map, row.MapName!, row.Id);
        Fact(string.IsNullOrWhiteSpace(row.ModId) ? null : new Run(ResolveModDisplayName(row.ModId)));
        Fact(new Run(hour));
        foot.Children.Add(WithColumn(facts, 2));
        stack.Children.Add(foot);
        return stack;
    }

    /// <summary>Who played, one side a column: the player and their team, and the others.</summary>
    private FrameworkElement BuildHistorySides(MatchHistoryRow row, IReadOnlyList<MatchParticipantLine> players, bool own)
    {
        var me = players.FirstOrDefault(p => p.IsMe);
        bool teams = MatchParticipantsView.HasTeams(players), rated = MatchHistoryView.IsRated(row);
        var mine = players.Where(p => teams && me != null ? p.Team == me.Team : p.IsMe).ToList();
        var others = players.Except(mine).ToList();
        if (mine.Count == 0)
        {
            mine = others.Take(others.Count / 2).ToList();
            others = others.Except(mine).ToList();
        }

        var grid = new Grid();
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(14), new GridLength(1, GridUnitType.Star) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        FrameworkElement Side(string key, List<MatchParticipantLine> lines)
        {
            var side = new StackPanel();
            var verdict = lines.Count > 0 ? lines[0].Verdict : MatchVerdict.NoResult;
            side.Children.Add(StatsText(Strings.Get(key), "StatsDeckCountSize",
                verdict == MatchVerdict.Win ? "StatsWin" : verdict == MatchVerdict.Loss ? "StatsLoss" : "StatsProse", FontWeights.SemiBold));
            foreach (var line in lines)
            {
                var stored = row.Participants?.FirstOrDefault(p => p.UserId == line.UserId);
                var player = BuildHistoryPlayerRow(line, LinkHistoryPlayer, ProfileCivFlag(row.ModId, line.Civ, 18, 12),
                    !rated ? Strings.Get("MpHistoryNoChange")
                    : line.HiddenPlacement || stored?.RatingBefore is not { } before || stored.RatingAfter is not { } after ? null
                    : Strings.Format("MpHistoryRatingMove", (int)Math.Round(before), (int)Math.Round(after)),
                    (civLine, civ, flag, who) => LinkHistoryCiv(row, civLine, civ, flag, who));
                player.Margin = new Thickness(0, 7, 0, 0);
                side.Children.Add(player);
            }
            return side;
        }
        // Somebody else's page: the side that is theirs is not "yours".
        if (mine.Count > 0)
            grid.Children.Add(Side(mine.Count > 1 ? own ? "MpHistorySideMine" : "MpHistorySideTheirs" : own ? "MpHistorySideMe" : "MpHistorySideThem", mine));
        if (others.Count > 0) grid.Children.Add(WithColumn(Side(others.Count > 1 ? "MpHistorySideMany" : "MpHistorySideOne", others), 2));
        return grid;
    }

    /// <summary>A player's civilization in an open match, to its card. Tab stops on the name alone.</summary>
    private void LinkHistoryCiv(MatchHistoryRow row, TextBlock line, Run civ, FrameworkElement? flag, MatchParticipantLine who)
    {
        if (!MayOpenCiv(row.ModId, who.Civ)) return;
        string id = $"Match:{row.Id}:Civ:{who.UserId}", says = Strings.Format("LinkCiv", CivShown(row.ModId, who.Civ!));
        void Open() => _ = OpenCivCard(row.ModId!, who.Civ!, team: row.PlayerCount > 2);
        InlineLinks.Wrap(line, civ, id, says, Open);
        if (flag != null) LinkTo(flag, id, says, Open, keyboard: false);
    }

    internal const string HistoryFactsTag = "HistoryFacts";

    /// <summary>
    /// One player of an open match: the photo, the name over the civilization and the home city, where the
    /// rating went and what it cost them.
    /// </summary>
    /// <param name="link">Makes the photo and the name open that player's profile.</param>
    /// <param name="move">"1593 → 1612", or "no change".</param>
    /// <param name="linkCiv">Makes the civilization's words and its flag open its card.</param>
    internal static Border BuildHistoryPlayerRow(MatchParticipantLine player, Action<FrameworkElement, MatchParticipantLine>? link = null,
        FrameworkElement? flag = null, string? move = null, Action<TextBlock, Run, FrameworkElement?, MatchParticipantLine>? linkCiv = null)
    {
        double text = Math.Max(1, TextScale.CurrentFactor);
        var grid = new Grid { MinHeight = Math.Round(46 * text) };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

        var face = BuildAvatarDisc(player.Name, player.AvatarUrl, 26);
        face.VerticalAlignment = VerticalAlignment.Center;
        face.Margin = new Thickness(0, 0, 10, 0);
        grid.Children.Add(face);

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = StatsText(player.Name, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.HorizontalAlignment = HorizontalAlignment.Left;
        words.Children.Add(name);
        // The home CITY and not the deck: a recording names the deck's file and never which of its decks was
        // used, and the cards live on that player's own machine.
        bool civKnown = !string.IsNullOrWhiteSpace(player.Civ), cityKnown = !string.IsNullOrWhiteSpace(player.HomeCity);
        if (civKnown || cityKnown)
        {
            var line = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            if (flag != null)
            {
                flag.Margin = new Thickness(0, 0, 6, 0);
                line.Children.Add(flag);
            }
            var played = StatsText("", "StatsDeckCountSize", "StatsProse", FontWeights.Normal);
            played.TextTrimming = TextTrimming.CharacterEllipsis;
            if (civKnown)
            {
                var civ = new Run(player.Civ);
                played.Inlines.Add(civ);
                linkCiv?.Invoke(played, civ, flag, player);
            }
            if (cityKnown) played.Inlines.Add(new Run((civKnown ? " · " : "") + player.HomeCity));
            line.Children.Add(WithColumn(played, 1));
            words.Children.Add(line);
        }
        grid.Children.Add(WithColumn(words, 1));
        if (link != null)
        {
            link(face, player);
            link(name, player);
        }

        if (player.HiddenPlacement)
        {
            // Somebody else still being placed: the change is theirs alone, and the row says how far along
            // they are instead. Neither red nor green, for it is not a result.
            int required = player.PlacementRequired ?? 0;
            var placing = StatsText(RatingDisplay.PlacementLabel(player.PlacementPlayed, required, shortForm: false), "StatsProseSize", "StatsProse", FontWeights.Normal);
            placing.Tag = HiddenPlacementTag;
            placing.ToolTip = TooltipHelper.Wrap(HiddenPlacementTip(player.PlacementPlayed, required));
            placing.Margin = new Thickness(12, 0, 0, 0);
            grid.Children.Add(WithColumn(placing, 3));
        }
        else
        {
            if (move != null)
            {
                var went = move.Any(char.IsDigit) ? StatsMono(move, "StatsProseSize", "StatsSoft", FontWeights.SemiBold)
                    : StatsText(move, "StatsProseSize", "StatsNote", FontWeights.Normal);
                went.Margin = new Thickness(12, 0, 0, 0);
                grid.Children.Add(WithColumn(went, 2));
            }
            // Null when either end is unknown, and then nothing: not knowing what a match did is not the
            // same as it doing nothing.
            if (RatingDisplay.FormatDelta(player.RatingDelta) is { } delta)
            {
                var points = StatsMono(delta, "StatsRowNameSizeCompact", player.RatingDelta >= 0 ? "StatsWin" : "StatsLoss", FontWeights.SemiBold);
                points.MinWidth = Math.Round(46 * text);
                points.TextAlignment = TextAlignment.Right;
                points.Margin = new Thickness(10, 0, 0, 0);
                grid.Children.Add(WithColumn(points, 3));
            }
        }

        var box = new Border { Child = grid, CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 0, 12, 0) };
        box.SetResourceReference(Border.BackgroundProperty, "StatsChipFill");
        return box;
    }
}
