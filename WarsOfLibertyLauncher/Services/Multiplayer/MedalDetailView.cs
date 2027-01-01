using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>How far a medal not won yet is.</summary>
public sealed record MedalBar(string Has, string Left, double Share);

/// <summary>One rank of a medal by ranks.</summary>
/// <param name="When">The day it was won, or that it was not.</param>
public sealed record MedalRank(string Name, string When, bool Won);

/// <summary>What the medal in big (design 169) says, from top to bottom. What does not apply is null.</summary>
/// <param name="Kind">"Bronze medal · First steps".</param>
/// <param name="WonOn">"Earned on Mar 4, 2026".</param>
/// <param name="WonIn">"Against Lautaro, on Texas", or null when the match says neither.</param>
/// <param name="MatchId">The match it was won in, when the server says which.</param>
/// <param name="Recording">What <see cref="MedalRecording.NoteKey"/> says, on a medal of the player's own still to win.</param>
/// <param name="Painting">"«Title» · Painter, year", of a war with a painting.</param>
public sealed record MedalDetail(
    string Id, string Kind, MedalTile Tile, string Metal, MedalBar? Bar, IReadOnlyList<MedalRank> Ranks,
    string? WonOn, string? WonIn, string? MatchId, string? Recording, string? Painting);

/// <summary>Which rows the medal in big has and what they say, and which medal the arrows lead to.</summary>
public static class MedalDetailView
{
    /// <param name="them">Whether it is another player's medal.</param>
    public static MedalDetail Of(AchievementItem item, AchievementGroup group, string list, bool them)
    {
        var tile = AchievementsView.Tile(item, group.Enamel, list);
        string metal = Strings.Get(item.Metal switch
        {
            "p" => "AchvMetalPlatinum", "g" => "AchvMetalGold", "s" => "AchvMetalSilver", _ => "AchvMetalBronze",
        });
        bool byRanks = item.Tiers is { Count: > 0 };
        bool won = !byRanks && !string.IsNullOrEmpty(item.EarnedAt);
        var match = won ? item.Match : null;
        return new MedalDetail(item.Id, $"{metal} · {AchievementsView.GroupTitle(group)}", tile, item.Metal,
            tile.State == MedalTileState.Progress ? BarOf(item, them) : null,
            byRanks ? RanksOf(item.Tiers!) : Array.Empty<MedalRank>(),
            won ? Strings.Format("MedalEarnedOn", ShortDate.Parse(item.EarnedAt) is { } at ? ShortDate.WithYear(at) : "") : null,
            match == null ? null : WonIn(match),
            string.IsNullOrWhiteSpace(match?.Id) ? null : match!.Id,
            won || byRanks || them ? null : MedalRecording.NoteKey(item.Id),
            AchievementArt.CreditOf(item.Id));
    }

    /// <summary>A rating is the highest one reached, and not a count of matches.</summary>
    private static MedalBar BarOf(AchievementItem item, bool them)
    {
        int goal = item.Goal ?? 0, value = item.Value ?? 0, left = Math.Max(0, goal - value);
        string who = them ? "Them" : "";
        return new MedalBar(
            item.Ladder != null ? Strings.Format("MedalHighest", value) : Strings.Format("MedalHas" + who, value, goal),
            left == 1 ? Strings.Get("MedalLeftOne" + who) : Strings.Format("MedalLeft" + who, left),
            goal > 0 ? Math.Clamp(value / (double)goal, 0, 1) : 0);
    }

    private static IReadOnlyList<MedalRank> RanksOf(IReadOnlyList<AchievementTier> tiers)
        => tiers.OrderBy(t => t.Tier).Select(t => new MedalRank(
            AchievementsView.AgeOfTier(t.Tier) is { } age ? AchievementsView.AgeName(age) : t.Key,
            ShortDate.Parse(t.EarnedAt) is { } at ? ShortDate.WithYear(at) : Strings.Get("AchvLocked"),
            !string.IsNullOrEmpty(t.EarnedAt))).ToList();

    /// <summary>"Against Lautaro, on Texas"; "With Valkiria, against Kaiser and Tordo, on Texas". A match that
    /// says less is said with what there is.</summary>
    internal static string? WonIn(MedalMatch match)
    {
        string with = Names(match.With), against = Names(match.Against), map = LocalMatchView.PrettyMap(match.Map);
        string? who = against.Length == 0 ? null
            : with.Length == 0 ? Strings.Format("MedalAgainst", against)
            : Strings.Format("MedalWithAgainst", with, against);
        if (map.Length == 0) return who;
        return who == null ? Strings.Format("MedalOnMap", map) : Strings.Format("MedalWhoOnMap", who, map);
    }

    private static string Names(IReadOnlyList<string>? names)
    {
        var known = (names ?? Array.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        return known.Count < 2 ? known.FirstOrDefault() ?? ""
            : Strings.Format("MedalListLast", string.Join(", ", known.SkipLast(1)), known[^1]);
    }

    /// <summary>The medal the arrows lead to, in the order of the page and round its ends.</summary>
    /// <param name="paintings">Whether only the ones with a painting count: the arrows of the painting.</param>
    public static string Step(IReadOnlyList<string> shown, string from, int by, bool paintings)
    {
        var ids = paintings ? shown.Where(id => AchievementArt.Of(id) != null).ToList() : shown;
        int at = -1;
        for (int i = 0; i < ids.Count; i++) if (ids[i] == from) at = i;
        return at < 0 ? from : ids[((at + by) % ids.Count + ids.Count) % ids.Count];
    }
}
