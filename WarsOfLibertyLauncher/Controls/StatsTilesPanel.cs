using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Tiles in lines: as many as fit at <see cref="Least"/>, and the ones of a line share what is left up to
/// <see cref="Most"/>. The balance board of design 144, where three cards fill their lane and one alone
/// does not stretch across it.
/// </summary>
public sealed class StatsTilesPanel : Panel
{
    public double Least { get; set; } = 176;
    public double Most { get; set; } = 250;
    public double Gap { get; set; } = 7;

    /// <summary>How many go in a line of this width, and how wide each one is.</summary>
    internal static (int PerLine, double Width) Fit(int left, double width, double least, double most, double gap)
    {
        if (left <= 0) return (0, 0);
        if (double.IsInfinity(width)) return (left, least);
        int fit = System.Math.Clamp((int)System.Math.Floor((width + gap) / (least + gap)), 1, left);
        return (fit, System.Math.Min(System.Math.Max(0, most), System.Math.Max(0, (width - gap * (fit - 1)) / fit)));
    }

    private IEnumerable<(int From, int Count, double Width)> Lines(double width)
    {
        int from = 0;
        while (from < InternalChildren.Count)
        {
            var (fit, each) = Fit(InternalChildren.Count - from, width, Least, Most, Gap);
            yield return (from, fit, each);
            from += fit;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double height = 0, widest = 0;
        foreach (var (from, count, width) in Lines(availableSize.Width))
        {
            double tall = 0;
            for (int i = from; i < from + count; i++)
            {
                InternalChildren[i].Measure(new Size(width, double.PositiveInfinity));
                tall = System.Math.Max(tall, InternalChildren[i].DesiredSize.Height);
            }
            height += tall + (from > 0 ? Gap : 0);
            widest = System.Math.Max(widest, count * width + (count - 1) * Gap);
        }
        return new Size(double.IsInfinity(availableSize.Width) ? widest : System.Math.Min(widest, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double top = 0;
        foreach (var (from, count, width) in Lines(finalSize.Width))
        {
            double tall = 0;
            for (int i = from; i < from + count; i++) tall = System.Math.Max(tall, InternalChildren[i].DesiredSize.Height);
            for (int i = from; i < from + count; i++)
                InternalChildren[i].Arrange(new Rect((i - from) * (width + Gap), top, width, tall));
            top += tall + Gap;
        }
        return finalSize;
    }
}
