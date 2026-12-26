using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Two soft, equal lights that run along a rounded border without stopping, always opposite each other:
/// while one goes right along the top, the other goes left along the bottom (design 159). It is drawn
/// over the card and takes no clicks. It moves only while somebody can see it (<see cref="LoopingLight"/>).
/// </summary>
internal sealed class BorderLights : FrameworkElement
{
    /// <summary>One lap.</summary>
    internal static readonly TimeSpan Lap = TimeSpan.FromSeconds(8);

    /// <summary>How far a light reaches each way from its middle, as a share of the whole border.</summary>
    internal const double Reach = 0.115;

    /// <summary>The light at its middle; it falls evenly to nothing at its ends.</summary>
    internal const double Peak = 0.76;

    private const int CornerSteps = 6;
    private static readonly Color Core = Color.FromRgb(0xFF, 0xE4, 0xBC);
    private static readonly Color Glow = Color.FromRgb(0xFF, 0xCD, 0x8C);

    private readonly double _radius;
    private double _last;

    private static readonly DependencyProperty PhaseProperty = DependencyProperty.Register(
        "Phase", typeof(double), typeof(BorderLights), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public BorderLights(double radius)
    {
        _radius = radius;
        IsHitTestVisible = false;
        // It goes on from where it was: with another program in front it rests, and it must not jump back.
        LoopingLight.Attach(this, onlyInFront: true, (this, PhaseProperty, () => new DoubleAnimation(_last, _last + 1, new Duration(Lap))));
    }

    /// <summary>Test seam: draws with the first light at this share of the lap.</summary>
    internal double PhaseForTests { set => SetValue(PhaseProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var phase = (double)GetValue(PhaseProperty);
        if (phase == 0) phase = _last;
        else _last = phase % 1;
        var pieces = Pieces(ActualWidth, ActualHeight, _radius);
        if (pieces.Count == 0) return;
        foreach (var (color, thickness, peak) in new[] { (Glow, 6.0, Peak * 0.22), (Core, 2.0, Peak) })
        {
            DrawLight(dc, pieces, phase, color, thickness, peak);
            DrawLight(dc, pieces, phase + 0.5, color, thickness, peak);
        }
    }

    /// <summary>One stretch of the border: a straight side or a short step of a corner, and where it
    /// starts along the whole.</summary>
    internal readonly record struct Piece(Point From, Point To, double Start, double Length);

    /// <summary>The border clockwise from the top left, its line half a pixel in.</summary>
    internal static List<Piece> Pieces(double width, double height, double radius)
    {
        var pieces = new List<Piece>();
        double w = width - 1, h = height - 1;
        if (w <= 0 || h <= 0) return pieces;
        double r = Math.Min(radius, Math.Min(w, h) / 2), at = 0;
        void Add(Point a, Point b)
        {
            var length = (b - a).Length;
            if (length <= 0) return;
            pieces.Add(new Piece(a, b, at, length));
            at += length;
        }
        void Side(double x1, double y1, double x2, double y2) => Add(new Point(x1 + 0.5, y1 + 0.5), new Point(x2 + 0.5, y2 + 0.5));
        void Corner(double cx, double cy, double from)
        {
            Point On(int i)
            {
                var a = from + Math.PI / 2 * i / CornerSteps;
                return new Point(cx + r * Math.Cos(a) + 0.5, cy + r * Math.Sin(a) + 0.5);
            }
            for (int i = 0; i < CornerSteps; i++) Add(On(i), On(i + 1));
        }
        Side(r, 0, w - r, 0);
        Corner(w - r, r, -Math.PI / 2);
        Side(w, r, w, h - r);
        Corner(w - r, h - r, 0);
        Side(w - r, h, r, h);
        Corner(r, h - r, Math.PI / 2);
        Side(0, h - r, 0, r);
        Corner(r, r, Math.PI);
        return pieces;
    }

    /// <summary>The point at a share of the lap.</summary>
    internal static Point At(IReadOnlyList<Piece> pieces, double share)
    {
        var last = pieces[^1];
        double total = last.Start + last.Length, d = (share % 1 + 1) % 1 * total;
        foreach (var p in pieces)
            if (d <= p.Start + p.Length) return p.From + (p.To - p.From) * ((d - p.Start) / p.Length);
        return last.To;
    }

    private static void DrawLight(DrawingContext dc, List<Piece> pieces, double share, Color color, double thickness, double peak)
    {
        double total = pieces[^1].Start + pieces[^1].Length, middle = (share % 1 + 1) % 1 * total, reach = Reach * total;
        foreach (var p in pieces)
            // The same light reaches a piece from this lap, the one before or the one after.
            for (int lap = -1; lap <= 1; lap++)
            {
                double start = p.Start + lap * total;
                double a = Math.Max(start, middle - reach), b = Math.Min(start + p.Length, middle + reach);
                if (b <= a) continue;
                if (a < middle && middle < b) { Stretch(a, middle); Stretch(middle, b); }
                else Stretch(a, b);

                void Stretch(double from, double to)
                {
                    if (to - from < 0.01) return;
                    Point PointAt(double d) => p.From + (p.To - p.From) * ((d - start) / p.Length);
                    Color Lit(double d) => Color.FromArgb((byte)Math.Round(255 * peak * Math.Max(0, 1 - Math.Abs(d - middle) / reach)), color.R, color.G, color.B);
                    Point one = PointAt(from), two = PointAt(to);
                    var brush = new LinearGradientBrush(Lit(from), Lit(to), one, two) { MappingMode = BrushMappingMode.Absolute };
                    brush.Freeze();
                    var pen = new Pen(brush, thickness);
                    pen.Freeze();
                    dc.DrawLine(pen, one, two);
                }
            }
    }
}
