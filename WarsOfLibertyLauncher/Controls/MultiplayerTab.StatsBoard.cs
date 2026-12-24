using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The balance of civilizations (design 144), as a board of three lanes or as a list that sorts. A
/// civilization only leaves the middle lane when luck does not explain its record
/// (<see cref="CivBoardView.TierOf"/>).
/// </summary>
public partial class MultiplayerTab
{
    private static Brush TierInk(CivTier tier) => Solid(tier switch
    {
        CivTier.Up => "#7FE0A8",
        CivTier.Down => "#F0A6A6",
        CivTier.Mid => "#DCE7F5",
        _ => "#A8BCD2",
    });

    private static Brush TierDot(CivTier tier) => Solid(tier switch
    {
        CivTier.Up => "#4FD68A",
        CivTier.Down => "#E05A5A",
        CivTier.Mid => "#A8BCD2",
        _ => "#64748B",
    });

    private static string PercentText(int? percent) => percent is int p ? p + " %" : "";

    private static RangeBar BuildRangeBar(CivBoardRow row, double height) => new()
    {
        Height = height,
        Low = CivBoardView.OnScale(row.Range.Low),
        High = CivBoardView.OnScale(row.Range.High),
        Dot = CivBoardView.OnScale(row.Percent ?? 50),
        DotFill = TierDot(row.Tier),
    };

    /// <summary>What a screen reader says of a civilization's button.</summary>
    private static string SpokenCiv(CivBoardRow row)
        => row.ShowsPercent ? $"{row.Label}, {PercentText(row.Percent)}" : $"{row.Label}, {StatsWords.Record(row.Wins, row.Losses)}";

    private FrameworkElement BuildBalanceCard(IReadOnlyList<CivBoardRow> rows)
    {
        if (_civStats == null)
        {
            if (!_civStatsFailed) return BuildCardSkeleton(92, 250, 92, 52);
            return StatsCard("StatsBalance", Strings.Get("StsBalanceTitle"), null, 12, StatsPartFailed("StsBalanceFailed", "Balance"));
        }

        var body = new StackPanel();
        if (rows.Count > 0 || _statsOwnVersion) body.Children.Add(BuildBalanceScope(rows));
        body.Children.Add(rows.Count == 0
            ? StatsProse(Strings.Get("StsVerdictFew"), "StatsBodySize", "StatsSoft")
            : _statsAsList ? BuildCivList(rows) : BuildCivBoard(rows));

        var info = StatsInfo("Balance", Strings.Format("StsBalanceNote", CivBoardView.MinDecidedToJudge));
        var line = rows.Count == 0 ? null : StatsWords.Verdict(rows);
        return rows.Count == 0
            ? StatsCard("StatsBalance", Strings.Get("StsBalanceTitle"), line, 12, body, info)
            : StatsCard("StatsBalance", Strings.Get("StsBalanceTitle"), line, 12, body,
                StatsSegments(
                    ("View:Board", Strings.Get("StsViewBoard"), !_statsAsList, () => _statsAsList = false),
                    ("View:List", Strings.Get("StsViewList"), _statsAsList, () => _statsAsList = true)),
                info);
    }

    /// <summary>Which matches these are, the player's own civilization, and the version switch.</summary>
    private FrameworkElement BuildBalanceScope(IReadOnlyList<CivBoardRow> rows)
    {
        var line = new WrapPanel { Margin = new Thickness(0, -2, 0, 4) };
        void Add(FrameworkElement piece, double right)
        {
            piece.Margin = new Thickness(0, 0, right, 7);
            piece.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(piece);
        }

        var scope = Strings.Get(StatsOwnVersion() != null ? "StsScopeOwn" : "StsScopeAll");
        // In team games a match gives four or six rows, and a version's share of them does not say how
        // many matches it was. The whole ladder's own figure does come.
        int? matches = StatsOwnVersion() == null ? _civStats?.RatedMatchesWithCiv : StatsTeamMode() ? null : CivBoardView.SoloMatches(rows);
        Add(StatsText(matches is int n ? Strings.Format("StsScopeCount", scope, StatsWords.Counted("StsMatch", n)) : scope,
            "StatsNoteSize", "StatsLabel", FontWeights.Normal), 12);

        if (rows.FirstOrDefault(r => SameCiv(r.Label, StatsMyCiv())) is { } mine)
        {
            var words = StatsText(Strings.Format("StsMine", mine.Label, Strings.Get(mine.Tier switch
            {
                CivTier.Up => "StsMineUp",
                CivTier.Down => "StsMineDown",
                CivTier.Mid => "StsMineMid",
                _ => "StsMineFew",
            })), "StatsNoteSize", "StatsFigure", FontWeights.SemiBold);
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            if (StatsUsesFlags())
            {
                var flag = StatsFlag(mine.Civ, 18, 3);
                flag.Margin = new Thickness(0, 0, 7, 0);
                content.Children.Add(flag);
            }
            content.Children.Add(words);
            var pill = StatsSoftButton("Stats:Mine", (string)words.Text, content, 14);
            pill.MinHeight = 28;
            pill.Padding = new Thickness(StatsUsesFlags() ? 6 : 11, 0, 11, 0);
            pill.Background = Solid("#292F7FE0");
            pill.BorderBrush = Solid("#8C5AA2F5");
            pill.BorderThickness = new Thickness(1);
            pill.ToolTip = TooltipHelper.Wrap(Strings.Get("StsMineTip"));
            pill.Click += (_, _) => OpenStatsCiv(mine.Civ);
            Add(pill, 12);
        }

        if (!StatsOffersVersions()) return line;
        var versions = StatsSegments(
            ("Version:All", Strings.Get("StsVersionAll"), !_statsOwnVersion, () => _statsOwnVersion = false),
            ("Version:Own", Strings.Get("StsVersionOwn"), _statsOwnVersion, () => _statsOwnVersion = true));
        // Hard right while it fits beside the rest, under it when it does not: StatsHeadPanel's rule.
        versions.Margin = new Thickness(0, 0, 0, 7);
        var both = new StatsHeadPanel { Middle = true, LeadLeast = 0, Under = 0 };
        both.Children.Add(line);
        both.Children.Add(versions);
        return both;
    }

    // ---------------------------------------------------------------- the board

    private FrameworkElement BuildCivBoard(IReadOnlyList<CivBoardRow> rows)
    {
        var board = new StackPanel();
        void Add(FrameworkElement lane)
        {
            lane.Margin = new Thickness(0, board.Children.Count == 0 ? 0 : 7, 0, 0);
            board.Children.Add(lane);
        }

        var few = CivBoardView.Lane(rows, CivTier.Few);
        if (few.Count == rows.Count)
        {
            // Nothing to compare yet: every one of them with its record.
            var tiles = new WrapPanel();
            foreach (var row in few) tiles.Children.Add(BuildCivTile(row));
            Add(new Border { Padding = new Thickness(14, 10, 14, 10), CornerRadius = new CornerRadius(11), Background = Solid("#08FFFFFF"), Child = tiles });
            return board;
        }

        Add(BuildLane(rows, CivTier.Up, "StsLaneUp", "M10 15V5M6 9l4-4 4 4", Color.FromRgb(79, 214, 138)));
        Add(BuildLane(rows, CivTier.Mid, "StsLaneMid", "M5 8h10M5 12h10", Color.FromRgb(140, 163, 192)));
        Add(BuildLane(rows, CivTier.Down, "StsLaneDown", "M10 5v10M6 11l4 4 4-4", Color.FromRgb(224, 90, 90)));
        if (few.Count > 0)
        {
            var flags = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var row in few)
            {
                var flag = StatsFlagButton("Stats:Civ:" + row.Label, row.Civ, row.Label,
                    Strings.Format("StsNameDot", row.Label, StatsWords.Record(row.Wins, row.Losses)), 26, 4);
                flag.Margin = new Thickness(0, 0, 3, 0);
                flags.Children.Add(flag);
            }
            Add(LaneRow(Strings.Get("StsLaneFew"), StatsWords.Counted("StsCiv", few.Count), Solid("#A8BCD2"), null, Solid("#06FFFFFF"), flags));
        }
        return board;
    }

    private FrameworkElement BuildLane(IReadOnlyList<CivBoardRow> rows, CivTier tier, string title, string mark, Color tint)
    {
        var lane = CivBoardView.Lane(rows, tier);
        FrameworkElement body;
        if (lane.Count == 0)
        {
            body = StatsProse(Strings.Get(tier == CivTier.Mid ? "StsLaneNoneYet" : "StsLaneNone"));
            body.Margin = new Thickness(0, 12, 0, 12);
        }
        else if (tier == CivTier.Mid)
        {
            var tiles = new WrapPanel();
            foreach (var row in lane) tiles.Children.Add(BuildCivTile(row));
            body = tiles;
        }
        else
        {
            double factor = TextScale.CurrentFactor;
            var cards = new StatsTilesPanel { Least = 176 * factor, Most = 250 * factor, Gap = 7 };
            foreach (var row in lane) cards.Children.Add(BuildCivStandout(row));
            body = cards;
        }

        var ground = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        ground.GradientStops.Add(new GradientStop(Color.FromArgb(0x2B, tint.R, tint.G, tint.B), 0));
        ground.GradientStops.Add(new GradientStop(Color.FromArgb(0x09, tint.R, tint.G, tint.B), .7));
        ground.Freeze();
        return LaneRow(Strings.Get(title), StatsWords.Counted("StsCiv", lane.Count), TierInk(tier), mark, ground, body);
    }

    private static Border LaneRow(string title, string count, Brush ink, string? mark, Brush ground, FrameworkElement body)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = StatsText(title, "StatsRowNameSizeCompact", "StatsStrong", FontWeights.SemiBold);
        name.Foreground = ink;
        name.TextWrapping = TextWrapping.Wrap;
        if (mark == null) words.Children.Add(name);
        else
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            var icon = SocialParts.Icon(mark, 14, ink.ToString(), 2.2);
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 3, 6, 0);
            line.Children.Add(icon);
            line.Children.Add(WithColumn(name, 1));
            words.Children.Add(line);
        }
        var said = StatsText(count, "StatsDeckCountSize", mark == null ? "StatsLabel" : "StatsProse", FontWeights.Normal);
        said.HorizontalAlignment = HorizontalAlignment.Left;
        said.Margin = new Thickness(0, 2, 0, 0);
        words.Children.Add(said);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112 * TextScale.CurrentFactor + 8) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        words.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(words);
        body.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(WithColumn(body, 1));
        return new Border { Padding = new Thickness(14, 7, 8, 7), CornerRadius = new CornerRadius(11), Background = ground, Child = row, Tag = "StatsLane" };
    }

    /// <summary>The flag with a blue ring around the player's own, which takes no room.</summary>
    private FrameworkElement StatsRingedFlag(CivBoardRow row, double size)
    {
        var flag = StatsFlag(row.Civ, size, 6);
        if (!SameCiv(row.Label, StatsMyCiv())) return flag;
        var ring = new Border { BorderThickness = new Thickness(2), Padding = new Thickness(2), Margin = new Thickness(-4), CornerRadius = new CornerRadius(10), Child = flag };
        ring.SetResourceReference(Border.BorderBrushProperty, "StatsMeRim");
        return new Grid { Width = size, Height = size, Children = { ring } };
    }

    /// <summary>One that stands out: its record and the band its percentage moves in.</summary>
    private FrameworkElement BuildCivStandout(CivBoardRow row)
    {
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        if (StatsUsesFlags())
        {
            var flag = StatsRingedFlag(row, 40);
            flag.Margin = new Thickness(0, 0, 8, 0);
            head.Children.Add(flag);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = StatsText(row.Label, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        name.Foreground = Brushes.White;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(name);
        var figures = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 0) };
        var percent = StatsMono(PercentText(row.Percent), "StatsSubtitleSize", "StatsStrong", FontWeights.SemiBold);
        percent.Foreground = TierInk(row.Tier);
        figures.Children.Add(percent);
        var record = StatsMono(StatsWords.Record(row.Wins, row.Losses), "StatsNoteSize", "StatsSoft", FontWeights.Normal);
        record.Margin = new Thickness(8, 0, 0, 0);
        figures.Children.Add(record);
        words.Children.Add(figures);
        head.Children.Add(WithColumn(words, 1));

        var stack = new StackPanel();
        stack.Children.Add(head);
        var bar = BuildRangeBar(row, 14);
        bar.Margin = new Thickness(0, 7, 5, 0);
        stack.Children.Add(bar);
        var button = StatsSoftButton("Stats:Civ:" + row.Label, SpokenCiv(row), stack, 9);
        button.Padding = new Thickness(10, 9, 6, 7);
        button.Background = Solid("#6109111E");
        button.ToolTip = TooltipHelper.Wrap(RangeTip(row));
        button.Click += (_, _) => OpenStatsCiv(row.Civ);
        return button;
    }

    private static string RangeTip(CivBoardRow row)
        => Strings.Format("StsRangeTip", (int)Math.Round(row.Range.Low), (int)Math.Round(row.Range.High));

    private FrameworkElement BuildCivTile(CivBoardRow row)
    {
        var stack = new StackPanel();
        if (StatsUsesFlags()) stack.Children.Add(StatsRingedFlag(row, _statsLayout.TileFlag));
        bool percent = row.Tier != CivTier.Few;
        var figure = StatsMono(percent ? PercentText(row.Percent) : StatsWords.Record(row.Wins, row.Losses), "StatsBodySize", "StatsFigure", FontWeights.SemiBold);
        figure.Foreground = TierInk(row.Tier);
        figure.HorizontalAlignment = HorizontalAlignment.Center;
        figure.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(figure);
        var name = StatsText(row.Label, "StatsDeckCountSize", "StatsSoft", FontWeights.Normal);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(2, 1, 2, 0);
        stack.Children.Add(name);
        var button = StatsSoftButton("Stats:Civ:" + row.Label, SpokenCiv(row), stack, 9);
        button.Width = _statsLayout.TileWidth * TextScale.CurrentFactor;
        button.Padding = new Thickness(0, 6, 0, 5);
        button.Margin = new Thickness(0, 0, 2, 2);
        button.ToolTip = TooltipHelper.Wrap(Strings.Format("StsRecordTip", row.Wins, row.Losses));
        button.Click += (_, _) => OpenStatsCiv(row.Civ);
        return button;
    }

    // ---------------------------------------------------------------- the list

    private const double ListGap = 14;

    /// <summary>The list's columns: the bar takes its 240 first and the name what is left.</summary>
    private static Grid CivListGrid()
    {
        double factor = TextScale.CurrentFactor;
        var grid = new Grid();
        void Column(GridLength width, double least = 0, double most = double.PositiveInfinity)
        {
            if (grid.ColumnDefinitions.Count > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ListGap) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width, MinWidth = least, MaxWidth = most });
        }
        Column(new GridLength(1, GridUnitType.Star), 130 * factor);
        Column(new GridLength(62 * factor));
        Column(new GridLength(62 * factor));
        Column(new GridLength(1000, GridUnitType.Star), 100 * factor, 240 * factor);
        Column(new GridLength(48 * factor));
        Column(new GridLength(62 * factor));
        return grid;
    }

    private FrameworkElement BuildCivList(IReadOnlyList<CivBoardRow> rows)
    {
        var list = new StackPanel { Tag = "StatsList" };
        var head = CivListGrid();
        head.Margin = new Thickness(10, 0, 10, 0);
        head.Children.Add(ListHeader(CivSort.Name, "StsColCiv", HorizontalAlignment.Left));
        head.Children.Add(WithColumn(ListHeader(CivSort.Played, "StsColPlayed", HorizontalAlignment.Right), 2));
        var record = StatsText(Strings.Get("StsColRecord"), "StatsDeckCountSize", "StatsLabel", FontWeights.SemiBold);
        record.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(WithColumn(record, 4));
        var percent = WithColumn(ListHeader(CivSort.Percent, "StsColPercent", HorizontalAlignment.Right), 6);
        Grid.SetColumnSpan(percent, 3);
        head.Children.Add(percent);
        head.Children.Add(WithColumn(ListHeader(CivSort.Length, "StsColLength", HorizontalAlignment.Right), 10));
        list.Children.Add(StatsRule(head, "StatsHeadRule"));

        var sorted = CivBoardView.Sorted(rows, _statsSort, _statsSortDescending);
        var body = new StackPanel { Margin = new Thickness(0, 3, 0, 0) };
        foreach (var row in _statsListAll ? sorted : sorted.Take(StatsPageLayout.ListShown)) body.Children.Add(BuildCivListRow(row));
        list.Children.Add(body);
        if (sorted.Count > StatsPageLayout.ListShown)
        {
            var more = StatsMoreLink("ListAll", _statsListAll ? Strings.Get("StsSeeLess") : Strings.Format("StsSeeAllCivs", sorted.Count), () => _statsListAll = !_statsListAll);
            more.Margin = new Thickness(0, 8, 0, 0);
            list.Children.Add(more);
        }
        return list;
    }

    private FrameworkElement ListHeader(CivSort by, string key, HorizontalAlignment side)
    {
        bool on = _statsSort == by;
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = side };
        var words = StatsText(Strings.Get(key), "StatsDeckCountSize", on ? "StatsStrong" : "StatsLabel", FontWeights.SemiBold);
        line.Children.Add(words);
        if (on)
        {
            var arrow = SocialParts.Icon("M5.5 8l4.5 4.5L14.5 8", 11, "#FFFFFF", 2.2);
            arrow.Margin = new Thickness(3, 1, 0, 0);
            arrow.RenderTransformOrigin = new Point(.5, .5);
            if (!_statsSortDescending) arrow.RenderTransform = new RotateTransform(180);
            line.Children.Add(arrow);
        }
        var button = StatsSoftButton("Stats:Sort:" + by, Strings.Format("StsSortBy", Strings.Get(key).ToLower(Strings.Culture)), line, 4);
        button.MinHeight = 26;
        button.HorizontalAlignment = side;
        button.Click += (_, _) =>
        {
            if (_statsSort == by) _statsSortDescending = !_statsSortDescending;
            else
            {
                _statsSort = by;
                _statsSortDescending = by != CivSort.Name;
            }
            RenderStatsTab();
        };
        return button;
    }

    private FrameworkElement BuildCivListRow(CivBoardRow row)
    {
        var grid = CivListGrid();
        var who = new Grid();
        who.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        who.ColumnDefinitions.Add(new ColumnDefinition());
        if (StatsUsesFlags())
        {
            var flag = StatsFlag(row.Civ, 20, 3);
            flag.Margin = new Thickness(0, 0, 9, 0);
            who.Children.Add(flag);
        }
        var name = StatsText(row.Label, "StatsRowNameSizeCompact", SameCiv(row.Label, StatsMyCiv()) ? "StatsLink" : "StatsStrong", FontWeights.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        who.Children.Add(WithColumn(name, 1));
        grid.Children.Add(who);

        var played = StatsMono(StatsWords.Number(row.Played), "StatsBodySize", "StatsFigure", FontWeights.SemiBold);
        played.HorizontalAlignment = HorizontalAlignment.Right;
        grid.Children.Add(WithColumn(played, 2));
        grid.Children.Add(WithColumn(BuildRecordCell(row.Wins, row.Losses), 4));

        if (row.ShowsPercent)
        {
            var bar = BuildRangeBar(row, 18);
            bar.ToolTip = TooltipHelper.Wrap(RangeTip(row));
            grid.Children.Add(WithColumn(bar, 6));
            var percent = StatsMono(PercentText(row.Percent), "StatsBodySize", "StatsFigure", FontWeights.SemiBold);
            percent.Foreground = TierInk(row.Tier);
            percent.HorizontalAlignment = HorizontalAlignment.Right;
            grid.Children.Add(WithColumn(percent, 8));
        }
        else
        {
            var few = StatsText(Strings.Get("StsTooFewDecided"), "StatsNoteSize", "StatsLabel", FontWeights.Normal);
            few.TextTrimming = TextTrimming.CharacterEllipsis;
            var cell = WithColumn(few, 6);
            Grid.SetColumnSpan(cell, 3);
            grid.Children.Add(cell);
        }
        if (row.Minutes is int minutes)
        {
            var length = StatsMono(Strings.Format("StsMinutes", minutes), "StatsProseSize", "StatsProse", FontWeights.Normal);
            length.HorizontalAlignment = HorizontalAlignment.Right;
            grid.Children.Add(WithColumn(length, 10));
        }

        var button = StatsSoftButton("Stats:Civ:" + row.Label, SpokenCiv(row), grid, 7);
        button.MinHeight = 34;
        button.Padding = new Thickness(10, 0, 10, 0);
        button.Click += (_, _) => OpenStatsCiv(row.Civ);
        return button;
    }
}
