using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <param name="Rating">"1541 ELO", or the name of the rank while they are being placed.</param>
/// <param name="Left">They closed their game.</param>
internal sealed record MatchPlayer(LobbyLiveMember Who, string Name, string Rating, bool Left);

/// <summary>
/// A friend's match under way (design 168), from what <c>GET /lobbies/:id/live</c> answered: who plays
/// whom, how long it has been going beside what such a match usually lasts, and the chance each side had
/// when it began. Whatever the server did not send is not there. Pure.
///
/// <para>The chance never moves during the match, and it is always said when it is from: without that it
/// reads as how the match is going.</para>
/// </summary>
/// <param name="Near">The friend's side, drawn at the left.</param>
/// <param name="Minutes">Since it began, counted by this launcher.</param>
/// <param name="Usual">What a match like this lasts, in minutes.</param>
/// <param name="LeftSays">"Boyero already left the game: 2 against 1 left"; empty when all are in.</param>
/// <param name="NearOdds">Out of a hundred, for the near side; null when there are none.</param>
/// <param name="NoOdds">Why there are none, when that is known.</param>
internal sealed record FriendMatch(IReadOnlyList<MatchPlayer> Near, IReadOnlyList<MatchPlayer> Far, bool Team, int? Minutes, int? Usual, string LeftSays,
    int? NearOdds, string NoOdds, (int Near, int Far)? Between)
{
    /// <summary>Which badge its players wear: the ladder's it is played on, and their own choice when it is
    /// casual (null).</summary>
    internal RoomFormat? Format { get; init; }

    /// <summary>How often it is asked for while it is unfolded.</summary>
    internal static readonly TimeSpan AskEvery = TimeSpan.FromSeconds(30);

    internal bool Overtime => Minutes is { } m && Usual is { } u && m > u;

    /// <summary>How much of the bar is full.</summary>
    internal double Share => Minutes is not { } m || Usual is not (> 0 and var u) ? 0 : Math.Clamp(m / (double)u, 0, 1);

    /// <summary>Null when there is no match under way, or nothing at all to say of it.</summary>
    /// <param name="friend">Whose side goes at the left.</param>
    internal static FriendMatch? Of(LobbyLiveResponse? live, string friend, DateTime nowUtc)
    {
        if (live == null || live.Result != null || !(live.Phase == "playing" || (live.Phase == null && live.Status == "in_game"))) return null;
        var players = (live.Members ?? new List<LobbyLiveMember>()).Where(m => m.Role != "spectator").ToList();
        var seats = (live.MaxPlayers ?? 0) - (live.SpectatorSlots ?? 0);
        var team = seats >= 4;
        var self = players.FirstOrDefault(p => p.Id == friend);
        var left = (live.Left ?? new List<string>()).ToHashSet(StringComparer.Ordinal);
        MatchPlayer Player(LobbyLiveMember m) => new(m, NameOf(m), RatingOf(m, team), left.Contains(m.Id));

        // Without teams only two people have sides. Of more, nobody knows who is with whom.
        List<LobbyLiveMember> near = new(), far = new();
        if (self?.Team is 1 or 2)
        {
            near = players.Where(p => p.Team == self.Team).OrderBy(p => p.Id == friend ? 0 : 1).ToList();
            far = players.Where(p => p.Team is 1 or 2 && p.Team != self.Team).ToList();
        }
        else if (self != null && players.Count == 2)
        {
            near.Add(self);
            far.AddRange(players.Where(p => p != self));
        }

        int? minutes = RoomAgeFormat.ParseCreatedUtc(live.StartedAt) is { } began ? Math.Max(0, (int)(nowUtc - began).TotalMinutes) : null;
        int? usual = live.UsualSeconds is > 0 and var s ? Math.Max(1, (int)Math.Round(s / 60.0)) : null;
        var between = near.Count == 1 && far.Count == 1 && live.HeadToHead is { } h
            ? h.A == friend && h.B == far[0].Id ? (h.AWins, h.BWins) : h.B == friend && h.A == far[0].Id ? (h.BWins, h.AWins) : ((int, int)?)null : null;
        var match = new FriendMatch(near.Select(Player).ToList(), far.Select(Player).ToList(), team, minutes, usual,
            team ? LeftText(near, far, left) : "", OddsOf(live.Odds, self), NoOddsText(live, near.Concat(far), team), between)
        {
            Format = live.Competitive != true ? null : team ? RoomFormat.TwoVTwo : RoomFormat.OneVOne,
        };
        return match.Near.Count == 0 && match.Minutes == null && match.Usual == null && match.NearOdds == null && match.NoOdds.Length == 0 ? null : match;
    }

    internal static string NameOf(LobbyLiveMember m) => string.IsNullOrWhiteSpace(m.DisplayName) ? m.DiscordUsername ?? "\u2014" : m.DisplayName!.Trim();

    private static bool Placing(LobbyLiveMember m, bool team)
        => (team ? m.GamesPlayedTeam : m.GamesPlayed) is { } games && games < (team ? StatsDemoData.PlacementTeam : StatsDemoData.PlacementDefault);

    /// <summary>The line of the watched match (<see cref="MatchWatchView.RatingLine"/>), but the name of the
    /// rank for whoever is being placed, as the badge beside it says.</summary>
    internal static string RatingOf(LobbyLiveMember m, bool team)
        => Placing(m, team) ? Strings.Get(RankAges.NameKey((team ? m.GamesPlayedTeam : m.GamesPlayed) == 0 ? RankAge.Nomad : RankAge.Discovery))
            : MatchWatchView.RatingLine(m, team);

    private static string LeftText(List<LobbyLiveMember> near, List<LobbyLiveMember> far, HashSet<string> left)
    {
        var gone = near.Concat(far).Where(p => left.Contains(p.Id)).Select(NameOf).ToList();
        if (gone.Count == 0) return "";
        return Strings.Format(gone.Count == 1 ? "FrLeftOne" : "FrLeftMany", FriendResults.Names(gone),
            near.Count(p => !left.Contains(p.Id)), far.Count(p => !left.Contains(p.Id)));
    }

    private static int? OddsOf(RoomOdds? odds, LobbyLiveMember? self)
        => odds == null || self == null || odds.HiddenReason != null ? null
            : odds.Players != null && odds.Players.TryGetValue(self.Id, out var mine) ? mine
            : odds.Teams != null && self.Team is { } t && odds.Teams.TryGetValue(t.ToString(System.Globalization.CultureInfo.InvariantCulture), out var ours) ? ours : null;

    /// <summary>Whoever keeps their rating private is never named; whoever is being placed shows it already.</summary>
    private static string NoOddsText(LobbyLiveResponse live, IEnumerable<LobbyLiveMember> players, bool team)
    {
        if (live.Competitive == false) return Strings.Get("FrNoOddsCasual");
        if (live.Odds?.HiddenReason == "private") return Strings.Get("FrNoOddsPrivate");
        if (live.Odds?.HiddenReason != "placement") return "";
        var placing = players.Where(p => Placing(p, team)).Select(NameOf).ToList();
        return placing.Count switch
        {
            0 => Strings.Get("FrNoOddsPlacingSome"),
            1 => Strings.Format("FrNoOddsPlacing", placing[0]),
            _ => Strings.Format("FrNoOddsPlacingMany", FriendResults.Names(placing)),
        };
    }
}
