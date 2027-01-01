using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Going from one tab to another: the line under the tabs slides to the new one, and the page comes up
/// from the background in a tenth of a second.
///
/// <para>What fades is a veil over the page, never the page: an <c>Opacity</c> on it would take
/// ClearType away from every text for that moment. The veil takes no clicks, so nothing waits for it.</para>
///
/// <para>Both are finite and leave nothing behind: no clock, no transform, no veil.</para>
/// </summary>
internal static class TabMotion
{
    internal const int SlideMs = 170;
    internal const int VeilMs = WindowEntrance.FadeMs;

    /// <summary>How much of the page the veil hides when it starts. Not all of it: from there the change
    /// reads as a fade, and from 1 as a blink.</summary>
    internal const double VeilFrom = 0.75;

    /// <summary>The line's name in the tabs' templates (<c>NavTabButton</c>, <c>SubTabLine</c>).</summary>
    internal const string LineName = "line";

    /// <summary>
    /// Where the new tab's own line starts from, so that it is seen where the old one was: how far, and
    /// how wide. Null when there is nothing to travel.
    /// </summary>
    internal static (double Shift, double Scale)? Start(double fromX, double fromWidth, double toX, double toWidth)
        => fromWidth <= 0 || toWidth <= 0 || (fromX == toX && fromWidth == toWidth) ? null : (fromX - toX, fromWidth / toWidth);

    /// <summary>The line under <paramref name="to"/> arrives from under <paramref name="from"/>. Both are
    /// already in the row; which one is active is the caller's.</summary>
    internal static void Slide(FrameworkElement? from, Control to)
    {
        if (from == null || ReferenceEquals(from, to) || !from.IsVisible || !to.IsVisible || !WindowEntrance.Fades()) return;
        if (to.Template?.FindName(LineName, to) is not FrameworkElement line) return;
        if (Start(from.TranslatePoint(default, to).X, from.ActualWidth, 0, to.ActualWidth) is not { } start) return;

        var scale = new ScaleTransform(start.Scale, 1);
        var shift = new TranslateTransform(start.Shift, 0);
        line.RenderTransform = new TransformGroup { Children = { scale, shift } };
        var group = line.RenderTransform;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(start.Scale, 1));
        var travel = Ease(start.Shift, 0);
        travel.Completed += (_, _) =>
        {
            // Another change may have started meanwhile, and that one has its own transform.
            if (ReferenceEquals(line.RenderTransform, group)) line.ClearValue(UIElement.RenderTransformProperty);
        };
        shift.BeginAnimation(TranslateTransform.XProperty, travel);
    }

    /// <summary>The page under <paramref name="veil"/> has just been changed.</summary>
    internal static void Reveal(FrameworkElement veil)
    {
        if (veil.Parent is not FrameworkElement { IsVisible: true } || !WindowEntrance.Fades()) return;
        veil.BeginAnimation(UIElement.OpacityProperty, null);
        veil.Opacity = VeilFrom;
        veil.Visibility = Visibility.Visible;
        // After the page is laid out: begun now, a page that takes long to draw would eat the whole fade.
        veil.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            var fade = Ease(VeilFrom, 0, VeilMs);
            fade.Completed += (_, _) =>
            {
                if (veil.Opacity > 0.01) return; // a newer change has the veil
                veil.Visibility = Visibility.Collapsed;
                veil.BeginAnimation(UIElement.OpacityProperty, null);
            };
            veil.BeginAnimation(UIElement.OpacityProperty, fade);
        });
    }

    private static DoubleAnimation Ease(double from, double to, int ms = SlideMs) => new(from, to, TimeSpan.FromMilliseconds(ms))
    {
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
    };
}
