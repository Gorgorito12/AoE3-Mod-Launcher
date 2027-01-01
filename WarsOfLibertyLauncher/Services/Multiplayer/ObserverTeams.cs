using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The team each person has to pick in the game when somebody in the room only observes.
///
/// <para>The mod's observer mode has no list of who observes: its maps work it out from the teams. A
/// match of four or six is two teams and then the observers, who share the third. A 1v1 is recognised
/// by everybody being in a team of their own, so there the players need theirs too, which in a room
/// without observers nobody has to pick, and a second observer goes in the fourth: with the two of
/// them together the map takes the match for a 2v2 and gives them a town.</para>
///
/// <para>They are picked by hand, once everybody is inside. With "Observer mode" ticked, Wars of
/// Liberty's lobby deals the teams of a match of four seats or more by row, again every time somebody
/// comes or goes, over whatever was there (seen in the game, 2026-12-31), so a team that the LAN helper
/// put on entering would be lost with the next arrival.</para>
/// </summary>
public static class ObserverTeams
{
    public const int First = 3;
    private const int Last = 4;

    /// <summary>
    /// The team of <paramref name="me"/>, or null when this has nothing to say: a room where nobody
    /// observes, a format the maps do not know, or a player of a team match, whose team is the room's.
    /// </summary>
    /// <param name="playingSeats">The room's seats to play, observers' aside.</param>
    /// <param name="observers">Everybody who is in the room to observe.</param>
    public static int? For(int playingSeats, IEnumerable<string> observers, string me, bool isHost)
    {
        // The same order on every machine, so that two observers never take the same team.
        var watching = observers.OrderBy(id => id, StringComparer.Ordinal).ToList();
        if (watching.Count == 0 || playingSeats is not (2 or 4 or 6)) return null;
        var place = watching.IndexOf(me);
        if (place < 0) return playingSeats == 2 ? isHost ? 1 : 2 : null;
        if (playingSeats != 2) return First;
        return First + place <= Last ? First + place : null;
    }
}
