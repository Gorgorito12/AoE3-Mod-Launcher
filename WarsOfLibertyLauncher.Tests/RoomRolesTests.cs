using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using Xunit;
using Rig = WarsOfLibertyLauncher.Tests.RoomLanCheckTests.Rig;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Playing and observing without leaving the room (design 172, B), from the frames the server sends to
/// what the room draws. The window is never shown.
/// </summary>
[Collection("wpf-and-language")]
public class RoomRolesTests
{
    private const string Watch = "RoomSeat:watch", Play = "RoomSeat:play", Ask = "RoomWatchAsk", Withdraw = "RoomWatchWithdraw",
        Yes = "RoomWatchYes", No = "RoomWatchNo";

    [Fact]
    public void AnOlderServer_LeavesTheRoomAsItWas() => InRoom("guest", roles: false, watchSeats: 1, rig =>
    {
        Assert.Empty(rig.Buttons());
        Assert.DoesNotContain(Strings.Get("RoomObservers"), rig.Texts());
    });

    [Fact]
    public void AFreeSeat_IsPressedWhole() => InRoom("guest", roles: true, watchSeats: 1, rig =>
    {
        Assert.Equal(new[] { Watch }, rig.Buttons());
        Assert.Contains(Strings.Format("RoomObserverSeat", 0, 1), rig.Texts());
        Assert.Contains(Strings.Get("RoomWatchLeavesSeat"), rig.Texts());
    });

    [Fact]
    public void TheHost_SeesTheSeatAndHasNothingToPress() => InRoom("host", roles: true, watchSeats: 1, rig =>
    {
        Assert.Empty(rig.Buttons());
        Assert.Contains(Strings.Get("RoomWatchFree"), rig.Texts());
    });

    [Fact]
    public void TheServerSaysIObserve_AndTheWayBackIsWhereIPlayed() => InRoom("guest", roles: true, watchSeats: 1, rig =>
    {
        rig.Member("guest").Ready = true;
        rig.Frame("HandleMemberRole", new { type = "member_role", user_id = "guest", role = "spectator", team = (int?)null, ready = false });
        Assert.Equal("spectator", rig.Member("guest").Role);
        Assert.False(rig.Member("guest").Ready);
        Assert.Equal(new[] { Play }, rig.Buttons());
        Assert.Single(rig.Chat(), Strings.Format("RoomChatNowWatches", "Guest"));
        // Which team to pick is said under my own name, not between the players and the observers.
        var texts = rig.Texts();
        Assert.True(texts.IndexOf(Strings.Format("RoomPickWatcher", 3)) > texts.LastIndexOf("Guest"), string.Join(" / ", texts));

        // The same word again changes nothing, and is not said twice.
        rig.Frame("HandleMemberRole", new { type = "member_role", user_id = "guest", role = "spectator", team = (int?)null, ready = false });
        Assert.Single(rig.Chat(), Strings.Format("RoomChatNowWatches", "Guest"));

        rig.Frame("HandleMemberRole", new { type = "member_role", user_id = "guest", role = "player", team = (int?)null, ready = false });
        Assert.Equal(new[] { Watch }, rig.Buttons());
        Assert.Single(rig.Chat(), Strings.Format("RoomChatNowPlays", "Guest"));
    });

    [Fact]
    public void WithoutSeats_IAsk_AndTheRowSaysHowItGoes() => InRoom("guest", roles: true, watchSeats: 0, rig =>
    {
        Assert.Equal(new[] { Ask }, rig.Buttons());
        Assert.Contains(Strings.Get("RoomObserverNoSeats"), rig.Texts());

        rig.Frame("HandleWatchState", new { type = "watch_state", from = "guest", state = "waiting" });
        Assert.Equal(new[] { Withdraw }, rig.Buttons());
        Assert.Contains(Strings.Format("RoomWatchAsked", "Host"), rig.Texts());

        rig.Frame("HandleWatchState", new { type = "watch_state", from = "guest", state = "declined" });
        Assert.Equal(new[] { Ask }, rig.Buttons());
        Assert.Contains(Strings.Format("RoomWatchDeclined", "Host"), rig.Texts());

        rig.Frame("HandleWatchState", new { type = "watch_state", from = "guest", state = "waiting" });
        rig.Frame("HandleWatchState", new { type = "watch_state", from = "guest", state = "expired" });
        Assert.Contains(Strings.Format("RoomWatchExpired", "Host"), rig.Texts());
    });

    [Fact]
    public void TheHostIsAsked_OneAtATime_TheOldestFirst() => InRoom("host", roles: true, watchSeats: 0, rig =>
    {
        rig.Frame("HandleWatchRequested", new { type = "watch_requested", from = "guest" });
        rig.Frame("HandleWatchRequested", new { type = "watch_requested", from = "third" });
        Assert.Equal(new[] { No, Yes }, rig.Buttons());
        Assert.Contains(Strings.Format("RoomWatchWants", "Guest"), rig.Texts());
        Assert.DoesNotContain(Strings.Format("RoomWatchWants", "Third"), rig.Texts());

        // It ended by itself: the next one comes up.
        rig.Frame("HandleWatchState", new { type = "watch_state", from = "guest", state = "expired" });
        Assert.Contains(Strings.Format("RoomWatchWants", "Third"), rig.Texts());

        rig.Frame("HandleMemberLeft", new { type = "member_left", user_id = "third" });
        Assert.Empty(rig.Buttons());
    });

    /// <summary>A double click on "Accept" answers one question, not the one that takes its place.</summary>
    [Fact]
    public void AnsweringOne_DoesNotAnswerTheNext() => InRoom("host", roles: true, watchSeats: 0, rig =>
    {
        rig.Frame("HandleWatchRequested", new { type = "watch_requested", from = "guest" });
        rig.Frame("HandleWatchRequested", new { type = "watch_requested", from = "third" });
        rig.Press(Yes);
        Assert.Contains(Strings.Format("RoomWatchWants", "Third"), rig.Texts());
        Assert.False(rig.Button(Yes).IsEnabled);
        Assert.False(rig.Button(No).IsEnabled);
    });

    /// <summary>The seat that was opened for somebody is not the host turning the room into another: one line
    /// in the chat, nobody's "ready" taken, and nothing to put away.</summary>
    [Fact]
    public void AnOpenedSeat_TakesNobodysReady() => InRoom("third", roles: true, watchSeats: 0, rig =>
    {
        rig.Member("third").Ready = true;
        var before = rig.Chat().Count;
        rig.Frame("HandleRoomSettingsChanged", new
        {
            type = "room_settings_changed", title = "Room", max_players = 5, spectator_slots = 1, competitive = false, game_rules = 0,
            friends_only = false, is_private = false, changed = new[] { "max_players", "spectator_slots" }, ready_cleared = false, by = "host",
        });
        Assert.True(rig.Member("third").Ready);
        Assert.Equal(new[] { Strings.Format("RoomChatSeatOpened", "Host") }, rig.Chat().Skip(before));
        Assert.Null(rig.Get("_roomChange"));
    });

    [Theory]
    [InlineData("no_watch_seat", "RoomRoleErrNoWatch")]
    [InlineData("no_play_seat", "RoomRoleErrNoPlay")]
    [InlineData("room_fixed", "RoomRoleErrFixed")]
    [InlineData("host_plays", "RoomRoleErrHost")]
    [InlineData("watch_seat_free", "RoomRoleErrFree")]
    [InlineData("watch_full", "RoomRoleErrWatchFull")]
    [InlineData("room_full_size", "RoomRoleErrFullSize")]
    public void ARefusal_IsSaidInTheChat_AndTheRowComesBack(string code, string key) => InRoom("guest", roles: true, watchSeats: 1, rig =>
    {
        rig.Set("_roleAsked", true);
        rig.Call("RenderRoomMembers");
        Assert.False(rig.Button(Watch).IsEnabled);
        Assert.True(rig.Refuse(code));
        Assert.Equal(Strings.Get(key), rig.Chat().Last());
        Assert.True(rig.Button(Watch).IsEnabled);
    });

    /// <summary>The teams and Start are refused with some of the same words: what is pressed here answers only
    /// for what was pressed here.</summary>
    [Fact]
    public void ACodeOfTheTeams_IsNotTakenFromThem() => InRoom("guest", roles: true, watchSeats: 1, rig =>
    {
        Assert.False(rig.Refuse("game_in_progress"));
        Assert.False(rig.Refuse("team_full"));
        Assert.False(rig.Refuse("something_else"));
    });

    /// <summary>A connection that came back: the server ended the questions when it went.</summary>
    [Fact]
    public void ComingBack_LeavesNoQuestionBehind()
    {
        InRoom("guest", roles: true, watchSeats: 0, rig =>
        {
            rig.Frame("HandleWatchState", new { type = "watch_state", from = "guest", state = "waiting" });
            rig.State("guest", roles: true, watchSeats: 0);
            Assert.Equal(new[] { Ask }, rig.Buttons());
        });
    }

    [Theory]
    [InlineData(27.2, "0:28")]
    [InlineData(27.0, "0:27")]
    [InlineData(0.4, "0:01")]
    [InlineData(-3, "0:00")]
    public void TheTimeLeft(double seconds, string shown)
    {
        var now = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(shown, MultiplayerTab.WatchTimeLeft(now.AddSeconds(seconds), now));
    }

    private static void InRoom(string viewer, bool roles, int watchSeats, Action<Rig> body) => RoomLanCheckTests.OnSta(rig =>
    {
        rig.Enter("ROOM1");
        rig.OpenWindow();
        rig.State(viewer, roles, watchSeats);
        body(rig);
    });
}

internal static class RoomRolesRig
{
    /// <summary>A casual room with its host, a guest and one more, of four who play.</summary>
    public static void State(this Rig rig, string viewer, bool roles, int watchSeats)
    {
        rig.Set("_demoRoomViewerId", viewer);
        rig.Set("_isHostInCurrentRoom", viewer == "host");
        rig.Set("_currentLobbyMaxPlayers", 4 + watchSeats);
        rig.Set("_currentLobbySpectatorSlots", watchSeats);
        rig.Frame("HandleRoomState", new Dictionary<string, object?>
        {
            ["type"] = "room_state", ["lobby_id"] = "ROOM1", ["host_user_id"] = "host", ["room_edit"] = true, ["room_roles"] = roles ? true : null,
            ["members"] = new Dictionary<string, object>
            {
                ["host"] = new { ready = false, login = "Host", role = "player" },
                ["guest"] = new { ready = false, login = "Guest", role = "player" },
                ["third"] = new { ready = false, login = "Third", role = "player" },
            },
            ["chat"] = Array.Empty<object>(),
        });
    }

    public static void Frame(this Rig rig, string handler, object frame)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(frame));
        rig.Call(handler, doc.RootElement.Clone());
    }

    public static bool Refuse(this Rig rig, string code)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(new { type = "error", code, message = code }));
        return (bool)rig.Call("HandleRoleError", code, doc.RootElement.Clone())!;
    }

    public static MemberView Member(this Rig rig, string id) => new MemberView(rig, id);

    private static LobbyWindow Window(Rig rig) => (LobbyWindow)rig.Get("_lobbyWindow")!;

    public static List<string> Texts(this Rig rig) => Under<TextBlock>(Window(rig).RoomMembersPanel).Select(t => t.Text).ToList();

    public static List<string> Chat(this Rig rig) => Under<TextBox>(Window(rig).ChatLogPanel).Select(t => t.Text).ToList();

    private static List<Button> All(Rig rig) => Under<Button>(Window(rig).RoomMembersPanel)
        .Where(b => AutomationProperties.GetAutomationId(b) is { } id && (id.StartsWith("RoomSeat:") || id.StartsWith("RoomWatch"))).ToList();

    public static List<string> Buttons(this Rig rig) => All(rig).Select(AutomationProperties.GetAutomationId).ToList();

    public static Button Button(this Rig rig, string id) => All(rig).Single(b => AutomationProperties.GetAutomationId(b) == id);

    public static void Press(this Rig rig, string id) => rig.Button(id).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>The logical tree: nothing here was ever measured, so no template has been applied.</summary>
    private static IEnumerable<T> Under<T>(DependencyObject at) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>())
        {
            if (child is T found) yield return found;
            foreach (var below in Under<T>(child)) yield return below;
        }
    }

    /// <summary>What the room keeps of a person; its type is the tab's own.</summary>
    internal sealed class MemberView
    {
        private readonly object _entry;

        public MemberView(Rig rig, string id) => _entry = ((System.Collections.IDictionary)rig.Get("_roomMembers")!)[id]!;

        public string Role => (string)_entry.GetType().GetProperty("Role")!.GetValue(_entry)!;

        public bool Ready
        {
            get => (bool)_entry.GetType().GetProperty("Ready")!.GetValue(_entry)!;
            set => _entry.GetType().GetProperty("Ready")!.SetValue(_entry, value);
        }
    }
}
