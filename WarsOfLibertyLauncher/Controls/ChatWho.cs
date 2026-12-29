using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Who wrote a message (design 164): the photo with its badge and the name are ONE button, the gap
/// between them too, so over either both light up. The time and "Reply" stay out of it.
///
/// <para>A button and nothing else: the chat's panel takes the mouse to select text and only lets
/// buttons have it (<c>ChatSelection.IsControl</c>).</para>
/// </summary>
internal static class ChatWho
{
    internal const string WhoTag = "ChatWho";
    internal const string RingTag = "ChatWhoRing";

    /// <summary>The room the ring round a photo needs at the left of a list, which would cut it.</summary>
    internal const double RingRoom = 6;

    /// <param name="face">The photo with its badge (<see cref="RankedFace"/>); null where the chat has none.</param>
    /// <param name="textStart">Where the name starts, with a face.</param>
    internal static Button Build(TextBlock name, Grid? face, double faceSize, double textStart, string tip)
    {
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var line = new Grid();
        Ellipse? ring = null;
        if (face != null)
        {
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(textStart) });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            ring = new Ellipse
            {
                Tag = RingTag, Width = faceSize + 4, Height = faceSize + 4, Margin = new Thickness(-2),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Stroke = SocialParts.Hex("#5AA2F5"), StrokeThickness = 2, Visibility = Visibility.Hidden, IsHitTestVisible = false,
            };
            // Over the photo and under its badge.
            face.Children.Insert(1, ring);
            line.Children.Add(face);
            Grid.SetColumn(name, 1);
        }
        line.Children.Add(name);

        var who = new Button { Content = line, Tag = WhoTag, ToolTip = TooltipHelper.Wrap(tip), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        who.SetResourceReference(FrameworkElement.StyleProperty, "ChatWhoButton");
        AutomationProperties.SetName(who, tip);
        var atRest = name.Foreground;
        who.MouseEnter += (_, _) => Light(true);
        who.MouseLeave += (_, _) => Light(false);
        return who;

        void Light(bool on)
        {
            if (ring != null) ring.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            name.TextDecorations = on ? TextDecorations.Underline : null;
            name.Foreground = on ? Brushes.White : atRest;
        }
    }
}
