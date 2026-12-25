using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The quick match card's spinner and pulse (design 86) follow the same rule as the rank badges:
/// they move only while animations are on, and "Effects and animations: Reduced" in Settings turns
/// them off as surely as the slow-PC governor does.
/// </summary>
[Collection("wpf-and-language")]
public class QuickCardMotionTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static int ClocksAfterMark(MultiplayerTab tab, QuickCardMark mark)
    {
        var el = (FrameworkElement)typeof(MultiplayerTab).GetMethod("BuildQuickCardMark", Private)!.Invoke(tab, new object[] { mark })!;
        static IEnumerable<FrameworkElement> With(DependencyObject e)
            => LogicalTreeHelper.GetChildren(e).OfType<FrameworkElement>().SelectMany(With).Prepend((FrameworkElement)e);
        var parts = With(el).ToList();
        foreach (var part in parts) part.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        var n = parts.Count(p => p.HasAnimatedProperties || p.RenderTransform is { HasAnimatedProperties: true });
        foreach (var part in parts) part.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        return n;
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_ReducedEffectsBuildTheMarksStill()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = true;
            LoopingLight.SeenOverride = () => true;
            try
            {
                var tab = new MultiplayerTab();
                Assert.Equal(1, ClocksAfterMark(tab, QuickCardMark.Spinner));
                Assert.Equal(1, ClocksAfterMark(tab, QuickCardMark.Pulse));
                Assert.Equal(0, ClocksAfterMark(tab, QuickCardMark.Found));

                RankBadge.SetUserReducedEffects(true);
                Assert.Equal(0, ClocksAfterMark(tab, QuickCardMark.Spinner));
                Assert.Equal(0, ClocksAfterMark(tab, QuickCardMark.Pulse));
                RankBadge.SetUserReducedEffects(false);

                RankBadge.AnimationsOverride = false;   // Windows' own "animations off"
                Assert.Equal(0, ClocksAfterMark(tab, QuickCardMark.Pulse));
            }
            finally
            {
                LoopingLight.SeenOverride = null;
                RankBadge.AnimationsOverride = null;
                RankBadge.SetUserReducedEffects(false);
            }
        });
        Assert.Null(error);
    }

    /// <summary>Turning the setting back off never re-lights a PC the governor found slow.</summary>
    [Fact]
    public void TheSettingAndTheGovernorAreKeptApart()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            try
            {
                RankBadge.SetReducedEffects(true);       // the governor
                RankBadge.SetUserReducedEffects(true);   // the setting
                RankBadge.SetUserReducedEffects(false);
                Assert.True(RankBadge.ReducedEffects);

                RankBadge.SetReducedEffects(false);
                Assert.False(RankBadge.ReducedEffects);

                RankBadge.SetUserReducedEffects(true);
                Assert.True(RankBadge.ReducedEffects);
            }
            finally
            {
                RankBadge.SetReducedEffects(false);
                RankBadge.SetUserReducedEffects(false);
            }
        });
        Assert.Null(error);
    }
}
