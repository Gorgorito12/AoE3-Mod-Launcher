using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>Why a month of the calendar can or cannot be opened.</summary>
public enum HighlightMonthState
{
    /// <summary>It has rated matches.</summary>
    Open,

    /// <summary>This month: always open, also on its first day with nothing played yet.</summary>
    Current,

    /// <summary>Nobody played a rated match in it.</summary>
    Empty,

    /// <summary>It has not begun.</summary>
    Future,
}

/// <summary>One of the twelve cells of the calendar.</summary>
public sealed record HighlightMonthCell(string Month, HighlightMonthState State, int Matches, bool Shown)
{
    public bool CanOpen => State is HighlightMonthState.Open or HighlightMonthState.Current;
}

/// <summary>
/// The months Ranking › Highlights can show (design 160): every one with a rated match, and this
/// one. The server lists them (<c>months</c>); this only orders them, says which is before and
/// after another, and fills the calendar of a year.
///
/// <para><b>The server's "this month" is the only clock.</b> A month begins on the 1st at 06:00 UTC
/// over there, so asking the player's own calendar would offer a month the server does not have
/// yet, or hide one it does.</para>
/// </summary>
public sealed class HighlightMonths
{
    private readonly SortedDictionary<string, int> _matches;

    private HighlightMonths(string current, SortedDictionary<string, int> matches)
    {
        Current = current;
        _matches = matches;
    }

    /// <summary>This month, <c>yyyy-MM</c>.</summary>
    public string Current { get; }

    /// <summary>The first month with something in it.</summary>
    public string First => _matches.Keys.First();

    /// <summary>
    /// Null when the answer carries no <c>months</c>: an older server, which can only be asked for
    /// this month and the last one, so the page keeps its two buttons.
    /// </summary>
    public static HighlightMonths? From(MonthlyHighlights? answer)
    {
        if (answer?.Months == null || !IsMonth(answer.Current?.Month)) return null;
        var current = answer.Current!.Month;
        var matches = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var m in answer.Months)
            if (IsMonth(m.Month) && m.TotalRated > 0 && string.CompareOrdinal(m.Month, current) <= 0)
                matches[m.Month] = m.TotalRated;
        matches.TryAdd(current, answer.Current.TotalRated);
        return new HighlightMonths(current, matches);
    }

    public bool CanOpen(string month) => _matches.ContainsKey(month);

    /// <summary>The nearest month before this one that can be opened; an empty month is skipped.</summary>
    public string? Before(string month)
        => _matches.Keys.LastOrDefault(m => string.CompareOrdinal(m, month) < 0);

    public string? After(string month)
        => _matches.Keys.FirstOrDefault(m => string.CompareOrdinal(m, month) > 0);

    public int FirstYear => YearOf(First);

    public int LastYear => YearOf(Current);

    /// <summary>The year arrows are there only once there is another year to go to.</summary>
    public bool HasYears => FirstYear < LastYear;

    public IReadOnlyList<HighlightMonthCell> Year(int year, string shown)
    {
        var cells = new List<HighlightMonthCell>(12);
        for (var m = 1; m <= 12; m++)
        {
            var key = string.Create(CultureInfo.InvariantCulture, $"{year:0000}-{m:00}");
            var state = key == Current ? HighlightMonthState.Current
                : string.CompareOrdinal(key, Current) > 0 ? HighlightMonthState.Future
                : _matches.ContainsKey(key) ? HighlightMonthState.Open
                : HighlightMonthState.Empty;
            cells.Add(new HighlightMonthCell(key, state, _matches.GetValueOrDefault(key), key == shown));
        }
        return cells;
    }

    public static int YearOf(string month) => int.Parse(month.AsSpan(0, 4), CultureInfo.InvariantCulture);

    private static bool IsMonth(string? month)
        => DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
}
