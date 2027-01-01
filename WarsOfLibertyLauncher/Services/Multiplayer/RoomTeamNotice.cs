using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>Who has to pick the team by hand inside the game (design 162, D).</summary>
public enum RoomTeamNoticeKind
{
    /// <summary>Everybody's game takes its place by itself.</summary>
    Everyone,

    /// <summary>The viewer picks by hand, whoever else does.</summary>
    Me,

    /// <summary>One other player does.</summary>
    One,

    /// <summary>Several others do.</summary>
    Several,
}

/// <summary>
/// What the room says about the teams INSIDE the game: Age of Empires III has a team of its own per
/// seat, and a match played with other partners than the room's does not count (the numbers may be swapped:
/// what is compared is who played with whom). The LAN helper puts each
/// player on his (<c>lanTeam</c>); whoever has none picks it by hand, and the room says who and where.
///
/// <para>Silence counts as "by hand": a player whose launcher said nothing is one nobody knows
/// about, and a green line over him would be a promise. Pure, for <c>RoomTeamNoticeTests</c>.</para>
/// </summary>
/// <param name="Names">The players named, in the order of the room.</param>
/// <param name="Team">The team the sentence names: the viewer's, or that of the only other player.</param>
/// <param name="Mates">Who that person plays with, the viewer aside.</param>
/// <param name="WithViewer">The viewer is one of them.</param>
public sealed record RoomTeamNotice(RoomTeamNoticeKind Kind, IReadOnlyList<string> Names, int Team,
    IReadOnlyList<string> Mates, bool WithViewer)
{
    /// <param name="GamePutsHim">His <c>lanTeam</c>; null when he said nothing.</param>
    public sealed record Player(string Name, bool IsViewer, int Team, bool? GamePutsHim);

    public bool Good => Kind == RoomTeamNoticeKind.Everyone;

    public static RoomTeamNotice For(IReadOnlyList<Player> players)
    {
        var byHand = players.Where(p => p.GamePutsHim != true).ToList();
        if (byHand.Count == 0) return new(RoomTeamNoticeKind.Everyone, NoNames, 0, NoNames, false);
        if (byHand.FirstOrDefault(p => p.IsViewer) is { } me)
            return Of(RoomTeamNoticeKind.Me, NoNames, me);
        return byHand.Count == 1
            ? Of(RoomTeamNoticeKind.One, new[] { byHand[0].Name }, byHand[0])
            : new(RoomTeamNoticeKind.Several, byHand.Select(p => p.Name).ToList(), 0, NoNames, false);

        RoomTeamNotice Of(RoomTeamNoticeKind kind, IReadOnlyList<string> names, Player who)
        {
            var mates = players.Where(p => p.Team == who.Team && p != who).ToList();
            return new(kind, names, who.Team, mates.Where(p => !p.IsViewer).Select(p => p.Name).ToList(), mates.Any(p => p.IsViewer));
        }
    }

    private static readonly IReadOnlyList<string> NoNames = new List<string>();
}
