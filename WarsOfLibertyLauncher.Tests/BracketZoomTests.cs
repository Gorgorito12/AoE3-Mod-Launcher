using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The bracket's zoom: a small draw fills the panel by itself, a big one still opens at
/// 100 % and scrolls.</summary>
public class BracketZoomTests
{
    [Fact]
    public void THE_ONE_THAT_MATTERS_ASmallDrawFitsItselfButNeverBecomesAPoster()
    {
        // A 4-player draw with its champion: 752 x 200 in a 1500 x 700 panel would fit at ~190 %.
        Assert.Equal(BracketZoom.AutoMax, BracketZoom.Auto(752, 200, 1500, 700));
        // In a narrower panel it fits below the cap.
        Assert.Equal(129, BracketZoom.Auto(752, 200, 1000, 700));
    }

    [Fact]
    public void ABigDrawStillOpensAt100()
    {
        // 32 places: far wider and taller than the panel. Fitting would shrink every name.
        Assert.Equal(100, BracketZoom.Auto(1600, 1900, 1200, 600));
    }

    [Fact]
    public void AnUnknownSizeOpensAt100()
    {
        Assert.Equal(100, BracketZoom.Auto(0, 0, 1200, 600));
        Assert.Equal(100, BracketZoom.Auto(752, 200, 0, 0));
        Assert.Null(BracketZoom.FitPercent(752, 200, 10, 10));
    }

    [Fact]
    public void FitGoesTheWholeRange()
    {
        Assert.Equal(BracketZoom.Max, BracketZoom.Fit(300, 100, 4000, 2000));
        Assert.Equal(BracketZoom.Min, BracketZoom.Fit(5000, 5000, 1000, 600));
        Assert.Equal(77, BracketZoom.Fit(1000, 400, 800, 600));
    }

    /// <summary>− and + go by ten, and land on round figures from wherever the fit left it.</summary>
    [Theory]
    [InlineData(100, 1, 110)]
    [InlineData(110, 1, 120)]
    [InlineData(100, -1, 90)]
    [InlineData(129, 1, 130)]
    [InlineData(129, -1, 120)]
    [InlineData(121, 1, 130)]
    [InlineData(300, 1, 300)]
    [InlineData(25, -1, 25)]
    [InlineData(25, 1, 30)]
    [InlineData(295, 1, 300)]
    [InlineData(30, -1, 25)]
    public void THE_ONE_THAT_MATTERS_AStepIsTheNextMultipleOfTen(double from, int direction, double expected) =>
        Assert.Equal(expected, BracketZoom.Step(from, direction));

    [Theory]
    [InlineData(10, 25)]
    [InlineData(25, 25)]
    [InlineData(140, 140)]
    [InlineData(300, 300)]
    [InlineData(460, 300)]
    [InlineData(double.NaN, 100)]
    public void TheManualRangeIs25To300(double asked, double expected) =>
        Assert.Equal(expected, BracketZoom.Clamp(asked));

    /// <summary>The zoom typed by hand: with or without the sign, kept in the range, and anything
    /// that is not a number leaves the zoom alone.</summary>
    [Theory]
    [InlineData("85", 85.0)]
    [InlineData(" 85 % ", 85.0)]
    [InlineData("87,6", 88.0)]
    [InlineData("87.4%", 87.0)]
    [InlineData("5", 25.0)]
    [InlineData("999", 300.0)]
    [InlineData("", null)]
    [InlineData("%", null)]
    [InlineData("-50", null)]
    [InlineData("grande", null)]
    public void ATypedZoomIsReadOrIgnored(string? typed, double? expected) =>
        Assert.Equal(expected, BracketZoom.Parse(typed));

    /// <summary>A mouse sends whole notches; a touchpad many small pieces, which add up to one.</summary>
    [Fact]
    public void TheWheelCountsWholeNotches()
    {
        Assert.Equal((1, 0), BracketZoom.Wheel(0, 120));
        Assert.Equal((-2, 0), BracketZoom.Wheel(0, -240));
        Assert.Equal((0, 90), BracketZoom.Wheel(60, 30));
        Assert.Equal((1, 0), BracketZoom.Wheel(90, 30));
        // Turning back answers at once instead of first undoing the remainder.
        Assert.Equal((-1, 0), BracketZoom.Wheel(90, -120));
    }

    /// <summary>The same point of the sheet stays under the pointer.</summary>
    [Fact]
    public void ZoomingKeepsThePointUnderThePointer()
    {
        // 400 px into the sheet, drawn at 100 px of the viewport.
        var offset = BracketZoom.OffsetFor(400, 150, 100);
        Assert.Equal(100, 400 * 1.5 - offset);
        Assert.Equal(0, BracketZoom.OffsetFor(50, 100, 100));   // never past the edge
    }
}
