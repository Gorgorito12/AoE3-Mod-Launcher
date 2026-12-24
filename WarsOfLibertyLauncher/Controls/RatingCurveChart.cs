using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The rating's curve (design 140): the area under it, three lines on round tens, the highest and the
/// lowest with their dates, where the player is now as a lit dot, and the match under the pointer, which a
/// click opens.
///
/// <para>A <c>Canvas</c> redrawn at each width rather than a stretched shape: a stretch scales the dots
/// and the labels with the line, and the labels are the point.</para>
/// </summary>
internal sealed class RatingCurveChart : Grid
{
    private readonly IReadOnlyList<CurvePoint> _points;
    private readonly CurveScale _scale;
    private readonly DateTime _today;
    private readonly Action<string>? _open;
    private readonly Brush _line, _halo, _area;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    private readonly Border _tip;
    private readonly TextBlock _tipTitle = new() { FontWeight = FontWeights.SemiBold }, _tipLine = new() { Margin = new Thickness(0, 3, 0, 0) };
    private readonly Rectangle _cursor = new() { Width = 1, IsHitTestVisible = false };
    private readonly Ellipse _cursorDot = new() { Width = 10, Height = 10, Fill = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private int _at = -1;

    /// <param name="main">The dark colour of the player's rank, under the curve.</param>
    /// <param name="light">Its light one, the curve itself.</param>
    /// <param name="open">Told the match of the point that was pressed.</param>
    internal RatingCurveChart(IReadOnlyList<CurvePoint> points, string main, string light, double height, DateTime today, Action<string>? open)
    {
        _points = points;
        _today = today;
        _open = open;
        _scale = CurveScale.For(points.Min(p => p.Value), points.Max(p => p.Value));
        Height = height;
        Children.Add(_canvas);

        Color dark = Medal.Hex(main), lit = Medal.Hex(light);
        _line = Frozen(new SolidColorBrush(lit));
        _halo = Frozen(new SolidColorBrush(Color.FromArgb(0x42, lit.R, lit.G, lit.B)));
        _area = Frozen(new LinearGradientBrush(Color.FromArgb(0x57, dark.R, dark.G, dark.B), Color.FromArgb(0, dark.R, dark.G, dark.B), 90));

        _tipTitle.SetResourceReference(TextBlock.FontSizeProperty, "StatsProseSize");
        _tipLine.SetResourceReference(TextBlock.FontSizeProperty, "StatsNoteSize");
        _tipLine.SetResourceReference(TextBlock.ForegroundProperty, "StatsSoft");
        var words = new StackPanel();
        words.Children.Add(_tipTitle);
        words.Children.Add(_tipLine);
        _tip = new Border { Padding = new Thickness(11, 7, 11, 8), CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Child = words, IsHitTestVisible = false };
        _tip.SetResourceReference(Border.BackgroundProperty, "ProfileChartTip");
        _tip.SetResourceReference(Border.BorderBrushProperty, "StatsChipRim");
        _cursor.SetResourceReference(Shape.FillProperty, "StatsDimBar");
        _cursorDot.SetResourceReference(Shape.StrokeProperty, "MpAppBg");

        SizeChanged += (_, _) => Draw();
        MouseMove += (_, e) => Point(e.GetPosition(this).X);
        MouseLeave += (_, _) => Leave();
        MouseLeftButtonUp += (_, e) =>
        {
            if (_open == null || _at < 0 || _points[_at].MatchId is not { } id) return;
            e.Handled = true;
            _open(id);
        };
    }

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>Beside the curve, for the figures of its lines.</summary>
    private static double Gutter => Math.Round(40 * Math.Max(1, TextScale.CurrentFactor));

    /// <summary>Over the highest point and under the lowest, for their labels.</summary>
    private static double Air => Math.Round(20 * Math.Max(1, TextScale.CurrentFactor));

    private double PlotWidth => Math.Max(10, ActualWidth - Gutter);

    private double X(int index) => index * PlotWidth / Math.Max(1, _points.Count - 1);

    private double Y(double value)
        => Air + (1 - (value - _scale.Bottom) / (_scale.Top - _scale.Bottom)) * Math.Max(10, ActualHeight - 2 * Air);

    private void Draw()
    {
        _canvas.Children.Clear();
        _at = -1;
        if (ActualWidth <= 0 || ActualHeight <= 0 || _points.Count < 2) return;

        foreach (double value in new[] { _scale.Top, _scale.Bottom + _scale.Step, _scale.Bottom })
        {
            double y = Math.Round(Y(value));
            var rule = new Rectangle { Width = PlotWidth, Height = 1 };
            rule.SetResourceReference(Shape.FillProperty, "StatsRowRule");
            Canvas.SetTop(rule, y);
            _canvas.Children.Add(rule);

            var label = new TextBlock { Text = ((int)value).ToString(System.Globalization.CultureInfo.InvariantCulture) };
            label.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            label.SetResourceReference(TextBlock.FontSizeProperty, "StatsLabelSize");
            label.SetResourceReference(TextBlock.ForegroundProperty, "StatsNote");
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, PlotWidth + 10);
            Canvas.SetTop(label, y - label.DesiredSize.Height / 2);
            _canvas.Children.Add(label);
        }

        // The area and the line are one curve, so they cannot disagree.
        var spots = _points.Select((p, i) => new Point(X(i), Y(p.Value))).ToList();
        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(spots[0], false, false);
            Curve(ctx, spots);
        }
        line.Freeze();
        var area = new StreamGeometry();
        using (var ctx = area.Open())
        {
            ctx.BeginFigure(new Point(spots[0].X, ActualHeight), true, true);
            ctx.LineTo(spots[0], false, false);
            Curve(ctx, spots);
            ctx.LineTo(new Point(spots[^1].X, ActualHeight), false, false);
        }
        area.Freeze();
        _canvas.Children.Add(new Path { Data = area, Fill = _area });
        _canvas.Children.Add(new Path
        {
            Data = line, Stroke = _line, StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        });

        int highest = 0, lowest = 0;
        for (int i = 1; i < _points.Count; i++)
        {
            if (_points[i].Value > _points[highest].Value) highest = i;
            if (_points[i].Value < _points[lowest].Value) lowest = i;
        }
        if (highest != lowest)
        {
            Mark(highest, above: true);
            Mark(lowest, above: false);
        }

        // Where the player is now.
        Dot(_points.Count - 1, 20, _halo);
        Dot(_points.Count - 1, 11, _line);

        _canvas.Children.Add(_cursor);
        _canvas.Children.Add(_cursorDot);
        _canvas.Children.Add(_tip);
        Leave();
    }

    /// <summary>Through every point without going past any of them: a curve that overshoots draws a rating the
    /// player never had (Fritsch and Carlson's tangents).</summary>
    private static void Curve(StreamGeometryContext ctx, IReadOnlyList<Point> p)
    {
        int n = p.Count;
        var slope = new double[n - 1];
        for (int i = 0; i < n - 1; i++) slope[i] = (p[i + 1].Y - p[i].Y) / Math.Max(.001, p[i + 1].X - p[i].X);
        var tangent = new double[n];
        tangent[0] = slope[0];
        tangent[n - 1] = slope[n - 2];
        for (int i = 1; i < n - 1; i++)
            tangent[i] = slope[i - 1] * slope[i] <= 0 ? 0 : 2 * slope[i - 1] * slope[i] / (slope[i - 1] + slope[i]);
        for (int i = 0; i < n - 1; i++)
        {
            double third = (p[i + 1].X - p[i].X) / 3;
            ctx.BezierTo(new Point(p[i].X + third, p[i].Y + tangent[i] * third),
                new Point(p[i + 1].X - third, p[i + 1].Y - tangent[i + 1] * third), p[i + 1], true, true);
        }
    }

    private void Dot(int index, double size, Brush fill)
    {
        var dot = new Ellipse { Width = size, Height = size, Fill = fill };
        Canvas.SetLeft(dot, X(index) - size / 2);
        Canvas.SetTop(dot, Y(_points[index].Value) - size / 2);
        _canvas.Children.Add(dot);
    }

    /// <summary>"1628 · 12 Oct" over the highest point, or under the lowest.</summary>
    private void Mark(int index, bool above)
    {
        double x = X(index), y = Y(_points[index].Value);
        // The last point has its own dot.
        if (index < _points.Count - 1)
        {
            var dot = new Ellipse { Width = 9, Height = 9, StrokeThickness = 2 };
            dot.SetResourceReference(Shape.FillProperty, "MpAppBg");
            dot.SetResourceReference(Shape.StrokeProperty, "StatsStrong");
            Canvas.SetLeft(dot, x - 4.5);
            Canvas.SetTop(dot, y - 4.5);
            _canvas.Children.Add(dot);
        }
        var point = _points[index];
        var label = new TextBlock { Text = point.Day(_today) is { } day ? $"{point.Rating} · {day}" : point.Rating, FontWeight = FontWeights.SemiBold };
        label.SetResourceReference(TextBlock.FontSizeProperty, "StatsLabelSize");
        label.SetResourceReference(TextBlock.ForegroundProperty, "StatsFigure");
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(label, Math.Clamp(x - label.DesiredSize.Width / 2, 0, Math.Max(0, PlotWidth - label.DesiredSize.Width)));
        Canvas.SetTop(label, above ? y - 6 - label.DesiredSize.Height : y + 7);
        _canvas.Children.Add(label);
    }

    private void Point(double x)
    {
        if (_points.Count < 2 || _canvas.Children.Count == 0) return;
        int index = Math.Clamp((int)Math.Round(x / PlotWidth * (_points.Count - 1)), 0, _points.Count - 1);
        if (index == _at) return;
        _at = index;
        var point = _points[index];
        double px = X(index), py = Y(point.Value);

        _cursor.Height = Math.Max(0, ActualHeight);
        Canvas.SetLeft(_cursor, Math.Round(px));
        Canvas.SetLeft(_cursorDot, px - 5);
        Canvas.SetTop(_cursorDot, py - 5);
        _tipTitle.Text = point.Title;
        _tipTitle.SetResourceReference(TextBlock.ForegroundProperty, point.Won switch { true => "StatsWin", false => "StatsLoss", _ => "StatsFigure" });
        _tipLine.Text = point.Line ?? point.Rating;
        _tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = _tip.DesiredSize.Width, height = _tip.DesiredSize.Height;
        Canvas.SetLeft(_tip, Math.Clamp(px - width / 2, 0, Math.Max(0, ActualWidth - width)));
        Canvas.SetTop(_tip, py - height - 12 < -8 ? py + 14 : py - height - 12);
        _cursor.Visibility = _cursorDot.Visibility = _tip.Visibility = Visibility.Visible;
        Cursor = _open != null && point.MatchId != null ? Cursors.Hand : null;
    }

    private void Leave()
    {
        _at = -1;
        _cursor.Visibility = _cursorDot.Visibility = _tip.Visibility = Visibility.Hidden;
    }
}
