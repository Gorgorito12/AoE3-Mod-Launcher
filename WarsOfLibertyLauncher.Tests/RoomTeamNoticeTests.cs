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

    /// <summary>"If it doesn't match" left the reader guessing what. The one to play with is named, and the
    /// viewer is "you".</summary>
    [Fact]
    public void WhoHeHasToPlayWithIsNamed()
    {
        var me = RoomTeamNotice.For(new[] { P("Gorgo", 1, false, me: true), P("Lautaro", 1, true), P("Kaiser", 2, true), P("Tordo", 2, true) });
        Assert.Equal(new[] { "Lautaro" }, me.Mates);
        Assert.False(me.WithViewer);
        var mate = RoomTeamNotice.For(new[] { P("Gorgo", 1, true, me: true), P("Lautaro", 1, false), P("Kaiser", 2, true), P("Tordo", 2, true) });
        Assert.Empty(mate.Mates);
        Assert.True(mate.WithViewer);
        var rival = RoomTeamNotice.For(new[] { P("Gorgo", 1, true, me: true), P("Lautaro", 1, true), P("Kaiser", 2, false), P("Tordo", 2, true) });
        Assert.Equal(new[] { "Tordo" }, rival.Mates);
        Assert.False(rival.WithViewer);
    }
}

/// <summary>The sentences themselves, whole: they are put together from pieces.</summary>
[Collection("wpf-and-language")]
public class RoomTeamNoticeWordsTests
{
    [Theory]
    [InlineData("es", 2, true, "En el juego, elige el equipo 1 para jugar con Lautaro. Si quedan en equipos distintos, la partida no contar\u00e1.")]
    [InlineData("es", 3, true, "En el juego, elige el equipo 1 para jugar con Lautaro y Tordo. Si quedan en equipos distintos, la partida no contar\u00e1.")]
    [InlineData("es", 2, false, "Lautaro tiene que elegir a mano el equipo 1 en el juego, para jugar contigo. Si quedan en equipos distintos, la partida no contar\u00e1.")]
    [InlineData("es", 3, false, "Lautaro tiene que elegir a mano el equipo 1 en el juego, para jugar con Tordo y contigo. Si quedan en equipos distintos, la partida no contar\u00e1.")]
    [InlineData("en", 3, true, "In the game, pick team 1 to play with Lautaro and Tordo. If you end up on different teams, the match won't count.")]
    [InlineData("en", 3, false, "Lautaro has to pick team 1 by hand in the game, to play with Tordo and you. If teammates end up on different teams, the match won't count.")]
    public void ItSaysWhichTeamWithWhomAndWhatHappensOtherwise(string language, int perTeam, bool viewerPicks, string expected)
    {
        var before = Localization.Strings.Language;
        try
        {
            Localization.Strings.SetLanguage(language);
            var team = new System.Collections.Generic.List<RoomTeamNotice.Player>
            {
                new("Gorgo", true, 1, !viewerPicks), new("Lautaro", false, 1, viewerPicks), new("Kaiser", false, 2, true),
            };
            if (perTeam == 3) team.Add(new("Tordo", false, 1, true));
            string? said = null;
            var error = DialogXamlTests.RunOnStaThread(() => said = Controls.MultiplayerTab.NoticeText(RoomTeamNotice.For(team)));
            Assert.Null(error);
            Assert.Equal(expected, said);
        }
        finally { Localization.Strings.SetLanguage(before); }
    }
}
