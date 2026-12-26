using System.Linq;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What changing an open room sends and announces (design 162, F).</summary>
public class RoomSettingsPlanTests
{
    private static readonly RoomSettingsState TwoVTwo = new("Equipos", RoomFormat.TwoVTwo, 4, 0, LanAutoStartArgs.Standard, RoomAccess.Everyone);
    private static readonly RoomSettingsState Casual = new("Sala", RoomFormat.Casual, 6, 0, 20, RoomAccess.Password);

    private static RoomSettingsPlan Plan(RoomSettingsState before, RoomSettingsState after, int inside = 4, int team1 = 2, int team2 = 2)
        => new(before, after, inside, team1, team2);

    private static string[] Keys(RoomSettingsPlan plan) => plan.Lines().Select(l => l.Key).ToArray();

    [Fact]
    public void NothingChangedSendsAndSaysNothing()
    {
        var plan = Plan(TwoVTwo, TwoVTwo with { Title = " Equipos " });
        Assert.False(plan.Changed);
        Assert.Empty(plan.Lines());
        // The password nobody can read back: an empty field leaves it.
        Assert.False(Plan(Casual, Casual).Changed);
    }

    [Fact]
    public void ToCasualItStopsCountingAndEverybodyMarksReadyAgain()
    {
        var plan = Plan(TwoVTwo, TwoVTwo with { Kind = RoomFormat.Casual, PlayingSeats = 6, GameRules = 20 });
        Assert.Equal(new[] { "RoomSetToKindCasual", "RoomSetRulesTo", "RoomSetReadyAgain" }, Keys(plan));
        var sent = plan.Request();
        Assert.Equal((false, 6, 0, 20), (sent.Competitive, sent.MaxPlayers, sent.SpectatorSlots, sent.GameRules));
        Assert.Null(sent.Title);
        Assert.Null(sent.FriendsOnly);
        Assert.Null(sent.Password);
    }

    [Fact]
    public void ToALargerFormatTheTeamsStayAndToOneWithoutTeamsTheyPick()
    {
        Assert.Contains("RoomSetTeamsKept", Keys(Plan(TwoVTwo, TwoVTwo with { Kind = RoomFormat.ThreeVThree, PlayingSeats = 6 })));
        Assert.Contains("RoomSetTeamsPick", Keys(Plan(Casual, Casual with { Kind = RoomFormat.TwoVTwo, PlayingSeats = 4 }, team1: 0, team2: 0)));
        Assert.Contains("RoomSetTeamsAgain", Keys(Plan(Casual, Casual with { Kind = RoomFormat.TwoVTwo, PlayingSeats = 4 }, team1: 3, team2: 1)));
        // A rated room plays Standard, and the list says the rules go back.
        Assert.Contains("RoomSetRulesBack", Keys(Plan(Casual, Casual with { Kind = RoomFormat.TwoVTwo, PlayingSeats = 4 })));
    }

    /// <summary>Alone in the room there is nobody to tell: no teams, no "mark ready again", no "who is
    /// inside stays".</summary>
    [Fact]
    public void AloneItOnlySaysWhatTheRoomBecomes()
        => Assert.Equal(new[] { "RoomSetToKind" }, Keys(Plan(TwoVTwo, TwoVTwo with { Kind = RoomFormat.ThreeVThree, PlayingSeats = 6 }, inside: 1, team1: 1, team2: 0)));

    [Fact]
    public void OnlyANewNameTravelsAlone()
    {
        var plan = Plan(TwoVTwo, TwoVTwo with { Title = "Otra" });
        Assert.False(plan.NeedsReadyAgain);
        Assert.Equal(new RoomSettingsRequest("Otra", null, null, null, null, null, null), plan.Request());
    }

    [Fact]
    public void ThePasswordTravelsOnlyWhenTypedAndIsTakenOffWithAnEmptyOne()
    {
        Assert.True(Plan(TwoVTwo, TwoVTwo with { Access = RoomAccess.Password }).PasswordMissing);
        Assert.False(Plan(Casual, Casual).PasswordMissing);
        Assert.Equal("nueva", Plan(Casual, Casual with { Password = "nueva" }).Request().Password);
        var open = Plan(Casual, Casual with { Access = RoomAccess.Everyone }).Request();
        Assert.Equal((false, ""), (open.FriendsOnly, open.Password));
        var friends = Plan(Casual, Casual with { Access = RoomAccess.Friends });
        Assert.Equal((true, ""), (friends.Request().FriendsOnly, friends.Request().Password));
        Assert.Equal(new[] { "RoomSetAccessFriends", "RoomSetAccessStay" }, Keys(friends));
    }

    [Fact]
    public void WhatIsTooSmallForWhoIsInside()
    {
        Assert.Empty(RoomSettingsPlan.TooSmall(2, 8));
        Assert.Equal(new[] { RoomFormat.OneVOne }, RoomSettingsPlan.TooSmall(4, 8));
        Assert.Equal(new[] { RoomFormat.OneVOne, RoomFormat.TwoVTwo }, RoomSettingsPlan.TooSmall(5, 8));
    }
}
