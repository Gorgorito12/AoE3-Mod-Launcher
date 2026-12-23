using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The rank badge is built in code, so nothing about it is checked at compile time: a brush key
/// that does not resolve throws at BUILD time — and it is only built once a ranking, a room or a
/// roster is on screen. These build every age at every size the three screens use.
/// </summary>
// Serialised with the other WPF tests: RankBadge.AnimationsOverride is a STATIC, and tests
// that set it true and false in parallel read each other's value.
[Collection("wpf-and-language")]
public class RankBadgeTests
{
    [Theory]
    [InlineData(RankAge.Nomad)]
    [InlineData(RankAge.Discovery)]
    [InlineData(RankAge.Colonial)]
    [InlineData(RankAge.Fortress)]
    [InlineData(RankAge.Industrial)]
    [InlineData(RankAge.Imperial)]
    [InlineData(RankAge.Sovereign)]
    public void EveryAgeBuildsAtEverySizeTheScreensUse(RankAge age)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            foreach (var size in new[] { 17.0, 24.0, 28.0 })
            {
                var badge = RankBadge.Build(age, RankAges.IsPlaced(age) ? "14" : null, size, "user-1", "tip");
                badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                badge.Arrange(new Rect(badge.DesiredSize));

                // It takes exactly its nominal room: a crown paints PAST the box, it does not grow it.
                Assert.Equal(size, badge.DesiredSize.Width, 1);
                Assert.Equal(age, badge.Tag);
            }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Every age finds its own picture, and the picture's SHIELD sits on the middle of the box
    /// whatever its crown or chimneys add above it. That is what keeps the shields of a column level.
    /// </summary>
    [Fact]
    public void EveryAgeDrawsItsOwnPictureCentredOnItsShield()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            foreach (var age in System.Enum.GetValues<RankAge>())
            {
                var art = RankBadgeArt.Of(age);
                // The table's size is the file's: a picture replaced by one of another size would
                // otherwise be drawn off its centre.
                var file = System.Windows.Media.Imaging.BitmapDecoder.Create(
                    new System.Uri("pack://application:,,,/Aoe3ModLauncher;component/Assets/Badges/" + art.File),
                    System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                Assert.Equal((art.Width, art.Height), (file.PixelWidth, file.PixelHeight));

                var badge = (FrameworkElement)RankBadge.Build(age, null, 48, "user-1", animated: false);
                var picture = Assert.Single(Layers(badge, RankBadge.Layer.Art).OfType<Image>());
                var k = 48 / RankBadgeArt.WidthUnits;
                Assert.Equal(art.Width * k, picture.Width, 3);
                Assert.Equal(badge.Width / 2, Canvas.GetLeft(picture) + art.ShieldX * k, 3);
                Assert.Equal(badge.Height / 2, Canvas.GetTop(picture) + art.ShieldY * k, 3);
            }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The bitmaps are shared: a list of a hundred badges decodes each picture once.
    /// </summary>
    [Fact]
    public void TwoBadgesOfTheSameAgeAndSizeShareTheirPicture()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            ImageSource Source(string player) => Layers(RankBadge.Build(RankAge.Imperial, "3", 20, player), RankBadge.Layer.Art)
                .OfType<Image>().Single().Source;
            Assert.Same(Source("user-1"), Source("user-2"));
            Assert.True(Source("user-1").IsFrozen);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The crown and the rays reach past the shield on the higher ages, so nothing may clip the badge.
    /// </summary>
    [Fact]
    public void NothingClipsTheBadge()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var badge = RankBadge.Build(RankAge.Sovereign, "1", 28, "user-1");
            badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            badge.Arrange(new Rect(badge.DesiredSize));
            badge.UpdateLayout();
            foreach (var e in All(badge).Prepend(badge))
            {
                Assert.False(e.ClipToBounds);
                Assert.Null(e.Clip);
                // Null = the layout did not clip it either.
                Assert.Null(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(e));
            }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The number never drops under the size it can be read at. The design's own scale would write
    /// a two-digit place at 5 px on the ranking's badge.
    /// </summary>
    [Theory]
    [InlineData("1", 48, 15.5)]
    [InlineData("23", 48, 13)]
    [InlineData("128", 48, 9.5)]
    [InlineData("23", 20, 7)]
    [InlineData("128", 20, 7)]
    public void TheNumberIsTheDesignsSizeAndNeverTooSmallToRead(string numeral, double width, double expected)
        => Assert.Equal(expected, RankBadgeArt.NumeralSize(numeral, width));

    /// <summary>
    /// The numeral is monospaced (aligned figures), never Georgia/Cambria — the ranking's old
    /// position column used the display serif, whose old-style figures dance in height.
    /// </summary>
    [Fact]
    public void TheNumeralIsMonospaced()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var mono = (FontFamily)Application.Current.FindResource("MonoFont");
            var badge = (Panel)RankBadge.Build(RankAge.Industrial, "4", 24, "user-1");
            var numerals = badge.Children.OfType<TextBlock>().ToList();
            Assert.NotEmpty(numerals);
            Assert.All(numerals, t => Assert.Same(mono, t.FontFamily));
            Assert.All(numerals, t => Assert.Equal("4", t.Text));
        });
        Assert.Null(error);
    }

    /// <summary>Nomad and Discovery carry no light: the picture and nothing else, but Discovery's
    /// mark, the "I" of the rank guide (no badge carries a place any more, 2026-12-22).</summary>
    [Theory]
    [InlineData(RankAge.Nomad)]
    [InlineData(RankAge.Discovery)]
    public void TheTwoUnplacedAgesAreThePictureAlone(RankAge age)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = true;
            try
            {
                var shown = new ShownBadge(BadgeKind.Solo, age, 0, null, 0);
                var badge = RankBadge.BuildFor(shown, 48, "user-1");
                var marks = All(badge).OfType<TextBlock>().ToList();
                if (RankGuideCard.NumeralOf(age) is { } mark) Assert.All(marks, t => Assert.Equal(mark, t.Text));
                Assert.Equal(age == RankAge.Nomad, marks.Count == 0);
                Assert.Equal(RankBadge.Layer.Art, Assert.Single(All(badge).Where(e => e.Tag is RankBadge.Layer l
                    && l is not (RankBadge.Layer.NumeralShadow or RankBadge.Layer.NumeralGlow or RankBadge.Layer.Numeral))).Tag);
                Assert.Equal(0, RankBadge.AnimationCount(badge));
            }
            finally { RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The light is built but does not run until the badge is on screen — a page being built,
    /// or a test, must not start forty clocks nobody can see. Start/Stop are idempotent.
    /// </summary>
    [Fact]
    public void TheLightRunsOnlyWhileShown()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = true;
            try
            {
                var badge = RankBadge.Build(RankAge.Sovereign, "1", 28, "user-1");
                Assert.True(RankBadge.AnimationCount(badge) > 0);
                Assert.False(RankBadge.IsRunning(badge));

                RankBadge.Start(badge);
                RankBadge.Start(badge);
                Assert.True(RankBadge.IsRunning(badge));
                RankBadge.Stop(badge);
                Assert.False(RankBadge.IsRunning(badge));
            }
            finally { RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// With Windows' animations switched off the badge keeps its colours and stays still: no
    /// light layers at all, exactly the static badge.
    /// </summary>
    [Theory]
    [InlineData(RankAge.Colonial)]
    [InlineData(RankAge.Industrial)]
    [InlineData(RankAge.Sovereign)]
    public void WithAnimationsOffTheBadgeIsStill(RankAge age)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = false;
            try
            {
                var still = (Panel)RankBadge.Build(age, "3", 24, "user-1");
                Assert.Equal(0, RankBadge.AnimationCount(still));
                Assert.Equal(RankBadge.Layer.Art, Assert.Single(All(still).OfType<Image>()).Tag);
                Assert.Empty(All(still).OfType<Shape>());
            }
            finally { RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    /// <summary>The whole tree under a badge.</summary>
    private static IEnumerable<FrameworkElement> All(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<FrameworkElement>())
        {
            yield return child;
            foreach (var d in All(child)) yield return d;
        }
    }

    private static IEnumerable<FrameworkElement> Layers(DependencyObject badge, RankBadge.Layer layer)
        => All(badge).Where(e => e.Tag is RankBadge.Layer l && l == layer);
}
