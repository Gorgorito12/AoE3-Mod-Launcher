using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// When the room's "Automatic entry" is looked at. In the test of 2027-01-01 it was not, three rooms out
/// of five: two opened before the server had answered, and one was the room just left. With nothing looked
/// at there is no strip, no question, and the game is launched to be walked in by hand.
/// </summary>
[Collection("wpf-and-language")]
public class RoomLanCheckTests
{
    /// <summary>The window opens while the join is still out, and what it queued runs with no room yet.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ASlowServer_IsLookedAtWhenTheRoomArrives() => OnSta(rig =>
    {
        rig.OpenWindow();
        rig.Pump();
        Assert.Equal("Unknown", rig.Entry);

        rig.Enter("ROOM1");
        rig.RoomState("ROOM1");
        rig.Pump();
        Assert.NotEqual("Unknown", rig.Entry);
    });

    [Fact]
    public void TheSameRoomAgain_IsLookedAtAgain() => OnSta(rig =>
    {
        rig.Enter("ROOM1");
        rig.OpenWindow();
        rig.Pump();
        Assert.NotEqual("Unknown", rig.Entry);

        rig.Leave();
        Assert.Equal("Unknown", rig.Entry);

        rig.Enter("ROOM1");
        rig.OpenWindow();
        rig.Pump();
        Assert.NotEqual("Unknown", rig.Entry);
    });

    /// <summary>Somebody who comes in with the countdown running is told how their game enters, and is
    /// asked nothing: a question there would sit over a game that is opening.</summary>
    [Fact]
    public void WithTheCountdownRunning_ItReadsAndDoesNotAsk() => OnSta(rig =>
    {
        rig.Config.LanHelperChoice = null;
        rig.Set("_matchPhase", Enum.Parse(rig.Get("_matchPhase")!.GetType(), "Starting"));
        rig.Enter("ROOM1");
        rig.OpenWindow();
        rig.RoomState("ROOM1");
        rig.Pump();
        Assert.NotEqual("Unknown", rig.Entry);
        Assert.Null(rig.Config.LanHelperChoice);
        Assert.Null(rig.Get("_lanHelperCheckedLobby"));
    });

    internal sealed class Rig : IDisposable
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly string _folder = Directory.CreateTempSubdirectory("lan-check").FullName;
        private readonly MultiplayerSession _session;
        public readonly MultiplayerTab Tab = new();
        // A no of before, so that nothing is asked: what is looked at does not depend on it.
        public readonly LauncherConfig Config = new() { LanHelperChoice = false };

        public Rig()
        {
            File.WriteAllText(Path.Combine(_folder, "age3y.exe"), "not a game");
            Config.GetState("wol").InstallPath = _folder;
            _session = new MultiplayerSession(Config);
            Set("_config", Config);
            Set("_session", _session);
            Set("_currentLobbyModId", "wol");
        }

        public string Entry => Get("_roomLanEntry")!.ToString()!;
        public object? Get(string field) => typeof(MultiplayerTab).GetField(field, Private)!.GetValue(Tab);
        public void Set(string field, object? value) => typeof(MultiplayerTab).GetField(field, Private)!.SetValue(Tab, value);
        public object? Call(string method, params object?[] args) => typeof(MultiplayerTab).GetMethod(method, Private)!.Invoke(Tab, args);

        public void Enter(string id) => typeof(MultiplayerSession).GetProperty("CurrentLobbyId")!.SetValue(_session, id);

        /// <summary>What OpenLobbyWindow does about it, without showing a window.</summary>
        public void OpenWindow()
        {
            Set("_lobbyWindow", new LobbyWindow(_session));
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Call("MaybeOfferLanHelper")));
        }

        public void Leave()
        {
            Set("_lobbyWindow", null);
            Call("HandleLobbyWindowClosed", false);
            Enter(null!);
        }

        public void RoomState(string id)
        {
            var frame = new Dictionary<string, object?>
            {
                ["type"] = "room_state", ["lobby_id"] = id, ["host_user_id"] = "host",
                ["members"] = new Dictionary<string, object> { ["host"] = new { ready = false, login = "Host" } },
                ["chat"] = Array.Empty<object>(),
            };
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(frame));
            Call("HandleRoomState", doc.RootElement.Clone());
        }

        public void Pump()
        {
            var until = Stopwatch.StartNew();
            while (until.ElapsedMilliseconds < 120)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        public void Dispose()
        {
            try { Directory.Delete(_folder, recursive: true); } catch { /* the temp folder goes by itself */ }
        }
    }

    internal static void OnSta(Action<Rig> body)
        => Assert.Null(DialogXamlTests.RunOnStaThread(() => { using var rig = new Rig(); body(rig); }));
}
