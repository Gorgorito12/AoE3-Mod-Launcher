using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// What broke with the text at 125 %, the largest Settings offers, in the 2026-12-22 pass over
/// every screen: fixed widths that hold words side by side. In Spanish, the longer language.
/// </summary>
[Collection("wpf-and-language")]
public class LargeTextLayoutTests
{
    private const double Gap = 8;

    [Theory]
    [InlineData(Strings.LangEs)]
    [InlineData(Strings.LangEn)]
    public void TheHostsTagKeepsClearOfTheWaitingMark(string language) => AtLargeText(language, () =>
    {
        foreach (var host in new[] { true, false })
        {
            var dialog = new MatchFoundDialog(
                new MatchDuelist("Yo", new FrameworkElement { Width = 44, Height = 44 }, "1383 ELO"),
                new MatchDuelist("Ana", new FrameworkElement { Width = 44, Height = 44 }, "1642 ELO"),
                "1v1", true, "Ana", host, 20000, false, null);
            var root = Arrange((FrameworkElement)dialog.Content, dialog.Width);
            var tag = Descendants(root).OfType<Border>().Single(b => Equals(b.Tag, MatchFoundDialog.HostTag));
            var line = (DockPanel)tag.Parent;
            var mark = line.Children.OfType<FrameworkElement>().Single(c => c != tag);
            Assert.True(Between(mark, tag, root) >= Gap, $"{language}, host {host}: {Between(mark, tag, root)}");
        }
    });

    /// <summary>"gorgorito_12" was written "gorgorito…" beside its badge: a name of a usual length is drawn
    /// a little smaller, and only a longer one is cut.</summary>
    [Theory]
    [InlineData(Strings.LangEs)]
    [InlineData(Strings.LangEn)]
    public void AUsualNameIsReadWholeWhenARivalIsFound(string language) => AtLargeText(language, () =>
    {
        var dialog = new MatchFoundDialog(
            new MatchDuelist("gorgorito_12", new FrameworkElement { Width = 62, Height = 44 }, "1383 ELO"),
            new MatchDuelist("UnstoppableStre", new FrameworkElement { Width = 62, Height = 44 }, "1642 ELO"),
            "1v1", true, "Ana", true, 20000, false, null);
        var root = Arrange((FrameworkElement)dialog.Content, dialog.Width);
        var you = Descendants(root).OfType<TextBlock>().Single(t => Equals(t.Tag, MatchFoundDialog.YouTag));
        foreach (var text in new[] { "gorgorito_12", "UnstoppableStre" })
        {
            var name = Descendants(root).OfType<TextBlock>().Single(t => t.Text == text);
            var alone = new TextBlock { Text = text, FontFamily = name.FontFamily, FontSize = name.FontSize, FontWeight = name.FontWeight };
            alone.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(alone.DesiredSize.Width <= name.MaxWidth, $"{language}: {text} needs {alone.DesiredSize.Width}");
            var drawn = (Viewbox)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(name));
            Assert.True(drawn.ActualWidth >= name.ActualWidth * 0.78, $"{language}: {text} is drawn at {drawn.ActualWidth / name.ActualWidth:0.00}");
        }
        var mine = Descendants(root).OfType<TextBlock>().Single(t => t.Text == "gorgorito_12");
        Assert.True(Between(mine, you, root) >= 6.5, $"{language}: {Between(mine, you, root)}");
    });

    [Theory]
    [InlineData(Strings.LangEs)]
    [InlineData(Strings.LangEn)]
    public void TheGuidesFootnoteKeepsClearOfItsButton(string language) => AtLargeText(language, () =>
    {
        foreach (var kind in new[] { BadgeKind.Solo, BadgeKind.Team })
        {
            var root = Arrange(RankGuideTeamsTabTests.Card(RankGuideTeamsTabTests.Inputs(teamRank: 5), kind), double.PositiveInfinity);
            var all = Descendants(root).OfType<FrameworkElement>().ToList();
            var note = all.Single(e => Equals(e.Tag, "RankGuideFooter"));
            var open = all.Single(e => Equals(e.Tag, "RankGuideOpenRanking"));
            Assert.True(Between(note, open, root) >= Gap, $"{language}, {kind}: {Between(note, open, root)}");
        }
    });

    [Theory]
    [InlineData(Strings.LangEs)]
    [InlineData(Strings.LangEn)]
    public void TheCompatibilityDialogsThreeButtonsFit(string language) => AtLargeText(language, () =>
    {
        var dialog = new CompatibilityLayerDialog(@"C:\Games\age3y.exe", new AppCompatLayerInfo("RUNASADMIN", true, true, false, true));
        var root = Arrange((FrameworkElement)dialog.Content, dialog.Width);
        var last = Bounds(dialog.PrimaryAction, root);
        Assert.True(last.Right <= dialog.Width - 16, $"{language}: {last.Right} of {dialog.Width}");
        Assert.True(Between(dialog.LeftAction, dialog.CancelAction, root) >= Gap, language);
    });

    /// <summary>Beside "1 / 2" and "Quitar" a name was left with three letters.</summary>
    [Fact]
    public void TheRoomsPlayersColumnGrowsWithTheText() => AtLargeText(Strings.LangEs, () =>
    {
        double Column(double factor)
        {
            TextScale.Apply(factor);
            var window = new LobbyWindow(new MultiplayerSession(new LauncherConfig()));
            Arrange((FrameworkElement)window.Content, 980, 660);
            typeof(LobbyWindow).GetMethod("ApplyRoomGeometry", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null);
            var width = window.LobbyLeftColumnDef.Width.Value;
            window.Close();
            return width;
        }
        var plain = Column(1.0);
        Assert.Equal(plain * 1.25, Column(1.25), 1);
        Assert.Equal(plain, Column(0.9), 1);
    });

    [Theory]
    [InlineData(1.0, 280)]
    [InlineData(0.9, 280)]
    [InlineData(1.1, 308)]
    [InlineData(1.25, 320)]
    public void TheChatColumnGrowsWithTheTextUpToItsWideSize(double factor, double expected)
    {
        Assert.Equal(expected, RoomsActivityLayout.ChatWidth(1366, false, factor));
        Assert.Equal(RoomsActivityLayout.ChatWide, RoomsActivityLayout.ChatWidth(1920, false, factor));
        Assert.Equal(RoomsActivityLayout.ChatRail, RoomsActivityLayout.ChatWidth(1366, true, factor));
    }

    private static void AtLargeText(string language, System.Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            var before = Strings.Language;
            Strings.SetLanguage(language);
            TextScale.Apply(1.25);
            try { body(); }
            finally
            {
                TextScale.Apply(1.0);
                Strings.SetLanguage(before);
            }
        });
        Assert.Null(error);
    }

    private static FrameworkElement Arrange(FrameworkElement root, double width, double height = double.PositiveInfinity)
    {
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, double.IsInfinity(width) ? root.DesiredSize.Width : width,
            double.IsInfinity(height) ? root.DesiredSize.Height : height));
        root.UpdateLayout();
        return root;
    }

    private static Rect Bounds(FrameworkElement e, Visual root)
        => e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));

    /// <summary>The empty width between two elements of one row, whichever comes first.</summary>
    private static double Between(FrameworkElement a, FrameworkElement b, Visual root)
    {
        var (x, y) = (Bounds(a, root), Bounds(b, root));
        return x.Left <= y.Left ? y.Left - x.Right : x.Left - y.Right;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var d in Descendants(VisualTreeHelper.GetChild(root, i))) yield return d;
    }
}
