using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The two optional fields of a tournament (design 155j and 155l): the day it is due, with its
/// calendar, and the note for the players. Both are a field that opens a card; what may be picked
/// and how it reads is <see cref="TournamentWhen"/>.
/// </summary>
internal abstract class TournamentField : Grid
{
    protected readonly Button Face = new() { Height = 38, Padding = new Thickness(12, 0, 12, 0) };
    private Popup? _popup;

    /// <summary>Which side the card opens on. It turns over by itself where it does not fit.</summary>
    internal bool OpensUp { get; init; }

    internal event Action? Changed;

    protected TournamentField(string id)
    {
        Face.SetResourceReference(StyleProperty, "GlassPickButton");
        AutomationProperties.SetAutomationId(Face, id);
        Face.Click += (_, _) => Open();
        Children.Add(Face);
    }

    internal bool IsOpen => _popup?.IsOpen == true;

    protected abstract FrameworkElement BuildCard(Action close);
    protected abstract double CardWidth { get; }
    protected abstract void PaintFace();

    protected void Tell()
    {
        PaintFace();
        Changed?.Invoke();
    }

    internal void Open()
    {
        if (ChromePopups.ConsumeToggleOff(Face)) return;
        if (_popup is { IsOpen: true }) { _popup.IsOpen = false; return; }
        var popup = new Popup
        {
            PlacementTarget = Face,
            Placement = OpensUp ? PlacementMode.Top : PlacementMode.Bottom,
            VerticalOffset = OpensUp ? -6 : 6,
            StaysOpen = false,
            AllowsTransparency = true,
        };
        var card = new Border
        {
            Width = TextScale.Widened(CardWidth),
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(11),
            Background = Brush("#16263E"),
            BorderBrush = Brush("#4782AFFF"),
            BorderThickness = new Thickness(1),
            Focusable = true,
            FocusVisualStyle = null,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 10, Direction = 270, Opacity = .6 },
        };
        card.Child = BuildCard(() => popup.IsOpen = false);
        // Escape closes the card. Without the focus in here it would reach the dialog and close that.
        card.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            popup.IsOpen = false;
        };
        popup.Child = card;
        ChromePopups.Track(popup, Face);
        popup.Opened += (_, _) => Dispatcher.BeginInvoke(() => (FirstFocus(card) ?? card).Focus(), DispatcherPriority.Input);
        popup.Closed += (_, _) =>
        {
            if (ReferenceEquals(_popup, popup)) _popup = null;
            PaintFace();
        };
        _popup = popup;
        popup.IsOpen = true;
        PaintFace();
    }

    protected virtual FrameworkElement? FirstFocus(FrameworkElement card) => null;

    /// <summary>An icon, the words, and something at the right.</summary>
    protected void Show(string icon, string text, string ink, FontWeight weight, string? side, string rim, string spoken)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(MultiplayerTab.LineIcon(icon, 16, Brush("#8CBCF5")));
        var words = Words(text, "SetRowTitleSize", ink, weight);
        words.Margin = new Thickness(10, 0, 0, 0);
        words.TextTrimming = TextTrimming.CharacterEllipsis;
        SetColumn(words, 1);
        line.Children.Add(words);
        if (side != null)
        {
            var right = Words(side, "SetControlSize", "#A8BCD2", FontWeights.Normal);
            right.Margin = new Thickness(10, 0, 0, 0);
            SetColumn(right, 2);
            line.Children.Add(right);
        }
        Face.Content = line;
        Face.BorderBrush = Brush(IsOpen ? "#2F7FE0" : rim);
        AutomationProperties.SetName(Face, spoken);
    }

    protected static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    protected static TextBlock Words(string text, string sizeKey, string ink, FontWeight weight, bool mono = false)
    {
        var line = new TextBlock { Text = text, Foreground = Brush(ink), FontWeight = weight, VerticalAlignment = VerticalAlignment.Center };
        if (mono) line.FontFamily = new FontFamily("Consolas, Courier New, monospace");
        line.SetResourceReference(TextBlock.FontSizeProperty, sizeKey);
        return line;
    }

    /// <summary>One of the card's own small buttons ("Done", "Remove date").</summary>
    protected static Button Small(string text, string id, double side, Action click)
    {
        var button = new Button { Content = text, Height = 30, MinWidth = 0, Padding = new Thickness(side, 0, side, 0) };
        button.SetResourceReference(StyleProperty, "WindowSecondaryButton");
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        return button;
    }
}

/// <summary>The day and the hour, on this PC's clock.</summary>
internal sealed class TournamentDateField : TournamentField
{
    private const string CalendarIcon = MultiplayerTab.CalendarIcon;
    private const string Left = "M12,5 L7,10 L12,15", Right = "M8,5 L13,10 L8,15", Minus = "M5,10 H15", Plus = "M10,5 V15 M5,10 H15";

    private DateTime? _value;
    private DateTime _month;
    private TextBlock? _head, _hour;
    private Grid? _days;

    /// <summary>The clock, replaced by the tests.</summary>
    internal Func<DateTime> Now { get; init; } = () => DateTime.Now;

    internal TournamentDateField() : base("TournamentWhenField") => Loaded += (_, _) => PaintFace();

    protected override double CardWidth => 290;

    internal DateTime? Value
    {
        get => _value;
        set
        {
            _value = value;
            PaintFace();
        }
    }

    protected override void PaintFace()
    {
        var now = Now();
        var past = _value < now;
        var text = _value is { } at ? TournamentWhen.DayYearHour(at) : Strings.Get("TpWhenNone");
        var side = _value is { } due ? TournamentWhen.Relative(due, now) : Strings.Get("TpWhenPut");
        Show(CalendarIcon, text, _value == null ? "#8C9CB1" : "#F4F8FC", FontWeights.SemiBold, side,
            past ? "#99F4900C" : "#3382AFFF", $"{Strings.Get("TpWhenLabel")}: {text}, {side}");
    }

    protected override FrameworkElement BuildCard(Action close)
    {
        var start = _value ?? Now();
        _month = new DateTime(start.Year, start.Month, 1);

        var stack = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(Step(Left, "TournamentWhenPrevMonth", "TpWhenPrevMonth", () => Turn(-1)));
        _head = Words("", "SetRowTitleSize", "#F0F5FB", FontWeights.SemiBold);
        _head.HorizontalAlignment = HorizontalAlignment.Center;
        SetColumn(_head, 1);
        top.Children.Add(_head);
        var next = Step(Right, "TournamentWhenNextMonth", "TpWhenNextMonth", () => Turn(1));
        SetColumn(next, 2);
        top.Children.Add(next);
        stack.Children.Add(top);

        _days = new Grid { Margin = new Thickness(-1, 8, -1, -1) };
        for (int i = 0; i < 7; i++) _days.ColumnDefinitions.Add(new ColumnDefinition());
        stack.Children.Add(_days);

        var hours = new Grid();
        for (int i = 0; i < 4; i++) hours.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        hours.Children.Add(Words(Strings.Get("TpWhenHour"), "SetRowDescSize", "#A8BCD2", FontWeights.SemiBold));
        _hour = Words("", "FontSizeBody", "#FFFFFF", FontWeights.SemiBold, mono: true);
        _hour.Width = TextScale.Widened(52);
        _hour.TextAlignment = TextAlignment.Center;
        _hour.Margin = new Thickness(8, 0, 8, 0);
        AutomationProperties.SetAutomationId(_hour, "TournamentWhenHour");
        var parts = new FrameworkElement[]
        {
            Step(Minus, "TournamentWhenEarlier", "TpWhenEarlier", () => Put(TournamentWhen.Step(_value, -TournamentWhen.StepMinutes, Now()))),
            _hour,
            Step(Plus, "TournamentWhenLater", "TpWhenLater", () => Put(TournamentWhen.Step(_value, TournamentWhen.StepMinutes, Now()))),
        };
        for (int i = 0; i < parts.Length; i++)
        {
            SetColumn(parts[i], i + 1);
            hours.Children.Add(parts[i]);
        }
        stack.Children.Add(new Border
        {
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(0, 11, 0, 0),
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = Brush("#17FFFFFF"),
            Child = hours,
        });

        var foot = new DockPanel { Margin = new Thickness(0, 11, 0, 0), LastChildFill = false };
        foot.Children.Add(Small(Strings.Get("TpWhenClear"), "TournamentWhenClear", 12, () =>
        {
            _value = null;
            Tell();
            close();
        }));
        var done = Small(Strings.Get("TpWhenDone"), "TournamentWhenDone", 16, close);
        DockPanel.SetDock(done, Dock.Right);
        foot.Children.Add(done);
        stack.Children.Add(foot);

        PaintMonth();
        return stack;
    }

    private void Turn(int months)
    {
        _month = _month.AddMonths(months);
        PaintMonth();
    }

    private void Put(DateTime at)
    {
        _value = at;
        _month = new DateTime(at.Year, at.Month, 1);
        PaintMonth();
        Tell();
    }

    private void PaintMonth()
    {
        if (_days is not { } days || _head == null || _hour == null) return;
        // A press rebuilds the month under the pointer: the keyboard must not fall out of the card.
        bool focused = days.IsKeyboardFocusWithin;
        _head.Text = TournamentWhen.MonthYear(_month);
        _hour.Text = TournamentWhen.Hour(_value ?? DateTime.Today + TournamentWhen.DefaultHour);
        days.Children.Clear();
        days.RowDefinitions.Clear();
        days.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heads = TournamentWhen.WeekHeads;
        for (int i = 0; i < 7; i++)
        {
            var head = Words(heads[i], "SetTinySize", "#8C9CB1", FontWeights.SemiBold);
            head.HorizontalAlignment = HorizontalAlignment.Center;
            var slot = new Border { MinHeight = 20, Margin = new Thickness(1), Child = head };
            SetColumn(slot, i);
            days.Children.Add(slot);
        }

        var cells = TournamentWhen.Month(_month, _value, Now());
        Button? picked = null;
        for (int i = 0; i < cells.Count; i++)
        {
            if (i % 7 == 0) days.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = cells[i];
            var text = Words(cell.Day.Day.ToString(), "SetRowDescSize",
                cell.Picked ? "#FFFFFF" : cell.Closed ? "#4A5C76" : cell.Outside ? "#61779A" : "#DCE7F5",
                cell.Picked ? FontWeights.Bold : FontWeights.Medium, mono: true);
            var button = new Button
            {
                Content = text,
                MinHeight = 32,
                Margin = new Thickness(1),
                IsEnabled = !cell.Closed,
                Background = cell.Picked ? Brush("#2F7FE0") : Brushes.Transparent,
                BorderBrush = cell.Today && !cell.Picked ? Brush("#8082AFFF") : Brushes.Transparent,
                Tag = 8d,
            };
            button.SetResourceReference(StyleProperty, "TournamentChip");
            AutomationProperties.SetAutomationId(button, "TournamentDay:" + cell.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            AutomationProperties.SetName(button, TournamentWhen.DayAndMonth(cell.Day));
            button.Click += (_, _) => Put(TournamentWhen.PickDay(cell.Day, _value));
            if (cell.Picked) picked = button;
            SetColumn(button, i % 7);
            SetRow(button, i / 7 + 1);
            days.Children.Add(button);
        }
        if (focused) picked?.Focus();
    }

    /// <summary>A month's arrow, or the hour's minus and plus.</summary>
    private static Button Step(string icon, string id, string nameKey, Action click)
    {
        var button = new Button
        {
            Content = MultiplayerTab.LineIcon(icon, 14, Brush("#DCE7F5")),
            Width = 30,
            Height = 30,
            Background = Brush("#0DFFFFFF"),
            BorderBrush = Brushes.Transparent,
            Tag = 7d,
        };
        button.SetResourceReference(StyleProperty, "TournamentChip");
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, Strings.Get(nameKey));
        button.ToolTip = TooltipHelper.Wrap(Strings.Get(nameKey));
        button.Click += (_, _) => click();
        return button;
    }
}

/// <summary>The note's own box: several lines, the server's limit, a hint while it is empty.</summary>
internal sealed class TournamentNoteBox : Border
{
    internal readonly TextBox Box = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MaxLength = TournamentWhen.NoteMax,
    };

    /// <summary>"73 / 500", placed by whoever shows the box.</summary>
    internal readonly TextBlock Count = new() { FontFamily = new FontFamily("Consolas, Courier New, monospace"), VerticalAlignment = VerticalAlignment.Center };

    internal TournamentNoteBox(string? text, double height)
    {
        Height = TextScale.Widened(height);
        Padding = new Thickness(9, 8, 5, 8);
        SetResourceReference(StyleProperty, "TournamentNoteFrame");
        Box.SetResourceReference(StyleProperty, "DialogBareParagraph");
        Box.SetResourceReference(Control.FontSizeProperty, "DialogBodySize");
        AutomationProperties.SetAutomationId(Box, "TournamentNoteText");
        AutomationProperties.SetName(Box, Strings.Get("TpNoteLabel"));
        var hint = new TextBlock
        {
            Text = Strings.Get("TpNotePlaceholder"),
            Margin = new Thickness(2, 0, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            IsHitTestVisible = false,
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "WindowFineText");
        hint.SetResourceReference(TextBlock.FontSizeProperty, "DialogBodySize");
        Count.SetResourceReference(TextBlock.ForegroundProperty, "WindowFineText");
        Count.SetResourceReference(TextBlock.FontSizeProperty, "SetDescSize");
        void Paint()
        {
            hint.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Count.Text = $"{Plain(Box.Text).Length} / {TournamentWhen.NoteMax}";
        }
        Box.TextChanged += (_, _) => Paint();
        Box.Text = text ?? "";
        Paint();
        var layers = new Grid();
        layers.Children.Add(hint);
        layers.Children.Add(Box);
        Child = layers;
    }

    /// <summary>What is sent: the lines as they are, without room around them. Null when it says nothing.</summary>
    internal string? Value => Plain(Box.Text).Trim() is { Length: > 0 } text ? text : null;

    /// <summary>One character per line break, as the server counts them.</summary>
    private static string Plain(string text) => text.Replace("\r\n", "\n");
}

/// <summary>The note, on one line; the whole of it is written in the card.</summary>
internal sealed class TournamentNoteField : TournamentField
{
    private TournamentNoteBox? _box;

    internal TournamentNoteField() : base("TournamentNoteField") => Loaded += (_, _) => PaintFace();

    protected override double CardWidth => 360;

    internal string? Value { get; private set; }

    internal void Set(string? note)
    {
        Value = note;
        PaintFace();
    }

    protected override void PaintFace()
    {
        var shown = Value == null ? Strings.Get("TpNoteNone") : string.Join(' ', Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Show(MultiplayerTab.NoteIcon, shown, Value == null ? "#8C9CB1" : "#F4F8FC", Value == null ? FontWeights.SemiBold : FontWeights.Normal, null,
            "#3382AFFF", $"{Strings.Get("TpNoteLabel")}: {shown}");
    }

    protected override FrameworkElement? FirstFocus(FrameworkElement card) => _box?.Box;

    protected override FrameworkElement BuildCard(Action close)
    {
        var stack = new StackPanel();
        var box = _box = new TournamentNoteBox(Value, 120);
        box.Box.TextChanged += (_, _) =>
        {
            Value = box.Value;
            Tell();
        };
        box.Box.CaretIndex = box.Box.Text.Length;
        stack.Children.Add(box);
        var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
        foot.Children.Add(box.Count);
        var done = Small(Strings.Get("TpWhenDone"), "TournamentNoteDone", 16, close);
        DockPanel.SetDock(done, Dock.Right);
        foot.Children.Add(done);
        stack.Children.Add(foot);
        return stack;
    }
}
