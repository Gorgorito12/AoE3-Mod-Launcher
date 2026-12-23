using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>One choice of a <see cref="SegmentRow"/>. <paramref name="Gold"/> is what marks a
/// competitive option: gold is the colour of a match that counts, whatever the mod's is.</summary>
internal sealed record SegmentOption(object Key, string Text, string? Sub = null, bool Gold = false);

/// <summary>
/// The row of equal segments of the two creation dialogs (88, 81): room type, seats, observers,
/// tournament format. The selected one takes the mod's colour, so the colour is handed in rather
/// than read from a resource: a dialog can be about another mod than the one on screen.
/// </summary>
internal sealed class SegmentRow : Grid
{
    private readonly List<(SegmentOption Option, Button Button)> _items = new();
    private object? _selected;
    private Color _accent = Color.FromRgb(0x2F, 0x7F, 0xE0);

    /// <summary>The space between segments, in pixels (6, or 4 in the row of seven seats).</summary>
    public double Gap { get; set; } = 6;

    public double SegmentHeight { get; set; } = 34;

    /// <summary>Each segment as wide as its words ask, for options that are not the same length: in
    /// equal parts the longest one touched its edges with the text at 125 %.</summary>
    public bool ByLength { get; set; }

    /// <summary>The look of the new-tournament window (81, 108): unselected segments stand out of the
    /// card, the selected one glows in the mod's colour, and a segment GROWS with its text
    /// (<c>MinHeight</c>, wrapped lines) instead of cutting it. The weight never changes with the
    /// selection: that is what pushed "First come, first served" past its box (design 108).</summary>
    public bool Raised { get; set; }

    /// <summary>Raised when the player picks a segment, not when the code does.</summary>
    public event Action<object>? Picked;

    public IEnumerable<Button> Buttons
    {
        get
        {
            foreach (var item in _items) yield return item.Button;
        }
    }

    public object? Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Repaint();
        }
    }

    public Color Accent
    {
        get => _accent;
        set
        {
            _accent = value;
            Repaint();
        }
    }

    public void SetOptions(IReadOnlyList<SegmentOption> options)
    {
        Children.Clear();
        ColumnDefinitions.Clear();
        _items.Clear();
        for (var i = 0; i < options.Count; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ByLength ? options[i].Text.Length + 5 : 1, GridUnitType.Star) });
            var button = Build(options[i]);
            button.Margin = new Thickness(i == 0 ? 0 : Gap / 2, 0, i == options.Count - 1 ? 0 : Gap / 2, 0);
            SetColumn(button, i);
            Children.Add(button);
            _items.Add((options[i], button));
        }
        Repaint();
    }

    private Button Build(SegmentOption option)
    {
        var button = new Button();
        if (Raised)
        {
            button.MinHeight = SegmentHeight;
            button.Padding = option.Sub == null ? new Thickness(4, 0, 4, 0) : new Thickness(6, 7, 6, 7);
        }
        else button.Height = SegmentHeight;
        button.SetResourceReference(StyleProperty, "SegmentButton");
        var key = option.Key;
        // A segment whose content is a panel has no name UI Automation can read, so a screen
        // reader announced nothing and the testbed could not press it.
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, $"Segment:{key}");
        System.Windows.Automation.AutomationProperties.SetName(button, option.Text);
        button.Click += (_, _) =>
        {
            Selected = key;
            Picked?.Invoke(key);
        };
        if (option.Sub == null)
        {
            button.Content = option.Text;
            // The style's figures are for the rows of numbers; words are written like the rest.
            if (!int.TryParse(option.Text, out _))
                button.FontFamily = (FontFamily?)Application.Current?.TryFindResource("BodyFont") ?? button.FontFamily;
            return button;
        }
        var title = new TextBlock
        {
            Text = option.Text, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
        };
        title.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        var sub = new TextBlock
        {
            Text = option.Sub, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0),
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
        };
        sub.SetResourceReference(TextBlock.FontSizeProperty, "SetCaptionSize");
        ModDialogChrome.SetTightLine(1.1, title, sub);
        var stack = new StackPanel();
        stack.Children.Add(title);
        stack.Children.Add(sub);
        button.Content = stack;
        button.FontFamily = (FontFamily?)Application.Current?.TryFindResource("BodyFont") ?? button.FontFamily;
        return button;
    }

    private void Repaint()
    {
        foreach (var (option, button) in _items) Paint(button, Equals(option.Key, _selected), option.Gold, _accent, Raised);
    }

    /// <summary>The look of one segment; a loose pill of the same family (a copy) borrows it.</summary>
    internal static void Paint(Button button, bool on, bool gold, Color accent, bool raised = false)
    {
        button.Tag = on ? "active" : null;
        var look = raised ? RaisedLook(on, accent) : Look(gold, on, accent);
        if (raised)
        {
            // Fill, rim and glow say which one is chosen; the weight stays put (design 108).
            button.FontWeight = FontWeights.SemiBold;
            button.BorderThickness = new Thickness(on ? 1.5 : 1);
            ChoiceGlow.SetBrush(button, ChoiceGlow.For(on, accent));
        }
        button.Background = look.Fill;
        button.BorderBrush = new SolidColorBrush(look.Rim);
        button.Foreground = new SolidColorBrush(look.Text);
        if (button.Content is StackPanel { Children.Count: 2 } stack)
        {
            ((TextBlock)stack.Children[0]).Foreground = button.Foreground;
            if (raised)
            {
                ((TextBlock)stack.Children[0]).FontWeight = FontWeights.SemiBold;
                ((TextBlock)stack.Children[1]).FontWeight = FontWeights.Normal;
            }
            ((TextBlock)stack.Children[1]).Foreground = new SolidColorBrush(look.Sub);
        }
    }

    private static (Brush Fill, Color Rim, Color Text, Color Sub) RaisedLook(bool on, Color accent)
        => on
            ? (new SolidColorBrush(ModAccent.SelectionFill(accent)), Color.FromArgb(0xF2, accent.R, accent.G, accent.B),
               Colors.White, Color.FromRgb(0xDC, 0xE7, 0xF5))
            : (new SolidColorBrush(Color.FromRgb(0x1A, 0x2C, 0x48)), Color.FromArgb(0x38, 0x82, 0xAF, 0xFF),
               Color.FromRgb(0xDC, 0xE7, 0xF5), Color.FromRgb(0xA8, 0xBC, 0xD2));

    /// <summary>The four looks of the prototype's <c>seg()</c> and its gold variant.</summary>
    private static (Brush Fill, Color Rim, Color Text, Color Sub) Look(bool gold, bool on, Color accent)
    {
        if (gold && on)
        {
            var fill = new LinearGradientBrush(Color.FromRgb(0xD9, 0xB2, 0x5A), Color.FromRgb(0xB8, 0x90, 0x2F), 90);
            return (fill, Color.FromArgb(0xE6, 0xFF, 0xE2, 0x96), Color.FromRgb(0x1C, 0x14, 0x04), Color.FromRgb(0x3A, 0x2A, 0x08));
        }
        if (gold)
        {
            var mixed = ModAccent.Mix(Color.FromRgb(0xE6, 0xC0, 0x6A), ModAccent.Navy, .86);
            return (new SolidColorBrush(mixed), Color.FromArgb(0x80, 0xE6, 0xC0, 0x6A), Color.FromRgb(0xF2, 0xD9, 0x8F), Color.FromRgb(0xE6, 0xC0, 0x6A));
        }
        if (on)
        {
            return (new SolidColorBrush(ModAccent.SelectionFill(accent)), Color.FromArgb(0xA6, accent.R, accent.G, accent.B),
                    Colors.White, Color.FromRgb(0xDC, 0xE7, 0xF5));
        }
        return (new SolidColorBrush(Color.FromRgb(0x0D, 0x18, 0x28)), Color.FromArgb(0x38, 0x82, 0xAF, 0xFF),
                Color.FromRgb(0xC3, 0xD2, 0xE5), Color.FromRgb(0x8C, 0x9C, 0xB1));
    }
}
