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
/// The profile's History (design 140): the matches in stretches of time, each a line that opens in place
/// with who played, what it cost each of them and the recording.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The <c>Tag</c> of the section, of a match's reason for not counting and of its "· 40 %".</summary>
    internal const string ProfileHistoryTag = "ProfileHistory", HistoryReasonTag = "HistoryReason", HistoryFarmTag = "HistoryFarmPct",
        HistoryUncountedTag = "HistoryUncounted", HistoryTournamentTag = "HistoryTournament";

    private HistoryKind _historyKind;
    private HistoryPick? _historyPick;
    private int _historyTake = ProfileHistoryView.Page;

    /// <summary>The match that is open, and how to close its row without drawing the page again.</summary>
    private string? _historyOpen;

    private Action? _historyClose;

    /// <summary>Set by whoever led here: the open match is brought into view once the page is laid out.</summary>
    private bool _historyReveal;

    /// <summary>The History, on what a card was about.</summary>
    private void OpenHistory(HistoryPick? pick = null, HistoryKind kind = HistoryKind.All)
    {
        _historyPick = pick;
        _historyKind = kind;
        _historyOpen = null;
        _historyTake = ProfileHistoryView.Page;
        OpenProfileSection(ProfileSection.History);
    }

    /// <summary>The History with one match open.</summary>
    private void OpenHistoryMatch(string matchId)
    {
        _historyPick = null;
        _historyKind = HistoryKind.All;
        _historyOpen = matchId;
        _historyReveal = true;
        _historyTake = Math.Max(ProfileHistoryView.Page, (_historyRows?.Count ?? 0));
        OpenProfileSection(ProfileSection.History);
    }

    private void RenderProfileHistory(Panel page)
    {
        var host = new StackPanel { Tag = ProfileHistoryTag };
        page.Children.Add(host);
        _historyClose = null;

        var state = MatchHistoryView.SectionFor(_historyRows, _historyError, _isRefreshingHistory);
        if (state is HistorySection.Loading or HistorySection.Error || _historyRows is not { Count: > 0 })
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

        var meId = ProfileViewerId;
        host.Children.Add(BuildHistoryFilters(meId, out var filtered));
        if (filtered.Count == 0)
        {
            var none = new StackPanel();
            none.Children.Add(StatsProse(Strings.Get("MpHistoryNone"), "StatsBodySize"));
            var all = ProfileLink("History:All", Strings.Get("MpHistoryNoneAll"), () => OpenHistory());
            all.HorizontalAlignment = HorizontalAlignment.Left;
            all.Margin = new Thickness(0, 8, 0, 0);
            none.Children.Add(all);
            host.Children.Add(ProfileGlass(none, new Thickness(18, 16, 18, 16)));
            return;
        }

        var columns = ProfileLayout.History(ProfileContentWidth, TextScale.CurrentFactor);
        foreach (var stretch in ProfileHistoryView.Stretches(filtered, _historyTake, DateTime.Today))
        {
            var head = new Grid { Margin = new Thickness(2, 14, 2, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(StatsText(stretch.Title, "StatsNoteSize", "StatsProse", FontWeights.SemiBold));
            var rule = new Border { Height = 1, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            rule.SetResourceReference(Border.BackgroundProperty, "StatsHeadRule");
            head.Children.Add(WithColumn(rule, 1));
            head.Children.Add(WithColumn(StatsText(stretch.Tally, "StatsNoteSize", "StatsNote", FontWeights.Normal), 2));
            host.Children.Add(head);
            foreach (var row in stretch.Rows)
            {
                var line = BuildHistoryRow(row, meId, columns, row.Id == _historyOpen);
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
                RenderProfileTab();
            };
            host.Children.Add(more);
        }
        else if (_historyKind == HistoryKind.All && _historyPick == null && _historyRows.Count >= VersusView.HistoryPageSize)
        {
            var end = StatsProse(Strings.Format("MpHistoryLimit", _historyRows.Count), "StatsNoteSize", "StatsNote");
            end.HorizontalAlignment = HorizontalAlignment.Center;
            end.Margin = new Thickness(0, 10, 0, 0);
            host.Children.Add(end);
        }
    }

    /// <summary>The four kinds with their counts, what a card asked for as a chip that comes off, and how many
    /// of them all are on screen.</summary>
    private FrameworkElement BuildHistoryFilters(string? meId, out IReadOnlyList<MatchHistoryRow> filtered)
    {
        var picked = ProfileHistoryView.Filter(_historyRows, HistoryKind.All, _historyPick, meId);
        var chips = new WrapPanel();
        foreach (var kind in new[] { HistoryKind.All, HistoryKind.Solo, HistoryKind.Teams, HistoryKind.Uncounted })
        {
            int count = kind == HistoryKind.All ? picked.Count : picked.Count(r => ProfileHistoryView.KindOf(r) == kind);
            string name = kind switch
            {
                HistoryKind.Solo => ModeName(false),
                HistoryKind.Teams => ModeName(true),
                HistoryKind.Uncounted => Strings.Get("MpHistoryKindUncounted"),
                _ => Strings.Get("MpHistoryKindAll"),
            };
            var words = new TextBlock();
            words.Inlines.Add(new Run(name));
            var number = new Run("\u00a0\u00a0" + count.ToString(CultureInfo.InvariantCulture)) { FontWeight = FontWeights.Normal };
            number.SetResourceReference(TextElement.ForegroundProperty, "StatsNote");
            words.Inlines.Add(number);
            var chip = new Button { Content = words, Tag = _historyKind == kind ? "active" : null, Margin = new Thickness(0, 0, 8, 4), Padding = new Thickness(13, 0, 13, 0) };
            chip.SetResourceReference(StyleProperty, "ProfileFilterChip");
            AutomationProperties.SetName(chip, name);
            AutomationProperties.SetAutomationId(chip, "Profile:History:" + kind);
            chip.Click += (_, _) =>
            {
                _historyKind = kind;
                _historyTake = ProfileHistoryView.Page;
                RenderProfileTab();
            };
            chips.Children.Add(chip);
        }
        if (_historyPick is { } pick)
        {
            var inside = new StackPanel { Orientation = Orientation.Horizontal };
            inside.Children.Add(StatsText(pick.Label, "StatsProseSize", "ProfileGold", FontWeights.SemiBold));
            var cross = new Path { Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"), StrokeThickness = 1.4, Width = 8, Height = 8, Margin = new Thickness(9, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            cross.SetResourceReference(Shape.StrokeProperty, "ProfileGold");
            inside.Children.Add(cross);
            var chip = new Button { Content = inside, Margin = new Thickness(0, 0, 8, 4), Padding = new Thickness(13, 0, 12, 0), ToolTip = TooltipHelper.Wrap(Strings.Get("MpHistoryPickClear")) };
            chip.SetResourceReference(StyleProperty, "ProfileFilterChip");
            chip.SetResourceReference(BackgroundProperty, "ProfileGoldFill");
            chip.SetResourceReference(BorderBrushProperty, "ProfileGoldRim");
            AutomationProperties.SetName(chip, pick.Label + ". " + Strings.Get("MpHistoryPickClear"));
            AutomationProperties.SetAutomationId(chip, "Profile:History:Pick");
            chip.Click += (_, _) =>
            {
                _historyPick = null;
                _historyTake = ProfileHistoryView.Page;
                RenderProfileTab();
            };
            chips.Children.Add(chip);
        }

        filtered = ProfileHistoryView.Filter(picked, _historyKind, null, meId);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(chips);
        if (filtered.Count > 0)
        {
            var shown = StatsText(Strings.Format("MpHistoryShown", Math.Min(filtered.Count, _historyTake), _historyRows!.Count), "StatsNoteSize", "StatsNote", FontWeights.Normal);
            shown.Margin = new Thickness(10, 7, 2, 0);
            shown.VerticalAlignment = VerticalAlignment.Top;
            line.Children.Add(WithColumn(shown, 1));
        }
        return line;
    }

    // ---------------------------------------------------------------- one match

    /// <summary>
    /// One match: its line, and under it, while it is open, who played and the recording.
    ///
    /// <para>A match that did not count is grey and says why. Never "Draw": 0.5 means the outcome could not
    /// be read, and the reason is the server's own.</para>
    /// </summary>
    internal Border BuildHistoryRow(MatchHistoryRow row, string? meId, HistoryColumns? shown = null, bool open = false)
    {
        var columns = shown ?? ProfileLayout.History(ProfileContentWidth, TextScale.CurrentFactor);
        double text = Math.Max(1, TextScale.CurrentFactor);
        var line = new Grid();
        void Add(FrameworkElement? cell, GridLength width, double gap = 14)
        {
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            if (cell == null) return;
            cell.Margin = new Thickness(line.ColumnDefinitions.Count == 1 ? 0 : gap, 0, 0, 0);
            line.Children.Add(WithColumn(cell, line.ColumnDefinitions.Count - 1));
        }
        GridLength Fixed(double width) => new(Math.Round(width * text) + 14);
        var versus = ProfileHistoryView.Versus(row, meId);
        Add(BuildVerdictMark(row, 28), GridLength.Auto);
        Add(BuildRivalCell(row, versus, 24, "StatsRowNameSizeCompact", meId), new GridLength(1.05, GridUnitType.Star));
        if (columns.Mode) Add(BuildHistoryMode(row, stacked: true), Fixed(116));
        Add(columns.Civs ? BuildHistoryCivs(row, meId) : BuildFlagPair(row, 22, 15, meId), columns.Civs ? new GridLength(1.05, GridUnitType.Star) : Fixed(48));
        var where = StatsText(MapAndMinutes(row), "StatsProseSize", "StatsProse", FontWeights.Normal);
        where.TextTrimming = TextTrimming.CharacterEllipsis;
        Add(where, new GridLength(1, GridUnitType.Star));
        if (columns.Move)
        {
            var move = StatsMono(MoveText(row) ?? "", "StatsProseSize", "StatsSoft", FontWeights.Normal);
            move.HorizontalAlignment = HorizontalAlignment.Right;
            Add(move, Fixed(100));
        }
        Add(BuildDeltaCell(row, meId), Fixed(72));
        var when = StatsText(ProfileHistoryView.WhenText(row, DateTime.Today), "StatsNoteSize", "StatsNote", FontWeights.Normal);
        when.HorizontalAlignment = HorizontalAlignment.Right;
        when.TextTrimming = TextTrimming.CharacterEllipsis;
        Add(when, Fixed(86));
        var turn = new RotateTransform(open ? 180 : 0);
        var chevron = new Path
        {
            Data = Geometry.Parse("M0,0 L5,5 L10,0"), StrokeThickness = 1.6, Width = 10, Height = 6, Stretch = Stretch.None,
            VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5), RenderTransform = turn,
        };
        chevron.SetResourceReference(Shape.StrokeProperty, "StatsNote");
        Add(chevron, GridLength.Auto);

        var head = StatsSoftButton("Profile:Match:" + row.Id, versus, line, 11);
        head.MinHeight = Math.Round(48 * text);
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
            stack.Children.Add(BuildHistoryPanel(row, meId));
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

    /// <summary>W, L, or a dash for a match that says nothing.</summary>
    private static Border BuildVerdictMark(MatchHistoryRow row, double size)
    {
        var verdict = MatchHistoryView.IsRated(row) ? MatchOutcomeView.Classify(row.Result) : MatchVerdict.NoResult;
        bool won = verdict == MatchVerdict.Win, lost = verdict == MatchVerdict.Loss;
        var letter = StatsText(won ? Strings.Get("MpPlacementWinShort") : lost ? Strings.Get("MpPlacementLossShort") : "\u2013",
            "StatsProseSize", won ? "StatsWin" : lost ? "StatsLoss" : "StatsSoft", FontWeights.Bold);
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        size = Math.Round(size * Math.Max(1, TextScale.CurrentFactor));
        var mark = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Child = letter };
        mark.SetResourceReference(Border.BackgroundProperty, won ? "ProfileGainFill" : lost ? "ProfileLossFill" : "StatsChipFill");
        mark.SetResourceReference(Border.BorderBrushProperty, won ? "ProfileGainRim" : lost ? "ProfileLossRim" : "StatsChipRim");
        return mark;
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

    /// <summary>"[flag] British against [flag]"; with no picture for the rival's, its name.</summary>
    private FrameworkElement? BuildHistoryCivs(MatchHistoryRow row, string? meId)
    {
        string? mine = string.IsNullOrWhiteSpace(row.Civ) ? null : row.Civ.Trim(), theirs = RivalCiv(row, meId);
        if (mine == null && theirs == null) return null;
        var cell = new Grid();
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cell.ColumnDefinitions.Add(new ColumnDefinition());
        if (ProfileCivFlag(row.ModId, mine, 22, 15) is { } flag)
        {
            flag.Margin = new Thickness(0, 0, 8, 0);
            cell.Children.Add(flag);
        }
        var other = ProfileCivFlag(row.ModId, theirs, 22, 15);
        string words = theirs != null && other == null ? (mine == null ? "" : mine + " ") + Strings.Get("MpHistoryCivs") + " " + theirs : mine ?? "";
        var name = StatsText(words, "StatsProseSize", "StatsFigure", FontWeights.Normal);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (other == null) cell.Children.Add(WithColumn(name, 1));
        else
        {
            var tail = new StackPanel { Orientation = Orientation.Horizontal };
            var against = StatsText(Strings.Get("MpHistoryCivs"), "StatsNoteSize", "StatsNote", FontWeights.Normal);
            against.Margin = new Thickness(mine == null ? 0 : 7, 0, 7, 0);
            tail.Children.Add(against);
            tail.Children.Add(other);
            cell.Children.Add(WithColumn(new NameWithTail { Children = { name, tail } }, 1));
        }
        cell.Background = Brushes.Transparent;
        if (mine != null && theirs != null) cell.ToolTip = TooltipHelper.Wrap(mine + " " + Strings.Get("MpHistoryCivs") + " " + theirs);
        return cell;
    }

    /// <summary>"Competitive 1v1", or the tournament and its round.</summary>
    private static TextBlock BuildHistoryMode(MatchHistoryRow row, bool stacked)
    {
        var words = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        words.SetResourceReference(TextBlock.FontSizeProperty, "StatsNoteSize");
        if (row.Tournament is { } cup)
        {
            var (name, round) = MatchModeView.TournamentParts(cup, (key, n) => Strings.Format(key, n));
            words.Tag = HistoryTournamentTag;
            words.Inlines.Add(MatchModeLabelRun(name ?? Strings.Get("MpHistTournament"), row.Competitive, tournament: true));
            if (round != null) words.Inlines.Add(new Run((stacked ? "\n" : ", ") + round));
            words.SetResourceReference(TextBlock.ForegroundProperty, "StatsNote");
            words.ToolTip = TooltipHelper.Wrap(string.Join(", ", new[] { name, round }.Where(p => p != null)));
        }
        else if (MatchModeView.Label(row.Competitive, MatchParticipantsView.FormatOf(MatchParticipantsView.Build(row.Participants, null)), Strings.Get) is { } label)
            // In a column of its own it is a word like the others, not a tag.
            words.Inlines.Add(MatchModeLabelRun(label[..1] + label[1..].ToLower(Strings.Culture), row.Competitive));
        return words;
    }

    /// <summary>"ESOC Florida · 24 min", with whatever of the two is known.</summary>
    private static string MapAndMinutes(MatchHistoryRow row) => string.Join(" · ", new[]
    {
        string.IsNullOrWhiteSpace(row.MapName) ? null : LocalMatchView.PrettyMap(row.MapName),
        row.DurationSeconds >= 60 ? Strings.Format("MpHistoryMinutes", row.DurationSeconds / 60) : null,
    }.Where(p => !string.IsNullOrEmpty(p)));

    /// <summary>"1593 → 1612", or null for a match that moved nobody's rating.</summary>
    private static string? MoveText(MatchHistoryRow row)
        => MatchHistoryView.IsRated(row) && row.RatingBefore is { } before && row.RatingAfter is { } after
            ? Strings.Format("MpHistoryRatingMove", (int)Math.Round(before), (int)Math.Round(after)) : null;

    /// <summary>What the match was worth: the points, how far a placement still hidden is, or that it did not
    /// count.</summary>
    private FrameworkElement BuildDeltaCell(MatchHistoryRow row, string? meId = null)
    {
        TextBlock figure;
        if (!MatchHistoryView.IsRated(row))
        {
            figure = StatsText(Strings.Get("MpHistoryNotCounted"), "StatsNoteSize", "ProfileAmber", FontWeights.SemiBold);
            figure.Tag = HistoryUncountedTag;
            figure.ToolTip = TooltipHelper.Wrap(Strings.Get(MatchHistoryView.UnratedReasonKey(row)));
        }
        else
        {
            var mine = MatchParticipantsView.Build(row.Participants, meId ?? ProfileViewerId, rated: true).FirstOrDefault(p => p.IsMe);
            int? delta = MatchOutcomeView.Delta(row.RatingBefore, row.RatingAfter);
            if (delta == null && mine is { HiddenPlacement: true })
            {
                figure = StatsMono(RatingDisplay.PlacementLabel(mine.PlacementPlayed, mine.PlacementRequired ?? 0, shortForm: true), "StatsBodySize", "ProfileAmber", FontWeights.SemiBold);
                figure.ToolTip = TooltipHelper.Wrap(HiddenPlacementTip(mine.PlacementPlayed, mine.PlacementRequired ?? 0));
            }
            else figure = StatsMono(RatingDisplay.FormatDelta(delta) ?? Strings.Get("MpDash"), "StatsBandSize",
                delta == null ? "StatsNote" : delta >= 0 ? "StatsWin" : "StatsLoss", FontWeights.SemiBold);
        }
        figure.HorizontalAlignment = HorizontalAlignment.Right;
        // The anti-farm rule discounted it, which it never does to a tournament's.
        if (MatchHistoryView.FarmFactorShown(row) is not { } factor) return figure;
        var both = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        both.Children.Add(figure);
        var farm = StatsMono(AntiFarmView.HistorySuffix(factor), "StatsLabelSize", "ProfileAmber", FontWeights.SemiBold);
        farm.Tag = HistoryFarmTag;
        farm.HorizontalAlignment = HorizontalAlignment.Right;
        farm.Margin = new Thickness(0, 2, 0, 0);
        both.Children.Add(farm);
        return both;
    }

    // ---------------------------------------------------------------- the open match

    private FrameworkElement BuildHistoryPanel(MatchHistoryRow row, string? meId)
    {
        bool rated = MatchHistoryView.IsRated(row);
        // Aligned with the names of the line above: past the verdict.
        var stack = new StackPanel { Margin = new Thickness(Math.Round(28 * Math.Max(1, TextScale.CurrentFactor)) + 28, 2, 14, 14) };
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
        if (players.Count > 0) stack.Children.Add(BuildHistorySides(row, players));

        // The recording on the left; the game, the kind of room and the hour on the right.
        var foot = new Grid { Margin = new Thickness(0, 12, 0, 0), MinHeight = 20 };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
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
            saved.Margin = new Thickness(12, 0, 0, 0);
            void Say() => saved.Visibility = IsReplaySaved(row.Id) ? Visibility.Visible : Visibility.Hidden;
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
        var facts = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 0, 0, 0) };
        facts.SetResourceReference(TextBlock.FontSizeProperty, "StatsNoteSize");
        facts.SetResourceReference(TextBlock.ForegroundProperty, "StatsNote");
        var mode = BuildHistoryMode(row, stacked: false);
        while (mode.Inlines.FirstInline is { } run)
        {
            mode.Inlines.Remove(run);
            facts.Inlines.Add(run);
        }
        string rest = string.Join(" · ", new[] { string.IsNullOrWhiteSpace(row.ModId) ? null : ResolveModDisplayName(row.ModId), hour }.Where(p => !string.IsNullOrEmpty(p)));
        if (rest.Length > 0) facts.Inlines.Add(new Run((facts.Inlines.Count > 0 ? " · " : "") + rest));
        foot.Children.Add(WithColumn(facts, 2));
        stack.Children.Add(foot);
        return stack;
    }

    /// <summary>Who played, one side a column: the player and their team, and the others.</summary>
    private FrameworkElement BuildHistorySides(MatchHistoryRow row, IReadOnlyList<MatchParticipantLine> players)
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
            var verdict = rated && lines.Count > 0 ? lines[0].Verdict : MatchVerdict.NoResult;
            side.Children.Add(StatsText(Strings.Get(key), "StatsDeckCountSize",
                verdict == MatchVerdict.Win ? "StatsWin" : verdict == MatchVerdict.Loss ? "StatsLoss" : "StatsProse", FontWeights.SemiBold));
            foreach (var line in lines)
            {
                var stored = row.Participants?.FirstOrDefault(p => p.UserId == line.UserId);
                var player = BuildHistoryPlayerRow(line, LinkHistoryPlayer, ProfileCivFlag(row.ModId, line.Civ, 18, 12),
                    !rated ? Strings.Get("MpHistoryNoChange")
                    : line.HiddenPlacement || stored?.RatingBefore is not { } before || stored.RatingAfter is not { } after ? null
                    : Strings.Format("MpHistoryRatingMove", (int)Math.Round(before), (int)Math.Round(after)));
                player.Margin = new Thickness(0, 7, 0, 0);
                side.Children.Add(player);
            }
            return side;
        }
        // Somebody else's page: the side that is theirs is not "yours".
        bool own = !_renderingOtherProfile;
        if (mine.Count > 0)
            grid.Children.Add(Side(mine.Count > 1 ? own ? "MpHistorySideMine" : "MpHistorySideTheirs" : own ? "MpHistorySideMe" : "MpHistorySideThem", mine));
        if (others.Count > 0) grid.Children.Add(WithColumn(Side(others.Count > 1 ? "MpHistorySideMany" : "MpHistorySideOne", others), 2));
        return grid;
    }

    /// <summary>
    /// One player of an open match: the photo, the name over the civilization and the home city, where the
    /// rating went and what it cost them.
    /// </summary>
    /// <param name="link">Makes the photo and the name open that player's profile.</param>
    /// <param name="move">"1593 → 1612", or "no change".</param>
    internal static Border BuildHistoryPlayerRow(MatchParticipantLine player, Action<FrameworkElement, MatchParticipantLine>? link = null,
        FrameworkElement? flag = null, string? move = null)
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
        string played = string.Join(" · ", new[] { player.Civ, player.HomeCity }.Where(p => !string.IsNullOrWhiteSpace(p)));
        if (played.Length > 0)
        {
            var line = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            if (flag != null)
            {
                flag.Margin = new Thickness(0, 0, 6, 0);
                line.Children.Add(flag);
            }
            var civ = StatsText(played, "StatsDeckCountSize", "StatsProse", FontWeights.Normal);
            civ.TextTrimming = TextTrimming.CharacterEllipsis;
            line.Children.Add(WithColumn(civ, 1));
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
