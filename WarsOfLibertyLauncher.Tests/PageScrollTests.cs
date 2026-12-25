using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Design 157: the profile moves as Ranking's Matches does. A game's medals are twelve screens long, and the
/// wheel brought 48 px a notch, the bar took no press, and there was no way back up.
/// </summary>
[Collection("wpf-and-language")]
public class PageScrollTests
{
    // ---------------------------------------------------------------- the sums

    [Theory]
    [InlineData(-120, 3, 620)]
    [InlineData(120, 3, 380)]
    [InlineData(-120, 1, 540)]
    [InlineData(-120, 5, 700)]
    // "One screen at a time" and "nothing", which Windows also offers.
    [InlineData(-120, -1, 1100)]
    [InlineData(-120, 0, 500)]
    // A touchpad sends a quarter of a notch: a quarter of the way.
    [InlineData(-30, 3, 530)]
    // Two notches in one message.
    [InlineData(-240, 3, 740)]
    // Never past an end.
    [InlineData(-3000, 3, 2000)]
    [InlineData(3000, 3, 0)]
    public void ANotchIsWhatWindowsIsSetTo(int delta, int lines, double expected)
        => Assert.Equal(expected, PageScroll.Offset(500, delta, lines, viewport: 600, end: 2000));

    [Fact]
    public void APageThatFitsDoesNotMove()
        => Assert.Equal(0, PageScroll.Offset(0, -120, 3, viewport: 600, end: 0));

    [Theory]
    [InlineData(0, 600, false)]
    [InlineData(600, 600, false)]
    [InlineData(601, 600, true)]
    [InlineData(50, 0, false)]
    public void TheWayUpIsOfferedAScreenDown(double offset, double viewport, bool shows)
        => Assert.Equal(shows, PageScroll.ShowsTop(offset, viewport));

    // ---------------------------------------------------------------- the wheel

    private static void OnSta(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage(Strings.LangEs);
                body();
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    private static Style Of(string key) => (Style)Application.Current.FindResource(key);

    private static ScrollViewer Page(string style, UIElement content) => new()
    {
        Style = Of(style), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = content,
    };

    private static void Lay(FrameworkElement e, double width, double height)
    {
        e.Measure(new Size(width, height));
        e.Arrange(new Rect(0, 0, width, height));
        e.UpdateLayout();
    }

    /// <summary>The same, and lets what was posted meanwhile happen.</summary>
    private static void Settle(FrameworkElement e, double width, double height)
    {
        for (var i = 0; i < 4; i++)
        {
            Lay(e, width, height);
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }
    }

    private static MouseWheelEventArgs Wheel(UIElement over, int delta)
    {
        var e = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        over.RaiseEvent(e);
        return e;
    }

    private static readonly double Notch = PageScroll.Offset(0, -120, SystemParameters.WheelScrollLines, 400, 1e6);

    [Fact]
    public void AListInsideThePageGoesFirstWhileItCanMove() => OnSta(() =>
    {
        var row = new Border { Height = 600 };
        var list = new ScrollViewer { Height = 200, Content = row };
        var beside = new Border { Height = 3000 };
        var page = Page("MpPageScrollViewer", new StackPanel { Children = { list, beside } });
        Lay(page, 600, 400);

        Assert.False(Wheel(row, -120).Handled);
        page.UpdateLayout();
        Assert.Equal(0, page.VerticalOffset);
        // At its end there is nothing left for it: the page goes on.
        list.ScrollToEnd();
        page.UpdateLayout();
        Assert.True(Wheel(row, -120).Handled);
        page.UpdateLayout();
        Assert.Equal(Notch, page.VerticalOffset);
        // And back up it is the list's turn again.
        Assert.False(Wheel(row, 120).Handled);
        Assert.True(Wheel(beside, 120).Handled);
        page.UpdateLayout();
        Assert.Equal(0, page.VerticalOffset);
    });

    /// <summary>A wheel spun fast sends several messages before the page is laid out again.</summary>
    [Fact]
    public void NoNotchIsLostWhenTheyComeTogether() => OnSta(() =>
    {
        var content = new Border { Height = 5000 };
        var page = Page("MpPageScrollViewer", content);
        Lay(page, 600, 400);
        for (var i = 0; i < 4; i++) Wheel(content, -120);
        page.UpdateLayout();
        Assert.Equal(4 * Notch, page.VerticalOffset);
        // Moved by something else meanwhile, it starts from where it is.
        page.ScrollToTop();
        page.UpdateLayout();
        Wheel(content, -120);
        page.UpdateLayout();
        Assert.Equal(Notch, page.VerticalOffset);
    });

    /// <summary>A menu open over the page is in a window of its own.</summary>
    [Fact]
    public void AMenuOverThePageKeepsItsWheel() => OnSta(() =>
    {
        var inMenu = new Border();
        var menu = new Popup { Child = inMenu };
        var content = new StackPanel { Height = 3000, Children = { menu } };
        var page = Page("MpPageScrollViewer", content);
        Lay(page, 600, 400);
        Assert.False(PageScroll.IsForThePage(page, inMenu, -120));
        Assert.True(PageScroll.IsForThePage(page, content, -120));
        // A word inside a text is no Visual, and is still on the page.
        var word = new System.Windows.Documents.Run("x");
        content.Children.Add(new TextBlock(word));
        page.UpdateLayout();
        Assert.True(PageScroll.IsForThePage(page, word, -120));
    });

    // ---------------------------------------------------------------- the bar

    private static IEnumerable<T> Seen<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Seen<T>(child)) yield return deeper;
        }
    }

    private static ScrollBar BarOf(ScrollViewer page) => (ScrollBar)page.Template.FindName("PART_VerticalScrollBar", page);

    private static Track TrackOf(ScrollBar bar) => (Track)bar.Template.FindName("PART_Track", bar);

    private static Rect Box(FrameworkElement e, Visual on) => e.TransformToAncestor(on).TransformBounds(new Rect(e.RenderSize));

    [Theory]
    [InlineData("MpOverlayScrollViewer")]
    [InlineData("MpPageScrollViewer")]
    public void APressBesideTheThumbGoesStraightThere(string style) => OnSta(() =>
    {
        var page = Page(style, new Border { Height = 20000 });
        Lay(page, 600, 400);
        var bar = BarOf(page);
        var track = TrackOf(bar);
        Assert.True(PageScroll.GetJump(bar));

        PageScroll.JumpTo(bar, new Point(4, track.ActualHeight / 2));
        Assert.Equal(page.ScrollableHeight / 2, page.VerticalOffset, 1);
        // The thumb is centred under the pointer, which is what lets the same press go on dragging it.
        Assert.Equal(track.ActualHeight / 2, Box(track.Thumb, track).Top + track.Thumb.ActualHeight / 2, 1);

        PageScroll.JumpTo(bar, new Point(4, 0));
        Assert.Equal(0, page.VerticalOffset);
        PageScroll.JumpTo(bar, new Point(4, track.ActualHeight));
        Assert.Equal(page.ScrollableHeight, page.VerticalOffset, 1);
        // Of a page fifty screens long it would be 8 tall, and nobody could take hold of it.
        Assert.Equal(30, track.Thumb.ActualHeight, 1);
    });

    /// <summary>The whole press, as the bar hears it. Off the screen the pointer reads (0, 0): the top.</summary>
    [Fact]
    public void ThePressGoesOnAsADragAndOnTheThumbDoesNotJump() => OnSta(() =>
    {
        var page = Page("MpPageScrollViewer", new Border { Height = 5000 });
        Lay(page, 600, 400);
        var thumb = TrackOf(BarOf(page)).Thumb;
        // The tunnelling event, as the pointer raises it: the left button's own is direct.
        MouseButtonEventArgs Press(UIElement on)
        {
            var e = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
            on.RaiseEvent(e);
            return e;
        }

        page.ScrollToEnd();
        page.UpdateLayout();
        double end = page.VerticalOffset;
        Assert.False(Press(Seen<Border>(thumb).Single()).Handled);
        page.UpdateLayout();
        Assert.Equal(end, page.VerticalOffset);
        Assert.False(thumb.IsDragging);

        Assert.True(Press(TrackOf(BarOf(page))).Handled);
        Assert.Equal(0, page.VerticalOffset);
        Assert.True(thumb.IsDragging);
        thumb.CancelDrag();
    });

    /// <summary>What is seen does not move: a thumb of 4, two from the right edge, as when that was all the
    /// bar there was. What grows is what can be pressed.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void TheListsKeepTheirThumbWhereItWas(double scale) => OnSta(() =>
    {
        var page = Page("MpOverlayScrollViewer", new Border { Height = 3000 });
        page.UseLayoutRounding = true;
        ScaledLayout.Lay(page, scale, 600, 400);
        var bar = BarOf(page);
        Assert.Equal(8, bar.ActualWidth, 1);
        Assert.Equal(600, Box(bar, page).Right, 1);
        var seen = Box(Seen<Border>(TrackOf(bar).Thumb).Single(), page);
        Assert.InRange(seen.Width, 4 - .5 / scale, 4 + .5 / scale);
        Assert.InRange(seen.Right, 598 - .6 / scale, 598 + .6 / scale);
        // The rows still end where the bar begins.
        Assert.Equal(592, page.ViewportWidth, 1);
        Assert.NotNull(((Border)VisualTreeHelper.GetChild(bar, 0)).Background);
    });

    [Fact]
    public void ThePageIsAsWideWithTheBarAsWithoutIt() => OnSta(() =>
    {
        var content = new Border { Height = 3000 };
        var page = Page("MpPageScrollViewer", content);
        Lay(page, 780, 400);
        var bar = BarOf(page);
        Assert.Equal(Visibility.Visible, bar.Visibility);
        Assert.Equal(780, content.ActualWidth);
        // From 5 to 19 of the edge, so it is clear of the page's narrowest margin, 20, and of the window's
        // border, which is 6 with the line that is drawn in it.
        Assert.Equal(new Rect(761, 0, 14, 400), Box(bar, page));
        Assert.True(780 - Box(bar, page).Left < ProfileLayout.Side(new ProfileShape(true, false, false)));
        var track = Box(TrackOf(bar), page);
        Assert.Equal((4, 396), (track.Top, track.Bottom));
        var seen = Box(Seen<Border>(TrackOf(bar).Thumb).Single(), page);
        Assert.Equal((766, 770), (seen.Left, seen.Right));
        content.Height = 100;
        Lay(page, 780, 400);
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
        Assert.Equal(780, content.ActualWidth);
    });

    // ---------------------------------------------------------------- the way back up

    /// <summary>The profile's twin of ReplayBrowseTests.TheArrowAppearsDownTheListAndAFilterChangeGoesBackToTheTop.</summary>
    [Fact]
    public void InTheProfileTheArrowAppearsDownThePageAndTakesItBack() => OnSta(() =>
    {
        var window = new ProfileWindow();
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        var tall = new Border { Height = 5000 };
        window.ProfileBody.Children.Add(tall);
        Lay(root, 1100, 760);
        var (page, up) = (window.ProfileScroll, window.ProfileTopButton);
        Assert.Equal(Visibility.Collapsed, up.Visibility);

        page.ScrollToVerticalOffset(page.ViewportHeight);
        Lay(root, 1100, 760);
        Assert.Equal(Visibility.Collapsed, up.Visibility);
        Wheel(tall, -120);
        Lay(root, 1100, 760);
        Assert.Equal(Visibility.Visible, up.Visibility);
        Assert.Equal("Volver arriba", AutomationProperties.GetName(up));
        Assert.NotNull(up.ToolTip);
        // "Customize" opens over it.
        var layers = ((Panel)up.Parent).Children;
        Assert.True(layers.IndexOf(page) < layers.IndexOf(up) && layers.IndexOf(up) < layers.IndexOf(window.ProfilePopupHost));

        up.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Lay(root, 1100, 760);
        Assert.Equal(0, page.VerticalOffset);
        Assert.Equal(Visibility.Collapsed, up.Visibility);

        // In the other language, with the window open.
        Strings.SetLanguage(Strings.LangEn);
        window.ApplyStrings();
        Assert.Equal(Strings.Get("MpMatchesBackToTop"), AutomationProperties.GetName(up));
    });

    [Theory]
    [InlineData(1100, 40)]
    [InlineData(780, 36)]
    public void TheArrowStandsSixteenFromThePagesEdge(double width, double right) => OnSta(() =>
    {
        var tab = new MultiplayerTab { SuppressLobbyShow = true };
        tab.OpenProfileOf("p1", "Kaiser", "kaiser");
        var window = (ProfileWindow)typeof(MultiplayerTab).GetField("_profileWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tab)!;
        window.Width = width;
        typeof(MultiplayerTab).GetMethod("RenderProfileTab", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tab, null);
        Assert.Equal(new Thickness(0, 0, right, 16), window.ProfileTopButton.Margin);
        tab.CloseProfileWindow();
    });

    [Fact]
    public void ThereIsOneArrowForTheTwoPages() => OnSta(() =>
    {
        var profile = new ProfileWindow().ProfileTopButton;
        var tab = new MultiplayerTab();
        tab.ShowDemoElo("rankingmatches");
        Settle(tab, 1440, 600);
        tab.MatchesScroll.ScrollToEnd();
        Settle(tab, 1440, 600);
        tab.MatchesScroll.ScrollToEnd();
        Settle(tab, 1440, 600);
        var matches = tab.MatchesTopButton;
        Assert.Same(profile.Style, matches.Style);
        Assert.Same(Of("MpMatchesTopButton"), matches.Style);
        Assert.Equal(new Size(46, 46), matches.RenderSize);
        var rings = Seen<Border>(matches).ToList();
        Assert.Equal(new[] { 46d, 40d }, rings.Select(b => b.ActualWidth));
        Assert.All(rings, b => Assert.Equal(b.ActualWidth / 2, b.CornerRadius.TopLeft));
        Assert.Equal(Color.FromRgb(0x2F, 0x7F, 0xE0), ((SolidColorBrush)rings[1].Background).Color);

        // At the end of the list it floats under the last match, never on it.
        var cards = Seen<UniformGrid>(tab.MatchesBody).SelectMany(g => g.Children.OfType<Border>()).ToList();
        Assert.True(cards.Max(c => Box(c, tab).Bottom) <= Box(matches, tab).Top);
    });

    /// <summary>A jump to the end with the bar asks for the next page, and once.</summary>
    [Fact]
    public void AJumpToTheEndOfMatchesBringsTheNextPageOnce() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        tab.ShowDemoElo("rankingmatches");
        Settle(tab, 1440, 600);
        List<string> Ids() => ((System.Collections.IEnumerable)typeof(MultiplayerTab)
            .GetField("_matchesItems", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tab)!)
            .Cast<Models.Multiplayer.CommunityMatch>().Select(m => m.Id).ToList();
        Assert.Equal(MultiplayerTab.MatchesPageSize, Ids().Count);
        var bar = BarOf(tab.MatchesScroll);
        PageScroll.JumpTo(bar, new Point(4, TrackOf(bar).ActualHeight));
        Settle(tab, 1440, 600);
        Assert.Equal(ReplayDemoData.Matches(DateTime.UtcNow).Count, Ids().Count);
        Assert.Equal(Ids().Count, Ids().Distinct().Count());
    });

    /// <summary>The bar and the wheel have one home, and Matches and the profile use it.</summary>
    [Fact]
    public void TheTwoPagesShareTheWheel() => OnSta(() =>
    {
        Assert.True(PageScroll.GetWheel(new MultiplayerTab().MatchesScroll));
        Assert.True(PageScroll.GetWheel(new ProfileWindow().ProfileScroll));
        // The rooms list keeps the one it had.
        Assert.False(PageScroll.GetWheel(new MultiplayerTab().RoomsListScroll));
    });
}
