using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>"‹ Back to Matches" (design 168 F): the way back through the links that were followed. Where its
/// words do not fit there is only the arrow, with the words under the pointer.</summary>
public sealed class ReturnButton : Button
{
    private readonly TextBlock _words = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
    private string _says = "";

    public ReturnButton()
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(SocialParts.Icon("M12 4.5L6.5 10l5.5 5.5", 14, this, 2));
        line.Children.Add(_words);
        Content = line;
        Visibility = Visibility.Collapsed;
        VerticalAlignment = VerticalAlignment.Center;
        SetResourceReference(StyleProperty, "ReturnButton");
    }

    /// <summary>What it says, or nothing: then it is not there.</summary>
    public void Say(string words)
    {
        _says = words;
        _words.Text = words;
        Tag = RankBadge.ReducedEffects ? "flat" : null;
        AutomationProperties.SetName(this, words);
        Visibility = words.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    internal bool OnlyArrow => _words.Visibility != Visibility.Visible;

    /// <summary>How wide it is with its words, and without them.</summary>
    internal (double Whole, double Arrow) Widths()
    {
        var was = (_words.Visibility, Padding);
        double Wide(bool words)
        {
            Shape(words);
            InvalidateMeasure();
            Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return DesiredSize.Width - Margin.Left - Margin.Right;
        }
        var widths = (Wide(true), Wide(false));
        (_words.Visibility, Padding) = was;
        InvalidateMeasure();
        return widths;
    }

    /// <summary>With its words, or the arrow alone.</summary>
    internal void Shape(bool words)
    {
        _words.Visibility = words ? Visibility.Visible : Visibility.Collapsed;
        Padding = words ? new Thickness(9, 0, 12, 0) : new Thickness(6, 0, 6, 0);
        ToolTip = words ? null : TooltipHelper.Wrap(_says);
    }
}
