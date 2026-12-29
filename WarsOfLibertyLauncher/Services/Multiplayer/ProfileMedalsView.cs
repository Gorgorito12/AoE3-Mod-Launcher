using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

public enum MedalFilter
{
    All,
    Won,
    ToWin,
}

/// <summary>What a player holds in one game: a chip over the medals.</summary>
/// <param name="Total">0 while the server has not said how many the game has.</param>
public sealed record MedalGame(string Mod, int Earned, int Total)
{
    public bool Is(string? mod) => string.Equals(Mod, mod, StringComparison.OrdinalIgnoreCase);
}

/// <summary>What the profile shows of a player's medals (designs 140, 157 and 169): which list they open on
/// and the chips of the lists, the best three, the count of each metal, and the two halves of the list.</summary>
public static class ProfileMedalsView
{
    /// <summary>
    /// The list that adds up the matches of every mod (design 169), as the server names it. It is not a mod:
    /// it is looked up nowhere else, and nobody ever reads it (<see cref="AchievementsView.ListName"/>).
    /// </summary>
    public const string General = "*";

    public static bool IsGeneral(string? list) => list == General;

    /// <summary>The most chips in a row, and in the narrow window. The general one is one of them.</summary>
    public const int MostChips = 4, MostChipsNarrow = 3;

    /// <summary>The lists with a chip: the general one, then the games, the most medals first. A tie keeps the
    /// server's order, which is the most played first. A game this launcher does not know has none and counts
    /// nowhere.</summary>
    public static IReadOnlyList<MedalGame> Games(IEnumerable<AchievementModCount>? mods, Func<string, bool> known)
        => (mods ?? Enumerable.Empty<AchievementModCount>()).Where(m => IsGeneral(m.Mod) || known(m.Mod))
            .DistinctBy(m => m.Mod, StringComparer.OrdinalIgnoreCase)
            .Select(m => new MedalGame(m.Mod, m.Earned, m.Total))
            .OrderByDescending(g => IsGeneral(g.Mod)).ThenByDescending(g => g.Earned).ToList();

    /// <summary>
    /// The list somebody's medals open on: the general one. A server without it leaves the game THEY hold the
    /// most in: it was the viewer's Library once, and with The Asian Dynasties there everybody seemed to have
    /// none. That one is left for who has no medal.
    /// </summary>
    public static string OpeningGame(IReadOnlyList<MedalGame> games, string library)
        => games.FirstOrDefault(g => IsGeneral(g.Mod) || g.Earned > 0)?.Mod ?? library;

    /// <summary>
    /// The chips on screen and the games left for the menu. The one being read is always on screen: a game
    /// with no chip of its own gets one while it is read, and one that did not fit takes the last place. The
    /// general one is the first, so it is never the one that gives way.
    /// </summary>
    public static (IReadOnlyList<MedalGame> Shown, IReadOnlyList<MedalGame> Left) Chips(
        IReadOnlyList<MedalGame> games, MedalGame? reading, bool narrow)
    {
        var all = games.ToList();
        if (reading != null && !all.Any(g => g.Is(reading.Mod))) all.Add(reading);
        var shown = ProfileCoverView.Folded(all, g => g.Is(reading?.Mod), narrow ? MostChipsNarrow : MostChips, open: false);
        return (shown, all.Except(shown).ToList());
    }

    /// <summary>The number beside the tab's name: every medal of every list with a chip.</summary>
    public static int Held(IEnumerable<MedalGame> games) => games.Sum(g => g.Earned);

    private static readonly string[] BestFirst = { "p", "g", "s", "b" };

    /// <summary>When a medal was won: its own date, or the last step of one that has steps.</summary>
    public static string? WonAt(AchievementItem item)
        => item.Tiers is { Count: > 0 } tiers
            ? tiers.Select(t => t.EarnedAt).Where(d => !string.IsNullOrEmpty(d)).Max(StringComparer.Ordinal)
            : string.IsNullOrEmpty(item.EarnedAt) ? null : item.EarnedAt;

    /// <summary>
    /// The latest platinum, the latest gold and the latest silver one. With fewer metals than that, the
    /// places left go to the next best, so three medals won are three medals shown.
    /// </summary>
    public static IReadOnlyList<(AchievementItem Item, int Enamel)> Best(AchievementsResponse? r)
    {
        var won = (r?.Groups ?? new List<AchievementGroup>())
            .SelectMany(g => g.Items.Select(i => (Item: i, g.Enamel)))
            .Where(x => WonAt(x.Item) != null)
            .OrderBy(x => Rank(x.Item.Metal)).ThenByDescending(x => WonAt(x.Item), StringComparer.Ordinal)
            .ToList();
        var best = won.GroupBy(x => x.Item.Metal).Where(g => g.Key != "b").Select(g => g.First()).Take(3).ToList();
        best.AddRange(won.Where(x => !best.Contains(x)).Take(3 - best.Count));
        return best.OrderBy(x => Rank(x.Item.Metal)).ToList();
    }

    /// <summary>Rows of medals that fill the tallest window the page opens at.</summary>
    internal const int RowsInView = 4;

    /// <summary>How many of the groups are drawn before the page is shown; the rest follow. All of them
    /// when the reader is further down, because a page that grows back under them would jump.</summary>
    public static int DrawnAtOnce(IReadOnlyList<int> groupSizes, int columns, bool fromTheTop)
    {
        if (!fromTheTop) return groupSizes.Count;
        int rows = 0;
        for (int i = 0; i < groupSizes.Count; i++)
        {
            rows += (groupSizes[i] + columns - 1) / Math.Max(1, columns);
            if (rows >= RowsInView) return i + 1;
        }
        return groupSizes.Count;
    }

    private static int Rank(string metal) => Array.IndexOf(BestFirst, metal) is >= 0 and var i ? i : BestFirst.Length;

    /// <summary>"Platinum 1/9, Gold 1/12…": only the metals the game has.</summary>
    public static IReadOnlyList<(string Metal, string Name, int Won, int Total)> Metals(AchievementsResponse r)
    {
        var items = (r.Groups ?? new List<AchievementGroup>()).SelectMany(g => g.Items).ToList();
        return BestFirst.Select(m => (m, items: items.Where(i => i.Metal == m).ToList())).Where(x => x.items.Count > 0)
            .Select(x => (x.m, Strings.Get(x.m switch
            {
                "p" => "AchvMetalPlatinumShort",
                "g" => "AchvMetalGoldShort",
                "s" => "AchvMetalSilverShort",
                _ => "AchvMetalBronzeShort",
            }), x.items.Count(i => WonAt(i) != null), x.items.Count)).ToList();
    }

    public static IReadOnlyList<AchievementItem> Keep(AchievementGroup group, MedalFilter filter)
        => filter == MedalFilter.All ? group.Items
            : group.Items.Where(i => WonAt(i) != null == (filter == MedalFilter.Won)).ToList();
}
