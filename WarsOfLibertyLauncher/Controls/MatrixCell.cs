using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// One square of "who beats whom" (design 144). A button that draws itself: the table has up to 196 of
/// them and each as a templated button would be a tree of its own. It keeps what a button gives, the
/// keyboard and the screen reader.
/// </summary>
internal sealed class MatrixCell : Button
{
    private static readonly Pen Ring = Frozen(new Pen(Brushes.White, 2));
    private static readonly Pen Hatch = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x0D, 255, 255, 255)), 1));
    private const double HatchStep = 7;

    /// <summary>What it says: the percentage, the record, or nothing.</summary>
    internal string Text { get; init; } = "";

    /// <summary>The figure of a sample worth a percentage: bigger, bold and white.</summary>
    internal bool Strong { get; init; }

    /// <summary>A civilization against itself: hatched, with nothing to read.</summary>
    internal bool Self { get; init; }

    internal Brush Tone { get; init; } = Brushes.Transparent;

    internal double TextSize { get; init; } = 12;

    internal FontFamily TextFont { get; init; } = SystemFonts.MessageFontFamily;

    internal MatrixCell()
    {
        // Nothing of the shared button look: the drawing below is all of it.
        OverridesDefaultStyle = true;
        Template = null;
        FocusVisualStyle = null;
        Cursor = System.Windows.Input.Cursors.Hand;
        SnapsToDevicePixels = true;
    }

    /// <summary>Under the pointer, or where the keyboard is. The page is redrawn under the player, and Windows
    /// then hands the focus to whatever comes first: that is not somebody choosing a cell.</summary>
    internal bool Lit => IsMouseOver || (IsKeyboardFocused && KeyboardLed);

    private static bool KeyboardLed
        => System.Windows.Input.InputManager.Current?.MostRecentInputDevice is System.Windows.Input.KeyboardDevice;

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != IsMouseOverProperty && e.Property != IsKeyboardFocusedProperty) return;
        // Over its neighbours, or they would paint on its ring.
        Panel.SetZIndex(this, Lit ? 1 : 0);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size constraint) => new(0, 0);

    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        if (area.Width <= 0 || area.Height <= 0) return;
        dc.DrawRoundedRectangle(Tone, null, area, 4, 4);
        if (Self)
        {
            dc.PushClip(new RectangleGeometry(area, 4, 4));
            for (double x = -area.Height; x < area.Width; x += HatchStep)
                dc.DrawLine(Hatch, new Point(x, area.Height), new Point(x + area.Height, 0));
            dc.Pop();
        }
        if (Text.Length > 0)
        {
            var words = new FormattedText(Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(TextFont, FontStyles.Normal, Strong ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
                TextSize, Strong ? Brushes.White : Weak, null, TextOptions.GetTextFormattingMode(this),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(words, new Point(System.Math.Round((area.Width - words.Width) / 2), System.Math.Round((area.Height - words.Height) / 2)));
        }
        if (Lit) dc.DrawRoundedRectangle(null, Ring, Rect.Inflate(area, 1, 1), 5, 5);
    }

    private static readonly Brush Weak = Frozen(new SolidColorBrush(Color.FromRgb(0x8C, 0x9C, 0xB1)));

    private static T Frozen<T>(T thing) where T : Freezable
    {
        thing.Freeze();
        return thing;
    }
}
