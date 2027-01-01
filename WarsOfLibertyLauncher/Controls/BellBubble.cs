using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The bubble that hangs from the bell and says what came (design 171d). In the window, not a Popup (a
/// transparent one loses ClearType), and with no veil: only the bubble itself takes the mouse. It never
/// takes the focus.
/// </summary>
public sealed class BellBubble : Grid
{
    private static readonly TimeSpan Stay = TimeSpan.FromSeconds(6), StayAfterMouse = TimeSpan.FromSeconds(2.5);

    private readonly Border _icon = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = Ink(0x24, 255, 255, 255) };
    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _body = new() { Foreground = Ink(0xFF, 0xC3, 0xD2, 0xE5), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
    private string _said = "";
    private readonly Path _tip = new() { Data = Geometry.Parse("M0,8.5 L8.5,0 L17,8.5 L17,9.5 L0,9.5 Z") };
    private readonly Grid _caret = new() { Width = NotificationPlacement.CaretWidth, Height = 9.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    private readonly Button _button;
    private readonly DispatcherTimer _goes = new();
    private readonly TranslateTransform _drop = new();
    private Action? _pressed;

    public BellBubble()
    {
        Width = NotificationPlacement.BubbleWidth;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Visibility = Visibility.Collapsed;
        RenderTransform = _drop;
        _title.SetResourceReference(TextBlock.FontSizeProperty, "SetRowTitleSize");
        _body.SetResourceReference(TextBlock.FontSizeProperty, "SetRowDescSize");

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { _title, _body } };
        var icon = new Grid
        {
            Width = 32, Height = 32,
            Children = { new Border { CornerRadius = new CornerRadius(8), Background = Ink(0xFF, 0x1A, 0x2C, 0x48) }, _icon },
        };
        var line = new DockPanel { Margin = new Thickness(12, 11, 14, 12) };
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);
        line.Children.Add(words);
        _button = new Button { Content = line, Style = (Style)Application.Current.FindResource("BellBubbleButton") };
        AutomationProperties.SetAutomationId(_button, "NotificationBubble");
        _button.Click += (_, _) => { var then = _pressed; Hide(); then?.Invoke(); };

        // The shadow is a plate of its own: an effect over the words would turn their ClearType off.
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(12), Background = Ink(0xFF, 0x1B, 0x2F, 0x4D), IsHitTestVisible = false,
            Effect = new DropShadowEffect { BlurRadius = 36, ShadowDepth = 16, Direction = 270, Opacity = .55, Color = Colors.Black },
        });
        Children.Add(_button);
        _tip.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding(nameof(Background)) { Source = _button });
        _caret.Children.Add(_tip);
        _caret.Children.Add(new Path { Data = Geometry.Parse("M0,8.5 L8.5,0 L17,8.5"), Stroke = Ink(0x80, 0x8C, 0xBC, 0xF5), StrokeThickness = 1 });
        Children.Add(_caret);

        _body.SizeChanged += (_, e) => { if (e.WidthChanged) _body.Text = WordCut.ToLines(_said, _body, 2); };
        _goes.Tick += (_, _) => Hide();
        MouseEnter += (_, _) => _goes.Stop();
        MouseLeave += (_, _) => { if (IsShown) Leave(StayAfterMouse); };
        // Let go of the clock with the window.
        Unloaded += (_, _) => _goes.Stop();
    }

    internal bool IsShown => Visibility == Visibility.Visible;
    internal (string Title, string Body) SaidForTests => (_title.Text, _said);
    internal TextBlock BodyForTests => _body;
    internal bool LeavingForTests => _goes.IsEnabled;
    internal Button ButtonForTests => _button;

    /// <summary>Raised when it comes or goes, so the window follows the bell only meanwhile.</summary>
    public event EventHandler? ShownChanged;

    /// <summary>Another notice while it is out changes the words and starts the time again.</summary>
    public void Say(string title, string body, Brush? icon, bool animate, Action pressed)
    {
        _title.Text = title;
        _said = _body.Text = body;
        // Two lines, at any text size.
        _body.LineHeight = Math.Round(_body.FontSize * 1.4, 1);
        _body.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        if (_body.ActualWidth > 0) _body.Text = WordCut.ToLines(_said, _body, 2);
        _body.Visibility = body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _icon.Background = icon;
        _pressed = pressed;
        AutomationProperties.SetName(_button, body.Length > 0 ? title + ". " + body : title);

        var was = IsShown;
        Visibility = Visibility.Visible;
        if (!was)
        {
            if (animate)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var time = TimeSpan.FromMilliseconds(220);
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _drop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            }
            ShownChanged?.Invoke(this, EventArgs.Empty);
        }
        if (!IsMouseOver) Leave(Stay);
    }

    public void Hide()
    {
        _goes.Stop();
        if (!IsShown) return;
        Visibility = Visibility.Collapsed;
        _icon.Background = null;
        _pressed = null;
        ShownChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Where the bell is, inside <paramref name="host"/>. Writes only what changed.</summary>
    public void Place(double host, double bellLeft, double bellRight)
    {
        var right = NotificationPlacement.BubbleRightMargin(host, bellRight);
        var margin = new Thickness(0, NotificationPlacement.BubbleTop, right, 0);
        if (Margin != margin) Margin = margin;
        var caret = new Thickness(0, -NotificationPlacement.CaretHeight, NotificationPlacement.CaretRightMargin(host, bellLeft, bellRight) - right, 0);
        if (_caret.Margin != caret) _caret.Margin = caret;
    }

    private void Leave(TimeSpan after)
    {
        _goes.Stop();
        _goes.Interval = after;
        _goes.Start();
    }

    private static SolidColorBrush Ink(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
