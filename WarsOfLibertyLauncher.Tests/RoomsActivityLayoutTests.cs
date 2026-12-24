using System;
using System.Linq;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// How the Rooms page shares its left column (designs 57b and 61): first the rooms — at least four
/// rows, all of them when fewer, or the empty notice — then the community block, ANCHORED AT THE
/// BOTTOM: about a third of the column when it fits, shrunk toward its minimum when it does not,
/// folded to its header line when even that does not, and the cards OVER the page only while the
/// player peeks at them. The rooms row is always the star — the block is always at the bottom.
///
/// <para>What these replace: 60 put the block straight under a list that shrank to its notice, so
/// on a big screen everything bunched up at the top over a huge gap; and on a laptop its two-line
/// data strip left the rooms a single row.</para>
/// </summary>
public class RoomsActivityLayoutTests
{
    // 57a's laptop: a compact row is 54 + 6, the card's chrome (title, column headings, padding)
    // about 70.
    private const double Chrome = 70;
    private const double Row = 54;
    private const double Gap = RoomsActivityLayout.Gap;
    private static readonly double Four = RoomsActivityLayout.RoomsMinHeight(Chrome, 8, Row);
    private static readonly ActivitySizes Reference = ActivitySizes.Reference;

    /// <summary>Four rows, or all of them when there are fewer — and never more than four.</summary>
    [Theory]
    [InlineData(0, 70)]
    [InlineData(1, 70 + 60)]
    [InlineData(3, 70 + 3 * 60)]
    [InlineData(4, 70 + 4 * 60)]
    [InlineData(9, 70 + 4 * 60)]
    public void TheRoomsKeepFourRowsOrAllOfThemWhenFewer(int rows, double expected)
        => Assert.Equal(expected, RoomsActivityLayout.RoomsMinHeight(Chrome, rows, Row));

    /// <summary>
    /// With no gap given, the plan uses the tab's narrow G (<see cref="PageSpacing"/>); 61's 10 gave
    /// way to the maintainer's one-gap rule.
    /// </summary>
    /// <summary>
    /// THE ONE THAT MATTERS for the storm the two-account rig found on its first match (one
    /// community match, an empty ladder, a 125 % screen): the cards were measured at 75, laid out
    /// at 75.2, measured again at 74, laid out at 73.6, measured at 75... a thousand times a second
    /// on every launcher. A measurement that moves only with rounding keeps the value in use.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_RoundingNeverMovesAMeasurementThatIsInUse()
    {
        var kept = RoomsActivityLayout.Settle(null, 75);
        Assert.Equal(75, kept);
        // The exact cycle measured live: 75 -> 74 -> 75 -> ...
        for (var i = 0; i < 10; i++)
        {
            kept = RoomsActivityLayout.Settle(kept, i % 2 == 0 ? 74 : 75);
            Assert.Equal(75, kept);
        }
        Assert.Equal(75, RoomsActivityLayout.Settle(75, 73.6));
        Assert.Equal(75, RoomsActivityLayout.Settle(75, 77));
    }

    [Theory]
    [InlineData(75, 140)]   // a second match row, a larger text size
    [InlineData(186, 75)]   // the first real measurement replacing the design's estimate
    [InlineData(75, 72.9)]
    public void ARealChangeIsTakenAtOnce(double current, double measured)
        => Assert.Equal(measured, RoomsActivityLayout.Settle(current, measured));

    [Fact]
    public void TheDefaultGapIsTheNarrowPageGap() => Assert.Equal(PageSpacing.Narrow, RoomsActivityLayout.Gap);

    /// <summary>
    /// THE ONE THAT MATTERS for the maintainer's "the limit should be the 5th best player": the cards
    /// are their height — the Ranking card with five rows — on a laptop column AND on a tall one. A
    /// tall column gives the rest to the rooms, never a band of nothing under the fifth player.
    /// </summary>
    [Theory]
    [InlineData(682)]
    [InlineData(900)]
    [InlineData(1274)]
    [InlineData(2000)]
    public void THE_ONE_THAT_MATTERS_TheCardsEndAtTheFifthPlayerOnAnyColumn(double column)
    {
        var plan = RoomsActivityLayout.Plan(column, Four, hasActivity: true, choice: null);
        Assert.Equal(RoomsActivityMode.Fixed, plan.Mode);
        Assert.Equal(Reference.MinCards, plan.CardsHeight);

        var empty = RoomsActivityLayout.Plan(column, 130, hasActivity: true, choice: null);
        Assert.Equal(Reference.MinCards, empty.CardsHeight);
    }

    /// <summary>The measured height decides, and one pixel short of it the block folds.</summary>
    [Fact]
    public void OnePixelShortOfTheCardsHeightFolds()
    {
        var sizes = new ActivitySizes(62, 150, 50);
        var roomsMin = 640.0;
        var exact = roomsMin + Gap + sizes.Chrome + sizes.MinCards;
        var plan = RoomsActivityLayout.Plan(exact, roomsMin, true, null, sizes);
        Assert.Equal(RoomsActivityMode.Fixed, plan.Mode);
        Assert.Equal(150, plan.CardsHeight);

        var tight = RoomsActivityLayout.Plan(exact - 1, roomsMin, true, null, sizes);
        Assert.Equal(RoomsActivityMode.Folded, tight.Mode);
        Assert.Equal(0, tight.CardsHeight);
    }

    /// <summary>
    /// On a short laptop column with eight rooms the block folds: the rooms come first, and their
    /// four rows plus the folded header line fit.
    /// </summary>
    [Fact]
    public void OnAShortLaptopColumnTheRoomsKeepFourRowsAndTheBlockFolds()
    {
        var column = 520.0;
        var plan = RoomsActivityLayout.Plan(column, Four, hasActivity: true, choice: null);
        Assert.Equal(RoomsActivityMode.Folded, plan.Mode);
        Assert.True(Four + Gap + RoomsActivityLayout.FoldedHeight <= column);
    }

    /// <summary>The block's MEASURED minimum decides, not the reference: a taller minimum folds the same column.</summary>
    [Fact]
    public void TheMeasuredMinimumDecides()
    {
        var column = Four + Gap + Reference.Chrome + Reference.MinCards;
        Assert.Equal(RoomsActivityMode.Fixed, RoomsActivityLayout.Plan(column, Four, true, null, Reference).Mode);
        Assert.Equal(RoomsActivityMode.Folded,
            RoomsActivityLayout.Plan(column, Four, true, null, Reference with { MinCards = Reference.MinCards + 40 }).Mode);
    }

    /// <summary>An explicit "Hide" is obeyed however much room there is.</summary>
    [Fact]
    public void AnExplicitHideIsObeyed()
    {
        var plan = RoomsActivityLayout.Plan(2000, Four, true, choice: false);
        Assert.Equal(RoomsActivityMode.Folded, plan.Mode);
        Assert.Equal(0, plan.CardsHeight);
    }

    /// <summary>
    /// THE ONE THAT MATTERS for the rooms: a saved "Show" never lays the cards over them. It used
    /// to, on every start of a launcher too small to hold both, and a player with three rooms open
    /// saw one: the cards covered the others and no scroll could reach them.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ASavedShowNeverCoversTheRooms()
    {
        for (var column = 200.0; column <= 1400; column += 10)
            Assert.NotEqual(RoomsActivityMode.Overlay, RoomsActivityLayout.Plan(column, Four, true, choice: true).Mode);

        Assert.Equal(RoomsActivityMode.Folded, RoomsActivityLayout.Plan(520, Four, true, choice: true).Mode);
        Assert.Equal(RoomsActivityMode.Fixed, RoomsActivityLayout.Plan(1200, Four, true, choice: true).Mode);
    }

    /// <summary>
    /// THE ONE THAT MATTERS for "Show": pressed where the cards do not fit, it always opens them —
    /// whatever the column, the rooms in it (an empty list used to refuse them, so the link did
    /// nothing) or the choice saved before.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public void THE_ONE_THAT_MATTERS_ThePeekAlwaysOpens(bool? choice)
    {
        for (var column = 0.0; column <= 1400; column += 10)
        {
            var plan = RoomsActivityLayout.Plan(column, 130, true, choice, peek: true);
            Assert.Equal(RoomsActivityMode.Overlay, plan.Mode);
            Assert.InRange(plan.CardsHeight, RoomsActivityLayout.PeekFloor, Reference.MinCards);
        }
    }

    /// <summary>
    /// The peek ends at the fifth player where the page has the height, and otherwise takes what is
    /// above the folded block — the quick match card's height included — and not a pixel more.
    /// </summary>
    [Fact]
    public void ThePeekTakesTheCardsHeightOrWhatThePageHas()
    {
        var whole = Reference.MinCards + RoomsActivityLayout.OverlayChrome + Gap + Reference.Folded;
        double Peek(double column, double above = 0, ActivitySizes? sizes = null)
            => RoomsActivityLayout.Plan(column, Four, true, null, sizes, peek: true, aboveRooms: above).CardsHeight;

        Assert.Equal(Reference.MinCards, Peek(whole));
        Assert.Equal(Reference.MinCards, Peek(whole + 500));
        Assert.Equal(Reference.MinCards - 20, Peek(whole - 20));
        Assert.Equal(Reference.MinCards, Peek(whole - 20, above: 84));
        // A folded block that measures taller leaves less for the cards above it.
        Assert.Equal(Reference.MinCards - 30, Peek(whole, sizes: Reference with { Folded = Reference.Folded + 30 }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public void NothingToShow_NoBlock(bool? choice)
        => Assert.Equal(RoomsActivityMode.None,
            RoomsActivityLayout.Plan(1000, Four, hasActivity: false, choice).Mode);

    /// <summary>
    /// Before the first layout the column has no height. That must not read as "too short" and
    /// fold a block the player never hid.
    /// </summary>
    [Fact]
    public void BeforeLayout_ADefaultChoiceDoesNotFold()
    {
        Assert.Equal(RoomsActivityMode.Fixed, RoomsActivityLayout.Plan(0, Four, true, null).Mode);
        Assert.Equal(RoomsActivityMode.Folded, RoomsActivityLayout.Plan(0, Four, true, false).Mode);
    }

    /// <summary>A measurement is only taken when it is one; anything else is the reference.</summary>
    [Fact]
    public void ANonsenseMeasurementFallsBackToTheReference()
    {
        var nonsense = new ActivitySizes(double.NaN, 0, -3);
        Assert.Equal(RoomsActivityLayout.Plan(1274, 130, true, null),
            RoomsActivityLayout.Plan(1274, 130, true, null, nonsense));
    }

    // ---- 61's page-following sizes ----

    /// <summary>
    /// Before anything is measured the cards' height is the Ranking card's five rows at the page's
    /// row height — the fifth player is the limit — never below the laptop's 186.
    /// </summary>
    [Theory]
    [InlineData(1300, 1.0)]
    [InlineData(2560, 1.0)]
    [InlineData(2560, 1.25)]
    public void TheEstimateIsTheRankingsFiveRows(double width, double text)
    {
        var f = RoomsActivityLayout.Fluid(width, text);
        var five = RoomsActivityLayout.RankingCardChrome + 5 * f.RankRowHeight + 4 * RoomsActivityLayout.RankRowSpacing;
        Assert.Equal(Math.Max(RoomsActivityLayout.MinCardsHeight, Math.Ceiling(five)), RoomsActivityLayout.EstimateMinCards(f));
    }

    /// <summary>On 61a's laptop frame every size sits at its minimum: 6 px over a match, 26-px ranks; the bars' minimum is 44.</summary>
    [Fact]
    public void OnALaptopEverySizeIsItsMinimum()
    {
        var f = RoomsActivityLayout.Fluid(1300);
        Assert.Equal(14, f.TitleSize);
        Assert.Equal(10, f.FactLabelSize);
        Assert.Equal(12.5, f.FactValueSize);
        Assert.Equal(44, f.PeakBarsMin);
        Assert.Equal(6, f.MatchRowPadding);
        Assert.Equal(26, f.RankRowHeight);
        Assert.Equal(20, f.RankAvatarSize);
    }

    /// <summary>On 61b's big frame they have grown, but never past their maximums.</summary>
    [Fact]
    public void OnABigScreenTheSizesGrowAndStopAtTheirMaximums()
    {
        var f = RoomsActivityLayout.Fluid(2560);
        Assert.Equal(16, f.TitleSize);        // .62 · 25.6 = 15.9 → 16
        Assert.Equal(9, f.MatchRowPadding);   // .35 · 25.6 = 8.96 → 9
        Assert.Equal(35, f.RankRowHeight);    // 1.35 · 25.6 = 34.6 → 35
        Assert.Equal(26, f.RankAvatarSize);   // 1.0 · 25.6 → 26
        Assert.Equal(44, f.PeakBarsMin);      // fixed: the bars fill the card, the fifth player sets its height

        var huge = RoomsActivityLayout.Fluid(10000);
        Assert.Equal(17, huge.TitleSize);
        Assert.Equal(9, huge.MatchRowPadding);
        Assert.Equal(40, huge.RankRowHeight);
        Assert.Equal(28, huge.RankAvatarSize);
        Assert.Equal(44, huge.PeakBarsMin);
    }

    /// <summary>
    /// The ranking card's face (back beside the badge, at the maintainer's request) never makes a
    /// row taller: at every page width it stays at least 6 px under the row, so the card's
    /// five-row height — the block's height — is exactly what it was without it.
    /// </summary>
    [Fact]
    public void TheRankingFaceAlwaysFitsInsideItsRow()
    {
        for (var width = 0; width <= 4000; width += 10)
        {
            var f = RoomsActivityLayout.Fluid(width);
            Assert.InRange(f.RankAvatarSize, 20, 28);
            Assert.True(f.RankAvatarSize <= f.RankRowHeight - 6,
                $"at {width} px the face is {f.RankAvatarSize} in a {f.RankRowHeight}-px row");
        }
    }

    /// <summary>The type follows the launcher's text size; the heights are minimums and do not.</summary>
    [Fact]
    public void TheTypeFollowsTheTextSize()
    {
        var f = RoomsActivityLayout.Fluid(1300, 1.2);
        Assert.Equal(17, f.TitleSize);          // 14 · 1.2 = 16.8 → 17
        Assert.Equal(15, f.FactValueSize);      // 12.5 · 1.2
        Assert.Equal(6, f.MatchRowPadding);
        Assert.Equal(RoomsActivityLayout.Fluid(0), RoomsActivityLayout.Fluid(double.NaN));
    }

    // ---- the chat column (57) ----

    /// <summary>280 below 1600 px of page width, 320 from there, the 44-px rail when folded.</summary>
    [Theory]
    [InlineData(0, false, 280)]
    [InlineData(1366, false, 280)]
    [InlineData(1599.5, false, 280)]
    [InlineData(1600, false, 320)]
    [InlineData(2560, false, 320)]
    [InlineData(1366, true, 44)]
    [InlineData(2560, true, 44)]
    public void TheChatIs280Or320OrTheRail(double page, bool folded, double expected)
        => Assert.Equal(expected, RoomsActivityLayout.ChatWidth(page, folded));

    // ---- FitStackPanel ----

    /// <summary>
    /// THE ONE THAT MATTERS for the cards: a list never shows a row cut in half. A row that does
    /// not fit WHOLE is not shown at all.
    /// </summary>
    [Fact]
    public void AListShowsOnlyRowsThatFitWhole()
    {
        double[] rows = { 50, 50, 50, 50 };
        Assert.Equal(3, FitStackPanel.CountThatFit(rows, spacing: 0, available: 175));
        Assert.Equal(2, FitStackPanel.CountThatFit(rows, spacing: 10, available: 165));
        Assert.Equal(4, FitStackPanel.CountThatFit(rows, spacing: 2, available: 206));
    }

    [Fact]
    public void LayoutRoundingDoesNotCostAnExactFit()
        => Assert.Equal(2, FitStackPanel.CountThatFit(new double[] { 50, 50 }, 0, 99.8));

    [Fact]
    public void ACollapsedChildIsSkippedAndNeverCounted()
        => Assert.Equal(2, FitStackPanel.CountThatFit(new double[] { 50, -1, 50 }, 10, 110));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void NoRoomShowsNothing(double available)
        => Assert.Equal(0, FitStackPanel.CountThatFit(new double[] { 10 }, 0, available));

    /// <summary>
    /// A row that does not fit is laid out at the PANEL's width, never at its own.
    ///
    /// <para>A 0x0 arrange slot is not "no layout" in WPF: <c>ArrangeCore</c> never lays an
    /// element out smaller than its DesiredSize, it inflates the slot and clips. So a hidden row
    /// was laid out at its CONTENT's width — and the community card's match rows change their own
    /// content from that width (<c>InlineFlagFit</c>, on SizeChanged). That pair never settled:
    /// the v1.0.15 Rooms-page storm. At the panel's width a hidden row is laid out exactly like a
    /// shown one, and nothing it contains can move its own size.</para>
    /// </summary>
    [Fact]
    public void ARowThatDoesNotFitIsLaidOutAtThePanelsWidth()
    {
        var error = StaTestThread.Run(() =>
        {
            var panel = new FitStackPanel();
            foreach (var width in new[] { 50.0, 80.0, 120.0 })
                panel.Children.Add(new System.Windows.Controls.Border
                {
                    Child = new System.Windows.Controls.Border { Width = width, Height = 20 },
                });
            panel.Measure(new System.Windows.Size(300, 30));
            panel.Arrange(new System.Windows.Rect(0, 0, 300, 30));
            panel.UpdateLayout();

            Assert.Equal(1, panel.VisibleCount);
            var rows = panel.Children.OfType<System.Windows.FrameworkElement>().ToList();
            Assert.Equal(300, rows[0].ActualWidth, 1);
            foreach (var hidden in rows.Skip(1))
            {
                // Drawn nowhere and hit by nothing...
                Assert.Equal(0, System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(hidden).Height);
                // ...but as wide as a shown row, not as wide as its own content (80, 120).
                Assert.Equal(300, hidden.ActualWidth, 1);
            }
        }, TimeSpan.FromSeconds(30));
        Assert.Null(error);
    }
}
