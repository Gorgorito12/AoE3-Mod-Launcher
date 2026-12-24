using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>One point of the rating's curve: the rating a match left, and what the hover says of it.</summary>
/// <param name="Title">"Win against Kaiser".</param>
/// <param name="Line">"+19 · 1612 · today", or null on the point before the first match.</param>
/// <param name="Won">Null when it is no match, or nobody won it.</param>
/// <param name="MatchId">The match a click opens in the History; null on the point before the first.</param>
public sealed record CurvePoint(double Value, string Title, string? Line, bool? Won, string? MatchId, DateTime? At)
{
    public string Rating => ((int)Math.Round(Value)).ToString(CultureInfo.InvariantCulture);

    /// <summary>"12 Oct", or "today".</summary>
    public string? Day(DateTime today) => At is not { } at ? null
        : at.Date == today.Date ? Strings.Get("MpProfileCurveToday") : ShortDate.Format(at);
}

/// <summary>The three lines behind the curve, on round tens, with the whole curve between the outer two.</summary>
public readonly record struct CurveScale(double Bottom, double Step)
{
    public double Top => Bottom + 2 * Step;

    public static CurveScale For(double low, double high)
    {
        double bottom = Math.Floor(low / 10) * 10;
        double step = Math.Max(10, Math.Ceiling((high - bottom) / 20) * 10);
        return new CurveScale(bottom, step);
    }
}

public static class ProfileCurveView
{
    /// <summary>Two points make a line and no curve.</summary>
    public const int Fewest = 3;

    /// <summary>The ratings of one ladder's matches, oldest first. The first point is the rating BEFORE the
    /// oldest match, which belongs to no match.</summary>
    public static IReadOnlyList<CurvePoint> Points(IReadOnlyList<MatchHistoryRow>? rows, bool team, string? meId, DateTime today)
    {
        var rated = (rows ?? Array.Empty<MatchHistoryRow>())
            .Where(r => MatchHistoryView.IsRated(r) && r.RatingAfter.HasValue && ProfileHistoryView.IsTeams(r) == team)
            .Reverse().ToList();
        var points = new List<CurvePoint>();
        if (rated.Count == 0) return points;

        if (rated[0].RatingBefore is { } first)
            points.Add(new CurvePoint(first, Strings.Get("MpProfileCurveStart"), null, null, null, MatchHistoryView.ParseLocal(rated[0].EndedAt)));
        foreach (var row in rated)
        {
            var verdict = MatchOutcomeView.Classify(row.Result);
            var rivals = ProfileHistoryView.RivalsOf(row, meId).Select(ProfileHistoryView.NameOf).Where(n => n.Length > 0).ToList();
            string title = (verdict, rivals.Count > 0) switch
            {
                (MatchVerdict.Win, true) => Strings.Format("MpProfileCurveWon", NameList.Join(rivals)),
                (MatchVerdict.Loss, true) => Strings.Format("MpProfileCurveLost", NameList.Join(rivals)),
                (MatchVerdict.Win, _) => Strings.Get("MpProfileCurveWonAlone"),
                (MatchVerdict.Loss, _) => Strings.Get("MpProfileCurveLostAlone"),
                _ => ProfileHistoryView.Versus(row, meId),
            };
            var point = new CurvePoint(row.RatingAfter!.Value, title, null,
                verdict == MatchVerdict.NoResult ? null : verdict == MatchVerdict.Win, row.Id, MatchHistoryView.ParseLocal(row.EndedAt));
            string? delta = RatingDisplay.FormatDelta(MatchOutcomeView.Delta(row.RatingBefore, row.RatingAfter));
            points.Add(point with
            {
                Line = string.Join(" · ", new[] { delta, point.Rating, point.Day(today) }.Where(p => !string.IsNullOrEmpty(p))),
            });
        }
        return points;
    }
}
