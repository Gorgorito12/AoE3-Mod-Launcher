using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A notice's title on its one line. When it does not fit, the NAME in it is shortened and the
/// sentence stays whole ("Rioplatense_de_l… te invita a su sala"): cut at the end, a long name left
/// a title that did not say what happened.
/// </summary>
internal sealed class ToastTitle : Panel
{
    private readonly TextBlock _text;
    private readonly FrameworkElement? _mark;
    private readonly string? _name;

    /// <param name="name">The person's name as it stands in the title, or null.</param>
    /// <param name="mark">Drawn after the title (the friend mark), or null.</param>
    internal ToastTitle(string title, string? name, FrameworkElement? mark)
    {
        _name = name;
        _mark = mark;
        _text = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _text.SetResourceReference(TextBlock.FontSizeProperty, "ToastTitleSize");
        Children.Add(_text);
        if (mark != null) Children.Add(mark);
        Title = title;
        Say(title);
    }

    internal string Title { get; private set; }

    internal void Set(string title)
    {
        Title = title;
        Say(title);
        InvalidateMeasure();
    }

    /// <summary>Puts <paramref name="shown"/> on screen; readers and the hover get the whole title.</summary>
    private void Say(string shown)
    {
        if (_text.Text != shown) _text.Text = shown;
        AutomationProperties.SetName(_text, Title);
        ToolTip = shown == Title ? null : TooltipHelper.Wrap(Title);
    }

    /// <summary>What the whole title takes, its mark included.</summary>
    internal double WholeWidth
    {
        get
        {
            _mark?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return ToastText.Width(Title, _text) + (_mark?.DesiredSize.Width ?? 0);
        }
    }

    /// <summary>The title at <paramref name="width"/>: whole if it fits, else with its name shortened.
    /// With no name to shorten it comes back whole, and the ellipsis falls at the end.</summary>
    internal static string Fit(string title, string? name, double width, Func<string, double> measure)
    {
        if (measure(title) <= width || string.IsNullOrEmpty(name)) return title;
        var at = title.IndexOf(name, StringComparison.Ordinal);
        if (at < 0) return title;
        string With(int kept) => title[..at] + name[..kept].TrimEnd() + "…" + title[(at + name.Length)..];
        int fits = 0, low = 1, high = name.Length - 1;
        while (low <= high)
        {
            var mid = (low + high) / 2;
            if (measure(With(mid)) <= width) { fits = mid; low = mid + 1; }
            else high = mid - 1;
        }
        // Never half of a character that takes two (an emoji in a name).
        if (fits > 1 && char.IsHighSurrogate(name[fits - 1])) fits--;
        return fits == 0 ? title : With(fits);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        _mark?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var room = Math.Max(0, constraint.Width - (_mark?.DesiredSize.Width ?? 0));
        Say(double.IsInfinity(room) ? Title : Fit(Title, _name, room, t => ToastText.Width(t, _text)));
        _text.Measure(new Size(room, double.PositiveInfinity));
        return new Size(_text.DesiredSize.Width + (_mark?.DesiredSize.Width ?? 0), _text.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var mark = _mark?.DesiredSize.Width ?? 0;
        var text = Math.Min(_text.DesiredSize.Width, Math.Max(0, size.Width - mark));
        _text.Arrange(new Rect(0, 0, text, size.Height));
        _mark?.Arrange(new Rect(text, 0, mark, size.Height));
        return size;
    }
}

/// <summary>Measuring a notice's texts before they are placed, with the font they will be drawn in.</summary>
internal static class ToastText
{
    private static FormattedText Of(string text, TextBlock like) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch), like.FontSize, Brushes.White,
        null, TextOptions.GetTextFormattingMode(like), VisualTreeHelper.GetDpi(like).PixelsPerDip);

    /// <summary>The width of one line, with the pixel that rounding can take.</summary>
    internal static double Width(string text, TextBlock like) => Math.Ceiling(Of(text, like).WidthIncludingTrailingWhitespace) + 1;

    /// <summary>How many lines <paramref name="like"/>'s text wraps to at <paramref name="width"/>.</summary>
    internal static int Lines(TextBlock like, double width)
    {
        if (string.IsNullOrEmpty(like.Text) || width <= 1) return 0;
        var one = Of("X", like).Height;
        var all = Of(like.Text, like);
        all.MaxTextWidth = width - 1;
        return (int)Math.Round(all.Height / one);
    }
}

/// <summary>
/// The one row of a notice (design 142b): the tile, the text, the button and the ✕. One button stands
/// beside the text and two go under it at the right. One goes under too when beside it the text would
/// be cut and under it would not: at 125 % text, or with a long title, the words matter more than the
/// height. Decided in the measure pass, from the texts alone, so there is nothing to feed back.
/// </summary>
internal sealed class ToastRow : Panel
{
    /// <summary>A body has two lines at most.</summary>
    internal const int BodyLines = 2;

    private const double CloseSlot = 20;
    /// <summary>The ✕ stands closer to what is on its left than the other columns do.</summary>
    private const double CloseOverlap = 6;
    private const double TitleGap = 1;
    private const double BesideHeight = 28;
    private const double UnderHeight = 26;
    private const double UnderTop = 7;
    private const double UnderRight = 5;
    /// <summary>Room the body gets over what it asked for: rounded down by half a pixel, two lines
    /// no longer fit in the height of two lines, and the text was cut after the first.</summary>
    private const double BodySlack = 4;

    private readonly double _gap;
    private readonly FrameworkElement _tile;
    private readonly FrameworkElement? _kicker;
    private readonly ToastTitle _title;
    private readonly TextBlock _body;
    private readonly StackPanel _actions;
    private readonly FrameworkElement _close;
    private double _rowHeight;
    private double _textWidth;

    /// <param name="kicker">The small line over the title (an achievement's), or null.</param>
    internal ToastRow(double gap, FrameworkElement tile, FrameworkElement? kicker, ToastTitle title, TextBlock body, StackPanel actions, FrameworkElement close)
    {
        (_gap, _tile, _kicker, _title, _body, _actions, _close) = (gap, tile, kicker, title, body, actions, close);
        foreach (var child in new UIElement?[] { tile, kicker, title, body, actions, close })
            if (child != null) Children.Add(child);
    }

    /// <summary>The buttons went under the text.</summary>
    internal bool ActionsUnder { get; private set; }

    private bool HasActions => _actions.Visibility == Visibility.Visible && _actions.Children.Count > 0;

    private bool HasBody => _body.Visibility == Visibility.Visible;

    private double TextHeight => (_kicker?.DesiredSize.Height ?? 0) + _title.DesiredSize.Height
                                 + (HasBody ? TitleGap + _body.DesiredSize.Height : 0);

    protected override Size MeasureOverride(Size constraint)
    {
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        var width = double.IsInfinity(constraint.Width) ? AppToast.CardWidth : constraint.Width;
        _tile.Measure(free);
        _close.Measure(free);
        var whole = Math.Max(0, width - _tile.DesiredSize.Width - _gap - (_gap - CloseOverlap) - CloseSlot);
        _textWidth = whole;
        ActionsUnder = false;
        if (HasActions)
        {
            _actions.Measure(new Size(double.PositiveInfinity, BesideHeight));
            var beside = whole - _actions.DesiredSize.Width - _gap;
            ActionsUnder = _actions.Children.Count > 1 || beside <= 0 || _title.WholeWidth > beside
                || (HasBody && ToastText.Lines(_body, beside) > BodyLines && ToastText.Lines(_body, whole) <= BodyLines);
            if (!ActionsUnder) _textWidth = beside;
        }
        else _actions.Measure(new Size(0, 0));

        _kicker?.Measure(new Size(_textWidth, double.PositiveInfinity));
        _title.Measure(new Size(_textWidth, double.PositiveInfinity));
        _body.Measure(new Size(_textWidth, double.PositiveInfinity));
        _rowHeight = Math.Max(_tile.DesiredSize.Height, TextHeight);
        if (HasActions && !ActionsUnder) _rowHeight = Math.Max(_rowHeight, BesideHeight);
        return new Size(width, _rowHeight + (ActionsUnder ? UnderTop + UnderHeight : 0));
    }

    protected override Size ArrangeOverride(Size size)
    {
        // Centred in the row, except over buttons: there everything starts at the top.
        double Top(double height) => ActionsUnder ? 0 : Math.Max(0, (_rowHeight - height) / 2);

        _tile.Arrange(new Rect(new Point(0, Top(_tile.DesiredSize.Height)), _tile.DesiredSize));
        var x = _tile.DesiredSize.Width + _gap;
        var y = Top(TextHeight);
        if (_kicker != null)
        {
            _kicker.Arrange(new Rect(x, y, _textWidth, _kicker.DesiredSize.Height));
            y += _kicker.DesiredSize.Height;
        }
        _title.Arrange(new Rect(x, y, _textWidth, _title.DesiredSize.Height));
        y += _title.DesiredSize.Height + TitleGap;
        _body.Arrange(HasBody ? new Rect(x, y, _textWidth, _body.DesiredSize.Height + BodySlack) : new Rect());

        // The cross is centred in its slot; the button around it is a little larger than the slot.
        _close.Arrange(new Rect(size.Width - CloseSlot / 2 - _close.DesiredSize.Width / 2, 9 - _close.DesiredSize.Height / 2,
            _close.DesiredSize.Width, _close.DesiredSize.Height));
        var actions = _actions.DesiredSize.Width;
        _actions.Arrange(!HasActions ? new Rect()
            : ActionsUnder ? new Rect(size.Width - UnderRight - actions, _rowHeight + UnderTop, actions, UnderHeight)
            : new Rect(size.Width - CloseSlot - (_gap - CloseOverlap) - actions, (_rowHeight - BesideHeight) / 2, actions, BesideHeight));
        return size;
    }
}
