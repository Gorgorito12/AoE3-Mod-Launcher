using System.Linq;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The profile window as numbers (designs 140 and 153).</summary>
public class ProfileLayoutTests
{
    [Theory]
    [InlineData(1100, 760, true, 244, 112, 104)]
    [InlineData(1200, 912, true, 244, 112, 104)]
    [InlineData(1200, 912, false, 132, 62, 56)]
    [InlineData(780, 900, true, 206, 84, 72)]
    [InlineData(1200, 560, true, 132, 62, 56)]
    public void TheHeaderIsTallOnlyWhereItLeavesThePageRoom(double width, double height, bool overview,
        double hero, double portrait, double badge)
    {
        var sizes = ProfileLayout.Hero(ProfileLayout.For(width, height, overview));
        Assert.Equal((hero, portrait, badge), (sizes.Height, sizes.Portrait, sizes.Badge));
        Assert.True(sizes.Height < height / 2);
    }

    [Fact]
    public void LargerTextGivesUpTheSecondColumnSooner()
    {
        Assert.False(ProfileLayout.For(1100, 912, true).OneColumn);
        Assert.True(ProfileLayout.For(1100, 912, true, text: 1.25).OneColumn);
    }

    /// <summary>
    /// THE ONE THAT MATTERS. The left column holds the ELO card's four cells and the matches' six columns:
    /// it never gets less than the 560 they need while there are two.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheLeftColumnIsNeverSqueezed()
    {
        foreach (double text in new[] { 1, 1.1, 1.25 })
            for (double width = ProfileLayout.MinWidth; width <= 2600; width += 10)
            {
                var shape = ProfileLayout.For(width, 912, true, text);
                if (shape.OneColumn) continue;
                double left = ProfileLayout.Content(width, shape) - ProfileLayout.Gap(shape) - ProfileLayout.RightColumn(shape);
                Assert.True(left >= 560, $"{left} at {width} and {text}");
            }
    }

    [Theory]
    [InlineData(1152, 6)]
    [InlineData(740, 4)]
    [InlineData(300, 2)]
    [InlineData(1872, 8)]
    public void MedalsPerRow(double content, int columns) => Assert.Equal(columns, ProfileLayout.MedalColumns(content));

    /// <summary>The window it opens in names the civilizations beside their flags; the smallest one, and that
    /// same window with larger text, do not.</summary>
    [Fact]
    public void TheHistoryNamesTheCivilizationsWhereThereIsRoom()
    {
        static double Content(double width) => ProfileLayout.Content(width, ProfileLayout.For(width, ProfileLayout.Height, overview: false));
        Assert.True(ProfileLayout.HistoryWide(Content(ProfileLayout.Width)));
        Assert.False(ProfileLayout.HistoryWide(Content(ProfileLayout.MinWidth)));
        Assert.False(ProfileLayout.HistoryWide(Content(ProfileLayout.Width), text: 1.25));
    }

    [Theory]
    [InlineData(1920, 1040, 1100, 760)]
    [InlineData(1366, 728, 1100, 704)]
    [InlineData(1024, 600, 1000, 576)]
    public void TheWindowOpensInsideTheScreen(double screenW, double screenH, double width, double height)
        => Assert.Equal((width, height), ProfileLayout.Opening(screenW, screenH));
}
