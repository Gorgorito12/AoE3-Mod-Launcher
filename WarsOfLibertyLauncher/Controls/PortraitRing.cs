using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The ring of a profile's portrait (design 153, ring 5): a band of the rank's metal over a brighter one, a
/// glint that goes round them every seven seconds, a dark gap and the picture. With no rank to say it is grey.
///
/// <para>The glow and the shadow are gradients and not effects: an effect would blur the letter of a player
/// who has no photo. The glint turns only while somebody can see it (<see cref="RankBadge.MayRunOn"/>) and its
/// clock is stopped, not detached, when nobody can.</para>
/// </summary>
internal sealed class PortraitRing : Grid
{
    /// <summary>One turn of the glint.</summary>
    internal static readonly TimeSpan Turn = TimeSpan.FromSeconds(7);

    /// <param name="Frame">The band, from its lit edge to the foot: light, top, shadow, bottom, light.</param>
    /// <param name="Glow">Around the ring; <paramref name="GlowOpacity"/> is how strong.</param>
    /// <param name="VividTop">The thin band inside the first.</param>
    internal sealed record Tones(string[] Frame, string Glow, double GlowOpacity, string VividTop, string VividBottom);

    private static readonly Tones Plain =
        new(new[] { "#DCE6F3", "#93A3BC", "#4A5A75", "#8296B2", "#C9D6E8" }, "#5A7596", .25, "#8296B2", "#46587A");

    /// <summary>The colours of a rank; null is "no rank to say": loading, failed, private, or none.</summary>
    internal static Tones Of(RankAge? age) => age switch
    {
        RankAge.Nomad => new(new[] { "#C08A6C", "#8A5038", "#43210F", "#7C432D", "#B57A58" }, "#6E4128", .3, "#B87450", "#643822"),
        RankAge.Discovery => new(new[] { "#EEF2E0", "#A6AB95", "#565C4D", "#949A84", "#D8DDC9" }, "#829673", .28, "#9CC0A4", "#4E705A"),
        RankAge.Colonial => new(new[] { "#FFE0B8", "#D27A34", "#6E2E0C", "#E68A3A", "#FFD09A" }, "#D2732D", .42, "#F0954E", "#96461A"),
        RankAge.Fortress => new(new[] { "#F4FBFF", "#A9CBE0", "#3F7391", "#1FB4F2", "#B8F0FF" }, "#1EAAE6", .42, "#55CFFF", "#0A7CBE"),
        RankAge.Industrial => new(new[] { "#DAD3CB", "#9A928A", "#40362F", "#F0A23A", "#FFDC98" }, "#E27014", .42, "#FF9C3A", "#C44C08"),
        RankAge.Imperial => new(new[] { "#FFF6D0", "#F6CB5C", "#94590E", "#F2B93C", "#FFEDAA" }, "#963CEB", .5, "#C270FF", "#7A1CD6"),
        RankAge.Sovereign => new(new[] { "#FFFFFF", "#EBCDD1", "#94505A", "#FF4A5B", "#FFC9CE" }, "#FF3246", .46, "#FF5A6C", "#BE1230"),
        _ => Plain,
    };

    /// <summary>How far in the picture starts, for a ring of this size.</summary>
    internal static double PictureInset(double size) => Math.Max(4.4, size * .052);

    private readonly RotateTransform _turn = new();
    private AnimationClock? _clock;

    /// <summary>The clock of the glint while it turns; null while it is still.</summary>
    internal AnimationClock? LiveClock => _clock;

    /// <param name="picture">The player's, <see cref="PictureInset"/> smaller on each side.</param>
    internal PortraitRing(double size, RankAge? age, FrameworkElement picture)
    {
        var tones = Of(age);
        Width = Height = size;
        VerticalAlignment = VerticalAlignment.Center;

        // What the ring throws around itself, under everything. The glow is a light, and goes with the others
        // when effects are reduced; the shadow is what lifts the ring off the painting, and stays.
        Children.Add(Halo(size, 18, d => .5 * Tail(d / 9), Colors.Black, 6));
        if (!RankBadge.ReducedEffects)
            Children.Add(Halo(size, 28, d => 1 - (1 - tones.GlowOpacity * 1.1 * Tail(d / 5)) * (1 - tones.GlowOpacity * 1.2 * Tail(d / 14)), Medal.Hex(tones.Glow), 0));
        Children.Add(Disc(-1, new SolidColorBrush(Color.FromArgb(0x99, 5, 10, 18))));

        var frame = new LinearGradientBrush { StartPoint = new Point(.4214, -.059), EndPoint = new Point(.5786, 1.059) };
        double[] at = { 0, .2, .5, .8, 1 };
        for (int i = 0; i < at.Length; i++) frame.GradientStops.Add(new GradientStop(Medal.Hex(tones.Frame[i]), at[i]));
        Children.Add(Disc(0, frame));
        Children.Add(Disc(Math.Max(.7, size * .0075), new LinearGradientBrush(Medal.Hex(tones.VividTop), Medal.Hex(tones.VividBottom), 90)));

        var glint = Disc(0, new ImageBrush(Glint((int)Math.Ceiling(size * 2))));
        glint.RenderTransformOrigin = new Point(.5, .5);
        glint.RenderTransform = _turn;
        Children.Add(glint);
        Children.Add(Disc(Math.Max(3, size * .037), new SolidColorBrush(Color.FromRgb(0x0B, 0x14, 0x22))));

        picture.HorizontalAlignment = HorizontalAlignment.Center;
        picture.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(picture);

        // The glass over the picture: a shade at its foot and a line of light along its top.
        double inset = PictureInset(size);
        Children.Add(Disc(inset, new RadialGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(0, 0, 0, 0), .8), new(Color.FromArgb(0x47, 0, 0, 0), 1),
        }) { Center = new Point(.5, .46), GradientOrigin = new Point(.5, .46), RadiusX = .54, RadiusY = .54 }));
        var edge = Disc(inset, null);
        edge.StrokeThickness = 1;
        edge.Stroke = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(0x4D, 255, 255, 255), 0), new(Color.FromArgb(0, 255, 255, 255), .3),
        }, new Point(.5, 0), new Point(.5, 1));
        Children.Add(edge);

        Loaded += (_, _) => { RankBadge.RunConditionsChanged += Sync; Sync(); };
        Unloaded += (_, _) => { RankBadge.RunConditionsChanged -= Sync; Stop(); };
        IsVisibleChanged += (_, _) => Sync();
    }

    /// <summary>Turns the glint, or leaves it where the design draws it, by whether anybody can see it.</summary>
    private void Sync()
    {
        if (IsLoaded && RankBadge.MayRunOn(this)) Start();
        else Stop();
    }

    internal void Start()
    {
        if (_clock != null) return;
        var spin = new DoubleAnimation(0, 360, Turn) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(spin, RankBadge.FrameRate);
        _clock = spin.CreateClock();
        _turn.ApplyAnimationClock(RotateTransform.AngleProperty, _clock);
    }

    internal void Stop()
    {
        if (_clock == null) return;
        _clock.Controller?.Stop();
        _clock = null;
        _turn.ApplyAnimationClock(RotateTransform.AngleProperty, null);
    }

    private static Ellipse Disc(double inset, Brush? fill)
    {
        if (fill is { CanFreeze: true }) fill.Freeze();
        return new Ellipse { Margin = new Thickness(inset), Fill = fill, IsHitTestVisible = false };
    }

    /// <summary>A blurred disc as a gradient: as strong at each distance from the edge as
    /// <paramref name="strength"/> says, nothing inside, where the ring covers it.</summary>
    private static Ellipse Halo(double size, double reach, Func<double, double> strength, Color colour, double down)
    {
        double outer = size / 2 + reach;
        var brush = new RadialGradientBrush { RadiusX = .5, RadiusY = .5 };
        const int steps = 8;
        for (int i = 0; i <= steps; i++)
        {
            double d = reach * i / steps;
            byte alpha = i == steps ? (byte)0 : (byte)Math.Round(255 * Math.Clamp(strength(d), 0, 1));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, colour.R, colour.G, colour.B), (size / 2 + d) / outer));
        }
        var halo = Disc(-reach, brush);
        if (down > 0) halo.Margin = new Thickness(-reach, -reach + down, -reach, -reach - down);
        return halo;
    }

    /// <summary>What a Gaussian blur leaves beyond an edge, <paramref name="x"/> deviations out.</summary>
    private static double Tail(double x) => 1 / (1 + Math.Exp(1.7 * x));

    private static readonly ConcurrentDictionary<int, BitmapSource> s_glints = new();

    /// <summary>The glint: white round the ring from nothing to its brightest at 88 % of the turn and back.</summary>
    internal static BitmapSource Glint(int pixels) => s_glints.GetOrAdd(pixels, static n =>
    {
        (double At, double Alpha)[] stops = { (0, 0), (.7, 0), (.78, .12), (.88, .72), (.95, .12), (1, 0) };
        var data = new byte[n * n * 4];
        double c = (n - 1) / 2.0;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                // Clockwise from twelve o'clock.
                double t = Math.Atan2(x - c, c - y) / (2 * Math.PI);
                if (t < 0) t++;
                int i = 0;
                while (i < stops.Length - 2 && t > stops[i + 1].At) i++;
                double f = (t - stops[i].At) / (stops[i + 1].At - stops[i].At);
                byte a = (byte)Math.Round(255 * (stops[i].Alpha + (stops[i + 1].Alpha - stops[i].Alpha) * Math.Clamp(f, 0, 1)));
                int o = (y * n + x) * 4;
                data[o] = data[o + 1] = data[o + 2] = data[o + 3] = a;
            }
        }
        // Premultiplied: white at an alpha is that alpha in the four.
        var bitmap = BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, data, n * 4);
        bitmap.Freeze();
        return bitmap;
    });
}
