using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// "Who beats whom" (design 144): the most played civilizations against each other, ordered from the one
/// that wins the most. It took a list of 184 pairs to say this before.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>In team games, whether the page speaks of teammates instead of opponents.</summary>
    private bool StatsSameSide => _statsSameSide && StatsTeamMode() && _matchups?.Allies != null;

    private CivMatrixView StatsPairs()
        => new(StatsSameSide ? _matchups?.Allies : _matchups?.Matchups, StatsCivLabel, StatsOwnVersion(), StatsSameSide);

    /// <summary>Opponents or teammates: only team games have both.</summary>
    private FrameworkElement? BuildSideSegments()
        => !StatsTeamMode() || _matchups?.Allies == null ? null : StatsSegments(
            ("Side:Rivals", Strings.Get("StsSideRivals"), !StatsSameSide, () => _statsSameSide = false),
            ("Side:Mates", Strings.Get("StsSideMates"), StatsSameSide, () => _statsSameSide = true));

    private FrameworkElement BuildMatrixCard(IReadOnlyList<CivBoardRow> axis)
    {
        var title = Strings.Get(StatsSameSide ? "StsMatrixTitleSame" : "StsMatrixTitle");
        var info = StatsInfo("Matrix", Strings.Format("StsMatrixNote", CivStatsView.MinDecidedForPercent));
        if (_matchups == null)
            return _matchupsFailed
                ? StatsCard("StatsMatrix", title, null, 12, StatsPartFailed("StsMatrixFailed", "Matrix"), info)
                : BuildCardSkeleton(480);

        var tools = BuildSideSegments() is { } side ? new[] { side, info } : new[] { info };
        var pairs = StatsPairs();
        if (axis.Count < CivMatrixView.MinAxis || pairs.IsEmpty)
            return StatsCard("StatsMatrix", title, null, 12, StatsProse(Strings.Get("StsMatrixFew"), "StatsBodySize", "StatsSoft"), tools);
        return StatsCard("StatsMatrix", title, Strings.Get(StatsSameSide ? "StsMatrixLineSame" : "StsMatrixLine"), 12,
            BuildMatrix(axis, pairs), tools);
    }

    private FrameworkElement BuildMatrix(IReadOnlyList<CivBoardRow> axis, CivMatrixView pairs)
    {
        double factor = TextScale.CurrentFactor;
        bool flags = StatsUsesFlags();
        double names = MatrixNamesWidth(axis, flags);
        var table = new Grid { Tag = "StatsMatrixTable" };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(names * factor + 2) });
        foreach (var _ in axis)
            table.ColumnDefinitions.Add(new ColumnDefinition
            {
                // Under the balance the table has the whole page, and its squares take it.
                Width = _statsLayout.MatrixBeside ? new GridLength(_statsLayout.MatrixCell * factor + 2 - (names - _statsLayout.MatrixNames) * factor / axis.Count) : new GridLength(1, GridUnitType.Star),
            });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_statsLayout.MatrixTotal * factor) });
        for (int i = 0; i <= axis.Count; i++) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        T At<T>(T piece, int row, int column) where T : UIElement
        {
            Grid.SetRow(piece, row);
            Grid.SetColumn(piece, column);
            table.Children.Add(piece);
            return piece;
        }

        var tops = new List<Border>();
        for (int j = 0; j < axis.Count; j++)
        {
            FrameworkElement face = flags
                ? StatsFlag(axis[j].Civ, 22, 3)
                : StatsText(StatsWords.Letters(axis[j].Label, 3), "StatsDeckCountSize", "StatsSoft", FontWeights.SemiBold);
            face.HorizontalAlignment = HorizontalAlignment.Center;
            var top = new Border
            {
                Child = face, Padding = new Thickness(0, 4, 0, 4), Margin = new Thickness(0, 0, 2, 2), CornerRadius = new CornerRadius(5),
                Background = Brushes.Transparent, ToolTip = TooltipHelper.Wrap(axis[j].Label),
            };
            AutomationProperties.SetName(top, axis[j].Label);
            ToolTipService.SetInitialShowDelay(top, 0);
            tops.Add(At(top, 0, j + 1));
        }
        var total = StatsText(Strings.Get("StsTotal"), "StatsDeckCountSize", "StatsProse", FontWeights.Normal);
        total.HorizontalAlignment = HorizontalAlignment.Right;
        At(total, 0, axis.Count + 1);

        var mono = TryFindResource("MonoFont") as FontFamily ?? new FontFamily("Consolas");
        var mine = StatsMyCiv();
        for (int i = 0; i < axis.Count; i++)
        {
            var row = axis[i];
            var name = StatsText(row.Label, "StatsProseSize", SameCiv(row.Label, mine) ? "StatsLink" : "StatsStrong", FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var who = new Grid();
            who.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            who.ColumnDefinitions.Add(new ColumnDefinition());
            if (flags)
            {
                var flag = StatsFlag(row.Civ, 20, 3);
                flag.Margin = new Thickness(0, 0, 7, 0);
                who.Children.Add(flag);
            }
            who.Children.Add(WithColumn(name, 1));
            var open = StatsSoftButton("Stats:Civ:" + row.Label, SpokenCiv(row), who, 5);
            open.Height = _statsLayout.MatrixCellHeight * factor;
            open.Padding = new Thickness(4, 0, 4, 0);
            open.Margin = new Thickness(-4, 0, 2, 2);
            open.Click += (_, _) => OpenStatsCiv(row.Civ);
            At(open, i + 1, 0);

            for (int j = 0; j < axis.Count; j++)
            {
                var other = axis[j];
                var top = tops[j];
                bool self = i == j;
                var pair = self ? null : pairs.Of(row.Label, other.Label);
                var (r, g, b, alpha) = CivMatrixView.Tone(pair);
                var cell = new MatrixCell
                {
                    Self = self,
                    Text = pair == null || pair.Played <= 0 ? ""
                        : pair.ShowsPercent ? pair.Percent!.Value.ToString() : StatsWords.Record(pair.Wins, pair.Losses),
                    Strong = pair?.ShowsPercent == true,
                    Tone = self ? Brushes.Transparent : RangeBar.Fill((byte)Math.Round(alpha * 255), r, g, b),
                    TextSize = (pair?.ShowsPercent == true ? 12.5 : 10.5) * factor,
                    TextFont = mono,
                    Height = _statsLayout.MatrixCellHeight * factor,
                    Margin = new Thickness(0, 0, 2, 2),
                    ToolTip = self ? row.Label : PairTip(row.Label, other.Label, pair),
                };
                AutomationProperties.SetAutomationId(cell, $"Stats:Pair:{row.Label}:{other.Label}");
                AutomationProperties.SetName(cell, (string)cell.ToolTip);
                ToolTipService.SetInitialShowDelay(cell, 0);
                void Light(bool on)
                {
                    open.Background = on ? Solid("#1FFFFFFF") : Brushes.Transparent;
                    top.Background = on ? Solid("#29FFFFFF") : Brushes.Transparent;
                }
                cell.MouseEnter += (_, _) => Light(true);
                cell.MouseLeave += (_, _) => Light(false);
                cell.GotKeyboardFocus += (_, _) => Light(cell.Lit);
                cell.LostKeyboardFocus += (_, _) => Light(false);
                cell.Click += (_, _) => OpenStatsCiv(row.Civ, self ? null : other.Label);
                At(cell, i + 1, j + 1);
            }

            var sum = StatsMono(row.ShowsPercent ? PercentText(row.Percent) : StatsWords.Record(row.Wins, row.Losses), "StatsBodySize", "StatsFigure", FontWeights.SemiBold);
            sum.Foreground = TierInk(row.Tier);
            sum.HorizontalAlignment = HorizontalAlignment.Right;
            sum.ToolTip = TooltipHelper.Wrap(Strings.Format("StsTotalTip", row.Wins, row.Losses));
            At(sum, i + 1, axis.Count + 1);
        }

        var legend = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        void Mark(FrameworkElement sample, string words)
        {
            var piece = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 14, 0) };
            sample.Margin = new Thickness(0, 0, 6, 0);
            sample.VerticalAlignment = VerticalAlignment.Center;
            piece.Children.Add(sample);
            piece.Children.Add(StatsText(words, "StatsDeckCountSize", "StatsProse", FontWeights.Normal));
            legend.Children.Add(piece);
        }
        Mark(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = RangeBar.Fill(0xBF, 62, 176, 112) }, Strings.Get("StsLegendWins"));
        Mark(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = RangeBar.Fill(0xBF, 200, 74, 74) }, Strings.Get("StsLegendLoses"));
        Mark(new Border
        {
            Padding = new Thickness(4, 1, 4, 2), CornerRadius = new CornerRadius(3), Background = Solid("#0FFFFFFF"),
            Child = StatsMono(StatsWords.Record(2, 1), "StatsHeaderSize", "StatsProse", FontWeights.Normal),
        }, Strings.Format("StsLegendFew", CivStatsView.MinDecidedForPercent));

        var stack = new StackPanel();
        stack.Children.Add(table);
        stack.Children.Add(legend);
        return stack;
    }

    /// <summary>The design's column of names, given up to a few pixels of the cells' when the mod writes a
    /// long one ("Austro-Hungarians"): the card's own width does not move.</summary>
    private double MatrixNamesWidth(IReadOnlyList<CivBoardRow> axis, bool flags)
    {
        double factor = TextScale.CurrentFactor, widest = 0;
        foreach (var row in axis)
        {
            var probe = StatsText(row.Label, "StatsProseSize", "StatsStrong", FontWeights.SemiBold);
            probe.FontFamily = System.Windows.Documents.TextElement.GetFontFamily(this);
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, probe.DesiredSize.Width);
        }
        double least = _statsLayout.MatrixNames;
        return Math.Clamp(Math.Ceiling((widest + 12) / factor) + (flags ? 27 : 0), least, least + 24);
    }

    private string PairTip(string civ, string other, CivPairRow? pair)
        => pair == null || pair.Played <= 0
            ? Strings.Format(StatsSameSide ? "StsCellWithNone" : "StsCellAgainstNone", civ, other)
            : Strings.Format(StatsSameSide ? "StsCellWith" : "StsCellAgainst", civ, other,
                StatsWords.Record(pair.Wins, pair.Losses), StatsWords.Counted("StsMatch", pair.Played));
}
