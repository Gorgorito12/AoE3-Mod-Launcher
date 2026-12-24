using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>One war of the picker: whether its painting is won, and whether it is the one up.</summary>
public sealed record WarCover(string Id, bool Won, bool Shown);

/// <summary>
/// The painting behind the name on a profile (design 140). The server says which; an older one says
/// nothing, and then it is the last war medal won. A war this launcher has no painting for is not
/// offered, and leaves the game's own picture.
/// </summary>
public static class ProfileCoverView
{
    public const string Auto = "auto";

    /// <summary>The war to draw, or null for the game's own picture.</summary>
    /// <param name="own">The page is the viewer's own.</param>
    public static string? Shown(EloSnapshot? standing, AchievementsResponse? medals, bool own)
    {
        if (standing?.ProfileCoverSent == true) return Painted(standing.ProfileCoverShown);
        // Private: the server withheld it on purpose, so nothing is guessed from anywhere else.
        if (!own && standing?.RatingPrivate == true) return null;
        return LatestWon(medals);
    }

    /// <summary>The server stores the choice, so the page may offer one.</summary>
    public static bool CanChoose(EloSnapshot? standing) => standing?.ProfileCover != null;

    /// <summary>Every painting there is: the ones won first, the latest in front.</summary>
    public static IReadOnlyList<WarCover> All(EloSnapshot? standing)
    {
        var won = (standing?.ProfileCoversWon ?? new List<string>()).Where(id => AchievementArt.Of(id) != null)
            .Distinct(StringComparer.Ordinal).ToList();
        string? shown = Painted(standing?.ProfileCoverShown);
        return won.Concat(AchievementArt.Ids.Where(id => !won.Contains(id)))
            .Select(id => new WarCover(id, won.Contains(id), id == shown)).ToList();
    }

    /// <summary>The last war medal among the ones the medals page already has.</summary>
    public static string? LatestWon(AchievementsResponse? medals)
        => medals == null || medals.IsHidden ? null
            : (medals.Groups ?? new List<AchievementGroup>()).SelectMany(g => g.Items)
                .Where(i => !string.IsNullOrEmpty(i.EarnedAt) && AchievementArt.Of(i.Id) != null)
                .OrderByDescending(i => i.EarnedAt, StringComparer.Ordinal)
                .Select(i => i.Id).FirstOrDefault();

    private static string? Painted(string? id) => AchievementArt.Of(id) != null ? id : null;
}
