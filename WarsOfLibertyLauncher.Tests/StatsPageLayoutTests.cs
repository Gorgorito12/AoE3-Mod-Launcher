using System.Linq;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The Statistics page as numbers (design 144, docs/design/design_estadisticas_v5).</summary>
public class StatsPageLayoutTests
{
    [Theory]
    [InlineData(900, 12, 0)]
    [InlineData(1599, 12, 0)]
    [InlineData(1600, 16, 0)]
    [InlineData(1900, 16, 1)]
    [InlineData(2400, 16, 2)]
    public void ThePageGrowsInThreeSteps(double width, double gap, int step)
    {
        var layout = StatsPageLayout.For(width);
        Assert.Equal(gap, layout.Gap);
        Assert.Equal(step, layout.Step);
    }

    /// <summary>
    /// THE ONE THAT MATTERS. "Who beats whom" stands beside the balance only where both are legible, and
    /// the balance never gets less than it needs to draw a lane.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheTableIsBesideTheBalanceOnlyWhereItLeavesItRoom()
    {
        Assert.False(StatsPageLayout.For(1100).MatrixBeside);
        Assert.False(StatsPageLayout.For(1280).MatrixBeside);
        Assert.True(StatsPageLayout.For(1366).MatrixBeside);
        Assert.True(StatsPageLayout.For(1920).MatrixBeside);

        foreach (double text in new[] { 1, 1.1, 1.25 })
            for (double width = 800; width <= 3000; width += 10)
            {
                var layout = StatsPageLayout.For(width, text);
                if (!layout.MatrixBeside) continue;
                double left = width - layout.Gap * 3 - layout.MatrixWidth(layout.MatrixMost, text);
                Assert.True(left >= StatsPageLayout.BalanceLeast * text, $"{width} at {text}: {left}");
            }
    }

    /// <summary>A larger text needs the room a narrower window would have.</summary>
    [Fact]
    public void ALargerTextStacksTheCardsSooner()
    {
        Assert.True(StatsPageLayout.For(1100).PairOfCards);
        Assert.False(StatsPageLayout.For(1100, 1.25).PairOfCards);
        Assert.Equal(3, StatsPageLayout.For(1300).CivColumns);
        Assert.Equal(2, StatsPageLayout.For(1300, 1.25).CivColumns);
        Assert.Equal(1, StatsPageLayout.For(800).CivColumns);
        Assert.True(StatsPageLayout.For(1200, 1.25).Narrow);
        Assert.False(StatsPageLayout.For(1200).Narrow);
    }

    /// <summary>Two widths of one step are equal, so dragging the window does not rebuild the page.</summary>
    [Fact]
    public void DraggingTheWindowRebuildsOnlyWhenAStepIsCrossed()
        => Assert.Single(Enumerable.Range(1400, 190).Select(w => StatsPageLayout.For(w)).Distinct());

    // ---------------------------------------------------------------- the panels

    [Theory]
    [InlineData(5, 500, 2, 246.5)]   // two in a line, sharing it
    [InlineData(1, 500, 1, 250)]     // alone: never wider than the most
    [InlineData(9, 100, 1, 100)]     // narrower than the least: still one
    [InlineData(0, 500, 0, 0)]
    public void TheStandoutsShareTheirLine(int left, double width, int perLine, double each)
        => Assert.Equal((perLine, each), StatsTilesPanel.Fit(left, width, 176, 250, 7));

    [Fact]
    public void ThePickersGoUnderTheTextBeforeTheySqueezeIt()
    {
        Assert.Equal((880, false), StatsHeadPanel.Fit(1200, 300));
        Assert.Equal((600, true), StatsHeadPanel.Fit(600, 300));
        Assert.Equal((280, false), StatsHeadPanel.Fit(600, 300, least: 280));
        Assert.Equal((600, false), StatsHeadPanel.Fit(600, 0));
    }
}
