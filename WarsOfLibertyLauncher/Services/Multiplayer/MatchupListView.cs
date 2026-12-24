using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>One pairing as the Statistics page shows it, every version of the mod together.</summary>
/// <param name="CivA">The civilization the record belongs to.</param>
internal sealed record MatchupLine(string CivA, string CivB, int Played, int WinsA, int LossesA);

/// <summary>
/// The pairs the server sends, up to 600: one per pair AND per version of the mod. Here they become one
/// line per pair, for <see cref="CivMatrixView"/>.
/// </summary>
internal static class MatchupListView
{
    /// <summary>
    /// One line per pair of civilizations, every version summed, most played first and, among
    /// equals, in the order the server sent them. A pair that arrives reversed (B against A) is
    /// folded into the first spelling with its record turned round — unless <paramref name="sameSide"/>,
    /// the allies, where the record is the PAIR's and reads the same either way.
    /// </summary>
    internal static IReadOnlyList<MatchupLine> Merge(IEnumerable<MatchupEntry>? rows, bool sameSide = false)
    {
        var lines = new List<(string A, string B, int Played, int Wins, int Losses)>();
        // One name written two ways is one civilization, as it is where the pairs are looked up.
        var index = new Dictionary<(string, string), int>(CivMatrixView.PairComparer.Instance);
        foreach (var row in rows ?? Enumerable.Empty<MatchupEntry>())
        {
            if (row == null || string.IsNullOrWhiteSpace(row.CivA) || string.IsNullOrWhiteSpace(row.CivB)) continue;
            if (index.TryGetValue((row.CivA, row.CivB), out var i))
            {
                var l = lines[i];
                lines[i] = (l.A, l.B, l.Played + row.Played, l.Wins + row.WinsA, l.Losses + row.LossesA);
            }
            else if (index.TryGetValue((row.CivB, row.CivA), out var j))
            {
                var l = lines[j];
                lines[j] = sameSide
                    ? (l.A, l.B, l.Played + row.Played, l.Wins + row.WinsA, l.Losses + row.LossesA)
                    : (l.A, l.B, l.Played + row.Played, l.Wins + row.LossesA, l.Losses + row.WinsA);
            }
            else
            {
                index[(row.CivA, row.CivB)] = lines.Count;
                lines.Add((row.CivA, row.CivB, row.Played, row.WinsA, row.LossesA));
            }
        }

        return lines
            .Select((l, order) => (Line: new MatchupLine(l.A, l.B, l.Played, l.Wins, l.Losses), Order: order))
            .OrderByDescending(x => x.Line.Played)
            .ThenBy(x => x.Order)
            .Select(x => x.Line)
            .ToList();
    }
}
