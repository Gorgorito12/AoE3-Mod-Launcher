using System;
using System.Windows;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The light round a rounded box, as CSS's <c>box-shadow</c> with no offset draws it: outside the box and
/// not under it, so a half-transparent one keeps its own colour. Rings of a fading colour instead of an
/// <c>Effect</c>, which over a text turns its ClearType off. Put it behind the box, in the same slot.
/// Nothing with reduced effects, unless <see cref="Always"/>.
/// </summary>
internal sealed class OuterGlow : FrameworkElement
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(Color), typeof(OuterGlow),
        new FrameworkPropertyMetadata(Colors.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The colour against the box, before it fades.</summary>
    public Color Color { get => (Color)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    /// <summary>How far it reaches, as CSS's blur.</summary>
    public double Blur { get; set; } = 12;

    public double Radius { get; set; } = 8;

    public static readonly DependencyProperty AlwaysProperty = DependencyProperty.Register(nameof(Always), typeof(bool), typeof(OuterGlow),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Drawn with reduced effects too: it does not move, and there it is what says "news".</summary>
    public bool Always { get => (bool)GetValue(AlwaysProperty); set => SetValue(AlwaysProperty, value); }

    public OuterGlow()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { RankBadge.ReducedEffectsChanged += InvalidateVisual; InvalidateVisual(); };
        Unloaded += (_, _) => RankBadge.ReducedEffectsChanged -= InvalidateVisual;
    }

    /// <summary>How much of the colour is left this far from the box: the tail of the blur's bell curve.</summary>
    internal static double ShareAt(double distance, double blur)
    {
        var x = distance / (blur / 2);
        // The logistic curve that stands in for the normal one, to within 1 %.
        return x < 0 ? 1 : 1 / (1 + Math.Exp(1.702 * x));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (RankBadge.ReducedEffects && !Always || Color.A == 0 || ActualWidth <= 0) return;
        for (var ring = 0; ring < Blur; ring++)
        {
            var at = ring + 0.5;
            var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(Color.A * ShareAt(at, Blur)), Color.R, Color.G, Color.B));
            var pen = new Pen(brush, 1);
            pen.Freeze();
            dc.DrawRoundedRectangle(null, pen, new Rect(-at, -at, ActualWidth + 2 * at, ActualHeight + 2 * at), Radius + at, Radius + at);
        }
    }
}
