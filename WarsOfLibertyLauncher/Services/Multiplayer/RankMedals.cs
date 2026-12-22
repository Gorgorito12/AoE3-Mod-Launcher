using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The medals won by reaching a rank: same name, same picture and same ELO as the badge (the
/// maintainer's call, 2026-12-22; <see cref="Controls.Medal"/> draws the badge itself, no coin). One per rank a player can climb to: everybody starts at 1500, so
/// Colonial and Fortress are only reached by losing and have none.
///
/// <para>The ids are the ones the server has always stored, whatever they say, so a medal already
/// won stays won. "Grandmaster" (1900) is not here: it is a feat above the last rank.</para>
/// </summary>
public static class RankMedals
{
    private static readonly IReadOnlyDictionary<string, RankAge> Ranks = new Dictionary<string, RankAge>
    {
        ["elite"] = RankAge.Industrial,
        ["contender"] = RankAge.Imperial,
        ["legend"] = RankAge.Sovereign,
        ["old_guard"] = RankAge.Industrial,
        ["vanguard"] = RankAge.Imperial,
        ["high_command"] = RankAge.Sovereign,
    };

    public static IEnumerable<string> Ids => Ranks.Keys;

    /// <summary>The rank a medal is won for reaching, or null for every other medal.</summary>
    public static RankAge? RankOf(string? id) => id != null && Ranks.TryGetValue(id, out var age) ? age : null;

    /// <summary>Won in Teams: its badge is the one with two shields.</summary>
    public static bool IsTeam(string? id) => id is "old_guard" or "vanguard" or "high_command";

    /// <summary>The colours of a rank's tile: light, base, dark.</summary>
    public static string[]? EnamelOf(string? id) => RankOf(id) switch
    {
        RankAge.Industrial => new[] { "#FFA94D", "#B4560F", "#4A2004" },
        RankAge.Imperial => new[] { "#C58CFF", "#6A24B4", "#270A4A" },
        RankAge.Sovereign => new[] { "#FF7583", "#B0162B", "#45060F" },
        _ => null,
    };
}
