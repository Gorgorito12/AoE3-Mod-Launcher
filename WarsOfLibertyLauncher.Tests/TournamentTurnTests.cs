using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// "It's your turn to play" (design 155g-155h): the number on the two tabs and the notice. And the
/// room the page gives the bracket at each size of the window (155a-155f).
/// </summary>
[Collection("wpf-and-language")]
public class TournamentTurnTests
{
    private static void OnSta(Action body, string language = "es")
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            var previous = Strings.Language;
            Strings.SetLanguage(language);
            try { body(); }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    // ---------------------------------------------------------------- the number

    [Fact]
    public void TheNumberCountsTournamentsWithAMatchWaiting()
    {
        var list = new TournamentListResponse
        {
            MyEntries = new()
            {
                new() { TournamentId = "a", Alert = "play" }, new() { TournamentId = "b", Alert = "join" },
                new() { TournamentId = "a", Alert = "play" }, new() { TournamentId = "c" },
            },
        };
        Assert.Equal(2, TournamentPage.Turns(list));
        Assert.Equal(0, TournamentPage.Turns(null));
        Assert.Equal(0, TournamentPage.Turns(new TournamentListResponse()));
    }

    /// <summary>One number on MULTIPLAYER: the tournaments' when there is one, else the new rooms',
    /// and none while the player is in there.</summary>
    [Theory]
    [InlineData(2, 5, false, 2)]
    [InlineData(0, 5, false, 5)]
    [InlineData(2, 5, true, 0)]
    [InlineData(0, 0, false, 0)]
    public void TheMultiplayerTabCarriesOneNumber(int turns, int rooms, bool open, int shown)
        => Assert.Equal(shown, MainWindow.MultiplayerCount(turns, rooms, open));

    [Fact]
    public void TheTabSaysTheNumberInWordsToo() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        Assert.Equal(Visibility.Collapsed, tab.SubtabTournamentsBadge.Visibility);
        int told = 0;
        tab.TournamentTurnsChanged += () => told++;
        tab.ShowDemoTournaments("big32");
        Assert.True(tab.TournamentTurns > 1);
        Assert.Equal(1, told);
        // Also with the page open, as in the design.
        Assert.Equal(Visibility.Visible, tab.SubtabTournamentsBadge.Visibility);
        Assert.Equal(tab.TournamentTurns.ToString(), tab.SubtabTournamentsCount.Text);
        Assert.Contains(MultiplayerTab.TurnsText(tab.TournamentTurns), AutomationProperties.GetName(tab.SubtabTournaments));
    });

    // ---------------------------------------------------------------- the notice

    private static TournamentUpdateNotice Frame(string kind, bool team = false, bool? byRival = null, bool rival = true) => new()
    {
        Kind = kind, TournamentId = "t", TournamentMatchId = "m", TournamentName = "Copa", Round = 2, RoundsTotal = 5, OpenedByRival = byRival,
        Rival = !rival ? null : new() { Name = team ? "Hermandad del Sur" : "Sombrerete", IsTeam = team, Seed = team ? 4 : null, UserId = team ? null : "u9", LadderRank = team ? null : 14, LadderRating = team ? null : 1342 },
    };

    [Fact]
    public void ATurnNamesTheRivalAndOffersMyRoom() => OnSta(() =>
    {
        var toast = new MultiplayerTab().TournamentToast(Frame("match_ready"));
        Assert.Equal("Te toca jugar contra Sombrerete", toast.Title);
        Assert.Equal("Copa · Octavos", toast.Body);
        Assert.Equal(new[] { AppToast.ToastButton.Solid, AppToast.ToastButton.Action }, toast.Actions.Select(a => a.Kind));
        Assert.Equal(ToastCause.Request, toast.Cause);
        Assert.Equal(RankAge.Fortress, toast.Person!.Badge!.Value.Age);
        Assert.Null(toast.Crest);
        // "The room is open" takes the place of "it's your turn".
        Assert.Equal(toast.Key, new MultiplayerTab().TournamentToast(Frame("room_opened", byRival: true)).Key);
    });

    [Fact]
    public void ARoomTheRivalOpenedIsJoined_AndMyTeamsOwnHasNobodysFace() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        var theirs = tab.TournamentToast(Frame("room_opened", team: true, byRival: true));
        Assert.Equal("Hermandad del Sur abrió la sala", theirs.Title);
        Assert.Equal(AppToast.ToastButton.Join, theirs.Actions[^1].Kind);
        Assert.Equal("HS", theirs.Crest!.Initials);
        Assert.NotNull(theirs.Crest.Fill);
        Assert.Null(theirs.Person);
        var ours = tab.TournamentToast(Frame("room_opened", team: true, byRival: false));
        Assert.Equal(Strings.Get("ToastTeamOpenedRoom"), ours.Title);
        Assert.Null(ours.Crest);
        Assert.Null(ours.Person);
    });

    /// <summary>An older server sends no rival: the words of before, and nobody made up.</summary>
    [Fact]
    public void WithoutARivalItSaysWhatItSaidBefore() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        foreach (var kind in new[] { "match_ready", "room_opened" })
        {
            var toast = tab.TournamentToast(Frame(kind, rival: false));
            Assert.Null(toast.Person);
            Assert.Null(toast.Crest);
            Assert.False(string.IsNullOrWhiteSpace(toast.Title));
        }
        Assert.Empty(tab.TournamentToast(Frame("match_done")).Actions);
    });

    /// <summary>With nobody in it, Participants said "No tournaments yet. Create the first one."</summary>
    [Fact]
    public void AnEmptyTournamentSaysNobodyHasEntered() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        tab.ShowDemoTournaments("registration");
        var t = (TournamentDetail)typeof(MultiplayerTab).GetField("_tournamentDetail", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(tab)!;
        t.Entrants = new();
        t.ConfirmedCount = 0;
        TournamentWhenTests.Click(TournamentWhenTests.Named(tab.TournamentDetailPanel, "TournamentTab:People"));
        var said = TournamentWhenTests.Under<TextBlock>(tab.TournamentDetailPanel).Select(b => b.Text).ToList();
        Assert.Contains(Strings.Get("TpNobodyYet"), said);
        Assert.DoesNotContain(Strings.Get("MpTournamentsEmpty"), said);
    });

    // ---------------------------------------------------------------- the six sizes

    /// <summary>What each window of the design holds, with nothing measured wider than it drew.</summary>
    [Theory]
    //          window         content  wide   low    chips  box
    [InlineData(1100, 700, 1100, false, true, false, false)]   // 155a
    [InlineData(900, 620, 1098, false, true, false, false)]    // 155b, drawn at 82 %
    [InlineData(1280, 672, 1280, false, true, false, false)]   // 155c
    [InlineData(1366, 720, 1366, false, true, false, true)]    // 155d
    [InlineData(1536, 816, 1536, true, true, true, false)]     // 155e
    [InlineData(1920, 1032, 1920, true, false, true, true)]    // 155f
    public void EachWindowOfTheDesignHoldsWhatItShows(double w, double h, double content, bool wide, bool low, bool chips, bool box)
    {
        double detail = TournamentPageLayout.DetailWidth(content, w, open: true);
        var page = TournamentPageLayout.For(w, h, detail);
        Assert.Equal((wide, low), (page.Wide, page.Low));
        var row = TournamentToolRow.For(detail, false, true, true, false, 0, 0, 0);
        Assert.Equal((chips, box, true, true), (row.RoundChips, row.SearchBox, row.Zoom, row.GoMine));
        // Folding the list never takes a tool away.
        var folded = TournamentToolRow.For(TournamentPageLayout.DetailWidth(content, w, open: false), false, true, true, false, 0, 0, 0);
        Assert.True(!chips || folded.RoundChips);
    }

    [Fact]
    public void WhatGivesWayComesBackAndNothingIsLost()
    {
        // Searching in a narrow row puts the zoom and the button away for as long as it lasts.
        var searching = TournamentToolRow.For(744, false, true, true, true, 0, 0, 0);
        Assert.Equal((true, false, false), (searching.SearchBox, searching.Zoom, searching.GoMine));
        // Who organises has a third tab: the way to their own match goes into the menu.
        var organiser = TournamentToolRow.For(744, true, true, true, false, 0, 0, 0);
        Assert.Equal((false, true), (organiser.GoMine, organiser.GoMineInMenu));
        // English and six rounds are measured: what does not fit goes, whatever the design's numbers say.
        Assert.False(TournamentToolRow.For(1461, false, true, true, false, withChips: 1500, withMenu: 900, boxExtra: 186).RoundChips);
        // With large text the button goes before the row breaks in two.
        var large = TournamentToolRow.For(744, false, true, true, false, withChips: 1200, withMenu: 760, boxExtra: 186);
        Assert.Equal((false, true, true), (large.GoMine, large.GoMineInMenu, large.Zoom));
        // The other tabs have only the search.
        Assert.Equal((true, false, false), (TournamentToolRow.For(744, false, true, false, false, 0, 0, 0) is var p ? (p.SearchBox, p.Zoom, p.GoMine) : default));
    }

    /// <summary>
    /// The tab "Participants 5 · 2 to decide" lost its right edge on a screen at 125 %: measured by hand
    /// before its first layout, its text kept a width that was not the one it was drawn with. So in a
    /// window nothing is measured until it is loaded.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AToolIsNotMeasuredBeforeItIsLoaded() => OnSta(() =>
    {
        var host = new StackPanel();
        var window = new Window { Content = host, Width = 400, Height = 200, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -4000, Top = -4000 };
        window.Show();
        try
        {
            window.UpdateLayout();
            var part = new Button { Content = "Participantes 5 · 2 por decidir" };
            host.Children.Add(part);
            Assert.Equal(0, MultiplayerTab.ToolWidth(part));
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Assert.True(part.IsLoaded);
            Assert.True(MultiplayerTab.ToolWidth(part) > 50);
            Assert.Equal(0, MultiplayerTab.ToolWidth(null));
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public void NoTabIsNarrowerThanItsWords(string language) => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        var window = new Window { Content = tab, Width = 1100, Height = 700, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -4000, Top = -4000 };
        window.Show();
        try
        {
            window.UpdateLayout();
            // The page is drawn with the window already there, as it always is for a player.
            tab.ShowDemoTournaments("registration");
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            window.UpdateLayout();
            var tabs = TournamentWhenTests.Under<Button>(tab.TournamentDetailPanel)
                .Where(b => AutomationProperties.GetAutomationId(b).StartsWith("TournamentTab:", StringComparison.Ordinal)).ToList();
            Assert.True(tabs.Count >= 2);
            foreach (var button in tabs)
            {
                var words = (FrameworkElement)button.Content;
                double drawn = words.TranslatePoint(new Point(words.ActualWidth, 0), button).X;
                Assert.True(drawn <= button.ActualWidth - button.Padding.Right + 1, $"{AutomationProperties.GetName(button)}: words end at {drawn}, button {button.ActualWidth}");
            }
        }
        finally { window.Close(); }
    }, language);

    /// <summary>With the text at 125 %, "+ New tournament" ran past its half of the row and was cut.</summary>
    [Fact]
    public void TheCreateButtonTakesMoreThanItsHalfWhenItsWordsNeedIt() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        tab.Resources["SetRowDescSize"] = 15.6d;
        var window = new Window { Content = tab, Width = 1100, Height = 700, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -4000, Top = -4000 };
        window.Show();
        try
        {
            tab.ShowDemoTournaments("big32");
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            window.UpdateLayout();
            var cuts = LayoutAudit.Audit(tab.TournamentsListOpenView, "list").Where(f => f.Kind == "CUT").ToList();
            Assert.True(cuts.Count == 0, string.Join("; ", cuts.Select(f => f.Text + " " + f.Detail)));
            Assert.True(tab.TournamentCreateButton.ActualWidth > tab.TournamentsMyTeamsButton.ActualWidth);
        }
        finally { window.Close(); }
    }, "en");

    /// <summary>Under this width the two sides share what there is: the short name keeps its own.</summary>
    [Fact]
    public void ARowThatShrinksTakesItFromTheLongOne() => OnSta(() =>
    {
        TextBlock Name(string text) => new() { Text = text, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock shortOne = Name("Ana"), fixedOne = Name("VS"), longOne = Name(new string('m', 80));
        var row = new ShrinkRow { Gap = 10 };
        ShrinkRow.SetShrinks(shortOne, true);
        ShrinkRow.SetShrinks(longOne, true);
        foreach (var part in new[] { shortOne, fixedOne, longOne }) row.Children.Add(part);
        shortOne.Measure(new Size(double.PositiveInfinity, 100));
        double natural = shortOne.DesiredSize.Width;
        row.Measure(new Size(300, 100));
        Assert.Equal(natural, shortOne.DesiredSize.Width, 1);
        Assert.InRange(row.DesiredSize.Width, 299, 301);
        row.Measure(new Size(5000, 100));
        Assert.True(longOne.DesiredSize.Width > 300);
    });

    /// <summary>The call card, in the low strip and beside the head, solo and by teams: nothing in it
    /// is cut without an ellipsis.</summary>
    [Theory]
    [InlineData("big32", false, 690)]
    [InlineData("big32", true, 470)]
    [InlineData("teams", false, 690)]
    [InlineData("teams", true, 470)]
    public void TheCallCardCutsNothingInEitherShape(string sample, bool wide, double width) => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        tab.ShowDemoTournaments(sample);
        tab._tournamentLayout = new TournamentPageLayout(wide, Low: true, 30);
        var t = tab.TournamentPreview.Detail(sample == "teams" ? TournamentDemoData.TeamsId : TournamentDemoData.Big32Id)!;
        var card = new Grid { Width = width };
        card.Children.Add(tab.BuildCallCard(t, TournamentDemoData.MeUserId)!);
        card.Measure(new Size(width, double.PositiveInfinity));
        card.Arrange(new Rect(0, 0, width, card.DesiredSize.Height));
        card.UpdateLayout();
        var cuts = LayoutAudit.Audit(card, "call").Where(f => f.Kind == "CUT").ToList();
        Assert.True(cuts.Count == 0, string.Join("; ", cuts.Select(f => f.Text + " " + f.Detail)));
    });

    // ---------------------------------------------------------------- the badges

    /// <summary>In a bracket drawn small the badges are specks and the names need the room.</summary>
    [Fact]
    public void TheBracketPutsItsBadgesAwayWhenItIsSmall() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        tab.ShowDemoTournaments("big32");
        List<FrameworkElement> Badges() => TournamentWhenTests.Under<FrameworkElement>(TournamentPageTests.BracketSheet(tab)).Where(e => e.Tag is RankAge).ToList();
        static bool Shown(FrameworkElement badge)
        {
            for (DependencyObject? d = badge; d != null; d = LogicalTreeHelper.GetParent(d))
                if (d is Canvas) return true;
                else if (d is UIElement { Visibility: not Visibility.Visible }) return false;
            return true;
        }
        Assert.NotEmpty(Badges());
        Assert.All(Badges(), b => Assert.True(Shown(b)));
        var minus = TournamentWhenTests.Named(tab.TournamentDetailPanel, "TournamentZoomOut");
        for (int i = 0; i < 4; i++) TournamentWhenTests.Click(minus);
        Assert.All(Badges(), b => Assert.False(Shown(b)));
    });

    /// <summary>
    /// A badge's crown and laurel are painted past its box. Where rounding to the screen's pixels made
    /// the box a fraction bigger than its height, WPF cut it all off at the box.
    /// </summary>
    [Fact]
    public void NoBadgeIsCutToItsBoxAtAnySize() => OnSta(() =>
    {
        foreach (var width in Enumerable.Range(12, 24))
            foreach (var kind in new[] { BadgeKind.Solo, BadgeKind.Team })
            {
                var badge = RankBadge.BuildFor(new ShownBadge(kind, RankAge.Sovereign, 1, null, 0), width, "x", "", null, animated: false);
                var host = new StackPanel { UseLayoutRounding = true, Orientation = Orientation.Horizontal };
                host.Children.Add(badge);
                host.Measure(new Size(400, 400));
                host.Arrange(new Rect(host.DesiredSize));
                foreach (var part in TournamentWhenTests.Under<Grid>(host).Where(g => g.Tag is RankAge or RankBadge.TeamBadgeTag))
                    Assert.Null(LayoutInformation.GetLayoutClip(part));
            }
    });

    /// <summary>The photo with its badge, then the name: the badge hangs from the photo's edge.</summary>
    [Fact]
    public void TheRankingTableReadsPhotoBadgeName() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        tab.ShowDemoElo("93a");
        var photos = TournamentWhenTests.Under<FrameworkElement>(tab).Where(e => Equals(e.Tag, MultiplayerTab.RankingAvatarTag)
            && e.Parent is Grid face && face.Children.OfType<Border>().Any(b => Equals(b.Tag, MultiplayerTab.RankingBadgeSlotTag))).ToList();
        Assert.NotEmpty(photos);
        foreach (var photo in photos)
        {
            var face = (Grid)photo.Parent;
            Assert.Equal(RankedFace.FaceTag, face.Tag);
            var name = ((Grid)face.Parent).Children.OfType<TextBlock>().First();
            Assert.True(Grid.GetColumn(face) < Grid.GetColumn(name));
        }
    });

    /// <summary>Whatever ornament a rank has, the names of a column start at one place.</summary>
    [Fact]
    public void AColumnOfNamesLeavesTheWidestOrnamentItsRoom()
    {
        foreach (var width in new[] { 16d, 24, 30 })
        {
            double gap = RankBadgeArt.GapInColumn(width, 10);
            Assert.All(Enum.GetValues<RankAge>(), age => Assert.True(gap >= RankBadgeArt.GapToText(age, width, 10)));
        }
    }

    // ---------------------------------------------------------------- the questions

    /// <summary>What destroys nothing asks in blue (design 155n); cancelling stays red.</summary>
    [Fact]
    public void MakingItPrivateAsksInBlue() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        tab.ShowDemoTournaments("registration");
        TournamentWhenTests.Click(TournamentWhenTests.Named(tab.TournamentDetailPanel, "TournamentTab:Organise"));
        var change = TournamentWhenTests.Under<Button>(tab.TournamentDetailPanel).First(b => Equals(b.Content, Strings.Get("TpOrgVisibilityPrivate")));
        TournamentWhenTests.Click(change);
        var yes = TournamentWhenTests.Under<Button>(tab.TabRootGrid).Last(b => Equals(b.Content, Strings.Get("TpOrgVisibilityPrivate")));
        Assert.Same(Application.Current.FindResource("WindowPrimaryButton"), yes.Style);
    });
}
