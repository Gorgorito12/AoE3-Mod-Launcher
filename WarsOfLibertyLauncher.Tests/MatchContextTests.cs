using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Pins <see cref="MatchContext"/> — the facts of a match, captured when it starts.
///
/// <para>It exists because of one real incident: the host closed the room while everyone was
/// still playing, and the teardown that follows wiped the roster, killed the game and cleared
/// "we are the host" — all before the game-exit handler that the kill itself triggered. The
/// report then asked the room what had just happened, got nothing back, and logged
/// <c>skipped — not host of this room</c>. The match never reached anyone's history.</para>
///
/// <para>So the test that matters most here is <see cref="AClosedRoomCannotChangeTheAnswer"/>:
/// the claim is not that <see cref="MatchContext.CanReport"/> computes the right thing, it is
/// that nothing outside the instance can make it compute a different one.</para>
/// </summary>
public class MatchContextTests
{
    private const string Me = "me-user-id";
    private const string Rival = "rival-user-id";
    private const int MinSeconds = 180;

    private static readonly DateTime Started = new(2026, 7, 30, 18, 0, 0, DateTimeKind.Utc);

    private static MatchContext Match(
        IEnumerable<string?>? members = null,
        string? lobbyId = "lobby-1",
        string? modId = "wol",
        string? me = Me,
        bool isHost = true,
        bool isCompetitive = false)
        => MatchContext.Capture(
            members ?? new[] { Me, Rival }, lobbyId, modId, me, isHost, Started, isCompetitive);

    // ---------- who is asked which side lost ----------

    /// <summary>
    /// A casual 2v2 was stored with its teams and nobody's victory, recorded or not: only a room
    /// that declared a format was asked which side lost. Its other half is
    /// <c>TeamRecordingTests.ACasualTeamMatchIsDecidedByTheSameRecording</c>.
    /// </summary>
    [Theory]
    [InlineData(RoomFormat.Casual, 4, true, 0, true)]
    [InlineData(RoomFormat.Casual, 6, true, 0, true)]
    [InlineData(RoomFormat.Casual, 2, false, 0, true)]          // a 1v1 has its own reading
    [InlineData(RoomFormat.TwoVTwo, 4, true, 2, false)]
    [InlineData(RoomFormat.ThreeVThree, 6, true, 3, false)]
    [InlineData(RoomFormat.OneVOne, 2, false, 1, false)]
    [InlineData(RoomFormat.Unknown, 4, false, 0, false)]        // competitive and of no known shape
    public void ACasualMatchOfMoreThanTwoIsAskedWhichSideLost(
        RoomFormat format, int players, bool readsSides, int perSide, bool wholeSide)
    {
        var ctx = MatchContext.Capture(
            Enumerable.Range(1, players).Select(i => $"user-{i}"), "lobby-1", "wol", "user-1", true, Started,
            isCompetitive: format != RoomFormat.Casual, inGameNames: null, format: format);
        Assert.Equal((readsSides, perSide, wholeSide), (ctx.ReadsSides, ctx.DeclaredPerSide, ctx.NeedsWholeSide));
    }

    // ---------- the two clocks ----------

    /// <summary>
    /// THE ONE THAT MATTERS for the abandonment warning: the server's clock starts one COUNTDOWN
    /// before ours, and the warning has to be asked in the server's terms.
    ///
    /// <para><c>lobbies.started_at</c> is written when the host presses Start; this side stamps
    /// <c>StartedAtUtc</c> when AoE3 actually opens, a countdown later. So there was a window —
    /// as wide as the countdown, five seconds on today's backend and whatever the backend says
    /// tomorrow — in which the server forfeited a player and the launcher had warned him of
    /// nothing. Warning a shade early costs one confirmation; warning late costs a rating nobody
    /// mentioned, which is why this is the direction the code errs in.</para>
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheWarningCountsFromWhenStartWasPressed()
    {
        var ctx = MatchContext.Capture(
            new[] { Me, Rival }, "lobby-1", "wol", Me, true, Started,
            isCompetitive: true, inGameNames: null, format: RoomFormat.OneVOne,
            countdownSeconds: 5);

        // Four minutes and fifty-seven seconds of GAME is five minutes and two of match.
        var nearly = Started.AddSeconds(297);
        Assert.Equal(297, ctx.DurationSeconds(nearly));
        Assert.Equal(302, ctx.SecondsSinceStartPressed(nearly));

        Assert.True(RoomMatchState.LeavingNowForfeits(
            ctx.IsCompetitive,
            RoomFormats.AbandonmentApplies(ctx.Format),
            ctx.SecondsSinceStartPressed(nearly)));

        // And this is the bug, written down: the number it used to be handed says nothing yet.
        Assert.False(RoomMatchState.LeavingNowForfeits(
            ctx.IsCompetitive,
            RoomFormats.AbandonmentApplies(ctx.Format),
            ctx.DurationSeconds(nearly)));
    }

    /// <summary>
    /// With no countdown recorded — a match resumed from a file an older build wrote — the two
    /// clocks are the same one. Not a guess at a countdown nobody stored: the warning simply
    /// sits where it has always sat.
    /// </summary>
    [Fact]
    public void WithNoCountdownRecordedTheTwoClocksAgree()
    {
        var ctx = Match();
        var later = Started.AddSeconds(420);
        Assert.Equal(ctx.DurationSeconds(later), ctx.SecondsSinceStartPressed(later));
    }

    // ---------- Capture ----------

    [Fact]
    public void Capture_DropsBlanksAndDuplicates_AndOrdersTheRest()
    {
        var ctx = Match(new[] { Rival, "", Me, null, "   ", Rival });

        Assert.Equal(new[] { Me, Rival }, ctx.Participants);
        Assert.Equal(2, ctx.ExpectedHumans);
    }

    /// <summary>
    /// The replay search counts humans and the report counts participants. They used to be two
    /// separate expressions over the same list — one raw, one filtered — so a member with a blank
    /// id would have had the recording searched for a head count the report would never send.
    /// </summary>
    [Fact]
    public void TheHeadCountAndTheParticipantCountAreTheSameNumber()
    {
        var ctx = Match(new[] { Me, "", Rival });

        Assert.Equal(ctx.Participants.Count, ctx.ExpectedHumans);
    }

    [Fact]
    public void Capture_TreatsBlankIdsAsAbsent()
    {
        var ctx = Match(lobbyId: "   ", modId: "", me: null);

        Assert.Null(ctx.LobbyId);
        Assert.Null(ctx.ModId);
        Assert.Null(ctx.ReporterUserId);
    }

    // ---------- CanReport: the accept ----------

    [Fact]
    public void AHostedTwoPlayerMatchOfARealLength_Reports()
    {
        var (ok, _) = Match().CanReport(Started.AddMinutes(20), MinSeconds);

        Assert.True(ok);
    }

    // ---------- CanReport: every refusal, with its reason ----------

    /// <summary>
    /// The regression test for the incident. A guest must never report — the exit handler runs on
    /// every player's client and the POST writes a row per participant, so a second reporter puts
    /// the same match into everyone's history twice.
    /// </summary>
    [Fact]
    public void NotTheHost_DoesNotReport()
    {
        var (ok, reason) = Match(isHost: false).CanReport(Started.AddMinutes(20), MinSeconds);

        Assert.False(ok);
        Assert.Equal("not host of this room", reason);
    }

    [Fact]
    public void NoReporterId_DoesNotReport()
    {
        var (ok, reason) = Match(me: null).CanReport(Started.AddMinutes(20), MinSeconds);

        Assert.False(ok);
        Assert.Equal("no reporter id", reason);
    }

    [Fact]
    public void NoLobbyOrMod_DoesNotReport()
    {
        var (ok, reason) = Match(lobbyId: null).CanReport(Started.AddMinutes(20), MinSeconds);

        Assert.False(ok);
        Assert.Contains("lobbyId=", reason);
    }

    [Fact]
    public void ASoloLaunch_DoesNotReport()
    {
        var (ok, reason) = Match(new[] { Me }).CanReport(Started.AddMinutes(20), MinSeconds);

        Assert.False(ok);
        Assert.Equal(
            "only 1 participant(s), need >= 2 (multiplayer match, not a solo launch)", reason);
    }

    /// <summary>
    /// The boundary itself, because "under three minutes" is the rule that throws away a session
    /// where somebody opened AoE3 and closed it again — and one second either side decides whether
    /// a real game counts.
    /// </summary>
    [Theory]
    [InlineData(179, false)]
    [InlineData(180, true)]
    public void TheThreeMinuteFloorIsInclusive(int seconds, bool expected)
    {
        var (ok, _) = Match().CanReport(Started.AddSeconds(seconds), MinSeconds);

        Assert.Equal(expected, ok);
    }

    [Fact]
    public void TooShort_SaysHowShort()
    {
        var (_, reason) = Match().CanReport(Started.AddSeconds(104), MinSeconds);

        Assert.Equal("duration 104s < 180s", reason);
    }

    /// <summary>A clock that went backwards is a zero-length match, never a negative one.</summary>
    [Fact]
    public void AnEndBeforeTheStart_IsZeroSeconds()
        => Assert.Equal(0, Match().DurationSeconds(Started.AddMinutes(-5)));

    // ---------- The property the whole type exists for ----------

    /// <summary>
    /// The incident, expressed as a test. Everything the room could do between the launch and the
    /// exit — close, empty out, hand the host role away, drop the socket — happens to state this
    /// object does not have, so the same instance answers identically before and after.
    ///
    /// <para>It reads as trivial precisely because it is: the fix was making the answer
    /// unreachable from the outside rather than making it cleverer. If someone ever gives this
    /// type a reference to the session or the roster, this test is what stops them.</para>
    /// </summary>
    [Fact]
    public void AClosedRoomCannotChangeTheAnswer()
    {
        var members = new List<string> { Me, Rival };
        var ctx = MatchContext.Capture(members, "lobby-1", "wol", Me, isHost: true, Started);

        var before = ctx.CanReport(Started.AddMinutes(20), MinSeconds);

        // Whatever the teardown does to the room, it cannot reach in here.
        members.Clear();

        var after = ctx.CanReport(Started.AddMinutes(20), MinSeconds);

        Assert.Equal(before, after);
        Assert.True(after.Ok);
    }

    // ---------- WithHostLost ----------

    [Fact]
    public void WithHostLost_StopsReportingAndKeepsEverythingElse()
    {
        var ctx = Match();
        var demoted = ctx.WithHostLost();

        Assert.False(demoted.IsHost);
        Assert.Equal("not host of this room",
            demoted.CanReport(Started.AddMinutes(20), MinSeconds).Reason);

        Assert.Equal(ctx.Participants, demoted.Participants);
        Assert.Equal(ctx.LobbyId, demoted.LobbyId);
        Assert.Equal(ctx.ModId, demoted.ModId);
        Assert.Equal(ctx.ReporterUserId, demoted.ReporterUserId);
        Assert.Equal(ctx.StartedAtUtc, demoted.StartedAtUtc);
    }

    /// <summary>The original is untouched — it is a record, and the caller replaces its own field.</summary>
    [Fact]
    public void WithHostLost_LeavesTheOriginalAlone()
    {
        var ctx = Match();
        ctx.WithHostLost();

        Assert.True(ctx.IsHost);
    }

    // ---------- Composition with the resolver ----------

    /// <summary>
    /// The two pure types have to keep fitting together: a captured duel is exactly the shape
    /// <see cref="MatchResultResolver"/> will accept, and the reporter is one of the two players.
    /// A change to <see cref="MatchContext.Capture"/>'s normalisation that broke that — dropping
    /// the host, say — would leave every match unreportable with nothing to point at.
    /// </summary>
    [Fact]
    public void ACapturedDuelStillResolvesAResult()
    {
        var ctx = Match();

        var decision = MatchResultResolver.ResolveHostResult(1.0, ctx.Participants, ctx.ReporterUserId);

        Assert.Equal(1.0, decision.Result);
        Assert.Equal(0.0, MatchResultResolver.ParticipantResult(decision.Result!.Value, isHost: false));
    }

    // ---------- Competitive ----------

    /// <summary>
    /// The flag has to be IN the snapshot, because everything that reads it runs after the game
    /// has closed — by which time the room may be gone, which is this whole type's premise. It
    /// decides how patiently the recording is read and whether the host is held in the room, and
    /// both are facts about the match that was played rather than about the room as it stands.
    /// </summary>
    [Fact]
    public void CompetitivenessIsCapturedWithEverythingElse()
    {
        Assert.True(Match(isCompetitive: true).IsCompetitive);
        Assert.False(Match().IsCompetitive);
    }

    /// <summary>
    /// A casual match by default. If the flag ever fails to reach <c>Capture</c>, the match is
    /// treated as ordinary — no hold, no extra patience — which is the harmless direction to be
    /// wrong in.
    /// </summary>
    [Fact]
    public void TheDefaultIsCasual()
        => Assert.False(MatchContext.Capture(
            new[] { Me, Rival }, "lobby-1", "wol", Me, isHost: true, Started).IsCompetitive);

    /// <summary>
    /// Losing the host role still silences us, and gaining it back does not resurrect anything by
    /// accident — the two are separate calls, and only the competitive path makes the second one.
    /// </summary>
    [Fact]
    public void HostLostAndHostGainedAreOppositesAndChangeNothingElse()
    {
        var ctx = Match(isCompetitive: true);
        var demoted = ctx.WithHostLost();
        var promoted = demoted.WithHostGained();

        Assert.False(demoted.CanReport(Started.AddMinutes(20), 180).Ok);
        Assert.True(promoted.CanReport(Started.AddMinutes(20), 180).Ok);
        // Everything else survives the round trip: it is the same match either way.
        Assert.Equal(ctx.Participants, promoted.Participants);
        Assert.Equal(ctx.LobbyId, promoted.LobbyId);
        Assert.Equal(ctx.StartedAtUtc, promoted.StartedAtUtc);
        Assert.True(promoted.IsCompetitive);
    }

    /// <summary>
    /// The negative that matters, extended to the new field: <see cref="MatchContext.CanReport"/>
    /// still takes no parameter through which live room state could enter, so a room that closed
    /// mid-match cannot change whether — or how — this match is reported.
    /// </summary>
    [Fact]
    public void CompetitivenessCannotBeChangedByAnythingThatHappensLater()
    {
        var ctx = Match(isCompetitive: true);
        Assert.True(ctx.IsCompetitive);
        Assert.True(ctx.CanReport(Started.AddMinutes(20), 180).Ok);
    }

    // ---------- the in-game names, frozen with everything else ----------

    /// <summary>
    /// THE ONE THAT MATTERS for team games, and the reason these names live here rather than
    /// being read when the match is reported.
    ///
    /// <para>The player who leaves the room first is, reliably, the one who just lost — so by
    /// report time the live roster no longer holds their AoE3 name. A team map is all-or-nothing
    /// by design, so a single missing name refuses the whole thing: reading these late would
    /// lose the teams of precisely the matches this exists for.</para>
    /// </summary>
    [Fact]
    public void TheInGameNamesAreFrozenAtStart()
    {
        var live = new Dictionary<string, string> { [Me] = "Gorgorito", [Rival] = "Alucard" };

        var ctx = MatchContext.Capture(
            new[] { Me, Rival }, "lobby-1", "wol", Me, true, Started, false, live);

        // The room moves on — the loser leaves and their name goes with them.
        live.Remove(Rival);

        Assert.NotNull(ctx.InGameNames);
        Assert.Equal(2, ctx.InGameNames!.Count);
        Assert.Equal("Alucard", ctx.InGameNames[Rival]);
    }

    /// <summary>
    /// A name for somebody outside the roster would make the head count disagree with the
    /// recording's, which refuses the whole map — so spectators and late joiners are dropped
    /// here rather than allowed to poison it.
    /// </summary>
    [Fact]
    public void OnlyThePeopleWhoPlayedKeepTheirName()
    {
        var ctx = MatchContext.Capture(
            new[] { Me, Rival }, "lobby-1", "wol", Me, true, Started, false,
            new Dictionary<string, string>
            {
                [Me] = "Gorgorito",
                [Rival] = "Alucard",
                ["someone-else"] = "Watching",
                ["blank"] = "   ",
            });

        Assert.Equal(new[] { Me, Rival }.OrderBy(x => x, StringComparer.Ordinal),
            ctx.InGameNames!.Keys.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public void NoNamesReportedIsNotAnEmptyMap()
    {
        // Null, not empty: "nobody told us" and "we asked and there were none" would look the
        // same to the team map otherwise, and only one of them is worth logging about.
        Assert.Null(Match().InGameNames);
    }

    // ---------- a name that arrives after the freeze ----------

    /// <summary>
    /// THE ONE THAT MATTERS for late names: each launcher re-publishes its name the moment the
    /// game launches, and on the other machines that frame lands just after they froze their own
    /// context. Without this the name is missing for the whole match, and one missing name refuses
    /// the team map for everybody.
    /// </summary>
    [Fact]
    public void ALateNameFillsAGap()
    {
        var ctx = MatchContext.Capture(
            new[] { Me, Rival }, "lobby-1", "wol", Me, true, Started, false,
            new Dictionary<string, string> { [Me] = "Gorgorito" });

        var later = ctx.WithLateInGameName(Rival, "Alucard");

        Assert.Equal("Alucard", later.InGameNames![Rival]);
        Assert.Equal("Gorgorito", later.InGameNames[Me]);
        // Everything else about the match is untouched.
        Assert.Equal(ctx.Participants, later.Participants);
        Assert.Equal(ctx.StartedAtUtc, later.StartedAtUtc);
    }

    [Fact]
    public void ALateNameWorksWhenNobodysNameWasFrozen()
    {
        var later = Match().WithLateInGameName(Rival, "Alucard");
        Assert.Equal("Alucard", later.InGameNames![Rival]);
    }

    [Fact]
    public void ALateNameNeverOverwrites_AndNeverAddsAStranger()
    {
        // The name captured at Start is the one the game was launched with; a later frame may
        // only fill what is missing. And a name for somebody who was not playing would make the
        // head count disagree with the recording's. Nothing changing is answered with the SAME
        // instance, which is how the caller knows not to touch the frozen match.
        var ctx = MatchContext.Capture(
            new[] { Me, Rival }, "lobby-1", "wol", Me, true, Started, false,
            new Dictionary<string, string> { [Me] = "Gorgorito" });

        Assert.Same(ctx, ctx.WithLateInGameName(Me, "Impostor"));
        Assert.Same(ctx, ctx.WithLateInGameName("someone-else", "Watching"));
        Assert.Same(ctx, ctx.WithLateInGameName(Rival, "   "));
        Assert.Same(ctx, ctx.WithLateInGameName(null, "Alucard"));
        Assert.Equal("Gorgorito", ctx.InGameNames![Me]);
    }
}
