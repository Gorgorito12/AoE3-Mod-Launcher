using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The bell's bubble (design 171d): what it says, where it hangs and what pressing it does.</summary>
[Collection("wpf-and-language")]
public class BellBubbleTests
{
    private static void Run(Action body) => Assert.Null(DialogXamlTests.RunOnStaThread(body));

    private static void Lay(BellBubble bubble)
    {
        bubble.Measure(new Size(1000, 600));
        bubble.Arrange(new Rect(bubble.DesiredSize));
        bubble.UpdateLayout();
    }

    [Fact]
    public void AnotherNoticeChangesTheWordsAndPressingDoesTheLastOnes() => Run(() =>
    {
        var bubble = new BellBubble();
        var (first, second, changes) = (0, 0, 0);
        bubble.ShownChanged += (_, _) => changes++;
        bubble.Say("One", "Body", null, false, () => first++);
        bubble.Say("Two", "Other", null, false, () => second++);
        Assert.Equal(("Two", "Other"), bubble.SaidForTests);
        Assert.True(bubble.IsShown && bubble.LeavingForTests);
        Assert.Equal(1, changes);
        bubble.ButtonForTests.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal((0, 1, false), (first, second, bubble.IsShown));
        Assert.Equal(2, changes);
        Assert.False(bubble.LeavingForTests);
    });

    [Fact]
    public void ALongNoticeStaysAt312AndTwoLines() => Run(() =>
    {
        var bubble = new BellBubble();
        bubble.Say("Short", "One line", null, false, () => { });
        Lay(bubble);
        var one = bubble.ActualHeight;
        bubble.Say(string.Join(" ", Enumerable.Repeat("title", 40)), string.Join(" ", Enumerable.Repeat("body", 80)), null, false, () => { });
        Lay(bubble);
        Assert.Equal(312, bubble.ActualWidth);
        Assert.InRange(bubble.ActualHeight, one + 10, one + 20);
        Assert.False(bubble.ButtonForTests.Focusable);
        // Two lines of words, not two lines of height with one written.
        Assert.EndsWith("…", bubble.BodyForTests.Text);
        Assert.True(bubble.BodyForTests.ActualHeight > bubble.BodyForTests.LineHeight * 1.8);
    });

    [Theory]
    [InlineData(1400, 1262, 134)]
    [InlineData(1000, 862, 134)]
    [InlineData(400, 200, 76)]
    public void ItHangsFourBeyondTheBellAndNeverOffTheWindow(double host, double bellRight, double expected) =>
        Assert.Equal(expected, NotificationPlacement.BubbleRightMargin(host, bellRight));
}
