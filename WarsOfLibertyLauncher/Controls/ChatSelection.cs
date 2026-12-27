using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// One selection over all the lines of a chat. Every line is a text box of its own
/// (<see cref="ChatText"/>), and a selection cannot leave a text box: dragging over two messages
/// marked only the first. This takes the mouse and the keys for the whole panel, so the rows
/// themselves are as they were.
///
/// <para>The selection is the two ends kept here, never what a box says is selected. The panel has
/// the focus, not a box, which is what makes Ctrl+C mean all of it. And a box that never had the
/// focus does not paint its selection, whatever it is told, so <see cref="Marks"/> does.</para>
/// </summary>
internal sealed class ChatSelection
{
    private enum Unit { Character, Word, Message }

    /// <summary>A place in the chat: a line and how many characters of it are before.</summary>
    private readonly record struct Spot(TextBox Line, int Index);

    /// <summary>Where a selection was, by message, for a chat that draws its rows again.</summary>
    internal sealed record Kept(string AnchorKey, int AnchorIndex, string ActiveKey, int ActiveIndex);

    private static readonly DependencyProperty OwnerProperty =
        DependencyProperty.RegisterAttached("Owner", typeof(ChatSelection), typeof(ChatSelection));

    private readonly Panel _panel;
    private readonly ScrollViewer _scroller;
    private readonly DispatcherTimer _edge = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
    private Spot? _anchor;
    private Spot? _active;
    private Unit _unit;
    private Window? _window;
    private Marks? _marks;

    /// <summary>A new message came while the chat was held still.</summary>
    private bool _owesTheEnd;

    private ChatSelection(Panel panel, ScrollViewer scroller)
    {
        _panel = panel;
        _scroller = scroller;
        // The gaps between messages take the mouse too. The panel has the focus while something is
        // selected, with no stop for the Tab key and no dotted rim.
        panel.Background ??= Brushes.Transparent;
        panel.Focusable = true;
        panel.FocusVisualStyle = null;
        KeyboardNavigation.SetIsTabStop(panel, false);
        panel.SetValue(OwnerProperty, this);

        panel.PreviewMouseLeftButtonDown += OnPress;
        panel.PreviewMouseRightButtonDown += OnRightPress;
        panel.PreviewMouseMove += (_, e) => { if (Dragging) DragTo(e.GetPosition(_panel)); };
        panel.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!Dragging) return;
            e.Handled = true;
            Release();
        };
        panel.LostMouseCapture += (_, e) => { if (e.OriginalSource == _panel) Release(); };
        panel.PreviewKeyDown += OnKey;
        panel.LostKeyboardFocus += OnFocusLeft;
        // Focusing the panel would bring all of it into view, which is its top.
        panel.RequestBringIntoView += (_, e) => { if (e.TargetObject == _panel) e.Handled = true; };
        panel.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy,
            (_, _) => ChatText.Copy(CopyText), (_, e) => e.CanExecute = HasSelection));
        panel.CommandBindings.Add(new CommandBinding(ApplicationCommands.SelectAll, (_, _) => SelectAll()));
        // Another width breaks the lines elsewhere, and a new row or one less moves them.
        panel.SizeChanged += (_, _) => Paint();
        scroller.ScrollChanged += (_, _) => { if (Dragging && Mouse.Captured == _panel) DragTo(Mouse.GetPosition(_panel)); };
        // The box under the chat grew (who is being answered): what was last said stays in sight.
        scroller.ScrollChanged += (_, e) =>
        {
            if (e.ViewportHeightChange < 0 && e.ExtentHeightChange == 0
                && e.VerticalOffset + e.ViewportHeight - e.ViewportHeightChange >= e.ExtentHeight - 1) ScrollToEnd();
        };
        _edge.Tick += (_, _) => ScrollAtTheEdge(Mouse.GetPosition(_scroller).Y);
    }

    internal static ChatSelection Attach(Panel panel, ScrollViewer scroller) => new(panel, scroller);

    /// <summary>The selection of the chat this line is in; null for a line in none.</summary>
    internal static ChatSelection? Of(DependencyObject? line)
    {
        for (var at = line; at != null; at = LogicalTreeHelper.GetParent(at))
            if (at.GetValue(OwnerProperty) is ChatSelection owner) return owner;
        return null;
    }

    internal bool Dragging { get; private set; }

    internal bool HasSelection => Pieces().Count > 0;

    internal string CopyText => ChatCopyText.ForCopy(Pieces());

    internal string TranslationText => ChatCopyText.ForTranslation(Pieces());

    /// <summary>To the end of the chat, unless somebody is selecting: the text would leave from under
    /// the mouse. It goes there when the selection does.</summary>
    internal void ScrollToEnd()
    {
        _owesTheEnd = Dragging || HasSelection;
        if (!_owesTheEnd) _scroller.ScrollToEnd();
    }

    /// <summary>Goes to a message, near the top of what is seen, and marks it for a moment so the eye
    /// finds it. False when it is no longer in the chat.</summary>
    internal bool Show(string? key)
    {
        if (key == null || Lines().FirstOrDefault(l => ChatText.KeyOf(l) == key) is not { } line) return false;
        _owesTheEnd = false;
        _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + line.TranslatePoint(default, _scroller).Y - _scroller.ViewportHeight / 4);
        if (LogicalTreeHelper.GetParent(line) is Panel row)
        {
            var light = new SolidColorBrush(Color.FromArgb(0x66, 0x4A, 0x90, 0xE8));
            var fade = new ColorAnimation(Color.FromArgb(0, 0x4A, 0x90, 0xE8), TimeSpan.FromMilliseconds(1400)) { BeginTime = TimeSpan.FromMilliseconds(250) };
            // Nothing keeps running, or painted, behind the message once it has been found.
            fade.Completed += (_, _) => { if (row.Background == light) row.ClearValue(Panel.BackgroundProperty); };
            row.Background = light;
            light.BeginAnimation(SolidColorBrush.ColorProperty, fade);
        }
        return true;
    }

    internal void SelectAll()
    {
        var lines = Lines();
        if (lines.Count == 0) return;
        _unit = Unit.Character;
        _anchor = new Spot(lines[0], 0);
        _active = new Spot(lines[^1], lines[^1].Text.Length);
        Paint();
    }

    internal void Clear()
    {
        Forget();
        if (_owesTheEnd) ScrollToEnd();
    }

    /// <summary>Before the rows are drawn again. Null with nothing to keep.</summary>
    internal Kept? Keep()
        => _anchor is { } a && _active is { } b && ChatText.KeyOf(a.Line) is { } from && ChatText.KeyOf(b.Line) is { } to
            ? new Kept(from, a.Index, to, b.Index) : null;

    /// <summary>After it. The selection goes when either of its ends did.</summary>
    internal void Restore(Kept? kept)
    {
        if (kept == null) return;
        var lines = Lines();
        var from = lines.FirstOrDefault(l => ChatText.KeyOf(l) == kept.AnchorKey);
        var to = lines.FirstOrDefault(l => ChatText.KeyOf(l) == kept.ActiveKey);
        if (from == null || to == null)
        {
            Forget();
            return;
        }
        _anchor = new Spot(from, Math.Min(kept.AnchorIndex, from.Text.Length));
        _active = new Spot(to, Math.Min(kept.ActiveIndex, to.Text.Length));
        // The new rows have no place yet, and the marks go where they are.
        _panel.UpdateLayout();
        Paint();
    }

    // ------------------------------------------------------------------- the mouse

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (IsControl(e.OriginalSource)) return;
        e.Handled = true;
        _panel.Focus();
        Press(e.GetPosition(_panel), e.ClickCount, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        if (!Dragging) return;
        _panel.CaptureMouse();
        _panel.Cursor = Cursors.IBeam;
        _edge.Start();
    }

    /// <summary>A second click takes the word and a third the message, and a drag after them goes on
    /// by words or by messages. With Shift the selection reaches from where it began.</summary>
    internal void Press(Point at, int clicks, bool extend)
    {
        if (Locate(at) is not { } spot) return;
        Dragging = true;
        _unit = clicks >= 3 ? Unit.Message : clicks == 2 ? Unit.Word : Unit.Character;
        if (!extend || !Alive()) _anchor = spot;
        _active = spot;
        Paint();
    }

    internal void DragTo(Point at)
    {
        if (!Dragging || Locate(at) is not { } spot || spot == _active) return;
        _active = spot;
        Paint();
    }

    internal void Release()
    {
        if (!Dragging) return;
        Dragging = false;
        _edge.Stop();
        _panel.ClearValue(FrameworkElement.CursorProperty);
        if (_panel.IsMouseCaptured) _panel.ReleaseMouseCapture();
        // A plain click: the chat follows the talk again. Where it was stays, for a Shift and click.
        if (_owesTheEnd) ScrollToEnd();
    }

    /// <summary>Held over or under the chat, the drag brings what is there, faster the further it is.</summary>
    internal void ScrollAtTheEdge(double y)
    {
        if (!Dragging) return;
        var past = y < 0 ? y : y > _scroller.ActualHeight ? y - _scroller.ActualHeight : 0;
        if (past == 0) return;
        _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + Math.Sign(past) * Math.Clamp(Math.Abs(past) * .35, 3, 45));
    }

    /// <summary>On the selection the menu is about all of it; anywhere else it is about that line.</summary>
    private void OnRightPress(object sender, MouseButtonEventArgs e)
    {
        if (IsControl(e.OriginalSource)) return;
        // Kept from the box, which would take the focus and move its own selection.
        e.Handled = true;
        _panel.Focus();
        RightPress(e.GetPosition(_panel));
    }

    internal void RightPress(Point at)
    {
        if (Range() is not { } range || Locate(at) is not { } spot) return;
        if (Compare(spot, range.From) < 0 || Compare(spot, range.To) > 0) Clear();
    }

    private static bool IsControl(object source)
    {
        for (var at = source as DependencyObject; at != null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is ButtonBase or ScrollBar) return true;
            if (at is TextBox) return false;
        }
        return false;
    }

    // ------------------------------------------------------------------- the keys and the focus

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && HasSelection)
        {
            e.Handled = true;
            Clear();
        }
        else if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            e.Handled = true;
            Extend(e.Key);
        }
    }

    /// <summary>Shift and an arrow move the end of the selection, from one message to the next.</summary>
    internal void Extend(Key arrow)
    {
        if (!Alive() || _active is not { } end) return;
        var lines = Lines();
        var at = lines.IndexOf(end.Line);
        var text = end.Line.Text;
        _unit = Unit.Character;
        switch (arrow)
        {
            case Key.Left when end.Index > 0:
                _active = end with { Index = ChatCopyText.PreviousCharacter(text, end.Index) };
                break;
            case Key.Left when at > 0:
                _active = new Spot(lines[at - 1], lines[at - 1].Text.Length);
                break;
            case Key.Right when end.Index < text.Length:
                _active = end with { Index = ChatCopyText.NextCharacter(text, end.Index) };
                break;
            case Key.Right when at < lines.Count - 1:
                _active = new Spot(lines[at + 1], 0);
                break;
            case Key.Up or Key.Down:
                var row = end.Line.GetLineIndexFromCharacterIndex(end.Index) + (arrow == Key.Up ? -1 : 1);
                if (row >= 0 && row < end.Line.LineCount)
                {
                    var caret = end.Line.GetRectFromCharacterIndex(end.Index);
                    _active = new Spot(end.Line, IndexAt(end.Line, new Point(caret.X, caret.Y + (arrow == Key.Up ? -.5 : 1.5) * caret.Height)));
                }
                else if (arrow == Key.Up) _active = at > 0 ? new Spot(lines[at - 1], 0) : end with { Index = 0 };
                else _active = at < lines.Count - 1 ? new Spot(lines[at + 1], lines[at + 1].Text.Length) : end with { Index = text.Length };
                break;
        }
        Paint();
    }

    /// <summary>Writing, or another control, ends the selection. Going to another program does not (it
    /// may be to paste it), nor does its own menu.</summary>
    private void OnFocusLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is null or MenuItem or ContextMenu) return;
        if (e.NewFocus is DependencyObject to && Of(to) == this) return;
        Clear();
    }

    /// <summary>A press elsewhere in the window, on something that takes no focus.</summary>
    private void OnWindowPress(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Visual at || _window == null || !_window.IsAncestorOf(at)) return;
        // The chat answers for itself, and its bar only moves it.
        if (at == _scroller || _scroller.IsAncestorOf(at)) return;
        Clear();
    }

    private void WatchTheWindow(bool on)
    {
        if (on == (_window != null)) return;
        if (on)
        {
            _window = Window.GetWindow(_panel);
            if (_window != null) _window.PreviewMouseLeftButtonDown += OnWindowPress;
            return;
        }
        _window!.PreviewMouseLeftButtonDown -= OnWindowPress;
        _window = null;
    }

    // ------------------------------------------------------------------- the lines

    /// <summary>The chat's lines, top to bottom.</summary>
    private List<TextBox> Lines()
    {
        var found = new List<TextBox>();
        Walk(_panel);
        return found;

        void Walk(UIElement at)
        {
            switch (at)
            {
                case TextBox line when ChatText.IsLine(line): found.Add(line); break;
                case Panel panel: foreach (UIElement child in panel.Children) Walk(child); break;
                case Decorator { Child: { } child }: Walk(child); break;
            }
        }
    }

    /// <summary>Whether both ends are still in the chat, which drops its oldest rows and can be
    /// cleared.</summary>
    private bool Alive() => _anchor is { } a && _active is { } b && Of(a.Line) == this && Of(b.Line) == this;

    /// <summary>The place nearest to a point of the panel. Above a message (its name, the gap) is its
    /// start; beside a line is that end of the line.</summary>
    private Spot? Locate(Point at)
    {
        TextBox? last = null;
        foreach (var line in Lines())
        {
            if (line.ActualHeight <= 0) continue;
            var top = line.TranslatePoint(default, _panel).Y;
            if (at.Y < top) return new Spot(line, 0);
            if (at.Y < top + line.ActualHeight) return new Spot(line, IndexAt(line, _panel.TranslatePoint(at, line)));
            last = line;
        }
        return last == null ? null : new Spot(last, last.Text.Length);
    }

    /// <summary>The gap between two characters that is nearest to the point.</summary>
    private static int IndexAt(TextBox line, Point at)
    {
        var index = line.GetCharacterIndexFromPoint(at, snapToText: true);
        if (index < 0) return 0;
        var start = line.GetRectFromCharacterIndex(index);
        var end = line.GetRectFromCharacterIndex(index, trailingEdge: true);
        return at.X > (start.X + end.X) / 2 ? ChatCopyText.NextCharacter(line.Text, index) : index;
    }

    private int Compare(Spot a, Spot b)
    {
        if (a.Line == b.Line) return a.Index.CompareTo(b.Index);
        var lines = Lines();
        return lines.IndexOf(a.Line).CompareTo(lines.IndexOf(b.Line));
    }

    /// <summary>The two ends in order, grown to the words or the messages they stand on.</summary>
    private (Spot From, Spot To)? Range()
    {
        if (!Alive()) return null;
        var (low, high) = Compare(_anchor!.Value, _active!.Value) <= 0 ? (_anchor.Value, _active.Value) : (_active.Value, _anchor.Value);
        if (_unit == Unit.Character) return (low, high);
        var oneLine = low.Line == high.Line;
        // The start of a message is also the end of the gap over it, and that takes nothing of it.
        var stopsBefore = !oneLine && high.Index == 0;
        if (_unit == Unit.Message)
            return (low with { Index = 0 }, stopsBefore ? high : high with { Index = high.Line.Text.Length });
        if (oneLine)
        {
            var word = ChatCopyText.WholeWords(low.Line.Text, low.Index, high.Index);
            return (low with { Index = word.From }, high with { Index = word.To });
        }
        if (low.Index < low.Line.Text.Length)
            low = low with { Index = ChatCopyText.WholeWords(low.Line.Text, low.Index, low.Index + 1).From };
        if (!stopsBefore) high = high with { Index = ChatCopyText.WholeWords(high.Line.Text, high.Index - 1, high.Index).To };
        return (low, high);
    }

    /// <summary>What is selected of each line, without the lines it only touches.</summary>
    private List<ChatPiece> Pieces()
        => Parts().Where(p => p.Length > 0)
            .Select(p => new ChatPiece(ChatText.AuthorOf(p.Line), p.Line.Text.Substring(p.Start, p.Length))).ToList();

    internal IEnumerable<(TextBox Line, int Start, int Length)> Parts()
    {
        if (Range() is not { } range) yield break;
        var inside = false;
        foreach (var line in Lines())
        {
            var first = line == range.From.Line;
            inside |= first;
            var start = first ? range.From.Index : 0;
            var end = line == range.To.Line ? range.To.Index : line.Text.Length;
            if (inside) yield return (line, start, Math.Max(0, end - start));
            if (line == range.To.Line) yield break;
        }
    }

    private void Paint()
    {
        var boxes = new List<Rect>();
        foreach (var (line, start, length) in Parts())
            if (length > 0) AddBoxes(boxes, line, start, start + length);
        if (_marks == null)
        {
            if (boxes.Count == 0) return;
            if (AdornerLayer.GetAdornerLayer(_panel) is not { } layer) return;
            layer.Add(_marks = new Marks(_panel));
        }
        _marks.Show(boxes);
        WatchTheWindow(boxes.Count > 0);
    }

    /// <summary>One box for each row of text the range covers.</summary>
    private void AddBoxes(List<Rect> boxes, TextBox line, int start, int end)
    {
        if (line.ActualHeight <= 0) return;
        var origin = line.TranslatePoint(default, _panel);
        // The space a row breaks at hangs past the text, out of the bubble of a private message.
        var edge = Math.Max(2, line.ActualWidth - 1);
        var last = line.GetLineIndexFromCharacterIndex(end - 1);
        for (var row = line.GetLineIndexFromCharacterIndex(start); row >= 0 && row <= last; row++)
        {
            var first = line.GetCharacterIndexFromLineIndex(row);
            var from = line.GetRectFromCharacterIndex(Math.Max(start, first));
            var to = line.GetRectFromCharacterIndex(Math.Min(end, first + line.GetLineLength(row)) - 1, trailingEdge: true);
            if (from.IsEmpty || to.IsEmpty) continue;
            boxes.Add(new Rect(origin.X + from.X, origin.Y + from.Y, Math.Max(2, Math.Min(to.X, edge) - from.X), from.Height));
        }
    }

    private void Forget()
    {
        _anchor = _active = null;
        Paint();
    }

    /// <summary>What is selected, painted over the chat and moving with it. A light blue and not the
    /// mod's accent, as it goes over the letters: it leaves them bright, and shows on the player's own
    /// messages, which are blue already.</summary>
    internal sealed class Marks : Adorner
    {
        private static readonly Brush Light = Frozen(Color.FromArgb(0x66, 0x7A, 0xB8, 0xFF));

        private static Brush Frozen(Color colour)
        {
            var brush = new SolidColorBrush(colour);
            brush.Freeze();
            return brush;
        }

        internal IReadOnlyList<Rect> Boxes { get; private set; } = Array.Empty<Rect>();

        internal Marks(UIElement chat) : base(chat) => IsHitTestVisible = false;

        internal void Show(IReadOnlyList<Rect> boxes)
        {
            if (boxes.SequenceEqual(Boxes)) return;
            Boxes = boxes;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            foreach (var box in Boxes) drawing.DrawRectangle(Light, null, box);
        }
    }
}
