namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// When the room's header offers "Invite": only while somebody invited could still sit down. A full
/// room refuses them, and once the countdown starts the seats are settled.
/// </summary>
public static class RoomInviteRule
{
    /// <param name="fixedRoom">A tournament or quick match room, whose players are already decided.</param>
    /// <param name="inLobby">Nothing has started: no countdown, no game, no result.</param>
    /// <param name="members">Everybody in the room, observers included, as the capacity counts them.</param>
    /// <param name="capacity">The room's seats, observers' included; 0 when it is not known.</param>
    public static bool Shows(bool fixedRoom, bool inLobby, int members, int capacity)
        => !fixedRoom && inLobby && (capacity <= 0 || members < capacity);
}
