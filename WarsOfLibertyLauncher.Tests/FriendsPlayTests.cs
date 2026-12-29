using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Friends of design 168: whom to play with, their match under way and how it ended, the matches
/// of the two between their messages, and being told once when somebody comes.</summary>
[Collection("wpf-and-language")]
public class FriendsPlayTests
{
    private static readonly PlayerPresence Idle = new("idle", null);
    private static readonly PlayerPresence Waiting = new("in_room", "R1");
    private static readonly PlayerPresence Playing = new("in_game", "R2");
    private static readonly DateTime Now = new(2026, 12, 28, 21, 0, 0, DateTimeKind.Utc);

    private static SocialPerson P(string name) => new() { UserId = "demo-" + name, DisplayName = name };

    // ------------------------------------------------------------------- whom to play with

    [Fact]
    public void TheRoomIsTheSmallestWhereEverybodyFits()
    {
        Assert.Equal(new[] { RoomFormat.OneVOne, RoomFormat.TwoVTwo, RoomFormat.TwoVTwo, RoomFormat.ThreeVThree, RoomFormat.ThreeVThree },
            Enumerable.Range(1, PlayPicks.Most).Select(PlayPicks.FormatFor));
        Assert.Equal(new[] { 0, 1, 0, 1, 0 }, Enumerable.Range(1, PlayPicks.Most).Select(PlayPicks.Missing));
        // The most that can be marked fill the largest room with a format.
        Assert.Equal(0, PlayPicks.Missing(PlayPicks.Most));
        Assert.Equal("", PlayPicks.RoomText(0));
    }

    [Fact]
    public void WhoIsFreeComesFirstAndWhoPlaysCannotBeMarked()
    {
        var where = new Dictionary<string, PlayerPresence?> { ["demo-A"] = Playing, ["demo-B"] = Waiting, ["demo-C"] = Idle, ["demo-D"] = null };
        Assert.Equal(new[] { "C", "B", "A" }, PlayPicks.Listed(new[] { P("A"), P("B"), P("C"), P("D") }, id => where[id]).Select(l => l.Person.DisplayName));
        var marked = new HashSet<string> { "demo-A", "demo-B", "demo-D" };
        Assert.True(PlayPicks.DropWhoCannotCome(marked, id => where[id]));
        Assert.Equal(new[] { "demo-B" }, marked);
    }

    // ------------------------------------------------------------------- tell me when they come

    [Fact]
    public void WhoWasAskedAboutIsToldOnceAndEachAccountHasItsOwn()
    {
        var asked = new List<string>();
        OnlineWaits.Toggle(asked, "me", "a");
        OnlineWaits.Toggle(asked, "me", "b");
        OnlineWaits.Toggle(asked, "other", "a");
        Assert.Empty(OnlineWaits.Came(asked, "me", _ => false, _ => true, out var changed));
        Assert.False(changed);
        Assert.Equal(new[] { "a" }, OnlineWaits.Came(asked, "me", id => id == "a", _ => true, out changed));
        Assert.True(changed);
        Assert.Empty(OnlineWaits.Came(asked, "me", id => id == "a", _ => true, out _));
        Assert.True(OnlineWaits.Has(asked, "other", "a"));
        // No longer a friend: it goes with nothing said.
        Assert.Empty(OnlineWaits.Came(asked, "me", _ => true, _ => false, out changed));
        Assert.True(changed);
        Assert.False(OnlineWaits.Has(asked, "me", "b"));
        for (var i = 0; i < OnlineWaits.Most + 3; i++) OnlineWaits.Toggle(asked, "me", "p" + i);
        Assert.Equal(OnlineWaits.Most, asked.Count(a => a.StartsWith("me|", StringComparison.Ordinal)));
        Assert.True(OnlineWaits.Has(asked, "other", "a"));
    }

    // ------------------------------------------------------------------- how their match ended

    private static LobbyLiveResponse Ended(params (string Id, int Team, double Result)[] players) => new()
    {
        Title = "Revancha \u00B7 Ranked", ModId = "wol",
        Result = new LobbyLiveResult
        {
            EndedAt = Now.AddMinutes(-1).ToString("yyyy-MM-ddTHH:mm:ssZ"), DurationSeconds = 24 * 60,
            Players = players.Select(p => new LobbyLiveResultPlayer { Id = p.Id, DisplayName = p.Id.ToUpperInvariant(), Team = p.Team, Result = p.Result }).ToList(),
        },
    };

    [Fact]
    public void THE_ONE_THAT_MATTERS_AnEndingIsAskedForOnceAndSaidForAWhile()
    {
        var results = new FriendResults();
        PlayerPresence? at = Playing;
        List<string> Seen(DateTime when) => results.Left(new[] { "a" }, _ => at, when);
        Assert.Empty(Seen(Now));
        Assert.Empty(Seen(Now));
        at = Idle;
        Assert.Equal(new[] { "R2" }, Seen(Now));
        Assert.Empty(Seen(Now));
        // Asked too soon: nothing yet, and it is asked again when the server announces that match.
        Assert.False(results.Answered("R2", new LobbyLiveResponse { Phase = "ended" }, "me", Now));
        Assert.Equal(new[] { "R2" }, results.StillOwed(new[] { "x", "a" }));
        Assert.True(results.Answered("R2", Ended(("a", 1, 1), ("b", 2, 0)), "me", Now));
        Assert.Empty(results.StillOwed(new[] { "a" }));
        var won = results.Of("a", Now)!;
        Assert.Equal((true, 24, "Revancha"), (won.Won, won.Minutes, won.Title));
        Assert.Equal(new[] { "B" }, won.Against);
        Assert.Null(results.Of("a", Now.AddMinutes(15)));
        // A new match, and the one before is no longer news.
        at = new PlayerPresence("in_game", "R3");
        Seen(Now);
        Assert.Null(results.Of("a", Now));
    }

    [Fact]
    public void OnesOwnMatchAndOneNobodyWonAreNotNews()
    {
        FriendResult? After(LobbyLiveResponse live)
        {
            var results = new FriendResults();
            results.Left(new[] { "a" }, _ => Playing, Now);
            results.Left(new[] { "a" }, _ => null, Now);
            results.Answered("R2", live, "me", Now);
            return results.Of("a", Now);
        }
        Assert.NotNull(After(Ended(("a", 1, 0), ("b", 2, 1))));
        Assert.Null(After(Ended(("a", 1, 1), ("me", 2, 0))));
        Assert.Null(After(Ended(("a", 1, .5), ("b", 2, .5))));
        // A match from before: the room was read long after it ended.
        Assert.Null(After(new LobbyLiveResponse { Result = new LobbyLiveResult { EndedAt = "2026-12-28T20:00:00Z", Players = Ended(("a", 1, 1), ("b", 2, 0)).Result!.Players } }));
    }

    [Fact]
    public void FriendsWhoPlayedTogetherShareALineAndAgainstEachOtherTheyDoNot()
    {
        FriendResult R(string id, bool won, params string[] side) => new("demo-" + id, "X", "", "wol", won, side.Select(s => "demo-" + s).ToArray(), new[] { "Z" }, 20, Now);
        var of = new Dictionary<string, FriendResult?> { ["demo-A"] = R("A", true, "A", "B"), ["demo-B"] = R("B", true, "A", "B"), ["demo-C"] = R("C", false, "C") };
        var rows = FriendResults.Rows(new[] { P("A"), P("B"), P("C") }, id => of.GetValueOrDefault(id));
        Assert.Equal(new[] { "A,B", "C" }, rows.Select(r => string.Join(",", r.People.Select(p => p.DisplayName))));
        Assert.Equal("A, B " + Strings.Get("FrAnd") + " C", FriendResults.Names(new[] { "A", "B", "C" }));
    }

    // ------------------------------------------------------------------- the match under way

    [Fact]
    public void TheFriendIsAtTheLeftWithTheirOwnChanceAndRecord()
    {
        var live = PreviewSocialPlay.Live("o", Now).Result;
        var near = FriendMatch.Of(live, "demo-Aluclown", Now)!;
        Assert.Equal(("Aluclown", 75, (3, 2), 14, 22), (near.Near[0].Name, near.NearOdds, near.Between, near.Minutes, near.Usual));
        var far = FriendMatch.Of(live, "demo-Almirante", Now)!;
        Assert.Equal(("Almirante", 25, (2, 3)), (far.Near[0].Name, far.NearOdds, far.Between));
        Assert.False(near.Overtime);
        Assert.True(FriendMatch.Of(live, "demo-Aluclown", Now.AddMinutes(9))!.Overtime);
        // Over, or not begun: there is no match to look at.
        live.Phase = "ended";
        Assert.Null(FriendMatch.Of(live, "demo-Aluclown", Now));
    }

    [Fact]
    public void ATeamMatchSaysWhoLeftAndAPlacementWhyThereIsNoForecast()
    {
        var team = FriendMatch.Of(PreviewSocialPlay.Live("q", Now).Result, "demo-Aluclown", Now)!;
        Assert.Equal(Strings.Format("FrLeftOne", "Boyero", 1, 2), team.LeftSays);
        Assert.Equal((RoomFormat.TwoVTwo, 46, null), (team.Format, team.NearOdds, team.Between));
        var placing = FriendMatch.Of(PreviewSocialPlay.Live("r", Now).Result, "demo-Aluclown", Now)!;
        Assert.Null(placing.NearOdds);
        Assert.Equal(Strings.Format("FrNoOddsPlacing", "Almirante"), placing.NoOdds);
        Assert.Equal(Strings.Get(RankAges.NameKey(RankAge.Discovery)), placing.Far[0].Rating);
    }

    /// <summary>The server of before 2026-12-28 sends none of the new parts: what there is is shown.</summary>
    [Fact]
    public void AnOlderServerShowsWhoPlaysAndForHowLong()
    {
        var live = PreviewSocialPlay.Live("o", Now).Result;
        (live.Odds, live.HeadToHead, live.UsualSeconds, live.Left) = (null, null, null, null);
        var match = FriendMatch.Of(live, "demo-Aluclown", Now)!;
        Assert.Equal((1, 1, 14, null, null, ""), (match.Near.Count, match.Far.Count, match.Minutes, match.Usual, match.NearOdds, match.NoOdds));
    }

    // ------------------------------------------------------------------- the matches between the messages

    private static DirectMessage Message(long id, DateTime utc) => new() { Id = id, FromId = "demo-Malinche", ToId = "me", Body = "m" + id, CreatedAt = new DateTimeOffset(utc).ToUnixTimeMilliseconds() };

    [Fact]
    public void AMatchGoesWhereItHappenedAndOpensItsDay()
    {
        var utc = DateTime.UtcNow;
        var matches = TalkMatches.For(PreviewSocialPlay.History(utc), "me", "demo-Malinche", "Malinche", DateTime.Now);
        Assert.Equal(3, matches.Count);
        Assert.Equal(new bool?[] { false, true, true }, matches.Select(m => m.Won));
        Assert.Equal(new[] { "", "+6", "+9" }, matches.Select(m => m.Delta));
        var messages = new[] { Message(1, utc.AddMinutes(-50)), Message(2, utc.AddMinutes(-40)) };
        var lines = TalkMatches.Lines(messages, matches, "me", more: false);
        Assert.Equal(new[] { "match", "match", "m1", "match", "m2" }, lines.Select(l => l.Said?.Message.Body ?? "match"));
        Assert.NotNull(lines[0].Day);
        // With older messages still to come, a match older than the first one here waits for them.
        Assert.Equal(new[] { "m1", "match", "m2" }, TalkMatches.Lines(messages, matches, "me", more: true).Select(l => l.Said?.Message.Body ?? "match"));
    }

    [Fact]
    public void ARematchIsOfferedOnlyWhileItMakesSense()
    {
        var matches = TalkMatches.For(PreviewSocialPlay.History(DateTime.UtcNow), "me", "demo-Malinche", "Malinche", DateTime.Now);
        TalkMatch? Of(PlayerPresence? at = null, bool friend = true, bool may = true, int later = 0)
            => TalkMatches.RematchOf(matches, at ?? Idle, friend, _ => may, DateTime.Now.AddMinutes(later));
        Assert.Same(matches[^1], Of());
        Assert.Null(Of(Playing));
        Assert.Null(Of(Waiting));
        Assert.Null(TalkMatches.RematchOf(matches, null, true, _ => true, DateTime.Now));
        Assert.Null(Of(friend: false));
        Assert.Null(Of(may: false));
        Assert.Null(Of(later: 20));
        // A match of four is not one of the two.
        Assert.Null(TalkMatches.RematchOf(matches.Take(2).ToList(), Idle, true, _ => true, matches[1].At));
    }

    // ------------------------------------------------------------------- the window

    private static void Run(Action body) => Assert.Null(DialogXamlTests.RunOnStaThread(body));

    private static T? Find<T>(DependencyObject under, string id) where T : FrameworkElement
    {
        foreach (var child in LogicalTreeHelper.GetChildren(under).OfType<FrameworkElement>())
        {
            if (child is T it && AutomationProperties.GetAutomationId(child) == id) return it;
            if (Find<T>(child, id) is { } found) return found;
        }
        return null;
    }

    private static IEnumerable<string> TextsIn(DependencyObject under)
        => (under is TextBlock t ? new[] { new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text } : Array.Empty<string>())
            .Concat(LogicalTreeHelper.GetChildren(under).OfType<DependencyObject>().SelectMany(TextsIn));

    private static void Press(DependencyObject under, string id) => Find<Button>(under, id)!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static SocialWindow Open(string variant, SocialHost host, string? with = null, double width = 1040)
    {
        var hub = new SocialHub(new PreviewSocialApi(variant, DateTimeOffset.Now), PreviewSocialApi.Me, PreviewSocialApi.PresenceIn(variant));
        // What the header leaves out when narrow is asked of the window, not of its content.
        var w = new SocialWindow(hub, host) { Width = width };
        w.LoadAsync(with == null ? null : P(with)).GetAwaiter().GetResult();
        return w;
    }

    private static FriendRoom Match(string id) => new(id, "Revancha", "Competitiva 1v1", 2, 2, true, "14 min", null, false, "wol");

    [Fact]
    public void THE_ONE_THAT_MATTERS_WhoIsMarkedIsCalledAndTheMarksStayUntilTheRoomIsMade() => Run(() =>
    {
        var asked = new List<string>();
        var made = false;
        var w = Open("n", new SocialHost
        {
            OpenRoom = people =>
            {
                asked.Add(string.Join(",", people.Select(p => p.DisplayName)));
                return Task.FromResult(made);
            },
        });
        void Pick(string name)
        {
            var box = Find<ToggleButton>(w.HomeRows, "Pick:demo-" + name)!;
            // The way a screen reader does it, with no click.
            box.IsChecked = box.IsChecked != true;
        }
        Assert.False(Find<ToggleButton>(w.HomeRows, "Pick:demo-Aluclown")!.IsEnabled);
        Assert.Equal(Strings.Get("FrPlayButton"), Find<Button>(w.HomeRows, "OpenRoom")!.Content);
        Pick("Kaiser");
        Pick("Malinche");
        Assert.Equal(Strings.Format("FrPlayOpenMany", 2), Find<Button>(w.HomeRows, "OpenRoom")!.Content);
        // "Create room" was cancelled: they are still marked.
        Press(w.HomeRows, "OpenRoom");
        Assert.True(Find<ToggleButton>(w.HomeRows, "Pick:demo-Kaiser")!.IsChecked);
        made = true;
        Press(w.HomeRows, "OpenRoom");
        Assert.False(Find<ToggleButton>(w.HomeRows, "Pick:demo-Kaiser")!.IsChecked);
        Press(w.HomeRows, "OpenRoom");
        Assert.Equal(new[] { "Kaiser,Malinche", "Kaiser,Malinche", "" }, asked);
        // Five, and no more boxes take a mark.
        foreach (var name in new[] { "Kaiser", "Malinche", "Cuzco", "Siux", "Rioplatense" }) Pick(name);
        Assert.False(Find<ToggleButton>(w.HomeRows, "Pick:demo-Bicorne")!.IsEnabled);
        Assert.True(Find<ToggleButton>(w.HomeRows, "Pick:demo-Siux")!.IsEnabled);
    });

    /// <summary>Marking somebody draws the card again, and the keyboard was left at the top of the window.</summary>
    [Fact]
    public void WithTheKeyboardTheFocusStaysWhereItPressed() => Run(() =>
    {
        var w = Open("n", new SocialHost { OpenRoom = _ => Task.FromResult(false) });
        w.ShowActivated = true;
        w.Show();
        try
        {
            w.UpdateLayout();
            var box = Find<ToggleButton>(w.HomeRows, "Pick:demo-Kaiser")!;
            System.Windows.Input.FocusManager.SetFocusedElement(w, box);
            if (!ReferenceEquals(System.Windows.Input.Keyboard.Focus(box), box)) return; // a desktop that gives no window the keyboard
            box.IsChecked = true;
            w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var now = Find<ToggleButton>(w.HomeRows, "Pick:demo-Kaiser")!;
            Assert.NotSame(box, now);
            Assert.Same(now, System.Windows.Input.Keyboard.FocusedElement);
        }
        finally
        {
            w.Close();
            w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    });

    [Fact]
    public void InARoomOrLookingForARivalThereIsNothingToOpen() => Run(() =>
    {
        Task<bool> Yes(IReadOnlyList<SocialPerson> _) => Task.FromResult(true);
        Assert.Null(Find<Button>(Open("n", new SocialHost { OpenRoom = Yes, Searching = () => true }).HomeRows, "OpenRoom"));
        var own = new OwnRoom(new FriendRoom("M", "Mine", "Casual", 1, 2, false, null, null, false, "wol"), "", Alone: true);
        Assert.Null(Find<Button>(Open("n", new SocialHost { OpenRoom = Yes, Mine = () => own }).HomeRows, "OpenRoom"));
        // With few connected there is no search, and with more than fit there is.
        Assert.Null(Find<TextBox>(Open("n", new SocialHost { OpenRoom = Yes }).HomeRows, "PickSearch"));
        var many = Open("v", new SocialHost { OpenRoom = Yes });
        Find<TextBox>(many.HomeRows, "PickSearch")!.Text = "dor3";
        Assert.Null(Find<ToggleButton>(many.HomeRows, "Pick:demo-Jugador1"));
        Assert.NotNull(Find<ToggleButton>(many.HomeRows, "Pick:demo-Jugador3"));
        Assert.Equal("dor3", Find<TextBox>(many.HomeRows, "PickSearch")!.Text);
    });

    [Fact]
    public void WithNoSeatLeftNobodyElseIsCalled() => Run(() =>
    {
        var room = new FriendRoom(PreviewSocialPlay.OwnRoom, "WoL 2v2", "Casual", 2, 4, false, null, null, false, "wol");
        var own = new OwnRoom(room, "", Alone: false);
        var w = Open("w", new SocialHost { Mine = () => own, Invite = _ => { }, Invited = id => id == "demo-Siux" });
        // Who came in, who was called, and then the rest.
        var said = TextsIn(w.HomeRows).ToList();
        Assert.True(said.IndexOf(Strings.Get("FrCameIn")) < said.IndexOf(Strings.Get("FrInviteSent")));
        Assert.NotNull(Find<Button>(w.HomeRows, "Invite:demo-Malinche"));
        Assert.Null(Find<Button>(w.HomeRows, "Invite:demo-Kaiser"));
        own = own with { Room = room with { Seated = 4 } };
        w.RefreshPresence();
        Assert.Null(Find<Button>(w.HomeRows, "Invite:demo-Malinche"));
    });

    /// <summary>"Rather than a request a match": nothing is asked for a window nobody can see.</summary>
    [Fact]
    public void AMatchIsOnlyAskedForWhileItIsUnfoldedAndSeen() => Run(() =>
    {
        var asked = 0;
        var host = new SocialHost
        {
            RoomOf = Match, TellMe = _ => { },
            Live = _ =>
            {
                asked++;
                return PreviewSocialPlay.Live("o", DateTime.UtcNow);
            },
        };
        var w = Open("o", host, "Aluclown");
        Assert.Equal(0, asked);
        w.Left = w.Top = -9000;
        w.ShowActivated = false;
        w.Show();
        try
        {
            w.RefreshPresence();
            Assert.Equal(1, asked);
            Assert.Equal(Visibility.Visible, w.MatchCard.Visibility);
            w.RefreshPresence();
            Assert.Equal(1, asked);
            // Always with when it is from: alone it reads as how the match is going.
            var said = TextsIn(w.MatchCard).ToList();
            Assert.Contains(Strings.Format("MpPercentValue", 75), said);
            Assert.Contains(Strings.Get("FrOddsWhen"), said);
            // Folded by the player, it stays so.
            Press(w.StripCard, "Fold:demo-Aluclown");
            Assert.Equal(Visibility.Collapsed, w.MatchCard.Visibility);
            w.RefreshPresence();
            Assert.Equal(Visibility.Collapsed, w.MatchCard.Visibility);
            Assert.Equal(1, asked);
        }
        finally
        {
            w.Close();
            // Its title bar lets go of the language on Unloaded, which waits for its turn: without it the
            // next test that changes the language calls into this thread, already gone.
            w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    });

    [Fact]
    public void ARematchLeavesItsTickWhereItWasPressed() => Run(() =>
    {
        var invited = false;
        var asked = new List<string>();
        var history = PreviewSocialPlay.History(DateTime.UtcNow);
        var w = Open("p", new SocialHost
        {
            OpenRoom = _ => Task.FromResult(true), History = () => history, CanRematch = _ => true, Invited = _ => invited,
            Rematch = (p, row) =>
            {
                asked.Add(p.DisplayName + " " + row.MapName);
                invited = true;
                return Task.CompletedTask;
            },
        }, "Malinche");
        // Two buttons for nearly the same would be one too many.
        Assert.Null(Find<Button>(w.StripCard, "Play:demo-Malinche"));
        Press(w.TalkRows, "Rematch");
        Assert.Equal(new[] { "Malinche Patagonia" }, asked);
        Assert.Null(Find<Button>(w.TalkRows, "Rematch"));
        Assert.Contains(Strings.Get("FrInviteSent"), TextsIn(w.TalkRows));
        Assert.Equal(3, w.TalkRows.Children.OfType<Border>().Count(b => SocialWindow.MatchLineTag.Equals(b.Tag)));
    });

    [Fact]
    public void TheScoreOpensItsMatchesAndAnotherConversationClosesThem() => Run(() =>
    {
        var history = PreviewSocialPlay.History(DateTime.UtcNow);
        SocialPerson? opened = null;
        var w = Open("a", new SocialHost { History = () => history, FactsOf = id => id == "demo-Kaiser" ? new PersonFacts(Wins: 8, Losses: 11) : new PersonFacts(), OpenProfile = p => opened = p }, "Kaiser");
        Press(w.HeadCard, "Against");
        Assert.True(w.AgainstOpen);
        var said = TextsIn(w.AgainstRows).ToList();
        // The totals are the header's; the last ones come from the history.
        Assert.Contains(Strings.Format("MpProfileVersusRecord", 8, 11, 19), said);
        Assert.Equal((1, 2), (said.Count(s => s == Strings.Get("MpProfileVersusYouWon")), said.Count(s => s == Strings.Get("MpProfileVersusYouLost"))));
        w.OpenAsync(P("Malinche")).GetAwaiter().GetResult();
        Assert.False(w.AgainstOpen);
        w.OpenAsync(P("Kaiser")).GetAwaiter().GetResult();
        Press(w.HeadCard, "Against");
        Press(w.AgainstRows, "AgainstProfile");
        Assert.False(w.AgainstOpen);
        Assert.Equal("Kaiser", opened?.DisplayName);
    });

    [Fact]
    public void CongratulatingStartsTheMessageAndSendsNothing() => Run(() =>
    {
        var began = DateTime.UtcNow;
        var w = Open("s", new SocialHost { OpenRoom = _ => Task.FromResult(true), Ended = id => PreviewSocialPlay.Ended("s", id, began) }, "Malinche");
        var before = w.TalkRows.Children.Count;
        Press(w.StripCard, "Cheer:demo-Malinche");
        Assert.Equal(Strings.Get("FrCheerDraft"), w.Entry.Text);
        Assert.Equal(before, w.TalkRows.Children.Count);
    });

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void NothingOfTheNewPartsLosesASideOrABadgeOnAnyScale(double scale) => Run(() =>
    {
        var began = DateTime.UtcNow;
        var history = PreviewSocialPlay.History(began);
        var found = new List<string>();
        foreach (var (variant, with) in new[] { ("n", null), ("w", null), ("p", "Malinche"), ("t", (string?)"Bicorne") })
            foreach (var (width, height) in new[] { (1040.0, 720.0), (720.0, 460.0) })
            {
                var w = Open(variant, new SocialHost
                {
                    OpenRoom = _ => Task.FromResult(true), History = () => history, CanRematch = _ => true, Rematch = (_, _) => Task.CompletedTask,
                    RoomOf = Match, TellMe = _ => { }, RankGuide = (_, _) => { }, Ended = id => PreviewSocialPlay.Ended(variant, id, began),
                    FactsOf = _ => new PersonFacts(new ShownBadge(BadgeKind.Solo, RankAge.Sovereign, 1, null, 0), 1810, 8, 11),
                }, with, width);
                var content = (FrameworkElement)w.Content;
                w.Content = null;
                var host = new Border { Child = content, UseLayoutRounding = true };
                System.Windows.Media.TextOptions.SetTextFormattingMode(host, System.Windows.Media.TextFormattingMode.Display);
                ScaledLayout.Lay(host, scale, width, height);
                found.AddRange(WarsOfLibertyLauncher.Services.LayoutAudit.Audit(host, "friends").Where(f => f.Kind is "EDGE" or "BADGE").Select(f => $"{variant} {width}: {f.Where} {f.Detail}"));
            }
        Assert.Equal("", string.Join("\n", found));
    });
}
