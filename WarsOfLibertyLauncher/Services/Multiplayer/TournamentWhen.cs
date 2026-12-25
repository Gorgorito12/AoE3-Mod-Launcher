using System;
using System.Collections.Generic;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The day and hour a tournament is due to start (design 155): how it is written, how far away it
/// is, and the month its picker shows. Pure, so none of it needs a window to be tested.
///
/// <para>The server keeps an instant and everybody reads it on their own clock: an hour without a
/// zone would be a different hour for each player. Nothing starts by itself on that day, so every
/// text says "is due", never "will".</para>
///
/// <para>Day and month names are written here, not asked of .NET: the Spanish culture writes "sáb."
/// and "ene." with a dot, and the language is the launcher's, never Windows'.</para>
/// </summary>
public static class TournamentWhen
{
    /// <summary>The server refuses a date further away (<c>MAX_DAYS_AHEAD</c> in its schedule.ts).</summary>
    public const int MaxDaysAhead = 366;

    /// <summary>The server's limit for the note (<c>NOTE_MAX</c>).</summary>
    public const int NoteMax = 500;

    /// <summary>The hour a day gets when none was chosen yet: when people are home.</summary>
    public static readonly TimeSpan DefaultHour = new(20, 0, 0);

    /// <summary>What one press on the hour's minus or plus moves.</summary>
    public const int StepMinutes = 30;

    private static readonly string[] DaysEs = { "domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado" };
    private static readonly string[] DaysEn = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
    private static readonly string[] MonthsEs =
        { "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre" };
    private static readonly string[] MonthsEn =
        { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };

    private static bool Es => Strings.Language == Strings.LangEs;

    /// <summary>The server's text on this PC's clock; null when there is none or it cannot be read.</summary>
    public static DateTime? Local(string? utc)
        => MatchHistoryMatcher.ParseUtc(utc) is { } at ? at.ToLocalTime() : null;

    /// <summary>What the server is sent: the instant, with its zone.</summary>
    public static string ToWire(DateTime local)
        => DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime()
            .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    public static string Hour(DateTime at) => $"{at.Hour:00}:{at.Minute:00}";

    /// <summary>"sáb 9 ene", "Sat Jan 9".</summary>
    public static string Day(DateTime at)
        => Es ? $"{DaysEs[(int)at.DayOfWeek][..3]} {at.Day} {MonthsEs[at.Month - 1][..3]}"
              : $"{DaysEn[(int)at.DayOfWeek][..3]} {MonthsEn[at.Month - 1][..3]} {at.Day}";

    /// <summary>"sáb 9 ene, 20:00".</summary>
    public static string DayHour(DateTime at) => $"{Day(at)}, {Hour(at)}";

    /// <summary>"sáb 9 ene 2027, 20:00": in a field being filled, where the year is chosen too.</summary>
    public static string DayYearHour(DateTime at) => $"{Day(at)} {at.Year}, {Hour(at)}";

    /// <summary>"sábado 9 de enero", "Saturday, January 9".</summary>
    public static string LongDay(DateTime at)
        => Es ? $"{DaysEs[(int)at.DayOfWeek]} {at.Day} de {MonthsEs[at.Month - 1]}"
              : $"{DaysEn[(int)at.DayOfWeek]}, {MonthsEn[at.Month - 1]} {at.Day}";

    /// <summary>"9 de enero": what a day of the picker is called to a screen reader.</summary>
    public static string DayAndMonth(DateTime at)
        => Es ? $"{at.Day} de {MonthsEs[at.Month - 1]}" : $"{MonthsEn[at.Month - 1]} {at.Day}";

    /// <summary>"enero 2027".</summary>
    public static string MonthYear(DateTime month)
        => $"{(Es ? MonthsEs : MonthsEn)[month.Month - 1]} {month.Year}";

    /// <summary>The picker's column heads, Monday first.</summary>
    public static IReadOnlyList<string> WeekHeads
        => Es ? new[] { "L", "M", "X", "J", "V", "S", "D" } : new[] { "M", "T", "W", "T", "F", "S", "S" };

    /// <summary>"en 16 días", "mañana", "hoy", and "ya pasó" from the minute it is due.</summary>
    public static string Relative(DateTime at, DateTime now)
    {
        if (at < now) return Strings.Get("TpWhenPast");
        int days = (int)Math.Round((at.Date - now.Date).TotalDays);
        return days switch
        {
            0 => Strings.Get("TpWhenToday"),
            1 => Strings.Get("TpWhenTomorrow"),
            _ => Strings.Format("TpWhenInDays", days),
        };
    }

    /// <summary>The chip's hover: the whole date, that it is the reader's own hour, and that a person
    /// starts it.</summary>
    public static string Tip(DateTime at, DateTime now)
        => Strings.Format(at < now ? "TpWhenTipPast" : "TpWhenTip", LongDay(at), Hour(at));

    /// <summary>The enrol window's line: "Sábado 9 de enero, 20:00 · en 16 días".</summary>
    public static string FactLine(DateTime at, DateTime now)
    {
        var day = LongDay(at);
        return $"{char.ToUpperInvariant(day[0])}{day[1..]}, {Hour(at)} · {Relative(at, now)}";
    }

    // ---------------------------------------------------------------- the picker

    /// <summary>One square of the month.</summary>
    public readonly record struct Cell(DateTime Day, bool Outside, bool Closed, bool Today, bool Picked);

    /// <summary>
    /// The month's squares, in whole weeks from Monday. Closed is a day that cannot be chosen: gone
    /// by, or further away than the server takes.
    /// </summary>
    public static IReadOnlyList<Cell> Month(DateTime month, DateTime? picked, DateTime now)
    {
        var first = new DateTime(month.Year, month.Month, 1);
        int lead = ((int)first.DayOfWeek + 6) % 7;
        int count = (int)Math.Ceiling((lead + DateTime.DaysInMonth(first.Year, first.Month)) / 7d) * 7;
        var cells = new List<Cell>(count);
        for (int i = 0; i < count; i++)
        {
            var day = first.AddDays(i - lead);
            cells.Add(new Cell(day, day.Month != first.Month, IsClosed(day, now), day == now.Date, picked?.Date == day));
        }
        return cells;
    }

    public static bool IsClosed(DateTime day, DateTime now)
        => day.Date < now.Date || day.Date >= now.Date.AddDays(MaxDaysAhead);

    /// <summary>A day pressed: it keeps the hour already chosen.</summary>
    public static DateTime PickDay(DateTime day, DateTime? current)
        => day.Date + (current?.TimeOfDay ?? DefaultHour);

    /// <summary>The hour's minus and plus, which may cross into another day. Past the last day the
    /// server takes it stays where it is; with no date yet it starts from tonight.</summary>
    public static DateTime Step(DateTime? current, int minutes, DateTime now)
    {
        var from = current ?? now.Date + DefaultHour;
        var to = from.AddMinutes(minutes);
        return to >= now.Date.AddDays(MaxDaysAhead) ? from : to;
    }
}
