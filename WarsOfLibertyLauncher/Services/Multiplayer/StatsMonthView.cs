using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>One map of the month, its pack apart from its name.</summary>
/// <param name="Stored">As the matches have it, which is what the server looks for. Of two spellings, the
/// one with more matches.</param>
internal sealed record MonthMap(string Name, string? Pack, int Matches, string? Stored = null);

/// <summary>The head of the Statistics page and its maps: the last thirty days, as figures.</summary>
internal static class StatsMonthView
{
    /// <summary>The pack nearly every rated match is played on. Its maps carry no chip.</summary>
    internal const string UsualPack = "ESOC";

    /// <summary>Under so many matches in the window "a day" would round to nothing, and the page
    /// counts by week.</summary>
    internal const int MinMatchesForDays = 45;

    /// <summary>
    /// The matches of each day of the window, oldest first. The server leaves out a day with
    /// nothing in it, so the days are walked and not the rows.
    /// </summary>
    internal static IReadOnlyList<(DateTime Day, int Matches)> Days(IEnumerable<DayCount>? perDay, int windowDays, DateTime todayUtc)
    {
        var byDay = (perDay ?? Enumerable.Empty<DayCount>())
            .Where(d => d != null && !string.IsNullOrEmpty(d.Day))
            .GroupBy(d => d.Day, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(d => d.Matches), StringComparer.Ordinal);
        var first = todayUtc.Date.AddDays(1 - windowDays);
        return Enumerable.Range(0, Math.Max(0, windowDays))
            .Select(i => first.AddDays(i))
            .Select(day => (day, byDay.TryGetValue(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out var n) ? n : 0))
            .ToList();
    }

    /// <summary>How many hours until the best window opens; 0 while it is open.</summary>
    internal static int HoursUntil(int peakStart, int hourNow)
        => (hourNow - peakStart + 24) % 24 < CommunityStatsView.PeakWindowHours ? 0 : (peakStart - hourNow + 24) % 24;

    /// <summary>Whether an hour of the day is inside the best window, which can cross midnight.</summary>
    internal static bool InPeak(int peakStart, int hour) => (hour - peakStart + 24) % 24 < CommunityStatsView.PeakWindowHours;

    /// <summary>The maps, most played first; two spellings of one map are one row.</summary>
    internal static IReadOnlyList<MonthMap> Maps(IEnumerable<MapCount>? maps)
        => (maps ?? Enumerable.Empty<MapCount>())
            .Where(m => m != null && m.Matches > 0 && !string.IsNullOrWhiteSpace(m.Map))
            .Select(m => (Label: LocalMatchView.MapLabel(m.Map), m.Matches, m.Map))
            .GroupBy(m => (m.Label.Name.ToUpperInvariant(), (m.Label.Pack ?? "").ToUpperInvariant()))
            .Select(g => new MonthMap(g.First().Label.Name, g.First().Label.Pack, g.Sum(m => m.Matches), g.MaxBy(m => m.Matches).Map))
            .OrderByDescending(m => m.Matches)
            .ToList();

    /// <summary>
    /// Out of ten matches with a map, how many were on the usual pack: 10 only when all of them
    /// were, and null when it is none or too few to say "one in ten".
    /// </summary>
    internal static int? UsualTenths(IReadOnlyList<MonthMap> maps)
    {
        int all = maps.Sum(m => m.Matches);
        int usual = maps.Where(m => string.Equals(m.Pack, UsualPack, StringComparison.OrdinalIgnoreCase)).Sum(m => m.Matches);
        if (all == 0 || usual == 0) return null;
        if (usual == all) return 10;
        int tenths = (int)Math.Round(usual * 10.0 / all, MidpointRounding.AwayFromZero);
        return tenths == 0 ? null : Math.Min(9, tenths);
    }
}
