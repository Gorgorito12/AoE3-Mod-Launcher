using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The three panels under the rooms page: the one drawn by key, the wrapping line and the list in
/// one or two columns.</summary>
[Collection("wpf-and-language")]
public class RoomsPanelsTests
{
    private static Border Box(double width, double height = 20) => new() { Width = width, Height = height };

    private static Rect At(UIElement element, UIElement parent)
        => new(element.TranslatePoint(new Point(0, 0), parent), element.RenderSize);

    /// <summary>
    /// The list is read again every few seconds. A piece whose key is the same keeps its element, wherever it
    /// moves to, and only the changed one is built again.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_APieceWithTheSameKeyKeepsItsElement()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var keyed = new KeyedPanel();
            var panel = new StackPanel();
            var built = 0;
            void Draw(params string[] keys) => keyed.Redraw(panel, keys.Select(k => new Piece(k, () => { built++; return new Border { Tag = k }; })));
            string Tags() => string.Join(" ", panel.Children.OfType<Border>().Select(b => b.Tag));

            Draw("a", "b", "c");
            var b = panel.Children[1];
            Draw("c", "b2", "a", "b");
            Assert.Equal("c b2 a b", Tags());
            Assert.Same(b, panel.Children[3]);
            Assert.Equal(4, built);

            // Two alike are two elements, and whatever somebody else put in the panel is taken out.
            panel.Children.Add(new Border { Tag = "stranger" });
            Draw("a", "a");
            Assert.Equal("a a", Tags());
            Assert.NotSame(panel.Children[0], panel.Children[1]);

            keyed.Forget(panel);
            Assert.Empty(panel.Children);
            Draw("a");
            Assert.Equal(6, built);
        });
        Assert.Null(error);
    }

    [Fact]
    public void AnElementIsFoundByItsAutomationId()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var inner = new Border();
            AutomationProperties.SetAutomationId(inner, "here");
            var root = new StackPanel { Children = { new Border(), new Border { Child = new Grid { Children = { inner } } } } };
            Assert.Same(inner, KeyedPanel.FindById(root, "here"));
            Assert.Null(KeyedPanel.FindById(root, "nowhere"));
        });
        Assert.Null(error);
    }

    /// <summary>What a line has left goes to the pieces that grow, up to the most they may; a piece that does
    /// not fit starts another line.</summary>
    [Fact]
    public void AFlexLineSharesWhatIsLeftAndWraps()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var panel = new FlexPanel { GapX = 10, GapY = 6 };
            var duel = panel.Add(new Border { Height = 40 }, basis: 200, grow: true, most: 300);
            var words = panel.Add(new Border { Height = 20 }, basis: 100, grow: true);
            var button = panel.Add(Box(50));
            void Lay(double width)
            {
                panel.Measure(new Size(width, double.PositiveInfinity));
                panel.Arrange(new Rect(0, 0, width, panel.DesiredSize.Height));
                panel.UpdateLayout();
            }

            Lay(600);
            Assert.Equal(300, duel.ActualWidth, 1);
            Assert.Equal(230, words.ActualWidth, 1);   // 600 - 300 - 50 - two gaps
            Assert.Equal(550, At(button, panel).X, 1);
            Assert.Equal(40, panel.DesiredSize.Height, 1);

            Lay(200);
            Assert.Equal(200, duel.ActualWidth, 1);
            Assert.Equal((0, 46), (At(words, panel).X, At(words, panel).Y));
            Assert.Equal(140, words.ActualWidth, 1);
            Assert.Equal(66, panel.DesiredSize.Height, 1);
        });
        Assert.Null(error);
    }

    /// <summary>With two columns the rows go in pairs, and a heading or an open room takes the whole line.</summary>
    [Fact]
    public void InTwoColumnsTheRowsGoInPairsAndAHeadingTakesTheLine()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var panel = new RoomsFlowPanel();
            var heading = RoomsFlowPanel.Full(new Border { Height = 20 });
            var rows = Enumerable.Range(0, 3).Select(_ => new Border { Height = 50 }).ToList();
            var second = RoomsFlowPanel.Full(new Border { Height = 20 });
            foreach (var child in new[] { heading, rows[0], rows[1], rows[2], second }) panel.Children.Add(child);
            void Lay()
            {
                panel.Measure(new Size(1012, double.PositiveInfinity));
                panel.Arrange(new Rect(0, 0, 1012, panel.DesiredSize.Height));
                panel.UpdateLayout();
            }

            Lay();
            Assert.Equal(190, panel.DesiredSize.Height, 1);
            Assert.All(rows, r => Assert.Equal(1012, r.ActualWidth, 1));

            panel.TwoColumns = true;
            Lay();
            Assert.Equal(140, panel.DesiredSize.Height, 1);
            Assert.Equal(new Rect(0, 20, 500, 50), At(rows[0], panel));
            Assert.Equal(new Rect(512, 20, 500, 50), At(rows[1], panel));
            // An odd one keeps its half: a row as wide as two would look like another kind of row.
            Assert.Equal(new Rect(0, 70, 500, 50), At(rows[2], panel));
            Assert.Equal(new Rect(0, 120, 1012, 20), At(second, panel));
        });
        Assert.Null(error);
    }

    /// <summary>The people of the empty page give way a whole row at a time: at 1100x700 with larger text
    /// the three rooms to open were cut in half under them.</summary>
    [Theory]
    [InlineData(double.PositiveInfinity, 3)]
    [InlineData(150, 3)]
    [InlineData(149, 2)]
    [InlineData(100, 2)]
    [InlineData(20, 1)]
    public void OnlyTheRowsThatFitWholeAreShown(double height, int rows)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var panel = new WholeRowsPanel { Columns = 3 };
            for (var i = 0; i < 8; i++) panel.Children.Add(new Border { Height = 50 });
            panel.Measure(new Size(300, height));
            Assert.Equal(rows, panel.RowsShown);
            Assert.Equal(rows * 50, System.Math.Max(panel.DesiredSize.Height, height < 50 ? 50 : 0));
            panel.Arrange(new Rect(panel.DesiredSize));
            Assert.Equal(new Rect(100, 0, 100, 50), At(panel.Children[1], panel));
            Assert.Equal(50, At(panel.Children[3], panel).Top);
        });
        Assert.Null(error);
    }
}
