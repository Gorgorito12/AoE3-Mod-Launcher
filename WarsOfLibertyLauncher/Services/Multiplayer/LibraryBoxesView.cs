using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

internal enum LibraryBoxKind { Rooms, Tournament, Medals }

/// <summary>One of the boxes under a mod's buttons in the Library (design 168 H).</summary>
/// <param name="Target">The tournament it opens.</param>
internal sealed record LibraryBox(LibraryBoxKind Kind, string Title, string Sub, string? Target = null);

/// <summary>
/// What multiplayer has of one mod, for its page in the Library: the rooms, a tournament and the player's
/// medals. Only from what was already asked for, and one with nothing to say is not there.
/// </summary>
internal static class LibraryBoxesView
{
    /// <summary>A tournament that ended is still news for this long.</summary>
    internal static readonly TimeSpan EndedFor = TimeSpan.FromDays(7);

    /// <param name="medals">The last answer about the player, whichever game it was for: it counts them all.</param>
    /// <param name="ofThisMod">The answer for this mod: before design 169 it alone said when the last medal came.</param>
    internal static IReadOnlyList<LibraryBox> For(string modId, IReadOnlyList<LobbySummary>? rooms, TournamentListResponse? tournaments,
        AchievementsResponse? medals, AchievementsResponse? ofThisMod, DateTimeOffset now)
        => new[] { Rooms(modId, rooms), Tournament(modId, tournaments, now), Medals(modId, medals, ofThisMod, now) }
            .OfType<LibraryBox>().ToList();

    private static bool Is(string? modId, string wanted) => string.Equals(modId, wanted, StringComparison.OrdinalIgnoreCase);

    private static string Counted(string key, int count) => count == 1 ? Strings.Get(key + "One") : Strings.Format(key, count);

    private static LibraryBox? Rooms(string modId, IReadOnlyList<LobbySummary>? rooms)
    {
        var here = (rooms ?? Array.Empty<LobbySummary>()).Where(r => Is(r.ModId, modId)).ToList();
        int playing = here.Count(r => r.Status == "in_game"), open = here.Count - playing;
        if (here.Count == 0) return null;
        return open == 0
            ? new(LibraryBoxKind.Rooms, Counted("LibBoxPlaying", playing), Strings.Get("LibBoxNoneOpen"))
            : new(LibraryBoxKind.Rooms, Counted("LibBoxOpen", open), playing == 0 ? Strings.Get("LibBoxNonePlaying") : Counted("LibBoxPlaying", playing));
    }

    private static LibraryBox? Tournament(string modId, TournamentListResponse? list, DateTimeOffset now)
    {
        // A draft is its organiser's alone, and one that was called off is not news.
        var here = TournamentPage.Listed(list).Where(t => Is(t.ModId, modId)).ToList();
        var live = here.FirstOrDefault(t => t.Status == "running") ?? here.FirstOrDefault(t => t.Status is "registration" or "ready");
        if (live != null)
        {
            var state = Strings.Get(live.Status switch
            {
                "running" => "MpTournamentStatusRunning",
                "ready" => "MpTournamentStatusReady",
                _ => "MpTournamentStatusRegistration",
            });
            // How many places are left matters only while one can enter.
            return new(LibraryBoxKind.Tournament, live.Name,
                live.Status == "registration" && live.Capacity is > 0 and var places ? $"{state} · {live.ConfirmedCount ?? 0}/{places}" : state, live.Id);
        }
        var last = here.Where(t => t.Status == "finished").Select(t => (Cup: t, At: Utc(t.FinishedAt)))
            .Where(t => t.At is { } at && now - at <= EndedFor).OrderByDescending(t => t.At).FirstOrDefault();
        if (last.Cup == null) return null;
        var ended = Strings.Format("LibBoxEnded", RelativeDay.Format(last.At!.Value, now));
        return new(LibraryBoxKind.Tournament, last.Cup.Name,
            string.IsNullOrWhiteSpace(last.Cup.WinnerName) ? ended : ended + " · " + Strings.Format("LibBoxWonBy", last.Cup.WinnerName), last.Cup.Id);
    }

    private static LibraryBox? Medals(string modId, AchievementsResponse? medals, AchievementsResponse? ofThisMod, DateTimeOffset now)
    {
        if (medals?.Mods?.FirstOrDefault(m => Is(m.Mod, modId)) is not { Earned: > 0, Total: > 0 } held) return null;
        var latest = Utc(held.LatestAt) ?? ofThisMod?.Latest?.Select(m => Utc(m.EarnedAt)).Max();
        return new(LibraryBoxKind.Medals, Strings.Format("LibBoxMedals", held.Earned, held.Total),
            latest is { } at ? Strings.Format("LibBoxLastMedal", RelativeDay.Format(at, now)) : Strings.Get("LibBoxSeeMedals"));
    }

    /// <summary>A date as the server writes it: UTC, with or without its zone.</summary>
    private static DateTimeOffset? Utc(string? text) => TournamentWhen.Local(text) is { } local ? new DateTimeOffset(local) : null;
}
