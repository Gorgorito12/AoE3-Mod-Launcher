using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What the results of a civilization allow to be said about it.</summary>
internal enum CivTier
{
    /// <summary>Under <see cref="CivBoardView.MinDecidedToJudge"/> decided matches: nothing can be said.</summary>
    Few,

    /// <summary>It loses more than luck explains.</summary>
    Down,

    /// <summary>Its results are compatible with winning one in two.</summary>
    Mid,

    /// <summary>It wins more than luck explains.</summary>
    Up,
}

/// <summary>The column the list of civilizations is ordered by.</summary>
internal enum CivSort { Played, Name, Percent, Length }

/// <summary>One civilization of the balance, every version asked for together.</summary>
/// <param name="Civ">The name the server sent, for its flag and its deck.</param>
/// <param name="Label">The name a player reads. It is what makes two rows the same civilization.</param>
/// <param name="AverageSeconds">Mean length of its matches, or null when no row carried one.</param>
internal sealed record CivBoardRow(string Civ, string Label, int Played, int Wins, int Losses, double? AverageSeconds)
{
    internal int Decided => Wins + Losses;

    /// <summary>Its win rate over decided matches, whatever the sample; null when none was decided.</summary>
    internal int? Percent => CivBoardView.PercentOf(Wins, Losses);

    /// <summary>Whether there is enough behind the percentage to print it.</summary>
    internal bool ShowsPercent => Decided >= CivStatsView.MinDecidedForPercent;

    internal (double Low, double High) Range => CivBoardView.Interval(Wins, Losses);

    internal CivTier Tier => CivBoardView.TierOf(Wins, Losses);

    internal int? Minutes => AverageSeconds is double s && s > 0 ? Math.Max(1, (int)Math.Round(s / 60)) : null;
}

/// <summary>
/// The balance of the civilizations (Statistics, design 144).
///
/// <para>The table it replaces printed a percentage from five matches up and coloured it from 50:
/// a civilization at 60 % over ten matches read as strong, when a coin does that one time in
/// three. Here a civilization only leaves "no clear difference" when the interval around its win
/// rate (Wilson, 90 %) leaves 50 % out, with ten decided matches at least.</para>
///
/// <para>The server sends one row per civilization AND per version of the mod, and the table drew
/// them as they came: the same civilization appeared two or three times after an update. Rows are
/// added up here by the name a player reads.</para>
/// </summary>
internal static class CivBoardView
{
    /// <summary>Decided matches before a civilization is judged at all.</summary>
    internal const int MinDecidedToJudge = 10;

    /// <summary>The 90 % quantile: nine times in ten the real rate is inside the interval.</summary>
    private const double Z = 1.645;

    /// <summary>The scale of every range bar: from 20 % to 80 %, with 50 % in the middle.</summary>
    internal const double ScaleFrom = 20, ScaleTo = 80;

    /// <summary>
    /// One row per civilization, most played first.
    /// </summary>
    /// <param name="label">The name a player reads for the server's name.</param>
    /// <param name="version">Only this version of the mod (its fingerprint), or null for all.</param>
    internal static IReadOnlyList<CivBoardRow> Rows(
        IEnumerable<CivStatEntry>? entries, Func<string, string> label, string? version = null)
    {
        var order = new List<string>();
        var sums = new Dictionary<string, (string Civ, string Label, int Played, int Wins, int Losses, double Seconds, int Timed)>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries ?? Enumerable.Empty<CivStatEntry>())
        {
            if (e == null || string.IsNullOrWhiteSpace(e.Civ)) continue;
            if (version != null && !SameVersion(e.ModVersion, version)) continue;
            string name = label(e.Civ);
            if (string.IsNullOrWhiteSpace(name)) name = e.Civ;
            if (!sums.TryGetValue(name, out var s))
            {
                s = (e.Civ, name, 0, 0, 0, 0, 0);
                order.Add(name);
            }
            bool timed = e.AvgSeconds is > 0 && e.Played > 0;
            sums[name] = (s.Civ, s.Label, s.Played + e.Played, s.Wins + e.Wins, s.Losses + e.Losses,
                s.Seconds + (timed ? e.AvgSeconds!.Value * (double)e.Played : 0), s.Timed + (timed ? e.Played : 0));
        }

        return order
            .Select(n => sums[n])
            .Select(s => new CivBoardRow(s.Civ, s.Label, s.Played, s.Wins, s.Losses, s.Timed > 0 ? s.Seconds / s.Timed : null))
            .OrderByDescending(r => r.Played)
            .ThenBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    internal static bool SameVersion(string? a, string? b)
        => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether "only yours" is worth offering: this installation's version is known, somebody
    /// played with it, and somebody played with another one. Otherwise both sides of the switch
    /// show the same page or an empty one.
    /// </summary>
    internal static bool HasOwnAndOthers(IEnumerable<CivStatEntry>? entries, string? installed)
    {
        if (string.IsNullOrWhiteSpace(installed) || entries == null) return false;
        bool own = false, others = false;
        foreach (var e in entries)
        {
            if (e == null || e.Played <= 0) continue;
            if (SameVersion(e.ModVersion, installed)) own = true; else others = true;
            if (own && others) return true;
        }
        return false;
    }

    /// <summary>
    /// The matches of the rows: everybody who played is one row's match, and a 1v1 seats two.
    /// Only for the 1v1 ladder: a team match seats four or six and the rows do not say which.
    /// </summary>
    internal static int SoloMatches(IEnumerable<CivBoardRow> rows) => (rows.Sum(r => r.Played) + 1) / 2;

    internal static int? PercentOf(int wins, int losses)
        => wins + losses > 0
            ? (int)Math.Round(wins * 100.0 / (wins + losses), MidpointRounding.AwayFromZero)
            : null;

    /// <summary>The Wilson interval of a win rate, in percent. With nothing decided, everything is possible.</summary>
    internal static (double Low, double High) Interval(int wins, int losses)
    {
        double n = wins + losses;
        if (n <= 0) return (0, 100);
        double p = wins / n;
        double d = 1 + Z * Z / n;
        double middle = (p + Z * Z / (2 * n)) / d;
        double half = Z * Math.Sqrt(p * (1 - p) / n + Z * Z / (4 * n * n)) / d;
        return (100 * (middle - half), 100 * (middle + half));
    }

    internal static CivTier TierOf(int wins, int losses)
    {
        if (wins + losses < MinDecidedToJudge) return CivTier.Few;
        var (low, high) = Interval(wins, losses);
        return low > 50 ? CivTier.Up : high < 50 ? CivTier.Down : CivTier.Mid;
    }

    /// <summary>Where a percentage falls on the bar, from 0 to 1.</summary>
    internal static double OnScale(double percent)
        => Math.Clamp((percent - ScaleFrom) / (ScaleTo - ScaleFrom), 0, 1);

    /// <summary>One lane of the board: best first, and among equals the most played. The lane of
    /// those with few matches goes by matches, because their percentages mean nothing.</summary>
    internal static IReadOnlyList<CivBoardRow> Lane(IEnumerable<CivBoardRow> rows, CivTier tier)
    {
        var lane = rows.Where(r => r.Tier == tier);
        return tier == CivTier.Few
            ? lane.ToList()
            : lane.OrderByDescending(r => r.Percent ?? 0).ThenByDescending(r => r.Played).ToList();
    }

    /// <summary>The list in the order asked for. A civilization with no percentage or no length
    /// goes last whichever way the column runs: it is not the lowest, it is unknown.</summary>
    internal static IReadOnlyList<CivBoardRow> Sorted(IEnumerable<CivBoardRow> rows, CivSort by, bool descending)
    {
        if (by == CivSort.Name)
        {
            return descending
                ? rows.OrderByDescending(r => r.Label, StringComparer.CurrentCultureIgnoreCase).ToList()
                : rows.OrderBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        double? Value(CivBoardRow r) => by switch
        {
            CivSort.Percent => r.ShowsPercent ? r.Percent : null,
            CivSort.Length => r.AverageSeconds,
            _ => r.Played,
        };
        var known = rows.OrderBy(r => Value(r) == null);
        var ordered = descending ? known.ThenByDescending(r => Value(r) ?? 0) : known.ThenBy(r => Value(r) ?? 0);
        return ordered.ThenByDescending(r => r.Played).ToList();
    }

    /// <summary>The mean length of every match behind the rows, in minutes.</summary>
    internal static int? AverageMinutes(IEnumerable<CivBoardRow> rows)
    {
        double seconds = 0;
        int played = 0;
        foreach (var r in rows)
        {
            if (r.AverageSeconds is not double s || r.Played <= 0) continue;
            seconds += s * r.Played;
            played += r.Played;
        }
        return played > 0 ? Math.Max(1, (int)Math.Round(seconds / played / 60)) : null;
    }
}
