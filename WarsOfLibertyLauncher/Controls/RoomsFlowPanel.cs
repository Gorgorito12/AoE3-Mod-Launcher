using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The rooms list: one column of rows, or two side by side on a very wide monitor (design 150). With two,
/// a pair of rows shares a line as tall as the taller, and what is marked <see cref="FullProperty"/> (a
/// heading, the open room and its panel, the code row) takes a whole line.
/// </summary>
public sealed class RoomsFlowPanel : StackPanel
{
    internal const double Between = Services.RoomsTableLayout.BetweenColumns;

    internal static readonly DependencyProperty FullProperty = DependencyProperty.RegisterAttached("Full", typeof(bool), typeof(RoomsFlowPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    private bool _two;

    internal bool TwoColumns
    {
        get => _two;
        set
        {
            if (_two == value) return;
            _two = value;
            InvalidateMeasure();
        }
    }

    internal static T Full<T>(T element) where T : UIElement
    {
        element.SetValue(FullProperty, true);
        return element;
    }

    /// <summary>The children of each line: a pair of rows, or one that takes it whole.</summary>
    private IEnumerable<(UIElement Left, UIElement? Right, bool Whole)> Lines()
    {
        UIElement? left = null;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            if ((bool)child.GetValue(FullProperty))
            {
                if (left != null) yield return (left, null, false);
                left = null;
                yield return (child, null, true);
            }
            else if (left == null)
            {
                left = child;
            }
            else
            {
                yield return (left, child, false);
                left = null;
            }
        }
        if (left != null) yield return (left, null, false);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (!_two || double.IsInfinity(constraint.Width)) return base.MeasureOverride(constraint);
        var half = Math.Max(0, (constraint.Width - Between) / 2);
        var height = 0.0;
        foreach (var (left, right, whole) in Lines())
        {
            left.Measure(new Size(whole ? constraint.Width : half, double.PositiveInfinity));
            right?.Measure(new Size(half, double.PositiveInfinity));
            height += Math.Max(left.DesiredSize.Height, right?.DesiredSize.Height ?? 0);
        }
        return new Size(constraint.Width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (!_two) return base.ArrangeOverride(size);
        var half = Math.Max(0, (size.Width - Between) / 2);
        var y = 0.0;
        foreach (var (left, right, whole) in Lines())
        {
            var height = Math.Max(left.DesiredSize.Height, right?.DesiredSize.Height ?? 0);
            left.Arrange(new Rect(0, y, whole ? size.Width : half, height));
            right?.Arrange(new Rect(half + Between, y, half, height));
            y += height;
        }
        return size;
    }
}
