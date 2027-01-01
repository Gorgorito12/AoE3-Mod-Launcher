using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// A form that grows with its content never loses the edge of its last card, on any scale and on a
/// screen too short for it. Reported with "Create room": the amber Radmin card had no bottom line.
/// </summary>
[Collection("wpf-and-language")]
public class FormFitsTheScreenTests
{
    private static void Run(string language, Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try { Strings.SetLanguage(language); body(); }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>The reported state: a ranked 2v2 of the mod with the longest name, with Radmin off.</summary>
    private static CreateLobbyDialog Reported()
    {
        var tad = new ModProfile { Id = "aoe3-tad", DisplayName = "Age of Empires III: The Asian Dynasties" };
        var dialog = new CreateLobbyDialog(new MultiplayerSession(new LauncherConfig()), new List<ModProfile> { tad }, tad,
            _ => Task.FromResult("16bc0000000000c526"), _ => new ModCopyInfo(false, false, Array.Empty<ModCopyChoice>()),
            _ => Task.CompletedTask, openRadminHelp: () => { }, friends: true);
        dialog.SelectKind(RoomFormat.TwoVTwo);
        dialog.PaintNetwork(false, null);
        return dialog;
    }

    /// <summary>The window's content on its own, as the screen would lay it out at this scale.</summary>
    private static Border Host(Window dialog, double scale)
    {
        var root = (UIElement)dialog.Content;
        dialog.Content = null;
        var host = new Border { Child = root, UseLayoutRounding = true };
        ScaledLayout.Lay(host, scale, dialog.Width, 700);
        return host;
    }

    private static void Lay(Border host, double width, double height)
    {
        host.Measure(new Size(width, height));
        host.Arrange(new Rect(0, 0, width, height));
        host.UpdateLayout();
    }

    /// <summary>The rule over the seats' sum parts it from the choices. A rated room chooses no seats, but it
    /// does choose observers, for everybody: the rule is never left with nothing over it.</summary>
    [Fact]
    public void TheRuleOverTheSumAlwaysHasAChoiceOverIt() => Run("en", () =>
    {
        var dialog = Reported();
        var sum = (Border)dialog.FindName("SeatsSum");
        var observers = (FrameworkElement)dialog.FindName("ObserversBlock");
        Assert.Equal((1, Visibility.Visible), (sum.BorderThickness.Top, observers.Visibility));
        dialog.SelectKind(RoomFormat.Casual);
        Assert.Equal((1, Visibility.Visible), (sum.BorderThickness.Top, observers.Visibility));
    });

    [Theory]
    [InlineData("en", 1.0)]
    [InlineData("en", 1.25)]
    [InlineData("en", 1.5)]
    [InlineData("en", 1.75)]
    [InlineData("es", 1.0)]
    [InlineData("es", 1.75)]
    public void THE_ONE_THAT_MATTERS_TheLastCardKeepsItsBottomLine(string language, double scale) => Run(language, () =>
    {
        var dialog = Reported();
        var host = Host(dialog, scale);
        host.Measure(new Size(dialog.Width, double.PositiveInfinity));
        var needed = host.DesiredSize.Height;
        // The height it asks for, and a few pixels less: a window is whole pixels, and its frame,
        // its scale and the font of the day all move the last one.
        foreach (var short_ in new[] { 0.0, 1, 2, 4, 8 })
        {
            Lay(host, dialog.Width, needed - short_);
            Assert.DoesNotContain(LayoutAudit.Audit(host, "create room"), f => f.Kind == "EDGE");
        }
        dialog.Close();
    });

    [Fact]
    public void OnAShortScreenTheFormScrollsAndTheButtonsStay() => Run("es", () =>
    {
        var dialog = Reported();
        var host = Host(dialog, 1);
        var more = ((Grid)host.Child).Children.OfType<Border>().Single(b => b.Name == "MoreBelow");
        var height = ScreenRoom.DialogHeight(new Size(1280, 560));
        Lay(host, dialog.Width, height);
        Assert.True(dialog.Scroller.ScrollableHeight > 20);
        Assert.Equal(Visibility.Visible, more.Visibility);
        Assert.False(more.IsHitTestVisible);
        var button = dialog.CreateButton.TransformToAncestor(host).TransformBounds(new Rect(dialog.CreateButton.RenderSize));
        Assert.InRange(button.Bottom, 0, height);

        dialog.Scroller.ScrollToEnd();
        host.UpdateLayout();
        Assert.Equal(Visibility.Collapsed, more.Visibility);
        var card = dialog.NetCard.TransformToAncestor(dialog.Scroller).TransformBounds(new Rect(dialog.NetCard.RenderSize));
        Assert.True(dialog.Scroller.ViewportHeight - card.Bottom >= 10, $"{dialog.Scroller.ViewportHeight - card.Bottom:0.#} px under the last card");
        dialog.Close();
    });

    /// <summary>The two chips differ in their END: a long name gives way, the kind of room never.</summary>
    [Fact]
    public void ASuggestionNeverLosesTheKindOfRoom() => Run("en", () =>
    {
        var dialog = Reported();
        var host = Host(dialog, 1);
        Lay(host, 560, 900);
        Assert.Equal("Age of Empires III: The Asian Dynasties · Ranked 2v2", dialog.Suggest2.Tag);
        var words = ((DockPanel)dialog.Suggest2.Content).Children.OfType<TextBlock>().ToList();
        Assert.Equal(" · Ranked 2v2", words[0].Text);
        Assert.DoesNotContain(LayoutAudit.Audit(host, "create room"), f => f.Kind is "CUT" or "OUTSIDE" && f.Text.Contains("Ranked"));
        Assert.Contains(LayoutAudit.Audit(host, "create room"), f => f.Kind == "TRIM" && f.Text.StartsWith("Age of Empires"));
        dialog.Close();
    });

    /// <summary>The primary monitor is not always the launcher's, and asking for it throws on some
    /// remote desktops: every window asks <see cref="ScreenRoom"/>.</summary>
    [Fact]
    public void EveryWindowAsksTheSameQuestionAboutItsScreen()
    {
        var project = Path.Combine(RepoRoot(), "WarsOfLibertyLauncher");
        // The corner notices and the tray placement are about the primary screen, and guard the read.
        string[] own = { "ScreenRoom.cs", "DesktopToastWindow.cs", "TrayStartParking.cs", "RadminAssistantWindow.xaml.cs", "MainWindow.xaml.cs", "MainWindow.Compact.cs" };
        var stray = Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => !own.Contains(Path.GetFileName(f)) && File.ReadAllText(f).Contains("SystemParameters.WorkArea"))
            .Select(Path.GetFileName);
        Assert.Empty(stray);
    }

    [Fact]
    public void ThePretendedScreenIsReadStrictly()
    {
        Assert.Equal(new Size(1366, 728), ScreenRoom.Parse("1366x728"));
        Assert.Null(ScreenRoom.Parse(null));
        Assert.Null(ScreenRoom.Parse("1366"));
        Assert.Null(ScreenRoom.Parse("10x10"));
        Assert.Equal(696, ScreenRoom.DialogHeight(new Size(1366, 728)));
        Assert.Equal(320, ScreenRoom.DialogHeight(new Size(1366, 100)));
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "WarsOfLibertyLauncher"))) return dir.FullName;
        throw new InvalidOperationException("repository not found");
    }
}
