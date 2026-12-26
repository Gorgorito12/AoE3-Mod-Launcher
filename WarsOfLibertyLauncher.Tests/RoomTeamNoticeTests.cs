using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Who has to pick his team inside the game (design 162, D).</summary>
public class RoomTeamNoticeTests
{
    /// <summary>The 1 that is on is the blue of team 1. It took the mod's accent, which is red in Wars
    /// of Liberty: the colour of team 2 in the same room.</summary>
    [Fact]
    public void ThePickedOneIsTheColourOfItsTeam()
    {
        var styles = System.IO.File.ReadAllText(UiThreadAttributionTests.LauncherFile("Styles/Buttons.xaml"));
        var pick = styles[styles.IndexOf("x:Key=\"MpTeamPick\"", System.StringComparison.Ordinal)..];
        pick = pick[..pick.IndexOf("</Style>", System.StringComparison.Ordinal)];
        Assert.Contains("{DynamicResource MpTeam1}", pick);
        Assert.Contains("{DynamicResource MpTeam2}", pick);
        Assert.DoesNotContain("{DynamicResource MpAction}", pick);
    }

    private static RoomTeamNotice.Player P(string name, int team, bool? puts, bool me = false) => new(name, me, team, puts);

    [Fact]
    public void GreenOnlyWhenEverybodysGameDoesIt()
    {
        var all = RoomTeamNotice.For(new[] { P("Gorgo", 1, true, me: true), P("Kaiser", 2, true) });
        Assert.True(all.Good);
        // Nothing said is not a yes.
        var silent = RoomTeamNotice.For(new[] { P("Gorgo", 1, true, me: true), P("Kaiser", 2, null) });
        Assert.Equal((RoomTeamNoticeKind.One, 2), (silent.Kind, silent.Team));
        Assert.Equal(new[] { "Kaiser" }, silent.Names);
    }

    [Fact]
    public void TheViewerComesFirstAndThenTheOthersByName()
    {
        var me = RoomTeamNotice.For(new[] { P("Gorgo", 1, false, me: true), P("Kaiser", 2, false) });
        Assert.Equal((RoomTeamNoticeKind.Me, 1), (me.Kind, me.Team));
        var others = RoomTeamNotice.For(new[] { P("Gorgo", 1, true, me: true), P("Kaiser", 2, false), P("Lautaro", 2, null) });
        Assert.Equal(RoomTeamNoticeKind.Several, others.Kind);
        Assert.Equal(new[] { "Kaiser", "Lautaro" }, others.Names);
    }
}
