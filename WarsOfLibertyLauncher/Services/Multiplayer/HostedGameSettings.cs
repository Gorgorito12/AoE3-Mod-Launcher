using System.Collections.Generic;
using System.Globalization;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// What the host's LAN game opens with. The game restores the last lobby of the player's profile
/// (<see cref="GameSettingsSync.MultiplayerGameSettingsSection"/>) when it hosts, so a value written
/// there before the launch is what everybody finds. It needs no DLL and works for every mod.
///
/// <para>Measured on 2026-12-26 in Wars of Liberty and in the stock game: with the seats written, the
/// lobby opened that many and no other, even when the last game had eight players and AI in seven of
/// them. The types and the teams of the slots are not restored at all: every slot starts open.</para>
/// </summary>
internal static class HostedGameSettings
{
    internal const int MinSeats = 2;
    internal const int MaxSeats = 8;

    /// <param name="seats">The room's seats, those of the observers too: an observer takes one in
    /// the game. Out of 2 to 8 (a room whose size is not known yet), the game keeps its own.</param>
    /// <param name="competitive">The recording decides the result, so its box is ticked.</param>
    /// <param name="teams">Somebody of the room has a team. "Free for All" is unticked then: left on
    /// from an earlier game, it takes the teams away from everybody.</param>
    internal static IReadOnlyList<KeyValuePair<string, string>> For(int seats, bool competitive, bool teams)
    {
        var wanted = new List<KeyValuePair<string, string>>();
        if (seats is >= MinSeats and <= MaxSeats)
            wanted.Add(new(GameSettingsSync.LobbySeatsSetting, seats.ToString(CultureInfo.InvariantCulture)));
        if (competitive) wanted.Add(new(GameSettingsSync.LobbyRecordGameSetting, "true"));
        if (teams) wanted.Add(new(GameSettingsSync.LobbyFreeForAllSetting, "false"));
        return wanted;
    }
}
