using System;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// When the community's activity is asked for again (design 164): once a minute after an answer, and
/// sooner after a failure. The first request after starting the launcher is the likeliest to fail, and it
/// used to leave the block empty for a whole minute.
/// </summary>
internal static class ActivityRetry
{
    /// <summary>The server keeps its answer this long (its memo of /stats/community). Change both together.</summary>
    internal static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(60);

    private static readonly int[] Waits = { 5, 15, 30, 60 };

    /// <summary>The wait after so many failures in a row. The server says "not so often" with
    /// <c>rate_limited</c>: a minute at once.</summary>
    internal static TimeSpan After(int failures, bool rateLimited)
        => TimeSpan.FromSeconds(rateLimited || failures > Waits.Length ? Waits[^1] : Waits[Math.Max(0, failures - 1)]);

    /// <summary>Whether to ask now. <paramref name="answeredUtc"/> is the last good answer, or MinValue when
    /// it is known to be out of date; <paramref name="retryUtc"/> the end of the wait, MinValue with none.</summary>
    internal static bool IsDue(DateTime nowUtc, DateTime answeredUtc, DateTime retryUtc)
        => nowUtc >= retryUtc && (answeredUtc == DateTime.MinValue || nowUtc - answeredUtc >= MaxAge);

    /// <summary>The seconds that are said to be left. Never 0: it would stay there while the answer comes.</summary>
    internal static int SecondsLeft(DateTime nowUtc, DateTime retryUtc)
        => Math.Clamp((int)Math.Ceiling((retryUtc - nowUtc).TotalSeconds), 1, 60);

    /// <summary>Whether it goes on asking behind another program. The quick ones do; the one a minute that
    /// follows waits to be looked at, for the reason the ordinary minute does: the quota is per address
    /// and per day.</summary>
    internal static bool AsksUnseen(int failures, bool rateLimited) => !rateLimited && failures <= Waits.Length;
}
