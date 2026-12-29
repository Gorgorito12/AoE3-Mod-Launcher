using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>What a chat shows over its end to whoever went up to read (design 164): how many messages
/// came since, or only the way down. One or the other, never both.</summary>
internal sealed class ChatNewest : Grid
{
    internal Button Notice { get; } = new();
    internal Button Arrow { get; } = new();
    private readonly TextBlock _words = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly FrameworkElement _notice;
    private readonly FrameworkElement _arrow;

    internal ChatNewest(Action go)
    {
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(0, 0, 0, 8);

        _words.SetResourceReference(TextBlock.FontSizeProperty, "MpMetaSize");
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(_words);
        var down = SocialParts.Icon(DownIcon, 13, "#FFFFFF", 2.2);
        down.Margin = new Thickness(7, 0, 0, 0);
        line.Children.Add(down);
        Notice.Content = line;
        Notice.SetResourceReference(StyleProperty, "ChatNewestNotice");
        Notice.Click += (_, _) => go();
        AutomationProperties.SetLiveSetting(Notice, AutomationLiveSetting.Polite);
        _notice = Raised(Notice, 14, .5);
        _notice.HorizontalAlignment = HorizontalAlignment.Center;

        Arrow.Content = SocialParts.Icon(DownIcon, 14, "#DCE7F5", 2.2);
        Arrow.SetResourceReference(StyleProperty, "ChatNewestArrow");
        Arrow.ToolTip = TooltipHelper.Wrap(Strings.Get("ChatToNewest"));
        AutomationProperties.SetName(Arrow, Strings.Get("ChatToNewest"));
        Arrow.Click += (_, _) => go();
        _arrow = Raised(Arrow, 15, .45);
        _arrow.HorizontalAlignment = HorizontalAlignment.Right;
        _arrow.Margin = new Thickness(0, 0, 10, 0);

        Children.Add(_notice);
        Children.Add(_arrow);
        Show(0, up: false);
    }

    internal const string DownIcon = "M10,4 V16 M5,11 L10,16 L15,11";

    internal void Show(int unseen, bool up)
    {
        if (unseen > 0) _words.Text = unseen == 1 ? Strings.Get("ChatNewOne") : Strings.Format("ChatNewMany", unseen);
        if (unseen > 0) AutomationProperties.SetName(Notice, _words.Text);
        _notice.Visibility = unseen > 0 ? Visibility.Visible : Visibility.Collapsed;
        _arrow.Visibility = unseen == 0 && up ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The shadow is a shape of its own behind the button: on the button it would blur its letters.</summary>
    private static Grid Raised(Button button, double radius, double opacity)
    {
        var over = new Grid();
        over.Children.Add(new Border
        {
            Background = SocialParts.Hex("#1A2C48"), CornerRadius = new CornerRadius(radius), IsHitTestVisible = false,
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 6, Direction = 270, Color = Colors.Black, Opacity = opacity },
            CacheMode = new BitmapCache(),
        });
        over.Children.Add(button);
        return over;
    }
}
