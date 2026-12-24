using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>The rooms list's filters (design 150), in the order they are drawn.</summary>
public enum RoomFilter
{
    All,
    Ranked,
    Casual,
    Teams,
    Friends,
}

/// <summary>
/// Which rooms a filter keeps, and how many each one would keep: the figure beside its name, counted
/// over the whole list and never over a search. Pure.
/// </summary>
public static class RoomFilterRule
{
    /// <param name="friendInside">Whether a friend of the viewer's, or the viewer, is in the room.</param>
    public static bool Keeps(RoomFilter filter, LobbySummary room, Func<LobbySummary, bool> friendInside) => filter switch
    {
        RoomFilter.Ranked => room.Competitive,
        RoomFilter.Casual => !room.Competitive,
        RoomFilter.Teams => room.MaxPlayers - Math.Max(0, room.SpectatorSlots) > 2,
        RoomFilter.Friends => friendInside(room),
        _ => true,
    };

    public static IReadOnlyDictionary<RoomFilter, int> Counts(IReadOnlyList<LobbySummary> rooms, Func<LobbySummary, bool> friendInside)
        => Enum.GetValues<RoomFilter>().ToDictionary(f => f, f => rooms.Count(r => Keeps(f, r, friendInside)));

    /// <summary>The filters on offer: "With friends" only where the server keeps friends.</summary>
    public static IReadOnlyList<RoomFilter> Offered(bool friends)
        => Enum.GetValues<RoomFilter>().Where(f => friends || f != RoomFilter.Friends).ToList();

    /// <summary>The caption, a <c>Strings</c> key.</summary>
    public static string LabelKey(RoomFilter filter) => filter switch
    {
        RoomFilter.Ranked => "RmFilterRanked",
        RoomFilter.Casual => "RmFilterCasual",
        RoomFilter.Teams => "RmFilterTeams",
        RoomFilter.Friends => "RmFilterFriends",
        _ => "RmFilterAll",
    };
}
