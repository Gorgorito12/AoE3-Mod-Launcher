using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The host's game opens while the countdown runs. What can go wrong is a second game, a cancelled
/// countdown that still ends in a match, or a match "played" by a game that never began one.
/// </summary>
[Collection("wpf-and-language")]
public class EarlyHostLaunchTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData(true, RoomFormat.OneVOne, false, true)]
    [InlineData(true, RoomFormat.Casual, false, true)]
    [InlineData(true, RoomFormat.Unknown, false, true)]
    [InlineData(false, RoomFormat.OneVOne, false, false)]   // everybody else, at the end
    [InlineData(true, RoomFormat.TwoVTwo, false, false)]
    [InlineData(true, RoomFormat.ThreeVThree, false, false)]
    [InlineData(true, RoomFormat.Casual, true, false)]      // line-ups on the countdown
    public void OnlyTheHostOutsideATeamRoom(bool host, RoomFormat format, bool teams, bool expected)
        => Assert.Equal(expected, RoomMatchState.HostOpensDuringCountdown(host, format, teams));

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheHostsGameOpensOnce_DuringTheCountdown() => OnSta(rig =>
    {
        rig.Countdown();
        Assert.Equal(1, rig.Launches);
        Assert.Equal("Starting", rig.Phase);
        Assert.True(rig.Tab.IsGameRunning);

        // A second countdown frame for the same start opens nothing more.
        rig.Countdown();
        Assert.Equal(1, rig.Launches);
    });

    [Fact]
    public void AGuestsGameWaitsForTheEnd() => OnSta(rig =>
    {
        rig.Set("_isHostInCurrentRoom", false);
        rig.Countdown();
        Assert.Equal(0, rig.Launches);
    });

    /// <summary>Closed by the host: the countdown ends for everybody, the game stays closed, and no
    /// match is said to have been played.</summary>
    [Fact]
    public void ClosingItCancelsTheCountdownAndDoesNotReopenIt() => OnSta(rig =>
    {
        rig.Countdown();
        rig.CloseGame();
        Assert.Equal("Lobby", rig.Phase);
        Assert.False(rig.Tab.IsGameRunning);
        Assert.Equal(1, rig.Launches);
        Assert.Null(rig.Get("_countdownTickTimer"));
        Assert.Null(rig.Get("_matchContext"));
        Assert.False(rig.Tab.IsFinishingResult);

        // The next start is a new one.
        rig.Countdown();
        Assert.Equal(2, rig.Launches);
    });

    /// <summary>The chat says it closed, once: not that he cancelled, nor that it is still running.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheChatTellsAClosedGameFromACancel(bool closed) => OnSta(rig =>
    {
        var window = new LobbyWindow(new MultiplayerSession(new LauncherConfig()));
        rig.Set("_lobbyWindow", window);
        rig.Countdown();
        if (closed) rig.CloseGame(); else rig.Call("CancelCountdownByUser");
        rig.Pump();
        var said = window.ChatLogPanel.Children.OfType<System.Windows.Controls.Border>()
            .Select(row => ((System.Windows.Controls.TextBox)row.Child).Text).ToList();
        Assert.Equal(closed, said.Any(t => t.Contains(Strings.Get("MpChatHostClosedEarly"))));
        Assert.Equal(!closed, said.Any(t => t.Contains(Strings.Get("MpChatYouCancelled"))));
        Assert.Equal(!closed, said.Any(t => t.Contains(Strings.Get("MpChatRoomReopenedYourGameRuns"))));
    });

    /// <summary>
    /// A cancel inside the two seconds the host waits for the server's answer looked like no answer,
    /// and a countdown of his own opened the game again (seen with two accounts, 2026-12-21).
    /// </summary>
    [Fact]
    public void ACancelledCountdownIsNotTakenForASilentServer() => OnSta(rig =>
    {
        var seen = rig.Get("_countdownsStarted");
        rig.Countdown();
        rig.Call("CancelCountdownByUser");
        rig.Pump();
        rig.Call("FallBackToLocalCountdown", seen);
        rig.Pump();
        Assert.Equal("Lobby", rig.Phase);
        Assert.Equal(1, rig.Launches);

        // A server that really never answered still gets the local countdown.
        rig.Call("FallBackToLocalCountdown", rig.Get("_countdownsStarted"));
        Assert.Equal("Starting", rig.Phase);
    });

    [Fact]
    public void CancellingLeavesNothingBehind() => OnSta(rig =>
    {
        rig.Countdown();
        rig.Call("CancelCountdownByUser");
        rig.Pump();
        Assert.Equal("Lobby", rig.Phase);
        Assert.Null(rig.Get("_earlyLaunch"));
        // The exit that follows belongs to no match.
        rig.CloseGame();
        Assert.Equal("Lobby", rig.Phase);
        Assert.False(rig.Tab.IsFinishingResult);
        Assert.Equal(1, rig.Launches);
    });

    private sealed class Rig
    {
        public readonly MultiplayerTab Tab = new();
        public int Launches;
        private EventHandler? _exited;

        public Rig()
        {
            var profile = new ModProfile { Id = "early-test", DisplayName = "Early test" };
            Set("_getActiveProfile", (Func<ModProfile?>)(() => profile));
            Set("_launchGame", (Func<ModProfile, EventHandler, string?, WatchedLaunch>)((_, exited, _) =>
            {
                Launches++;
                _exited = exited;
                // A pid and no handle, the elevated path: a running game nothing here can touch.
                return new WatchedLaunch(null, int.MaxValue, "age3y.exe", false, false);
            }));
            Set("_isHostInCurrentRoom", true);
        }

        public string Phase => Get("_matchPhase")!.ToString()!;
        public object? Get(string field) => typeof(MultiplayerTab).GetField(field, Private)!.GetValue(Tab);
        public void Set(string field, object? value) => typeof(MultiplayerTab).GetField(field, Private)!.SetValue(Tab, value);
        public void Call(string method, params object?[] args) => typeof(MultiplayerTab).GetMethod(method, Private)!.Invoke(Tab, args);

        public void Countdown()
        {
            Call("StartCountdown", 5000, null);
            Pump();
        }

        public void CloseGame()
        {
            _exited!(this, EventArgs.Empty);
            Pump();
        }

        /// <summary>Runs what is queued, for long enough that a kill off the UI thread comes back.</summary>
        public void Pump()
        {
            var until = Stopwatch.StartNew();
            while (until.ElapsedMilliseconds < 150)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }

    private static void OnSta(Action<Rig> body)
        => Assert.Null(DialogXamlTests.RunOnStaThread(() => body(new Rig())));
}
