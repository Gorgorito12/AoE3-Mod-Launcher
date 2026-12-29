using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// "Tell me when they come in" (design 168): the friends the player asked about while they were away.
/// One notice each, once, and kept on disk, since they may come in tomorrow. Works on the list the
/// configuration holds, as "player|friend": two accounts can share a PC. Pure.
/// </summary>
internal static class OnlineWaits
{
    internal const int Most = 20;

    private static string Of(string me, string friend) => me + "|" + friend;

    internal static bool Has(List<string> asked, string? me, string friend) => me != null && asked.Contains(Of(me, friend));

    /// <summary>Ask, or take it back. The oldest goes when there are too many.</summary>
    internal static void Toggle(List<string> asked, string me, string friend)
    {
        if (asked.Remove(Of(me, friend))) return;
        asked.Add(Of(me, friend));
        var mine = asked.Where(a => a.StartsWith(me + "|", StringComparison.Ordinal)).ToList();
        foreach (var old in mine.Take(mine.Count - Most)) asked.Remove(old);
    }

    /// <summary>Who of them is there now. Each is told once, so they leave the list; whoever is no longer a
    /// friend, or was blocked, leaves it with nothing said.</summary>
    /// <param name="changed">The list changed and has to be saved.</param>
    internal static List<string> Came(List<string> asked, string me, Func<string, bool> here, Func<string, bool> isFriend, out bool changed)
    {
        var came = new List<string>();
        changed = false;
        foreach (var entry in asked.Where(a => a.StartsWith(me + "|", StringComparison.Ordinal)).ToList())
        {
            var friend = entry[(me.Length + 1)..];
            var gone = !isFriend(friend);
            if (!gone && !here(friend)) continue;
            asked.Remove(entry);
            changed = true;
            if (!gone) came.Add(friend);
        }
        return came;
    }
}
