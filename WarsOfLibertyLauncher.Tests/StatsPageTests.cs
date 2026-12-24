using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What design 144 promises about the Statistics page, on the real renderer.</summary>
[Collection("wpf-and-language")]
public class StatsPageTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static IEnumerable<T> Under<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T found) yield return found;
            foreach (var deeper in Under<T>(child)) yield return deeper;
        }
    }

    private static string AllText(DependencyObject root)
        => string.Join(" | ", Under<TextBlock>(root).Select(RevealText.PlainTextOf));

    private static string Id(DependencyObject piece) => AutomationProperties.GetAutomationId(piece);

    private static T? Find<T>(MultiplayerTab tab, string id) where T : FrameworkElement
        => Under<T>(tab.StatsView).FirstOrDefault(b => Id(b) == id);

    private static void Press(MultiplayerTab tab, string id)
    {
        var button = Find<ButtonBase>(tab, id);
        Assert.True(button != null, $"no {id} on the page");
        button!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Lay(MultiplayerTab tab, double width, double height = 900)
    {
        tab.Measure(new Size(width, height));
        tab.Arrange(new Rect(0, 0, width, height));
        tab.UpdateLayout();
    }

    private static void WithPage(string scenario, Action<MultiplayerTab> check, double width = 1366)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage("es");
                var tab = new MultiplayerTab();
                tab.ShowDemoStats(scenario);
                Lay(tab, width);
                check(tab);
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The page takes the colour of the mod being looked at, and only the page: the override
    /// lives in <c>StatsView.Resources</c>, so the tabs above it stay the launcher's blue.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheModsColourStaysInsideThePage()
        => WithPage("full", tab =>
        {
            Assert.IsType<SolidColorBrush>(tab.StatsView.Resources["StatsAccentFill"]);
            Assert.True(tab.StatsView.Resources.Contains("MpAction"));
            Assert.False(tab.Resources.Contains("MpAction"));
        });

    /// <summary>
    /// The server sends up to 600 pairs and the page once drew every one, ~25,000 px for one card. The
    /// table is of the civilizations most played, however many there are.
    /// </summary>
    [Theory]
    [InlineData(1366, 10)]
    [InlineData(1920, 12)]
    [InlineData(2560, 14)]
    public void THE_ONE_THAT_MATTERS_SixHundredPairsStayOneTable(double width, int most)
        => WithPage("big", tab =>
        {
            Assert.True(MatchupListView.Merge(StatsDemoData.BigMatchups().Matchups).Count > 200);
            int cells = Under<MatrixCell>(tab.StatsBody).Count();
            Assert.InRange(cells, 1, most * most);
            Assert.Equal(Math.Sqrt(cells), Math.Floor(Math.Sqrt(cells)));
        }, width);

    /// <summary>
    /// The page's scroll bar sat in the last 6 px of the window, which Windows keeps for
    /// resizing it, so its thumb could not be dragged. It has to stand clear of the edge.
    /// </summary>
    [Fact]
    public void TheStatisticsScrollBarStandsClearOfTheWindowsEdge()
        => WithPage("big", tab =>
        {
            var right = tab.StatsScroll.TranslatePoint(new Point(tab.StatsScroll.ActualWidth, 0), tab).X;
            Assert.True(tab.ActualWidth - right >= 8, $"the bar ends {tab.ActualWidth - right} px from the edge");
        }, 1200);

    /// <summary>
    /// Going back to the subtab rebuilt every card each time (974 ms in a player's log). With
    /// nothing moved it now draws nothing; the language is one of the things that does move it.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_GoingBackToStatisticsDrawsNothingWhenNothingMoved()
        => WithPage("full", tab =>
        {
            var first = tab.StatsBody.Children[0];
            Assert.False(tab.RenderStatsTabIfChanged());
            Assert.Same(first, tab.StatsBody.Children[0]);

            Strings.SetLanguage("en");
            Assert.True(tab.RenderStatsTabIfChanged());
            Assert.NotSame(first, tab.StatsBody.Children[0]);
        });

    /// <summary>
    /// Nothing is ranked yet, so the balance and the table say why. An empty table would read as a fault.
    /// </summary>
    [Fact]
    public void WithNoCivilizationsThePageExplainsItself()
        => WithPage("empty", tab =>
        {
            Assert.Contains(Strings.Get("StsVerdictFew"), AllText(tab.StatsBody));
            Assert.Empty(Under<MatrixCell>(tab.StatsBody));
            Assert.Null(Find<ButtonBase>(tab, "Stats:View:List"));
        });

    /// <summary>Neither state may claim a figure it does not have.</summary>
    [Fact]
    public void LoadingShowsNoFigureAndAFailureOffersARetry()
    {
        WithPage("loading", tab =>
        {
            Assert.DoesNotContain(AllText(tab.StatsHeadLead) + AllText(tab.StatsBody), char.IsDigit);
            Assert.NotEmpty(tab.StatsBody.Children);
        });

        WithPage("error", tab =>
        {
            Assert.Contains(Strings.Get("StsErrorTitle"), AllText(tab.StatsHeadLead));
            Assert.Empty(tab.StatsBody.Children);
            Press(tab, "Stats:Retry");
            Assert.DoesNotContain(Strings.Get("StsErrorTitle"), AllText(tab.StatsHeadLead));
            Assert.NotEmpty(tab.StatsBody.Children);
        });
    }

    /// <summary>
    /// One route that failed read as "no data yet", which is a claim about the community. That card says
    /// it could not be read, and the rest of the page is as good as ever.
    /// </summary>
    [Fact]
    public void APartThatFailedSaysSoAndTheRestStays()
        => WithPage("part", tab =>
        {
            var failed = Under<StackPanel>(tab.StatsBody).Where(p => Equals(p.Tag, "StatsPartFailed")).ToList();
            Assert.NotEmpty(failed);
            Assert.DoesNotContain(Strings.Get("StsErrorTitle"), AllText(tab.StatsHeadLead));
            Assert.Contains(Strings.Get("StsMapsTitle"), AllText(tab.StatsBody));

            var retry = Under<ButtonBase>(tab.StatsBody).First(b => Id(b).StartsWith("Stats:Retry:", StringComparison.Ordinal));
            retry.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.DoesNotContain(Under<StackPanel>(tab.StatsBody), p => Equals(p.Tag, "StatsPartFailed"));
        });

    /// <summary>The head names the RATED matches as what counted, apart from the total of the month.</summary>
    [Fact]
    public void TheHeadTellsTheMatchesFromTheOnesThatCounted()
        => WithPage("full", tab =>
        {
            var totals = StatsDemoData.Community().Totals!;
            string head = AllText(tab.StatsHeadLead);
            Assert.Contains(StatsWords.Counted("StsHead", totals.Matches, totals.WindowDays), head);
            Assert.Contains(Strings.Format("StsRatedMany", totals.Rated!.Value), head);
        });

    /// <summary>The cards of one line are equally tall, or the shorter one leaves a hole beside it.</summary>
    [Fact]
    public void EveryCardOfALineIsAsTallAsTheTallest()
        => WithPage("full", tab =>
        {
            foreach (var line in tab.StatsBody.Children.OfType<Grid>())
            {
                var cards = line.Children.OfType<Border>().ToList();
                Assert.Equal(2, cards.Count);
                Assert.Equal(cards[0].ActualHeight, cards[1].ActualHeight, 1);
            }
            Assert.Equal(2, tab.StatsBody.Children.OfType<Grid>().Count());
        });

    /// <summary>
    /// The same civilization was drawn once per version of the mod, each with part of its record.
    /// </summary>
    [Fact]
    public void ACivilizationIsOnTheBoardOnce()
        => WithPage("full", tab =>
        {
            var civs = StatsDemoData.CivStats().Civs;
            Assert.NotEqual(civs.Count, civs.Select(c => c.Civ).Distinct().Count());
            Press(tab, "Stats:View:List");
            Press(tab, "Stats:ListAll");
            var card = Under<Border>(tab.StatsBody).First(b => Equals(b.Tag, "StatsBalance"));
            var rows = Under<ButtonBase>(card).Select(Id).Where(i => i.StartsWith("Stats:Civ:", StringComparison.Ordinal)).ToList();
            Assert.Equal(civs.Select(c => c.Civ).Distinct().Count(), rows.Count);
            Assert.Equal(rows.Count, rows.Distinct().Count());
        });

    /// <summary>A flag opens that civilization's card in the same place, and the way back is where it was.</summary>
    [Fact]
    public void ACivilizationOpensInPlaceAndComesBack()
        => WithPage("full", tab =>
        {
            Assert.Null(Find<ButtonBase>(tab, "Stats:Back"));
            Press(tab, "Stats:Pair:British:Germans");
            Lay(tab, 1366);
            string said = AllText(tab.StatsHead);
            Assert.Contains("British", said);
            Assert.Contains(Strings.Get("StsRivalsTitle"), AllText(tab.StatsBody));
            Assert.Empty(Under<MatrixCell>(tab.StatsBody));
            Press(tab, "Stats:Back");
            Assert.NotEmpty(Under<MatrixCell>(tab.StatsBody));
        });

    /// <summary>
    /// An answer asked for one mod was kept as another's when the player changed while it was on its way:
    /// the page then drew one mod's figures under the other's name.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AnAnswerIsOnlyWrittenWhereItWasAsked()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            var mod = typeof(MultiplayerTab).GetField("_statsModId", Private)!;
            var isFor = typeof(MultiplayerTab).GetMethod("StatsAnswerIsFor", Private)!;
            var scope = typeof(MultiplayerTab).GetMethod("StatsScope", Private)!;
            mod.SetValue(tab, StatsDemoData.PrimaryModId);
            var asked = scope.Invoke(tab, null);
            Assert.Equal(true, isFor.Invoke(tab, new[] { asked }));
            mod.SetValue(tab, StatsDemoData.SecondModId);
            Assert.Equal(false, isFor.Invoke(tab, new[] { asked }));
        });
        Assert.Null(error);
    }

    /// <summary>
    /// A catalog mod's picture often carries its logo in the middle, and under the figures it read as
    /// broken text. Only the launcher's own mods are known to keep that side clear.
    /// </summary>
    [Fact]
    public void OnlyTheLaunchersOwnModsPutTheirPictureBehindTheHead()
        => WithPage("other", tab =>
        {
            Assert.NotEmpty(tab.StatsPicture.Children);
            Assert.Empty(tab.StatsPicture.Children.OfType<Image>());
        });

    /// <summary>"325 matches in 30 / days": the pickers go under the big line before it is broken in two.</summary>
    [Theory]
    [InlineData(900)]
    [InlineData(1100)]
    [InlineData(1366)]
    public void TheBigLineIsNeverBroken(double width)
        => WithPage("full", tab =>
        {
            var title = Under<TextBlock>(tab.StatsHeadLead).First();
            title.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            tab.UpdateLayout();
            Assert.True(title.ActualHeight < title.FontSize * 1.8, $"{title.ActualHeight} px tall at {title.FontSize}");
        }, width);

    /// <summary>A civilization with two shared decks shows their cards and never a percentage: a list that
    /// began at five decks left most civilizations with nothing at all.</summary>
    [Fact]
    public void FewDecksShowTheirCardsAndNoPercentage()
        => WithPage("other", tab =>
        {
            var card = Under<Border>(tab.StatsBody).First(b => Equals(b.Tag, "StatsCards"));
            string said = AllText(card);
            Assert.Contains("Chinos", said);
            Assert.DoesNotContain("%", said);
            // The letters of the two cards, not three times "HCA".
            Assert.Contains("EXP", said);
            Assert.Contains("ADM", said);
        });

    /// <summary>After a redraw WPF gives the focus to the table's first cell. It looked chosen.</summary>
    [Fact]
    public void ACellIsNotLitBecauseTheFocusFellOnIt()
        => WithPage("full", tab => Assert.All(Under<MatrixCell>(tab.StatsBody), c => Assert.False(c.Lit)));

    /// <summary>Names stand in for flags when the mod is not on this PC: a row of empty squares says nothing.</summary>
    [Fact]
    public void WithoutTheModsFilesTheNamesAreWritten()
        => WithPage("full", tab =>
        {
            var civ = StatsDemoData.CivStats().Civs.First().Civ;
            Assert.Contains(civ, AllText(tab.StatsBody));
        });

    /// <summary>In a 1v1 nobody has an ally: the switch belongs to team games.</summary>
    [Fact]
    public void RivalsAndAlliesAreOnlyOfferedInTeamGames()
    {
        WithPage("full", tab => Assert.Null(Find<ButtonBase>(tab, "Stats:Side:Mates")));
        WithPage("team", tab =>
        {
            Assert.NotNull(Find<ButtonBase>(tab, "Stats:Side:Mates"));
            Press(tab, "Stats:Side:Mates");
            Assert.NotEmpty(Under<MatrixCell>(tab.StatsBody));
        });
    }

    /// <summary>A row of the maps names the map whole; the figure at the end is never what gets cut.</summary>
    [Fact]
    public void AMapRowCutsTheNameAndNeverTheNumber()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            var row = MultiplayerTab.BuildMonthMapRow(1, new MonthMap("Fertile Crescent, a deliberately very long map name", "KOTH", 1234), 1234);
            var texts = Under<TextBlock>(row).ToList();
            Assert.Equal(TextTrimming.CharacterEllipsis, texts.Single(t => RevealText.PlainTextOf(t).StartsWith("Fertile", StringComparison.Ordinal)).TextTrimming);
            Assert.Equal(TextTrimming.None, texts.Single(t => RevealText.PlainTextOf(t).Contains("234", StringComparison.Ordinal)).TextTrimming);
        });
        Assert.Null(error);
    }
}
