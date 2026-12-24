using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What one civilization did against (or beside) another, read from its own side.</summary>
/// <param name="Other">The other civilization, by the name a player reads.</param>
internal sealed record CivPairRow(string Other, int Played, int Wins, int Losses)
{
    internal int Decided => Wins + Losses;
    internal bool ShowsPercent => Decided >= CivStatsView.MinDecidedForPercent;
    internal int? Percent => CivBoardView.PercentOf(Wins, Losses);
}

/// <summary>
/// Who beats whom (Statistics, design 144): the pairs the server sends, looked up from either
/// side by the name a player reads.
///
/// <para>It replaces a list of up to 600 pairs. The page shows a table of the most played
/// civilizations, and each one's own card has the rest.</para>
/// </summary>
internal sealed class CivMatrixView
{
    /// <summary>Decided matches before a civilization earns a row in the table.</summary>
    internal const int MinDecidedOnAxis = 3;

    /// <summary>Fewer civilizations than this make no table: three flags crossed say less than a sentence.</summary>
    internal const int MinAxis = 4;

    private readonly Dictionary<(string, string), MatchupLine> _pairs = new(PairComparer.Instance);
    private readonly bool _sameSide;

    /// <summary>Whether there is any pair at all.</summary>
    internal bool IsEmpty => _pairs.Count == 0;

    /// <param name="sameSide">The pairs that played on the same team: the record is the pair's,
    /// and reads the same from both sides.</param>
    internal CivMatrixView(IEnumerable<MatchupEntry>? rows, Func<string, string> label, string? version = null, bool sameSide = false)
    {
        _sameSide = sameSide;
        string Name(string civ)
        {
            string name = label(civ);
            return string.IsNullOrWhiteSpace(name) ? civ : name;
        }

        // Named before they are merged: a pair whose civilization the server spells two ways
        // is one pair.
        var named = (rows ?? Enumerable.Empty<MatchupEntry>())
            .Where(r => r != null && !string.IsNullOrWhiteSpace(r.CivA) && !string.IsNullOrWhiteSpace(r.CivB))
            .Where(r => version == null || CivBoardView.SameVersion(r.ModVersion, version))
            .Select(r => new MatchupEntry
            {
                ModId = r.ModId, ModVersion = r.ModVersion, CivA = Name(r.CivA), CivB = Name(r.CivB),
                Played = r.Played, WinsA = r.WinsA, LossesA = r.LossesA,
            });
        foreach (var line in MatchupListView.Merge(named, sameSide)) _pairs[(line.CivA, line.CivB)] = line;
    }

    /// <summary>The pair from <paramref name="civ"/>'s side, or null when they never met.</summary>
    internal CivPairRow? Of(string civ, string other)
    {
        if (_pairs.TryGetValue((civ, other), out var straight))
            return new CivPairRow(other, straight.Played, straight.WinsA, straight.LossesA);
        if (_pairs.TryGetValue((other, civ), out var turned))
            return _sameSide
                ? new CivPairRow(other, turned.Played, turned.WinsA, turned.LossesA)
                : new CivPairRow(other, turned.Played, turned.LossesA, turned.WinsA);
        return null;
    }

    /// <summary>
    /// The civilizations of the table: the <paramref name="most"/> most played with something
    /// decided, from the one that wins most to the one that wins least.
    /// </summary>
    internal static IReadOnlyList<CivBoardRow> Axis(IEnumerable<CivBoardRow> rows, int most)
        => rows.Where(r => r.Decided >= MinDecidedOnAxis)
            .Take(Math.Max(0, most))
            .OrderByDescending(r => r.Percent ?? 0)
            .ThenByDescending(r => r.Played)
            .ToList();

    /// <summary>
    /// Everybody one civilization met: those with enough decided matches from the easiest to the
    /// hardest, and the rest by matches.
    /// </summary>
    internal (IReadOnlyList<CivPairRow> Known, IReadOnlyList<CivPairRow> Few) RivalsOf(string civ)
    {
        var all = _pairs.Values
            .Where(l => PairComparer.Same(l.CivA, civ) || PairComparer.Same(l.CivB, civ))
            .Where(l => !PairComparer.Same(l.CivA, l.CivB))
            .Select(l => Of(civ, PairComparer.Same(l.CivA, civ) ? l.CivB : l.CivA)!)
            .ToList();
        return (
            all.Where(r => r.ShowsPercent).OrderByDescending(r => r.Percent).ThenByDescending(r => r.Played).ToList(),
            all.Where(r => !r.ShowsPercent).OrderByDescending(r => r.Played)
                .ThenBy(r => r.Other, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    /// <summary>
    /// The colour of a cell: green from 53 %, red from 47 % down, stronger the further from even
    /// and full 35 points away. Grey between, and almost nothing under the sample.
    /// </summary>
    internal static (byte R, byte G, byte B, double Alpha) Tone(CivPairRow? cell)
    {
        if (cell == null || cell.Played <= 0) return (255, 255, 255, .018);
        if (!cell.ShowsPercent || cell.Percent is not int v) return (255, 255, 255, .045);
        double strength = .28 + .62 * Math.Min(1, Math.Abs(v - 50) / 35.0);
        if (v >= 53) return (62, 176, 112, strength);
        if (v <= 47) return (200, 74, 74, strength);
        return (140, 163, 192, .3);
    }

    /// <summary>Pairs keyed by names a player reads, whatever their capitals.</summary>
    internal sealed class PairComparer : IEqualityComparer<(string, string)>
    {
        internal static readonly PairComparer Instance = new();

        internal static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        public bool Equals((string, string) x, (string, string) y) => Same(x.Item1, y.Item1) && Same(x.Item2, y.Item2);

        public int GetHashCode((string, string) pair)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(pair.Item1),
                StringComparer.OrdinalIgnoreCase.GetHashCode(pair.Item2));
    }
}
