using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>One war of the picker: whether its painting is won, and whether it is the one up.</summary>
public sealed record WarCover(string Id, bool Won, bool Shown);

/// <summary>One mod of the picker, whose picture takes no medal.</summary>
/// <param name="Id">The mod's, without the prefix the server stores it with.</param>
public sealed record ModCover(string Id, string Name, bool Shown);

/// <summary>
/// The picture behind the name on a profile (designs 140 and 153): the painting of a war the player won, or
/// the picture of a mod. The server says which; an older one says nothing, and then it is the last war medal
/// won. A war this launcher has no painting for, or a mod it does not know, leaves the picture of Wars of
/// Liberty.
/// </summary>
public static class ProfileCoverView
{
    public const string Auto = "auto";

    /// <summary>How the server stores a mod: <c>mod:hundred-days</c>.</summary>
    public const string ModPrefix = "mod:";

    /// <summary>The war or the mod to draw, or null for the usual picture.</summary>
    /// <param name="own">The page is the viewer's own.</param>
    public static string? Shown(EloSnapshot? standing, AchievementsResponse? medals, bool own)
    {
        if (standing?.ProfileCoverSent == true) return Drawable(standing.ProfileCoverShown);
        // Private: the server withheld it on purpose, so nothing is guessed from anywhere else.
        if (!own && standing?.RatingPrivate == true) return null;
        return LatestWon(medals);
    }

    /// <summary>The mod a cover names, or null when it is a war's or none.</summary>
    public static string? ModOf(string? cover)
        => cover != null && cover.Length > ModPrefix.Length && cover.StartsWith(ModPrefix, StringComparison.Ordinal)
            ? cover[ModPrefix.Length..] : null;

    /// <summary>The server stores the choice, so the page may offer one.</summary>
    public static bool CanChoose(EloSnapshot? standing) => standing?.ProfileCover != null;

    /// <summary>The server takes the pictures of the mods too.</summary>
    public static bool CanChooseMods(EloSnapshot? standing) => CanChoose(standing) && standing!.ProfileCoverMods == true;

    /// <summary>Every painting there is: the ones won first, the latest in front.</summary>
    public static IReadOnlyList<WarCover> All(EloSnapshot? standing)
    {
        var won = (standing?.ProfileCoversWon ?? new List<string>()).Where(id => AchievementArt.Of(id) != null)
            .Distinct(StringComparer.Ordinal).ToList();
        string? shown = Drawable(standing?.ProfileCoverShown);
        return won.Concat(AchievementArt.Ids.Where(id => !won.Contains(id)))
            .Select(id => new WarCover(id, won.Contains(id), id == shown)).ToList();
    }

    /// <summary>The mods with a picture, in the order they came. The usual one is marked while no other cover
    /// is up: it is what everybody sees.</summary>
    /// <param name="usual">The mod whose picture stands where there is no cover.</param>
    public static IReadOnlyList<ModCover> Mods(EloSnapshot? standing, IEnumerable<(string Id, string Name)> mods, string usual)
    {
        var all = mods.ToList();
        string? shown = Drawable(standing?.ProfileCoverShown);
        string? mod = shown == null ? usual : ModOf(shown);
        // Chosen on another PC, and not in this one's catalog: what is drawn here is the usual picture.
        if (mod != null && all.All(m => m.Id != mod)) mod = usual;
        return all.Select(m => new ModCover(m.Id, ShortName(m.Id, m.Name), m.Id == mod)).ToList();
    }

    private static string ShortName(string id, string name)
        => Strings.TryGet("MpCoverName_" + ModPrefix + id, out var brief) ? brief : name;

    /// <summary>A row of <paramref name="room"/> while the rest is folded away. The one that is up never is: it
    /// takes the last place.</summary>
    public static IReadOnlyList<T> Folded<T>(IReadOnlyList<T> all, Func<T, bool> up, int room, bool open)
    {
        if (open || all.Count <= room) return all;
        var row = all.Take(room).ToList();
        if (!row.Any(up) && all.FirstOrDefault(up) is { } chosen) row[^1] = chosen;
        return row;
    }

    /// <summary>
    /// The part of a mod's picture to keep when it is cut to a strip, in shares of its size. They are the
    /// design's, for pictures whose subject is off centre; a mod that is not here is centred.
    /// </summary>
    public static (double X, double Y) FocusOf(string modId) => modId switch
    {
        "wol" => (.5, .36),
        "aoe3-tad" => (.5, .14),
        "hundred-days" => (.5, .66),
        "the-ottoman-empire" => (.5, .48),
        "fire-and-reform" => (.5, .38),
        "aoe3-unleashed" => (.5, .26),
        "the-ancient-age" => (.5, .32),
        "aoe1-hd-edition" => (.5, .26),
        _ => (.5, .5),
    };

    /// <summary>The last war medal among the ones the medals page already has.</summary>
    public static string? LatestWon(AchievementsResponse? medals)
        => medals == null || medals.IsHidden ? null
            : (medals.Groups ?? new List<AchievementGroup>()).SelectMany(g => g.Items)
                .Where(i => !string.IsNullOrEmpty(i.EarnedAt) && AchievementArt.Of(i.Id) != null)
                .OrderByDescending(i => i.EarnedAt, StringComparer.Ordinal)
                .Select(i => i.Id).FirstOrDefault();

    private static string? Drawable(string? cover) => ModOf(cover) != null || AchievementArt.Of(cover) != null ? cover : null;
}
