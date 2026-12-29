using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The community's activity when the launcher starts (design 164, G): when it is asked for again, what
/// a failure leaves on screen, and what is kept on disk.</summary>
[Collection("wpf-and-language")]
public class ActivityLoadTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly DateTime Now = new(2026, 12, 28, 20, 0, 0, DateTimeKind.Utc);

    private static void Set(MultiplayerTab tab, string name, object? value) => typeof(MultiplayerTab).GetField(name, Private)!.SetValue(tab, value);
    private static T Get<T>(MultiplayerTab tab, string name) => (T)typeof(MultiplayerTab).GetField(name, Private)!.GetValue(tab)!;
    private static void Call(MultiplayerTab tab, string method) => typeof(MultiplayerTab).GetMethod(method, Private)!.Invoke(tab, null);
    private static void Fail(MultiplayerTab tab, int how = 1)
    {
        Set(tab, "_activityError", Enum.ToObject(typeof(MultiplayerTab).GetField("_activityError", Private)!.FieldType, how));
        Call(tab, "ActivityFailed");
    }

    private static int Ghosts(MultiplayerTab tab) => tab.ActivityRecentList.Children.OfType<Border>().Count(b => Equals(b.Tag, "GhostMatch"));

    private static void Run(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try { body(); }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    // ---- When ----

    [Theory]
    [InlineData(1, false, 5)]
    [InlineData(2, false, 15)]
    [InlineData(3, false, 30)]
    [InlineData(4, false, 60)]
    [InlineData(5, false, 60)]
    [InlineData(400, false, 60)]
    [InlineData(1, true, 60)]
    public void TheWaitGrowsToAMinute(int failures, bool limited, int seconds)
        => Assert.Equal(TimeSpan.FromSeconds(seconds), ActivityRetry.After(failures, limited));

    /// <summary>THE ONE THAT MATTERS: a failure does not count as an answer. It did, and the first request of
    /// the launcher going wrong left the block empty for a minute.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AFailureIsAskedAgainAtItsTimeAndAnAnswerAMinuteLater()
    {
        Assert.True(ActivityRetry.IsDue(Now, DateTime.MinValue, DateTime.MinValue));
        Assert.False(ActivityRetry.IsDue(Now, DateTime.MinValue, Now.AddSeconds(5)));
        Assert.True(ActivityRetry.IsDue(Now.AddSeconds(5), DateTime.MinValue, Now.AddSeconds(5)));
        Assert.False(ActivityRetry.IsDue(Now.AddSeconds(59), Now, DateTime.MinValue));
        Assert.True(ActivityRetry.IsDue(Now.AddSeconds(60), Now, DateTime.MinValue));
    }

    [Fact]
    public void TheCountdownNeverSaysZero()
    {
        Assert.Equal(5, ActivityRetry.SecondsLeft(Now, Now.AddSeconds(5)));
        Assert.Equal(5, ActivityRetry.SecondsLeft(Now, Now.AddSeconds(4.2)));
        Assert.Equal(1, ActivityRetry.SecondsLeft(Now, Now.AddSeconds(-3)));
    }

    /// <summary>The quick ones go on behind another program; the one a minute that follows, and a server
    /// that said "not so often", wait to be looked at.</summary>
    [Fact]
    public void OnlyTheQuickOnesAskUnseen()
    {
        Assert.True(ActivityRetry.AsksUnseen(4, rateLimited: false));
        Assert.False(ActivityRetry.AsksUnseen(5, rateLimited: false));
        Assert.False(ActivityRetry.AsksUnseen(1, rateLimited: true));
    }

    // ---- What is on screen ----

    /// <summary>THE ONE THAT MATTERS: a failure takes nothing away. It emptied the whole block.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AFailureLeavesWhatIsOnScreen() => Run(() =>
    {
        var tab = PersonLinksTests.SignedIn(friends: false);
        var stats = StatsDemoData.Community();
        stats.RecentMatches = RoomListDemoData.RecentMatches(DateTime.UtcNow);
        tab.PaintActivityIfChanged(stats);
        var drawn = tab.ActivityRecentList.Children.Cast<UIElement>().ToList();
        Assert.NotEmpty(drawn);

        Fail(tab);
        Assert.Same(stats, Get<CommunityStats>(tab, "_communityStats"));
        Assert.Equal(drawn, tab.ActivityRecentList.Children.Cast<UIElement>());
        Assert.Equal(Visibility.Collapsed, tab.ActivityFailedNotice.Visibility);
        Assert.Equal(Visibility.Visible, tab.ActivityPeakCard.Visibility);
        Assert.Equal(Visibility.Visible, tab.ActivityMiddleCard.Visibility);
    });

    [Fact]
    public void WithNothingYetItIsGreyRowsAndThenTheNotice() => Run(() =>
    {
        var tab = PersonLinksTests.SignedIn(friends: false);
        tab.PaintActivityIfChanged(null);
        Assert.Equal(3, Ghosts(tab));
        Assert.Equal(Visibility.Visible, tab.ActivityRecentCard.Visibility);
        Assert.Equal(Visibility.Collapsed, tab.ActivityFailedNotice.Visibility);

        Fail(tab);
        Assert.Equal(0, Ghosts(tab));
        Assert.Equal(Visibility.Visible, tab.ActivityFailedNotice.Visibility);
        Assert.Equal("No se pudieron cargar las partidas", tab.ActivityFailedTitle.Text);
        Assert.Equal("Se vuelve a intentar en 5 s", tab.ActivityFailedWait.Text);
        Assert.Equal("Reintentar ahora", tab.ActivityRetryButton.Content);
        // It is said once, for the whole block.
        Assert.Equal(Visibility.Collapsed, tab.ActivityPeakCard.Visibility);

        Fail(tab, how: 2);
        Assert.Equal("Se vuelve a intentar en 60 s", tab.ActivityFailedWait.Text);

        // The answer, at last.
        var stats = StatsDemoData.Community();
        stats.RecentMatches = RoomListDemoData.RecentMatches(DateTime.UtcNow);
        Call(tab, "ActivityAnswered");
        tab.PaintActivityIfChanged(stats);
        Assert.Equal(Visibility.Collapsed, tab.ActivityFailedNotice.Visibility);
        Assert.Equal(0, Ghosts(tab));
        Assert.Equal(0, Get<int>(tab, "_activityFailures"));
    });

    /// <summary>"Try now" is a request, so the grey rows are back while it goes.</summary>
    [Fact]
    public void TryNowAsksAndShowsTheRows() => Run(() =>
    {
        var tab = PersonLinksTests.SignedIn(friends: false);
        Fail(tab);
        tab.ActivityRetryButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(3, Ghosts(tab));
        Assert.True(Get<bool>(tab, "_activityInFlight"));
    });

    /// <summary>Nobody signed in is not "loading": the block is not there.</summary>
    [Fact]
    public void SignedOutThereIsNothingToWaitFor() => Run(() =>
    {
        var tab = new MultiplayerTab();
        tab.PaintActivityIfChanged(null);
        Assert.Equal(0, Ghosts(tab));
        Assert.Equal(Visibility.Collapsed, tab.ActivityRecentCard.Visibility);
    });

    // ---- The disk ----

    [Fact]
    public void WhatIsSavedComesBackAsItWas()
    {
        var folder = Directory.CreateTempSubdirectory("wol-activity").FullName;
        try
        {
            var path = Path.Combine(folder, "deeper", ActivityStore.FileName);
            var stats = StatsDemoData.Community();
            stats.RecentMatches = RoomListDemoData.RecentMatches(DateTime.UtcNow);
            ActivityStore.Save(stats, path);
            var back = ActivityStore.Load(path);
            Assert.Equal(ActivityPaintKey.ContentOf(stats), ActivityPaintKey.ContentOf(back));

            File.WriteAllText(path, "{ \"leaderboard\": [ {");
            Assert.Null(ActivityStore.Load(path));
            ActivityStore.Clear(path);
            Assert.False(File.Exists(path));
            Assert.Null(ActivityStore.Load(path));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>Both ways out of a session forget it. Read off the source: neither can be run here without
    /// touching the real folder.</summary>
    [Fact]
    public void SigningOutForgetsIt()
    {
        var source = File.ReadAllText(Path.Combine(Project(), "Controls", "MultiplayerTab.xaml.cs"));
        foreach (var method in new[] { "public void SignOut()", "private void ExpireRejectedSession(string how)" })
        {
            var at = source.IndexOf(method, StringComparison.Ordinal);
            Assert.True(at > 0, method);
            Assert.Contains("ActivityStore.Clear()", source.Substring(at, 700));
        }
    }

    private static string Project()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "WarsOfLibertyLauncher", "App.xaml")))
                return Path.Combine(d.FullName, "WarsOfLibertyLauncher");
        throw new DirectoryNotFoundException("WarsOfLibertyLauncher");
    }
}
