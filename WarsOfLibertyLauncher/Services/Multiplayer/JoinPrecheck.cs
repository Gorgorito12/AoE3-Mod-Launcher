namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// What to do when the player presses <em>Join</em> while the session already claims a room.
///
/// <para>The first answer was a refusal and nothing else: <c>MultiplayerSession.JoinLobbyAsync</c>
/// threw a hardcoded English <c>"Leave the current lobby first."</c> with an OK button. The second
/// was a question every time, worded as an order to leave by hand, so players closed their room
/// themselves and joined afterwards. Now a room whose match has not begun is simply changed for the
/// other one, and the question is kept for when somebody else would notice.</para>
///
/// <para>Pure on purpose. The session is not constructible in a test, so the DECISION lives
/// here where it can be pinned; the caller does the leaving, the asking and the logging.</para>
/// </summary>
internal static class JoinPrecheck
{
    internal enum Decision
    {
        /// <summary>Not in a room — join straight away.</summary>
        Proceed,

        /// <summary>
        /// The session claims a room but holds no id for it, so there is no room: the two
        /// fields have drifted. Clear the state and carry on WITHOUT asking — a confirm
        /// naming a room that does not exist is the bug wearing a dialog.
        /// </summary>
        SelfHeal,

        /// <summary>In a room nobody else loses by his leaving: change rooms, and ask nothing.</summary>
        Move,

        /// <summary>Changing rooms costs somebody else something (<see cref="LossOf"/>): ask once.</summary>
        Confirm,

        /// <summary>
        /// A live match, or a result that has not been sent yet. Refuse — the post-match
        /// hold exists so a competitive result reaches the server, and a click on Join is
        /// not a reason to walk out of it.
        /// </summary>
        BlockedInMatch,
    }

    /// <summary>What leaving the current room would cost, and so which question is asked.</summary>
    internal enum Loss
    {
        None,
        /// <summary>The others are still playing: he cannot come back until they finish.</summary>
        RoomStillPlaying,
        /// <summary>A tournament match's room: whoever plays it with him is left waiting.</summary>
        TournamentMatch,
        /// <summary>A quick match both accepted: the rival is left waiting.</summary>
        MatchedRival,
        /// <summary>He hosts it and others are inside: it goes on under the next player.</summary>
        RoomPassedOn,
        /// <summary>He hosts it and only observers would stay: it closes, a room needs a player.</summary>
        RoomClosed,
    }

    /// <summary>The room the player is in, as the launcher knows it.</summary>
    /// <param name="IsInLobby">The session's own <c>IsInLobby</c> (anything but Idle).</param>
    /// <param name="HasLobbyId">Whether <c>CurrentLobbyId</c> is set.</param>
    /// <param name="MatchInProgress">Counting down, playing, or waiting for the result.</param>
    /// <param name="ResultHold">The post-match hold that keeps the room open until the result is sent.</param>
    /// <param name="MatchOver">Its match ended and the result is settled: nobody waits for anybody.</param>
    /// <param name="RoomStillPlaying">Our game is closed and the room's match goes on.</param>
    /// <param name="Tournament">Bound to a bracket slot.</param>
    /// <param name="Matched">Opened by the quick-match queue for the two it matched.</param>
    /// <param name="Host">We host it.</param>
    /// <param name="OtherPlayers">Players inside besides us.</param>
    /// <param name="Observers">Observers inside besides us.</param>
    internal readonly record struct RoomFacts(
        bool IsInLobby,
        bool HasLobbyId,
        bool MatchInProgress = false,
        bool ResultHold = false,
        bool MatchOver = false,
        bool RoomStillPlaying = false,
        bool Tournament = false,
        bool Matched = false,
        bool Host = false,
        int OtherPlayers = 0,
        int Observers = 0);

    internal static Decision Decide(RoomFacts f)
    {
        if (!f.IsInLobby) return Decision.Proceed;

        // ORDER IS LOAD-BEARING: the drift check outranks the match check. Without an id
        // there is no room, so there is no match to protect and no result that can still
        // arrive — and the match phase is exactly as likely to be stale as the session
        // state it drifted from. Asking about the match first would let one stale flag
        // hold the other one hostage, which is the wedge this whole helper exists to end.
        if (!f.HasLobbyId) return Decision.SelfHeal;

        if (f.MatchInProgress || f.ResultHold) return Decision.BlockedInMatch;

        return LossOf(f) == Loss.None ? Decision.Move : Decision.Confirm;
    }

    /// <summary>The heaviest thing leaving costs somebody else, or nothing.</summary>
    internal static Loss LossOf(RoomFacts f)
    {
        if (f.MatchOver) return Loss.None;
        if (f.RoomStillPlaying) return Loss.RoomStillPlaying;
        if (f.Tournament) return Loss.TournamentMatch;
        if (f.Matched) return Loss.MatchedRival;
        if (!f.Host) return Loss.None;
        if (f.OtherPlayers > 0) return Loss.RoomPassedOn;
        return f.Observers > 0 ? Loss.RoomClosed : Loss.None;
    }

    /// <summary>
    /// The server's answer to "would you let me in?", asked from inside another room. It checks the
    /// room's state, who may enter, the free seats, the password and the mod's version BEFORE it looks
    /// for another room of the asker, so this one refusal means everything else is fine. The server
    /// pins that order in <c>joinGuard.test.ts</c>.
    /// </summary>
    internal static bool WouldBeLetIn(LobbyApiException refusal) => refusal.Code == "already_in_lobby";

    /// <summary>
    /// Leave the current room only once the other one has said yes. A refusal comes out of
    /// <paramref name="ask"/> as its exception, with the player still where he was: leaving first is
    /// how a full room or a wrong password used to leave him in none.
    /// </summary>
    /// <param name="ask">Asks the new room. Throws what the server refused with.</param>
    /// <param name="mayLeave">The last look before leaving: a countdown may have begun meanwhile.</param>
    /// <returns>Whether the old room was left.</returns>
    internal static async Task<bool> LeaveOnceAcceptedAsync(Func<Task> ask, Func<Task<bool>> mayLeave, Func<Task> leave)
    {
        await ask();
        if (!await mayLeave()) return false;
        await leave();
        return true;
    }
}
