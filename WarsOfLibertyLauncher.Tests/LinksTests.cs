using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Everything leads somewhere (design 168): each link opens what the table says, what leads nowhere
/// is not a link, and the way back puts the page as it was.</summary>
[Collection("wpf-and-language")]
public class LinksTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Run(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try { body(); }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    private static object? Call(MultiplayerTab tab, string method, params object?[] args)
        => typeof(MultiplayerTab).GetMethod(method, Private)!.Invoke(tab, args);

    private static object? Get(MultiplayerTab tab, string name) => typeof(MultiplayerTab).GetField(name, Private)!.GetValue(tab);
    private static void Set(MultiplayerTab tab, string name, object? value) => typeof(MultiplayerTab).GetField(name, Private)!.SetValue(tab, value);
    private static string Page(MultiplayerTab tab) => Get(tab, "_activeSubtab")!.ToString()!;
    private static string Mode(MultiplayerTab tab) => Get(tab, "_rankingMode")!.ToString()!;

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        foreach (var under in Walk(child)) yield return under;
    }

    private static List<Hyperlink> Links(DependencyObject root) => Walk(root).OfType<Hyperlink>().ToList();
    private static string Id(DependencyObject o) => AutomationProperties.GetAutomationId(o);
    private static Hyperlink Link(DependencyObject root, string id) => Assert.Single(Links(root), l => Id(l) == id);
    private static void Press(Hyperlink link) => link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, link));
    private static void Press(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static string Read(DependencyObject root)
        => string.Join("|", Walk(root).OfType<TextBlock>().Select(t => string.Concat(InlineLinks.Pieces(t).OfType<Run>().Select(r => r.Text))));

    /// <summary>What was left for the window's own queue, as a player's launcher runs it.</summary>
    private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

    private static MatchHistoryParticipant Side(string id, double result, string? civ = null, int team = 1)
        => new() { UserId = id, DisplayName = id, DiscordUsername = id, Result = result, Civ = civ, Team = team };

    private static CommunityMatch Match(string id = "m1", bool cup = false, params MatchHistoryParticipant[] players) => new()
    {
        Id = id, ModId = "wol", MapName = "ESOC_Hudson Bay", DurationSeconds = 1493, ReportedAt = DateTime.UtcNow.AddHours(-3).ToString("s"),
        Tournament = cup ? new MatchTournamentRef { Id = "cup", Name = "Copa", Round = 1, RoundsTotal = 3 } : null,
        Participants = players.Length > 0 ? players.ToList() : new() { Side("ana", 1, "Argentines"), Side("beto", 0, "British", 2) },
    };

    private static UIElement Row(MultiplayerTab tab, CommunityMatch match) => tab.LinkMatchRow(match, MultiplayerTab.BuildRankingMatchRow(match, vocab: null));

    private static MultiplayerTab WithMaps()
    {
        var tab = PersonLinksTests.SignedIn();
        Call(tab, "LearnMatchFilters", new object?[] { new[] { "q", "replay", "mod", "sort", "days", "kind", "decided", "civ", "map" } });
        return tab;
    }

    // ---- A match's row ----

    /// <summary>THE ONE THAT MATTERS: the names, the tournament and the map of a row are links to their own
    /// places, and the row reads exactly as it did without them.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ARowsPiecesLeadSomewhereAndItReadsTheSame() => Run(() =>
    {
        var tab = WithMaps();
        var match = Match(cup: true);
        var row = Row(tab, match);
        Assert.Equal(new[] { "Match:m1:Map", "Match:m1:Player:ana", "Match:m1:Player:beto", "Match:m1:Tournament" },
            Links(row).Select(Id).Where(i => !i.Contains(":Civ:")).OrderBy(i => i, StringComparer.Ordinal));
        Assert.Equal(Read(MultiplayerTab.BuildRankingMatchRow(match, vocab: null)), Read(row));
        Assert.All(Links(row), l =>
        {
            Assert.True(l.Focusable && System.Windows.Input.KeyboardNavigation.GetIsTabStop(l));
            Assert.NotEqual("", AutomationProperties.GetName(l));
            Assert.Null(l.TextDecorations);
        });

        Press(Link(row, "Match:m1:Player:beto"));
        Assert.True(tab.ProfileShowsOther);
    });

    /// <summary>Nobody signed in, no id, or a server that does not filter by map: the words, and no hand.</summary>
    [Fact]
    public void WhatLeadsNowhereIsNotALink() => Run(() =>
    {
        Assert.Empty(Links(Row(new MultiplayerTab(), Match(cup: true))));

        // Today's server filters by civilization and not by map.
        var older = PersonLinksTests.SignedIn();
        Call(older, "LearnMatchFilters", new object?[] { new[] { "civ" } });
        Assert.DoesNotContain(Links(Row(older, Match())), l => Id(l) == "Match:m1:Map");

        var tab = WithMaps();
        var nobody = Match(players: new[] { Side("", 1), Side("beto", 0, team: 2) });
        nobody.MapName = null;
        Assert.Equal(new[] { "Match:m1:Player:beto" }, Links(Row(tab, nobody)).Select(Id));
    });

    // ---- The matches of a map ----

    /// <summary>A map opens Matches with it chosen and everything else off, and its cross takes it away.</summary>
    [Fact]
    public void AMapOpensItsMatchesAndTheCrossTakesItAway() => Run(() =>
    {
        var tab = WithMaps();
        Set(tab, "_matchesQuery", "beto");
        Set(tab, "_matchesDecidedOnly", true);
        Press(Link(Row(tab, Match()), "Match:m1:Map"));
        Assert.Equal(("Ranking", "Matches"), (Page(tab), Mode(tab)));
        Assert.Equal("ESOC_Hudson Bay", Get(tab, "_matchesMap"));
        Assert.Equal(("", false), (Get(tab, "_matchesQuery"), Get(tab, "_matchesDecidedOnly")));

        Call(tab, "FillMatchesPicks");
        var picks = (List<FrameworkElement>)Get(tab, "_matchesPicks")!;
        Assert.Contains("Mapa: ESOC Hudson Bay", Read(Assert.Single(picks)));
        Press(Assert.Single(Walk(picks[0]).OfType<Button>(), b => Id(b) == "Matches:Pick:map"));
        Assert.Null(Get(tab, "_matchesMap"));
        Assert.Empty(picks);
    });

    // ---- One match in the History ----

    private static MatchHistoryRow Played(string id, int daysAgo = 0) => new()
    {
        Id = id, ModId = "wol", MapName = "Pampas", DurationSeconds = 1500, PlayerCount = 2, Result = 1, Competitive = true, Rated = true, Team = 1,
        RatingBefore = 1600, RatingAfter = 1612, EndedAt = DateTime.UtcNow.AddDays(-daysAgo).ToString("s"),
        Participants = new() { Side("me", 1), Side("ana", 0, team: 2) },
    };

    private static MultiplayerTab WithHistory(StackPanel body, params MatchHistoryRow[] rows)
    {
        var tab = PersonLinksTests.SignedIn(profile: body);
        Set(tab, "_historyRows", rows.ToList());
        return tab;
    }

    private static bool Says(DependencyObject root, string key) => Walk(root).OfType<TextBlock>().Any(t => t.Text == Strings.Get(key));

    /// <summary>THE ONE THAT MATTERS: "one of your matches was rated" opens THAT match, whatever the profile
    /// was showing: nothing, another section, or another player.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheNoticeOpensThatMatch() => Run(() =>
    {
        var body = new StackPanel();
        var tab = WithHistory(body, Played("v0"), Played("v1", 1), Played("v2", 2));

        void Lands()
        {
            Assert.False(tab.ProfileShowsOther);
            Assert.Equal("History", Get(tab, "_profileSection")!.ToString());
            Assert.Equal("v1", Get(tab, "_historyOpen"));
            Assert.Contains(Walk(body).OfType<FrameworkElement>(), e => Equals(e.Tag, MultiplayerTab.HistoryFactsTag));
        }

        tab.ShowHistory("v1");
        Lands();

        tab.OpenProfileOf("me", null);
        Assert.Null(Get(tab, "_historyOpen"));
        tab.ShowHistory("v1");
        Lands();

        tab.OpenProfileOf("ana", "Ana");
        Assert.True(tab.ProfileShowsOther);
        tab.ShowHistory("v1");
        Lands();
    });

    /// <summary>One that is no longer there: the History, with nothing open. A link says why; a notice says
    /// nothing.</summary>
    [Fact]
    public void AMatchThatIsGoneLeavesTheHistory() => Run(() =>
    {
        foreach (var fromALink in new[] { true, false })
        {
            var body = new StackPanel();
            var tab = WithHistory(body, Played("v0"), Played("v1", 1));
            if (fromALink) tab.OpenMatchOf("old", "me", null, saysOlder: true);
            else tab.ShowHistory("old");
            // It was asked for again, once, and the answer has no such match either.
            Set(tab, "_isRefreshingHistory", false);
            Call(tab, "RenderProfileTab");
            Assert.Null(Get(tab, "_historyOpen"));
            Assert.Equal(fromALink, Says(body, "LinkMatchOlder"));
            Assert.Contains(Walk(body).OfType<FrameworkElement>(), e => Id(e) == "Profile:Match:v0");
        }
    });

    /// <summary>Mine when I played it, or whoever won it; one nobody won, or with nobody known, opens nowhere.</summary>
    [Fact]
    public void AMatchOpensInMineOrInTheWinners()
    {
        static string? Of(string? me, params MatchHistoryParticipant[] players)
            => MultiplayerTab.WhoseMatch(players, p => p.UserId, p => p.Result == 1, me)?.UserId;
        Assert.Equal("me", Of("me", Side("ana", 1), Side("me", 0)));
        Assert.Equal("ana", Of("me", Side("beto", 0), Side("ana", 1), Side("eva", 1)));
        Assert.Equal("ana", Of(null, Side("beto", 0), Side("ana", 1)));
        Assert.Null(Of("me", Side("beto", 0.5), Side("ana", 0.5)));
        Assert.Null(Of("me", Side("", 1), Side("beto", 0)));
    }

    // ---- A tournament ----

    /// <summary>The tie a match was, in a bracket of one player a side or of teams; an older server does not
    /// say which match a tie was.</summary>
    [Fact]
    public void AMatchKnowsItsTie()
    {
        var detail = new TournamentDetail { Matches = new() { new TournamentMatch { Id = "r1p0", MatchId = "m1" }, new TournamentMatch { Id = "r1p1" } } };
        Assert.Equal("r1p0", MultiplayerTab.TieOf(detail, "m1"));
        Assert.Null(MultiplayerTab.TieOf(detail, "m2"));
        Assert.Null(MultiplayerTab.TieOf(detail, null));
        Assert.Null(MultiplayerTab.TieOf(null, "m1"));
    }

    // ---- The way back ----

    /// <summary>THE ONE THAT MATTERS: through four screens and back, each as it was left: what was written in
    /// the search, the filters, what was open and the pages of the list that had been read.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_FourScreensAndBackAsTheyWere() => Run(() =>
    {
        var tab = WithMaps();
        // A server with a table of teams.
        Set(tab, "_communityStats", StatsDemoData.Community());
        tab.RoomSearchBox.Text = "copa";

        // Rooms -> the matches of a map, half read and with a search of its own.
        Call(tab, "OpenMatchesOf", "Pampas", null, null, null);
        Set(tab, "_matchesQuery", "ana");
        Set(tab, "_matchesDecidedOnly", true);
        var list = (List<CommunityMatch>)Get(tab, "_matchesItems")!;
        list.AddRange(Enumerable.Range(0, 60).Select(i => Match("m" + i)));
        Set(tab, "_matchesCursor", "after60");
        Set(tab, "_matchesTotal", 214);
        Set(tab, "_matchesLoaded", true);
        // -> a civilization -> its matches -> a place in the ranking.
        ((System.Threading.Tasks.Task)Call(tab, "OpenCivCard", "wol", "Argentines", false)!).GetAwaiter().GetResult();
        Assert.Equal(("Stats", "Argentines"), (Page(tab), Get(tab, "_statsCivOpen")));
        Call(tab, "OpenMatchesOf", null, "Argentines", "wol", null);
        Assert.Equal((null, "Argentines", 0), (Get(tab, "_matchesMap"), Get(tab, "_matchesCiv"), list.Count));
        Call(tab, "OpenPlaceOf", "ana", true);
        Assert.Equal(("Ranking", "Team"), (Page(tab), Mode(tab)));
        Assert.Equal("Volver a Partidas", tab.Trail.Label);

        Assert.True(tab.GoBack());
        Assert.Equal(("Matches", "Argentines"), (Mode(tab), Get(tab, "_matchesCiv")));
        Assert.Equal("Volver a la civilización", tab.Trail.Label);

        Assert.True(tab.GoBack());
        Assert.Equal(("Stats", "Argentines"), (Page(tab), Get(tab, "_statsCivOpen")));
        Assert.Equal("Volver a Partidas", tab.Trail.Label);

        Assert.True(tab.GoBack());
        Assert.Equal(("Ranking", "Matches"), (Page(tab), Mode(tab)));
        Assert.Equal(("Pampas", null, "ana", true), (Get(tab, "_matchesMap"), Get(tab, "_matchesCiv"), Get(tab, "_matchesQuery"), Get(tab, "_matchesDecidedOnly")));
        Assert.Equal((60, "after60", 214), (list.Count, Get(tab, "_matchesCursor"), Get(tab, "_matchesTotal")));

        Assert.True(tab.GoBack());
        Assert.Equal("Rooms", Page(tab));
        Assert.Equal("copa", tab.RoomSearchBox.Text);
        Assert.False(tab.GoBack());
        Assert.Equal(Visibility.Collapsed, tab.ReturnButton.Visibility);
    });

    /// <summary>Half way down a list, and back to the same height.</summary>
    [Fact]
    public void HalfWayDownAListAndBack() => Run(() =>
    {
        var tab = WithMaps();
        Call(tab, "OpenMatchesOf", "Pampas", null, null, null);
        ((List<CommunityMatch>)Get(tab, "_matchesItems")!).AddRange(Enumerable.Range(0, 60).Select(i => Match("m" + i)));
        Set(tab, "_matchesLoaded", true);
        Set(tab, "_matchesLoading", false);
        Set(tab, "_matchesFetchedUtc", DateTime.UtcNow);
        Set(tab, "_matchesPaintKey", null);
        Call(tab, "RenderRankingMatches");
        void Lay()
        {
            tab.Measure(new Size(1280, 900));
            tab.Arrange(new Rect(0, 0, 1280, 900));
            tab.UpdateLayout();
        }
        Lay();
        Assert.True(tab.MatchesScroll.ScrollableHeight > 700, $"the list is {tab.MatchesScroll.ScrollableHeight} past the page");
        tab.MatchesScroll.ScrollToVerticalOffset(612);
        Lay();
        Call(tab, "OpenPlaceOf", "ana", false);
        Lay();
        Settle();
        Assert.True(tab.GoBack());
        Lay();
        Settle();
        Lay();
        Assert.Equal(612, tab.MatchesScroll.VerticalOffset, 1);
    });

    /// <summary>A tab starts from nothing, and so does signing out: behind them there is nowhere to return.</summary>
    [Fact]
    public void ATabForgetsTheWay() => Run(() =>
    {
        var tab = WithMaps();
        Call(tab, "OpenMatchesOf", "Pampas", null, null, null);
        Assert.Equal(1, tab.Trail.Count);
        Assert.Equal(Visibility.Visible, tab.ReturnButton.Visibility);
        Press(tab.SubtabStats);
        Assert.Equal(0, tab.Trail.Count);
        Assert.Equal(Visibility.Collapsed, tab.ReturnButton.Visibility);
    });

    /// <summary>"See the match" is there when there is a match, somebody to open and somebody signed in.</summary>
    [Fact]
    public void AMatchOnlyOpensForSomebodySignedIn() => Run(() =>
    {
        static Button? Of(MultiplayerTab tab, string? match, params MatchHistoryParticipant[] players)
            => (Button?)typeof(MultiplayerTab).GetMethod("BuildMatchButton", Private)!.MakeGenericMethod(typeof(MatchHistoryParticipant)).Invoke(tab, new object?[]
            {
                match, "X", 30.0, players, (Func<MatchHistoryParticipant, string?>)(p => p.UserId), (Func<MatchHistoryParticipant, string?>)(p => p.DisplayName),
                (Func<MatchHistoryParticipant, string?>)(p => p.AvatarUrl), (Func<MatchHistoryParticipant, bool>)(p => p.Result == 1),
            });
        var tab = PersonLinksTests.SignedIn();
        Assert.NotNull(Of(tab, "m1", Side("ana", 1), Side("beto", 0)));
        Assert.Null(Of(tab, null, Side("ana", 1), Side("beto", 0)));
        Assert.Null(Of(tab, "m1", Side("ana", 0.5), Side("beto", 0.5)));
        Assert.Null(Of(new MultiplayerTab(), "m1", Side("ana", 1), Side("beto", 0)));
        Press(Of(tab, "m1", Side("ana", 1), Side("beto", 0))!);
        Assert.True(tab.ProfileShowsOther);
        Assert.Equal("m1", Get(tab, "_historyOpen"));
    });
}
