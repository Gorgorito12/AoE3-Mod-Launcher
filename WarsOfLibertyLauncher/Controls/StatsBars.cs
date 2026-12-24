using System.Windows;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Where a win percentage stands between 20 and 80 %, and the band its real value is most likely in
/// (design 144). The mark in the middle is 50 %.
/// </summary>
internal sealed class RangeBar : FrameworkElement
{
    private static readonly Brush Line = Fill(0x1A, 255, 255, 255), Middle = Fill(0x61, 255, 255, 255),
        Band = Fill(0x3D, 168, 188, 210), Rim = Fill(0xFF, 0x0D, 0x18, 0x28);

    /// <summary>The band's ends and the dot, from 0 to 1 along the bar.</summary>
    internal double Low { get; init; }
    internal double High { get; init; }
    internal double Dot { get; init; }
    internal Brush DotFill { get; init; } = Brushes.White;

    protected override void OnRender(DrawingContext dc)
    {
        double width = RenderSize.Width, middle = System.Math.Round(RenderSize.Height / 2);
        if (width <= 0) return;
        // Transparent under it all, so the hover reaches the gaps too.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        dc.DrawRectangle(Line, null, new Rect(0, middle, width, 1));
        dc.DrawRectangle(Middle, null, new Rect(System.Math.Round(width / 2), 1, 1, System.Math.Max(0, RenderSize.Height - 2)));
        double from = Low * width, to = System.Math.Max(from, High * width);
        dc.DrawRoundedRectangle(Band, null, new Rect(from, middle - 4, to - from, 8), 4, 4);
        var dot = new Point(Dot * width, middle);
        dc.DrawEllipse(Rim, null, dot, 7, 7);
        dc.DrawEllipse(DotFill, null, dot, 5, 5);
    }

    internal static Brush Fill(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>How far from even a pair is: to the right of the middle it wins, to the left it loses.</summary>
internal sealed class SwayBar : FrameworkElement
{
    private static readonly Brush Line = RangeBar.Fill(0x1A, 255, 255, 255), Middle = RangeBar.Fill(0x66, 255, 255, 255);

    internal int Percent { get; init; }
    internal Brush Tone { get; init; } = Brushes.White;

    protected override void OnRender(DrawingContext dc)
    {
        double width = RenderSize.Width, top = System.Math.Round((RenderSize.Height - 14) / 2);
        if (width <= 0) return;
        dc.DrawRectangle(Line, null, new Rect(0, top + 6, width, 1));
        double part = System.Math.Clamp(System.Math.Max(1.5, System.Math.Abs(Percent - 50)), 0, 50) / 100 * width;
        double from = Percent >= 50 ? width / 2 : width / 2 - part;
        dc.DrawRoundedRectangle(Tone, null, new Rect(from, top + 4, part, 6), 2, 2);
        dc.DrawRectangle(Middle, null, new Rect(System.Math.Round(width / 2), top, 1, 14));
    }
}
