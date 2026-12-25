using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The lights that loop draw only while somebody can see them: measured in the running
/// launcher, two of them went on at 60 to 76 redraws a second behind a minimized window.</summary>
[Collection("wpf-and-language")]
public class LoopingLightTests
{
    private const string Nothing = "no active animation clocks";

    private static string Clocks()
    {
        RankBadgeClockTests.Tick();
        return DiagnosticLog.DescribeActiveClocks(Dispatcher.CurrentDispatcher);
    }

    private static (IAnimatable, DependencyProperty, Func<AnimationTimeline>) Fade(Ellipse dot)
        => (dot, UIElement.OpacityProperty, () => new DoubleAnimation(1, .4, TimeSpan.FromSeconds(1)));

    [Fact]
    public void THE_ONE_THAT_MATTERS_ItStopsWhenNobodyCanSeeItAndComesBack()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var seen = true;
            LoopingLight.SeenOverride = () => seen;
            RankBadge.AnimationsOverride = true;
            try
            {
                var dot = new Ellipse();
                LoopingLight.Attach(dot, onlyInFront: true, Fade(dot));
                Assert.Equal(Nothing, Clocks());   // not in a window yet

                dot.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Contains("Forever ×1", Clocks());

                seen = false;
                RankBadge.Reevaluate();   // minimized, or another program in front
                Assert.Equal(Nothing, Clocks());

                seen = true;
                RankBadge.Reevaluate();
                RankBadge.Reevaluate();   // told twice, one clock
                Assert.Contains("Forever ×1", Clocks());

                dot.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                Assert.Equal(Nothing, Clocks());
                RankBadge.Reevaluate();   // it no longer listens
                Assert.Equal(Nothing, Clocks());
            }
            finally { LoopingLight.SeenOverride = null; RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    [Fact]
    public void EndingItIsForGood()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            LoopingLight.SeenOverride = () => true;
            RankBadge.AnimationsOverride = true;
            try
            {
                var dot = new Ellipse();
                var end = LoopingLight.Attach(dot, onlyInFront: false, Fade(dot));
                dot.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Contains("Forever ×1", Clocks());
                end();
                Assert.Equal(Nothing, Clocks());
                dot.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Equal(Nothing, Clocks());
            }
            finally { LoopingLight.SeenOverride = null; RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    /// <summary>A loop with a rule of its own is how each of these leaks began.</summary>
    [Fact]
    public void ANewLoopGoesThroughHere()
    {
        // These two carry clocks of their own and follow the same rule.
        string[] own = { "LoopingLight.cs", "RankBadge.cs", "PortraitRing.cs" };
        var root = System.IO.Path.Combine(AgentRulesTests.RepoRoot(), "WarsOfLibertyLauncher");
        var others = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal))
            .Where(f => !f.Contains(@"\obj\", StringComparison.Ordinal) && !f.Contains(@"\bin\", StringComparison.Ordinal))
            .Where(f => !own.Contains(System.IO.Path.GetFileName(f)))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), "RepeatBehavior = [A-Za-z.]*RepeatBehavior\\.Forever|RepeatBehavior=\"Forever\""))
            .Select(System.IO.Path.GetFileName);
        Assert.Empty(others);
    }
}
