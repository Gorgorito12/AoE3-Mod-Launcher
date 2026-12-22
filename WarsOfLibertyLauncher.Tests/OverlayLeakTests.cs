using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The rank guide and the achievement card open over a window that lives as long as the launcher,
/// and no button the testbed can press opens them, so <c>leak_loop.py</c> cannot watch them: a
/// static event or a running clock that kept one alive would keep one more each time it opens.
/// </summary>
[Collection("wpf-and-language")]
public class OverlayLeakTests
{
    private const int Rounds = 30;

    [Fact]
    public void ThirtyRankGuidesLeaveNothingBehind()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            typeof(MultiplayerTab).GetField("_communityStats", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(tab, StatsDemoData.Community());
            AssertFreed(tab.TabRootGrid, () =>
            {
                tab.ShowRankGuide();
                return (Action)typeof(MultiplayerTab)
                    .GetField("_closeRankGuide", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tab)!;
            });
            GC.KeepAlive(tab);
        });
        Assert.Null(error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("legend")]   // the card of a rank, whose picture is the badge
    public void ThirtyAchievementCardsLeaveNothingBehind(string? art)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var host = new Grid();
            var model = new AchievementUnlockOverlay.Model(new Medal.Look("climb", 1, true, "g") { Art = art }, "Giant Slayer",
                "Beat someone with 200 more ELO", "Gold medal · 15 of 40 in Wars of Liberty", Colors.Gold);
            AssertFreed(host, () => AchievementUnlockOverlay.Show(host, model, () => { }, reducedEffects: false));
            GC.KeepAlive(host);
        });
        Assert.Null(error);
    }

    /// <summary>Opens and closes <paramref name="open"/> over the host, then counts the layers
    /// still alive. One may stay: WPF's input remembers the last element it looked at.</summary>
    private static void AssertFreed(Grid host, Func<Action> open)
    {
        host.Measure(new Size(1200, 700));
        host.Arrange(new Rect(0, 0, 1200, 700));
        var layers = new List<WeakReference>();
        for (int i = 0; i < Rounds; i++) OpenAndClose(host, open, layers);
        Assert.True(layers.Count >= Rounds, $"only {layers.Count} layers were seen opening");
        for (int i = 0; i < 3; i++)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        int alive = layers.Count(w => w.IsAlive);
        int perOpening = layers.Count / Rounds;
        Assert.True(alive <= perOpening, $"{alive} of {layers.Count} layers are still in memory after {Rounds} openings");
    }

    // Its own method, so no local of the loop keeps the last layer alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void OpenAndClose(Grid host, Func<Action> open, List<WeakReference> layers)
    {
        var before = host.Children.Cast<UIElement>().ToHashSet();
        var close = open();
        host.UpdateLayout();
        foreach (var layer in host.Children.Cast<UIElement>().Where(c => !before.Contains(c))) layers.Add(new WeakReference(layer));
        close();
        host.UpdateLayout();
    }
}
