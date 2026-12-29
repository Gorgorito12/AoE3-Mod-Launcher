using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Going through a page with the Tab key alone.</summary>
[Collection("wpf-and-language")]
public class KeyboardOnlyTests
{
    /// <summary>A window with the keyboard in it. On a desktop that gives it to nobody there is nothing to try.</summary>
    private static void Run(Func<FrameworkElement> build, Action<FrameworkElement> body) => Assert.Null(DialogXamlTests.RunOnStaThread(() =>
    {
        var content = build();
        var w = new Window { Content = content, Width = 400, Height = 400, ShowInTaskbar = false };
        w.Show();
        try
        {
            w.UpdateLayout();
            if (Keyboard.Focus(w) != null) body(content);
        }
        finally
        {
            w.Close();
            Settle();
        }
    }));

    private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static string Next()
    {
        var request = new TraversalRequest(FocusNavigationDirection.Next);
        if (Keyboard.FocusedElement is Hyperlink link) link.MoveFocus(request);
        else (Keyboard.FocusedElement as FrameworkElement)?.MoveFocus(request);
        return (Keyboard.FocusedElement as FrameworkElement)?.Name ?? (Keyboard.FocusedElement as FrameworkContentElement)?.Name ?? "";
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARowThatDoesNotFitIsNoStop(bool stack) => Run(() =>
    {
        // Two rows of links, and a row that is itself a button, in the height of one and a half.
        FrameworkElement Row(int n) => new Border { Height = 40, Child = new TextBlock(new Hyperlink(new Run("link")) { Name = "Link" + n }) };
        Panel rows = stack ? new FitStackPanel { Height = 60 } : new WholeRowsPanel { Columns = 1, MaxHeight = 60 };
        rows.Children.Add(Row(1));
        rows.Children.Add(Row(2));
        rows.Children.Add(new Button { Height = 40, Name = "Person3" });
        var all = new StackPanel();
        all.Children.Add(rows);
        all.Children.Add(new Button { Name = "After" });
        return all;
    }, all =>
    {
        Assert.Equal(new[] { "Link1", "After" }, new[] { Next(), Next() });
        // With room for them they are stops again.
        var rows = (Panel)((StackPanel)all).Children[0];
        rows.Height = 130;
        rows.MaxHeight = 130;
        all.UpdateLayout();
        Keyboard.Focus(Window.GetWindow(all));
        Assert.Equal(new[] { "Link1", "Link2", "Person3", "After" }, Enumerable.Range(0, 4).Select(_ => Next()).ToList());
    });

    [Fact]
    public void ACardOverThePageKeepsTheKeyboardAndGivesItBack() => Run(() =>
    {
        var page = new Grid();
        page.Children.Add(new Button { Name = "Opener" });
        return page;
    }, all =>
    {
        var page = (Grid)all;
        var opener = (Button)page.Children[0];
        opener.Focus();
        var close = MpAlertOverlay.ShowContent(page, _ => new StackPanel { Children = { new Button { Name = "One" }, new Button { Name = "Two" } } });
        page.UpdateLayout();
        Settle();
        Assert.Equal(new[] { "One", "Two", "One" }, new[] { Next(), Next(), Next() });
        close();
        Settle();
        Assert.Same(opener, Keyboard.FocusedElement);
    });
}
