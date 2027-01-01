using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Changing tab: the line slides, the page comes up from a veil, and nothing is left behind.</summary>
[Collection("wpf-and-language")]
public class TabMotionTests
{
    [Fact]
    public void TheLineStartsWhereTheOldOneWas()
    {
        Assert.Equal((-100.0, 0.5), TabMotion.Start(0, 40, 100, 80));
        Assert.Equal((90.0, 2.0), TabMotion.Start(100, 80, 10, 40));
        Assert.Null(TabMotion.Start(10, 40, 10, 40));
        Assert.Null(TabMotion.Start(0, 0, 100, 80));
        Assert.Null(TabMotion.Start(0, 40, 100, 0));
    }

    /// <summary>With effects reduced both do nothing at all; otherwise both end by themselves. The veil
    /// never takes a click, so a press during the change reaches the page.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ItLeavesNothingBehind(bool fades)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            var was = WindowEntrance.Fades;
            WindowEntrance.Fades = () => fades;
            var style = (Style)Application.Current.FindResource("NavTabButton");
            var (from, to) = (new Button { Style = style, Content = "Library" }, new Button { Style = style, Content = "Multiplayer" });
            var veil = new Border { Background = Brushes.Black, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            var window = new Window
            {
                Width = 400, Height = 200, ShowActivated = false, ShowInTaskbar = false,
                Content = new Grid { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { from, to } }, veil } },
            };
            try
            {
                window.Show();
                window.UpdateLayout();
                var line = (FrameworkElement)to.Template.FindName(TabMotion.LineName, to);
                TabMotion.Slide(from, to);
                TabMotion.Reveal(veil);
                Assert.Equal(fades, line.RenderTransform is TransformGroup);
                Assert.Equal(fades ? Visibility.Visible : Visibility.Collapsed, veil.Visibility);
                // Again before the first one ends: a player who goes through the tabs quickly.
                TabMotion.Slide(from, to);
                TabMotion.Reveal(veil);

                var until = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < until && (veil.Visibility == Visibility.Visible || line.RenderTransform is TransformGroup)) Pump(30);
                Pump(TabMotion.SlideMs);
                Assert.Equal(Visibility.Collapsed, veil.Visibility);
                Assert.False(line.RenderTransform is TransformGroup);
                Assert.False(veil.HasAnimatedProperties);
            }
            finally
            {
                WindowEntrance.Fades = was;
                window.Close();
            }
        });
        Assert.Null(error);
    }

    [Fact]
    public void BothRowsOfTabsHaveTheLineThatSlides()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            var tab = new MultiplayerTab();
            Assert.False(tab.PageVeil.IsHitTestVisible);
            foreach (var button in new[] { tab.SubtabRooms, tab.SubtabTournaments, tab.SubtabRanking, tab.SubtabStats })
            {
                button.ApplyTemplate();
                Assert.NotNull(button.Template.FindName(TabMotion.LineName, button));
            }
        });
        Assert.Null(error);
    }

    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
