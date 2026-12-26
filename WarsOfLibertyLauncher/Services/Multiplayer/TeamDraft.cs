using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What the line under the two columns says while the host moves players (design 162, C).</summary>
public enum TeamDraftNote
{
    /// <summary>Nothing changed yet and everybody has a team.</summary>
    ClickAPlayer,

    /// <summary>Nothing changed yet and somebody has no team.</summary>
    PlaceEverybody,

    /// <summary>A team has more players than fit: <see cref="TeamDraft.OverTeam"/> and <see cref="TeamDraft.OverBy"/>.</summary>
    TooMany,

    /// <summary>Somebody still has no team, which does not stop the save: <see cref="TeamDraft.WithoutTeam"/>.</summary>
    StillWithout,

    /// <summary>Both teams are whole: the line says how they would be, once the server answers.</summary>
    Complete,

    /// <summary>It can be saved, and there is nothing else to say.</summary>
    Ready,
}

/// <summary>
/// The teams the host is putting together before saving them (design 162, C). Nobody else sees any
/// of it until <see cref="Teams"/> goes to the server in one <c>set_teams</c>, and meanwhile a team
/// may hold more than fit: that is what lets two players cross with two clicks.
///
/// <para>The room goes on living under the draft: <see cref="Follow"/> takes in whoever joined and
/// drops whoever left, and keeps what the host already moved. Pure, for <c>TeamDraftTests</c>.</para>
/// </summary>
public sealed class TeamDraft
{
    private readonly Dictionary<string, int?> _teams = new(StringComparer.Ordinal);
    private Dictionary<string, int?> _room = new(StringComparer.Ordinal);

    public TeamDraft(IEnumerable<KeyValuePair<string, int?>> room, int teamSize)
    {
        TeamSize = teamSize;
        foreach (var (id, team) in room) _teams[id] = _room[id] = Known(team);
    }

    /// <summary>How many fit on a team. The room's kind may change under the draft.</summary>
    public int TeamSize { get; private set; }

    private static int? Known(int? team) => team is 1 or 2 ? team : null;

    /// <summary>Where the draft has a player; null for nobody's team.</summary>
    public int? TeamOf(string userId) => _teams.TryGetValue(userId, out var t) ? t : null;

    /// <summary>Whether the draft has this player somewhere the room does not.</summary>
    public bool Moved(string userId)
        => _teams.TryGetValue(userId, out var mine) && _room.TryGetValue(userId, out var theirs) && mine != theirs;

    public void Move(string userId, int team)
    {
        if (team is 1 or 2 && _teams.ContainsKey(userId)) _teams[userId] = team;
    }

    /// <summary>One click on a player: over to the other team.</summary>
    public void Cross(string userId)
    {
        if (TeamOf(userId) is { } team) _teams[userId] = 3 - team;
    }

    /// <summary>
    /// The room as it is now. Whoever left leaves the draft and whoever came in enters it as he is.
    /// A player the host has not touched follows the room; one he has moved stays where he put him.
    /// </summary>
    public void Follow(IEnumerable<KeyValuePair<string, int?>> room, int teamSize)
    {
        var moved = _teams.Keys.Where(Moved).ToHashSet(StringComparer.Ordinal);
        var now = room.ToDictionary(p => p.Key, p => Known(p.Value), StringComparer.Ordinal);
        foreach (var gone in _teams.Keys.Where(id => !now.ContainsKey(id)).ToList()) _teams.Remove(gone);
        foreach (var (id, team) in now)
            if (!moved.Contains(id)) _teams[id] = team;
        _room = now;
        TeamSize = teamSize;
    }

    public int Count(int team) => _teams.Values.Count(t => t == team);

    public int WithoutTeam => _teams.Values.Count(t => t == null);

    public bool Changed => _teams.Keys.Any(Moved);

    /// <summary>The team with too many players, or 0.</summary>
    public int OverTeam => Count(1) > TeamSize ? 1 : Count(2) > TeamSize ? 2 : 0;

    public int OverBy => OverTeam == 0 ? 0 : Count(OverTeam) - TeamSize;

    /// <summary>Both teams have exactly the players that fit.</summary>
    public bool Complete => TeamSize > 0 && Count(1) == TeamSize && Count(2) == TeamSize;

    /// <summary>Something changed and nobody is left over. Somebody may still have no team.</summary>
    public bool CanSave => Changed && OverTeam == 0;

    public TeamDraftNote Note
        => OverTeam != 0 ? TeamDraftNote.TooMany
            : !Changed ? WithoutTeam > 0 ? TeamDraftNote.PlaceEverybody : TeamDraftNote.ClickAPlayer
            : Complete ? TeamDraftNote.Complete
            : WithoutTeam > 0 ? TeamDraftNote.StillWithout
            : TeamDraftNote.Ready;

    /// <summary>What <c>set_teams</c> and <c>preview_teams</c> carry: everybody, so the server judges
    /// the line-up the host was looking at.</summary>
    public IReadOnlyDictionary<string, int?> Teams => new Dictionary<string, int?>(_teams, StringComparer.Ordinal);

    /// <summary>The same line-up in one text, to tell a late answer from the one on screen.</summary>
    public string Key => KeyOf(_teams);

    public static string KeyOf(IEnumerable<KeyValuePair<string, int?>> teams)
        => string.Join(";", teams.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + (p.Value is 1 or 2 ? p.Value.ToString() : "-")));
}
