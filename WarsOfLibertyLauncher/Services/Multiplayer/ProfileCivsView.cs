using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

public enum CivOrder
{
    Played,
    Record,
    Percent,
}

/// <summary>
/// The two tables of the Civilizations section (design 140): the ones a player uses, and the same
/// matches seen from the other side of the table.
/// </summary>
public static class ProfileCivsView
{
    public static IReadOnlyList<CivStatRow> Mine(IReadOnlyList<MatchHistoryRow>? rows, CivOrder order)
        => Sorted(CivStatsView.Rows(rows), order);

    /// <summary>The player's record AGAINST each civilization. A match with the same one twice on the other
    /// side counts once: it was one match.</summary>
    public static IReadOnlyList<CivStatRow> Against(IReadOnlyList<MatchHistoryRow>? rows, string? meId, CivOrder order)
    {
        var seen = new List<MatchHistoryRow>();
        foreach (var row in rows ?? Array.Empty<MatchHistoryRow>())
        {
            foreach (var civ in ProfileHistoryView.RivalsOf(row, meId).Select(p => p.Civ?.Trim())
                         .Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                seen.Add(new MatchHistoryRow { Civ = civ, Result = row.Result });
            }
        }
        return Sorted(CivStatsView.Rows(seen), order);
    }

    private static IReadOnlyList<CivStatRow> Sorted(IReadOnlyList<CivStatRow> rows, CivOrder order) => (order switch
    {
        CivOrder.Record => rows.OrderByDescending(r => r.Wins).ThenByDescending(r => r.Played),
        // A percentage nobody printed goes under every one that was.
        CivOrder.Percent => rows.OrderByDescending(r => CivStatsView.WinPercent(r) ?? -1).ThenByDescending(r => r.Played),
        _ => rows.OrderByDescending(r => r.Played),
    }).ThenBy(r => r.Civ, StringComparer.CurrentCultureIgnoreCase).ToList();
}
