using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// What pressing <em>Join</em> does when the session already claims a room.
///
/// <para><b>The bug these exist for.</b> A player was shown "No se pudo unir a la sala" over
/// the raw English "Leave the current lobby first." with one OK button, while the server's own
/// presence panel listed him as being in no room at all. His client had drifted into
/// <c>Lobby != Idle</c> with <c>CurrentLobbyId == null</c> — a pair the only recovery path then
/// refused to repair — so every join for the rest of the process threw the same sentence.</para>
///
/// <para>Then it became a question every time, which read as an order to leave by hand. Now the room
/// is changed at once, and only what somebody else would notice is asked about.</para>
/// </summary>
public class JoinPrecheckTests
{
    /// <summary>In a room, before its match.</summary>
    private static readonly JoinPrecheck.RoomFacts Room = new(IsInLobby: true, HasLobbyId: true);

    [Fact]
    public void NotInARoomJoinsStraightAway()
        => Assert.Equal(
            JoinPrecheck.Decision.Proceed,
            JoinPrecheck.Decide(new(false, false, MatchInProgress: false, ResultHold: false)));

    /// <summary>
    /// THE ONE THAT MATTERS. Claiming a room with no id for it is the wedged state itself.
    /// There is no room, so there is nothing to ask about — clear it and carry on. A confirm
    /// here would name a room that does not exist, and an outright refusal is what the player
    /// was already stuck behind.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ClaimingARoomWithNoIdIsRepairedRatherThanRefused()
        => Assert.Equal(
            JoinPrecheck.Decision.SelfHeal,
            JoinPrecheck.Decide(new(true, false, MatchInProgress: false, ResultHold: false)));

    /// <summary>
    /// THE OTHER ONE THAT MATTERS, and the reason the order inside <c>Decide</c> is fixed.
    /// The reported wedge came from pressing Leave during a countdown, which leaves the match
    /// phase every bit as stale as the session state it drifted from. If the match check ran
    /// first, one stale flag would hold the other hostage and the player would be told to
    /// finish a match that is not running — for ever, since nothing else resets either.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void THE_ONE_THAT_MATTERS_AStaleMatchPhaseCannotBlockTheRepair(bool matchInProgress, bool resultHold)
        => Assert.Equal(
            JoinPrecheck.Decision.SelfHeal,
            JoinPrecheck.Decide(new(true, false, MatchInProgress: matchInProgress, ResultHold: resultHold)));

    /// <summary>
    /// A real room and a real match: refuse. Leaving now can cost both players the result,
    /// which is exactly what the post-match hold exists to prevent.
    /// </summary>
    [Fact]
    public void ALiveMatchIsNotWalkedOutOfForAClickOnJoin()
        => Assert.Equal(
            JoinPrecheck.Decision.BlockedInMatch,
            JoinPrecheck.Decide(new(true, true, MatchInProgress: true, ResultHold: false)));

    /// <summary>A result that has not been sent yet holds the room just as a live match does.</summary>
    [Fact]
    public void AnUnsentResultAlsoBlocks()
        => Assert.Equal(
            JoinPrecheck.Decision.BlockedInMatch,
            JoinPrecheck.Decide(new(true, true, MatchInProgress: false, ResultHold: true)));

    /// <summary>
    /// A room whose match has not begun, and nobody who loses by it: no question. Alone in his own
    /// room, or a guest or an observer in somebody else's, whatever the number inside.
    /// </summary>
    [Theory]
    [InlineData(true, 0, 0)]
    [InlineData(false, 1, 0)]
    [InlineData(false, 5, 2)]
    public void ARoomThatHasNotBegunIsChangedWithoutAsking(bool host, int players, int observers)
        => Assert.Equal(JoinPrecheck.Decision.Move, JoinPrecheck.Decide(Room with { Host = host, OtherPlayers = players, Observers = observers }));

    /// <summary>What it costs the others decides whether it is asked, and which question.</summary>
    [Fact]
    public void WhatTheOthersLoseIsAskedAbout()
    {
        var host = Room with { Host = true };
        foreach (var (facts, loss) in new[]
        {
            (host with { OtherPlayers = 1 }, JoinPrecheck.Loss.RoomPassedOn),
            (host with { OtherPlayers = 1, Observers = 1 }, JoinPrecheck.Loss.RoomPassedOn),
            (host with { Observers = 2 }, JoinPrecheck.Loss.RoomClosed),
            (Room with { Tournament = true }, JoinPrecheck.Loss.TournamentMatch),
            (host with { Tournament = true, OtherPlayers = 1 }, JoinPrecheck.Loss.TournamentMatch),
            (Room with { Matched = true, OtherPlayers = 1 }, JoinPrecheck.Loss.MatchedRival),
            (Room with { RoomStillPlaying = true, OtherPlayers = 1 }, JoinPrecheck.Loss.RoomStillPlaying),
        })
        {
            Assert.Equal(loss, JoinPrecheck.LossOf(facts));
            Assert.Equal(JoinPrecheck.Decision.Confirm, JoinPrecheck.Decide(facts));
        }
    }

    /// <summary>The match ended and its result is in: the room is a leftover, a bracket's included.
    /// A result still on its way blocks, whatever else is true.</summary>
    [Fact]
    public void AFinishedRoomIsLeftWithoutAsking()
    {
        var over = Room with { MatchOver = true, Host = true, OtherPlayers = 3, Tournament = true };
        Assert.Equal(JoinPrecheck.Decision.Move, JoinPrecheck.Decide(over));
        Assert.Equal(JoinPrecheck.Decision.BlockedInMatch, JoinPrecheck.Decide(over with { ResultHold = true }));
    }

    /// <summary>
    /// THE ONE THAT MATTERS for changing rooms: a refusal of the new room leaves him in the old one.
    /// Leaving first meant a full room or a wrong password put him in none.
    /// </summary>
    [Theory]
    [InlineData("lobby_full")]
    [InlineData("forbidden")]
    [InlineData("conflict")]
    [InlineData("friends_only")]
    [InlineData("mod_mismatch")]
    [InlineData("not_found")]
    public async Task THE_ONE_THAT_MATTERS_ARefusalNeverTakesHimOutOfHisRoom(string code)
    {
        var steps = new List<string>();
        var refusal = new LobbyApiException(409, code, "no", null);
        Assert.False(JoinPrecheck.WouldBeLetIn(refusal));

        var said = await Assert.ThrowsAsync<LobbyApiException>(() => JoinPrecheck.LeaveOnceAcceptedAsync(
            ask: () => throw refusal,
            mayLeave: () => { steps.Add("look"); return Task.FromResult(true); },
            leave: () => { steps.Add("leave"); return Task.CompletedTask; }));

        Assert.Same(refusal, said);
        Assert.Empty(steps);
    }

    /// <summary>The server looks for another room of the asker last, so that refusal is the yes.</summary>
    [Fact]
    public void AlreadyInAnotherRoomMeansTheNewOneWouldLetHimIn()
        => Assert.True(JoinPrecheck.WouldBeLetIn(new LobbyApiException(409, "already_in_lobby", "Already in another lobby.", null)));

    /// <summary>The order, and the last look: a countdown that began meanwhile keeps him in.</summary>
    [Theory]
    [InlineData(true, "ask,look,leave")]
    [InlineData(false, "ask,look")]
    public async Task TheOldRoomIsLeftLast(bool mayLeave, string order)
    {
        var steps = new List<string>();
        var left = await JoinPrecheck.LeaveOnceAcceptedAsync(
            ask: () => { steps.Add("ask"); return Task.CompletedTask; },
            mayLeave: () => { steps.Add("look"); return Task.FromResult(mayLeave); },
            leave: () => { steps.Add("leave"); return Task.CompletedTask; });
        Assert.Equal(mayLeave, left);
        Assert.Equal(order, string.Join(",", steps));
    }

    /// <summary>
    /// Nothing about a match can reach the decision while we are not in a lobby at all —
    /// otherwise a stale phase left over from a previous room would refuse a perfectly
    /// ordinary join.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AStaleMatchPhaseWithNoRoomNeverBlocksAJoin(bool matchInProgress, bool resultHold)
        => Assert.Equal(
            JoinPrecheck.Decision.Proceed,
            JoinPrecheck.Decide(new(false, false, MatchInProgress: matchInProgress, ResultHold: resultHold)));
}

/// <summary>The question names the room and says what happens to it, in both languages.</summary>
[Collection("wpf-and-language")]
public class RoomSwitchWordsTests
{
    [Theory]
    [InlineData("es", 1, "En «Sala de Ana» hay otra persona. Si te cambias, la sala sigue abierta y esa persona pasa a ser el anfitrión.")]
    [InlineData("es", 4, "En «Sala de Ana» hay 4 personas más. Si te cambias, la sala sigue abierta y el siguiente jugador pasa a ser el anfitrión.")]
    [InlineData("en", 1, "Someone else is in “Sala de Ana”. If you switch, the room stays open and they become its host.")]
    [InlineData("en", 4, "There are 4 other people in “Sala de Ana”. If you switch, the room stays open and the next player becomes its host.")]
    public void AHostIsToldWhoKeepsTheRoom(string language, int others, string expected)
    {
        var before = Strings.Language;
        try
        {
            Strings.SetLanguage(language);
            Assert.Equal(expected, MultiplayerTab.MoveQuestion(JoinPrecheck.Loss.RoomPassedOn, "Sala de Ana", others));
        }
        finally { Strings.SetLanguage(before); }
    }

    [Fact]
    public void EveryLossHasItsOwnQuestion()
    {
        var before = Strings.Language;
        try
        {
            foreach (var language in new[] { "es", "en" })
            {
                Strings.SetLanguage(language);
                var said = Enum.GetValues<JoinPrecheck.Loss>().Where(l => l != JoinPrecheck.Loss.None)
                    .Select(l => MultiplayerTab.MoveQuestion(l, "X1", 2)).ToList();
                Assert.Equal(said.Count, said.Distinct().Count());
                Assert.All(said, t => Assert.Contains("X1", t));
            }
        }
        finally { Strings.SetLanguage(before); }
    }
}
