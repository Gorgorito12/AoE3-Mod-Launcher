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
/// seat, and a match played on other teams than the room's does not count. The LAN helper puts each
/// player on his (<c>lanTeam</c>); whoever has none picks it by hand, and the room says who and where.
///
/// <para>Silence counts as "by hand": a player whose launcher said nothing is one nobody knows
/// about, and a green line over him would be a promise. Pure, for <c>RoomTeamNoticeTests</c>.</para>
/// </summary>
/// <param name="Names">The players named, in the order of the room.</param>
/// <param name="Team">The team the sentence names: the viewer's, or that of the only other player.</param>
public sealed record RoomTeamNotice(RoomTeamNoticeKind Kind, IReadOnlyList<string> Names, int Team)
{
    /// <param name="GamePutsHim">His <c>lanTeam</c>; null when he said nothing.</param>
    public sealed record Player(string Name, bool IsViewer, int Team, bool? GamePutsHim);

    public bool Good => Kind == RoomTeamNoticeKind.Everyone;

    public static RoomTeamNotice For(IReadOnlyList<Player> players)
    {
        var byHand = players.Where(p => p.GamePutsHim != true).ToList();
        if (byHand.Count == 0) return new(RoomTeamNoticeKind.Everyone, new List<string>(), 0);
        if (byHand.FirstOrDefault(p => p.IsViewer) is { } me)
            return new(RoomTeamNoticeKind.Me, new List<string>(), me.Team);
        return byHand.Count == 1
            ? new(RoomTeamNoticeKind.One, new[] { byHand[0].Name }, byHand[0].Team)
            : new(RoomTeamNoticeKind.Several, byHand.Select(p => p.Name).ToList(), 0);
    }
}
