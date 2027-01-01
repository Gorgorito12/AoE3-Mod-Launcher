using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>A message as it can be answered: whose it is, what it says, and its id on the server.</summary>
internal sealed class ChatSaid(string? id, string author, string text, bool mine = false)
{
    /// <summary>Null for a line this launcher drew before the server gave it one (the room's own
    /// lines appear the moment they are sent). It is filled in when the server's copy arrives.</summary>
    internal string? Id { get; set; } = id;
    internal string Author { get; } = author;
    internal string Text { get; } = text;
    /// <summary>The player's own, where the author is the word "You": that word does not go after "Replying to".</summary>
    internal bool Mine { get; } = mine;
}

/// <summary>
/// "Reply" in every chat that can be written in: the word on each message, the line above the box
/// that says who is being answered (<see cref="ChatReplyBar"/>), and the quote over an answer.
///
/// <para>The launcher sends the id of the message and nothing of its text: the quote everybody sees is
/// written by the server from the message it kept. A server that does not say it takes one gets no
/// "Reply" drawn, or the answer would arrive without what it answers and nobody would know.</para>
/// </summary>
internal static class ChatReply
{
    internal const string LinkTag = "ChatReplyLink";
    internal const string QuoteTag = "ChatQuote";

    /// <summary>The room a "Reply" keeps from the text beside it.</summary>
    internal const double Gap = 8;

    internal static Button Link(ChatSaid said, Action<ChatSaid> reply)
    {
        var link = new Button { Content = Strings.Get("ChatReply"), Tag = LinkTag };
        link.SetResourceReference(FrameworkElement.StyleProperty, "ChatReplyLink");
        AutomationProperties.SetName(link, $"{Strings.Get("ChatReply")}: {said.Author}");
        link.Click += (_, _) => reply(said);
        return link;
    }

    /// <summary>The line over an answer: a bar, the name and the start of what was said, cut where the
    /// chat ends. The whole of what came is in the tooltip.</summary>
    /// <param name="show">Goes to the message quoted; null in a window that only reads the chat.</param>
    /// <param name="onBlue">Over the player's own bubble, where the grey of the others cannot be read.</param>
    internal static FrameworkElement Quote(string author, string text, Action? show, bool onBlue = false)
    {
        var name = new TextBlock { Text = author, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 110 };
        name.SetResourceReference(TextBlock.ForegroundProperty, "MpActionText");
        name.SetResourceReference(TextBlock.FontSizeProperty, "MpLabelSize");
        var words = new TextBlock { Text = OneLine(text), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gap, 0, 0, 0) };
        words.SetResourceReference(TextBlock.ForegroundProperty, "MpTextMuted");
        words.SetResourceReference(TextBlock.FontSizeProperty, "MpLabelSize");
        if (onBlue)
        {
            name.Foreground = SocialParts.Hex("#D3E5FC");
            words.Foreground = SocialParts.Hex("#C2D3EA");
        }
        var line = new DockPanel();
        DockPanel.SetDock(name, Dock.Left);
        line.Children.Add(name);
        line.Children.Add(words);

        var quote = new Button { Content = line, Tag = QuoteTag, Focusable = show != null, ToolTip = TooltipHelper.Wrap($"{author}: {text}") };
        quote.SetResourceReference(FrameworkElement.StyleProperty, "ChatQuote");
        AutomationProperties.SetName(quote, $"{author}: {text}");
        if (show == null) quote.Cursor = null;
        else quote.Click += (_, _) => show();
        return quote;
    }

    /// <summary>A text on the left, cut if it must be, what goes right after it, and "Reply" at the far
    /// end of the line.</summary>
    internal static FrameworkElement Head(FrameworkElement name, FrameworkElement? after, Button? link)
    {
        if (name is TextBlock text) text.TextTrimming = TextTrimming.CharacterEllipsis;
        var who = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
        if (after != null)
        {
            DockPanel.SetDock(after, Dock.Right);
            who.Children.Add(after);
        }
        who.Children.Add(name);
        if (link == null) return who;
        var line = new DockPanel();
        link.Margin = new Thickness(Gap, 0, 0, 0);
        DockPanel.SetDock(link, Dock.Right);
        line.Children.Add(link);
        line.Children.Add(who);
        return line;
    }

    internal static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>Who is being answered, above the box it is written in, with a cross to stop. It is not
/// there while nobody is.</summary>
internal sealed class ChatReplyBar : Border
{
    private ChatSaid? _said;

    public ChatReplyBar() => Visibility = Visibility.Collapsed;

    internal ChatSaid? Said
    {
        get => _said;
        set
        {
            _said = value;
            Visibility = value == null ? Visibility.Collapsed : Visibility.Visible;
            Draw();
        }
    }

    /// <summary>Whether there was anybody to stop answering.</summary>
    internal bool Cancel()
    {
        if (_said == null) return false;
        Said = null;
        return true;
    }

    /// <summary>Also for another language: the bar is the one part of this that is not "Reply".</summary>
    internal void Draw()
    {
        Child = null;
        if (_said is not { } said) return;
        SetResourceReference(BackgroundProperty, "MpActionSoftBg");
        SetResourceReference(BorderBrushProperty, "MpActionText");
        BorderThickness = new Thickness(2, 0, 0, 0);
        CornerRadius = new CornerRadius(4);
        Padding = new Thickness(9, 4, 4, 5);

        var stop = new Button { Width = 22, Height = 22, Content = SocialParts.Icon(SocialParts.ClearIcon, 10, "#A8BCD2", 2), ToolTip = TooltipHelper.Wrap(Strings.Get("ChatReplyCancel")) };
        stop.SetResourceReference(StyleProperty, "ChatReplyStop");
        AutomationProperties.SetName(stop, Strings.Get("ChatReplyCancel"));
        AutomationProperties.SetAutomationId(stop, "ChatReplyStop");
        stop.Margin = new Thickness(ChatReply.Gap, 0, 0, 0);
        stop.VerticalAlignment = VerticalAlignment.Center;
        stop.Click += (_, _) => Cancel();

        var who = Line(said.Mine ? Strings.Get("ChatReplyingToYou") : Strings.Format("ChatReplyingTo", said.Author), "MpActionText");
        who.FontWeight = FontWeights.SemiBold;
        var words = new StackPanel();
        words.Children.Add(who);
        words.Children.Add(Line(ChatReply.OneLine(said.Text), "MpTextMuted"));

        var row = new DockPanel();
        DockPanel.SetDock(stop, Dock.Right);
        row.Children.Add(stop);
        row.Children.Add(words);
        Child = row;
    }

    private static TextBlock Line(string text, string colour)
    {
        var line = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis };
        line.SetResourceReference(TextBlock.FontSizeProperty, "MpLabelSize");
        line.SetResourceReference(TextBlock.ForegroundProperty, colour);
        return line;
    }
}
