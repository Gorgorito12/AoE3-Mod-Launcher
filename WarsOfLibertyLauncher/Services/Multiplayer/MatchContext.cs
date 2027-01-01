using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Everything the launcher needs to report a match, captured the moment AoE3 is launched.
///
/// <para><b>Why this type exists.</b> A real match went unrecorded because the host closed the
/// room while it was still running. Leaving the room tears the socket down, and that teardown
/// cleared the roster, killed the game and set "we are not the host" — all before the
/// <c>OnGameExited</c> that the kill itself triggered. The report then read live state that no
/// longer described the match and skipped itself with "not host of this room". Nothing was
/// wrong with the reporting logic; it was simply asking questions whose answers had already
/// been thrown away.</para>
///
/// <para>So the facts of a match are captured once, at launch, and consumed at exit — the same
/// shape as <c>MainWindow._settingsSyncProfile</c> ("the profile captured AT LAUNCH, not the one
/// on screen"). The property that matters is a negative one: <see cref="CanReport"/> has no
/// parameter and no field through which live room state can enter, so no teardown can change
/// its answer. That is the whole fix, expressed as a type.</para>
///
/// <para>Pure and free of WPF, like its sibling <see cref="MatchResultResolver"/> — which is
/// what turns this context's participant list plus the recording into each player's score.</para>
/// </summary>
/// <param name="IsHost">
/// Whether WE are the room's host, decided at launch. Only the host reports: the exit runs on
/// every player's client and the POST inserts a row per participant, so N reporters would mean
/// N duplicate matches.
/// </param>
/// <param name="Participants">Normalised room roster — see <see cref="Capture"/>.</param>
/// <param name="ReporterUserId">Our own user id, needed to work out who won from the host's score.</param>
/// <param name="StartedAtUtc">When AoE3 was launched. Also the start stamp sent to the backend.</param>
/// <param name="CountdownSeconds">
/// How long the room's countdown ran before AoE3 opened — i.e. the distance between the
/// SERVER's idea of when this match started and ours.
///
/// <para><b>They are not the same instant, and the gap is what this exists to close.</b>
/// `lobbies.started_at` is written in `LobbyRoom.handleStart`, the moment the host presses Start;
/// <paramref name="StartedAtUtc"/> is stamped when the game actually opens, which is one whole
/// countdown later. So the server reaches its abandonment threshold before we reach ours, and in
/// that window it forfeits a player the launcher never warned — which is the direction
/// <see cref="RoomMatchState.ForfeitAfterSeconds"/> calls the unsafe one. See
/// <see cref="SecondsSinceStartPressed"/>.</para>
///
/// <para><b>Captured, not read live</b>, like everything else here: the countdown belongs to a
/// room that may be gone by the time the game closes. The duration is the SERVER's
/// (<c>game_countdown</c>'s <c>duration_ms</c>), so this follows a backend that changes it with
/// no launcher release — which is also why it is not a constant.</para>
///
/// <para><b>Zero means "not known"</b> — a match resumed from a file an older build wrote — and
/// then the warning sits exactly where it sat before, which is the honest answer rather than a
/// guess at a countdown nobody recorded.</para>
/// </param>
/// <param name="IsCompetitive">
/// Whether the room put rating on this match, captured at launch like everything else here.
///
/// <para><b>It has to live in the snapshot, and reading it live would be the very bug this type
/// exists for.</b> The room can be gone by the time the game closes — that is the whole premise
/// of <c>AClosedRoomCannotChangeTheAnswer</c> — so asking "was it competitive?" at exit would
/// answer from a room that no longer exists. It decides how patiently the recording is read and
/// whether the host may leave before the result is in, and both of those are questions about the
/// match that was played, not about the room as it stands now.</para>
/// </param>
/// <param name="Format">
/// What shape of match the room declared — 1v1, 2v2, 3v3, or none. Frozen here for the same
/// reason <paramref name="IsCompetitive"/> is: it is a fact about the match that was played, and
/// the room can be gone by the time the game closes.
///
/// <para>It is a PROMISE the report then checks: teams read out of the recording that do not
/// match what the room said it would play are refused rather than written into everyone's
/// history. See <see cref="RoomFormats.TeamsAgreeWithFormat"/>.</para>
/// </param>
/// <param name="InGameNames">
/// Each participant's AoE3 profile name, as they published it in the room, captured at START
/// for the same reason the roster is.
///
/// <para><b>Reading these at report time instead would lose them for the player most likely to
/// matter.</b> The one who leaves the room first is usually the one who just lost, so by the
/// time the host reports, the live roster no longer holds their name — and a team map missing
/// one player refuses outright. Frozen here, the map still works for the match that was
/// actually played.</para>
/// </param>
public sealed record MatchContext(
    bool IsHost,
    IReadOnlyList<string> Participants,
    string? LobbyId,
    string? ModId,
    string? ReporterUserId,
    DateTime StartedAtUtc,
    bool IsCompetitive = false,
    IReadOnlyDictionary<string, string>? InGameNames = null,
    RoomFormat Format = RoomFormat.Casual,
    double CountdownSeconds = 0)
{
    /// <summary>
    /// How many humans the recording should show. Same number the report uses as its
    /// participant count — before this they were computed separately (one raw, one filtered),
    /// so a member with a blank id could make the replay search look for a head count the
    /// report would never send.
    /// </summary>
    public int ExpectedHumans => Participants.Count;

    /// <summary>
    /// Whether the recording is asked which SIDE lost: a room that declared teams, or a casual one
    /// where more than two played. A casual room declares nothing (<see cref="RoomFormat.Casual"/>),
    /// so its 2v2 was stored with its teams and no winner although the file named one. What was
    /// played decides, and the resolver refuses anything that is not two even sides.
    /// </summary>
    public bool ReadsSides
        => RoomFormats.IsTeam(Format) || (Format == RoomFormat.Casual && Participants.Count > 2);

    /// <summary>Players per side the room declared, or 0 when it declared none.</summary>
    public int DeclaredPerSide => RoomFormats.PlayersFor(Format) / 2;

    /// <summary>
    /// A casual match has no second reading: only a competitive one waits for somebody of the other
    /// side to agree. So a copy that ends with half a side out names no winner in a casual room.
    /// </summary>
    public bool NeedsWholeSide => Format == RoomFormat.Casual;

    /// <summary>
    /// The room's sides at Start (account → 1 or 2), from the countdown's <c>teams</c>; null for a
    /// room without sides. Read only by the civilization pairing
    /// (<see cref="MatchSlotMap.ResolveForBadges"/>), which pairs the last unnamed player of a side
    /// with the last slot of the recording's matching team.
    /// </summary>
    public IReadOnlyDictionary<string, int>? Sides { get; init; }

    /// <summary>
    /// Whoever was in the room to observe at Start, account to AoE3 profile name (blank until it
    /// is known). They are NOT in <see cref="Participants"/>: they take a slot of the game and
    /// nothing else, so they are only here for <see cref="ReplayObservers"/> to take them out of
    /// the recording. Null in a room without observers.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Observers { get; init; }

    /// <summary>
    /// Take the facts of the match that is about to start.
    ///
    /// <para>The roster is captured at START, not at exit, on purpose: it can churn during a
    /// 30-minute game, and "who was in the room when the game began" is the closest the
    /// launcher can get to "who played" — AoE3 never tells us who actually entered the LAN
    /// game. Blank ids are dropped and duplicates collapsed here rather than at each use, and
    /// the result is sorted so the same room always produces the same list (the backend does
    /// not care about order; a deterministic one is simply testable).</para>
    /// </summary>
    public static MatchContext Capture(
        IEnumerable<string?>? roomMemberIds,
        string? lobbyId,
        string? modId,
        string? reporterUserId,
        bool isHost,
        DateTime startedAtUtc,
        bool isCompetitive = false,
        IReadOnlyDictionary<string, string>? inGameNames = null,
        RoomFormat format = RoomFormat.Casual,
        double countdownSeconds = 0)
    {
        var participants = (roomMemberIds ?? Enumerable.Empty<string?>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        // Only the people who are actually playing: a name for somebody outside the roster
        // would make the head count disagree with the recording and refuse the whole map.
        var names = inGameNames == null
            ? null
            : participants
                .Where(id => inGameNames.ContainsKey(id) && !string.IsNullOrWhiteSpace(inGameNames[id]))
                .ToDictionary(id => id, id => inGameNames[id], StringComparer.Ordinal);

        return new MatchContext(
            isHost,
            participants,
            string.IsNullOrWhiteSpace(lobbyId) ? null : lobbyId,
            string.IsNullOrWhiteSpace(modId) ? null : modId,
            string.IsNullOrWhiteSpace(reporterUserId) ? null : reporterUserId,
            startedAtUtc,
            isCompetitive,
            names,
            format,
            countdownSeconds);
    }

    /// <summary>Length of the match, in whole seconds, never negative.</summary>
    /// <remarks>This is how long the GAME ran, which is what the report wants. It is NOT the
    /// number the abandonment rule is judged against — see <see cref="SecondsSinceStartPressed"/>,
    /// and do not reach for this one there.</remarks>
    public int DurationSeconds(DateTime endedAtUtc)
        => (int)Math.Max(0, (endedAtUtc - StartedAtUtc).TotalSeconds);

    /// <summary>
    /// How far into the match the SERVER thinks we are — the only number the competitive
    /// abandonment rule can honestly be checked against.
    ///
    /// <para>Its zero is the host pressing Start, countdown included, because that is where
    /// `lobbies.started_at` is written and therefore where `src/elo/abandon.ts` counts from.
    /// <see cref="DurationSeconds"/>' zero is the game opening, one countdown later, so asking it
    /// this question answers late by exactly that much — and "late" here means the server takes
    /// the rating of somebody the launcher told nothing.</para>
    ///
    /// <para>A <c>double</c> and not whole seconds: the countdown is milliseconds from the
    /// server, and rounding it away is how a small gap becomes a smaller one that still exists.</para>
    /// </summary>
    public double SecondsSinceStartPressed(DateTime nowUtc)
        => DurationSeconds(nowUtc) + Math.Max(0, CountdownSeconds);

    /// <summary>
    /// Whether this match may be reported, and — when not — why.
    ///
    /// <para>The reason is returned rather than logged so this stays pure, and so the cause
    /// itself can be tested: "it skipped" and "it skipped for the right reason" are different
    /// claims, and the first one hid the incident this type was written for. The caller logs it
    /// verbatim behind the same prefix it always used, so existing debug logs stay comparable.</para>
    ///
    /// <para>The last two gates are anti-noise: the backend rejects fewer than 2 participants
    /// anyway, and a sub-3-minute session is almost certainly "opened AoE3, closed it" rather
    /// than a real game.</para>
    /// </summary>
    public (bool Ok, string Reason) CanReport(DateTime endedAtUtc, int minSeconds)
    {
        if (!IsHost)
            return (false, "not host of this room");

        if (string.IsNullOrEmpty(ReporterUserId))
            return (false, "no reporter id");

        return LooksLikeAPlayedMatch(endedAtUtc, minSeconds);
    }

    /// <summary>
    /// Whether this was a real multiplayer match at all — everything <see cref="CanReport"/> asks
    /// that has nothing to do with being the host.
    ///
    /// <para>Split out because the GUEST needs the same question answered and cannot use
    /// <c>CanReport</c>, whose first line is <c>if (!IsHost)</c>. A guest never reports, but he
    /// does WAIT for the host's report, and waiting after a solo launch or a two-minute misfire
    /// would put a "waiting for the result…" panel in front of somebody whose result is never
    /// coming — a promise the launcher cannot keep.</para>
    ///
    /// <para>The reason strings are unchanged and still reach the log through <c>CanReport</c>,
    /// so existing debug logs stay comparable.</para>
    /// </summary>
    public (bool Ok, string Reason) LooksLikeAPlayedMatch(DateTime endedAtUtc, int minSeconds)
    {
        if (string.IsNullOrEmpty(LobbyId) || string.IsNullOrEmpty(ModId))
            return (false, $"lobbyId='{LobbyId}' modId='{ModId}'");

        if (Participants.Count < 2)
            return (false,
                $"only {Participants.Count} participant(s), need >= 2 (multiplayer match, not a solo launch)");

        var duration = DurationSeconds(endedAtUtc);
        if (duration < minSeconds)
            return (false, $"duration {duration}s < {minSeconds}s");

        return (true, "ok");
    }

    /// <summary>
    /// A copy that will never report, for use when the room hands the host role to somebody else
    /// mid-match.
    ///
    /// <para>This guard only exists BECAUSE the context now survives a teardown. Before, a host
    /// who lost the socket lost the roster too and fell silent by accident; now they would report
    /// — and so would the player the room promoted, putting the same match into two people's
    /// ratings twice. It is deliberately one-way at the call site: losing the role silences us,
    /// gaining it does NOT arm us, since the previous host may be disconnected and may never have
    /// received the frame that would have silenced them. A false negative costs one match in the
    /// history; a false positive corrupts two people's rating.</para>
    /// </summary>
    public MatchContext WithHostLost() => this with { IsHost = false };

    /// <summary>
    /// A copy that WILL report, for the one case where the room hands us the host role
    /// mid-match and somebody has to.
    ///
    /// <para><b>This is a deliberate, narrow exception to the one-way rule above, and the
    /// asymmetry it removes is the reason for it.</b> With only <see cref="WithHostLost"/>, a
    /// host who closes his launcher mid-match produces no report at all — his own client is the
    /// only one that would have sent one — so the guest who abandons is punished and the host who
    /// abandons walks. A rule that catches one player and not the other is worse than no rule.</para>
    ///
    /// <para>The double-report risk that justified the one-way rule is smaller than it was when
    /// that rule was written: the old host may indeed never receive the frame that silences him,
    /// but migration 0005 added a UNIQUE index on <c>(game_seed, game_host_time)</c>, so two
    /// reports of the same game collide and the second is stored as <c>duplicate_recording</c>
    /// rather than rated twice. The server also validates that the reporter is the CURRENT host,
    /// so nothing here is taken on the client's word.</para>
    ///
    /// <para>Only ever called for a competitive room — see the caller. Everywhere else the
    /// one-way rule stands.</para>
    /// </summary>
    public MatchContext WithHostGained() => this with { IsHost = true };

    /// <summary>
    /// A copy that also knows <paramref name="name"/> for <paramref name="userId"/> — when, and
    /// only when, the capture at Start had none for that participant. Otherwise THIS instance,
    /// unchanged, so the caller can tell by reference whether anything happened.
    ///
    /// <para><b>Why a frozen context may still learn a name.</b> Each launcher re-publishes its
    /// name the moment the game launches, and on the other machines that frame routinely lands a
    /// few hundred milliseconds AFTER they froze their own context — so a name that was simply
    /// late was missing for the whole match, and one missing name refuses the team map for
    /// everybody. Filling a GAP is safe for the reason the freeze exists: it can only add what
    /// the room said about a person who was playing, never change who played.</para>
    ///
    /// <para>Three refusals, each of them the point: somebody outside the frozen roster (a name
    /// for a non-participant would make the head count disagree with the recording), a blank
    /// name, and a participant who already HAS one — a name is never overwritten, because the
    /// one captured at Start is the one the game was launched with.</para>
    /// </summary>
    public MatchContext WithLateInGameName(string? userId, string? name)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(name)) return this;
        if (Observers != null && Observers.TryGetValue(userId, out var known))
            return string.IsNullOrWhiteSpace(known)
                ? this with { Observers = new Dictionary<string, string>(Observers, StringComparer.Ordinal) { [userId] = name } }
                : this;
        if (!Participants.Contains(userId, StringComparer.Ordinal)) return this;
        if (InGameNames != null && InGameNames.ContainsKey(userId)) return this;

        var names = InGameNames == null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(InGameNames, StringComparer.Ordinal);
        names[userId] = name;
        return this with { InGameNames = names };
    }
}
