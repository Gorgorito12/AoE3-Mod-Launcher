using System;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The last thirty days of the Statistics page, as figures (design 144).</summary>
public class StatsMonthViewTests
{
    private static readonly DateTime Today = new(2026, 12, 23, 20, 0, 0, DateTimeKind.Utc);

    /// <summary>The server leaves a quiet day out. Drawing its rows one after another moved every bar after it.</summary>
    [Fact]
    public void ADayWithNothingIsABarOfZeroAndNotAMissingOne()
    {
        var days = StatsMonthView.Days(new[] { new DayCount { Day = "2026-12-23", Matches = 4 }, new DayCount { Day = "2026-12-20", Matches = 9 }, new DayCount { Day = "2026-01-01", Matches = 7 } }, 30, Today);
        Assert.Equal(30, days.Count);
        Assert.Equal(new DateTime(2026, 11, 24), days[0].Day);
        Assert.Equal(4, days[^1].Matches);
        Assert.Equal(0, days[^2].Matches);
        Assert.Equal(9, days[^4].Matches);
        Assert.Equal(13, days.Sum(d => d.Matches));
    }

    [Theory]
    [InlineData(12, 10, 2)]
    [InlineData(12, 12, 0)]
    [InlineData(12, 14, 0)]     // three hours: still open
    [InlineData(12, 15, 21)]
    [InlineData(23, 1, 0)]      // across midnight
    [InlineData(23, 2, 21)]
    public void TheBestHourSaysHowLongIsLeft(int start, int now, int hours) => Assert.Equal(hours, StatsMonthView.HoursUntil(start, now));

    [Fact]
    public void TheBestHoursAreThreeInARow()
        => Assert.Equal(new[] { 0, 22, 23 }, Enumerable.Range(0, 24).Where(h => StatsMonthView.InPeak(22, h)));

    private static MapCount Map(string name, int matches) => new() { Map = name, Matches = matches };

    [Fact]
    public void TheMapsOfTheUsualPackAreCountedInTenths()
    {
        var maps = StatsMonthView.Maps(new[] { Map("ESOC_Tassili", 38), Map("KOTH_Andes", 4), Map("ESOC_Tassili", 2), Map("", 9), Map("ESOC_Tibet", 0) });
        Assert.Equal(2, maps.Count);
        // With its name as it is stored, which is what the server is asked for.
        Assert.Equal(new MonthMap("Tassili", "ESOC", 40, "ESOC_Tassili"), maps[0]);
        Assert.Equal(9, StatsMonthView.UsualTenths(maps));

        // Ten means every one of them, and never "0 out of 10".
        Assert.Equal(10, StatsMonthView.UsualTenths(maps.Take(1).ToList()));
        Assert.Equal(9, StatsMonthView.UsualTenths(StatsMonthView.Maps(new[] { Map("ESOC_Tibet", 99), Map("Andes", 1) })));
        Assert.Null(StatsMonthView.UsualTenths(StatsMonthView.Maps(new[] { Map("Andes", 1) })));
        Assert.Null(StatsMonthView.UsualTenths(StatsMonthView.Maps(new[] { Map("Andes", 99), Map("ESOC_Tibet", 1) })));
        Assert.Null(StatsMonthView.UsualTenths(StatsMonthView.Maps(null)));
    }
}
