using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// What the profile's header says about a player's rank (design 140): the badge, the place, and how far
/// the next badge is.
/// </summary>
/// <param name="Age">The badge to draw, or null for none: a rating kept private.</param>
/// <param name="Title">The rank's name.</param>
/// <param name="Line">"Place 8 of 24 in 1v1", or how far the placement is.</param>
/// <param name="ShortLine">The same for the thin header: "Place 8 of 24 · 1612 ELO".</param>
/// <param name="Fill">0 to 1, or null for no bar.</param>
/// <param name="Next">The badge after this one, with the points to it.</param>
/// <param name="Places">How many players stand in between; 0 when not known.</param>
/// <param name="Note">The line under the bar when it is not about the next badge.</param>
/// <param name="Other">The other ladder, for the pill under the name, or null when it was never played.</param>
public sealed record ProfileHero(
    RankAge? Age, bool Team, int Place, string Title, string Line, string ShortLine, double? Fill,
    BadgeProgress? Next, int Places, string? Note, ProfileHeroPill? Other);

/// <param name="Age">The colour of the pill; null = still being placed, in amber.</param>
public sealed record ProfileHeroPill(string Text, RankAge? Age);

public static class ProfileHeroView
{
    /// <summary>The ladder the header speaks for: 1v1, or teams when only that one has a place.</summary>
    public static bool SpeaksForTeams(LadderStandings ladders)
    {
        bool Placed(LadderStanding? l) => ProfileModeView.AgeOf(l) != null
            && ProfileModeView.ShapeOf(l) is ProfileModeShape.Ranked or ProfileModeShape.Inactive;
        if (Placed(ladders.Default)) return false;
        if (Placed(ladders.Team)) return true;
        return ProfileModeView.ShapeOf(ladders.Default) == ProfileModeShape.NoGames
               && ProfileModeView.ShapeOf(ladders.Team) != ProfileModeShape.NoGames;
    }

    /// <param name="hidden">Somebody else, whose rating is private.</param>
    /// <param name="them">The page is another player's: "4 more to go", not "you need 4 more".</param>
    /// <param name="sizeOf">How many players are on a ladder, when it is known.</param>
    /// <param name="table">The ladder's rows, best first, to count who stands in between.</param>
    public static ProfileHero For(LadderStandings ladders, bool hidden, bool them, Func<bool, int?> sizeOf,
        Func<bool, IReadOnlyList<LeaderboardRow>?> table, Func<bool, int> required)
    {
        bool team = SpeaksForTeams(ladders);
        string mode = ModeName(team);
        if (hidden)
        {
            return new ProfileHero(null, team, 0, Strings.Get("MpHeroPrivate"), Strings.Get("MpHeroPrivateLine"),
                Strings.Get("MpHeroPrivateLine"), null, null, 0, null, null);
        }

        var ladder = team ? ladders.Team : ladders.Default;
        var other = Pill(team ? ladders.Default : ladders.Team, !team);
        int need = required(team);
        switch (ProfileModeView.ShapeOf(ladder))
        {
            case ProfileModeShape.NoGames:
                return new ProfileHero(RankAge.Nomad, team, 0, Name(RankAge.Nomad),
                    Strings.Get("MpHeroNoGames"), Strings.Get("MpHeroNoGames"), null, null, 0, null, other);

            case ProfileModeShape.Placement:
                int played = Math.Min(ladder!.PlacementPlayed > 0 ? ladder.PlacementPlayed : ladder.GamesPlayed, need);
                int left = PlacementView.Remaining(played, need);
                string line = Strings.Format("MpHeroPlacing", played, need, mode);
                string? note = left <= 0 ? null
                    : left == 1 ? Strings.Get(them ? "MpHeroPlacingLeftOneThem" : "MpHeroPlacingLeftOne")
                    : Strings.Format(them ? "MpHeroPlacingLeftThem" : "MpHeroPlacingLeft", left);
                return new ProfileHero(RankAge.Discovery, team, 0, Name(RankAge.Discovery), line, line,
                    need > 0 ? (double)played / need : null, null, 0, note, other);
        }

        // On the ladder, or off its table for not playing: either way the rank stays.
        int place = ladder!.LadderRank ?? 0;
        if (ProfileModeView.AgeOf(ladder) is not { } age)
        {
            return new ProfileHero(null, team, 0, mode, Strings.Get("MpHeroPlaceUnknown"),
                Strings.Get("MpHeroPlaceUnknown"), null, null, 0, null, other);
        }

        int? size = ladder.LadderSize is > 0 ? ladder.LadderSize : sizeOf(team);
        string where = ladder.OffTableInactive ? Strings.Format("MpHeroOffTable", mode)
            : size is > 0 ? Strings.Format("MpHeroPlaceOf", place, size, mode)
            : Strings.Format("MpHeroPlace", place, mode);
        string rating = PlacementView.RatingText(ladder.Rating);
        string shortWhere = ladder.OffTableInactive ? where + " · " + rating
            : size is > 0 ? Strings.Format("MpHeroPlaceShort", place, size, rating)
            : Strings.Format("MpHeroPlaceShortAlone", place, rating);

        // With no place because of not playing, the ELO is kept, and so is the way to the next badge.
        var next = BadgeProgressView.For(ladder.OffTableInactive ? 1 : place, ladder.Rating);
        return new ProfileHero(age, team, place, Name(age), where, shortWhere, next?.Fill ?? 1, next,
            next == null || ladder.OffTableInactive ? 0 : PlacesTo(table(team), place, RankAges.FloorOf(next.NextAge)),
            next != null ? null : Strings.Get(place == 1 ? "MpHeroFirst" : "MpHeroTopRank"), other);
    }

    /// <summary>
    /// How many places the next badge is away: the players between this one and its cut. 0 when the list
    /// does not reach him, or when the next badge would not move him at all.
    /// </summary>
    public static int PlacesTo(IReadOnlyList<LeaderboardRow>? table, int place, int? cut)
    {
        if (table == null || cut is not { } floor || place <= 1 || !table.Any(r => r.Rank == place)) return 0;
        int above = table.Count(r => r.Rank > 0 && r.Rank < place && Math.Round(r.Rating) >= floor);
        return Math.Max(0, place - 1 - above);
    }

    private static ProfileHeroPill? Pill(LadderStanding? ladder, bool team)
    {
        string mode = ModeName(team);
        switch (ProfileModeView.ShapeOf(ladder))
        {
            case ProfileModeShape.NoGames:
                return null;
            case ProfileModeShape.Placement:
                return new ProfileHeroPill(Strings.Format("MpHeroOtherPlacing", mode), null);
            default:
                if (ProfileModeView.AgeOf(ladder) is not { } age) return null;
                return new ProfileHeroPill(ladder!.OffTableInactive
                    ? Strings.Format("MpHeroOtherRank", mode, Name(age))
                    : Strings.Format("MpHeroOther", mode, Name(age), ladder.LadderRank ?? 0), age);
        }
    }

    private static string Name(RankAge age) => Strings.Get(RankAges.NameKey(age));

    private static string ModeName(bool team) => Strings.Get(team ? "MpRankingModeTeam" : "MpModeOneVsOne");
}
