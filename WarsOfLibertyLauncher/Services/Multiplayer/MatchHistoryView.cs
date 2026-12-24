using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What the History section should be drawing right now.</summary>
public enum HistorySection
{
    /// <summary>Nothing in hand yet and the fetch is on its way.</summary>
    Loading,

    /// <summary>Nothing in hand and the fetch failed. The message is worth more than a spinner.</summary>
    Error,

    /// <summary>A page in hand — draw it, filters and all.</summary>
    Rows,
}

/// <summary>
/// Everything the History tab works out for itself, kept pure so the rules can be pinned by
/// <c>MatchHistoryViewTests</c> rather than argued about over a screenshot.
///
/// <para><b>Nothing here asks the server anything.</b> "Most played map" and the tallies are
/// computed over the page of history the tab already downloaded — the handoff is explicit that
/// no new endpoint is invented for them, and inventing one would also mean the number could
/// disagree with the list printed underneath it.</para>
///
/// <para><b>A 0.5 is never a draw.</b> It is the backend's "the outcome could not be read", and
/// it is the majority of stored rows — so it is counted as neither a win nor a loss anywhere in
/// this file, and the tab shows it as a match that did not count, with the reason.</para>
/// </summary>
public static class MatchHistoryView
{
    /// <summary>
    /// Whether this match moved anybody's rating.
    ///
    /// <para><b>The server's answer is preferred to our own.</b> <c>rated</c> is a stored
    /// column and it knows things the launcher does not — whether the room was competitive,
    /// whether the mod has a ladder, whether the recording had already been reported. Only when
    /// it is absent (an older backend, or a row written before the column existed) does this
    /// fall back to reading the score, which is right for the common case and cannot see any of
    /// the others.</para>
    /// </summary>
    public static bool IsRated(MatchHistoryRow row)
        => row.Rated ?? MatchOutcomeView.Classify(row.Result) != MatchVerdict.NoResult;

    /// <summary>
    /// An ISO-8601 timestamp as the viewer's local time, or null when it cannot be read.
    ///
    /// <para>SQLite's <c>datetime('now')</c> writes <c>YYYY-MM-DD HH:MM:SS</c> with no zone
    /// marker, and <c>DateTime.Parse</c> would take that for local time — three to twelve
    /// hours out, depending on where the player lives. <c>AssumeUniversal</c> is what says
    /// otherwise, and it has to be paired with <c>AdjustToUniversal</c> or a value that DOES
    /// carry a Z comes back with its offset applied twice.</para>
    /// </summary>
    public static DateTime? ParseLocal(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return null;
        return DateTime.TryParse(
            iso, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var utc)
            ? DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime()
            : null;
    }

    /// <summary>
    /// "7:09 PM": the hour a match started, in <paramref name="culture"/>'s clock.
    ///
    /// <para><b>Only the start, and that is design 55k.</b> The card's second line used to carry
    /// the span start–end, which is a duration in disguise; the reference drops the duration, and
    /// the day header above the cards already says which evening it was. A row that kept only its
    /// end prints that one rather than nothing.</para>
    ///
    /// <para><b>The culture is a PARAMETER and the caller passes the launcher's language</b>
    /// (<c>Strings.Culture</c>), never <c>CultureInfo.CurrentCulture</c>: that one follows
    /// Windows, and it put "7:09 p. m." on a card whose every other word was English.</para>
    /// </summary>
    public static string? FormatStart(DateTime? startedLocal, DateTime? endedLocal, CultureInfo culture)
        => (startedLocal ?? endedLocal)?.ToString("t", culture);

    /// <summary>
    /// The sentence under a history card that did not count (design 55k), as a <c>Strings</c> key.
    ///
    /// <para>The four causes the design words itself get its short lines: in-game teams that did
    /// not match the room's, a casual room, a new account in a very short match, and a result
    /// nobody could read. Every other reason the server gives keeps the end-of-match card's
    /// sentence through <see cref="MatchOutcomeView.UnratedNoteKey"/>, so the two surfaces still
    /// cannot tell a player different things about one match. The reason stays the SERVER's;
    /// nothing here decides whether a match counted.</para>
    /// </summary>
    public static string UnratedReasonKey(MatchHistoryRow row) => row.UnratedReason switch
    {
        "teams_mismatch" => "MpHistReasonTeams",
        "not_competitive" => "MpHistReasonCasual",
        "new_account_short" => "MpHistReasonNewAccount",
        null or "no_decided_result" when MatchOutcomeView.Classify(row.Result) == MatchVerdict.NoResult
            => "MpHistReasonNoResult",
        var other => MatchOutcomeView.UnratedNoteKey(other),
    };

    /// <summary>
    /// The round a bracket game was, for "{tournament} · {round} · {hour}" (design 55k), as a
    /// <c>Strings</c> key taking the round number. SINGULAR — "semifinal", one match — where the
    /// bracket's column headers (<see cref="BracketLayout.RoundLabelKey"/>) name a whole round in
    /// the plural ("SEMIFINALES"); the two pick the named round by the same rule.
    /// </summary>
    public static string RoundKey(int round, int? roundsTotal)
        => BracketLayout.RoundLabelKey(round, roundsTotal) switch
        {
            "MpTournamentRoundFinal" => "MpHistRoundFinal",
            "MpTournamentRoundSemi" => "MpHistRoundSemi",
            "MpTournamentRoundQuarter" => "MpHistRoundQuarter",
            _ => "MpHistRoundN",
        };

    /// <summary>
    /// The anti-farm factor to print beside a card's delta ("· 40 %"), or null when there is
    /// none to print: a match that did not count, one worth full points, and — always — a
    /// tournament game, which the rule never touches (design 55k: "nunca lleva porcentaje").
    /// </summary>
    public static double? FarmFactorShown(MatchHistoryRow row)
        => IsRated(row) && row.Tournament == null && AntiFarmView.IsDiscounted(row.EloFactor)
            ? row.EloFactor
            : null;

    /// <summary>
    /// "HOY" / "AYER" over the two most recent days (design 55k), as a <c>Strings</c> key; null for
    /// any older day, which keeps its date. <paramref name="today"/> is a parameter so a test can
    /// pin the edge without depending on the clock.
    /// </summary>
    public static string? RelativeDayKey(DateTime localDate, DateTime today)
        => localDate.Date == today.Date ? "MpHistoryDayToday"
            : localDate.Date == today.Date.AddDays(-1) ? "MpHistoryDayYesterday"
            : null;

    /// <summary>
    /// The map played most often, and how many matches that is.
    ///
    /// <para>Ties break on the name so the card does not report a different favourite every
    /// time the page is redrawn — the same reasoning the server's own top-map query gives for
    /// its tiebreak.</para>
    /// </summary>
    public static (string? Map, int Count) TopMap(IReadOnlyList<MatchHistoryRow>? rows)
    {
        if (rows == null || rows.Count == 0) return (null, 0);

        var best = rows
            .Where(r => !string.IsNullOrWhiteSpace(r.MapName))
            .GroupBy(r => r.MapName!, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .FirstOrDefault();

        return best == null ? (null, 0) : (best.Key, best.Count());
    }

    /// <summary>
    /// Which of the three states the section is in — pure, because the ORDER of these tests is
    /// the whole thing and it was wrong.
    ///
    /// <para><b>An error beats "loading", and that is the fix.</b> The UI used to ask "no rows and
    /// still refreshing?" FIRST, and the failure path repainted from inside its <c>catch</c>, i.e.
    /// before the <c>finally</c> cleared the refreshing flag — so at paint time both were still
    /// true, the spinner branch matched, and the error line underneath it was unreachable. The
    /// message was stored and never drawn: "Loading…" for ever, with the explanation in hand.</para>
    ///
    /// <para>It masked ANY first-fetch failure — a 429, a 500, no network — not just the
    /// deserialisation bug that exposed it. Deciding it here means the ordering can be argued with
    /// in a test instead of depending on when somebody happens to repaint.</para>
    ///
    /// <para>Rows in hand always win: a refresh that fails keeps the page it already had, because
    /// real matches are worth more than a line about a hiccup.</para>
    /// </summary>
    public static HistorySection SectionFor(
        IReadOnlyList<MatchHistoryRow>? rows, string? error, bool refreshing)
    {
        if (rows != null) return HistorySection.Rows;
        if (!string.IsNullOrWhiteSpace(error)) return HistorySection.Error;

        // Nothing yet and nothing wrong. Also the state a beat before the fetch is kicked, which
        // is why it does not depend on the flag being set already.
        _ = refreshing;
        return HistorySection.Loading;
    }
}
