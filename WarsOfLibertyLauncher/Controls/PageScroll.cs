using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// How a long page moves (design 157): the wheel, the click beside the thumb, and when "back to the top" is
/// offered. One place, so the profile and Ranking's Matches move alike.
///
/// <para>WPF brings 48 px down with every message of the wheel, whatever Windows is set to: a hundred and
/// thirty notches from one end of a game's medals to the other, and jumps with a touchpad, which sends many
/// small ones.</para>
/// </summary>
public static class PageScroll
{
    /// <summary>What one of the lines of Windows' own setting ("3 lines a notch") is worth here.</summary>
    internal const double Line = 40;

    // ---------------------------------------------------------------- the sums

    /// <summary>Where the page goes with one message of the wheel.</summary>
    /// <param name="delta">120 for a notch, less from a touchpad; positive goes up.</param>
    /// <param name="lines">Windows' setting: lines a notch, 0 for none, negative for a screen at a time.</param>
    public static double Offset(double from, int delta, int lines, double viewport, double end)
        => Math.Clamp(from - delta / 120.0 * (lines < 0 ? viewport : lines * Line), 0, Math.Max(0, end));

    /// <summary>"Back to the top" is there once the reader is more than a screen down.</summary>
    public static bool ShowsTop(double offset, double viewport) => viewport > 0 && offset > viewport;

    // ---------------------------------------------------------------- the wheel, on a ScrollViewer

    public static readonly DependencyProperty WheelProperty = DependencyProperty.RegisterAttached(
        "Wheel", typeof(bool), typeof(PageScroll), new PropertyMetadata(false, (d, e) =>
        {
            if (d is not ScrollViewer page) return;
            page.PreviewMouseWheel -= OnWheel;
            page.ScrollChanged -= OnScrolled;
            if (e.NewValue is not true) return;
            // The preview, because a ScrollViewer marks the wheel as its own before anybody else hears it.
            page.PreviewMouseWheel += OnWheel;
            page.ScrollChanged += OnScrolled;
        }));

    public static bool GetWheel(DependencyObject d) => (bool)d.GetValue(WheelProperty);

    public static void SetWheel(DependencyObject d, bool value) => d.SetValue(WheelProperty, value);

    /// <summary>Where the page is on its way to. VerticalOffset only moves with the next layout, and a wheel
    /// spun fast sends several messages before it: without this all but one of them would be lost.</summary>
    private static readonly DependencyProperty GoingToProperty = DependencyProperty.RegisterAttached(
        "GoingTo", typeof(double), typeof(PageScroll), new PropertyMetadata(double.NaN));

    private static void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender)) ((ScrollViewer)sender).ClearValue(GoingToProperty);
    }

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var page = (ScrollViewer)sender;
        if (e.Handled || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        if (!IsForThePage(page, e.OriginalSource as DependencyObject, e.Delta)) return;
        double going = (double)page.GetValue(GoingToProperty);
        double from = double.IsNaN(going) ? page.VerticalOffset : going;
        double to = Offset(from, e.Delta, SystemParameters.WheelScrollLines, page.ViewportHeight, page.ScrollableHeight);
        e.Handled = true;
        if (to == from) return;
        page.SetValue(GoingToProperty, to);
        page.ScrollToVerticalOffset(to);
    }

    /// <summary>
    /// Not when a list inside the page can still move that way, and not from a menu or a drop-down open over
    /// it: those are in a window of their own, so going up from them never reaches the page.
    /// </summary>
    internal static bool IsForThePage(ScrollViewer page, DependencyObject? over, int delta)
    {
        for (var at = over; at != null; at = Above(at))
        {
            if (ReferenceEquals(at, page)) return true;
            if (at is ScrollViewer list && (delta < 0 ? list.VerticalOffset < list.ScrollableHeight : list.VerticalOffset > 0)) return false;
        }
        return false;
    }

    private static DependencyObject? Above(DependencyObject at)
        => at is Visual ? VisualTreeHelper.GetParent(at) : at is ContentElement ? LogicalTreeHelper.GetParent(at) : null;

    // ---------------------------------------------------------------- the click, on a ScrollBar

    public static readonly DependencyProperty JumpProperty = DependencyProperty.RegisterAttached(
        "Jump", typeof(bool), typeof(PageScroll), new PropertyMetadata(false, (d, e) =>
        {
            if (d is not ScrollBar bar) return;
            bar.PreviewMouseLeftButtonDown -= OnPressed;
            if (e.NewValue is true) bar.PreviewMouseLeftButtonDown += OnPressed;
        }));

    public static bool GetJump(DependencyObject d) => (bool)d.GetValue(JumpProperty);

    public static void SetJump(DependencyObject d, bool value) => d.SetValue(JumpProperty, value);

    private static void OnPressed(object sender, MouseButtonEventArgs e)
    {
        var bar = (ScrollBar)sender;
        if (TrackOf(bar) is not { Thumb: { } thumb } track) return;
        // On the thumb itself it is grabbed where it is.
        for (var at = e.OriginalSource as DependencyObject; at != null && !ReferenceEquals(at, bar); at = Above(at))
            if (ReferenceEquals(at, thumb)) return;
        e.Handled = true;
        JumpTo(bar, e.GetPosition(track));
        // The thumb is under the pointer now: it takes the press, so the same hold goes on dragging.
        thumb.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, MouseButton.Left, e.StylusDevice)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent,
            Source = thumb,
        });
    }

    /// <summary>Takes the page to where a point of the track stands, with the thumb centred on it.</summary>
    internal static void JumpTo(ScrollBar bar, Point onTrack)
    {
        if (TrackOf(bar) is not { } track) return;
        double value = track.ValueFromPoint(onTrack);
        if (!double.IsFinite(value)) return;
        if (bar.TemplatedParent is ScrollViewer page) page.ScrollToVerticalOffset(value);
        else bar.Value = value;
        bar.UpdateLayout();
    }

    private static Track? TrackOf(ScrollBar bar) => bar.Template?.FindName("PART_Track", bar) as Track;
}
