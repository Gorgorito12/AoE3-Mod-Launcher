using System;
using System.Linq;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Pins <see cref="RankBadgeTiming"/>: the light of a rank badge. None of this can be seen in a
/// build or a screenshot — a flash that fires a beat early, or two badges glittering in step,
/// look perfectly fine in a still.
/// </summary>
public class RankBadgeTimingTests
{
    /// <summary>
    /// The still glow behind a Ranking row's badge rises with the age, and Imperial and Sovereign
    /// shine the most: a glow and a blur above every lower age's, and the only embers lit
    /// (the maintainer, 2026-12-22).
    /// </summary>
    [Fact]
    public void TheTopOfTheLadderShinesTheMost()
    {
        var ages = Enum.GetValues<RankAge>();
        for (var i = 1; i < ages.Length; i++)
        {
            var (lower, higher) = (RankBadgeTiming.HaloOf(ages[i - 1]), RankBadgeTiming.HaloOf(ages[i]));
            Assert.True(higher.Opacity >= lower.Opacity, $"{ages[i]} glows less than {ages[i - 1]}");
            Assert.True(higher.Blur >= lower.Blur, $"{ages[i]} glows narrower than {ages[i - 1]}");
        }
        foreach (var top in new[] { RankAge.Imperial, RankAge.Sovereign })
        {
            var halo = RankBadgeTiming.HaloOf(top);
            Assert.True(halo.Heat > 0);
            foreach (var age in ages.Where(a => a < RankAge.Imperial))
            {
                Assert.True(halo.Opacity >= RankBadgeTiming.HaloOf(age).Opacity + 0.3, $"{top} against {age}");
                Assert.True(halo.Blur > RankBadgeTiming.HaloOf(age).Blur);
                Assert.Equal(0, RankBadgeTiming.HaloOf(age).Heat);
            }
        }
        Assert.True(RankBadgeTiming.HaloOf(RankAge.Sovereign).Opacity >= RankBadgeTiming.HaloOf(RankAge.Imperial).Opacity);
    }

    /// <summary>
    /// THE ONE THAT MATTERS. On the strong ages everything happens at once: the piece flashes, its
    /// outline lights up, the aura surges and the number turns white as the sweep reaches the middle.
    /// The sweep is at the middle halfway through its travel (its curve is symmetric), so changing
    /// the travel without the hit makes this say so.
    /// </summary>
    [Theory]
    [InlineData(RankAge.Imperial)]
    [InlineData(RankAge.Sovereign)]
    public void THE_ONE_THAT_MATTERS_TheHitIsWhenTheSweepReachesTheMiddle(RankAge age)
    {
        var light = RankBadgeTiming.For(age);
        Assert.True(light.Strong);
        Assert.Equal(RankBadgeTiming.HitAt, light.SweepTravel / 2, 3);
        var (x1, y1, x2, y2) = RankBadgeTiming.SweepCurve;
        Assert.Equal(1, x1 + x2, 6);
        Assert.Equal(1, y1 + y2, 6);
        // The aura surges with it, not on a clock of its own.
        Assert.Equal(light.SweepSeconds, light.AuraSeconds);
    }

    /// <summary>
    /// The strong sweep is a wide soft band with no fine line, crossing in half its cycle: a thin
    /// bright line that fast stepped visibly at the badges' 30 frames a second (the maintainer,
    /// 2026-12-22). The glints fire as the slower band reaches them, so their delays stretch with it:
    /// the drawn ones were read off a 36 % crossing.
    /// </summary>
    [Theory]
    [InlineData(RankAge.Imperial, 0.43)]   // the drawn crown tip
    [InlineData(RankAge.Sovereign, 0.38)]  // the drawn cross
    public void TheStrongSweepHasNoFineLine_AndItsGlintsKeepStep(RankAge age, double drawnFirstDelay)
    {
        var light = RankBadgeTiming.For(age);
        Assert.Equal(0, light.FineAlpha);
        Assert.Equal(0.5, light.SweepTravel);

        var crossing = light.SweepSeconds * light.SweepTravel;
        var drawnCrossing = light.SweepSeconds * RankBadgeTiming.DrawnSweepTravel;
        var glints = RankBadgeTiming.Glints(age, 48);
        // The first glint fires at the same point of the crossing as in the drawing...
        Assert.Equal(drawnFirstDelay / drawnCrossing, glints[0].DelaySeconds / crossing, 6);
        // ...and every one while the band is still on the piece.
        Assert.All(glints, g => Assert.InRange(g.DelaySeconds, 0, crossing));
    }

    /// <summary>
    /// The first podium card's light, the upright band that looked "like fewer frames" (the
    /// maintainer, 2026-12-22): at 30 frames a second, at its fastest (a sine's middle runs pi/2
    /// times its mean), it moves at most a fifth of its crest per frame, whatever the card's width.
    /// It moved two thirds of it.
    /// </summary>
    [Fact]
    public void TheFirstCardsLightStepsAFifthOfItsCrestAtMost()
    {
        const double framesPerSecond = 30;
        var widthsPerSecond = 2 * RankBadgeTiming.PodiumSheenReach
            / (RankBadgeTiming.PodiumSheenCrossing * RankBadgeTiming.PodiumSheenSeconds) * Math.PI / 2;
        var crest = 0.2 * RankBadgeTiming.PodiumSheenAxis;
        Assert.InRange(widthsPerSecond / framesPerSecond / crest, 0, 0.2);
        // It still rests between crossings.
        Assert.InRange(RankBadgeTiming.PodiumSheenCrossing, 0.3, 0.8);

        // From fully off the card to fully off the other side: the band (the middle 80 % of the
        // axis, at the design's tilt) touches no corner of the card at either end, so none of it.
        var (ax, ay) = (RankBadgeTiming.PodiumSheenAxis, RankBadgeTiming.PodiumSheenAxis * 0.08 / 0.42);
        double Along(double x, double y) => (x * ax + y * ay) / (ax * ax + ay * ay);
        var reach = RankBadgeTiming.PodiumSheenReach;
        foreach (var (x, y) in new[] { (0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (1.0, 1.0) })
        {
            Assert.True(Along(x + reach, y) >= 0.9, "the band is on the card before it starts");
            Assert.True(Along(x - reach, y) <= 0.1, "the band is on the card after it ends");
        }
    }

    /// <summary>The light rises with the age: more often, and more of it.</summary>
    [Fact]
    public void TheLightRisesWithTheAge()
    {
        var ages = new[] { RankAge.Colonial, RankAge.Fortress, RankAge.Industrial, RankAge.Imperial, RankAge.Sovereign };
        for (var i = 1; i < ages.Length; i++)
        {
            var lower = RankBadgeTiming.For(ages[i - 1]);
            var higher = RankBadgeTiming.For(ages[i]);
            Assert.True(higher.SweepSeconds <= lower.SweepSeconds, $"{ages[i]} sweeps less often than {ages[i - 1]}");
            Assert.True(higher.BroadAlpha >= lower.BroadAlpha, $"{ages[i]} is dimmer than {ages[i - 1]}");
            Assert.True(higher.SparkCount >= lower.SparkCount, $"{ages[i]} throws fewer sparks than {ages[i - 1]}");
        }
    }

    /// <summary>Nomad and Discovery are dark; Colonial has only its one slow sweep.</summary>
    [Fact]
    public void TheFirstTwoAreDarkAndColonialHasOneSweep()
    {
        Assert.False(RankBadgeTiming.For(RankAge.Nomad).HasAny);
        Assert.False(RankBadgeTiming.For(RankAge.Discovery).HasAny);

        var colonial = RankBadgeTiming.For(RankAge.Colonial);
        Assert.True(colonial.HasAny);
        Assert.False(colonial.Strong);
        Assert.Equal(0, colonial.FineAlpha);
        Assert.Equal(0, colonial.AuraSeconds);
        Assert.Equal(RankSparkKind.None, colonial.Sparks);
    }

    /// <summary>Sparks and glints only where they are big enough to be seen, each age its own count.</summary>
    [Theory]
    [InlineData(RankAge.Industrial, 48, 5, 0)]
    [InlineData(RankAge.Imperial, 48, 12, 6)]
    [InlineData(RankAge.Sovereign, 48, 20, 9)]
    [InlineData(RankAge.Sovereign, 34, 20, 9)]
    [InlineData(RankAge.Sovereign, 28, 0, 0)]
    [InlineData(RankAge.Imperial, 20, 0, 0)]
    [InlineData(RankAge.Industrial, 24, 0, 0)]
    [InlineData(RankAge.Fortress, 48, 0, 0)]
    [InlineData(RankAge.Colonial, 48, 0, 0)]
    public void EachAgeThrowsItsOwnNumberOfSparks(RankAge age, double width, int sparks, int glints)
    {
        Assert.Equal(sparks, RankBadgeTiming.Sparks("user-1", age, width).Count);
        Assert.Equal(glints, RankBadgeTiming.Glints(age, width).Count);
    }

    /// <summary>
    /// The same badge draws the same pattern every time it is rebuilt — the pages that show
    /// badges are rebuilt on every payload, and a pattern drawn from a counter would jump.
    /// </summary>
    [Fact]
    public void TheSameSeedDrawsTheSamePattern()
        => Assert.Equal(RankBadgeTiming.Sparks("user-42", RankAge.Imperial, 48), RankBadgeTiming.Sparks("user-42", RankAge.Imperial, 48));

    /// <summary>Two players side by side never glitter in step.</summary>
    [Fact]
    public void TwoPlayersNeverGlitterInStep()
    {
        var a = RankBadgeTiming.Sparks("user-42", RankAge.Imperial, 48);
        var b = RankBadgeTiming.Sparks("user-43", RankAge.Imperial, 48);
        Assert.NotEqual(a.Select(s => s.PhaseSeconds), b.Select(s => s.PhaseSeconds));
    }

    /// <summary>
    /// The seed is FNV-1a, not <c>string.GetHashCode</c>, which .NET randomises per process —
    /// that would give every launch a different pattern. Pinned to a known value.
    /// </summary>
    [Fact]
    public void TheSeedIsStableAcrossProcesses()
    {
        Assert.Equal(unchecked((int)0x811C9DC5), RankBadgeTiming.StableSeed(""));
        Assert.Equal(unchecked((int)0xE40C292C), RankBadgeTiming.StableSeed("a"));
    }

    /// <summary>Every spark stays inside the ranges the design draws them in.</summary>
    [Theory]
    [InlineData(RankAge.Industrial)]
    [InlineData(RankAge.Imperial)]
    [InlineData(RankAge.Sovereign)]
    public void SparksStayInsideTheirRanges(RankAge age)
    {
        foreach (var s in RankBadgeTiming.Sparks("user-1", age, 48))
        {
            Assert.InRange(s.DurationSeconds, 2.6, 4.8);
            Assert.InRange(s.PhaseSeconds, 0, s.DurationSeconds);
            // The box they start in is 12 % wider on each side, and they start in its lower half.
            Assert.InRange(s.X, -0.05, 1.05);
            Assert.InRange(s.Y, 0.05, 0.95);
            Assert.InRange(s.Size * 108, 2, 6);
            Assert.InRange(s.Rise, 0.4, 1.3);
        }
    }
}
