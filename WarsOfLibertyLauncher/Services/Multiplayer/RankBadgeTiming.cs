using System;
using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What kind of spark an age throws off, if any.</summary>
public enum RankSparkKind
{
    None,
    /// <summary>Industrial: small embers out of its two chimneys.</summary>
    Ember,
    /// <summary>Imperial and Sovereign: glowing cinders that rise from behind the piece.</summary>
    Cinder,
}

/// <summary>
/// One spark. X and Y are fractions of the PICTURE (and may fall outside 0..1); Size, Drift and Rise
/// are fractions of the badge's width.
/// </summary>
/// <param name="Drift">How far it moves sideways by the end; negative is left.</param>
/// <param name="Rise">How far it climbs.</param>
/// <param name="PhaseSeconds">How far into its own cycle it already is when the light starts.</param>
/// <param name="Tint">Which of the age's spark colours it wears.</param>
public readonly record struct RankSpark(
    double X, double Y, double Size, double Drift, double Rise,
    double DurationSeconds, double PhaseSeconds, int Tint);

/// <summary>A four-pointed glint at a fixed point of the picture, fired as the sweep passes it.</summary>
public readonly record struct RankGlint(double X, double Y, double DelaySeconds);

/// <summary>
/// The timings of every light on a rank badge, per age, with no WPF so they can be tested. Read off
/// the design (<c>docs/design/design_insignias_imagenes</c>, 138), whose keyframes these are.
///
/// <para><b>Two kinds of light.</b> Up to Industrial it is SOFT: a wide diagonal sheen that lifts the
/// metal's own colour every 8 or 10 seconds, an aura that breathes. Imperial and Sovereign have the
/// strong one: a brighter sweep every 6 / 5.2 s, and everything else happens WITH it — the piece
/// flashes, its outline lights up, the aura surges, the number turns white and the glints jump, all
/// at <see cref="HitAt"/> of the cycle.</para>
///
/// <para><b>Nothing turns in circles.</b> The rotating inner shine, the Sovereign's two halos and its
/// flags are gone on purpose (the maintainer did not like light that spins), and so are the facets
/// and the old edge light, which depended on the shape of the shield that used to be drawn.</para>
/// </summary>
public static class RankBadgeTiming
{
    /// <summary>Plain CSS <c>ease-in-out</c>.</summary>
    public static readonly (double X1, double Y1, double X2, double Y2) EaseInOut = (0.42, 0, 0.58, 1);

    /// <summary>Plain CSS <c>ease-out</c>.</summary>
    public static readonly (double X1, double Y1, double X2, double Y2) EaseOut = (0, 0, 0.58, 1);

    /// <summary>No easing.</summary>
    public static readonly (double X1, double Y1, double X2, double Y2) Linear = (0, 0, 1, 1);

    /// <summary>The curve a sweep crosses the piece with: almost constant speed.</summary>
    public static readonly (double X1, double Y1, double X2, double Y2) SweepCurve = (0.3, 0.1, 0.7, 0.9);

    /// <summary>The curve of the light that crosses a Sovereign's row banner.</summary>
    public static readonly (double X1, double Y1, double X2, double Y2) SharpSheenCurve = (0.33, 0, 0.18, 1);

    /// <summary>When the strong sweep is over the middle of the piece, as a share of its cycle: the
    /// flash, the rim, the aura's surge and the number's flash all peak here.</summary>
    public const double HitAt = 0.25;

    /// <summary>Everything that moves on a badge of one age. A layer an age does not have is 0 —
    /// never a default the caller might animate anyway.</summary>
    /// <param name="Strong">The Imperial / Sovereign light, which happens all at once.</param>
    /// <param name="SweepTravel">The share of the cycle the sweep takes to cross.</param>
    /// <param name="BroadAlpha">How strong the wide sheen is.</param>
    /// <param name="FineAlpha">How strong the thin line in its middle is.</param>
    /// <param name="EchoAlpha">The Sovereign's second sweep, which follows the first.</param>
    /// <param name="AuraPeak">The aura's opacity at its brightest.</param>
    /// <param name="AuraBlur">Its blur, as a share of the badge's width.</param>
    /// <param name="Flash">How much brighter the whole piece gets with the hit (1.23 = 23 %).</param>
    /// <param name="GlintSize">A glint's size as a share of the badge's width.</param>
    public sealed record Layers(
        bool Strong,
        double SweepSeconds,
        double SweepTravel,
        double BroadAlpha,
        double FineAlpha,
        double EchoAlpha,
        double AuraSeconds,
        double AuraPeak,
        double AuraBlur,
        double Flash,
        double HeatSeconds,
        double GlintSize,
        RankSparkKind Sparks,
        int SparkCount)
    {
        public bool HasAny => SweepSeconds > 0;
    }

    private static readonly Layers None = new(false, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, RankSparkKind.None, 0);

    /// <summary>The first podium card's light: a soft band, almost upright, that crosses the whole
    /// card once every <see cref="PodiumSheenSeconds"/>, in <see cref="PodiumSheenCrossing"/> of it,
    /// from <see cref="PodiumSheenReach"/> card widths to the left to as many to the right. It
    /// crossed in a third of 7.5 s on an axis 0.42 of the card long, and at 30 frames a second its
    /// crest jumped most of its own width each frame: the "vertical light that looks like fewer
    /// frames" the maintainer saw (2026-12-22). Slower and wider, it steps a sixth of it.</summary>
    public const double PodiumSheenSeconds = 10;
    public const double PodiumSheenCrossing = 0.6;
    public const double PodiumSheenReach = 1.3;
    /// <summary>The band's axis, in card widths: its crest is the middle fifth of it.</summary>
    public const double PodiumSheenAxis = 0.7;

    /// <summary>How far behind the first sweep the Sovereign's second one runs.</summary>
    public const double EchoDelaySeconds = 0.6;

    /// <summary>
    /// The still glow behind a Ranking row's badge: how strong it is, its blur as a share of the
    /// badge's width, and how strong the ember glow under it is (0: none; only the two ages that
    /// have one). It rises with the age, and Imperial and Sovereign shine the most, with their
    /// embers lit: the top of the ladder has to stand out at a glance (the maintainer, 2026-12-22).
    /// </summary>
    public sealed record Halo(double Opacity, double Blur, double Heat);

    public static Halo HaloOf(RankAge age) => age switch
    {
        RankAge.Sovereign => new(1.0, 0.17, 0.75),
        RankAge.Imperial => new(1.0, 0.16, 0.65),
        RankAge.Industrial => new(0.5, 0.10, 0),
        RankAge.Fortress => new(0.5, 0.10, 0),
        RankAge.Colonial => new(0.4, 0.09, 0),
        _ => new(0.3, 0.08, 0),
    };

    /// <summary>
    /// The layers of an age. They rise with it, and the first two have none at all: if the first
    /// step already glowed, climbing would not show.
    /// </summary>
    public static Layers For(RankAge age) => age switch
    {
        RankAge.Colonial => None with { SweepSeconds = 10, SweepTravel = 0.30, BroadAlpha = 0.45 },
        RankAge.Fortress => new(false, 8, 0.30, 0.8, 0.5, 0, 6.4, 0.66, 0.07, 0, 0, 0, RankSparkKind.None, 0),
        RankAge.Industrial => new(false, 8, 0.30, 0.8, 0.5, 0, 6.4, 0.66, 0.07, 0, 0, 0, RankSparkKind.Ember, 5),
        // The strong sweep crosses in half its cycle (the design's 36 %) and has NO fine line: at the
        // badges' 30 frames a second a thin bright line moving that fast stepped visibly across the
        // larger podium badge (the maintainer, 2026-12-22). A wide soft band, a little slower, does not.
        RankAge.Imperial => new(true, 6, 0.5, 0.9, 0, 0, 6, 0.9, 0.10, 1.23, 3.7, 13.0 / 108, RankSparkKind.Cinder, 12),
        RankAge.Sovereign => new(true, 5.2, 0.5, 1, 0, 0.38, 5.2, 1, 0.10, 1.26, 3.1, 17.0 / 108, RankSparkKind.Cinder, 20),
        _ => None,
    };

    private static readonly IReadOnlyList<RankGlint> ImperialGlints = new RankGlint[]
    {
        // The crown's tip and its base, the shield's two corners, the laurel's two sides.
        new(0.50, 0.03, 0.43), new(0.50, 0.135, 0.52), new(0.20, 0.27, 0.43),
        new(0.80, 0.27, 0.85), new(0.04, 0.60, 0.61), new(0.96, 0.60, 1.24),
    };

    private static readonly IReadOnlyList<RankGlint> SovereignGlints = new RankGlint[]
    {
        // The cross, the crown, the shield's corners and the tips of the rays.
        new(0.50, 0.02, 0.38), new(0.50, 0.235, 0.54), new(0.23, 0.31, 0.42),
        new(0.77, 0.31, 0.76), new(0.02, 0.52, 0.44), new(0.98, 0.52, 1.04),
        new(0.12, 0.80, 0.71), new(0.88, 0.80, 1.18), new(0.50, 0.98, 1.07),
    };

    /// <summary>The share of its cycle the design's strong sweep took to cross, which the glints'
    /// delays were read off.</summary>
    public const double DrawnSweepTravel = 0.36;

    /// <summary>
    /// The glints of one badge. The points are the picture's, the same for every player, and each
    /// one fires as the sweep reaches it, so there is nothing to draw at random. The delays were read
    /// off the design's sweep, so they stretch with this one's slower crossing.
    /// </summary>
    public static IReadOnlyList<RankGlint> Glints(RankAge age, double badgeWidth)
    {
        var drawn = badgeWidth < RankBadgeArt.SparksFromWidth ? Array.Empty<RankGlint>()
            : age == RankAge.Sovereign ? SovereignGlints
            : age == RankAge.Imperial ? ImperialGlints
            : Array.Empty<RankGlint>();
        var stretch = For(age).SweepTravel / DrawnSweepTravel;
        return drawn.Select(g => g with { DelaySeconds = g.DelaySeconds * stretch }).ToArray();
    }

    /// <summary>The mouths of the Industrial's two chimneys, in the order the embers use them.</summary>
    private static readonly (double X, double Y)[] Chimneys =
        { (0.215, 0.075), (0.785, 0.075), (0.20, 0.08), (0.80, 0.08), (0.225, 0.07) };

    /// <summary>
    /// The sparks of one badge. WHERE each one starts is fixed on the picture (a chimney, or the
    /// design's even spread behind the piece); how far into its cycle it starts is drawn from
    /// <paramref name="seedKey"/> (a player id), so two badges side by side never glitter in step and
    /// the SAME badge draws the same pattern every time it is rebuilt. The pages that show badges are
    /// rebuilt on every payload; a pattern drawn from a counter would jump on each refresh.
    /// </summary>
    public static IReadOnlyList<RankSpark> Sparks(string seedKey, RankAge age, double badgeWidth)
    {
        var l = For(age);
        var result = new List<RankSpark>();
        if (l.Sparks == RankSparkKind.None || badgeWidth < RankBadgeArt.SparksFromWidth) return result;

        var rng = new Random(StableSeed(seedKey + "|" + age));
        for (var i = 0; i < l.SparkCount; i++)
        {
            double x, y, size, drift, rise, duration;
            var tint = 0;
            if (l.Sparks == RankSparkKind.Ember)
            {
                (x, y) = Chimneys[i % Chimneys.Length];
                size = new[] { 3.6, 4.5, 5.4 }[i % 3] / 108;
                drift = 6.0 / 108;
                rise = 46.0 / 108;
                duration = new[] { 3.2, 3.7, 4.2, 4.7 }[i % 4];
            }
            else
            {
                // The page's own even spread: each value walks its range by a fixed step, so the
                // cinders never clump. The box they start in is wider and taller than the picture.
                var strong = age == RankAge.Sovereign ? 1.15 : 1;
                x = -0.12 + 1.24 * (0.06 + 0.88 * Walk(0.11, 0.37, i));
                y = -0.45 + 1.45 * (0.48 + 0.46 * Walk(0.29, 0.53, i));
                size = (2.30 + 2.606 * Walk(0.03, 0.71, i)) / 108 * strong;
                drift = -0.11 + 0.22 * Walk(0.07, 0.71, i);
                rise = (0.55 + 0.5 * Walk(0.11, 0.37, i)) * strong;
                duration = 2.6 + 2.2 * Walk(0.29, 0.53, i);
                // Imperial: one violet in three, the rest gold. Sovereign: two reds and a white.
                tint = age == RankAge.Sovereign ? i % 3 : i % 3 == 1 ? 1 : 0;
            }
            result.Add(new RankSpark(x, y, size, drift, rise, Math.Round(duration, 2),
                Math.Round(rng.NextDouble() * duration, 2), tint));
        }
        return result;
    }

    private static double Walk(double start, double step, int i)
    {
        var v = start + step * i;
        return v - Math.Floor(v);
    }

    /// <summary>
    /// FNV-1a over the key's UTF-16 code units. <c>string.GetHashCode</c> is randomised per
    /// process in .NET, so it would give a different pattern on every launch.
    /// </summary>
    public static int StableSeed(string key)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var c in key)
            {
                hash ^= c;
                hash *= 16777619u;
            }
            return (int)hash;
        }
    }
}
