using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Every row of the table of design 172, B1: what stands under "Observers", and who may press it.</summary>
public class RoomSeatRuleTests
{
    private static readonly RoomSeats Plays = new(Roles: true, Fixed: false, Open: true, Host: false, Watches: false,
        PlayingSeats: 2, Playing: 2, WatchSeats: 1, Watching: 0);

    [Fact]
    public void AFreeSeat_IsThereToPress() => Is(RoomWatchRow.Free, Plays);

    [Fact]
    public void TheHostSeesIt_AndHasNothingToPress() => Is(RoomWatchRow.FreeQuiet, Plays with { Host = true });

    [Fact]
    public void WithTheMatchUnderWay_TheSeatIsOnlySaid() => Is(RoomWatchRow.FreeQuiet, Plays with { Open = false });

    [Fact]
    public void WithoutSeats_TheHostIsAsked() => Is(RoomWatchRow.AskNone, Plays with { WatchSeats = 0 });

    [Fact]
    public void WithTheSeatTaken_TheHostIsAskedForAnother() => Is(RoomWatchRow.AskTaken, Plays with { Watching = 1 });

    [Fact]
    public void WithTwoWatching_NobodyIsAsked() => Is(RoomWatchRow.None, Plays with { WatchSeats = 2, Watching = 2 });

    [Theory]
    [InlineData(8, 0, false)]
    [InlineData(7, 1, false)]
    [InlineData(6, 1, true)]
    [InlineData(7, 0, true)]
    public void EightIsTheMostARoomHolds(int playing, int watching, bool asks)
    {
        var room = Plays with { PlayingSeats = playing, Playing = playing, WatchSeats = watching, Watching = watching };
        Assert.Equal(asks, RoomSeatRule.RowFor(room) is RoomWatchRow.AskNone or RoomWatchRow.AskTaken);
        // And where nobody can be asked and nobody is watching, the group has nothing to say.
        Assert.Equal(asks || watching > 0, RoomSeatRule.ShowsGroup(room));
    }

    [Fact]
    public void WhoeverObservesAlready_HasNothingToPressThere() => Is(RoomWatchRow.None, Plays with { Watches = true, Watching = 1 });

    /// <summary>A tournament's room and the quick match's keep the group they had: who is in it, and no button.</summary>
    [Fact]
    public void AFixedRoom_OnlySaysWhoObserves()
    {
        var room = Plays with { Fixed = true };
        Is(RoomWatchRow.None, room);
        Assert.False(RoomSeatRule.ShowsGroup(room));
        Assert.True(RoomSeatRule.ShowsGroup(room with { Watching = 1 }));
        Assert.False(RoomSeatRule.MayPlay(room with { Watches = true, Watching = 1, Playing = 1 }));
    }

    /// <summary>A server from before says nothing, and its rooms look as they did.</summary>
    [Fact]
    public void AnOlderServer_ChangesNothing()
    {
        var room = Plays with { Roles = false };
        Is(RoomWatchRow.None, room);
        Assert.False(RoomSeatRule.ShowsGroup(room));
        Assert.True(RoomSeatRule.ShowsGroup(room with { Watching = 1 }));
        Assert.False(RoomSeatRule.MayPlay(room with { Watches = true, Watching = 1, Playing = 1 }));
    }

    [Fact]
    public void WhoeverObserves_MayPlayWhileThereIsAPlaceAndTheRoomWaits()
    {
        var room = Plays with { Watches = true, Watching = 1, Playing = 1 };
        Assert.True(RoomSeatRule.MayPlay(room));
        Assert.False(RoomSeatRule.MayPlay(room with { Playing = 2 }));
        Assert.False(RoomSeatRule.MayPlay(room with { Open = false }));
        Assert.False(RoomSeatRule.MayPlay(room with { Watches = false }));
        // The room was handed to somebody who was observing: the host plays, so the way back is open.
        Assert.True(RoomSeatRule.MayPlay(room with { Host = true }));
    }

    [Fact]
    public void ARoomWithoutSeats_KeepsTheGroupOnlyWhileItWaits()
    {
        var room = Plays with { WatchSeats = 0 };
        Assert.True(RoomSeatRule.ShowsGroup(room));
        Assert.False(RoomSeatRule.ShowsGroup(room with { Open = false }));
    }

    private static void Is(RoomWatchRow row, RoomSeats room) => Assert.Equal(row, RoomSeatRule.RowFor(room));
}
