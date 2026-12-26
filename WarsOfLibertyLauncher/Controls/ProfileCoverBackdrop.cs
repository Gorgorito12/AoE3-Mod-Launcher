using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>A picture for the profile's cover, and which part of it to keep where it is cut.</summary>
/// <param name="File">Where it came from, to read it again larger in a large window; null when what is here is
/// already all there is.</param>
internal sealed record CoverPicture(BitmapSource Source, double FocusX, double FocusY, string? File = null);

/// <summary>
/// The profile's cover (design 158): behind the title bar, the header, the tabs and the start of the page, down
/// to six tenths of the window, where it is gone. The page scrolls over it and it stays still.
///
/// <para>It is ONE element that draws everything, kept as a bitmap: the page moves over it without any of it
/// being drawn again, and no text ever has it as an ancestor, which would cost the text its ClearType. What to
/// darken is decided by <see cref="ProfileCoverVeils"/>.</para>
/// </summary>
internal sealed class ProfileCoverBackdrop : FrameworkElement
{
    private static readonly Color Dark = Color.FromRgb(10, 18, 31);
    private static readonly ConditionalWeakTable<BitmapSource, ProfileCoverLight> Lights = new();

    private string? _key;
    private CoverPicture? _picture;
    private Color? _glow;
    private double _header, _tabs, _afterTabs;
    private ProfileShape _shape;
    private ProfileCoverWords? _words;
    private FrameworkElement? _nameSide, _rankSide, _badge, _tabRow;
    private bool _readingLarger;

    public ProfileCoverBackdrop()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SizeChanged += (_, _) => FindWords();
        Loaded += (_, _) => KeepAsBitmap(VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (IsLoaded) KeepAsBitmap(newDpi.DpiScaleX);
    }

    private void KeepAsBitmap(double scale)
    {
        if (CacheMode is BitmapCache kept && kept.RenderAtScale == scale) return;
        CacheMode = new BitmapCache(scale);
    }

    /// <summary>Nobody's page: nothing behind it.</summary>
    internal void Clear()
    {
        (_key, _picture, _glow) = (null, null, null);
        (_nameSide, _rankSide, _badge, _tabRow) = (null, null, null, null);
        InvalidateVisual();
    }

    /// <param name="key">What the cover depends on: with the same one, nothing is read or drawn again.</param>
    /// <param name="find">Reads the picture; null when there is none to draw.</param>
    /// <param name="glow">The rank's colour, under the badge; null for whoever's rank is not said.</param>
    /// <param name="tabs">The height of the strip of tabs.</param>
    internal void Show(string key, Func<CoverPicture?> find, Color? glow, ProfileShape shape, double header, double tabs)
    {
        if (key != _key)
        {
            _key = key;
            _picture = find();
            if (_picture?.Source is { IsDownloading: true } coming) coming.DownloadCompleted += (_, _) => InvalidateVisual();
        }
        else if ((_glow, _shape, _header, _tabs) == (glow, shape, header, tabs)) return;
        (_glow, _shape, _header, _tabs) = (glow, shape, header, tabs);
        _words = null;
        FindWords();
        InvalidateVisual();
    }

    /// <summary>The pieces of the header that have words: the veil behind them is as long as they are.</summary>
    /// <param name="nameSide">The name and what is under it, however wide its column is.</param>
    internal void FollowHeader(FrameworkElement nameSide, FrameworkElement? rankSide, FrameworkElement? badge)
    {
        (_nameSide, _rankSide, _badge) = (nameSide, rankSide, badge);
        foreach (var piece in new[] { nameSide, rankSide, badge })
            if (piece != null) piece.SizeChanged += (_, _) => FindWords();
    }

    /// <param name="after">The gap the last tab leaves after it.</param>
    internal void FollowTabs(FrameworkElement row, double after)
    {
        (_tabRow, _afterTabs) = (row, after);
        row.SizeChanged += (_, _) => FindWords();
    }

    /// <summary>
    /// Asked after a layout pass has placed them. It only ever draws this element again, whose size does not
    /// depend on its drawing, so it can never start another pass of the page.
    /// </summary>
    private void FindWords()
    {
        if (ActualWidth <= 0 || _key == null) return;
        // Where a piece's words end: its own width may be the whole column's.
        double End(FrameworkElement? piece) => Placed(piece) is { } at
            ? at.X + Math.Max(0, piece!.DesiredSize.Width - piece.Margin.Left - piece.Margin.Right) : double.NaN;
        var rank = Placed(_rankSide);
        var now = ProfileCoverWords.Drawn(ActualWidth, _header, _shape.Tall, _shape.OneColumn).Reach(
            End(_nameSide), End(_tabRow) - _afterTabs, rank?.X ?? double.NaN, Placed(_badge)?.X ?? double.NaN, rank?.Y ?? double.NaN);
        if (_words == now) return;
        _words = now;
        InvalidateVisual();
    }

    private Point? Placed(FrameworkElement? piece)
        => piece is { ActualWidth: > 0 } && VisualTreeHelper.GetParent(this) is Visual root && root.IsAncestorOf(piece)
            ? piece.TransformToAncestor(root).Transform(new Point()) : null;

    /// <summary>What the last drawing used, for the tests.</summary>
    internal (ProfileCoverVeils Veils, ProfileCoverWords Words, double Foot, Color? Glow)? Drawn { get; private set; }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        Drawn = null;
        if (width <= 0 || height <= 0 || _key == null) return;
        double under = _header + _tabs, foot = ProfileCoverVeils.Foot(under, height);
        var words = _words ?? ProfileCoverWords.Drawn(width, _header, _shape.Tall, _shape.OneColumn);
        var picture = _picture is { Source.IsDownloading: false } ready ? ready : null;
        var veils = ProfileCoverVeils.For(picture == null ? null : LightOf(picture.Source),
            picture?.FocusX ?? .5, picture?.FocusY ?? .5, width, _header, under, foot, words);
        Drawn = (veils, words, foot, _glow);

        var all = new Rect(0, 0, width, foot);
        dc.PushOpacityMask(Down(ProfileCoverVeils.PictureShare(under, foot), foot, Colors.Black));
        if (picture != null)
        {
            var brush = new ImageBrush(picture.Source)
            {
                Stretch = Stretch.Fill,
                Viewbox = ScenePicture.Window((double)picture.Source.PixelWidth / picture.Source.PixelHeight, width / foot, picture.FocusX, picture.FocusY),
            };
            if (brush.CanFreeze) brush.Freeze();
            dc.DrawRectangle(brush, null, all);
            ReadLargerIfBlurred(picture, width, foot);
        }
        if (_glow is { } glow) dc.DrawRectangle(Glow(glow, new Point(width - 192, _header - 54)), null, all);
        dc.DrawRectangle(Across(veils.FromLeft(words), width), null, all);
        dc.DrawRectangle(Down(ProfileCoverVeils.FromTitle, foot, Dark), null, all);
        dc.DrawRectangle(Down(veils.FromTabs(_header, under), foot, Dark), null, all);
        var behindRank = new Rect(0, 0, width, under);
        dc.PushOpacityMask(Down(ProfileCoverVeils.RightShare(words, _header, _shape.Tall), under, Colors.Black));
        dc.DrawRectangle(Across(veils.FromRight(words), width), null, behindRank);
        dc.Pop();
        dc.Pop();
    }

    private static Brush Across(IReadOnlyList<VeilStop> stops, double width) => Line(stops, width, Dark, new Point(width, 0));

    private static Brush Down(IReadOnlyList<VeilStop> stops, double height, Color color) => Line(stops, height, color, new Point(0, height));

    private static Brush Line(IReadOnlyList<VeilStop> stops, double length, Color color, Point end)
    {
        var points = new GradientStopCollection();
        foreach (var stop in ProfileCoverVeils.Within(stops, length))
            points.Add(new GradientStop(Color.FromArgb((byte)Math.Round(stop.Dark * 255), color.R, color.G, color.B), stop.At / length));
        var brush = new LinearGradientBrush(points, new Point(0, 0), end) { MappingMode = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }

    private static Brush Glow(Color color, Point centre)
    {
        var brush = new RadialGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(0x4D, color.R, color.G, color.B), 0), new(Color.FromArgb(0, color.R, color.G, color.B), .7),
        })
        {
            MappingMode = BrushMappingMode.Absolute, Center = centre, GradientOrigin = centre, RadiusX = 420, RadiusY = 260,
        };
        brush.Freeze();
        return brush;
    }

    // ---------------------------------------------------------------- the picture

    /// <summary>Read once for each picture, however many times it is drawn.</summary>
    internal static ProfileCoverLight LightOf(BitmapSource source) => Lights.GetValue(source, picture =>
    {
        BitmapSource plain = picture.Format == PixelFormats.Bgr32 || picture.Format == PixelFormats.Bgra32
            ? picture : new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
        int stride = plain.PixelWidth * 4;
        var pixels = new byte[stride * plain.PixelHeight];
        plain.CopyPixels(pixels, stride, 0);
        return ProfileCoverLight.FromPixels(pixels, plain.PixelWidth, plain.PixelHeight, stride);
    });

    /// <summary>The widest a cover is read: a 4K picture in a maximized window is not kept whole.</summary>
    internal const int Widest = 2560;

    /// <summary>
    /// What every window shares is 1280 wide, and in a maximized window that is stretched. The file is read
    /// again at its own size, once, away from the page, and only this window keeps it.
    /// </summary>
    private void ReadLargerIfBlurred(CoverPicture picture, double width, double foot)
    {
        if (picture.File is not { } file || _readingLarger) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double stretched = Math.Max(width * scale / picture.Source.PixelWidth, foot * scale / picture.Source.PixelHeight);
        if (stretched <= 1.05) return;
        _readingLarger = true;
        _ = ReadLargerAsync(picture, file);
    }

    private async Task ReadLargerAsync(CoverPicture picture, string file)
    {
        BitmapSource? larger = null;
        try { larger = await Task.Run(() => ReadWhole(file, picture.Source.PixelWidth)); }
        catch (Exception ex) { DiagnosticLog.Write($"Profile cover: '{file}' could not be read at its own size: {ex.Message}"); }
        _readingLarger = false;
        // Another cover was put up meanwhile.
        if (!ReferenceEquals(_picture, picture)) return;
        _picture = picture with { Source = larger ?? picture.Source, File = null };
        if (larger != null) InvalidateVisual();
    }

    /// <summary>Null when the file is no wider than what is already here.</summary>
    internal static BitmapSource? ReadWhole(string file, int than)
    {
        var where = new Uri(file, UriKind.RelativeOrAbsolute);
        if (OwnWidth(where) is var own && own <= than) return null;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        if (own > Widest) bitmap.DecodePixelWidth = Widest;
        bitmap.UriSource = where;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static int OwnWidth(Uri where)
    {
        if (where.IsAbsoluteUri && where.Scheme == "pack")
            return BitmapFrame.Create(where, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth;
        // By its stream: read by its address the file stays open, and the catalog could not replace it.
        using var file = System.IO.File.OpenRead(where.IsAbsoluteUri ? where.LocalPath : where.OriginalString);
        return BitmapFrame.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth;
    }
}
