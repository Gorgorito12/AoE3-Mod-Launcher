using System.Windows;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Lays a page out as a monitor at another scale would, whatever the scale of this one.</summary>
internal static class ScaledLayout
{
    /// <summary>
    /// The scale only reaches what is already on the page, and what a template builds later (a list's
    /// rows, a button's border) may keep the monitor's: so the page is laid out first, given the scale,
    /// and every piece measured again. Without this, an audit "at 125 %" can pass on a 175 % monitor
    /// having measured nothing at 125.
    /// </summary>
    internal static void Lay(UIElement host, double scale, double width, double height)
    {
        Pass();
        VisualTreeHelper.SetRootDpi((Visual)host, new DpiScale(scale, scale));
        MeasureAgain(host);
        Pass();
        Pass();

        void Pass()
        {
            host.Measure(new Size(width, height));
            host.Arrange(new Rect(0, 0, width, height));
            host.UpdateLayout();
        }
    }

    private static void MeasureAgain(DependencyObject under)
    {
        if (under is UIElement piece)
        {
            piece.InvalidateMeasure();
            piece.InvalidateArrange();
            piece.InvalidateVisual();
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++) MeasureAgain(VisualTreeHelper.GetChild(under, i));
    }
}
