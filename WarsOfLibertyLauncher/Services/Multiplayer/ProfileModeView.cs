using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What one mode card of the Profile draws (design 55d-55f).</summary>
public enum ProfileModeShape
{
    /// <summary>No rated match on this ladder: one sentence and nothing else.</summary>
    NoGames,

    /// <summary>Still being placed: the rating with a "?", the segments, what is left.</summary>
    Placement,

    /// <summary>On the table: place, rating, peak and low, the three streak cells.</summary>
    Ranked,

    /// <summary>Placed but too long without a rated match: rating, peak and the notice.</summary>
    Inactive,
}

/// <summary>
/// A ladder's rated record as the mode card states it: the wins and losses, how many were decided,
/// and the win percentage — null below the shared bar (<see cref="PlayerStanding.MinDecidedForPercent"/>).
/// </summary>
public sealed record LadderRecord(int Wins, int Losses, int Decided, int? Percent);

/// <summary>
/// The rules behind the Profile's mode cards (design 55d-55f), kept pure so they are pinned by
/// <c>ProfileModeViewTests</c>.
///
/// <para><b>Everything here reads what the SERVER decided</b> — the place, the placement count,
/// the streak and when it ended, whether the player is inactive. Nothing is worked out on this
/// side; a field the server did not send leaves its part of the card out rather than inventing
/// it.</para>
/// </summary>
public static class ProfileModeView
{
    /// <summary>
    /// Which card a ladder gets. Nothing played → <see cref="ProfileModeShape.NoGames"/>; still
    /// being placed (or the server's place is 0, "not on the table") → placement; inactive →
    /// inactive; otherwise ranked.
    /// </summary>
    public static ProfileModeShape ShapeOf(LadderStanding? standing)
    {
        if (standing == null || standing.GamesPlayed <= 0) return ProfileModeShape.NoGames;
        if (standing.InPlacement || standing.LadderRank == 0) return ProfileModeShape.Placement;
        return standing.Inactive ? ProfileModeShape.Inactive : ProfileModeShape.Ranked;
    }

    /// <summary>
    /// The age of a player who is on the ladder, from their ELO. Null when the server gave no place and
    /// no reason. Off the table for not playing there is no place either, and the ELO still names the age.
    /// </summary>
    public static RankAge? AgeOf(LadderStanding? standing)
        => standing != null && (standing.LadderRank is > 0 || standing.OffTableInactive) ? RankAges.ForElo(standing.Rating) : null;

    /// <summary>
    /// The record line of a ranked or inactive card ("Record: 15–11 · 58 % of 26 decided"), moved
    /// here from the ranking table on the maintainer's call (2026-10-28).
    ///
    /// <para><b>Decided matches are the denominator, never games played</b>, and the percentage
    /// needs <see cref="PlayerStanding.MinDecidedForPercent"/> of them — the bar the table used —
    /// so a thin record reads "in 3 decided" rather than 0 % or 100 %. Null when nothing is
    /// decided: that is also what an older backend's missing fields read as, and "0–0" would be
    /// a claim nobody made.</para>
    /// </summary>
    public static LadderRecord? RecordOf(LadderStanding? standing)
    {
        if (standing == null) return null;
        var wins = Math.Max(0, standing.Wins);
        var losses = Math.Max(0, standing.Losses);
        var decided = PlayerStanding.DecidedGames(wins, losses);
        if (decided <= 0) return null;
        return new LadderRecord(wins, losses, decided, PlayerStanding.PublishableWinPercent(wins, losses));
    }

    /// <summary>How many opponents "Usual rivals" shows before "See all", as drawn. Everything the server
    /// sent is shown once the player asks for it.</summary>
    public const int RivalsFolded = 3;

    /// <summary>
    /// How many opponents the player has met on this ladder: the server's total when it sent one,
    /// otherwise the rows it sent. The "See all N opponents" link quotes it.
    /// </summary>
    public static int HeadToHeadTotal(LadderStanding? standing)
        => Math.Max(standing?.HeadToHeadTotal ?? 0, standing?.HeadToHead?.Count ?? 0);
}

/// <summary>
/// "today", "2 days ago", "3 weeks ago" — how long since a date, in whole local days, for the
/// "against each opponent" card's last-match column. In the LAUNCHER's language.
/// </summary>
public static class RelativeDay
{
    public static string Format(DateTimeOffset when, DateTimeOffset now)
    {
        var days = (now.ToLocalTime().Date - when.ToLocalTime().Date).Days;
        if (days <= 0) return Strings.Get("MpAgoToday");
        if (days == 1) return Strings.Get("MpAgoYesterday");
        if (days < 7) return Strings.Format("MpAgoDays", days);
        if (days < 30)
        {
            var weeks = days / 7;
            return weeks == 1 ? Strings.Get("MpAgoWeek") : Strings.Format("MpAgoWeeks", weeks);
        }
        if (days < 365)
        {
            var months = days / 30;
            return months == 1 ? Strings.Get("MpAgoMonth") : Strings.Format("MpAgoMonths", months);
        }
        var years = days / 365;
        return years == 1 ? Strings.Get("MpAgoYear") : Strings.Format("MpAgoYears", years);
    }

    /// <summary>The same from the server's ISO text; null when it is absent or unreadable.</summary>
    public static string? Format(string? iso, DateTimeOffset now)
        => ShortDate.Parse(iso) is { } when ? Format(when, now) : null;
}
