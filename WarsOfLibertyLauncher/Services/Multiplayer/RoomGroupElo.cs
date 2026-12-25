using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The average rating of who is already in a team room, said when the room is opened in the list. Pure.
///
/// <para>The list says nothing of who would win. It used to (design 150: "48 % to win"), and a number
/// like that decides for the player before they get in: the weaker one stays out, the stronger one goes
/// after easy rivals. The chance is said inside the room, beside the points (<see cref="StakeView"/>).</para>
/// </summary>
internal static class RoomGroupElo
{
    /// <param name="seats">Seats to play in, without the ones to watch from.</param>
    /// <param name="ratings">Of everybody playing in the room, null where it is not the viewer's to see.</param>
    /// <param name="unknown">How many more are in it that the launcher knows nothing of.</param>
    internal static int? Of(int seats, IReadOnlyList<double?> ratings, int unknown = 0)
    {
        // An average that left somebody out would be wrong, and one that said so would point at them.
        if (seats <= 2 || ratings.Count < 2 || unknown > 0 || ratings.Any(r => !r.HasValue)) return null;
        return (int)Math.Round(ratings.Average(r => r!.Value), MidpointRounding.AwayFromZero);
    }
}
