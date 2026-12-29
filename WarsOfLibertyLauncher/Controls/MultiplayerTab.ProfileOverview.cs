using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The profile's Overview (design 140a): the ELO and its curve, the last matches, the best medals, the
/// rivals and the civilizations. Every card leads to the section that has the rest.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The <c>Tag</c> of each card, so the tests find them.</summary>
    internal const string EloCardTag = "ProfileElo", LatestCardTag = "ProfileLatest", MedalsCardTag = "ProfileMedals",
        RivalsCardTag = "ProfileRivals", CivsCardTag = "ProfileCivs", ProfileRecordTag = "ProfileRecord";

    /// <summary>The ladder the page shows; null = not chosen yet (1v1, or teams for who only plays those).</summary>
    private bool? _profileTeam;

    private bool _rivalsExpanded;

    /// <summary>A profile opens on its best foot, whoever's it is: nothing chosen on the one before stays.</summary>
    private void ResetProfileChoices()
    {
        _profileTeam = null;
        _rivalsExpanded = false;
        ShowAllHistory();
        _civsMineOrder = _civsRivalOrder = CivOrder.Played;
        _medalFilter = MedalFilter.All;
        _medalNoticeOpen = false;
        _achvModPick = null;
        _achvOpening = null;
        CloseCustomize();
        // Last: whoever is opening one match has said which, and everything above forgets it.
        if (_profileOpensOn is not { } match) return;
        ShowHistoryMatch(match.Id);
        _historySaysOlder = match.SaysOlder;
    }

    private bool ProfileShowsTeams(LadderStandings ladders)
        => _profileTeam ?? (ProfileModeView.ShapeOf(ladders.Default) == ProfileModeShape.NoGames
                            && ProfileModeView.ShapeOf(ladders.Team) != ProfileModeShape.NoGames);

    private void RenderProfileOverview(Panel page)
    {
        // Everything else here reads the standing or sits beside it, so with no standing there is nothing
        // true to draw next to these two.
        switch (RatingState)
        {
            case ProfileRatingState.Loading:
                page.Children.Add(BuildProfileSkeleton());
                return;
            case ProfileRatingState.Failed:
                page.Children.Add(BuildProfileRatingFailed());
                return;
        }

        var shape = ShapeOfProfile();
        double gap = ProfileLayout.Gap(shape);
        if (!_renderingOtherProfile && BuildRefundNotice() is { } refund) page.Children.Add(refund);
        if (_renderingOtherProfile && _cachedStanding?.RatingPrivate == true) page.Children.Add(BuildPrivateRatingNotice(gap));

        var (ladders, legacy) = ProfileLadders(_cachedStanding!);
        bool team = ProfileShowsTeams(ladders);
        var elo = BuildEloCard(ladders, legacy, team);
        var latest = BuildLatestCard();
        var versus = BuildVersusCard();
        var medals = BuildMedalsCard();
        var rivals = legacy ? null : BuildRivalsCard(ladders, team);
        var civs = BuildCivsCard();

        if (shape.OneColumn)
        {
            foreach (var card in new[] { elo, versus, medals, latest, rivals, civs })
            {
                if (card == null) continue;
                card.Margin = new Thickness(0, 0, 0, gap);
                page.Children.Add(card);
            }
            return;
        }

        // The last card of each column takes the room that is left, so both end on one line.
        static Grid Column(double gap, params FrameworkElement?[] cards)
        {
            var column = new Grid();
            var there = cards.Where(c => c != null).Select(c => c!).ToList();
            for (int i = 0; i < there.Count; i++)
            {
                bool last = i == there.Count - 1;
                column.RowDefinitions.Add(new RowDefinition { Height = last ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                there[i].Margin = new Thickness(0, 0, 0, last ? 0 : gap);
                Grid.SetRow(there[i], i);
                column.Children.Add(there[i]);
            }
            return column;
        }

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ProfileLayout.RightColumn(shape)) });
        columns.Children.Add(Column(gap, elo, latest));
        columns.Children.Add(WithColumn(Column(gap, versus, medals, rivals, civs), 2));
        page.Children.Add(columns);
    }

    private ProfileRatingState RatingState => ProfileRatingView.StateOf(
        _cachedStanding != null, _standingFailed, ConnectivityState.IsOffline);

    /// <summary>The first card before it has anything to say.</summary>
    private static UIElement BuildProfileSkeleton()
    {
        var stack = new StackPanel();
        void Bar(double width, double height, byte alpha, double top) => stack.Children.Add(new Border
        {
            Width = width, Height = height, CornerRadius = new CornerRadius(Math.Min(7, height / 2)), Margin = new Thickness(0, top, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255)),
        });
        Bar(80, 11, 26, 0);
        Bar(150, 40, 20, 22);
        Bar(380, 11, 18, 22);
        Bar(290, 11, 15, 12);
        return ProfileGlass(stack, new Thickness(18, 18, 18, 22));
    }

    /// <summary>The standing did not arrive. The decks do not depend on it.</summary>
    private Border BuildProfileRatingFailed()
    {
        var stack = new StackPanel();
        stack.Children.Add(StatsText(Strings.Get("MpProfileRatingFailedTitle"), "StatsSubtitleSize", "WindowNoticeTitle", FontWeights.SemiBold));
        var body = StatsProse(Strings.Get(_renderingOtherProfile ? "MpProfileOtherFailedBody" : "MpProfileRatingFailedBody"), "StatsBodySize");
        body.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(body);
        stack.Children.Add(ProfileRetry(() =>
        {
            _standingFailed = false;
            AskOtherProfileAgain();
        }));
        var card = ProfileGlass(stack, new Thickness(18, 16, 18, 16));
        card.SetResourceReference(Border.BorderBrushProperty, "WindowNoticeRim");
        return card;
    }

    /// <summary>What "Try again" does before the page is drawn: drawing it is what asks the server.</summary>
    private void AskHistoryAgain()
    {
        AskOtherProfileAgain();
        if (_profileOther != null) return;
        _historyError = null;
        _historyFetchedUtc = DateTime.MinValue;
    }

    /// <summary>Another player's answers are kept in the cache, which waits before it asks a failing server again.</summary>
    private void AskOtherProfileAgain()
    {
        if (_profileOther is not { } other) return;
        var entry = _profileCache.Get(other.Id, DateTime.UtcNow);
        entry.AskedUtc = DateTime.MinValue;
        entry.HistoryError = null;
        entry.StandingFailed = false;
    }

    private Button ProfileRetry(Action before)
    {
        var retry = new Button { Content = Strings.Get("MpStatsRetry"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        retry.SetResourceReference(StyleProperty, "WindowSecondaryButton");
        System.Windows.Automation.AutomationProperties.SetAutomationId(retry, "Profile:Retry");
        retry.Click += (_, _) =>
        {
            before();
            RenderProfileTab();
        };
        return retry;
    }

    // ---------------------------------------------------------------- the ELO

    private Border BuildEloCard(LadderStandings ladders, bool legacy, bool team)
    {
        var ladder = team ? ladders.Team : ladders.Default;
        var shape = ProfileModeView.ShapeOf(ladder);
        var stack = new Grid();
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // An older server has one ladder to show, and nothing to switch to.
        var modes = legacy ? null : ProfileSwitch("Mode", new[] { false, true }.Select(t => (ModeName(t), t == team, (Action)(() =>
        {
            _profileTeam = t;
            _rivalsExpanded = false;
            RenderProfileTab();
        }))));
        stack.Children.Add(ProfileCardHead(Strings.Get("MpProfileEloTitle"), null, modes));

        var middle = shape switch
        {
            ProfileModeShape.NoGames => BuildEloEmpty(team),
            ProfileModeShape.Placement => BuildEloPlacing(ladder!, team),
            _ => BuildEloRanked(ladder!, shape == ProfileModeShape.Inactive, team),
        };
        middle.Margin = new Thickness(0, 12, 0, 12);
        middle.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(middle, 1);
        stack.Children.Add(middle);

        var strip = BuildEloStrip(ladders, legacy, team);
        Grid.SetRow(strip, 2);
        stack.Children.Add(strip);

        var card = ProfileGlass(stack, new Thickness(18, 14, 18, 14));
        card.MinHeight = 330;
        card.Tag = EloCardTag;
        return card;
    }

    private FrameworkElement BuildEloEmpty(bool team)
    {
        var words = StatsProse(Strings.Get(team
            ? _renderingOtherProfile ? "MpProfileEloNoneTeamThem" : "MpProfileEloNoneTeam"
            : _renderingOtherProfile ? "MpProfileEloNoneThem" : "MpProfileEloNone"), "StatsBodySize");
        words.TextAlignment = TextAlignment.Center;
        words.HorizontalAlignment = HorizontalAlignment.Center;
        words.MaxWidth = 460;
        return words;
    }

    private static TextBlock EloFigure(string text, string ink)
    {
        var figure = new TextBlock { FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Left };
        figure.Inlines.Add(new Run(text));
        figure.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        figure.SetResourceReference(TextBlock.FontSizeProperty, "ProfileEloSize");
        figure.SetResourceReference(TextBlock.ForegroundProperty, ink);
        ModDialogChrome.SetTightLine(1.05, figure);
        return figure;
    }

    /// <summary>The figure on the left and its picture on the right, whatever each of them is.</summary>
    private static Grid EloHalves(FrameworkElement left, FrameworkElement right)
    {
        var halves = new Grid();
        halves.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 150 });
        halves.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        halves.ColumnDefinitions.Add(new ColumnDefinition());
        left.VerticalAlignment = VerticalAlignment.Center;
        right.VerticalAlignment = VerticalAlignment.Center;
        halves.Children.Add(left);
        halves.Children.Add(WithColumn(right, 2));
        return halves;
    }

    private FrameworkElement BuildEloRanked(LadderStanding ladder, bool inactive, bool team)
    {
        var points = ProfileCurveView.Points(_historyRows, team, ProfileViewerId, DateTime.Today);
        var left = new StackPanel();
        if (SubjectRatingHidden(ladder))
        {
            // The server sent no number, and drawing the field would print 0.
            var hidden = EloFigure(Strings.Get("MpEloHiddenPrivate"), "StatsProse");
            hidden.SetResourceReference(TextBlock.FontSizeProperty, "StatsHeroSize");
            hidden.ToolTip = TooltipHelper.Wrap(Strings.Get("MpEloHiddenPrivateTip"));
            return hidden;
        }
        var figure = EloFigure(PlacementView.RatingText(ladder.Rating), inactive ? "StatsSoft" : "StatsStrong");
        if (!inactive) figure.Foreground = Brushes.White;
        left.Children.Add(figure);

        if (points.Count >= ProfileCurveView.Fewest)
        {
            int first = (int)Math.Round(points[0].Value), now = (int)Math.Round(points[^1].Value), delta = now - first;
            var chip = new Border
            {
                MinHeight = 22, Padding = new Thickness(9, 1, 9, 1), CornerRadius = new CornerRadius(11), VerticalAlignment = VerticalAlignment.Center,
                Child = StatsMono(RatingDisplay.FormatDelta(delta) ?? "0", "StatsProseSize", delta >= 0 ? "StatsWin" : "StatsLoss", FontWeights.SemiBold),
            };
            chip.SetResourceReference(Border.BackgroundProperty, delta >= 0 ? "ProfileGainFill" : "ProfileLossFill");
            int matches = points.Count(p => p.MatchId != null);
            var over = StatsText(matches == 1 ? Strings.Get("MpProfileEloOverOne") : Strings.Format("MpProfileEloOver", matches), "StatsNoteSize", "StatsProse", FontWeights.Normal);
            over.Margin = new Thickness(9, 0, 0, 0);
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Background = Brushes.Transparent };
            line.Children.Add(chip);
            line.Children.Add(over);
            line.ToolTip = TooltipHelper.Wrap(Strings.Format("MpProfileCurveChangeTip", first, now));
            left.Children.Add(line);
        }

        // The highest and the lowest of all time, which the curve does not reach. An older server sends none.
        void Extreme(string key, double? value, string? at, double top)
        {
            if (value is not { } figureAt) return;
            string text = ShortDate.Parse(at) is { } when
                ? Strings.Format(key, PlacementView.RatingText(figureAt), ShortDate.Format(when))
                : Strings.Format(key, PlacementView.RatingText(figureAt), "").TrimEnd(' ', ',');
            var words = StatsText(text, "StatsNoteSize", "StatsNote", FontWeights.Normal);
            words.Margin = new Thickness(0, top, 0, 0);
            left.Children.Add(words);
        }
        Extreme("MpProfileEloPeak", ladder.RatingPeak, ladder.RatingPeakAt, 11);
        if (!inactive) Extreme("MpProfileEloLow", ladder.RatingLow, ladder.RatingLowAt, 3);

        FrameworkElement right;
        if (points.Count >= ProfileCurveView.Fewest) right = BuildCurve(points, ladder);
        else
        {
            var few = StatsProse(points.Count == 2
                ? Strings.Format("MpProfileCurveCompact", points[0].Rating, points[1].Rating,
                    RatingDisplay.FormatDelta((int)Math.Round(points[1].Value - points[0].Value)) ?? "0", 1)
                : Strings.Get("MpProfileCurveTooFew"), "StatsBodySize");
            few.TextAlignment = TextAlignment.Center;
            right = few;
        }
        var halves = EloHalves(left, right);
        if (!inactive) return halves;

        var both = new StackPanel();
        both.Children.Add(halves);
        both.Children.Add(BuildInactiveNotice(ladder, Strings.Format(_renderingOtherProfile ? "MpInactiveNoticeOther"
            : ladder.OffTableInactive ? "MpInactiveNoticeOff" : "MpInactiveNotice", InactiveDaysOf(team))));
        return both;
    }

    private FrameworkElement BuildCurve(IReadOnlyList<CurvePoint> points, LadderStanding ladder)
    {
        var age = RankAges.ForElo(ladder.Rating);
        var (main, light) = RankAgeColors.Of(age);
        var today = DateTime.Today;
        var stack = new StackPanel();
        stack.Children.Add(new RatingCurveChart(points, main, light, Math.Round(168 * Math.Max(1, TextScale.CurrentFactor)), today, OpenHistoryMatch));

        var axis = new Grid { Margin = new Thickness(0, 4, Math.Round(40 * Math.Max(1, TextScale.CurrentFactor)), 0) };
        for (int i = 0; i < 3; i++) axis.ColumnDefinitions.Add(new ColumnDefinition());
        var ends = new[] { points[0], points[points.Count / 2], points[^1] };
        for (int i = 0; i < ends.Length; i++)
        {
            // Matches of one evening: the day is written once.
            string? word = ends[i].Day(today);
            if (i < 2 && word == ends[2].Day(today) || i == 1 && word == ends[0].Day(today)) continue;
            var day = StatsText(word ?? "", "StatsNoteSize", "StatsNote", FontWeights.Normal);
            day.HorizontalAlignment = i switch { 0 => HorizontalAlignment.Left, 1 => HorizontalAlignment.Center, _ => HorizontalAlignment.Right };
            axis.Children.Add(WithColumn(day, i));
        }
        stack.Children.Add(axis);
        return stack;
    }

    /// <summary>Placement: the provisional figure with its "?", a square a match, and how many are left.</summary>
    private FrameworkElement BuildEloPlacing(LadderStanding ladder, bool team)
    {
        int required = PlacementRequiredFor(ladder, team);
        int played = Math.Min(ladder.PlacementPlayed > 0 ? ladder.PlacementPlayed : ladder.GamesPlayed, required);
        var left = new StackPanel();
        if (SubjectRatingHidden(ladder))
        {
            // Somebody else's rating is theirs alone until placement ends.
            var hidden = EloFigure(Strings.Format("MpPlacementProgressShort", played, required), "StatsSoft");
            hidden.ToolTip = TooltipHelper.Wrap(Strings.Get("MpEloHiddenPlacementTip"));
            left.Children.Add(hidden);
        }
        else
        {
            var figure = EloFigure(PlacementView.RatingText(ladder.Rating), "StatsSoft");
            var mark = new Run("?");
            mark.SetResourceReference(TextElement.ForegroundProperty, "ProfileAmber");
            figure.Inlines.Add(mark);
            figure.ToolTip = TooltipHelper.Wrap(Strings.Get("MpEloProvisionalTip"));
            left.Children.Add(figure);
            left.Children.Add(StatsText(Strings.Get("MpProfileEloProvisional"), "StatsNoteSize", "StatsProse", FontWeights.Normal));
        }

        var right = new StackPanel();
        var head = StatsText(Strings.Format("MpPlacementProgress", played, required), "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        right.Children.Add(head);
        var cells = new WrapPanel { Tag = "PlacementSegments", Margin = new Thickness(0, 10, 0, 0) };
        var segments = PlacementView.Segments(played, required, ladder.PlacementResults);
        for (int i = 0; i < segments.Count; i++) cells.Children.Add(BuildPlacementCell(segments[i], i));
        right.Children.Add(cells);
        int remaining = PlacementView.Remaining(played, required);
        if (remaining > 0)
        {
            string key = _renderingOtherProfile
                ? remaining == 1 ? "MpProfileEloLeftOneThem" : "MpProfileEloLeftThem"
                : remaining == 1 ? "MpProfileEloLeftOne" : "MpProfileEloLeft";
            var words = StatsProse(remaining == 1 ? Strings.Format(key, ModeName(team)) : Strings.Format(key, remaining, ModeName(team)));
            words.Margin = new Thickness(0, 6, 0, 0);
            right.Children.Add(words);
        }
        return EloHalves(left, right);
    }

    private static FrameworkElement BuildPlacementCell(PlacementView.Segment segment, int index)
    {
        bool won = segment == PlacementView.Segment.Win, lost = segment == PlacementView.Segment.Loss;
        double size = Math.Round(44 * Math.Max(1, TextScale.CurrentFactor));
        var cell = new Grid { Width = size, Height = size, Margin = new Thickness(0, 0, 8, 6) };
        if (segment == PlacementView.Segment.Pending)
        {
            var rim = new Rectangle { RadiusX = 9, RadiusY = 9, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 } };
            rim.SetResourceReference(Shape.StrokeProperty, "StatsDimBar");
            cell.Children.Add(rim);
        }
        else
        {
            var fill = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1) };
            fill.SetResourceReference(Border.BackgroundProperty, won ? "ProfileGainFill" : lost ? "ProfileLossFill" : "StatsChipFill");
            fill.SetResourceReference(Border.BorderBrushProperty, won ? "ProfileGainRim" : lost ? "ProfileLossRim" : "StatsChipRim");
            cell.Children.Add(fill);
        }
        var label = StatsText(won ? Strings.Get("MpPlacementWinShort") : lost ? Strings.Get("MpPlacementLossShort")
            : segment == PlacementView.Segment.Pending ? (index + 1).ToString(CultureInfo.InvariantCulture) : "",
            won || lost ? "StatsBandSize" : "StatsBodySize", won ? "StatsWin" : lost ? "StatsLoss" : "StatsNote", FontWeights.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        cell.Children.Add(label);
        return cell;
    }

    // ---------------------------------------------------------------- the strip under it

    /// <summary>The record, the streaks and the other ladder, in a line under the figure.</summary>
    private FrameworkElement BuildEloStrip(LadderStandings ladders, bool legacy, bool team)
    {
        var ladder = team ? ladders.Team : ladders.Default;
        var shape = ProfileModeView.ShapeOf(ladder);
        var cells = new List<(FrameworkElement Cell, double Weight)>();
        if (shape != ProfileModeShape.NoGames)
        {
            cells.Add((BuildRecordStat(ladder!), 1));
            // The old payload carried no streaks: zeros would be a claim it never made.
            if (!legacy)
            {
                cells.Add((BuildStreakStat(ladder!, team), 1.36));
                cells.Add((BuildLongestStat(ladder!), 1.17));
            }
        }
        if (!legacy) cells.Add((BuildOtherLadderStat(ladders, team), 1.3));

        // Four in a row as drawn; two rows of two where the text needs it.
        double room = (ShapeOfProfile() is { OneColumn: true } ? ProfileContentWidth
            : ProfileContentWidth - ProfileLayout.RightColumn(ShapeOfProfile())) / Math.Max(1, TextScale.CurrentFactor);
        bool two = cells.Count > 2 && room < 620;
        var strip = new Grid();
        int across = two ? 2 : cells.Count;
        for (int i = 0; i < across; i++)
            strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(two ? 1 : cells[i].Weight, GridUnitType.Star) });
        for (int i = 0; i < cells.Count; i += across) strip.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < cells.Count; i++)
        {
            bool first = i % across == 0;
            var box = new Border
            {
                Child = cells[i].Cell, Padding = new Thickness(first ? 0 : 15, 0, 8, 0), BorderThickness = new Thickness(first ? 0 : 1, 0, 0, 0),
                Margin = new Thickness(0, i >= across ? 14 : 0, 0, 0),
            };
            box.SetResourceReference(Border.BorderBrushProperty, "StatsHeadRule");
            Grid.SetRow(box, i / across);
            strip.Children.Add(WithColumn(box, i % across));
        }
        var line = new Border { Child = strip, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 14, 0, 0) };
        line.SetResourceReference(Border.BorderBrushProperty, "StatsHeadRule");
        return line;
    }

    /// <summary>One cell of the strip: its label, its figure with what goes beside it, and its note.</summary>
    private static StackPanel ProfileStat(string label, FrameworkElement figure, string? note)
    {
        var cell = new StackPanel();
        var title = StatsText(label, "StatsNoteSize", "StatsProse", FontWeights.Normal);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        cell.Children.Add(title);
        figure.Margin = new Thickness(0, 7, 0, 0);
        cell.Children.Add(figure);
        if (!string.IsNullOrEmpty(note))
        {
            var under = StatsProse(note, "StatsDeckCountSize", "StatsNote");
            under.Margin = new Thickness(0, 7, 0, 0);
            cell.Children.Add(under);
        }
        return cell;
    }

    private static TextBlock ProfileFigure(string text, string ink)
        => StatsMono(text, "ProfileCellFigureSize", ink, FontWeights.SemiBold);

    private static StackPanel BuildRecordStat(LadderStanding ladder)
    {
        var figure = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        figure.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        figure.SetResourceReference(TextBlock.FontSizeProperty, "ProfileCellFigureSize");
        var record = ProfileModeView.RecordOf(ladder);
        var tally = new Run(record is { } r ? r.Wins + "–" + r.Losses : Strings.Get("MpDash")) { FontWeight = FontWeights.SemiBold };
        tally.SetResourceReference(TextElement.ForegroundProperty, "StatsStrong");
        figure.Inlines.Add(tally);
        // Too few decided for a rate: the record and the count, never 0 % or 100 %.
        if (record?.Percent is { } percent)
        {
            var share = new Run("  " + percent + " %") { FontWeight = FontWeights.SemiBold };
            share.SetResourceReference(TextElement.FontSizeProperty, "StatsProseSize");
            share.SetResourceReference(TextElement.ForegroundProperty, ProfilePercentInk(percent));
            figure.Inlines.Add(share);
        }
        var cell = ProfileStat(Strings.Get("MpProfileCellRecord"), figure, record == null ? null
            : Strings.Format(record.Decided == 1 ? "MpProfileFactDecidedOne" : "MpProfileFactDecided", record.Decided));
        cell.Tag = ProfileRecordTag;
        return cell;
    }

    /// <summary>Green from half of them, amber down to three in ten, red under it.</summary>
    internal static string ProfilePercentInk(int percent) => percent >= 50 ? "StatsWin" : percent >= 30 ? "ProfileAmber" : "StatsLoss";

    private StackPanel BuildStreakStat(LadderStanding ladder, bool team)
    {
        var streak = ProfileStreakView.For(ladder, _historyRows, team);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(ProfileFigure(streak.Count.ToString(CultureInfo.InvariantCulture), streak.Count > 0 ? "StatsWin" : "StatsSoft"));
        foreach (var pip in streak.Pips)
        {
            var square = new Rectangle
            {
                Width = 9, Height = 9, RadiusX = 2, RadiusY = 2, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(line.Children.Count == 1 ? 9 : 3, 0, 0, 0), Opacity = pip.Inside ? 1 : .45,
            };
            square.SetResourceReference(Shape.FillProperty, pip.Won ? "MpOk" : "StatsBarLoss");
            line.Children.Add(square);
        }
        var cell = ProfileStat(Strings.Get("MpProfileCellNow"), line, streak.Note);
        cell.Background = Brushes.Transparent;
        cell.ToolTip = TooltipHelper.Wrap(Strings.Get("MpProfileStreakTip"));
        return cell;
    }

    private static StackPanel BuildLongestStat(LadderStanding ladder)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(ProfileFigure(ladder.StreakBest.ToString(CultureInfo.InvariantCulture), ladder.StreakBest > 0 ? "StatsWin" : "StatsSoft"));
        var unit = StatsText(Strings.Get(ladder.StreakBest == 1 ? "MpProfileStreakWinOne" : "MpProfileStreakWinMany"), "StatsProseSize", "StatsSoft", FontWeights.Normal);
        unit.Margin = new Thickness(7, 0, 0, 0);
        line.Children.Add(unit);
        return ProfileStat(Strings.Get("MpProfileCellLongest"), line, ladder.LossStreakBest <= 0 ? null
            : ladder.LossStreakBest == 1 ? Strings.Get("MpProfileCellLongestNoteOne") : Strings.Format("MpProfileCellLongestNote", ladder.LossStreakBest));
    }

    /// <summary>The ladder that is not on show: its figure, or how far its placement is.</summary>
    private StackPanel BuildOtherLadderStat(LadderStandings ladders, bool team)
    {
        bool other = !team;
        var ladder = other ? ladders.Team : ladders.Default;
        var shape = ProfileModeView.ShapeOf(ladder);
        if (shape == ProfileModeShape.NoGames)
            return ProfileStat(ModeName(other), ProfileFigure(Strings.Get("MpDash"), "StatsSoft"), Strings.Get("MpProfileCellNoGames"));
        if (shape == ProfileModeShape.Placement)
        {
            int required = PlacementRequiredFor(ladder, other);
            int played = Math.Min(ladder!.PlacementPlayed > 0 ? ladder.PlacementPlayed : ladder.GamesPlayed, required);
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(ProfileFigure(Strings.Format("MpPlacementProgressShort", played, required), "ProfileAmber"));
            double wide = required > 5 ? 7 : 14;
            foreach (var segment in PlacementView.Segments(played, required, ladder.PlacementResults))
            {
                bool won = segment == PlacementView.Segment.Win, lost = segment == PlacementView.Segment.Loss;
                var mark = new Border { Width = wide, Height = 8, CornerRadius = new CornerRadius(2), BorderThickness = new Thickness(won || lost ? 0 : 1), Margin = new Thickness(line.Children.Count == 1 ? 9 : 3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                if (won || lost) mark.SetResourceReference(Border.BackgroundProperty, won ? "MpOk" : "StatsBarLoss");
                mark.SetResourceReference(Border.BorderBrushProperty, "StatsDimBar");
                line.Children.Add(mark);
            }
            return ProfileStat(ModeName(other), line, Strings.Get("MpProfileCellPlacing"));
        }
        bool hidden = SubjectRatingHidden(ladder);
        string? note = shape == ProfileModeShape.Inactive ? Strings.Get("MpProfileCellInactive")
            : ladder!.LadderRank is not > 0 ? null
            : ladder.LadderSize is > 0 ? Strings.Format("MpProfileCellPlaceOf", ladder.LadderRank.Value, ladder.LadderSize.Value)
            : CommunityStatsView.RankedPlayers(_communityStats, other) is > 0 and var size ? Strings.Format("MpProfileCellPlaceOf", ladder.LadderRank.Value, size)
            : Strings.Format("MpProfileCellPlace", ladder.LadderRank.Value);
        return ProfileStat(ModeName(other), hidden ? StatsText(Strings.Get("MpEloHiddenPrivate"), "StatsBodySize", "StatsSoft", FontWeights.SemiBold)
            : ProfileFigure(PlacementView.RatingText(ladder!.Rating), "StatsStrong"), note);
    }

    // ---------------------------------------------------------------- the last matches

    /// <summary>A row of one of the cards: a rule over it, and a click that leads somewhere.</summary>
    private static Border ProfileRow(string id, string name, FrameworkElement content, double height, string? tip, Action open)
    {
        var button = StatsSoftButton(id, name, content, 7);
        button.MinHeight = Math.Round(height * Math.Max(1, TextScale.CurrentFactor));
        // The wash goes past the words on both sides, so they do not touch its edge.
        button.Margin = new Thickness(-8, 1, -8, 1);
        button.Padding = new Thickness(8, 0, 8, 0);
        if (tip != null) button.ToolTip = TooltipHelper.Wrap(tip);
        button.Click += (_, _) => open();
        var row = new Border { Child = button, BorderThickness = new Thickness(0, 1, 0, 0) };
        row.SetResourceReference(Border.BorderBrushProperty, "ProfileRowRule");
        return row;
    }

    private Border BuildLatestCard()
    {
        var stack = new StackPanel();
        var rows = ProfileHistoryView.Filter(_historyRows, HistoryKind.All, null, ProfileViewerId);
        TextBlock? map = null;
        if (MatchHistoryView.TopMap(_historyRows) is { Map: { } top, Count: >= 2 } most)
        {
            map = StatsText(Strings.Format(_renderingOtherProfile ? "MpProfileLatestMapThem" : "MpProfileLatestMap", LocalMatchView.PrettyMap(top), most.Count), "StatsNoteSize", "StatsNote", FontWeights.Normal);
            map.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        var all = rows.Count == 0 ? null : ProfileLink("Latest", Strings.Format("MpProfileSeeAll", rows.Count), () => OpenHistory());
        var head = ProfileCardHead(Strings.Get("MpProfileLatest"), map, all);
        head.Margin = new Thickness(0, 0, 0, 10);
        stack.Children.Add(head);

        if (rows.Count == 0)
        {
            var state = MatchHistoryView.SectionFor(_historyRows, _historyError, _isRefreshingHistory);
            stack.Children.Add(StatsProse(Strings.Get(state switch
            {
                HistorySection.Loading => "MpHistoryLoading",
                HistorySection.Error => "MpHistoryLoadFailed",
                _ => _renderingOtherProfile ? "MpProfileNoMatchesThem" : "MpHistoryEmpty",
            }), "StatsBodySize"));
            if (state == HistorySection.Error)
            {
                var retry = ProfileRetry(AskHistoryAgain);
                retry.Margin = new Thickness(0, 12, 0, 10);
                stack.Children.Add(retry);
            }
        }
        foreach (var row in rows.Take(4)) stack.Children.Add(BuildLatestRow(row));
        if (rows.Count > 0) EnsureProfileFlags();

        var card = ProfileGlass(stack, new Thickness(18, 12, 18, 8));
        card.Tag = LatestCardTag;
        return card;
    }

    private FrameworkElement BuildLatestRow(MatchHistoryRow row)
    {
        double text = Math.Max(1, TextScale.CurrentFactor);
        var grid = new Grid();
        foreach (var width in new[]
                 {
                     new GridLength(40), new GridLength(1.1, GridUnitType.Star), new GridLength(68), new GridLength(1, GridUnitType.Star),
                     new GridLength(Math.Round(76 * text)), new GridLength(Math.Round(94 * text)),
                 })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        grid.Children.Add(BuildVerdictMark(row, 28));
        string versus = ProfileHistoryView.Versus(row, ProfileViewerId);
        grid.Children.Add(WithColumn(BuildRivalCell(row, versus, 24, "StatsRowNameSizeCompact"), 1));
        grid.Children.Add(WithColumn(BuildFlagPair(row, 22, 15), 2));
        var where = StatsText(KindAndMap(row), "StatsProseSize", "StatsProse", FontWeights.Normal);
        where.TextTrimming = TextTrimming.CharacterEllipsis;
        where.Margin = new Thickness(0, 0, 10, 0);
        grid.Children.Add(WithColumn(where, 3));
        grid.Children.Add(WithColumn(BuildDeltaCell(row), 4));
        var when = StatsText(ProfileHistoryView.WhenText(row, DateTime.Today), "StatsNoteSize", "StatsNote", FontWeights.Normal);
        when.HorizontalAlignment = HorizontalAlignment.Right;
        when.TextTrimming = TextTrimming.CharacterEllipsis;
        when.Margin = new Thickness(10, 0, 0, 0);
        grid.Children.Add(WithColumn(when, 5));
        return ProfileRow("Profile:Latest:" + row.Id, versus, grid, 44, null, () => OpenHistoryMatch(row.Id));
    }

    // ---------------------------------------------------------------- the medals

    private Border? BuildMedalsCard()
    {
        if (!AchievementsShown) return null;
        var r = AchvForProfile(fetch: true);
        var stack = new StackPanel();
        void Open() => OpenProfileSection(ProfileSection.Achievements);
        if (r == null || r.IsHidden)
        {
            // Not here yet, or theirs to keep: the card says which, and leads nowhere.
            stack.Children.Add(ProfileCardHead(Strings.Get("MpProfileMedals")));
            var words = StatsProse(Strings.Get(r?.IsHidden == true ? "AchvPrivateThem"
                : !_renderingPreviewProfile && AchvEntryForProfile()?.Failed == true ? "AchvFailed" : "AchvLoading"), "StatsProseSize", "StatsNote");
            words.Margin = new Thickness(0, 8, 0, 0);
            stack.Children.Add(words);
        }
        else
        {
            var head = new Grid { MinHeight = 24 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(ProfileCardTitle(Strings.Get("MpProfileMedals")));
            // Which list's, since each has its own: the name is what gives way, never the bar.
            var game = StatsText(AchievementsView.ListName(r.Mod), "StatsNoteSize", "StatsNote", FontWeights.Normal);
            game.TextTrimming = TextTrimming.CharacterEllipsis;
            game.Tag = "ProfileMedals:Game";
            var bar = MedalBar(AchievementsView.TotalFraction(r), 5);
            bar.MinWidth = 40;
            bar.Margin = new Thickness(10, 0, 10, 0);
            head.Children.Add(WithColumn(new NameWithTail { TailFills = true, Margin = new Thickness(10, 0, 0, 0), Children = { game, bar } }, 1));
            head.Children.Add(WithColumn(StatsMono(AchvRailCount(), "StatsProseSize", "ProfileGold", FontWeights.SemiBold), 2));
            var all = ProfileLink("Medals", Strings.Get("MpProfileMedalsAll"), Open);
            all.Margin = new Thickness(10, 0, 0, 0);
            head.Children.Add(WithColumn(all, 3));
            stack.Children.Add(head);

            var best = ProfileMedalsView.Best(r);
            if (best.Count == 0)
            {
                var none = StatsProse(Strings.Get(_renderingOtherProfile ? "MpProfileMedalsNoneThem" : "MpProfileMedalsNone"), "StatsProseSize", "StatsNote");
                none.Margin = new Thickness(0, 8, 0, 0);
                stack.Children.Add(none);
            }
            else
            {
                var three = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 9, -4, 0) };
                foreach (var (item, enamel) in best)
                {
                    var tile = AchievementsView.Tile(item, enamel, r.Mod);
                    var cell = new StackPanel();
                    var medal = Medal.Build(new Medal.Look(tile.Icon, tile.Enamel, true, tile.Metal, tile.Age, -1, tile.Id), 58);
                    medal.HorizontalAlignment = HorizontalAlignment.Center;
                    cell.Children.Add(medal);
                    var name = StatsProse(tile.Name, "StatsProseSize", "StatsStrong");
                    name.FontWeight = FontWeights.SemiBold;
                    name.TextAlignment = TextAlignment.Center;
                    name.Margin = new Thickness(2, 7, 2, 0);
                    cell.Children.Add(name);
                    var date = StatsText(AchievementsView.ShortDate(ProfileMedalsView.WonAt(item)), "StatsDeckCountSize", "StatsNote", FontWeights.Normal);
                    date.HorizontalAlignment = HorizontalAlignment.Center;
                    date.Margin = new Thickness(0, 4, 0, 0);
                    cell.Children.Add(date);
                    var button = StatsSoftButton("Profile:Medal:" + item.Id, tile.Name, cell, 9);
                    button.Padding = new Thickness(2, 4, 2, 6);
                    button.VerticalContentAlignment = VerticalAlignment.Top;
                    button.ToolTip = TooltipHelper.Wrap(AchievementsView.ConditionOf(item.Id, item.Condition, r.Mod));
                    button.Click += (_, _) => Open();
                    three.Children.Add(button);
                }
                stack.Children.Add(three);
            }
        }
        var card = ProfileGlass(stack, new Thickness(18, 12, 18, 12));
        card.Tag = MedalsCardTag;
        return card;
    }

    /// <summary>The share of a game's medals that is won, in their gold.</summary>
    private static FrameworkElement MedalBar(double share, double height)
        => ShareBar(share, height, (Brush)Application.Current.FindResource("ProfileMedalBar"));

    /// <summary>A bar filled up to a share, with round ends.</summary>
    private static FrameworkElement ShareBar(double share, double height, Brush fill)
    {
        share = Math.Clamp(share, 0, 1);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        if (share > 0) grid.Children.Add(new Border { Background = fill, CornerRadius = new CornerRadius(height / 2) });
        var back = new Border { Height = height, CornerRadius = new CornerRadius(height / 2), Child = grid, VerticalAlignment = VerticalAlignment.Center };
        back.SetResourceReference(Border.BackgroundProperty, "ProfileMeter");
        return back;
    }

    /// <summary>The wins green and the losses red, each its own length.</summary>
    private static FrameworkElement SplitBar(int wins, int losses, double height)
    {
        var grid = new Grid { Height = height, VerticalAlignment = VerticalAlignment.Center };
        int decided = Math.Max(1, wins + losses);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)wins / decided, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(wins > 0 && losses > 0 ? 2 : 0) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)losses / decided, GridUnitType.Star) });
        for (int side = 0; side < 2; side++)
        {
            if ((side == 0 ? wins : losses) <= 0) continue;
            var part = new Border { CornerRadius = new CornerRadius(height / 2) };
            part.SetResourceReference(Border.BackgroundProperty, side == 0 ? "MpOk" : "StatsBarLoss");
            grid.Children.Add(WithColumn(part, side * 2));
        }
        if (wins + losses == 0)
        {
            var none = new Border { CornerRadius = new CornerRadius(height / 2) };
            none.SetResourceReference(Border.BackgroundProperty, "ProfileMeter");
            Grid.SetColumnSpan(none, 3);
            grid.Children.Add(none);
        }
        return grid;
    }

    // ---------------------------------------------------------------- the rivals

    /// <summary>The record against everybody met on the ladder the page shows, as the server sends them.</summary>
    private Border BuildRivalsCard(LadderStandings ladders, bool team)
    {
        var ladder = team ? ladders.Team : ladders.Default;
        var everybody = ladder?.HeadToHead ?? new List<HeadToHeadEntry>();
        var rows = _rivalsExpanded ? everybody : everybody.Take(ProfileModeView.RivalsFolded).ToList();
        var stack = new StackPanel();
        var mode = StatsText(Strings.Format("MpProfileRivalsIn", ModeName(team)), "StatsNoteSize", "StatsNote", FontWeights.Normal);
        FrameworkElement? more = everybody.Count <= ProfileModeView.RivalsFolded ? null
            : ProfileLink("Rivals", _rivalsExpanded ? Strings.Get("MpProfileSeeFewer") : Strings.Format("MpProfileSeeAllRivals", everybody.Count), () =>
            {
                _rivalsExpanded = !_rivalsExpanded;
                RenderProfileTab();
            });
        var head = ProfileCardHead(Strings.Get("MpProfileRivals"), mode, more);
        head.Margin = new Thickness(0, 0, 0, 7);
        stack.Children.Add(head);
        if (rows.Count == 0) stack.Children.Add(StatsProse(Strings.Get("MpProfileRivalsNone"), "StatsProseSize", "StatsNote"));
        foreach (var entry in rows)
        {
            string name = string.IsNullOrWhiteSpace(entry.DisplayName) ? entry.UserId : entry.DisplayName;
            var grid = new Grid { Tag = entry };
            foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(92) })
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            grid.Children.Add(BuildAvatarDisc(name, entry.AvatarUrl, 22));
            var who = StatsText(name, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
            who.TextTrimming = TextTrimming.CharacterEllipsis;
            who.Margin = new Thickness(9, 0, 10, 0);
            grid.Children.Add(WithColumn(who, 1));
            var record = BuildRecordCell(entry.Wins, entry.Losses);
            record.FontWeight = FontWeights.SemiBold;
            record.Margin = new Thickness(0, 0, 14, 0);
            grid.Children.Add(WithColumn(record, 2));
            grid.Children.Add(WithColumn(SplitBar(entry.Wins, entry.Losses, 6), 3));
            string? ago = RelativeDay.Format(entry.LastAt, DateTimeOffset.Now);
            string tip = Strings.Format("MpH2HRowTip", name, entry.Wins, entry.Losses) + (ago == null ? "" : "\n" + Strings.Format("MpProfileRivalLast", ago));
            stack.Children.Add(ProfileRow("Profile:Rival:" + entry.UserId, name, grid, 34, tip,
                () => OpenHistory(new HistoryPick(HistoryPickKind.Rival, entry.UserId, name))));
        }
        var card = ProfileGlass(stack, new Thickness(18, 12, 18, 10));
        card.Tag = RivalsCardTag;
        return card;
    }

    // ---------------------------------------------------------------- the civilizations

    private Border BuildCivsCard()
    {
        var stack = new StackPanel();
        var rows = ProfileCivsView.Mine(_historyRows, CivOrder.Played);
        var head = ProfileCardHead(Strings.Get("MpProfileCivs"), null, rows.Count == 0 ? null
            : ProfileLink("Civs", Strings.Format("MpProfileSeeAll", rows.Count), () => OpenProfileSection(ProfileSection.Civs)));
        head.Margin = new Thickness(0, 0, 0, 7);
        stack.Children.Add(head);
        if (rows.Count == 0)
        {
            stack.Children.Add(StatsProse(Strings.Get(_historyRows is { Count: > 0 } ? "MpProfileCivsNone" : "MpProfileCivsNoMatches"),
                "StatsProseSize", "StatsNote"));
        }
        double text = Math.Max(1, TextScale.CurrentFactor);
        foreach (var civ in rows.Take(3))
        {
            var grid = new Grid();
            foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(Math.Round(58 * text)), new GridLength(Math.Round(46 * text)) })
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            if (ProfileCivFlag(ModOfCiv(civ.Civ), civ.Civ, 24, 16) is { } flag)
            {
                flag.Margin = new Thickness(0, 0, 9, 0);
                grid.Children.Add(flag);
            }
            var name = StatsText(civ.Civ, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            grid.Children.Add(WithColumn(name, 1));
            var played = StatsText(civ.Played == 1 ? Strings.Get("MpProfileCivMatchesOne") : Strings.Format("MpProfileCivMatches", civ.Played), "StatsNoteSize", "StatsNote", FontWeights.Normal);
            played.Margin = new Thickness(10, 0, 0, 0);
            grid.Children.Add(WithColumn(played, 2));
            var record = BuildRecordCell(civ.Wins, civ.Losses);
            record.FontWeight = FontWeights.SemiBold;
            grid.Children.Add(WithColumn(record, 3));
            if (CivStatsView.WinPercent(civ) is { } percent)
            {
                var share = StatsMono(percent + " %", "StatsBodySize", ProfilePercentInk(percent), FontWeights.SemiBold);
                share.HorizontalAlignment = HorizontalAlignment.Right;
                grid.Children.Add(WithColumn(share, 4));
            }
            stack.Children.Add(ProfileRow("Profile:Civ:" + civ.Civ, civ.Civ, grid, 34, Strings.Get("MpProfileCivsOpenTip"),
                () => OpenHistory(new HistoryPick(HistoryPickKind.Civ, civ.Civ, civ.Civ))));
        }
        var card = ProfileGlass(stack, new Thickness(18, 12, 18, 10));
        card.Tag = CivsCardTag;
        return card;
    }

    // ---------------------------------------------------------------- flags

    /// <summary>What was already asked for, so a mod with nothing to learn is not read on every draw.</summary>
    private string? _profileFlagsAsked;

    private readonly HashSet<string> _profileFlagsTried = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The game a civilization of the history was played in: its flag is in that mod's files.</summary>
    private string ModOfCiv(string civ)
        => _historyRows?.FirstOrDefault(r => string.Equals(r.Civ?.Trim(), civ, StringComparison.OrdinalIgnoreCase)
               || (r.Participants ?? new()).Any(p => string.Equals(p.Civ?.Trim(), civ, StringComparison.OrdinalIgnoreCase)))?.ModId
           ?? StatsModId();

    /// <summary>A civilization's flag; a blank tile while its mod is being read; null when there is no picture
    /// to wait for, and then the name stands alone.</summary>
    private FrameworkElement? ProfileCivFlag(string? modId, string? civ, double width, double height)
    {
        if (string.IsNullOrWhiteSpace(civ) || string.IsNullOrWhiteSpace(modId)) return null;
        var art = DeckCardNames.Peek(modId)?.CivIconOf(civ);
        if (art == null)
        {
            if (DeckCardNames.Peek(modId) != null || _profileFlagsTried.Contains(modId) || ModRegistry.Find(modId) is not { } mod) return null;
            try { if (string.IsNullOrWhiteSpace(GetInstallPath(mod))) return null; }
            catch { return null; }
        }
        return ProfileFlag(art, width, height);
    }

    /// <summary>Reads the flags of the matches on show off each game's files, once, and repaints only when
    /// something was learned.</summary>
    private void EnsureProfileFlags()
    {
        var wanted = (_historyRows ?? new List<MatchHistoryRow>())
            .Where(r => !string.IsNullOrWhiteSpace(r.ModId))
            .GroupBy(r => r.ModId, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Mod: g.Key, Civs: g.SelectMany(r => (r.Participants ?? new()).Select(p => p.Civ).Append(r.Civ))
                .Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToList()))
            .Where(x => x.Civs.Count > 0).ToList();
        string key = string.Join("|", wanted.Select(x => x.Mod + ":" + string.Join(",", x.Civs)));
        if (key.Length == 0 || key == _profileFlagsAsked) return;
        _profileFlagsAsked = key;
        _ = ReadProfileFlagsAsync(wanted);
    }

    private async Task ReadProfileFlagsAsync(IReadOnlyList<(string Mod, List<string> Civs)> wanted)
    {
        bool learned = false;
        foreach (var (mod, civs) in wanted)
        {
            try
            {
                var before = DeckCardNames.Peek(mod);
                // Another page is reading this mod's files, and would tell only itself when it is done.
                while (DeckCardNames.IsReading(mod)) await Task.Delay(60);
                await DeckCardNames.ResolveAsync(mod, GetInstallPath, Array.Empty<string>(), civs);
                learned |= !ReferenceEquals(before, DeckCardNames.Peek(mod));
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Profile: flags of {mod} not read: {ex.Message}");
            }
            learned |= _profileFlagsTried.Add(mod);
        }
        if (learned && _profileWindow != null) RenderProfileTab();
    }
}
