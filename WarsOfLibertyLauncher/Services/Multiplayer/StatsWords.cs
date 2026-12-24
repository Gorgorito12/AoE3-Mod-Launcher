using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>The sentences of the Statistics page (design 144), apart from the drawing.</summary>
internal static class StatsWords
{
    /// <summary>The key ending in One or Many, whichever the number asks for.</summary>
    internal static string Counted(string key, int n, params object[] more)
        => Strings.Format(key + (n == 1 ? "One" : "Many"), new object[] { Number(n) }.Concat(more).ToArray());

    internal static string Number(int n) => n.ToString("N0", Strings.Culture);

    /// <summary>"A", "A and B", "A, B and C". Spanish says "e" before the sound of an i.</summary>
    internal static string Join(IReadOnlyList<string> names)
    {
        if (names.Count == 0) return "";
        if (names.Count == 1) return names[0];
        string last = names[^1];
        string and = Strings.Language == Strings.LangEs && SoundsLikeI(last) ? " e " : Strings.Get("EnAnd");
        return string.Join(", ", names.Take(names.Count - 1)) + and + last;
    }

    private static bool SoundsLikeI(string word)
    {
        string w = word.TrimStart().ToLowerInvariant();
        if (w.StartsWith('i') || w.StartsWith('í')) return true;
        return (w.StartsWith("hi", StringComparison.Ordinal) || w.StartsWith("hí", StringComparison.Ordinal))
            && !w.StartsWith("hie", StringComparison.Ordinal);
    }

    /// <summary>What the balance says in one line: who wins more than usual and who loses more.</summary>
    internal static string Verdict(IReadOnlyList<CivBoardRow> rows)
    {
        var up = CivBoardView.Lane(rows, CivTier.Up).Select(r => r.Label).ToList();
        var down = CivBoardView.Lane(rows, CivTier.Down).Select(r => r.Label).ToList();
        if (up.Count == 0 && down.Count == 0)
            return Strings.Get(rows.Any(r => r.Tier == CivTier.Mid) ? "StsVerdictEven" : "StsVerdictFew");
        var parts = new List<string>();
        if (up.Count > 0) parts.Add(Strings.Format("StsVerdictMore", Join(up)));
        parts.Add(down.Count > 0 ? Strings.Format("StsVerdictLess", Join(down)) : Strings.Get("StsVerdictNoneLess"));
        return string.Join(" ", parts);
    }

    /// <summary>
    /// The line under the page's title: who has played, at what pace, and how much of it counted.
    /// Whatever the server did not send is left out, never written as a zero.
    /// </summary>
    internal static string HeadLine(CommunityTotals? totals, bool team)
    {
        if (totals == null) return "";
        var said = new List<string>();

        string? players = totals.Players > 0 && totals.PlayersWindowDays > 0
            ? totals.PlayersWindowDays == 7
                ? Counted("StsPlayersWeek", totals.Players)
                : Counted("StsPlayersDays", totals.Players, totals.PlayersWindowDays)
            : null;
        string? pace = null;
        if (totals.Matches > 0 && totals.WindowDays > 0)
        {
            double perDay = totals.Matches / (double)totals.WindowDays;
            pace = perDay >= 1.5
                ? Strings.Format("StsPaceDay", Number(Round(perDay)))
                : Counted("StsPaceWeek", Math.Max(1, Round(perDay * 7)));
        }
        var first = new[] { players, pace }.Where(p => p != null).ToList();
        if (first.Count > 0) said.Add(Sentence(string.Join(", ", first)));

        if (totals.Rated is int rated && totals.Matches > 0)
        {
            string counted = Counted("StsRated", rated);
            int none = totals.UnratedTopReason == "no_decided_result" ? totals.UnratedTopReasonMatches ?? 0 : 0;
            said.Add(Sentence(none > 0 ? Join(new[] { counted, Counted("StsNoResult", none) }) : counted));
        }

        if (team && totals.TeamFormats is { Count: > 0 } formats)
        {
            int Of(int players2) => formats.Where(f => f.Players == players2).Sum(f => f.Matches);
            int two = Of(4), three = Of(6);
            if (two > 0 && three > 0) said.Add(Strings.Format("StsFormats", Number(two), Number(three)));
            else if (two + three > 0) said.Add(Strings.Format("StsFormatOnly", two > 0 ? "2v2" : "3v3"));
        }
        return string.Join(" ", said);
    }

    /// <summary>"the most played", "2nd most played" / "2.ª más jugada".</summary>
    internal static string Place(int place)
        => place <= 1 ? Strings.Get("StsPlaceFirst") : Strings.Format("StsPlaceNth", Ordinal(place));

    private static string Ordinal(int n)
    {
        if (Strings.Language == Strings.LangEs) return n + ".ª";
        int tens = n % 100;
        string end = tens is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return n + end;
    }

    /// <summary>"24 nov" / "Nov 24".</summary>
    internal static string Day(DateTime day)
        => ShortDate.Format(new DateTimeOffset(day.Year, day.Month, day.Day, 12, 0, 0, TimeZoneInfo.Local.GetUtcOffset(day)),
            DateTimeOffset.Now, Strings.Language);

    internal static string DayTip(DateTime day, int matches) => CountedLast("StsDayTip", Day(day), matches);

    internal static string HourTip(int hour, int rooms, bool now)
    {
        string at = hour.ToString("00") + ":00";
        return CountedLast("StsHourTip", now ? Strings.Format("StsHourNow", at) : at, rooms);
    }

    /// <summary>"It's now." or "Starts in 2 hours."</summary>
    internal static string PeakLine(int hours) => hours <= 0 ? Strings.Get("StsPeakNow") : Counted("StsPeakIn", hours);

    private static string CountedLast(string key, string first, int n)
        => Strings.Format(key + (n == 1 ? "One" : "Many"), first, Number(n));

    /// <summary>"MEX": what stands for a flag nobody has a picture of.</summary>
    internal static string Letters(string name, int most)
        => new string(name.Where(char.IsLetter).Take(most).ToArray()).ToUpper(Strings.Culture);

    /// <summary>
    /// The same for a card with no picture. Without the mod's files a card only has its internal name, and
    /// nearly all of them begin alike ("HCShipMiners2"): three equal letters on every tile say nothing.
    /// </summary>
    internal static string CardLetters(string name)
    {
        if (name.Contains(' ')) return Letters(name, 3);
        int from = name.IndexOf("HC", StringComparison.Ordinal);
        string rest = from is >= 0 and <= 4 ? name[(from + 2)..] : name;
        if (rest.StartsWith("Ship", StringComparison.OrdinalIgnoreCase) && rest.Length > 6) rest = rest[4..];
        return Letters(rest.Length >= 3 ? rest : name, 3);
    }

    /// <summary>"5–1", with the dash every record of the launcher uses.</summary>
    internal static string Record(int wins, int losses) => wins + "–" + losses;

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private static string Sentence(string words)
        => words.Length == 0 ? "" : char.ToUpper(words[0], Strings.Culture) + words[1..] + ".";
}
