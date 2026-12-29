using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Which medals a match counts for when it was not recorded (design 159).
///
/// <para>Without the recording the server knows that a match of the room was played, by whom and for how
/// long, but not who won, the civilization or the map. Only the medals that ask for nothing else count
/// then: its kinds <c>played</c>, <c>distinct_days_played</c>, <c>day_played</c>,
/// <c>distinct_months_played</c>, <c>same_opponent_played</c>, <c>distinct_opponents</c> and <c>host</c>
/// (<c>src/achievements/catalog.ts</c>). A new medal of one of those kinds is added here too.</para>
/// </summary>
public static class MedalRecording
{
    private static readonly HashSet<string> Without = new()
    {
        "baptism_of_fire", "veteran", "field_marshal", "steadfast", "marathon", "year_of_service",
        "old_acquaintances", "diplomat", "cosmopolitan", "host", "mod_first", "mod_regular", "mod_soul",
    };

    /// <summary>The medals about other medals: a recording has nothing to do with them.</summary>
    private static readonly HashSet<string> AboutMedals = new() { "living_legend", "historian", "polymath", "mod_complete" };

    /// <summary>What a medal's tooltip says about the recording, or null.</summary>
    public static string? NoteKey(string id)
        => AboutMedals.Contains(id) ? null : Without.Contains(id) ? "AchvNoRecordingNeeded" : "AchvRecordingNeeded";

    /// <summary>How many medals of this list need the match recorded, and how many do without. Medals, as in
    /// the total: "Promotion" is five.</summary>
    public static (int Needed, int Free) Count(AchievementsResponse r)
    {
        int Of(string key) => (r.Groups ?? new List<AchievementGroup>()).SelectMany(g => g.Items)
            .Where(i => NoteKey(i.Id) == key).Sum(i => i.Tiers is { Count: > 0 } tiers ? tiers.Count : 1);
        return (Of("AchvRecordingNeeded"), Of("AchvNoRecordingNeeded"));
    }

    /// <summary>The medals of this game that count without a recording, in the page's order.</summary>
    public static IReadOnlyList<string> NamesWithout(AchievementsResponse r)
        => (r.Groups ?? new List<AchievementGroup>()).SelectMany(g => g.Items)
            .Where(i => Without.Contains(i.Id))
            .Select(i => AchievementsView.NameOf(i.Id, i.Name)).ToList();
}
