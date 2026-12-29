using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Selecting over several messages of a chat, which are a text box each.</summary>
[Collection("wpf-and-language")]
public class ChatSelectionTests
{
    private static readonly string Nl = Environment.NewLine;

    /// <summary>A chat like the real ones: a header over a message, continuations, a day between.</summary>
    private sealed class Chat
    {
        internal readonly StackPanel Panel = new();
        internal readonly Grid Host = new() { Width = 300 };
        internal readonly ScrollViewer Scroller;
        internal readonly ChatSelection Picked;
        internal readonly List<TextBox> Lines = new();

        internal Chat(double height, params (string? Author, string Text)[] messages)
        {
            Scroller = new ScrollViewer { Content = Panel, Width = 300, Height = height, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Host.Children.Add(Scroller);
            Picked = ChatSelection.Attach(Panel, Scroller, notice: true);
            foreach (var (author, text) in messages) Add(author, text);
            Lay();
        }

        internal void Add(string? author, string text)
        {
            var line = ChatText.Build(text, 19, translate: author != null, author, key: $"{Lines.Count}");
            line.FontSize = 12.5;
            Lines.Add(line);
            var row = new StackPanel { Margin = new Thickness(0, 5, 0, 0), ContextMenu = line.ContextMenu };
            if (author != null) row.Children.Add(new TextBlock { Text = author, Height = 18 });
            row.Children.Add(line);
            // A mention has a border of its own around the row.
            Panel.Children.Add(Lines.Count % 2 == 0 ? new Border { Child = row } : row);
        }

        internal void Lay()
        {
            Host.Height = Scroller.Height;
            Host.Measure(new Size(300, Scroller.Height));
            Host.Arrange(new Rect(0, 0, 300, Scroller.Height));
            Host.UpdateLayout();
        }

        /// <summary>Twenty messages in a chat that shows a few, at its end.</summary>
        internal static Chat Long()
        {
            var chat = new Chat(120, Enumerable.Range(0, 20).Select(i => ((string?)"a", $"message {i}")).ToArray());
            chat.Picked.ScrollToEnd();
            chat.Lay();
            return chat;
        }

        /// <summary>The player moves the chat.</summary>
        internal void ReadAt(double offset)
        {
            Scroller.ScrollToVerticalOffset(offset);
            Lay();
        }

        internal void Arrives(string text)
        {
            Add("b", text);
            Picked.Arrived();
            Lay();
        }

        internal bool AtTheEnd => Scroller.ScrollableHeight > 0 && Math.Abs(Scroller.ScrollableHeight - Scroller.VerticalOffset) < 1;
        internal ChatNewest Newest => Host.Children.OfType<ChatNewest>().Single();
        internal bool Says(Button button) => VisualTreeHelper.GetParent(button) is Grid { Visibility: Visibility.Visible };

        /// <summary>Just before a character of a line.</summary>
        internal Point At(int line, int index)
        {
            var box = Lines[line];
            var end = index >= box.Text.Length;
            var r = box.GetRectFromCharacterIndex(end ? box.Text.Length - 1 : index, trailingEdge: end);
            return box.TranslatePoint(new Point(r.X + (end ? 1 : .5), r.Y + r.Height / 2), Panel);
        }

        internal void Drag(Point from, Point to, int clicks = 1)
        {
            Picked.Press(from, clicks, extend: false);
            Picked.DragTo(to);
            Picked.Release();
        }

        internal string[] Marked => Lines.Select(l => Picked.Parts().Where(p => p.Line == l)
            .Select(p => l.Text.Substring(p.Start, p.Length)).FirstOrDefault() ?? "").ToArray();
    }

    private static void Run(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try { body(); }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    private static Chat Today() => new(400,
        ("gorgorito_12", "@nathanr06 done"), ("gorgorito_12", "you can play now"), ("nathanr06", "ok"));

    /// <summary>THE ONE THAT MATTERS: the player dragged from "done" over "you can play now" and got
    /// only the first. Downwards and upwards.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void THE_ONE_THAT_MATTERS_ADragGoesOverSeveralMessages(bool upwards) => Run(() =>
    {
        var chat = Today();
        var (a, b) = (chat.At(0, 11), chat.At(1, 16));
        chat.Drag(upwards ? b : a, upwards ? a : b);
        Assert.Equal(new[] { "done", "you can play now", "" }, chat.Marked);
        Assert.Equal($"done{Nl}you can play now", chat.Picked.CopyText);
        Assert.Equal("done\nyou can play now", chat.Picked.TranslationText);
    });

    [Fact]
    public void ItStartsAndEndsInTheMiddleOfAWordAndTakesWhatIsBetween() => Run(() =>
    {
        var chat = Today();
        chat.Drag(chat.At(0, 13), chat.At(2, 1));
        Assert.Equal(new[] { "ne", "you can play now", "o" }, chat.Marked);
        Assert.Equal($"gorgorito_12: ne{Nl}gorgorito_12: you can play now{Nl}nathanr06: o", chat.Picked.CopyText);
        // Back again, in one line: the others let go.
        chat.Drag(chat.At(1, 4), chat.At(1, 7));
        Assert.Equal(new[] { "", "can", "" }, chat.Marked);
    });

    /// <summary>The name, the photo and the gaps answer too: from a name the drag takes that message
    /// whole, and from under the last one it takes it from its end.</summary>
    [Fact]
    public void ItCanStartOnANameOrInTheEmptySpace() => Run(() =>
    {
        var chat = Today();
        chat.Drag(new Point(2, 6), chat.At(1, 3));
        Assert.Equal(new[] { "@nathanr06 done", "you", "" }, chat.Marked);
        chat.Drag(new Point(150, 390), chat.At(1, 8));
        Assert.Equal(new[] { "", "play now", "ok" }, chat.Marked);
    });

    [Fact]
    public void ADoubleClickTakesTheWordAndATripleTheMessage() => Run(() =>
    {
        var chat = Today();
        chat.Drag(chat.At(1, 5), chat.At(1, 5), clicks: 2);
        Assert.Equal("can", chat.Picked.CopyText);
        chat.Drag(chat.At(1, 5), chat.At(2, 1), clicks: 2);
        Assert.Equal(new[] { "", "can play now", "ok" }, chat.Marked);
        chat.Drag(chat.At(1, 5), chat.At(1, 5), clicks: 3);
        Assert.Equal(new[] { "", "you can play now", "" }, chat.Marked);
    });

    [Fact]
    public void AClickLetsGoAndShiftGoesOnFromWhereItWas() => Run(() =>
    {
        var chat = Today();
        chat.Picked.SelectAll();
        Assert.Equal(chat.Lines.Select(l => l.Text), chat.Marked);
        chat.Drag(chat.At(0, 11), chat.At(0, 11));
        Assert.False(chat.Picked.HasSelection);
        Assert.All(chat.Marked, m => Assert.Equal("", m));
        chat.Picked.Press(chat.At(1, 3), 1, extend: true);
        chat.Picked.Release();
        Assert.Equal(new[] { "done", "you", "" }, chat.Marked);
    });

    [Fact]
    public void ShiftAndTheArrowsCrossFromOneMessageToTheNext() => Run(() =>
    {
        var chat = Today();
        chat.Drag(chat.At(0, 11), chat.At(0, 15));
        chat.Picked.Extend(Key.Right);
        chat.Picked.Extend(Key.Right);
        Assert.Equal(new[] { "done", "y", "" }, chat.Marked);
        chat.Picked.Extend(Key.Down);
        Assert.Equal(new[] { "done", "you can play now", "ok" }, chat.Marked);
        for (var i = 0; i < 3; i++) chat.Picked.Extend(Key.Left);
        Assert.Equal(new[] { "done", "you can play now", "" }, chat.Marked);
    });

    /// <summary>On the selection the menu is about all of it; on another message, about that one.</summary>
    [Fact]
    public void TheMenuIsAboutAllThatIsSelected() => Run(() =>
    {
        var chat = Today();
        chat.Drag(chat.At(0, 11), chat.At(1, 16));
        chat.Picked.RightPress(chat.At(1, 4));
        var menu = chat.Lines[1].ContextMenu!;
        ChatText.FillMenu(menu, chat.Lines[1], translate: true);
        Assert.All(menu.Items.OfType<MenuItem>(), i => Assert.True(i.IsEnabled));
        Assert.True(chat.Picked.HasSelection);

        chat.Picked.RightPress(chat.At(2, 1));
        Assert.False(chat.Picked.HasSelection);
        ChatText.FillMenu(menu, chat.Lines[2], translate: true);
        Assert.Equal(new[] { false, true, true }, menu.Items.OfType<MenuItem>().Select(i => i.IsEnabled));
    });

    /// <summary>A message that comes in the middle of a drag, or with text selected, does not move what
    /// is under the mouse. The chat goes to its end when the selection goes.</summary>
    [Fact]
    public void ANewMessageDoesNotMoveTheChatWhileSomethingIsSelected() => Run(() =>
    {
        var chat = Chat.Long();
        var end = chat.Scroller.VerticalOffset;
        chat.Picked.Press(chat.At(18, 0), 1, extend: false);
        chat.Arrives("one more");
        Assert.Equal(end, chat.Scroller.VerticalOffset);
        chat.Picked.DragTo(chat.At(19, 3));
        chat.Picked.Release();
        chat.Arrives("and another");
        Assert.Equal(end, chat.Scroller.VerticalOffset);
        Assert.Equal($"message 18{Nl}mes", chat.Picked.CopyText);
        Assert.Equal(2, chat.Picked.Unseen);

        // It was at its end, so it goes on following.
        chat.Picked.Clear();
        chat.Lay();
        Assert.True(chat.AtTheEnd);
        Assert.Equal(0, chat.Picked.Unseen);
        // A plain click does not hold it.
        chat.Drag(chat.At(20, 0), chat.At(20, 0));
        chat.Arrives("last");
        Assert.True(chat.AtTheEnd);
    });

    /// <summary>Whoever went up to read selects there: letting go of the selection does not take them down.</summary>
    [Fact]
    public void ASelectionFurtherUpLeavesTheChatWhereItIsBeingRead() => Run(() =>
    {
        var chat = Chat.Long();
        chat.ReadAt(100);
        chat.Drag(chat.At(4, 0), chat.At(5, 3));
        chat.Arrives("one more");
        Assert.Equal(100, chat.Scroller.VerticalOffset);
        chat.Picked.Clear();
        chat.Lay();
        Assert.Equal(100, chat.Scroller.VerticalOffset);
        Assert.Equal(1, chat.Picked.Unseen);
    });

    [Fact]
    public void AtItsEndTheChatFollowsWhatIsSaid() => Run(() =>
    {
        var chat = Chat.Long();
        chat.Arrives("one more");
        Assert.True(chat.AtTheEnd);
        // A few points short of the end is the end.
        chat.ReadAt(chat.Scroller.ScrollableHeight - ChatSelection.NearTheEnd);
        chat.Arrives("another");
        Assert.True(chat.AtTheEnd);
        Assert.Equal(0, chat.Picked.Unseen);
        Assert.False(chat.Says(chat.Newest.Notice));
        Assert.False(chat.Says(chat.Newest.Arrow));
    });

    [Fact]
    public void WhoWentUpIsNotMovedAndIsToldHowManyCame() => Run(() =>
    {
        var chat = Chat.Long();
        chat.ReadAt(100);
        // Nothing came yet: only the way down.
        Assert.True(chat.Says(chat.Newest.Arrow));
        Assert.False(chat.Says(chat.Newest.Notice));

        chat.Arrives("one");
        Assert.Equal(100, chat.Scroller.VerticalOffset);
        Assert.Equal(Strings.Get("ChatNewOne"), System.Windows.Automation.AutomationProperties.GetName(chat.Newest.Notice));
        chat.Arrives("two");
        // Who came into the room is in the chat, and is no message.
        chat.Add(null, "somebody came in");
        chat.Picked.Arrived(counts: false);
        chat.Lay();
        Assert.Equal(100, chat.Scroller.VerticalOffset);
        Assert.Equal(Strings.Format("ChatNewMany", 2), System.Windows.Automation.AutomationProperties.GetName(chat.Newest.Notice));
        Assert.True(chat.Says(chat.Newest.Notice));
        Assert.False(chat.Says(chat.Newest.Arrow));

        // Going down by hand clears it.
        chat.ReadAt(chat.Scroller.ScrollableHeight);
        Assert.Equal(0, chat.Picked.Unseen);
        Assert.False(chat.Says(chat.Newest.Notice));
        Assert.False(chat.Says(chat.Newest.Arrow));
        chat.Arrives("three");
        Assert.True(chat.AtTheEnd);
    });

    [Fact]
    public void TheNoticeTakesTheChatDown() => Run(() =>
    {
        var chat = Chat.Long();
        chat.ReadAt(100);
        chat.Drag(chat.At(4, 0), chat.At(5, 3));
        chat.Arrives("one");
        var seen = chat.Scroller.ViewportHeight;
        Assert.True(chat.Newest.Notice.IsTabStop && chat.Newest.Notice.Focusable);
        chat.Newest.Notice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        chat.Lay();
        // What was selected would hold it, so it is let go.
        Assert.True(chat.AtTheEnd);
        Assert.False(chat.Picked.HasSelection);
        Assert.False(chat.Says(chat.Newest.Notice));
        Assert.Equal(seen, chat.Scroller.ViewportHeight);

        chat.ReadAt(100);
        chat.Newest.Arrow.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        chat.Lay();
        Assert.True(chat.AtTheEnd);
    });

    /// <summary>One's own message, from the box under a chat read further up.</summary>
    [Fact]
    public void AMessageOfOnesOwnIsAlwaysInSight() => Run(() =>
    {
        var chat = Chat.Long();
        chat.ReadAt(100);
        chat.Arrives("somebody else's");
        chat.Add("me", "mine");
        chat.Picked.ScrollToEnd();
        chat.Lay();
        Assert.True(chat.AtTheEnd);
        Assert.Equal(0, chat.Picked.Unseen);
    });

    /// <summary>A photo that loads, a longer text, a smaller window: nobody moved the chat.</summary>
    [Fact]
    public void AChatAtItsEndStaysThereWhateverChangesItsHeight() => Run(() =>
    {
        var chat = Chat.Long();
        ((FrameworkElement)chat.Panel.Children[2]).Height = 90;
        chat.Lay();
        Assert.True(chat.AtTheEnd);
        chat.Scroller.Height = 80;
        chat.Lay();
        Assert.True(chat.AtTheEnd);
        chat.Scroller.Height = 200;
        chat.Lay();
        Assert.True(chat.AtTheEnd);

        chat.ReadAt(60);
        chat.Scroller.Height = 100;
        chat.Lay();
        Assert.Equal(60, chat.Scroller.VerticalOffset);
    });

    [Fact]
    public void TheOldestRowsGoWithoutMovingWhatIsBeingRead() => Run(() =>
    {
        var chat = Chat.Long();
        chat.ReadAt(200);
        double Top() => chat.Lines[9].TranslatePoint(default, chat.Scroller).Y;
        var before = Top();
        for (var i = 0; i < 3; i++)
        {
            chat.Add("b", $"more {i}");
            chat.Picked.DropOldest(20);
            chat.Picked.Arrived();
        }
        chat.Lay();
        Assert.Equal(20, chat.Panel.Children.Count);
        Assert.Equal(before, Top(), 1);
        Assert.False(chat.Picked.Following);
        Assert.Equal(3, chat.Picked.Unseen);

        chat.Picked.ScrollToEnd();
        chat.Lay();
        chat.Add("b", "last");
        chat.Picked.DropOldest(20);
        chat.Picked.Arrived();
        chat.Lay();
        Assert.True(chat.AtTheEnd);
    });

    /// <summary>The players' list is over the chat, and what is said meanwhile asks for the end of a
    /// chat with no size: coming back, it could stop short of it.</summary>
    [Fact]
    public void WhatIsSaidWhileItIsHiddenIsInSightWhenItIsShown() => Run(() =>
    {
        var chat = Chat.Long();
        chat.Host.Visibility = Visibility.Collapsed;
        chat.Lay();
        for (var i = 0; i < 6; i++) chat.Arrives($"while away {i}");
        chat.Host.Visibility = Visibility.Visible;
        chat.Lay();
        Assert.True(chat.AtTheEnd);
        Assert.Equal(0, chat.Picked.Unseen);
    });

    [Fact]
    public void ADragPastTheEdgeBringsWhatIsThere() => Run(() =>
    {
        var chat = new Chat(120, Enumerable.Range(0, 20).Select(i => ((string?)"a", $"message {i}")).ToArray());
        chat.ReadAt(0);
        chat.Picked.ScrollAtTheEdge(500);
        chat.Lay();
        Assert.Equal(0, chat.Scroller.VerticalOffset);
        chat.Picked.Press(chat.At(1, 0), 1, extend: false);
        chat.Picked.ScrollAtTheEdge(60);
        chat.Lay();
        Assert.Equal(0, chat.Scroller.VerticalOffset);
        chat.Picked.ScrollAtTheEdge(150);
        chat.Lay();
        var slow = chat.Scroller.VerticalOffset;
        Assert.True(slow > 0);
        chat.Picked.ScrollAtTheEdge(220);
        chat.Lay();
        Assert.True(chat.Scroller.VerticalOffset - slow > slow);
        chat.Picked.ScrollAtTheEdge(-400);
        chat.Lay();
        Assert.True(chat.Scroller.VerticalOffset < slow + 1);
    });

    /// <summary>The oldest rows go when there are too many, and the chat can be cleared: with an end of
    /// it gone there is no selection, and nothing fails.</summary>
    [Fact]
    public void ARowThatGoesTakesTheSelectionWithIt() => Run(() =>
    {
        var chat = Today();
        chat.Drag(chat.At(0, 11), chat.At(1, 16));
        chat.Panel.Children.RemoveAt(0);
        Assert.False(chat.Picked.HasSelection);
        chat.Picked.Extend(Key.Right);
        chat.Picked.Clear();
        Assert.Equal("", chat.Marked[1]);
        chat.Panel.Children.Clear();
        chat.Picked.SelectAll();
        chat.Picked.Press(new Point(5, 5), 1, extend: false);
        Assert.False(chat.Picked.Dragging);
    });

    /// <summary>A box that never had the focus does not paint its selection: with the lines selected
    /// and nothing to see, dragging looked as broken as before.</summary>
    [Fact]
    public void TheSelectionIsSeenWithoutTheFocus() => Run(() =>
    {
        var chat = Today();
        byte[] Picture()
        {
            chat.Lay();
            var shot = new RenderTargetBitmap(300, 400, 96, 96, PixelFormats.Pbgra32);
            shot.Render(chat.Scroller);
            var bytes = new byte[300 * 400 * 4];
            shot.CopyPixels(bytes, 300 * 4, 0);
            return bytes;
        }
        int Painted(byte[] picture, int line)
        {
            var top = (int)chat.Lines[line].TranslatePoint(default, chat.Scroller).Y;
            return Enumerable.Range(top * 300, 19 * 300).Count(i => picture[i * 4 + 3] > 60);
        }
        var before = Picture();
        chat.Drag(chat.At(0, 11), chat.At(1, 16));
        var after = Picture();
        Assert.True(Painted(after, 0) > Painted(before, 0) + 200);
        Assert.True(Painted(after, 1) > Painted(before, 1) + 600);
        Assert.Equal(Painted(before, 2), Painted(after, 2));
        chat.Picked.Clear();
        Assert.Equal(before, Picture());
    });

    /// <summary>A long message is marked row by row, and again when the chat changes width.</summary>
    [Fact]
    public void ALongMessageIsMarkedRowByRow() => Run(() =>
    {
        var chat = new Chat(400, ("a", string.Join(" ", Enumerable.Repeat("mensaje largo", 12))), ("a", "fin"));
        chat.Picked.SelectAll();
        IReadOnlyList<Rect> Boxes() => System.Windows.Documents.AdornerLayer.GetAdornerLayer(chat.Panel)!
            .GetAdorners(chat.Panel)!.OfType<ChatSelection.Marks>().Single().Boxes;
        var rows = chat.Lines[0].LineCount;
        Assert.True(rows > 2);
        Assert.Equal(rows + 1, Boxes().Count);
        Assert.All(Boxes(), b => Assert.InRange(b.Right, 5, chat.Panel.ActualWidth + 2));

        chat.Scroller.Width = 200;
        chat.Scroller.Measure(new Size(200, 400));
        chat.Scroller.Arrange(new Rect(0, 0, 200, 400));
        chat.Scroller.UpdateLayout();
        Assert.True(chat.Lines[0].LineCount > rows);
        Assert.Equal(chat.Lines[0].LineCount + 1, Boxes().Count);
    });

    /// <summary>A private conversation draws all its rows again for every message and every change of a
    /// friend's: what was selected stays selected.</summary>
    [Fact]
    public void APrivateConversationKeepsTheSelectionWhenItIsDrawnAgain() => Run(() =>
    {
        var w = new SocialWindow(new SocialHub(new PreviewSocialApi("", DateTimeOffset.Now), PreviewSocialApi.Me, PreviewSocialApi.Presence));
        w.LoadAsync(new SocialPerson { UserId = "demo-Kaiser" }).GetAwaiter().GetResult();
        var picked = ChatSelection.Of(w.TalkRows)!;
        picked.SelectAll();
        var before = picked.CopyText;
        Assert.Contains(Strings.Get("RmHostYou") + ": ", before);
        w.Receive(new DirectMessage { Id = long.MaxValue, FromId = "demo-Kaiser", ToId = PreviewSocialApi.Me, Body = "¿otra?", CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() }, "demo-Kaiser");
        Assert.Equal(before, picked.CopyText);
        picked.Clear();
        Assert.False(picked.HasSelection);
        w.Close();
    });
}
