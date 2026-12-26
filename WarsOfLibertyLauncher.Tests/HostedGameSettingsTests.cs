using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What the host's game opens with, written in his profile before it starts.</summary>
public class HostedGameSettingsTests
{
    private static string Said(int seats, bool competitive, bool teams)
        => string.Join(" ", HostedGameSettings.For(seats, competitive, teams).Select(w => $"{w.Key}={w.Value}"));

    [Theory]
    [InlineData(2, true, false, "gamenumplayers=2 gamerecordgame=true")]                          // competitive 1v1
    [InlineData(4, true, true, "gamenumplayers=4 gamerecordgame=true gamefreeforall=false")]      // 2v2
    [InlineData(7, true, true, "gamenumplayers=7 gamerecordgame=true gamefreeforall=false")]      // 3v3 and one who watches
    [InlineData(4, false, true, "gamenumplayers=4 gamefreeforall=false")]                         // casual, with a team marked
    [InlineData(8, false, false, "gamenumplayers=8")]                                             // casual: the box is his
    public void TheRoomSaysWhatTheLobbyOpensWith(int seats, bool competitive, bool teams, string expected)
        => Assert.Equal(expected, Said(seats, competitive, teams));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    public void SeatsNobodyCanOpenAreNotWritten(int seats)
    {
        Assert.Equal("", Said(seats, false, false));
        Assert.Equal("gamerecordgame=true", Said(seats, true, false));
    }

    private const string Profile =
        "<Profile><GameSettings Name=\"RandomMapGameSettings\"><Settings Version=\"53\"><Setting Name=\"gamenumplayers\">3</Setting></Settings></GameSettings>" +
        "<GameSettings Name=\"MultiplayerGameSettings\"><Settings Version=\"53\"><Setting Name=\"gamenumplayers\">8</Setting>" +
        "<Setting Name=\"gamefreeforall\">true</Setting><Setting Name=\"gamemapname\">andes</Setting></Settings></GameSettings></Profile>";

    [Fact]
    public void AllOfItIsWrittenAtOnce_InTheMultiplayerBlockOnly()
    {
        const string section = GameSettingsSync.MultiplayerGameSettingsSection;
        var wanted = HostedGameSettings.For(4, competitive: true, teams: true);
        var updated = GameSettingsSync.EnsureSettings(Profile, section, wanted)!;

        Assert.All(wanted, w => Assert.Equal(w.Value, GameSettingsSync.ReadSetting(updated, section, w.Key)));
        Assert.Equal("andes", GameSettingsSync.ReadSetting(updated, section, "gamemapname"));
        // The skirmish of the player keeps its own number.
        Assert.Equal("3", GameSettingsSync.ReadSetting(updated, "RandomMapGameSettings", "gamenumplayers"));
        // Once it says all of it, there is nothing to write.
        Assert.Null(GameSettingsSync.EnsureSettings(updated, section, wanted));
    }
}
