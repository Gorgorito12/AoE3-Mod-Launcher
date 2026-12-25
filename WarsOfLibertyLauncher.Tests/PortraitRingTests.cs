using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The ring of a profile's portrait (design 153, ring 5).</summary>
[Collection("wpf-and-language")]
public class PortraitRingTests
{
    [Fact]
    public void EveryRankHasItsOwnColours_AndNoRankIsGrey()
    {
        var all = Enum.GetValues<RankAge>().Select(a => PortraitRing.Of(a)).ToList();
        Assert.Equal(all.Count, all.Select(t => t.Glow).Distinct().Count());
        Assert.DoesNotContain(PortraitRing.Of(null).Glow, all.Select(t => t.Glow));
        Assert.All(all, t => Assert.Equal(5, t.Frame.Length));
    }

    /// <summary>White from nothing at three quarters of the turn to its brightest at 88 % and back, and no
    /// seam where the turn closes.</summary>
    [Fact]
    public void TheGlintFadesAtBothEnds()
    {
        var picture = PortraitRing.Glint(200);
        double At(double turn)
        {
            double angle = turn * 2 * Math.PI;
            var pixel = new byte[4];
            picture.CopyPixels(new Int32Rect((int)(100 + 90 * Math.Sin(angle)), (int)(100 - 90 * Math.Cos(angle)), 1, 1), pixel, 4, 0);
            return pixel[3] / 255.0;
        }
        Assert.Equal(0, At(.3), 2);
        Assert.InRange(At(.88), .66, .74);
        Assert.InRange(At(.995), 0, .05);
        Assert.InRange(At(.005), 0, .02);
    }

    /// <summary>
    /// THE ONE THAT MATTERS. A clock that is only detached goes on ticking at sixty frames a second until the
    /// collector comes: once the ring is gone from the window, its clock is stopped.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheClockStopsWithTheRing()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var ring = new PortraitRing(112, RankAge.Sovereign, new Ellipse { Width = 50, Height = 50 });
            Assert.Null(ring.LiveClock);
            ring.Start();
            var clock = ring.LiveClock!;
            Assert.Equal(RankBadge.FrameRate, Timeline.GetDesiredFrameRate(clock.Timeline));
            ring.Start();
            Assert.Same(clock, ring.LiveClock);
            RankBadgeClockTests.Tick();
            Assert.Equal(ClockState.Active, clock.CurrentState);
            ring.Stop();
            RankBadgeClockTests.Tick();
            Assert.Null(ring.LiveClock);
            Assert.Equal(ClockState.Stopped, clock.CurrentState);
        });
        Assert.Null(error);
    }
}
