using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The paintings of <see cref="AchievementArt"/> as bitmaps, already in the light the design gives
/// them: a little brighter inside an earned coin, dark and grey for a medal not won yet. WPF has no
/// such filters, so the pixels are worked out once.
///
/// <para>The cache holds them weakly: they are only on screen while the medals are, and sixteen
/// paintings are several megabytes.</para>
/// </summary>
internal static class AchievementPictures
{
    /// <summary>The height the files have; a band never asks for more.</summary>
    internal const int FileHeight = 600;

    private static readonly ConcurrentDictionary<(string Id, bool Earned, int Height, bool Coin), WeakReference<BitmapSource>> Cache = new();

    /// <summary>The square that fills a coin <paramref name="pixels"/> across, or null when the medal
    /// has no painting or its file cannot be read.</summary>
    internal static BitmapSource? Coin(string? id, bool earned, int pixels)
        => AchievementArt.Of(id) is { } art
            ? Get(id!, earned, Math.Min(FileHeight, (int)Math.Ceiling(pixels / art.Diameter)), coin: true)
            : null;

    /// <summary>The whole painting, <paramref name="pixels"/> high, for the scene behind a medal.</summary>
    internal static BitmapSource? Scene(string? id, bool earned, int pixels)
        => AchievementArt.Of(id) != null ? Get(id!, earned, Math.Min(FileHeight, pixels), coin: false) : null;

    private static BitmapSource? Get(string id, bool earned, int height, bool coin)
    {
        var key = (id, earned, height, coin);
        if (Cache.TryGetValue(key, out var held) && held.TryGetTarget(out var found)) return found;
        try
        {
            var made = Make(AchievementArt.Of(id)!, earned, height, coin);
            Cache[key] = new WeakReference<BitmapSource>(made);
            return made;
        }
        catch (Exception ex)
        {
            Services.DiagnosticLog.Write($"Achievements: the painting of '{id}' could not be read: {ex.Message}");
            return null;
        }
    }

    /// <summary>The laurels' files are this many pixels square.</summary>
    internal const int LaurelSide = 480;

    /// <summary>The laurel <paramref name="name"/> (<see cref="Medal.LaurelOf"/>), <paramref name="pixels"/>
    /// across, or null when its file cannot be read: the medal is then drawn without it. Not kept here,
    /// because each one is drawn once into the medal's own bitmap.</summary>
    internal static BitmapSource? Laurel(string name, int pixels)
    {
        try
        {
            return Load("Laurels/" + name + ".png", Math.Min(LaurelSide, pixels));
        }
        catch (Exception ex)
        {
            Services.DiagnosticLog.Write($"Achievements: the laurel '{name}' could not be read: {ex.Message}");
            return null;
        }
    }

    private static BitmapImage Load(string path, int height)
    {
        var file = new BitmapImage();
        file.BeginInit();
        file.CacheOption = BitmapCacheOption.OnLoad;
        file.UriSource = new Uri("pack://application:,,,/Aoe3ModLauncher;component/Assets/Achievements/" + path);
        file.DecodePixelHeight = height;
        file.EndInit();
        file.Freeze();
        return file;
    }

    private static BitmapSource Make(AchievementPainting art, bool earned, int height, bool coin)
    {
        var file = Load("Art/" + art.File, height);

        BitmapSource picture = file;
        if (coin)
        {
            int side = Math.Min((int)Math.Round(art.Diameter * file.PixelHeight), Math.Min(file.PixelWidth, file.PixelHeight));
            int x = Math.Clamp((int)Math.Round(art.CentreX * file.PixelWidth - side / 2.0), 0, file.PixelWidth - side);
            int y = Math.Clamp((int)Math.Round(art.CentreY * file.PixelHeight - side / 2.0), 0, file.PixelHeight - side);
            picture = new CroppedBitmap(file, new Int32Rect(x, y, side, side));
            picture.Freeze();
        }

        // The design's CSS filters. An earned scene is the painting as it is.
        if (earned) return coin ? Colours(picture, 1.12, 1.06, 1.1) : picture;
        return Greys(picture, coin ? 0.5 : 0.45, 0.92);
    }

    /// <summary>CSS <c>brightness() contrast() saturate()</c>, in that order.</summary>
    private static BitmapSource Colours(BitmapSource source, double brightness, double contrast, double saturation)
    {
        var (data, w, h) = Read(source, PixelFormats.Bgr32, 4);
        for (int i = 0; i < data.Length; i += 4)
        {
            double b = Lit(data[i]), g = Lit(data[i + 1]), r = Lit(data[i + 2]);
            double grey = 0.213 * r + 0.715 * g + 0.072 * b;
            data[i] = Byte(grey + (b - grey) * saturation);
            data[i + 1] = Byte(grey + (g - grey) * saturation);
            data[i + 2] = Byte(grey + (r - grey) * saturation);
        }
        return Frozen(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, data, w * 4));

        double Lit(byte v) => Math.Clamp((Math.Min(1, v / 255.0 * brightness) - 0.5) * contrast + 0.5, 0, 1);
    }

    /// <summary>CSS <c>grayscale(1) brightness() contrast()</c>, kept as one byte a pixel.</summary>
    private static BitmapSource Greys(BitmapSource source, double brightness, double contrast)
    {
        var (data, w, h) = Read(source, PixelFormats.Bgr32, 4);
        int stride = (w + 3) & ~3;
        var grey = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                double v = (0.0722 * data[i] + 0.7152 * data[i + 1] + 0.2126 * data[i + 2]) / 255 * brightness;
                grey[y * stride + x] = Byte((v - 0.5) * contrast + 0.5);
            }
        }
        return Frozen(BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, grey, stride));
    }

    private static (byte[] Data, int Width, int Height) Read(BitmapSource source, PixelFormat format, int bytes)
    {
        var converted = new FormatConvertedBitmap(source, format, null, 0);
        var data = new byte[converted.PixelWidth * converted.PixelHeight * bytes];
        converted.CopyPixels(data, converted.PixelWidth * bytes, 0);
        return (data, converted.PixelWidth, converted.PixelHeight);
    }

    private static BitmapSource Frozen(BitmapSource bitmap)
    {
        bitmap.Freeze();
        return bitmap;
    }

    private static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
}

/// <summary>
/// A picture that covers its box and keeps the part the design points at — CSS's
/// <c>background: … X% Y% / cover</c>. An <c>ImageBrush</c> can only align to an edge or the middle,
/// and the scenes of the war medals are framed on their fighters.
/// </summary>
internal sealed class ScenePicture : FrameworkElement
{
    private readonly BitmapSource _source;
    private readonly double _focusX, _focusY;
    private readonly CornerRadius _corners;

    internal ScenePicture(BitmapSource source, double focusX, double focusY, CornerRadius corners)
    {
        (_source, _focusX, _focusY, _corners) = (source, focusX, focusY, corners);
        IsHitTestVisible = false;
        // A mod's picture may still be on its way: it has no size until it lands.
        if (source.IsDownloading) source.DownloadCompleted += (_, _) => InvalidateVisual();
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    /// <summary>The part of the picture shown in a box of this shape, as shares of its size.</summary>
    internal static Rect Window(double pictureAspect, double boxAspect, double focusX, double focusY)
    {
        double w = 1, h = 1;
        if (pictureAspect > boxAspect) w = boxAspect / pictureAspect;
        else h = pictureAspect / boxAspect;
        return new Rect((1 - w) * focusX, (1 - h) * focusY, w, h);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0 || _source.IsDownloading) return;
        var brush = new ImageBrush(_source)
        {
            Stretch = Stretch.Fill,
            Viewbox = Window((double)_source.PixelWidth / _source.PixelHeight, w / h, _focusX, _focusY),
        };
        if (brush.CanFreeze) brush.Freeze();
        // Only the top corners are ever round: the scene fades out at its foot.
        double r = _corners.TopLeft;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(0, h), true, true);
            g.LineTo(new Point(0, r), false, false);
            g.ArcTo(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(w - r, 0), false, false);
            g.ArcTo(new Point(w, r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(w, h), false, false);
        }
        shape.Freeze();
        dc.DrawGeometry(brush, null, shape);
    }
}
