using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Takes the room's observers out of a recording.
///
/// <para>AoE3 has no spectator: whoever observes is one more human in the game, so the recording of
/// a 1v1 with one observer holds three people. Everything that reads a result asks about the people
/// who PLAYED (the head count, "exactly two players", even sides), so it is given a header that
/// holds only them, and none of those rules has to know that observers exist.</para>
///
/// <para>Pure, and doubtful cases are left as they are: a header that still holds somebody extra
/// fails <see cref="ReplayParserService.LooksLikeThisMatch"/>, which costs a result and never
/// invents one.</para>
/// </summary>
public static class ReplayObservers
{
    /// <summary>
    /// <paramref name="header"/> without the observers, or the same instance when there is nobody
    /// to take out or it cannot be told who.
    /// </summary>
    /// <param name="observers">Account to AoE3 profile name of whoever was in the room to observe
    /// when the match started; the name is blank when it never arrived.</param>
    /// <param name="players">Accounts that were there to play.</param>
    /// <param name="playerNames">Account to AoE3 profile name of the players, the known ones.</param>
    public static ReplayParserService.ReplayHeader? Without(
        ReplayParserService.ReplayHeader? header,
        IReadOnlyDictionary<string, string>? observers,
        IReadOnlyList<string>? players,
        IReadOnlyDictionary<string, string>? playerNames)
    {
        if (header == null || observers is not { Count: > 0 } || players == null) return header;

        var humans = header.Players.Where(p => p.IsHuman).ToList();
        // Two slots of the same name cannot be told apart: one of them may be the observer.
        if (MatchSlotMap.HasDuplicateNames(humans.Select(p => p.Name))) return header;

        var watching = Names(observers.Values);
        var playing = Names(playerNames?.Where(kv => players.Contains(kv.Key, StringComparer.Ordinal)).Select(kv => kv.Value));
        if (watching.Overlaps(playing)) return header;

        var gone = humans.Where(p => watching.Contains(p.Name.Trim())).ToList();

        // An observer whose name never arrived is whoever is left once every player is found.
        var extra = humans.Count - gone.Count - players.Count;
        if (extra > 0)
        {
            var strangers = humans.Except(gone).Where(p => !playing.Contains(p.Name.Trim())).ToList();
            if (strangers.Count != extra || gone.Count + extra > observers.Count) return header;
            gone.AddRange(strangers);
        }

        return gone.Count == 0
            ? header
            : header with { Players = header.Players.Where(p => !gone.Contains(p)).ToList() };
    }

    /// <summary>
    /// The outcome of a game that had observers in it, from its resign records.
    ///
    /// <para><b>Not from the block at the end of the file</b> (<see cref="ReplayParserService.ReadOutcome"/>).
    /// Without observers the recording stops with the game; with one, the game is won and goes on being
    /// recorded until people leave. Measured on a real 1v1 with an observer (2026-12-31): "Victory is
    /// yours", and the loser's block 4,093 bytes before the end, where nobody looks. Worse, a winner who
    /// resigns to go home afterwards would leave the LAST block, naming the winner.</para>
    ///
    /// <para>So the game ends at the record that puts a whole side out, and what comes after is not
    /// read. No record, no result.</para>
    /// </summary>
    /// <param name="full">The header as recorded: an observer may be who removes a player that dropped.</param>
    /// <param name="played">What <see cref="Without"/> gave back.</param>
    /// <param name="records">The records up to that one, for the team rules.</param>
    public static ReplayParserService.ReplayOutcome ReadOutcome(
        byte[] data, ReplayParserService.ReplayHeader full, ReplayParserService.ReplayHeader played,
        out IReadOnlyList<ReplayParserService.ResignRecord> records)
    {
        var kept = new List<ReplayParserService.ResignRecord>();
        records = kept;
        var left = played.Players.ToList();
        foreach (var record in ReplayParserService.ReadResignations(data, full))
        {
            var gone = left.FirstOrDefault(p => p.Slot == record.Target);
            if (gone == null) continue;   // an observer who leaves, or somebody already out
            kept.Add(record);
            left.Remove(gone);
            // In a 1v1 nobody has a side in the lobby: each is their own.
            if (played.Players.Count == 2 || !left.Any(p => p.Team == gone.Team)) break;
        }

        if (kept.Count == 0) return new(ReplayParserService.ReplayOutcomeConfidence.Ambiguous, -1, -1, -1, false);
        var last = kept[^1];
        var settled = played.Players.Count == 2 && played.Players.All(p => p.IsHuman);
        return new(settled ? ReplayParserService.ReplayOutcomeConfidence.Confident : ReplayParserService.ReplayOutcomeConfidence.Ambiguous,
            last.Target, settled ? left[0].Slot : -1, last.Sender, true,
            kept.Select(r => r.Target).Reverse().ToList(), last.Offset + ReplayParserService.ResignBlockOffsetInRecord);
    }

    private static HashSet<string> Names(IEnumerable<string>? names) =>
        new((names ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()),
            StringComparer.OrdinalIgnoreCase);
}
