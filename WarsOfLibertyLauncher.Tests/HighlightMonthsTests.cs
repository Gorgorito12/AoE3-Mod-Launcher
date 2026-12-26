using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The months of Ranking › Highlights (design 160), with no window: which can be opened,
/// which is before and after another, and what the calendar of a year says.</summary>
public class HighlightMonthsTests
{
    private static MonthlyHighlights Answer(string current, int soFar, params (string Month, int Total)[] months) => new()
    {
        Current = new MonthHighlights { Month = current, TotalRated = soFar },
        Months = months.Select(m => new MonthTotal { Month = m.Month, TotalRated = m.Total }).ToList(),
    };

    /// <summary>THE ONE THAT MATTERS: a server that lists no months keeps the page it had.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AnOlderServerHasNoCalendar()
    {
        Assert.Null(HighlightMonths.From(null));
        Assert.Null(HighlightMonths.From(new MonthlyHighlights { Current = new MonthHighlights { Month = "2026-12" } }));
        Assert.Null(HighlightMonths.From(new MonthlyHighlights { Months = new() }));
    }

    [Fact]
    public void TheArrowsSkipAMonthWithNothingInIt()
    {
        var months = HighlightMonths.From(Answer("2026-12", 9, ("2026-08", 4), ("2026-11", 30), ("2026-12", 9)))!;
        Assert.Equal("2026-11", months.Before("2026-12"));
        Assert.Equal("2026-08", months.Before("2026-11"));
        Assert.Null(months.Before("2026-08"));
        Assert.Equal("2026-11", months.After("2026-08"));
        Assert.Null(months.After("2026-12"));
        Assert.False(months.HasYears);
    }

    /// <summary>On the 1st nobody has played yet, and this month must still open.</summary>
    [Fact]
    public void ThisMonthOpensWithNothingPlayed()
    {
        var months = HighlightMonths.From(Answer("2027-01", 0, ("2026-12", 40)))!;
        Assert.True(months.CanOpen("2027-01"));
        Assert.Equal("2027-01", months.After("2026-12"));
        Assert.True(months.HasYears);
        Assert.Equal((2026, 2027), (months.FirstYear, months.LastYear));

        var alone = HighlightMonths.From(Answer("2027-01", 0))!;
        Assert.Equal("2027-01", alone.First);
        Assert.Null(alone.Before("2027-01"));
    }

    [Fact]
    public void TheCalendarSaysWhyAMonthDoesNotOpen()
    {
        var months = HighlightMonths.From(Answer("2026-10", 9, ("2026-08", 1), ("2026-10", 9)))!;
        var year = months.Year(2026, "2026-08");
        Assert.Equal(12, year.Count);
        Assert.Equal(HighlightMonthState.Empty, year[0].State);
        Assert.Equal(HighlightMonthState.Open, year[7].State);
        Assert.Equal(HighlightMonthState.Empty, year[8].State);
        Assert.Equal(HighlightMonthState.Current, year[9].State);
        Assert.Equal(HighlightMonthState.Future, year[10].State);
        Assert.Equal(new[] { "2026-08", "2026-10" }, year.Where(c => c.CanOpen).Select(c => c.Month));
        Assert.Equal("2026-08", Assert.Single(year, c => c.Shown).Month);
        Assert.Equal(1, year[7].Matches);
    }

    /// <summary>What the server sends is data: a month written wrong, or one that has not begun, is
    /// no month to offer.</summary>
    [Fact]
    public void AMonthThatIsNotOneIsLeftOut()
    {
        var months = HighlightMonths.From(Answer("2026-10", 9, ("2026-13", 5), ("hoy", 5), ("2026-11", 5), ("2026-09", 0), ("2026-10", 9)))!;
        Assert.Equal("2026-10", months.First);
        Assert.Null(months.After("2026-10"));
    }
}
