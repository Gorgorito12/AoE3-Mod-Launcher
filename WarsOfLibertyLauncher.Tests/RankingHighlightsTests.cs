using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Ranking › Highlights on the real page: the third option beside 1v1 and Teams, which takes the
/// whole page — the table and the match list step aside — and draws one card per highlight with
/// its top five. Each test names the failure it is for; most of them would be invisible in a
/// build and look fine in a screenshot of the wrong mode.
/// </summary>
[Collection("wpf-and-language")]
public class RankingHighlightsTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Click(Button b)
        => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in Walk(child)) yield return d;
    }

    private static List<Border> CardsOf(MultiplayerTab tab)
        => Walk(tab.RankingHighlightsBody).OfType<Border>().Where(b => Equals(b.Tag, MultiplayerTab.LeaderCardTag)).ToList();

    private static List<Border> RowsOf(DependencyObject card)
        => Walk(card).OfType<Border>().Where(b => Equals(b.Tag, MultiplayerTab.LeaderRowTag)).ToList();

    private static List<string> TextOf(DependencyObject root)
        => Walk(root).OfType<TextBlock>().Select(RevealText.PlainTextOf).ToList();

    /// <summary>
    /// THE ONE THAT MATTERS: the Highlights button shows the view and puts the table and the
    /// match list away — and 1v1 brings them back. With both on screen the page would be the
    /// table with a second page drawn over it.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheHighlightsButtonSwapsThePage()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("ranking");
            Assert.Equal(Visibility.Visible, tab.RankingTableCard.Visibility);
            Assert.Equal(Visibility.Collapsed, tab.RankingHighlightsView.Visibility);

            Click(tab.RankingModeHighlights);
            Assert.Equal("active", tab.RankingModeHighlights.Tag);
            Assert.Null(tab.RankingModeSolo.Tag);
            Assert.Equal(Visibility.Visible, tab.RankingHighlightsView.Visibility);
            Assert.Equal(Visibility.Collapsed, tab.RankingTableCard.Visibility);
            Assert.Equal(Visibility.Collapsed, tab.RankingHistoryCard.Visibility);
            Assert.Equal(Visibility.Visible, tab.RankingMonthCapsule.Visibility);
            Assert.NotEmpty(CardsOf(tab));

            Click(tab.RankingModeSolo);
            Assert.Equal(Visibility.Visible, tab.RankingTableCard.Visibility);
            Assert.Equal(Visibility.Collapsed, tab.RankingHighlightsView.Visibility);
            Assert.Equal(Visibility.Collapsed, tab.RankingMonthCapsule.Visibility);
        });
        Assert.Null(error);
    }

    /// <summary>The second place stands 12 px under the first one's block (design 160). It was glued to it,
    /// and the viewer's own row, which has a plate, looked like part of the block.</summary>
    [Fact]
    public void TheSecondPlaceStandsClearOfTheFirstOnesBlock()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("rankinghighlights");
            foreach (var card in new[] { 0, 5 }) // the climb and the upset
                Assert.Equal(12, RowsOf(CardsOf(tab)[card])[1].Margin.Top);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// No card and no row of a card loses a side, at any width of the page: with four columns at 1600 the
    /// golden row of the third card came without its right line, because a column of the mosaic can be a
    /// fraction of a pixel wide.
    /// </summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void NothingLosesASideAtAnyWidth(double scale)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("rankinghighlights");
            var host = new Border { Child = tab, UseLayoutRounding = true };
            TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
            foreach (var width in new[] { 1100.0, 1366, 1600, 1920 })
                for (var px = 0; px < 8; px++)
                {
                    var given = (System.Math.Round(width * scale) + px) / scale;
                    ScaledLayout.Lay(host, scale, given, 1000);
                    Assert.True(CardsOf(tab)[0].ActualWidth > 0, "the page was not laid out");
                    Assert.Empty(WarsOfLibertyLauncher.Services.LayoutAudit.Audit(host, "highlights").Where(f => f.Kind == "EDGE").Select(f => $"{given}: {f.Text} {f.Detail}"));
                }
        });
        Assert.Null(error);
    }

    /// <summary>Seven cards, in the strip's priority order, of at most five rows each.</summary>
    [Fact]
    public void TheCardsComeInOrderWithAtMostFiveRows()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEn);
            try
            {
                var tab = new MultiplayerTab();
                tab.ShowDemoElo("rankinghighlights");
                var cards = CardsOf(tab);
                Assert.Equal(7, cards.Count);
                var titles = cards.Select(c => TextOf(c)[0]).ToList();
                Assert.Equal(new[]
                {
                    "Biggest climb", "Most wins", "Most matches", "Best streak",
                    "Best win rate", "Biggest upset", "Civilization of the month",
                }, titles);
                Assert.All(cards, c => Assert.InRange(RowsOf(c).Count, 1, 5));
                // The subtitle says how many matches stand behind the month.
                Assert.Contains(EloDemoData.Highlights().Current!.TotalRated.ToString("N0", Strings.Culture),
                    tab.RankingSubtitleText.Text);
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The viewer's own rows are marked the way the ladder marks them — its tint and "YOU" — and
    /// nobody else's is. The demo puts the viewer in the 1v1 climb, the 1v1 streak and an upset.
    /// </summary>
    [Fact]
    public void TheViewersOwnRowsAreMarked()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("rankinghighlights");
            // Design 93f: the viewer's own row is blue with a rim; the first of a card is soft gold.
            var own = Color.FromArgb(0x14, 0x55, 0xAC, 0xEE);
            var rows = CardsOf(tab).SelectMany(RowsOf).ToList();
            var marked = rows.Where(r => r.Background is SolidColorBrush b && b.Color == own).ToList();
            Assert.Equal(3, marked.Count);
            Assert.All(marked, r => Assert.Contains(Strings.Get("MpRankYouTag"), TextOf(r)));
            Assert.All(rows.Except(marked), r => Assert.DoesNotContain(Strings.Get("MpRankYouTag"), TextOf(r)));
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The viewer's row has a rim, and its figure stood 3 px from it. The others keep the same sides,
    /// so the figures still line up down the card.
    /// </summary>
    [Fact]
    public void AFigureStandsClearOfTheRowsRim()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("rankinghighlights");
            var climb = RowsOf(CardsOf(tab)[0]).Skip(1).ToList();
            Assert.NotEmpty(climb);
            Assert.All(climb, r =>
            {
                Assert.True(r.Padding.Right >= 8, $"{r.Padding.Right} px between the figure and the rim");
                Assert.Equal(climb[0].Padding.Right + climb[0].BorderThickness.Right, r.Padding.Right + r.BorderThickness.Right);
            });
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The climb and streak cards offer "1v1 · Teams" only when both ladders have someone, and
    /// the switch changes the rows. Last month's team climb is empty, so its card has no switch.
    /// </summary>
    [Fact]
    public void TheLadderSwitchShowsOnlyWithBothLaddersAndSwapsTheRows()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("rankinghighlights");

            var climb = CardsOf(tab)[0];
            var switches = Walk(climb).OfType<Button>().ToList();
            Assert.Equal(2, switches.Count);
            Assert.Contains("Siux", TextOf(RowsOf(climb)[0]));

            Click(switches[1]);   // Teams
            var teamClimb = CardsOf(tab)[0];
            Assert.Contains("Pedro", TextOf(RowsOf(teamClimb)[0]));

            Click(tab.RankingMonthBefore);
            var lastClimb = CardsOf(tab)[0];
            Assert.Empty(Walk(lastClimb).OfType<Button>());
            Assert.Contains("+187", TextOf(lastClimb));
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Design 119: the cards are a mosaic. Laid out at a wide page they take four columns and the
    /// civilization's card two of them; at a laptop's width two columns, the civilization's card
    /// the whole row; and no card is stretched to its neighbour's height.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheCardsAreAMosaic()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("rankinghighlights");
            var mosaic = tab.RankingLeadersMosaic!;
            var cards = CardsOf(tab);
            Assert.Equal(7, mosaic.Children.Count);
            var civ = cards[6];
            Assert.Equal(2, BentoPanel.GetSpan(civ));
            Assert.All(cards.Take(6), c => Assert.Equal(1, BentoPanel.GetSpan(c)));

            void Lay(double width)
            {
                mosaic.Measure(new Size(width, double.PositiveInfinity));
                mosaic.Arrange(new Rect(0, 0, width, mosaic.DesiredSize.Height));
            }
            Rect Slot(Border card) => LayoutInformation.GetLayoutSlot(card);

            Lay(1880);
            Assert.Equal(4, mosaic.Columns);
            var column = (1880 - 3 * 14) / 4.0;
            Assert.InRange(Slot(cards[0]).Width, column - 1, column + 0.001); // whole pixels of the monitor
            Assert.InRange(Slot(civ).Width, 2 * column + 13, 2 * column + 15);
            // The first four share a row and the next three the one under it.
            Assert.All(cards.Take(4), c => Assert.Equal(0, Slot(c).Top, 1));
            Assert.All(cards.Skip(4), c => Assert.Equal(Slot(cards[4]).Top, Slot(c).Top, 1));
            Assert.True(Slot(cards[4]).Top >= cards.Take(4).Max(c => Slot(c).Bottom) + 14 - 1);
            // Each card is as tall as its own content, not as its row.
            Assert.All(cards, c => Assert.Equal(c.DesiredSize.Height, Slot(c).Height, 1));
            Assert.True(cards.Take(4).Select(c => Math.Round(Slot(c).Height)).Distinct().Count() > 1);

            Lay(1340);
            Assert.Equal(2, mosaic.Columns);
            Assert.InRange(Slot(civ).Width, 1339, 1340.001);
            Assert.Equal(0, Slot(civ).Left, 1);
            Assert.Equal(Slot(cards[0]).Top, Slot(cards[1]).Top, 1);
            Assert.True(Slot(cards[2]).Top > Slot(cards[0]).Top);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Every place about one player keeps the room for their rank badge, worn or not, so the
    /// names of a card line up; and nobody off the sample ladder is given a badge.
    /// </summary>
    [Fact]
    public void APlaceWithNoBadgeKeepsItsRoom()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("rankinghighlights");
            var wins = CardsOf(tab)[1];
            var faces = Walk(wins).OfType<Grid>().Where(g => Equals(g.Tag, RankedFace.FaceTag)).ToList();
            Assert.Equal(RowsOf(wins).Count, faces.Count);
            // The first place's photo is bigger, and its badge with it; the others keep the same room.
            Assert.All(faces.GroupBy(f => f.Height), of => Assert.Single(of.Select(f => f.Width).Distinct()));
            Assert.Contains(faces, f => f.Children.Count == 2);
            // The long-named sample player is on nobody's ladder: the room is there and empty.
            Assert.Contains(faces, f => f.Children.Count == 1);
            // A switch is still the only thing in a card that is a button.
            Assert.Empty(Walk(wins).OfType<Button>());
        });
        Assert.Null(error);
    }

    /// <summary>The seven pictograms and the flame are drawings WPF can read.</summary>
    [Fact]
    public void EveryPictogramParses()
    {
        Assert.Equal(7, MultiplayerTab.LeaderIcons.Count);
        foreach (var kind in Enum.GetValues<HighlightCellKind>())
            Assert.False(Geometry.Parse(MultiplayerTab.LeaderIcons[kind]).Bounds.IsEmpty, kind.ToString());
        Assert.False(Geometry.Parse(MultiplayerTab.LeaderFlame).Bounds.IsEmpty);
    }

    private static List<Button> ButtonsIn(DependencyObject root) => Walk(root).OfType<Button>().ToList();

    private static Button ById(DependencyObject root, string id)
        => ButtonsIn(root).Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == id);

    private static string Tip(FrameworkElement of) => of.ToolTip is TextBlock t ? t.Text : of.ToolTip as string ?? "";

    /// <summary>
    /// Design 160: the arrows walk the months one by one, skip the one nobody played in, and stop
    /// at both ends saying why. Going back to this month shows this month's cards again.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheArrowsReachEveryMonth()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("160b");
            var months = HighlightMonths.From(EloDemoData.Highlights())!;
            Assert.Equal(Visibility.Visible, tab.RankingMonthNav.Visibility);
            Assert.Equal(Visibility.Collapsed, tab.RankingMonthPair.Visibility);
            Assert.False(tab.RankingMonthAfter.IsEnabled);
            Assert.Equal(Strings.Get("MpHlMonthLast"), Tip(tab.RankingMonthAfter));

            var names = new List<string> { tab.RankingMonthNameText.Text };
            while (tab.RankingMonthBefore.IsEnabled)
            {
                Click(tab.RankingMonthBefore);
                names.Add(tab.RankingMonthNameText.Text);
                Assert.NotEmpty(CardsOf(tab));
                Assert.Equal(1, tab.RankingLeadersMosaic!.Opacity);
            }
            // Six months back less the one with nothing in it, and this one.
            Assert.Equal(6, names.Distinct().Count());
            Assert.Equal(Strings.Get("MpHlMonthFirst"), Tip(tab.RankingMonthBefore));
            Assert.Contains(months.First[..4], tab.RankingMonthNameText.Text);

            while (tab.RankingMonthAfter.IsEnabled) Click(tab.RankingMonthAfter);
            Assert.Equal(names[0], tab.RankingMonthNameText.Text);
            Assert.Equal(7, CardsOf(tab).Count);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The calendar: twelve months, only the ones with matches open, the way back only from
    /// another month, and arrows for the year only once there are two.
    /// </summary>
    [Fact]
    public void TheCalendarOpensOnlyWhatHasMatches()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try
            {
                var tab = new MultiplayerTab();
                var data = new Models.Multiplayer.MonthlyHighlights
                {
                    Current = new() { Month = "2026-12", TotalRated = 41 },
                    Months = new() { new() { Month = "2026-08", TotalRated = 1 }, new() { Month = "2026-12", TotalRated = 41 } },
                };
                var months = HighlightMonths.From(data)!;
                var chosen = new List<string>();
                var here = tab.BuildMonthCalendar(months, 2026, "2026-12", chosen.Add, (_, _) => { });
                Assert.Equal(12, ButtonsIn(here).Count);
                Assert.Equal(2, ButtonsIn(here).Count(b => b.IsEnabled));
                Assert.Equal(new[] { "Agosto", "1 partida" }, TextOf(ById(here, "RankingMonth:2026-08")));
                Assert.Equal(new[] { "Diciembre", "41 partidas" }, TextOf(ById(here, "RankingMonth:2026-12")));
                Assert.Equal("active", ById(here, "RankingMonth:2026-12").Tag);
                Assert.Equal("Sin partidas puntuadas", Tip(ById(here, "RankingMonth:2026-09")));
                Assert.Equal("Este mes, hasta hoy", Tip(ById(here, "RankingMonth:2026-12")));
                Click(ById(here, "RankingMonth:2026-08"));
                Assert.Equal(new[] { "2026-08" }, chosen);

                var past = tab.BuildMonthCalendar(months, 2026, "2026-08", chosen.Add, (_, _) => { });
                Assert.Equal("Volver a diciembre", ById(past, "RankingMonthBackToNow").Content);

                data.Current.Month = "2027-01";
                months = HighlightMonths.From(data)!;
                var turned = new List<int>();
                var old = tab.BuildMonthCalendar(months, 2026, "2026-12", chosen.Add, (y, _) => turned.Add(y));
                Assert.Equal("Volver a enero de 2027", ById(old, "RankingMonthBackToNow").Content);
                Assert.False(ById(old, "RankingYearBefore").IsEnabled);
                Click(ById(old, "RankingYearAfter"));
                Assert.Equal(new[] { 2027 }, turned);
                var next = tab.BuildMonthCalendar(months, 2027, "2027-01", chosen.Add, (_, _) => { });
                Assert.False(ById(next, "RankingYearAfter").IsEnabled);
                Assert.Equal("Todavía no llega", Tip(ById(next, "RankingMonth:2027-02")));
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>While a month is on its way the cards that were there stay, dimmed and dead, with
    /// what is being fetched over them; no figure of theirs is announced as the new month's.</summary>
    [Fact]
    public void AMonthOnItsWayKeepsTheCardsDimmed()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("160e");
            Assert.Equal(.25, tab.RankingLeadersMosaic!.Opacity);
            Assert.False(tab.RankingLeadersMosaic.IsHitTestVisible);
            Assert.Single(Walk(tab.RankingHighlightsBody).OfType<Border>(), b => Equals(b.Tag, MultiplayerTab.MonthLoadingTag));
            Assert.Equal("", tab.RankingSubtitleText.Text);
        });
        Assert.Null(error);
    }

    /// <summary>A month that failed says so, and the arrows still work to leave it.</summary>
    [Fact]
    public void AMonthThatFailedSaysSo()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            var data = EloDemoData.Highlights();
            var first = HighlightMonths.From(data)!.First;
            typeof(MultiplayerTab).GetField("_rankingLeaders", Private)!.SetValue(tab, data);
            typeof(MultiplayerTab).GetField("_rankingMonthShown", Private)!.SetValue(tab, first);
            typeof(MultiplayerTab).GetField("_rankingMonthFailed", Private)!.SetValue(tab, first);
            typeof(MultiplayerTab).GetMethod("RenderRankingHighlights", Private)!.Invoke(tab, null);
            Assert.Contains(Strings.Get("MpHlLeadersFailed"), TextOf(tab.RankingHighlightsBody));
            Assert.True(tab.RankingMonthAfter.IsEnabled);
        });
        Assert.Null(error);
    }

    /// <summary>An older server lists no months: the two buttons it always had, and the bell's
    /// "last month" still lands on last month.</summary>
    [Fact]
    public void AnOlderServerKeepsItsTwoButtons()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            tab.ShowDemoElo("160a");
            Assert.Equal(Visibility.Collapsed, tab.RankingMonthNav.Visibility);
            Assert.Equal(Visibility.Visible, tab.RankingMonthPair.Visibility);
            Assert.Equal("active", tab.RankingMonthCurrent.Tag);
            Click(tab.RankingMonthPrevious);
            Assert.Equal("active", tab.RankingMonthPrevious.Tag);
            Assert.Contains("+187", TextOf(CardsOf(tab)[0]));
            Click(tab.RankingMonthCurrent);
            Assert.Equal("active", tab.RankingMonthCurrent.Tag);

            // Signed out the page itself does not draw: what is left behind is what counts.
            tab.ShowHighlightsOfLastMonth();
            typeof(MultiplayerTab).GetMethod("RenderRankingHighlights", Private)!.Invoke(tab, null);
            Assert.Equal("active", tab.RankingMonthPrevious.Tag);
        });
        Assert.Null(error);
    }

    /// <summary>Design 118e: the month selector is the mode capsule's twin, button for button.</summary>
    [Fact]
    public void TheMonthSelectorIsBuiltLikeTheModeCapsule()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            Assert.Same(tab.RankingModeHighlights.Style, tab.RankingMonthCurrent.Style);
            Assert.Same(tab.RankingModeHighlights.Style, tab.RankingMonthPrevious.Style);
            var mode = (Border)((FrameworkElement)tab.RankingModeSolo.Parent).Parent;
            Assert.Equal(mode.CornerRadius, tab.RankingMonthCapsule.CornerRadius);
            Assert.Equal(mode.Padding, tab.RankingMonthCapsule.Padding);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// An older server answers 404 to <c>/stats/highlights</c>: the view SAYS so, and draws no
    /// cards — an empty page would read as a community with nothing to highlight.
    /// </summary>
    [Theory]
    [InlineData(404, "MpHlLeadersUnavailable")]
    [InlineData(500, "MpHlLeadersFailed")]
    [InlineData(null, "MpHlLeadersLoading")]
    public void WithNoAnswerTheViewSaysWhy(int? failure, string key)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            typeof(MultiplayerTab).GetField("_rankingLeadersFailure", Private)!.SetValue(tab, failure);
            typeof(MultiplayerTab).GetMethod("RenderRankingHighlights", Private)!.Invoke(tab, null);

            Assert.Empty(CardsOf(tab));
            Assert.Contains(Strings.Get(key), TextOf(tab.RankingHighlightsBody));
            Assert.Equal(Visibility.Collapsed, tab.RankingMonthCapsule.Visibility);
        });
        Assert.Null(error);
    }
}
