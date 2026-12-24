using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A wrapping line of pieces that share the room left on it, as a CSS flex box does: each piece asks for
/// its <see cref="BasisProperty"/> (or its natural width), a piece that does not fit starts another line,
/// and what a line has left goes to the pieces that <see cref="GrowProperty"/>. A WrapPanel leaves that
/// room empty at the end, so the same panel could not serve a 780-px list and a 1500-px one.
/// </summary>
internal sealed class FlexPanel : Panel
{
    /// <summary>The width a piece asks for. Its natural one when unset.</summary>
    internal static readonly DependencyProperty BasisProperty = DependencyProperty.RegisterAttached("Basis", typeof(double), typeof(FlexPanel),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    /// <summary>Whether the piece takes what its line has left.</summary>
    internal static readonly DependencyProperty GrowProperty = DependencyProperty.RegisterAttached("Grow", typeof(bool), typeof(FlexPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    /// <summary>The widest a growing piece gets.</summary>
    internal static readonly DependencyProperty MostProperty = DependencyProperty.RegisterAttached("Most", typeof(double), typeof(FlexPanel),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    internal double GapX { get; init; }
    internal double GapY { get; init; }

    /// <summary>The width each piece asked for when it was measured: measuring it again at its share
    /// changes its DesiredSize.</summary>
    private readonly Dictionary<UIElement, double> _asked = new();

    /// <summary>Adds a piece with its flex: <c>flex: 1 1 basis</c> when it grows.</summary>
    internal T Add<T>(T piece, double basis = double.NaN, bool grow = false, double most = double.PositiveInfinity) where T : UIElement
    {
        piece.SetValue(BasisProperty, basis);
        piece.SetValue(GrowProperty, grow);
        piece.SetValue(MostProperty, most);
        Children.Add(piece);
        return piece;
    }

    /// <summary>The pieces of each line with the width each gets.</summary>
    private List<List<(UIElement Piece, double Width)>> Lines(double width)
    {
        var lines = new List<List<(UIElement Piece, double Width)>>();
        var used = 0.0;
        foreach (UIElement piece in InternalChildren)
        {
            if (piece.Visibility == Visibility.Collapsed) continue;
            var asked = Math.Min(_asked.GetValueOrDefault(piece), width);
            if (lines.Count == 0 || used + GapX + asked > width + .5)
            {
                lines.Add(new());
                used = asked;
            }
            else
            {
                used += GapX + asked;
            }
            lines[^1].Add((piece, asked));
        }
        if (double.IsInfinity(width)) return lines;
        for (var i = 0; i < lines.Count; i++) lines[i] = Share(lines[i], width);
        return lines;
    }

    private List<(UIElement Piece, double Width)> Share(List<(UIElement Piece, double Width)> line, double width)
    {
        var got = line.Select(p => p.Width).ToArray();
        var left = width - got.Sum() - GapX * (line.Count - 1);
        // A piece at its widest gives its share to the others.
        while (left > .5)
        {
            var open = Enumerable.Range(0, line.Count)
                .Where(i => (bool)line[i].Piece.GetValue(GrowProperty) && got[i] < (double)line[i].Piece.GetValue(MostProperty) - .01).ToList();
            if (open.Count == 0) break;
            var share = left / open.Count;
            foreach (var i in open)
            {
                var more = Math.Min(share, (double)line[i].Piece.GetValue(MostProperty) - got[i]);
                got[i] += more;
                left -= more;
            }
        }
        return line.Select((p, i) => (p.Piece, got[i])).ToList();
    }

    protected override Size MeasureOverride(Size available)
    {
        _asked.Clear();
        foreach (UIElement piece in InternalChildren)
        {
            if (piece.Visibility == Visibility.Collapsed) continue;
            var basis = (double)piece.GetValue(BasisProperty);
            if (double.IsNaN(basis))
            {
                piece.Measure(new Size(available.Width, double.PositiveInfinity));
                basis = piece.DesiredSize.Width;
            }
            _asked[piece] = basis;
        }
        double height = 0, widest = 0;
        var lines = Lines(available.Width);
        foreach (var line in lines)
        {
            foreach (var (piece, width) in line) piece.Measure(new Size(width, double.PositiveInfinity));
            height += line.Max(p => p.Piece.DesiredSize.Height);
            widest = Math.Max(widest, line.Sum(p => p.Width) + GapX * (line.Count - 1));
        }
        return new Size(double.IsInfinity(available.Width) ? widest : Math.Min(widest, available.Width), height + GapY * Math.Max(0, lines.Count - 1));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var y = 0.0;
        foreach (var line in Lines(final.Width))
        {
            var height = line.Max(p => p.Piece.DesiredSize.Height);
            var x = 0.0;
            foreach (var (piece, width) in line)
            {
                piece.Arrange(new Rect(x, y, width, height));
                x += width + GapX;
            }
            y += height + GapY;
        }
        return final;
    }
}
