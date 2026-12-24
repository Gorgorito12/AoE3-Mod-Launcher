using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The Statistics page (design 144): the month over the mod's picture, the civilizations that win or lose
/// more than luck explains, who beats whom, the maps and the cards. Any flag opens that civilization's
/// card in the same place (<c>MultiplayerTab.StatsCiv.cs</c>).
///
/// <para>Only this page wears the mod's colour. Its accent keys are overridden in
/// <c>StatsView.Resources</c> rather than in the application's, so the tab bar above it stays the
/// launcher's blue and the win and loss colours stay what they mean everywhere.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>What the page has decided about its width.</summary>
    private StatsPageLayout _statsLayout = StatsPageLayout.For(0);

    /// <summary>The community payload failed with nothing on screen to keep.</summary>
    private bool _statsLoadFailed;

    /// <summary>One part failed with nothing of its own to keep: that card says so and offers to ask
    /// again, and the rest of the page is as good as ever. It used to read as "no data yet".</summary>
    private bool _civStatsFailed, _matchupsFailed, _deckStatsFailed;

    private Color? _statsAccent;

    private bool StatsLoading => !_statsLoadFailed && _statsCommunity == null;

    // ---------------------------------------------------------------- what the player chose on the page

    private bool _statsAsList, _statsListAll, _statsOwnVersion, _statsSameSide, _statsCompare;
    private CivSort _statsSort = CivSort.Played;
    private bool _statsSortDescending = true;

    /// <summary>The civilization whose card is open, as the server names it, and the opponent marked in it.
    /// Kept by name and read through <see cref="StatsCivLabel"/>, so the names landing later lose nothing.</summary>
    private string? _statsCivOpen, _statsRival;

    /// <summary>Where the page was when a card was opened, to come back to.</summary>
    private double _statsHomeOffset;

    /// <summary>What a new mod makes meaningless. A new ladder keeps the open card: the civilization is
    /// the same one.</summary>
    private void ForgetStatsChoices(bool newMod)
    {
        _statsListAll = false;
        _statsMapsExpanded = false;
        if (!newMod) return;
        _statsCivOpen = null;
        _statsRival = null;
        _statsCompare = false;
        _statsOwnVersion = false;
        _statsSameSide = false;
        _statsHomeOffset = 0;
    }

    // ---------------------------------------------------------------- width and colour

    private void StatsView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var next = StatsPageLayout.For(StatsView.ActualWidth, TextScale.CurrentFactor);
        bool rebuild = next != _statsLayout;
        PlaceStatsPicture();
        // Nothing in the rebuild can move StatsView's own size: the page scrolls inside it.
        if (rebuild && _activeSubtab == Subtab.Stats) RenderStatsTab();
    }

    private void ApplyStatsAccent()
    {
        var profile = ModRegistry.Find(StatsModId());
        var accent = ModTheme.AccentOf(profile?.AccentColor, _config?.UseModColor ?? true);
        if (_statsAccent == accent) return;
        _statsAccent = accent;

        void Set(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            StatsView.Resources[key] = brush;
        }

        Set("MpAction", accent);
        Set("MpActionText", ModAccent.TextOn(accent));
        Set("StatsAccentFill", ModAccent.SelectionFill(accent));
        Set("StatsAccentBar", Color.FromArgb(0xD9, accent.R, accent.G, accent.B));
    }

    // ---------------------------------------------------------------- answers

    /// <summary>
    /// How long the page waits for the next answer before drawing, and the longest it ever waits.
    /// Opening Statistics sends six requests, and each answer used to rebuild the whole page as it
    /// landed: five or six full builds in the first second, measured (SETTLE). Answers that land
    /// close together now make ONE build, and an answer identical to the one on screen none.
    /// </summary>
    internal const int StatsRenderQuietMs = 90, StatsRenderMaxWaitMs = 350;

    private System.Windows.Threading.DispatcherTimer? _statsRenderTimer;
    private DateTime _statsRenderFirst, _statsRenderLast;

    /// <summary>A server answer changed what the page may show: draw it soon, once, and only if
    /// something it draws moved (<see cref="RenderStatsTabIfChanged"/>).</summary>
    private void QueueStatsRender()
    {
        if (_activeSubtab != Subtab.Stats) return;
        var now = DateTime.UtcNow;
        _statsRenderLast = now;
        if (_statsRenderTimer is { IsEnabled: true }) return;
        _statsRenderFirst = now;
        if (_statsRenderTimer == null)
        {
            _statsRenderTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(30),
            };
            _statsRenderTimer.Tick += (_, _) =>
            {
                var t = DateTime.UtcNow;
                if ((t - _statsRenderLast).TotalMilliseconds < StatsRenderQuietMs
                    && (t - _statsRenderFirst).TotalMilliseconds < StatsRenderMaxWaitMs) return;
                _statsRenderTimer!.Stop();
                if (_activeSubtab == Subtab.Stats) RenderStatsTabIfChanged();
            };
        }
        _statsRenderTimer.Start();
    }

    /// <summary>Asks again for everything, or in a preview draws it.</summary>
    private void RetryStats()
    {
        _statsLoadFailed = _civStatsFailed = _matchupsFailed = _deckStatsFailed = false;
        if (_demoStats)
        {
            _demoStatsPartFails = false;
            ApplyDemoStats();
            RenderStatsTab();
            return;
        }

        // Only what never arrived is asked for: the rest carries its own stamp.
        RenderStatsTab();
        RefreshStatsForMod();
    }

    // ---------------------------------------------------------------- the page

    /// <summary>Draws the head and the body for what is open: the home, one civilization, or why there is
    /// neither.</summary>
    private void RenderStatsParts()
    {
        var rows = StatsRows();
        var open = _statsLoadFailed || StatsLoading ? null : OpenCivRow(rows);
        RenderStatsHead(open, rows);
        RenderStatsBody(open, rows);
        RenderStatsPicture(open);
    }

    /// <summary>The civilizations of the page: one row each, whatever versions of the mod it was played
    /// on, or only the installed one when the player asked for it.</summary>
    private IReadOnlyList<CivBoardRow> StatsRows()
        => CivBoardView.Rows(_civStats?.Civs, StatsCivLabel, StatsOwnVersion());

    /// <summary>The installed mod's fingerprint while the page is narrowed to it, else null.</summary>
    private string? StatsOwnVersion() => _statsOwnVersion && StatsOffersVersions() ? StatsInstalledVersion() : null;

    /// <summary>The fingerprint of the copy installed here, or null while nobody knows it.</summary>
    private string? StatsInstalledVersion()
    {
        if (_demoStats) return StatsDemoData.InstalledVersion(StatsModId());
        // Read off the UI thread the first time; the page is drawn again when it lands.
        return _civStats?.Civs is { Count: > 0 } ? KnownModHash(StatsModId()) : null;
    }

    private bool StatsOffersVersions() => CivBoardView.HasOwnAndOthers(_civStats?.Civs, StatsInstalledVersion());

    private bool IsStatsCiv(string label, string? civ)
        => !string.IsNullOrWhiteSpace(civ) && string.Equals(label, StatsCivLabel(civ), StringComparison.OrdinalIgnoreCase);

    /// <summary>The civilization the player plays the most, by the name the page uses.</summary>
    private string? StatsMyCiv() => PreferredDeckCiv() is { Length: > 0 } civ ? StatsCivLabel(civ) : null;

    /// <summary>The same civilization, by its letters alone: a mod's file writes "UnitedStates" and
    /// "Austrohungarians" where the game shows "United States" and "Austro-Hungarians", and without the
    /// mod's files the first spelling is the only one a deck comes with.</summary>
    internal static bool SameCiv(string? a, string? b)
        => a != null && b != null && System.Globalization.CultureInfo.InvariantCulture.CompareInfo.Compare(a, b,
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreSymbols) == 0;

    private void RenderStatsHead(CivBoardRow? open, IReadOnlyList<CivBoardRow> rows)
    {
        double gutter = _statsLayout.Gap;
        StatsHead.Margin = new Thickness(24 - gutter, (open != null ? 16 : 20) - gutter, 24 - gutter, 24);
        StatsHeadLine.Middle = open != null;
        StatsHead.MinHeight = _statsLoadFailed || StatsLoading ? 172 : 0;
        StatsHeadBelow.Child = null;
        StatsHeadBelow.Visibility = Visibility.Collapsed;

        if (_statsLoadFailed)
        {
            StatsHeadLead.Child = BuildStatsError();
            return;
        }
        if (StatsLoading)
        {
            StatsHeadLead.Child = BuildStatsHeadSkeleton();
            return;
        }

        var lead = open == null ? BuildStatsTitle() : BuildCivNav(open, rows);
        // The pickers go under it before the big line, or the way back, is broken in two.
        StatsHeadLine.LeadLeast = open == null ? StatsTitleLeast(lead) : 0;
        StatsHeadLead.Child = lead;
        var below = open == null ? BuildStatsMonth() : BuildCivIdentity(open, rows);
        if (below == null) return;
        StatsHeadBelow.Margin = new Thickness(0, open == null ? 14 : 16, 0, 0);
        StatsHeadBelow.Child = below;
        StatsHeadBelow.Visibility = Visibility.Visible;
    }

    private void RenderStatsBody(CivBoardRow? open, IReadOnlyList<CivBoardRow> rows)
    {
        StatsBody.Children.Clear();
        if (_statsLoadFailed) return;
        if (open != null)
        {
            StatsBody.Children.Add(BuildCivBody(open, rows));
            return;
        }

        double gap = _statsLayout.Gap;
        // The two cards at the top, side by side where both are legible.
        var axis = CivMatrixView.Axis(rows, _statsLayout.MatrixMost);
        var balance = BuildBalanceCard(rows);
        var matrix = BuildMatrixCard(axis);
        double wide = _matchups == null || axis.Count < CivMatrixView.MinAxis
            ? _matchups == null && !_matchupsFailed
                ? _statsLayout.MatrixWidth(_statsLayout.MatrixMost, TextScale.CurrentFactor)
                : StatsPageLayout.MatrixEmptyWidth * TextScale.CurrentFactor
            : _statsLayout.MatrixWidth(axis.Count, TextScale.CurrentFactor);
        StatsBody.Children.Add(_statsLayout.MatrixBeside
            ? StatsBeside(gap, (balance, new GridLength(1, GridUnitType.Star)), (matrix, new GridLength(wide)))
            : StatsOver(gap, balance, matrix));

        if (StatsLoading) return;
        var maps = BuildMapsCard();
        var cards = BuildCardsCard();
        var month = cards == null ? maps
            : _statsLayout.PairOfCards
                ? StatsBeside(gap, (maps, new GridLength(1, GridUnitType.Star)), (cards, new GridLength(1, GridUnitType.Star)))
                : StatsOver(gap, maps, cards);
        month.Margin = new Thickness(0, gap, 0, 0);
        StatsBody.Children.Add(month);
    }

    /// <summary>Cards of one line, all as tall as the tallest.</summary>
    private static FrameworkElement StatsBeside(double gap, params (FrameworkElement Card, GridLength Width)[] cards)
    {
        var line = new Grid();
        foreach (var (card, width) in cards)
        {
            if (line.ColumnDefinitions.Count > 0) line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            line.Children.Add(WithColumn(card, line.ColumnDefinitions.Count - 1));
        }
        return line;
    }

    private static FrameworkElement StatsOver(double gap, params FrameworkElement[] cards)
    {
        var pile = new StackPanel();
        foreach (var card in cards)
        {
            card.Margin = new Thickness(0, pile.Children.Count == 0 ? 0 : gap, 0, 0);
            pile.Children.Add(card);
        }
        return pile;
    }

    // ---------------------------------------------------------------- the head: the month

    /// <summary>What the big line asks for on one line, and never less than the sentence under it can live in.</summary>
    private static double StatsTitleLeast(FrameworkElement lead)
    {
        if (lead is not StackPanel { Children.Count: > 0 } stack || stack.Children[0] is not TextBlock title) return StatsHeadPanel.DefaultLeadLeast;
        title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Max(StatsHeadPanel.DefaultLeadLeast, Math.Ceiling(title.DesiredSize.Width) + 1);
    }

    private FrameworkElement BuildStatsTitle()
    {
        var totals = _statsCommunity?.Totals;
        var stack = new StackPanel();
        var title = StatsSerif(totals == null
            ? Strings.Get("MpSubtabStats")
            : StatsWords.Counted("StsHead", totals.Matches, totals.WindowDays), "StatsHeroSize");
        title.TextWrapping = TextWrapping.Wrap;
        ModDialogChrome.SetTightLine(1.16, title);
        stack.Children.Add(title);
        var line = StatsWords.HeadLine(totals, StatsTeamMode());
        if (line.Length > 0)
        {
            var words = StatsProse(line, "StatsRowNameSizeCompact", "StatsFigure");
            words.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(words);
        }
        return stack;
    }

    /// <summary>The days of the month on the left and the hour to look for an opponent on the right.</summary>
    private FrameworkElement? BuildStatsMonth()
    {
        var totals = _statsCommunity?.Totals;
        var days = totals?.MatchesPerDay != null && totals.WindowDays > 0 ? BuildStatsDays(totals) : null;
        var hours = BuildStatsHours(_statsCommunity?.Activity);
        if (days == null && hours == null) return null;
        double hoursWide = 372 * TextScale.CurrentFactor;
        if (hours != null) hours.Width = hoursWide;
        if (_statsLayout.HeadStacked || days == null || hours == null)
        {
            var pile = new StackPanel();
            if (days != null) pile.Children.Add(days);
            if (hours != null)
            {
                hours.HorizontalAlignment = HorizontalAlignment.Left;
                hours.MaxWidth = hoursWide;
                hours.Width = double.NaN;
                hours.Margin = new Thickness(0, days == null ? 0 : 14, 0, 0);
                pile.Children.Add(hours);
            }
            return pile;
        }

        var line = new Grid();
        // Up to its own width first, and only then does the space between open.
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = _statsLayout.DaysWidth });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 20 });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        days.VerticalAlignment = VerticalAlignment.Bottom;
        hours.VerticalAlignment = VerticalAlignment.Bottom;
        line.Children.Add(days);
        line.Children.Add(WithColumn(hours, 2));
        return line;
    }

    private const double DaysHeight = 48;

    /// <summary>A bar per day. The tallest carries its figure, when there are enough for it to mean
    /// something; the rest say theirs on hover.</summary>
    private static FrameworkElement BuildStatsDays(CommunityTotals totals)
    {
        var days = StatsMonthView.Days(totals.MatchesPerDay, totals.WindowDays, DateTime.UtcNow);
        int most = Math.Max(1, days.Max(d => d.Matches));
        int tallest = totals.Matches >= StatsMonthView.MinMatchesForDays ? days.ToList().FindIndex(d => d.Matches == most) : -1;

        var chart = new Grid { Height = DaysHeight, Tag = "StatsDays" };
        for (int i = 0; i < days.Count; i++)
        {
            var (day, matches) = days[i];
            chart.ColumnDefinitions.Add(new ColumnDefinition());
            var bar = new Border
            {
                Height = Math.Max(2, Math.Round(matches * 46.0 / most)),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(1, 0, 1, 0),
                CornerRadius = new CornerRadius(2, 2, 0, 0),
                Background = Solid("#F0E2C8"),
                Opacity = matches > 0 ? .82 : .25,
            };
            var cell = new Grid
            {
                Background = Brushes.Transparent,
                ToolTip = TooltipHelper.Wrap(StatsWords.DayTip(day, matches)),
            };
            ToolTipService.SetInitialShowDelay(cell, 0);
            double at = bar.Opacity;
            cell.MouseEnter += (_, _) => bar.Opacity = 1;
            cell.MouseLeave += (_, _) => bar.Opacity = at;
            cell.Children.Add(bar);
            if (i == tallest)
            {
                var figure = StatsMono(StatsWords.Number(matches), "StatsDeckCountSize", "StatsStrong", FontWeights.SemiBold);
                figure.Foreground = Solid("#F0E2C8");
                figure.HorizontalAlignment = HorizontalAlignment.Center;
                figure.VerticalAlignment = VerticalAlignment.Bottom;
                // Over the bar, outside the chart's own height.
                figure.Margin = new Thickness(-24, -24, -24, 50);
                cell.Children.Add(figure);
            }
            chart.Children.Add(WithColumn(cell, i));
        }

        var axis = new Grid { Margin = new Thickness(0, 5, 0, 0) };
        axis.Children.Add(StatsText(StatsWords.Day(days[0].Day), "StatsDeckCountSize", "StatsProse", FontWeights.Normal));
        var today = StatsText(Strings.Get("StsToday"), "StatsDeckCountSize", "StatsProse", FontWeights.Normal);
        today.HorizontalAlignment = HorizontalAlignment.Right;
        axis.Children.Add(today);

        var stack = new StackPanel { Margin = new Thickness(0, tallest >= 0 ? 16 : 0, 0, 0) };
        stack.Children.Add(chart);
        stack.Children.Add(axis);
        return stack;
    }

    /// <summary>
    /// When to look for an opponent, in the viewer's own hours, and how long until then. Under the sample
    /// the hours are drawn and nothing is claimed about them: the tallest of twenty-four over a dozen
    /// rooms is noise.
    /// </summary>
    private static Border? BuildStatsHours(ActivityBuckets? activity)
    {
        if (activity?.Hours == null || activity.Hours.Count == 0) return null;
        var utc = new int[24];
        foreach (var hour in activity.Hours)
            if (hour.Hour is >= 0 and < 24) utc[hour.Hour] += hour.Count;
        var local = CommunityStatsView.ToLocalHours(utc, TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow));
        int? peak = CommunityStatsView.PeakWindow(local, local.Sum());
        int now = DateTime.Now.Hour, most = Math.Max(1, local.Max());

        var stack = new StackPanel();
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var words = new StackPanel();
        words.Children.Add(StatsProse(Strings.Get("StsPeakTitle"), "StatsProseSize", "StatsSoft"));
        var when = StatsProse(peak is int start
            ? StatsWords.PeakLine(StatsMonthView.HoursUntil(start, now))
            : Strings.Format("StsPeakUnknown", CommunityStatsView.MinSampleRooms), "StatsProseSize", "StatsStrong");
        when.Foreground = Brushes.White;
        when.Margin = new Thickness(0, 1, 0, 0);
        words.Children.Add(when);
        head.Children.Add(words);
        if (peak is int from)
        {
            var span = StatsMono(Strings.Format("StsPeakSpan", from, (from + CommunityStatsView.PeakWindowHours) % 24),
                "StatsSubtitleSize", "StatsGold", FontWeights.SemiBold);
            span.VerticalAlignment = VerticalAlignment.Top;
            span.Margin = new Thickness(10, 0, 0, 0);
            head.Children.Add(WithColumn(span, 1));
        }
        stack.Children.Add(head);

        var chart = new Grid { Height = 22, Margin = new Thickness(-1, 8, -1, 8), Tag = "StatsHours" };
        for (int h = 0; h < 24; h++)
        {
            chart.ColumnDefinitions.Add(new ColumnDefinition());
            bool best = peak is int p && StatsMonthView.InPeak(p, h);
            var cell = new Border
            {
                Margin = new Thickness(1, 0, 1, 0),
                CornerRadius = new CornerRadius(3),
                Background = best ? Solid("#FEC54B") : HourShade(.07 + .5 * local[h] / most),
                ToolTip = TooltipHelper.Wrap(StatsWords.HourTip(h, local[h], h == now)),
            };
            ToolTipService.SetInitialShowDelay(cell, 0);
            chart.Children.Add(WithColumn(cell, h));
            if (h != now) continue;
            var ring = new Border
            {
                Margin = new Thickness(-.5, -1.5, -.5, -1.5),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1.5),
                BorderBrush = Brushes.White,
                IsHitTestVisible = false,
            };
            Panel.SetZIndex(ring, 1);
            chart.Children.Add(WithColumn(ring, h));
        }
        stack.Children.Add(chart);

        var axis = new Grid();
        string[] marks = { "0 h", "6 h", "12 h", "18 h", "24 h" };
        for (int i = 0; i < marks.Length; i++)
        {
            axis.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (i < marks.Length - 1) axis.ColumnDefinitions.Add(new ColumnDefinition());
            axis.Children.Add(WithColumn(StatsMono(marks[i], "StatsLabelSize", "StatsProse", FontWeights.Normal), i * 2));
        }
        stack.Children.Add(axis);

        var card = new Border { Padding = new Thickness(14, 12, 14, 11), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = stack };
        card.SetResourceReference(Border.BackgroundProperty, "StatsHourCard");
        card.BorderBrush = Solid("#1FFFFFFF");
        return card;
    }

    private static Brush HourShade(double strength)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(strength * 255), 240, 226, 200));
        brush.Freeze();
        return brush;
    }

    // ---------------------------------------------------------------- the head: nothing to show

    private FrameworkElement BuildStatsError()
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Tag = "StatsError" };
        var title = StatsSerif(Strings.Get("StsErrorTitle"), "StatsHeroErrorSize");
        title.TextWrapping = TextWrapping.Wrap;
        stack.Children.Add(title);
        var body = StatsProse(Strings.Get("StsErrorBody"), "StatsRowNameSizeCompact", "StatsFigure");
        body.MaxWidth = 470 * TextScale.CurrentFactor;
        body.Margin = new Thickness(0, 8, 0, 14);
        stack.Children.Add(body);
        var retry = new Button { Content = Strings.Get("StsRetry"), MinHeight = 34, Padding = new Thickness(18, 0, 18, 0), HorizontalAlignment = HorizontalAlignment.Left };
        retry.SetResourceReference(StyleProperty, "WindowPrimaryButton");
        // The launcher's own blue, not the mod's colour: trying again is not about the mod, and a red one
        // reads as a warning. Its glow is that blue already.
        if (Application.Current?.TryFindResource("MpAction") is Brush blue) retry.Background = blue;
        AutomationProperties.SetAutomationId(retry, "Stats:Retry");
        retry.Click += (_, _) => RetryStats();
        stack.Children.Add(retry);
        return stack;
    }

    private static FrameworkElement BuildStatsHeadSkeleton()
    {
        var stack = new StackPanel { Tag = "StatsSkeleton" };
        AutomationProperties.SetName(stack, Strings.Get("StsLoading"));
        stack.Children.Add(StatsSkeleton(330, 32, 0x1F));
        var second = StatsSkeleton(480, 14, 0x14);
        second.Margin = new Thickness(0, 12, 0, 46);
        stack.Children.Add(second);
        stack.Children.Add(StatsSkeleton(600, 44, 0x0F));
        return StatsPulse(stack);
    }

    /// <summary>
    /// A card whose part has not arrived, in the shape it will have. It breathes while it waits, which is
    /// what tells it from a card with nothing in it.
    /// </summary>
    private static Border BuildCardSkeleton(params double[] blocks)
    {
        var stack = new StackPanel { Tag = "StatsSkeleton" };
        stack.Children.Add(StatsSkeleton(220, 20, 0x1F));
        var line = StatsSkeleton(420, 13, 0x14);
        line.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(line);
        foreach (double height in blocks)
            stack.Children.Add(new Border
            {
                Height = height,
                Margin = new Thickness(0, 9, 0, 0),
                CornerRadius = new CornerRadius(11),
                Background = Solid("#0DFFFFFF"),
            });
        return StatsPanel(StatsPulse(stack));
    }

    /// <summary>The slow breathing of a placeholder. Never on anything with words: an opacity over text
    /// takes ClearType off it. The clock stops with the element, or it would go on ticking unseen.</summary>
    private static T StatsPulse<T>(T element) where T : FrameworkElement
    {
        AnimationClock? clock = null;
        void Stop()
        {
            if (clock == null) return;
            clock.Controller?.Stop();
            element.ApplyAnimationClock(OpacityProperty, null);
            clock = null;
        }
        void Sync()
        {
            if (!element.IsVisible || !element.IsLoaded || RankBadge.ReducedEffects || !SystemParameters.ClientAreaAnimation)
            {
                Stop();
                return;
            }
            if (clock != null) return;
            var breath = new DoubleAnimation(1, .55, TimeSpan.FromSeconds(.8))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Timeline.SetDesiredFrameRate(breath, 30);
            clock = breath.CreateClock();
            element.ApplyAnimationClock(OpacityProperty, clock);
        }
        element.Loaded += (_, _) => Sync();
        element.Unloaded += (_, _) => Stop();
        element.IsVisibleChanged += (_, _) => Sync();
        return element;
    }

    // ---------------------------------------------------------------- the picture behind the head

    private object? _statsPictureKey;
    private Image? _statsPicture;
    private double _statsPictureAt;

    /// <summary>
    /// The mod's picture under the head, or the open civilization's flag out of focus. It is BEHIND the
    /// page's scroller and follows it, so the scroller keeps its gutter (and its bar stays off the
    /// window's last pixels, which Windows keeps for resizing) while the picture reaches the edges.
    /// </summary>
    private void RenderStatsPicture(CivBoardRow? open)
    {
        var profile = ModRegistry.Find(StatsModId());
        var flag = open == null ? null : StatsVocabulary()?.CivIconOf(open.Civ);
        var key = (StatsModId(), open?.Label, flag, _statsLayout.Step, _statsAccent, RankBadge.ReducedEffects, _config?.ShowModImage);
        if (!Equals(key, _statsPictureKey))
        {
            _statsPictureKey = key;
            _statsPicture = null;
            StatsPicture.Children.Clear();
            if (open != null) DrawCivPicture(flag);
            else DrawModPicture(profile);
        }
        PlaceStatsPicture();
    }

    private void DrawModPicture(ModProfile? profile)
    {
        bool big = _statsLayout.Step > 0;
        // Only the launcher's own mods are known to keep that side of their picture clear. A catalog mod's is
        // anybody's, and often carries its logo in the middle: under these figures it read as broken text.
        // The brush is shared by the whole launcher and belongs to the thread that made it.
        var source = _config?.ShowModImage != false && profile != null && ModRegistry.IsBuiltIn(profile.Id)
            && MainWindow.TryLoadTileImage(profile.ResolveHeroSources().FirstOrDefault(), MainWindow.StripDecodeWidth) is { } art && art.CheckAccess()
                ? art.ImageSource : null;
        if (source == null)
        {
            // No picture of its own: its colour, from the corner the picture would have filled.
            var accent = _statsAccent ?? ModAccent.Navy;
            StatsPicture.Children.Add(new Border
            {
                Background = new RadialGradientBrush(Color.FromRgb(accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B))
                {
                    Center = new Point(.88, -.1), GradientOrigin = new Point(.88, -.1), RadiusX = .47, RadiusY = 1.05,
                },
            });
        }
        else
        {
            _statsPictureAt = _statsLayout.Step switch { 2 => .26, 1 => .24, _ => .21 };
            _statsPicture = new Image { Source = source, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            RenderOptions.SetBitmapScalingMode(_statsPicture, BitmapScalingMode.HighQuality);
            StatsPicture.Children.Add(_statsPicture);
        }

        // Dark under the words, clear over the picture.
        static Color Night(double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), 11, 20, 35);
        var veil = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        veil.GradientStops.Add(new GradientStop(Night(1), 0));
        veil.GradientStops.Add(new GradientStop(Night(1), big ? .47 : .36));
        veil.GradientStops.Add(new GradientStop(Night(big ? .88 : .9), big ? .54 : .46));
        veil.GradientStops.Add(new GradientStop(Night(.32), big ? .70 : .66));
        veil.GradientStops.Add(new GradientStop(Night(.28), 1));
        veil.Freeze();
        StatsPicture.Children.Add(new Border { Background = veil });
        StatsPicture.OpacityMask = FadeDown(.62);
    }

    private void DrawCivPicture(ImageSource? flag)
    {
        // Out of focus or not at all: a sharp flag this big behind the figures would be noise.
        if (flag == null || RankBadge.ReducedEffects) return;
        var blurred = new Image
        {
            Source = flag, Stretch = Stretch.Fill, Height = 340, Opacity = .42,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -60, -60, 0),
            Effect = new BlurEffect { Radius = 68, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance },
            CacheMode = new BitmapCache(.5),
        };
        _statsPicture = blurred;
        StatsPicture.Children.Add(blurred);
        StatsPicture.OpacityMask = FadeDown(.45);
        // From nothing under the name to a little under the figures.
        blurred.OpacityMask = new LinearGradientBrush(
            new GradientStopCollection { new(Color.FromArgb(0, 0, 0, 0), .0), new(Color.FromArgb(0x73, 0, 0, 0), 1) }, new Point(0, 0), new Point(1, 0));
    }

    private static LinearGradientBrush FadeDown(double from)
    {
        var fade = new LinearGradientBrush(
            new GradientStopCollection { new(Colors.Black, 0), new(Colors.Black, from), new(Color.FromArgb(0, 0, 0, 0), 1) },
            new Point(0, 0), new Point(0, 1));
        fade.Freeze();
        return fade;
    }

    /// <summary>The picture is as tall as the head and never decides it: nothing here feeds a size back.</summary>
    private void PlaceStatsPicture()
    {
        double width = StatsView.ActualWidth;
        double top = StatsScroll.Margin.Top + (StatsDemoBanner.Visibility == Visibility.Visible ? StatsDemoBanner.ActualHeight + StatsDemoBanner.Margin.Bottom : 0);
        double height = StatsHead.ActualHeight <= 0 ? 0 : top + StatsHead.Margin.Top + StatsHead.ActualHeight + 22;
        if (Math.Abs(StatsPicture.Height - height) > .5 || double.IsNaN(StatsPicture.Height)) StatsPicture.Height = height;
        if (_statsPicture is not { } picture || width <= 0) return;
        if (_statsPicture.Stretch == Stretch.Fill)
        {
            picture.Width = Math.Round(width * .62);
            return;
        }
        double wide = _statsLayout.Step > 0 ? Math.Round(width * .82) : 1330;
        double ratio = picture.Source is BitmapSource { PixelWidth: > 1 } bitmap ? bitmap.PixelHeight / (double)bitmap.PixelWidth : 9 / 16.0;
        // Both, or the picture is made to fit the head's height instead of running past it.
        picture.Width = wide;
        picture.Height = Math.Round(wide * ratio);
        picture.Margin = new Thickness(0, Math.Round((height - wide * ratio) * _statsPictureAt), 0, 0);
    }

    private void StatsHead_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceStatsPicture();

    private void StatsScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource == StatsScroll) StatsPictureShift.Y = -StatsScroll.VerticalOffset;
    }

    // ---------------------------------------------------------------- going in and out of a card

    /// <summary>Opens a civilization's card, with one opponent marked when it came from their square.</summary>
    private void OpenStatsCiv(string civ, string? rival = null)
    {
        if (string.IsNullOrWhiteSpace(civ)) return;
        if (_statsCivOpen == null) _statsHomeOffset = StatsScroll.VerticalOffset;
        _statsCivOpen = civ;
        _statsRival = rival;
        // A card opened by its flag begins with who they face; from a square it keeps the side shown.
        if (rival == null) _statsSameSide = false;
        _statsCompare = false;
        RenderStatsTab();
        ScrollStatsTo(0);
        _ = EnsureStatsCivAsync(civ);
    }

    private void CloseStatsCiv()
    {
        _statsCivOpen = null;
        _statsRival = null;
        _statsCompare = false;
        RenderStatsTab();
        ScrollStatsTo(_statsHomeOffset);
    }

    /// <summary>Gives the keyboard back to the control it was on, by its identifier. Opening a card takes
    /// that control off the page: then the way back has it.</summary>
    private void RestoreStatsFocus(string? id)
    {
        if (string.IsNullOrEmpty(id) || _activeSubtab != Subtab.Stats || StatsScroll.IsKeyboardFocusWithin) return;
        FrameworkElement? Find(DependencyObject under, string wanted)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
            {
                var child = VisualTreeHelper.GetChild(under, i);
                if (child is FrameworkElement { Focusable: true, IsVisible: true } fe && AutomationProperties.GetAutomationId(fe) == wanted) return fe;
                if (Find(child, wanted) is { } found) return found;
            }
            return null;
        }
        (Find(StatsPage, id) ?? Find(StatsPage, "Stats:Back"))?.Focus();
    }

    private double? _statsScrollTo;

    /// <summary>After the draw's own restoring, which would put the previous page's place back.</summary>
    private void ScrollStatsTo(double offset)
    {
        _statsScrollTo = offset;
        StatsScroll.ScrollToVerticalOffset(offset);
    }

    // ---------------------------------------------------------------- shared pieces

    /// <summary>One glass card. The label lives inside it, which is what makes a page of
    /// tables read as a page of things rather than as headings with boxes under them.</summary>
    private static Border StatsPanel(UIElement content)
    {
        var card = new Border
        {
            Padding = new Thickness(16, 15, 16, 16),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Child = content,
        };
        card.SetResourceReference(Border.BackgroundProperty, "GlassPanel");
        card.SetResourceReference(Border.BorderBrushProperty, "StatsCardRim");
        return card;
    }

    /// <summary>A card with its title, the one line it says, and what stands at its right.</summary>
    private static Border StatsCard(string tag, string title, string? line, double below, UIElement body, params FrameworkElement[] tools)
    {
        var head = new Grid { Margin = new Thickness(0, 0, 0, below) };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        var words = new StackPanel();
        words.Children.Add(StatsSerif(title, "StatsCardTitleSize"));
        if (!string.IsNullOrEmpty(line))
        {
            var said = StatsProse(line);
            said.Margin = new Thickness(0, 2, 0, 0);
            words.Children.Add(said);
        }
        head.Children.Add(words);
        foreach (var tool in tools)
        {
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tool.Margin = new Thickness(10, 0, 0, 0);
            tool.VerticalAlignment = VerticalAlignment.Top;
            head.Children.Add(WithColumn(tool, head.ColumnDefinitions.Count - 1));
        }

        var card = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        card.Children.Add(head);
        // A sentence in the place of the content stands under the title, not in the middle of the card.
        if (body is TextBlock sentence) sentence.VerticalAlignment = VerticalAlignment.Top;
        card.Children.Add(body);
        var panel = StatsPanel(card);
        panel.Tag = tag;
        return panel;
    }

    /// <summary>The "i" of a card: how its figures are counted, in a note that opens under it. On the card
    /// itself those sentences were the same three on every visit.</summary>
    private static FrameworkElement StatsInfo(string id, string note)
    {
        var button = StatsSoftButton("Stats:Info:" + id, Strings.Get("StsHow"),
            SocialParts.Icon("M10 9.2v5M10 6.2v.2M10 2.8a7.2 7.2 0 1 0 0 14.4a7.2 7.2 0 0 0 0-14.4", 16, "#8C9CB1", 1.5), 6);
        button.Width = 26;
        button.Height = 26;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.ToolTip = TooltipHelper.Wrap(Strings.Get("StsHow"));
        button.Click += (_, _) =>
        {
            if (ChromePopups.ConsumeToggleOff(button)) return;
            double width = 280 * TextScale.CurrentFactor;
            var words = StatsProse(note, "StatsProseSize", "StatsSoft");
            var popup = new Popup
            {
                PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
                HorizontalOffset = 26 - width, VerticalOffset = 4,
                Child = new Border
                {
                    Width = width, Padding = new Thickness(13, 11, 13, 11), CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1),
                    Background = Solid("#0C1626"), BorderBrush = Solid("#29FFFFFF"), Child = words,
                    Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = .6 },
                },
            };
            ChromePopups.Track(popup, button);
            popup.IsOpen = true;
        };
        return button;
    }

    /// <summary>A small switch: one capsule, a button per choice.</summary>
    private FrameworkElement StatsSegments(params (string Id, string Words, bool On, Action Choose)[] choices)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, words, on, choose) in choices)
        {
            var button = new Button { Content = words, Tag = on ? "active" : null, Margin = new Thickness(line.Children.Count == 0 ? 0 : 2, 0, 0, 0) };
            button.SetResourceReference(StyleProperty, "StatsSegment");
            AutomationProperties.SetAutomationId(button, "Stats:" + id);
            if (!on)
                button.Click += (_, _) =>
                {
                    choose();
                    RenderStatsTab();
                };
            line.Children.Add(button);
        }
        var capsule = new Border { Padding = new Thickness(3), CornerRadius = new CornerRadius(8), Child = line, HorizontalAlignment = HorizontalAlignment.Left };
        capsule.SetResourceReference(Border.BackgroundProperty, "GlassWell");
        return capsule;
    }

    private static SoftButton StatsSoftButton(string id, string name, UIElement content, double corner)
    {
        var button = new SoftButton { Content = content, Corner = new CornerRadius(corner) };
        button.SetResourceReference(StyleProperty, "StatsSoftStyle");
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, name);
        return button;
    }

    /// <summary>A line of link in the middle of a card's foot: "See all 26".</summary>
    private FrameworkElement StatsMoreLink(string id, string words, Action choose)
    {
        var link = new Button { Content = words, HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(2, 5, 2, 5) };
        link.SetResourceReference(StyleProperty, "MpLinkButton");
        link.SetResourceReference(FontSizeProperty, "StatsProseSize");
        link.SetResourceReference(ForegroundProperty, "StatsLink");
        AutomationProperties.SetAutomationId(link, "Stats:" + id);
        link.Click += (_, _) =>
        {
            choose();
            RenderStatsTab();
        };
        return link;
    }

    /// <summary>One part of the page that could not be read, with the way to ask for it again.</summary>
    private FrameworkElement StatsPartFailed(string titleKey, string id, double least = 300)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Tag = "StatsPartFailed" };
        var title = StatsText(Strings.Get(titleKey), "StatsSubtitleSize", "StatsStrong", FontWeights.SemiBold);
        title.Foreground = Solid("#F5BD76");
        title.TextWrapping = TextWrapping.Wrap;
        title.TextAlignment = TextAlignment.Center;
        stack.Children.Add(title);
        var rest = StatsProse(Strings.Get("StsPartRest"));
        rest.TextAlignment = TextAlignment.Center;
        rest.Margin = new Thickness(0, 6, 0, 12);
        stack.Children.Add(rest);
        var retry = new Button { Content = Strings.Get("StsRetry"), MinHeight = 30, Padding = new Thickness(14, 0, 14, 0), HorizontalAlignment = HorizontalAlignment.Center };
        retry.SetResourceReference(StyleProperty, "WindowSecondaryButton");
        AutomationProperties.SetAutomationId(retry, "Stats:Retry:" + id);
        retry.Click += (_, _) => RetryStats();
        stack.Children.Add(retry);
        return new Grid { MinHeight = least, Children = { stack } };
    }

    /// <summary>Whether the page draws flags at all. Without the mod's files there are none, and then the
    /// names stand in their place instead of a row of empty squares.</summary>
    private bool StatsUsesFlags()
    {
        if (StatsVocabulary() is { } known) return known.CivIcons is { Count: > 0 };
        // Not read yet: keep their room if the mod is here, so the page does not jump when they land.
        return StatsNamesPending();
    }

    /// <summary>The mods whose files were read, or could not be: what is still missing will not come.</summary>
    private readonly HashSet<string> _statsNamesTried = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the names, the flags and the ages of the page's mod are still being read. Until they
    /// are, a deck cannot be told to be nobody's.</summary>
    private bool StatsNamesPending()
    {
        string mod = StatsModId();
        if (StatsVocabulary() != null || _statsNamesTried.Contains(mod) || ModRegistry.Find(mod) is not { } profile) return false;
        try { return !string.IsNullOrWhiteSpace(GetInstallPath(profile)); }
        catch { return false; }
    }

    /// <summary>A civilization's flag. One the mod ships no picture for gets a tile with its letters, so
    /// that a row of flags keeps its step.</summary>
    private FrameworkElement StatsFlag(string civ, double size, double corner)
    {
        var art = StatsVocabulary()?.CivIconOf(civ);
        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(corner),
            BorderThickness = new Thickness(1), BorderBrush = Solid("#59000000"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        if (art != null)
        {
            var brush = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(tile, BitmapScalingMode.HighQuality);
            brush.Freeze();
            tile.Background = brush;
            return tile;
        }
        tile.Background = Solid("#22FFFFFF");
        // Its picture is a moment away: letters that turn into flags are a flicker.
        if (StatsNamesPending()) return tile;
        tile.Child = new TextBlock
        {
            Text = StatsWords.Letters(StatsCivLabel(civ), size >= 30 ? 3 : 2),
            FontSize = Math.Max(8, size * .34),
            FontWeight = FontWeights.Bold,
            Foreground = Solid("#C3D2E5"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return tile;
    }

    /// <summary>A flag that opens its card: its name and its record on hover. Without flags, the name.</summary>
    private FrameworkElement StatsFlagButton(string id, string civ, string label, string tip, double size, double corner, bool marked = false)
    {
        FrameworkElement face = StatsUsesFlags()
            ? StatsFlag(civ, size, corner)
            : new Border { Padding = new Thickness(7, 2, 7, 3), CornerRadius = new CornerRadius(6), Background = Solid("#14FFFFFF"), Child = StatsText(label, "StatsDeckCountSize", "StatsSoft", FontWeights.Normal) };
        var button = StatsSoftButton(id, label, face, 7);
        button.Padding = new Thickness(3);
        button.ToolTip = TooltipHelper.Wrap(tip);
        ToolTipService.SetInitialShowDelay(button, 0);
        if (marked)
        {
            button.BorderThickness = new Thickness(2);
            button.Padding = new Thickness(1);
            button.SetResourceReference(BorderBrushProperty, "StatsMeRim");
        }
        button.Click += (_, _) => OpenStatsCiv(civ);
        return button;
    }

    private static TextBlock StatsSerif(string text, string size)
    {
        var block = StatsText(text, size, "StatsStrong", FontWeights.Bold);
        block.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        block.Foreground = Brushes.White;
        return block;
    }

    private static TextBlock StatsText(string text, string size, string ink, FontWeight weight)
    {
        var block = new TextBlock
        {
            Text = text,
            FontWeight = weight,
            VerticalAlignment = VerticalAlignment.Center,
        };
        block.SetResourceReference(TextBlock.FontSizeProperty, size);
        block.SetResourceReference(TextBlock.ForegroundProperty, ink);
        return block;
    }

    private static TextBlock StatsMono(string text, string size, string ink, FontWeight weight)
    {
        var block = StatsText(text, size, ink, weight);
        block.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        return block;
    }

    private static TextBlock StatsProse(string text, string size = "StatsProseSize",
                                        string ink = "StatsProse")
    {
        var block = StatsText(text, size, ink, FontWeights.Normal);
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    /// <summary>A placeholder as wide as asked, or as its room when that is less.</summary>
    private static FrameworkElement StatsSkeleton(double width, double height, byte alpha)
    {
        // Never one element stretched under a MaxWidth: WPF centres that in the room left.
        var slot = new Grid();
        slot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = width });
        slot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        slot.Children.Add(new Border { Height = height, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255)) });
        return slot;
    }

    /// <summary>Five rows of placeholders, for the tables of the other pages.</summary>
    private static UIElement StatsSkeletonRows(int columns)
    {
        static Border Bar(double width, byte alpha) => new()
        {
            Width = width, Height = 11, CornerRadius = new CornerRadius(5.5), HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255)),
        };
        var stack = new StackPanel();
        foreach (double width in new double[] { 150, 116, 132, 96, 168 })
        {
            var row = new Grid { Margin = new Thickness(0, 7, 0, 7) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(Bar(width, 0x17));
            for (int i = 1; i < columns; i++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
                var cell = Bar(60, 0x0F);
                cell.HorizontalAlignment = HorizontalAlignment.Right;
                row.Children.Add(WithColumn(cell, i));
            }
            stack.Children.Add(row);
        }
        return stack;
    }

    private static FrameworkElement StatsRule(UIElement child, string brush = "StatsRowRule")
    {
        var row = new Border { Child = child, BorderThickness = new Thickness(0, 0, 0, 1) };
        row.SetResourceReference(Border.BorderBrushProperty, brush);
        return row;
    }

    /// <summary>"34–27", the wins green and the losses red.</summary>
    private static TextBlock BuildRecordCell(int wins, int losses, string size = "StatsBodySize")
    {
        var block = StatsMono("", size, "StatsSoft", FontWeights.Medium);
        block.Text = null;

        var won = new Run(wins.ToString());
        won.SetResourceReference(TextElement.ForegroundProperty, "StatsWin");
        block.Inlines.Add(won);
        block.Inlines.Add(new Run("–"));
        var lost = new Run(losses.ToString());
        lost.SetResourceReference(TextElement.ForegroundProperty, "StatsLoss");
        block.Inlines.Add(lost);

        block.HorizontalAlignment = HorizontalAlignment.Right;
        return block;
    }

    /// <summary>The flag beside a civilization's name.</summary>
    internal const double CivFlagSize = 20;

    /// <summary>A game texture at the size it is shown. HighQuality because they are 128x128
    /// images coming down to under thirty pixels, which alias into mush otherwise.</summary>
    internal static Image ArtImage(ImageSource source, double size)
    {
        var image = new Image
        {
            Source = source,
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }
}
