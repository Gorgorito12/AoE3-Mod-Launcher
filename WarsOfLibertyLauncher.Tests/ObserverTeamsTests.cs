using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The teams the observer maps tell players and observers apart by.</summary>
public class ObserverTeamsTests
{
    [Theory]
    [InlineData("host", true, 1)]
    [InlineData("rival", false, 2)]
    [InlineData("a", false, 3)]
    [InlineData("b", false, 4)]   // with both in the third, the map plays it as a 2v2
    public void InA1v1EverybodyHasATeamOfTheirOwn(string me, bool isHost, int team)
    {
        Assert.Equal(team, ObserverTeams.For(2, new[] { "a", "b" }, me, isHost));
        Assert.Equal(team, ObserverTeams.For(2, new[] { "b", "a" }, me, isHost));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    public void InATeamMatchTheObserversShareTheThird(int seats)
    {
        Assert.Equal(3, ObserverTeams.For(seats, new[] { "a", "b" }, "a", false));
        Assert.Equal(3, ObserverTeams.For(seats, new[] { "a", "b" }, "b", false));
        Assert.Null(ObserverTeams.For(seats, new[] { "a", "b" }, "host", true));   // the room's own team
    }

    [Fact]
    public void ItSaysNothingWithoutObserversOrInAnotherFormat()
    {
        Assert.Null(ObserverTeams.For(2, System.Array.Empty<string>(), "host", true));
        Assert.Null(ObserverTeams.For(8, new[] { "a" }, "a", false));
        Assert.Null(ObserverTeams.For(0, new[] { "a" }, "a", false));
    }
}
