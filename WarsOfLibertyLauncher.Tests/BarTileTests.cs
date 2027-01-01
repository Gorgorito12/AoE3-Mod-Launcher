using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The title bar's two tiles, Friends and the bell (design 164, H): quiet with nothing waiting, blue
/// with the number in red when something does, and the same size as ever.</summary>
[Collection("wpf-and-language")]
public class BarTileTests
{
    private static readonly Thickness Quiet = new(11, 0, 12, 0), News = new(11, 0, 7, 0);

    private sealed record Tile(Button Button, Border Badge, TextBlock Count)
    {
        internal T Part<T>(string name) where T : FrameworkElement => (T)Button.Template.FindName(name, Button);

        internal void Show(int waiting, bool open, bool steady = false)
        {
            MainWindow.DressBarTile(Button, Badge, Count, waiting, open, Quiet, News, steady);
            Button.ApplyTemplate();
            Button.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Button.Arrange(new Rect(Button.DesiredSize));
            Button.UpdateLayout();
        }
    }

    private static Tile Build()
    {
        var count = new TextBlock { Style = (Style)Application.Current.FindResource("BarTileCount") };
        var badge = new Border { Child = count, Margin = new Thickness(9, 0, 0, 0), Style = (Style)Application.Current.FindResource("BarTileBadge") };
        var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Border { Width = 19, Height = 13 }, badge } };
        return new Tile(new Button { Content = line, Style = (Style)Application.Current.FindResource("NotificationBellButton") }, badge, count);
    }

    private static Color Of(Brush brush) => ((SolidColorBrush)brush).Color;
    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static void Run(Action body) => Assert.Null(DialogXamlTests.RunOnStaThread(body));

    /// <summary>Every state of the design's table: ground, rim, light and number, open and closed.</summary>
    [Theory]
    [InlineData(0, false, "#1782AFFF", "#3382AFFF")]
    [InlineData(0, true, "#1782AFFF", "#3382AFFF")]
    [InlineData(4, false, "#6B2F7FE0", "#BF5AA2F5")]
    [InlineData(4, true, "#6B2F7FE0", "#BF5AA2F5")]
    public void ItStandsOutOnlyWhileSomethingWaits(int waiting, bool open, string ground, string rim) => Run(() =>
    {
        var tile = Build();
        tile.Show(waiting, open);
        var box = tile.Part<Border>("border");
        Assert.Equal(Hex(ground), Of(box.Background));
        Assert.Equal(Hex(rim), Of(box.BorderBrush));
        Assert.Equal(waiting > 0 ? Visibility.Visible : Visibility.Hidden, tile.Part<OuterGlow>("glow").Visibility);
        Assert.Equal(open ? Visibility.Visible : Visibility.Hidden, tile.Part<Border>("over").Visibility);
        Assert.Equal(waiting > 0 ? Visibility.Visible : Visibility.Collapsed, tile.Badge.Visibility);
        Assert.Equal(Hex("#E5383B"), Of(tile.Badge.Background));
        if (waiting > 0) Assert.Equal(Colors.White, Of(tile.Button.Foreground));
        Assert.Equal(28, tile.Button.ActualHeight);
    });

    /// <summary>Where nothing moves the bell is a full blue, light and all (design 171f), and quiet once read.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhereNothingMovesTheBellIsFullBlue(bool open) => Run(() =>
    {
        var tile = Build();
        tile.Show(2, open, steady: true);
        var box = tile.Part<Border>("border");
        var glow = tile.Part<OuterGlow>("glow");
        Assert.Equal(Hex("#2F7FE0"), Of(box.Background));
        Assert.Equal(Hex("#8CBCF5"), Of(box.BorderBrush));
        Assert.Equal((Hex("#D92F7FE0"), true, Visibility.Visible), (glow.Color, glow.Always, glow.Visibility));
        Assert.Equal(Colors.White, Of(tile.Button.Foreground));
        Assert.Equal(open ? Visibility.Visible : Visibility.Hidden, tile.Part<Border>("over").Visibility);
        tile.Show(0, open, steady: true);
        Assert.Equal(Hex("#1782AFFF"), Of(box.Background));
        Assert.False(glow.Always);
    });

    /// <summary>Read, it is quiet again, and as wide as before.</summary>
    [Fact]
    public void WhenEverythingIsReadItGoesQuiet() => Run(() =>
    {
        var tile = Build();
        tile.Show(0, false);
        var width = tile.Button.ActualWidth;
        tile.Show(3, false);
        tile.Show(0, false);
        Assert.Equal(width, tile.Button.ActualWidth);
        Assert.Equal(Hex("#1782AFFF"), Of(tile.Part<Border>("border").Background));
        Assert.Null(tile.Button.Tag);
    });

    [Theory]
    [InlineData(4, "4")]
    [InlineData(12, "12")]
    [InlineData(150, "99+")]
    public void TheNumberIsSeenWhole(int waiting, string said) => Run(() =>
    {
        var tile = Build();
        tile.Show(waiting, false);
        Assert.Equal(said, tile.Count.Text);
        Assert.True(tile.Count.ActualWidth <= tile.Badge.ActualWidth, $"{tile.Count.ActualWidth} in {tile.Badge.ActualWidth}");
        Assert.True(tile.Badge.ActualWidth >= 18);
    });

    /// <summary>The light is behind the tile and is no effect: one over it would blur the word.</summary>
    [Fact]
    public void TheLightIsNoEffectAndGoesOutwards() => Run(() =>
    {
        var tile = Build();
        tile.Show(4, false);
        Assert.All(Parts(tile.Button), e => Assert.Null(e.Effect));
        var root = (Grid)VisualTreeHelper.GetParent(tile.Part<OuterGlow>("glow"));
        Assert.Equal(0, root.Children.IndexOf(tile.Part<OuterGlow>("glow")));
        Assert.True(OuterGlow.ShareAt(0, 12) is > .49 and < .51);
        Assert.True(OuterGlow.ShareAt(12, 12) < .04);
    });

    private static IEnumerable<UIElement> Parts(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement one) yield return one;
            foreach (var under in Parts(child)) yield return under;
        }
    }
}
