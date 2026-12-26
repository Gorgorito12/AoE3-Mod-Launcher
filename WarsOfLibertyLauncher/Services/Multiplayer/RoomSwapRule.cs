namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What the "Swap" button beside a player does, when there is one (design 162, B).</summary>
public enum RoomSwapOffer
{
    /// <summary>No button.</summary>
    None,

    /// <summary>The host: one click and the two change places.</summary>
    Swap,

    /// <summary>A guest: one click asks the other player.</summary>
    Ask,

    /// <summary>A guest, and the other player's launcher could not answer: the button says so, off.</summary>
    NeedsUpdate,
}

/// <summary>
/// Beside whom the room offers to swap places (design 162, B). Only across, and only when that team
/// is full: with a free seat there, "Join" already does it without asking anybody. The host needs
/// nobody's answer, so an old launcher on the other side does not stop him; a guest does. Pure, so
/// <c>RoomSwapRuleTests</c> pins every case.
/// </summary>
public static class RoomSwapRule
{
    /// <param name="serverEdits">The server announced <c>room_edit</c>: an older one keeps today's controls.</param>
    /// <param name="open">The room is a room: no countdown, no match, nobody moving players about.</param>
    /// <param name="sidesLocked">A tournament room, seated by the server.</param>
    /// <param name="myTeam">The viewer's team.</param>
    /// <param name="theirTeam">The other player's.</param>
    /// <param name="onTheirTeam">How many are on that team.</param>
    /// <param name="teamSize">How many fit on it.</param>
    /// <param name="requestPending">The viewer asked somebody, or was asked: one thing at a time.</param>
    /// <param name="theyCanAnswer">Their launcher announced <c>room_edit</c>.</param>
    public static RoomSwapOffer For(bool serverEdits, bool open, bool sidesLocked, bool viewerIsHost,
        int? myTeam, int? theirTeam, int onTheirTeam, int teamSize, bool requestPending, bool theyCanAnswer)
    {
        if (!serverEdits || !open || sidesLocked || requestPending) return RoomSwapOffer.None;
        if (myTeam is not (1 or 2) || theirTeam is not (1 or 2) || myTeam == theirTeam) return RoomSwapOffer.None;
        if (teamSize <= 0 || onTheirTeam < teamSize) return RoomSwapOffer.None;
        if (viewerIsHost) return RoomSwapOffer.Swap;
        return theyCanAnswer ? RoomSwapOffer.Ask : RoomSwapOffer.NeedsUpdate;
    }
}
