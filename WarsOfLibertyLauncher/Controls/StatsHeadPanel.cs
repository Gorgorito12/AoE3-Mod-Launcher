using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The Statistics page's top line (design 144): what the page says on the left, wrapping in the room the
/// two pickers leave, and the pickers hard right. Where the text would be left with less than
/// <see cref="LeadLeast"/>, the pickers go under it.
///
/// <para>A <see cref="Grid"/> could do the first half only: with five mods installed the pickers took the
/// whole line and the title kept a sliver.</para>
/// </summary>
public sealed class StatsHeadPanel : Panel
{
    internal const double DefaultLeadLeast = 380;
    private const double Gap = 20, Between = 10;

    /// <summary>The least the text is left with before the pickers go under it. 0: whatever it asks for.</summary>
    public double LeadLeast { get; set; } = DefaultLeadLeast;

    /// <summary>Between the text and the pickers under it.</summary>
    public double Under { get; set; } = 12;

    /// <summary>The first child stands in the middle of the line instead of at its top.</summary>
    public bool Middle { get; set; }

    /// <summary>How wide the text gets, and whether the pickers go under it.</summary>
    internal static (double Lead, bool Under) Fit(double width, double pickers, double least = DefaultLeadLeast)
    {
        if (pickers <= 0 || double.IsInfinity(width)) return (width, false);
        double left = width - pickers - Gap;
        return left >= least ? (left, false) : (width, true);
    }

    private double _pickersWidth, _pickersHeight;
    private double _lead;
    private bool _under;

    private System.Collections.Generic.IEnumerable<UIElement> Pickers
        => InternalChildren.Cast<UIElement>().Skip(1).Where(c => c.Visibility != Visibility.Collapsed);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count == 0) return default;
        foreach (UIElement child in InternalChildren.Cast<UIElement>().Skip(1))
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        var pickers = Pickers.ToList();
        _pickersWidth = pickers.Sum(c => c.DesiredSize.Width) + Between * System.Math.Max(0, pickers.Count - 1);
        _pickersHeight = pickers.Count == 0 ? 0 : pickers.Max(c => c.DesiredSize.Height);
        // Two pickers that do not fit side by side: one under the other.
        if (pickers.Count > 1 && _pickersWidth > availableSize.Width)
            _pickersHeight = pickers.Sum(c => c.DesiredSize.Height) + Between * (pickers.Count - 1);

        var first = InternalChildren[0];
        double least = LeadLeast;
        if (least <= 0)
        {
            // Its own width on one line: beside it only if that fits.
            first.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            least = first.DesiredSize.Width;
        }
        var (lead, under) = Fit(availableSize.Width, _pickersWidth, least);
        _under = under;
        _lead = lead;
        first.Measure(new Size(lead, double.PositiveInfinity));
        double height = under
            ? first.DesiredSize.Height + Under + _pickersHeight
            : System.Math.Max(first.DesiredSize.Height, _pickersHeight);
        double width = double.IsInfinity(availableSize.Width)
            ? first.DesiredSize.Width + Gap + _pickersWidth
            : availableSize.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (InternalChildren.Count == 0) return finalSize;
        var first = InternalChildren[0];
        var pickers = Pickers.ToList();
        if (_under)
        {
            first.Arrange(new Rect(0, 0, finalSize.Width, first.DesiredSize.Height));
            double top = first.DesiredSize.Height + Under, x = 0;
            bool stacked = _pickersWidth > finalSize.Width;
            foreach (var picker in pickers)
            {
                picker.Arrange(new Rect(x, top, System.Math.Min(picker.DesiredSize.Width, finalSize.Width), picker.DesiredSize.Height));
                if (stacked) top += picker.DesiredSize.Height + Between;
                else x += picker.DesiredSize.Width + Between;
            }
            return finalSize;
        }

        double lead = _pickersWidth <= 0 ? finalSize.Width : System.Math.Min(_lead, finalSize.Width);
        first.Arrange(new Rect(0, Middle ? System.Math.Max(0, (finalSize.Height - first.DesiredSize.Height) / 2) : 0,
            lead, first.DesiredSize.Height));
        double left = finalSize.Width - _pickersWidth;
        foreach (var picker in pickers)
        {
            double y = Middle ? System.Math.Max(0, (finalSize.Height - picker.DesiredSize.Height) / 2) : 0;
            picker.Arrange(new Rect(left, y, picker.DesiredSize.Width, picker.DesiredSize.Height));
            left += picker.DesiredSize.Width + Between;
        }
        return finalSize;
    }
}
