using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The chassis of a dialog about one mod (designs 74-76): its image as a strip that fades into the
/// navy, the glow of its colour, its icon and tint in the title bar, and its colour on the action
/// (BASE.md). Added at construction rather than repeated in each XAML, and a no-op with no mod
/// selected, which is what a test host has.
/// </summary>
internal static class ModDialogChrome
{
    private const double StripHeight = 300;

    /// <summary>The mod the Library is showing, set by MainWindow.</summary>
    public static ModProfile? Current { get; set; }

    public static LauncherConfig? Config { get; set; }

    public static void Attach(Window window, TitleBar bar)
    {
        if (Current is not { } mod || Config is not { } config || window.Content is not Grid root) return;

        var accent = ModTheme.AccentOf(mod.AccentColor, config.UseModColor);
        var rows = System.Math.Max(1, root.RowDefinitions.Count);

        var image = config.ShowModImage ? MainWindow.TryLoadTileImage(mod.ResolveHeroSources().FirstOrDefault(), MainWindow.StripDecodeWidth) : null;
        if (image != null)
        {
            var strip = image.Clone();
            strip.AlignmentY = AlignmentY.Top;
            root.Children.Insert(0, Layer(new Border { Height = StripHeight, VerticalAlignment = VerticalAlignment.Top, Background = strip }, rows));
        }
        var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x47, 0x0F, 0x1C, 0x2E), 0));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xCC, 0x0F, 0x1C, 0x2E), .6));
        fade.GradientStops.Add(new GradientStop(Color.FromRgb(0x0F, 0x1C, 0x2E), 1));
        var at = image != null ? 1 : 0;
        root.Children.Insert(at, Layer(new Rectangle { Height = StripHeight, VerticalAlignment = VerticalAlignment.Top, Fill = fade }, rows));
        if (image != null) root.Children.Insert(++at, Layer(AcrossVeil(StripHeight), rows));
        // This mod's colour, not the Library's: a dialog can be about another mod than the one
        // on screen, and the install dialog usually is.
        var glow = new RadialGradientBrush
        {
            Center = new Point(.88, 0),
            GradientOrigin = new Point(.88, 0),
            RadiusX = .9,
            RadiusY = .66,
        };
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x4D, accent.R, accent.G, accent.B), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), .7));
        root.Children.Insert(at + 1, Layer(new Rectangle { Fill = glow }, rows));

        // The cards frost over the image in the prototype. Blurring live behind a dialog is what
        // the base forbids, so over an image the glass is simply denser.
        if (image != null) window.Resources["GlassPanel"] = new SolidColorBrush(Color.FromArgb(0xCC, 0x0A, 0x13, 0x21));

        bar.Background = new SolidColorBrush(GlassTheme.ModBar(accent, config.GlassLevel));
        if (MainWindow.TryLoadTileImage(mod.ResolveIconSource()) is { } icon) bar.TitleIcon = icon.ImageSource;

        // Whatever the dialog paints with the action blue takes the mod's colour here, and nowhere
        // else: a resource in the window wins over the application's.
        TintPrimary(window, accent);
    }

    /// <summary>
    /// The chassis of a creation window (88, 81): the same pieces as <see cref="Attach"/> with the
    /// numbers those two designs draw, for a mod picked INSIDE the window. So it can run again: it
    /// takes down what the previous mod put up.
    /// </summary>
    /// <param name="topGlow">The tournament window's look (81): the image from its top edge, a
    /// shorter fade and the colour in the top corner, where the room window has it lower down.</param>
    internal static Color AttachPicked(Window window, TitleBar bar, Grid root, ModProfile mod, double width, bool topGlow = false)
    {
        foreach (var old in root.Children.OfType<FrameworkElement>().Where(c => ReferenceEquals(c.Tag, PickedLayer)).ToList())
            root.Children.Remove(old);

        var accent = Config is { } settings
            ? ModTheme.AccentOf(mod.AccentColor, settings.UseModColor)
            : Color.FromRgb(0x2F, 0x7F, 0xE0);
        var rows = System.Math.Max(1, root.RowDefinitions.Count);
        var at = 0;
        void Add(FrameworkElement layer)
        {
            layer.Tag = PickedLayer;
            root.Children.Insert(at++, Layer(layer, rows));
        }

        var image = Config?.ShowModImage == true
            ? MainWindow.TryLoadTileImage(mod.ResolveHeroSources().FirstOrDefault(), MainWindow.StripDecodeWidth)
            : null;
        if (image != null)
        {
            var strip = image.Clone();
            strip.Stretch = Stretch.Fill;
            if (strip.ImageSource is System.Windows.Media.Imaging.BitmapSource { PixelWidth: > 0 } source)
                strip.Viewbox = HeroCover.Viewbox(source.PixelWidth, source.PixelHeight, width, StripHeight, topGlow ? 0 : .3);
            Add(new Border { Height = StripHeight, VerticalAlignment = VerticalAlignment.Top, Background = strip });

            // The frost of the cards, as the Library does it: the image blurred once and shown only
            // where a card lies (FrostCards). A live blur behind a dialog is what the base forbids.
            if (GlassTheme.Normalize(Config?.GlassLevel) != GlassTheme.Solid
                && MainWindow.BuildBlurredCover(image.ImageSource) is { } blurred)
            {
                blurred.Viewbox = strip.Viewbox;
                var frost = new Border { Height = StripHeight, VerticalAlignment = VerticalAlignment.Top, Background = blurred, Clip = Geometry.Empty };
                frost.Name = FrostName;
                Add(frost);
            }
        }
        var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fade.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(topGlow ? 0x47 : 0x59), 0x0F, 0x1C, 0x2E), 0));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(topGlow ? 0xCC : 0xC7), 0x0F, 0x1C, 0x2E), topGlow ? .6 : .55));
        fade.GradientStops.Add(new GradientStop(Color.FromRgb(0x0F, 0x1C, 0x2E), 1));
        Add(new Rectangle { Height = StripHeight + 2, VerticalAlignment = VerticalAlignment.Top, Fill = fade });
        if (image != null) Add(AcrossVeil(StripHeight + 2));

        // Mapped in pixels and given no height of its own: this layer spans the window, so a Height
        // here would be a floor under a SizeToContent window (580 px, more than a 1v1 form needs).
        var center = new Point((topGlow ? .88 : .8) * width, 0);
        var glow = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = center,
            GradientOrigin = center,
            RadiusX = topGlow ? 520 : .6 * width,
            RadiusY = topGlow ? 340 : 216,
        };
        glow.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(topGlow ? 0x4D : 0x42), accent.R, accent.G, accent.B), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), topGlow ? .7 : .72));
        Add(new Rectangle { Margin = new Thickness(0, topGlow ? 0 : 220, 0, 0), Fill = glow, IsHitTestVisible = false });

        if (Config is { } config) bar.Background = new SolidColorBrush(GlassTheme.ModBar(accent, config.GlassLevel));
        if (MainWindow.TryLoadTileImage(mod.ResolveIconSource()) is { } icon) bar.TitleIcon = icon.ImageSource;
        TintPrimary(window, accent);
        return accent;
    }

    /// <summary>The picture of a window that can be resized, per root, so it is taken down and redone.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Grid, SizeChangedEventHandler> RoomResize = new();

    private const double RoomStripHeight = 340;

    /// <summary>
    /// The chassis of the room window (87, 85): the mod's image behind the bar, the fades that
    /// sink it into the navy, the colour's glow. Unlike <see cref="AttachPicked"/> the window
    /// resizes, so the crop is worked out again on each size: one brush property, nothing else.
    /// </summary>
    internal static Color AttachRoom(Window window, TitleBar bar, Grid root, ModProfile mod)
    {
        foreach (var old in root.Children.OfType<FrameworkElement>().Where(c => ReferenceEquals(c.Tag, PickedLayer)).ToList())
            root.Children.Remove(old);
        if (RoomResize.TryGetValue(root, out var previous))
        {
            root.SizeChanged -= previous;
            RoomResize.Remove(root);
        }

        var accent = Config is { } settings
            ? ModTheme.AccentOf(mod.AccentColor, settings.UseModColor)
            : Color.FromRgb(0x2F, 0x7F, 0xE0);
        var rows = System.Math.Max(1, root.RowDefinitions.Count);
        var at = 0;
        void Add(FrameworkElement layer)
        {
            layer.Tag = PickedLayer;
            root.Children.Insert(at++, Layer(layer, rows));
        }

        var image = Config?.ShowModImage == true
            ? MainWindow.TryLoadTileImage(mod.ResolveHeroSources().FirstOrDefault(), MainWindow.StripDecodeWidth)
            : null;
        // A picture still downloading is an unfrozen brush, which belongs to the thread that asked
        // for it first. The launcher has one UI thread; a window on any other goes without.
        if (image?.CheckAccess() == false) image = null;
        if (image != null)
        {
            var strip = image.Clone();
            strip.Stretch = Stretch.Fill;
            ImageBrush? blurred = null;
            Add(new Border { Height = RoomStripHeight, VerticalAlignment = VerticalAlignment.Top, Background = strip });
            if (GlassTheme.Normalize(Config?.GlassLevel) != GlassTheme.Solid
                && MainWindow.BuildBlurredCover(image.ImageSource) is { } soft)
            {
                blurred = soft;
                var frost = new Border { Height = RoomStripHeight, VerticalAlignment = VerticalAlignment.Top, Background = soft, Clip = Geometry.Empty };
                frost.Name = FrostName;
                Add(frost);
            }

            void Crop(double width)
            {
                if (width <= 0 || strip.ImageSource is not System.Windows.Media.Imaging.BitmapSource { PixelWidth: > 0 } source) return;
                strip.Viewbox = HeroCover.Viewbox(source.PixelWidth, source.PixelHeight, width, RoomStripHeight, .3);
                if (blurred != null) blurred.Viewbox = strip.Viewbox;
            }
            Crop(root.ActualWidth > 0 ? root.ActualWidth : window.Width);
            SizeChangedEventHandler resize = (_, e) => { if (e.WidthChanged) Crop(e.NewSize.Width); };
            root.SizeChanged += resize;
            RoomResize.Add(root, resize);
        }

        foreach (var veil in RoomVeils(RoomStripHeight + 2)) Add(veil);

        var glow = new RadialGradientBrush { Center = new Point(.28, 0), GradientOrigin = new Point(.28, 0), RadiusX = .7, RadiusY = .55 };
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x33, accent.R, accent.G, accent.B), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), .72));
        Add(new Rectangle { Height = 460, Margin = new Thickness(0, 300, 0, 0), VerticalAlignment = VerticalAlignment.Top, Fill = glow });

        if (Config is { } config) bar.Background = new SolidColorBrush(GlassTheme.ModBar(accent, config.GlassLevel));
        if (MainWindow.TryLoadTileImage(mod.ResolveIconSource()) is { } icon && icon.CheckAccess()) bar.TitleIcon = icon.ImageSource;
        TintPrimary(window, accent);
        window.Resources["ModAccentText"] = new SolidColorBrush(ModAccent.TextOn(accent));
        return accent;
    }

    /// <summary>
    /// The veil that sinks a mod's picture into the navy (87, 85, 117): top to bottom 20 % → 55 %
    /// → solid, and left to right 72 % → 25 % → none, so the text on the left stays readable.
    /// </summary>
    private static Rectangle[] RoomVeils(double height)
    {
        var navy = Color.FromRgb(0x0F, 0x1C, 0x2E);
        var down = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        down.GradientStops.Add(new GradientStop(Navy(.2), 0));
        down.GradientStops.Add(new GradientStop(Navy(.55), .55));
        down.GradientStops.Add(new GradientStop(navy, 1));
        return new[]
        {
            new Rectangle { Height = height, VerticalAlignment = VerticalAlignment.Top, Fill = down },
            AcrossVeil(height),
        };

        Color Navy(double a) => Color.FromArgb((byte)(a * 255), navy.R, navy.G, navy.B);
    }

    /// <summary>A test finds the left-hand veil by this.</summary>
    internal const string AcrossVeilName = "AcrossVeil";

    /// <summary>
    /// The left-hand half of <see cref="RoomVeils"/>. A mod's logo sits in the top left corner of
    /// its picture, exactly where every window writes its title, so each window with a picture
    /// carries this one, whatever its own fade from top to bottom is.
    /// </summary>
    private static Rectangle AcrossVeil(double height)
    {
        Color Navy(double a) => Color.FromArgb((byte)(a * 255), 0x0F, 0x1C, 0x2E);
        var across = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        across.GradientStops.Add(new GradientStop(Navy(.72), 0));
        across.GradientStops.Add(new GradientStop(Navy(.25), .55));
        across.GradientStops.Add(new GradientStop(Navy(0), 1));
        across.Freeze();
        return new Rectangle { Name = AcrossVeilName, Height = height, VerticalAlignment = VerticalAlignment.Top, Fill = across };
    }

    internal const double FoundStripHeight = 250;

    /// <summary>The layers <see cref="AttachFound"/> put up carry this, so a test can count them.</summary>
    internal const string FoundPictureName = "FoundPicture";

    /// <summary>
    /// The picture of the "rival found" window (117): the mod's image in a strip behind the bar,
    /// the room window's veil, and the colour's glow under it. Inserted at <paramref name="insertAt"/>
    /// because a <see cref="BaseDialog"/> keeps two glows of its own first. With no picture to show
    /// (the mod has none, the setting is off, no settings) it adds nothing and answers false: the
    /// window stays navy with its glow.
    /// </summary>
    internal static bool AttachFound(Grid root, int insertAt, ModProfile mod, double width)
    {
        if (Config is not { ShowModImage: true } config) return false;
        var image = MainWindow.TryLoadTileImage(mod.ResolveHeroSources().FirstOrDefault(), MainWindow.StripDecodeWidth);
        // A picture still downloading belongs to the thread that asked for it first (AttachRoom).
        if (image == null || !image.CheckAccess()) return false;

        var accent = ModTheme.AccentOf(mod.AccentColor, config.UseModColor);
        var rows = System.Math.Max(1, root.RowDefinitions.Count);
        var at = insertAt;
        void Add(FrameworkElement layer)
        {
            layer.Tag = PickedLayer;
            root.Children.Insert(at++, Layer(layer, rows));
        }

        var strip = image.Clone();
        strip.Stretch = Stretch.Fill;
        if (strip.ImageSource is System.Windows.Media.Imaging.BitmapSource { PixelWidth: > 0 } source)
            strip.Viewbox = HeroCover.Viewbox(source.PixelWidth, source.PixelHeight, width, FoundStripHeight, .3);
        Add(new Border { Name = FoundPictureName, Height = FoundStripHeight, VerticalAlignment = VerticalAlignment.Top, Background = strip });
        if (GlassTheme.Normalize(config.GlassLevel) != GlassTheme.Solid
            && MainWindow.BuildBlurredCover(image.ImageSource) is { } blurred)
        {
            blurred.Viewbox = strip.Viewbox;
            Add(new Border { Name = FrostName, Height = FoundStripHeight, VerticalAlignment = VerticalAlignment.Top, Background = blurred, Clip = Geometry.Empty });
        }
        foreach (var veil in RoomVeils(FoundStripHeight + 2)) Add(veil);

        // radial 70% 55% at 28% 0% of a 320-px band that starts at 200. In pixels and with no
        // height of its own: this layer spans a window that sizes to its content, where a Height
        // would be a floor under it.
        var centre = new Point(.28 * width, 0);
        var glow = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = centre,
            GradientOrigin = centre,
            RadiusX = .7 * width,
            RadiusY = .55 * 320,
        };
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x33, accent.R, accent.G, accent.B), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), .7));
        glow.Freeze();
        Add(new Rectangle { Margin = new Thickness(0, 200, 0, 0), Fill = glow });
        return true;
    }

    /// <summary>The frost under these rectangles, which are already in the root's coordinates.</summary>
    internal static void FrostRects(Grid root, IEnumerable<Rect> rects, double radius)
    {
        var frost = root.Children.OfType<Border>().FirstOrDefault(c => c.Name == FrostName);
        if (frost == null) return;
        var clip = new GeometryGroup();
        foreach (var rect in rects) clip.Children.Add(new RectangleGeometry(rect, radius, radius));
        clip.Freeze();
        frost.Clip = clip;
    }

    /// <summary>The primary button, its hover and its halo, which all follow the mod.</summary>
    /// <summary>The colour a mod's window takes, or null with no settings to read it from.</summary>
    internal static Color? AccentOf(ModProfile mod)
        => Config is { } settings ? ModTheme.AccentOf(mod.AccentColor, settings.UseModColor) : null;

    private static void TintPrimary(Window window, Color accent)
    {
        window.Resources["MpAction"] = new SolidColorBrush(accent);
        window.Resources["WindowPrimaryHover"] = new SolidColorBrush(ModAccent.Mix(accent, Colors.White, .12));
        window.Resources["WindowPrimaryHalo"] = accent;
    }

    private static readonly object PickedLayer = new();
    private const string FrostName = "CardFrost";

    /// <summary>Shows the blurred image under these cards and nowhere else. Cards and layer are
    /// siblings' descendants, so the rectangles go through their common ancestor.</summary>
    internal static void FrostCards(Grid root, FrameworkElement[] cards)
    {
        var frost = root.Children.OfType<Border>().FirstOrDefault(c => c.Name == FrostName);
        if (frost == null) return;
        var clip = new GeometryGroup();
        foreach (var card in cards.Where(c => c.IsVisible && c.ActualHeight > 0))
        {
            var rect = card.TransformToVisual(root).TransformBounds(new Rect(card.RenderSize));
            clip.Children.Add(new RectangleGeometry(rect, 12, 12));
        }
        clip.Freeze();
        frost.Clip = clip;
    }

    private const double MoreBelowHeight = 26;

    /// <summary>
    /// A form that grows with its content on a screen that may be shorter than it. The window stops
    /// at the screen, the form scrolls and the footer stays in place; while there is more below, the
    /// form fades into the footer instead of being cut by it.
    ///
    /// <para>The form's own bottom margin is the gap above the footer, INSIDE the scroller. With the
    /// gap in the footer the last card ended exactly at the clip, and anything that took a pixel from
    /// the viewport took the card's bottom line (the amber Radmin card of "Create room").</para>
    /// </summary>
    internal static void FitForm(Window window, Grid root, ScrollViewer scroller)
    {
        window.MaxHeight = ScreenRoom.DialogHeight();
        var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0x0F, 0x1C, 0x2E), 0));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xF2, 0x0F, 0x1C, 0x2E), 1));
        var more = new Border
        {
            Name = "MoreBelow",
            Height = MoreBelowHeight,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Background = fade,
        };
        Grid.SetRow(more, Grid.GetRow(scroller));
        root.Children.Insert(root.Children.IndexOf(scroller) + 1, more);
        // The gap itself may be under the fold with nothing missing: only a card that is cut counts.
        scroller.ScrollChanged += (_, _) => more.Visibility =
            scroller.ScrollableHeight - scroller.VerticalOffset > (scroller.Content is FrameworkElement form ? form.Margin.Bottom : 1)
                ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A window of the whole launcher, not of one mod (designs 72, 77, 78): navy lit by
    /// the action blue, and the plain title bar.</summary>
    public static void AttachGlobal(Window window)
    {
        window.SetResourceReference(Control.BackgroundProperty, "MpAppBg");
        if (window.Content is not Grid root) return;
        var rows = System.Math.Max(1, root.RowDefinitions.Count);
        var top = new Rectangle();
        top.SetResourceReference(Shape.FillProperty, "WindowGlowTop");
        var bottom = new Rectangle();
        bottom.SetResourceReference(Shape.FillProperty, "WindowGlowBottom");
        root.Children.Insert(0, Layer(top, rows));
        root.Children.Insert(1, Layer(bottom, rows));
    }

    /// <summary>
    /// A small dialog about one mod (103c, 103i, 103j, 103l): no image, only its tint on the bar
    /// and its colour on the action, for a mod that can be another than the one the Library shows.
    /// Returns the colour, or null with no settings to read, which leaves the dialog global.
    /// </summary>
    internal static Color? AttachTint(Window window, TitleBar bar, ModProfile mod)
    {
        if (Config is not { } config) return null;
        var accent = ModTheme.AccentOf(mod.AccentColor, config.UseModColor);
        bar.Background = new SolidColorBrush(GlassTheme.ModBar(accent, config.GlassLevel));
        if (MainWindow.TryLoadTileImage(mod.ResolveIconSource()) is { } icon) bar.TitleIcon = icon.ImageSource;
        TintPrimary(window, accent);
        return accent;
    }

    /// <summary>A CSS line-height: from the text's own size, so it follows the text-size setting.</summary>
    public static void SetLineHeight(double factor, params TextBlock[] texts)
    {
        foreach (var text in texts) text.LineHeight = text.FontSize * factor;
    }

    /// <summary>The same for a line tighter than the font's own, as in <c>font: 11px/1</c>, which
    /// the default stacking ignores. Applied once the text is in the tree: until then a size that
    /// comes from a resource still reads as the default.</summary>
    public static void SetTightLine(double factor, params TextBlock[] texts)
    {
        foreach (var text in texts)
        {
            text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            void Apply(object sender, RoutedEventArgs e)
            {
                text.Loaded -= Apply;
                text.LineHeight = text.FontSize * factor;
            }
            if (text.IsLoaded) Apply(text, new RoutedEventArgs());
            else text.Loaded += Apply;
        }
    }

    /// <summary>The small green tick of a dialog's list of facts.</summary>
    public static FrameworkElement TickMark()
    {
        var mark = new TextBlock
        {
            Text = "\u2713",
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        mark.SetResourceReference(TextBlock.ForegroundProperty, "WindowSafeTick");
        var disc = new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(7),
            Margin = new Thickness(0, 2, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = mark,
        };
        disc.SetResourceReference(Border.BackgroundProperty, "WindowTickFill");
        return disc;
    }

    /// <summary>A sentence from the string table with its emphasis in it: <c>*bold*</c> and
    /// <c>`mono`</c>, so a translation can move them with the words.</summary>
    public static void AddMarkedText(TextBlock target, string text)
    {
        var bold = false;
        var mono = false;
        var run = new System.Text.StringBuilder();
        void Flush()
        {
            if (run.Length == 0) return;
            var piece = new System.Windows.Documents.Run(run.ToString());
            run.Clear();
            if (mono)
            {
                piece.FontFamily = new FontFamily("Consolas, Courier New, monospace");
                piece.SetResourceReference(System.Windows.Documents.TextElement.FontSizeProperty, "SetRowDescSize");
                piece.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "UiBodyText");
            }
            if (bold)
            {
                piece.FontWeight = FontWeights.SemiBold;
                piece.Foreground = Brushes.White;
            }
            target.Inlines.Add(piece);
        }
        foreach (var c in text)
        {
            if (c == '*') { Flush(); bold = !bold; }
            else if (c == '`') { Flush(); mono = !mono; }
            else run.Append(c);
        }
        Flush();
    }

    private static FrameworkElement Layer(FrameworkElement element, int rows)
    {
        element.IsHitTestVisible = false;
        Grid.SetRowSpan(element, rows);
        // The picture paints behind the window; it never sizes it. A strip's own height was a floor
        // under a SizeToContent window: a refusal of five lines kept 50 px of nothing below its button.
        if (element.VerticalAlignment == VerticalAlignment.Top && !double.IsNaN(element.Height))
        {
            var margin = element.Margin;
            element.Margin = new Thickness(margin.Left, margin.Top, margin.Right, -(element.Height + margin.Top));
        }
        return element;
    }
}
