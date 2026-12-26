using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Beside whom the room offers to change places (design 162, B).</summary>
public class RoomSwapRuleTests
{
    private static RoomSwapOffer Offer(bool edits = true, bool open = true, bool locked = false, bool host = false,
        int? mine = 1, int? theirs = 2, int onTheirs = 2, int size = 2, bool pending = false, bool answers = true)
        => RoomSwapRule.For(edits, open, locked, host, mine, theirs, onTheirs, size, pending, answers);

    [Fact]
    public void TheHostSwapsAndAGuestAsks()
    {
        Assert.Equal(RoomSwapOffer.Swap, Offer(host: true));
        Assert.Equal(RoomSwapOffer.Ask, Offer());
    }

    /// <summary>The host needs nobody's answer, so an old launcher on the other side only stops a guest.</summary>
    [Fact]
    public void AnOldLauncherStopsTheGuestAlone()
    {
        Assert.Equal(RoomSwapOffer.Swap, Offer(host: true, answers: false));
        Assert.Equal(RoomSwapOffer.NeedsUpdate, Offer(answers: false));
    }

    [Fact]
    public void ThereIsNoButtonWhereJoiningOrWaitingIsTheAnswer()
    {
        // A free seat over there: "Join" does it without asking.
        Assert.Equal(RoomSwapOffer.None, Offer(onTheirs: 1));
        Assert.Equal(RoomSwapOffer.None, Offer(theirs: 1));
        Assert.Equal(RoomSwapOffer.None, Offer(mine: null));
        Assert.Equal(RoomSwapOffer.None, Offer(theirs: null));
        Assert.Equal(RoomSwapOffer.None, Offer(pending: true));
        Assert.Equal(RoomSwapOffer.None, Offer(open: false, host: true));
        Assert.Equal(RoomSwapOffer.None, Offer(locked: true, host: true));
        Assert.Equal(RoomSwapOffer.None, Offer(edits: false, host: true));
    }
}
