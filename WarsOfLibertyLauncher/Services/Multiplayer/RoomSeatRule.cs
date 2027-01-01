namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What stands under the observers' names (design 172, B1).</summary>
public enum RoomWatchRow
{
    None,

    /// <summary>A free seat to press: the viewer stops playing.</summary>
    Free,

    /// <summary>A free seat nobody here can press: the host plays, and with the match under way it is late.</summary>
    FreeQuiet,

    /// <summary>The room has no seat to observe: the host is asked for one.</summary>
    AskNone,

    /// <summary>Somebody has the only one: the host is asked for another.</summary>
    AskTaken,
}

/// <param name="Roles">The server announced <c>room_roles</c>: an older one keeps the room as it was.</param>
/// <param name="Fixed">A tournament's room or the quick match's, whose seats are not anybody's choice.</param>
/// <param name="Open">The room is waiting: no countdown, no match, no result on screen.</param>
/// <param name="Host">The viewer opened the room, and the host always plays.</param>
/// <param name="Watches">The viewer observes.</param>
public sealed record RoomSeats(bool Roles, bool Fixed, bool Open, bool Host, bool Watches,
    int PlayingSeats, int Playing, int WatchSeats, int Watching);

/// <summary>
/// Which seats the room offers, to observe and to play (design 172). The server decides when one is
/// pressed; this is only what is worth showing. Pure, so <c>RoomSeatRuleTests</c> pins every case.
/// </summary>
public static class RoomSeatRule
{
    /// <summary>The server's own limits: <c>MAX_SPECTATOR_SLOTS</c> and <c>lobbyMaxPlayers</c>.</summary>
    public const int MostWatchers = 2, MostSeats = 8;

    private static bool CanGrow(RoomSeats r)
        => r.WatchSeats < MostWatchers && r.PlayingSeats > 0 && r.PlayingSeats + r.WatchSeats < MostSeats;

    /// <summary>Whether the group is drawn at all. Without the server's word, only when somebody is in it.</summary>
    public static bool ShowsGroup(RoomSeats r)
        => r.Watching > 0 || r.Roles && !r.Fixed && (r.WatchSeats > 0 || r.Open && CanGrow(r));

    public static RoomWatchRow RowFor(RoomSeats r)
    {
        if (!r.Roles || r.Fixed || r.Watches) return RoomWatchRow.None;
        if (r.WatchSeats > r.Watching) return r.Open && !r.Host ? RoomWatchRow.Free : RoomWatchRow.FreeQuiet;
        if (!r.Open || r.Host || !CanGrow(r)) return RoomWatchRow.None;
        return r.Watching > 0 ? RoomWatchRow.AskTaken : RoomWatchRow.AskNone;
    }

    /// <summary>Whether somebody observing may take the free place.</summary>
    public static bool MayPlay(RoomSeats r)
        => r.Roles && !r.Fixed && r.Open && r.Watches && r.Playing < r.PlayingSeats;
}
