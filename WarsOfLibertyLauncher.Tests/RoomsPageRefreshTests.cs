using System;
using System.IO;
using System.Reflection;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The Rooms page's background work — the 5-s list poll and the 3-s cell tick — pauses behind an
/// open room window and runs only on the Rooms page. Both used to run behind the window the player
/// was looking at, and the cell tick on every subtab.
/// </summary>
[Collection("wpf-and-language")]
public class RoomsPageRefreshTests
{
    [Theory]
    // signedIn, onRooms, roomWindowOpen, launcherActive, expected
    [InlineData(true, true, false, false, true)]
    [InlineData(true, true, false, true, true)]
    [InlineData(true, true, true, true, true)]     // the player came back to the launcher
    [InlineData(true, true, true, false, false)]   // THE ONE THAT MATTERS: behind the room window
    [InlineData(true, false, false, true, false)]  // another subtab
    [InlineData(false, true, false, true, false)]  // not signed in
    public void TheListPollsOnlyWhereSomebodyCanSeeIt(bool signedIn, bool onRooms, bool roomWindowOpen,
        bool launcherActive, bool expected)
        => Assert.Equal(expected, RoomsPageRefresh.ShouldPollList(signedIn, onRooms, roomWindowOpen, launcherActive));

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, true, false)]
    public void TheCellsTickOnlyOnTheRoomsPage(bool onRooms, bool roomWindowOpen, bool launcherActive, bool expected)
        => Assert.Equal(expected, RoomsPageRefresh.ShouldTickCells(onRooms, roomWindowOpen, launcherActive));

    /// <summary>A room announced on the live channel is asked for at once — only where the poll itself
    /// would run, and never with the tab hidden (that would spend the per-IP budget for nobody).</summary>
    [Theory]
    // signedIn, onRooms, tabVisible, roomWindowOpen, launcherActive, expected
    [InlineData(true, true, true, false, false, true)]   // THE ONE THAT MATTERS: on the list, it comes now
    [InlineData(true, true, false, false, true, false)]  // tab hidden
    [InlineData(true, false, true, false, true, false)]  // another subtab
    [InlineData(true, true, true, true, false, false)]   // behind the room window
    [InlineData(false, true, true, false, true, false)]  // signed out
    public void AnAnnouncedRoomIsFetchedOnlyWhereTheListIsShown(bool signedIn, bool onRooms, bool tabVisible,
        bool roomWindowOpen, bool launcherActive, bool expected)
        => Assert.Equal(expected, RoomsPageRefresh.ShouldRefreshOnAnnouncement(signedIn, onRooms, tabVisible, roomWindowOpen, launcherActive));

    /// <summary>
    /// THE MINIMIZED WINDOW (2026-11-13). It keeps IsVisible, so a launcher minimized on the Rooms
    /// page polled the list, re-asked it for every announced room and counted it all against the
    /// server's budget for nobody. Every rule now says no for it, whatever else is true.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AMinimizedWindowAsksTheServerForNothing()
    {
        Assert.False(RoomsPageRefresh.ShouldPollList(true, true, false, true, windowMinimized: true));
        Assert.False(RoomsPageRefresh.ShouldTickCells(true, false, true, windowMinimized: true));
        Assert.False(RoomsPageRefresh.ShouldRefreshOnAnnouncement(true, true, true, false, true, windowMinimized: true));
        // The Friends window is another window: while it can be seen, a friend's room is kept fresh in it.
        Assert.True(RoomsPageRefresh.ShouldRefreshOnAnnouncement(true, true, true, false, true, windowMinimized: true, friendsShowing: true));
        Assert.False(RoomsPageRefresh.ShouldRefreshOnAnnouncement(false, true, true, false, true, friendsShowing: true));
        // ...and the same window restored asks again.
        Assert.True(RoomsPageRefresh.ShouldPollList(true, true, false, true, windowMinimized: false));
    }

    [Theory]
    // signedIn, friendsShowing, pagePolls, seconds since the last answer, changes announced, expected
    [InlineData(true, true, false, 5, false, true)]
    [InlineData(true, true, false, 5, true, false)]    // the server announces changes: every 15 s is enough
    [InlineData(true, true, false, 15, true, true)]
    [InlineData(true, true, true, 60, false, false)]   // the Rooms page is already asking
    [InlineData(true, false, false, 60, false, false)] // closed or minimized
    [InlineData(false, true, false, 60, false, false)] // signed out
    public void TheFriendsWindowKeepsTheRoomsFreshOnItsOwn(bool signedIn, bool showing, bool pagePolls, int seconds, bool announced, bool expected)
        => Assert.Equal(expected, RoomsPageRefresh.ShouldPollForFriends(signedIn, showing, pagePolls, TimeSpan.FromSeconds(seconds), announced));

    [Theory]
    [InlineData(true, false)]   // the live channel announces rooms: the 90-s poll would only repeat it
    [InlineData(false, true)]   // no channel, or an older server: the poll is the only way to know
    public void TheNewRoomPollIsOnlyAFallbackForTheLiveChannel(bool livePushActive, bool expected)
        => Assert.Equal(expected, RoomsPageRefresh.ShouldPollForNewRooms(livePushActive));

    /// <summary>
    /// The poll is off as soon as the live channel GREETS, not after the first lobbies_changed —
    /// measured, a quiet tray polled every ~100 s until somebody happened to open a room — and back
    /// on the moment the channel drops.
    /// </summary>
    [Fact]
    public void TheLiveChannelsGreetingTurnsThePollOffAndItsDropTurnsItBackOn()
    {
        var src = File.ReadAllText(UiThreadAttributionTests.LauncherFile("Controls/MultiplayerTab.xaml.cs"));
        Assert.Contains("_liveChannelUp = true;", Slice(src, "case \"global_state\":", "break;"));
        Assert.Contains("_liveChannelUp = false;", Slice(src, "private void OnGlobalChatDisconnected(", "DiagnosticLog.Write("));
        Assert.Contains("internal bool LiveRoomPushActive => _liveChannelUp || _lobbiesChangedSeen;", src);
    }

    /// <summary>Every caller passes the window's state, and the fetch the rules do not cover —
    /// the refresh after a finished match — checks it itself.</summary>
    [Fact]
    public void EveryTimerAndPushHandlerAsksWhetherTheWindowIsMinimized()
    {
        var src = File.ReadAllText(UiThreadAttributionTests.LauncherFile("Controls/MultiplayerTab.xaml.cs"));
        Assert.Contains("windowMinimized: IsHostWindowMinimized()", Slice(src, "_roomsPingTimer.Tick +=", "});"));
        Assert.Contains("windowMinimized: IsHostWindowMinimized()", Slice(src, "_roomsListTimer.Tick +=", "});"));
        Assert.Contains("windowMinimized: IsHostWindowMinimized()",
            Slice(src, "private void QueueRoomsRefreshFromAnnouncement()", "if (_roomsAnnounceTimer == null)"));
        Assert.Contains("CatchUpAfterRestore();", Slice(src, "private void OnHostWindowStateChanged(", "\n    }"));

        var fresh = File.ReadAllText(UiThreadAttributionTests.LauncherFile("Controls/MultiplayerTab.Freshness.cs"));
        Assert.Contains("if (!IsVisible || IsHostWindowMinimized()) return;",
            Slice(fresh, "private void RefreshAfterMatchesChanged(", "\n    }"));

        var main = File.ReadAllText(UiThreadAttributionTests.LauncherFile("MainWindow.xaml.cs"));
        Assert.Contains("RoomsPageRefresh.ShouldPollForNewRooms",
            Slice(main, "private async Task PollNewRoomsAsync()", "ListLobbiesAsync"));
    }

    /// <summary>The frame handler queues the request instead of fetching per frame: a burst is one.</summary>
    [Fact]
    public void ABurstOfAnnouncementsIsOneRequest()
    {
        var source = File.ReadAllText(Path.Combine(LauncherDir(), "Controls", "MultiplayerTab.xaml.cs"));
        var body = source[source.IndexOf("private void QueueRoomsRefreshFromAnnouncement()", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("private void HandleLobbyCreatedFrame", StringComparison.Ordinal)];
        Assert.Contains("if (_roomsAnnounceTimer.IsEnabled) return;", body);
        Assert.Contains("RoomsPageRefresh.AnnouncementWait", body);
        Assert.True(RoomsPageRefresh.AnnouncementGapMs is > 0 and <= 1000);
    }

    /// <summary>A room is asked for the moment it is announced. Every one used to wait 300 ms for a
    /// burst that seldom comes; only a request that has just left makes the next one wait.</summary>
    [Theory]
    [InlineData(300, 0)]
    [InlineData(86_400_000, 0)]
    [InlineData(100, 200)]
    [InlineData(0, 300)]
    [InlineData(-5000, 0)]   // the PC's clock went back
    public void THE_ONE_THAT_MATTERS_ARoomIsAskedForTheMomentItIsAnnounced(int sinceAskedMs, int waitMs)
        => Assert.Equal(TimeSpan.FromMilliseconds(waitMs), RoomsPageRefresh.AnnouncementWait(TimeSpan.FromMilliseconds(sinceAskedMs)));

    /// <summary>
    /// No announcement is lost. One that came with an answer on its way was dropped, and the room it
    /// was about stayed missing (or stayed listed, closed) until the next poll, 15 s to a minute later;
    /// so did one that came while nobody could see the list.
    /// </summary>
    [Fact]
    public void NoAnnouncementIsLost()
    {
        var src = File.ReadAllText(UiThreadAttributionTests.LauncherFile("Controls/MultiplayerTab.xaml.cs"));
        var queue = Slice(src, "private void QueueRoomsRefreshFromAnnouncement()", "private void HandleLobbyCreatedFrame");
        Assert.Contains("_roomsChangeMissed = true;", queue);
        Assert.Contains("_roomsAskAgain = true;", queue);
        var list = Slice(src, "private async Task RefreshRoomsListAsync(", "private static string BuildRoomsSignature(");
        Assert.Contains("_roomsChangeMissed = _roomsAskAgain = false;", list);
        Assert.Contains("QueueRoomsRefreshFromAnnouncement();", list[list.LastIndexOf("finally", StringComparison.Ordinal)..]);
        Assert.Contains("missedChange: _roomsChangeMissed", Slice(src, "private void OnHostWindowActivated(", "\n    }"));

        Assert.True(RoomsPageRefresh.IsListDue(TimeSpan.FromSeconds(1), liveChangesSeen: true, launcherInFront: true, missedChange: true));
        Assert.False(RoomsPageRefresh.IsListDue(TimeSpan.FromSeconds(1), liveChangesSeen: true, launcherInFront: true));
    }

    private static string LauncherDir([System.Runtime.CompilerServices.CallerFilePath] string here = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "WarsOfLibertyLauncher"));

    /// <summary>Both timers ask the rule, and closing the room window brings the list current.</summary>
    [Fact]
    public void BothTimersGoThroughTheRuleAndClosingTheRoomRefreshesTheList()
    {
        var src = File.ReadAllText(UiThreadAttributionTests.LauncherFile("Controls/MultiplayerTab.xaml.cs"));

        var ping = Slice(src, "_roomsPingTimer.Tick +=", "});");
        Assert.Contains("_activeSubtab != Subtab.Rooms", ping);
        Assert.Contains("RoomsPageRefresh.ShouldTickCells", ping);
        Assert.True(ping.IndexOf("UpdateRoomsUpdatedLabel", StringComparison.Ordinal)
                    < ping.IndexOf("ShouldTickCells", StringComparison.Ordinal),
            "the 'updated X ago' label must keep ticking while the cells are paused");

        Assert.Contains("RoomsPageRefresh.ShouldPollList", Slice(src, "_roomsListTimer.Tick +=", "});"));

        var closed = Slice(src, "private void HandleLobbyWindowClosed(", "\n    private ");
        Assert.Contains("RefreshRoomsListAsync(quiet: true)", closed);
        Assert.True(closed.IndexOf("if (sample)", StringComparison.Ordinal)
                    < closed.IndexOf("RefreshRoomsListAsync", StringComparison.Ordinal),
            "a sample room is not a real one: it must not refresh the real list");
    }

    /// <summary>
    /// The viewer's own ping is said ONCE, above the list, and updated in place: the same
    /// TextBlock across every tick, with the text and colour of the latest reading. With no
    /// reading it hides rather than showing a dash.
    /// </summary>
    [Fact]
    public void MyPingIsUpdatedInPlaceAndHiddenWithoutAMeasure()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            var text = new TextBlock();

            MultiplayerTab.FillMyPing(text, null);
            Assert.Equal(System.Windows.Visibility.Collapsed, text.Visibility);

            MultiplayerTab.FillMyPing(text, 42.0);
            Assert.Equal(System.Windows.Visibility.Visible, text.Visibility);
            Assert.Equal(WarsOfLibertyLauncher.Localization.Strings.Format("RmMyPing", 42), text.Text);
            Assert.Same(System.Windows.Application.Current.FindResource("RmPingGood"), text.Foreground);

            MultiplayerTab.FillMyPing(text, 250.0);
            Assert.Equal(WarsOfLibertyLauncher.Localization.Strings.Format("RmMyPing", 250), text.Text);
            Assert.Same(System.Windows.Application.Current.FindResource("RmPingBad"), text.Foreground);
        });
        Assert.Null(error);
    }


    private static string Slice(string src, string start, string end)
    {
        var a = src.IndexOf(start, StringComparison.Ordinal);
        Assert.True(a >= 0, $"'{start}' not found");
        var b = src.IndexOf(end, a + start.Length, StringComparison.Ordinal);
        Assert.True(b > a, $"'{end}' not found after '{start}'");
        return src.Substring(a, b - a);
    }

    /// <summary>With the live channel announcing every change the poll is a fallback and slows to 15 s;
    /// without it (an older server, a dropped socket) it stays the 5 s it always was.</summary>
    [Fact]
    public void ThePollSlowsOnlyWhileChangesArriveLive()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), Services.Multiplayer.RoomsPageRefresh.PollInterval(liveChangesSeen: false));
        Assert.Equal(TimeSpan.FromSeconds(15), Services.Multiplayer.RoomsPageRefresh.PollInterval(liveChangesSeen: true));
    }

    /// <summary>Open beside another program all day, one launcher must stay under the 2,000 requests a
    /// day its address is allowed; in front, the list is as fresh as it was.</summary>
    [Fact]
    public void AListNobodyIsLookingAtIsAskedForOnceAMinute()
    {
        Assert.True(TimeSpan.FromDays(1) / RoomsPageRefresh.PollInterval(true, launcherInFront: false) < 2000);
        Assert.Equal(TimeSpan.FromSeconds(15), RoomsPageRefresh.PollInterval(liveChangesSeen: false, launcherInFront: false));
        foreach (var live in new[] { true, false })
            Assert.Equal(RoomsPageRefresh.PollInterval(live), RoomsPageRefresh.PollInterval(live, launcherInFront: true));

        // The timer ticks every 15 s: the fourth tick asks, though it lands a hair before the minute.
        Assert.False(RoomsPageRefresh.IsListDue(TimeSpan.FromSeconds(45), true, launcherInFront: false));
        Assert.True(RoomsPageRefresh.IsListDue(TimeSpan.FromSeconds(59.8), true, launcherInFront: false));
        Assert.True(RoomsPageRefresh.IsListDue(TimeSpan.FromSeconds(14.9), true, launcherInFront: true));
        Assert.False(RoomsPageRefresh.ShouldPollForFriends(true, true, false, TimeSpan.FromSeconds(20), true, launcherInFront: false));
        Assert.True(RoomsPageRefresh.ShouldPollForFriends(true, true, false, TimeSpan.FromSeconds(20), true));
    }

    /// <summary>The tick respects that pace, and coming back to the front does not wait for it.</summary>
    [Fact]
    public void ComingBackToTheFrontAsksAtOnce()
    {
        var src = File.ReadAllText(Path.Combine(LauncherDir(), "Controls", "MultiplayerTab.xaml.cs")).Replace("\r\n", "\n");
        Assert.Contains("IsListDue(DateTime.UtcNow - _roomsAskedUtc, _lobbiesChangedSeen, Services.ForegroundApp.IsThisLauncher())", Slice(src, "_roomsListTimer.Tick +=", "});"));
        Assert.Contains("window.Activated += OnHostWindowActivated;", src);
        Assert.Contains("RefreshRoomsListAsync(quiet: true)", Slice(src, "private void OnHostWindowActivated(", "\n    }"));
        // Once a minute, for a number nothing drew: the request itself is gone.
        Assert.DoesNotContain("GetQuotaAsync", src);
    }

    /// <summary>Pictures are for eyes: neither the catalogue's nor the Library's rotate for a window that is down.</summary>
    [Fact]
    public void AMinimizedWindowFetchesAndDecodesNoPictures()
    {
        var src = File.ReadAllText(Path.Combine(LauncherDir(), "MainWindow.xaml.cs")).Replace("\r\n", "\n");
        Assert.Contains("if (_foregroundWorkStarted && IsVisible && WindowState != WindowState.Minimized)", src);
        Assert.Contains("WindowState != WindowState.Minimized;", Slice(src, "private void UpdateHeroRotationTimer()", "if (eligible)"));
        Assert.Contains("StateChanged += (_, __) => UpdateHeroRotationTimer();", src);
    }

    /// <summary>Behind another program the page still pinged Cloudflare every 3 s, and asked for the hosts'
    /// addresses every 12 s with not one room listed (measured 2026-12-24: 11 requests in two minutes).</summary>
    [Fact]
    public void TheHostsArePingedOnlyWhenThereAreHostsAndSlowlyBehindAnotherProgram()
    {
        static bool Due(double s, bool front = true, bool known = true, int rooms = 1)
            => RoomsPageRefresh.AreHostPingsDue(TimeSpan.FromSeconds(s), front, known, rooms);
        Assert.True(Due(10));
        Assert.False(Due(9));
        Assert.False(Due(30, front: false));
        Assert.True(Due(60, front: false));
        Assert.False(Due(600, rooms: 0));
        Assert.True(Due(600, known: false, rooms: 0));   // once, to know whether there is a column at all

        Assert.True(RoomsPageRefresh.AreCellsDue(TimeSpan.FromSeconds(1), launcherInFront: true));
        Assert.False(RoomsPageRefresh.AreCellsDue(TimeSpan.FromSeconds(6), launcherInFront: false));
        Assert.True(RoomsPageRefresh.AreCellsDue(TimeSpan.FromSeconds(15), launcherInFront: false));
    }

    /// <summary>With the game in front nobody reads the pings once a second; the room's own tick goes on.</summary>
    [Fact]
    public void DuringAMatchTheGameInFrontSlowsThePings()
    {
        var src = System.IO.File.ReadAllText(System.IO.Path.Combine(AgentRulesTests.RepoRoot(), "WarsOfLibertyLauncher", "Controls", "MultiplayerTab.xaml.cs"));
        var panel = Slice(src, "private void RefreshInGamePanel()", "RECORDING.");
        Assert.Contains("if (watched) KickConnectionPing();", panel);
        Assert.Contains("if (watched) KickPeerPings();", panel);
        Assert.Contains("KickPeerPings();", Slice(src, "_lobbyPingTimer.Tick +=", "});"));
    }

    /// <summary>With nobody opening a room there was no announcement to see, and the list was asked for
    /// every 5 s by every launcher on the page.</summary>
    [Fact]
    public void AServerWithFriendsIsKnownToAnnounceTheRoomsChanges()
    {
        var src = System.IO.File.ReadAllText(System.IO.Path.Combine(AgentRulesTests.RepoRoot(), "WarsOfLibertyLauncher", "Controls", "MultiplayerTab.SocialLive.cs"));
        Assert.Contains("if (_liveChannelUp && !_lobbiesChangedSeen) SetLobbiesChangedSeen(true);", Slice(src, "SetSocial(hub);", "MoveInviteOptOutAsync"));
    }
}
