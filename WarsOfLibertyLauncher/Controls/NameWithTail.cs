using System.Windows;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A name and what goes right after it: the name takes what is left and is the one that gets cut, and the
/// tail follows it closely instead of standing at the far edge.
/// </summary>
public sealed class NameWithTail : Panel
{
    /// <summary>The tail takes what the name leaves, and never less than its own <c>MinWidth</c>.</summary>
    public bool TailFills { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count < 2) return default;
        UIElement name = InternalChildren[0], tail = InternalChildren[1];
        tail.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        name.Measure(new Size(System.Math.Max(0, availableSize.Width - tail.DesiredSize.Width), availableSize.Height));
        double wide = name.DesiredSize.Width + tail.DesiredSize.Width;
        return new Size(TailFills && !double.IsInfinity(availableSize.Width) ? System.Math.Max(wide, availableSize.Width) : wide,
            System.Math.Max(name.DesiredSize.Height, tail.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (InternalChildren.Count < 2) return finalSize;
        UIElement name = InternalChildren[0], tail = InternalChildren[1];
        double width = System.Math.Min(name.DesiredSize.Width, System.Math.Max(0, finalSize.Width - tail.DesiredSize.Width));
        name.Arrange(new Rect(0, 0, width, finalSize.Height));
        tail.Arrange(new Rect(width, 0, TailFills ? System.Math.Max(0, finalSize.Width - width) : tail.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
