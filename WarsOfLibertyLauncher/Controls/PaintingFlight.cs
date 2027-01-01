using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The painting on its way from the strip behind a medal to the whole window, or back (design 169 B). It is a
/// copy over everything, laid out once at its final size: only its transform, its clip and its opacity move,
/// so no step measures the window. While it is there nothing under it can be pressed.
/// </summary>
internal sealed class PaintingFlight : Grid
{
    /// <summary>Where a painting is: its box in the window and the part of the picture it shows, as shares.</summary>
    internal readonly record struct Place(Rect Box, Rect Share, double Corner);

    private static readonly KeySpline Curve = new(.3, .7, .2, 1);

    internal const double Milliseconds = 340;

    private readonly Action _done;
    private bool _over;

    /// <param name="small">The strip, or the thumbnail.</param>
    /// <param name="whole">The painting whole, in the painting's view.</param>
    /// <param name="grey">The picture as the strip has it, when that one is not in colour.</param>
    internal PaintingFlight(BitmapSource colour, BitmapSource? grey, Place small, Rect whole, bool opening, double milliseconds, Action done)
    {
        _done = done;
        Background = Brushes.Transparent;
        var time = TimeSpan.FromMilliseconds(milliseconds);

        var (scale, at, cut) = Fit(small, whole);
        var clip = new RectangleGeometry(cut) { RadiusX = small.Corner / scale, RadiusY = small.Corner / scale };
        var size = new ScaleTransform(scale, scale);
        var place = new TranslateTransform(at.X, at.Y);
        var copy = new Grid
        {
            Width = whole.Width, Height = whole.Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Clip = clip, RenderTransform = new TransformGroup { Children = { size, place } }, IsHitTestVisible = false,
        };
        if (grey != null) copy.Children.Add(Picture(grey));
        var painted = Picture(colour);
        copy.Children.Add(painted);
        Children.Add(copy);

        void Move(IAnimatable what, DependencyProperty property, double strip, double open)
            => what.BeginAnimation(property, Along(opening ? strip : open, opening ? open : strip, time));
        Move(size, ScaleTransform.ScaleXProperty, scale, 1);
        Move(size, ScaleTransform.ScaleYProperty, scale, 1);
        Move(place, TranslateTransform.XProperty, at.X, whole.X);
        Move(place, TranslateTransform.YProperty, at.Y, whole.Y);
        Move(clip, RectangleGeometry.RadiusXProperty, small.Corner / scale, 0);
        Move(clip, RectangleGeometry.RadiusYProperty, small.Corner / scale, 0);
        if (grey != null) Move(painted, OpacityProperty, 0, 1);
        var all = new Rect(0, 0, whole.Width, whole.Height);
        var cutting = new RectAnimationUsingKeyFrames { Duration = time };
        cutting.KeyFrames.Add(new DiscreteRectKeyFrame(opening ? cut : all, KeyTime.FromPercent(0)));
        cutting.KeyFrames.Add(new SplineRectKeyFrame(opening ? all : cut, KeyTime.FromPercent(1), Curve));
        clip.BeginAnimation(RectangleGeometry.RectProperty, cutting);

        // It shows over the strip it leaves in the first fifth, and goes in the last third on the way back.
        var showing = new DoubleAnimationUsingKeyFrames { Duration = time };
        showing.KeyFrames.Add(new LinearDoubleKeyFrame(opening ? 0 : 1, KeyTime.FromPercent(0)));
        showing.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(opening ? .22 : .65)));
        showing.KeyFrames.Add(new LinearDoubleKeyFrame(opening ? 1 : 0, KeyTime.FromPercent(1)));
        showing.Completed += (_, _) => Over();
        copy.BeginAnimation(OpacityProperty, showing);
    }

    private void Over()
    {
        if (_over) return;
        _over = true;
        _done();
    }

    /// <summary>The scale, the place and the cut that put the whole picture over what the small one shows.</summary>
    internal static (double Scale, Point At, Rect Cut) Fit(Place small, Rect whole)
    {
        double scale = small.Box.Width / (small.Share.Width * whole.Width);
        var cut = new Rect(small.Share.X * whole.Width, small.Share.Y * whole.Height, small.Share.Width * whole.Width, small.Share.Height * whole.Height);
        return (scale, new Point(small.Box.X - cut.X * scale, small.Box.Y - cut.Y * scale), cut);
    }

    /// <summary>A picture whole in the middle of a box.</summary>
    internal static Rect Whole(Rect box, double aspect)
    {
        double width = Math.Min(box.Width, box.Height * aspect), height = width / aspect;
        return new Rect(box.X + (box.Width - width) / 2, box.Y + (box.Height - height) / 2, width, height);
    }

    private static Image Picture(BitmapSource source) => new() { Source = source, Stretch = Stretch.Fill };

    private static DoubleAnimationUsingKeyFrames Along(double from, double to, TimeSpan time)
    {
        var move = new DoubleAnimationUsingKeyFrames { Duration = time };
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromPercent(0)));
        move.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromPercent(1), Curve));
        return move;
    }
}
