using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The ranking among friends: the same table with only the player and their friends in it, each with
/// the place they have in the whole ranking. The places are the server's, never worked out here.
/// </summary>
public partial class MultiplayerTab
{
    private bool _rankingFriends;

    private void RankingPeopleAll_Click(object sender, RoutedEventArgs e) => ShowRankingPeople(friends: false);
    private void RankingPeopleFriends_Click(object sender, RoutedEventArgs e) => ShowRankingPeople(friends: true);

    private void ShowRankingPeople(bool friends)
    {
        _rankingFriends = friends;
        RenderRanking();
    }

    /// <summary>The table among friends, for the previews.</summary>
    internal void ShowFriendsRanking() => ShowRankingPeople(friends: true);

    private void UpdateRankingPeople(bool table)
    {
        if (_social == null) _rankingFriends = false;
        RankingPeopleCapsule.Visibility = table && _social != null ? Visibility.Visible : Visibility.Collapsed;
        RankingPeopleAll.Content = Strings.Get("RkPeopleAll");
        RankingPeopleFriends.Content = Strings.Get("RkPeopleFriends");
        RankingPeopleAll.Tag = _rankingFriends ? null : "active";
        RankingPeopleFriends.Tag = _rankingFriends ? "active" : null;
    }

    /// <summary>What the table among friends is drawn from, for the page's own key.</summary>
    private string? FriendsRankingStamp()
        => _social == null ? null : _rankingFriends + ":" + string.Join(",", _social.Friends.Select(f => f.UserId).OrderBy(id => id, StringComparer.Ordinal));

    private (IReadOnlyList<LeaderboardRow> Ranked, IReadOnlyList<PlacementRow> Placing) FriendsRanking(bool team)
    {
        bool Mine(string? id) => IsFriend(id) || IsViewer(id, RankingViewerId);
        var ranked = team ? CommunityStatsView.TeamRows(_communityStats) ?? Array.Empty<LeaderboardRow>() : CommunityStatsView.Rows(_communityStats);
        return (ranked.Where(r => Mine(r.UserId)).ToList(), CommunityStatsView.PlacementRows(_communityStats, team).Where(p => Mine(p.UserId)).ToList());
    }
}
