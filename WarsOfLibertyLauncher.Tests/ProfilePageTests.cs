using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What designs 140 and 153 promise about the Profile window.</summary>
[Collection("wpf-and-language")]
public class ProfilePageTests
{
    private static IEnumerable<T> Under<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T found) yield return found;
            foreach (var deeper in Under<T>(child)) yield return deeper;
        }
    }

    private static DeckCardEntry Row(string card, int players)
        => new() { Civ = "British", Card = card, Players = players };

    /// <summary>
    /// The same two refusals the Statistics page makes: no share below the sample of decks, and
    /// none for a card in two decks or fewer.
    /// </summary>
    [Fact]
    public void TheComparisonSaysNothingBelowTheSample()
    {
        var thin = OwnDeckView.CompareWithCommunity(new[] { "A" }, "British",
            new[] { Row("A", DeckStatsView.MinDecksForPercent - 1) });
        Assert.Empty(thin.Shares);
        Assert.Empty(thin.Others);

        var solid = OwnDeckView.CompareWithCommunity(new[] { "A", "C" }, "British",
            new[] { Row("A", 6), Row("B", 5), Row("C", 2) });
        Assert.Equal(6, solid.Decks);
        Assert.Equal(100, solid.Shares["A"]);
        Assert.False(solid.Shares.ContainsKey("C"));
        Assert.Equal("B", Assert.Single(solid.Others).Card);
    }

    /// <summary>The comparison is about one civilization: a row of another is not this deck's.</summary>
    [Fact]
    public void TheComparisonReadsOnlyThatCivilization()
    {
        var rows = new[] { new DeckCardEntry { Civ = "Chinese", Card = "A", Players = 9 } };
        Assert.Equal(0, OwnDeckView.CompareWithCommunity(new[] { "A" }, "British", rows).Decks);
    }

    private static Button ById(DependencyObject root, string id)
        => Under<Button>(root).Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void InSpanish(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage("es");
                body();
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    /// <summary>The page of a sample, drawn into a panel of the width a window would give it.</summary>
    private static (MultiplayerTab Tab, StackPanel Body) Page(string scene = "profile", double width = 1100)
    {
        var tab = new MultiplayerTab();
        var body = new StackPanel { Width = width };
        tab.ProfileBodyOverride = body;
        tab.ShowDemoElo(scene);
        return (tab, body);
    }

    private static void Go(MultiplayerTab tab, StackPanel body, string section) => Click(ById(body, "ProfileTab:" + section));

    /// <summary>The players stay folded until asked for: a list of matches is what comes here. And one match
    /// is open at a time.</summary>
    [Fact]
    public void AMatchOpensWhereItIsAndClosesTheOneBefore() => InSpanish(() =>
    {
        var (tab, body) = Page();
        Go(tab, body, "History");
        var first = ById(body, "Profile:Match:demo-h1");
        var second = ById(body, "Profile:Match:demo-h2");
        var panel = (StackPanel)first.Parent;
        Assert.Single(panel.Children);

        Click(first);
        Assert.Equal(2, panel.Children.Count);
        // The row is the same element: the page was not drawn again, so the scroll and the focus stay.
        Assert.Same(first, ById(body, "Profile:Match:demo-h1"));

        Click(second);
        Assert.Single(panel.Children);
        Assert.Equal(2, ((StackPanel)second.Parent).Children.Count);
        Click(second);
        Assert.Single(((StackPanel)second.Parent).Children);
    });

    /// <summary>Every card of the summary leads to the section that has the rest, with what it is about chosen.</summary>
    [Fact]
    public void ARivalOpensTheMatchesAgainstThem() => InSpanish(() =>
    {
        var (_, body) = Page();
        var rival = Under<Button>(body).First(b => AutomationProperties.GetAutomationId(b).StartsWith("Profile:Rival:"));
        string name = AutomationProperties.GetName(rival);
        Click(rival);
        var chip = ById(body, "Profile:History:Pick");
        Assert.StartsWith("Contra " + name + ".", AutomationProperties.GetName(chip));
        // Of every kind: the figures of a rival come from their matches, whatever they were.
        Assert.Equal("active", ById(body, "Profile:History:All").Tag);
        int against = Under<Button>(body).Count(b => AutomationProperties.GetAutomationId(b).StartsWith("Profile:Match:"));
        Assert.True(against > 0);

        // Taking the chip off gives the rest back.
        Click(chip);
        Assert.True(Under<Button>(body).Count(b => AutomationProperties.GetAutomationId(b).StartsWith("Profile:Match:")) > against);
    });

    /// <summary>A latest match opens the history on that match, even when it is far down the list.</summary>
    [Fact]
    public void ALatestMatchOpensItsOwnRow() => InSpanish(() =>
    {
        var (_, body) = Page();
        Click(ById(body, "Profile:Latest:demo-h3"));
        Assert.Equal(2, ((StackPanel)ById(body, "Profile:Match:demo-h3").Parent).Children.Count);
    });

    private static int Matches(DependencyObject body)
        => Under<Button>(body).Count(b => AutomationProperties.GetAutomationId(b).StartsWith("Profile:Match:"));

    private static TextBox Search(DependencyObject body)
        => Under<TextBox>(body).Single(b => AutomationProperties.GetAutomationId(b) == "Profile:History:Search");

    /// <summary>
    /// Writing filters the list and the figures over it, in the same box: the caret and the focus stay. A
    /// search with nothing says so and offers the whole list back, which empties it.
    /// </summary>
    [Fact]
    public void TheSearchFiltersInPlaceAndASearchWithNothingOffersTheWholeList() => InSpanish(() =>
    {
        var (tab, body) = Page();
        Go(tab, body, "History");
        int all = Matches(body);
        var box = Search(body);
        box.Text = "aluclown";
        Assert.InRange(Matches(body), 1, all - 1);
        Assert.Same(box, Search(body));
        Assert.Contains(Under<Border>(body), b => Equals(b.Tag, MultiplayerTab.HistoryStripTag));

        box.Text = "nobody plays like this";
        Assert.Equal(0, Matches(body));
        Assert.DoesNotContain(Under<Border>(body), b => Equals(b.Tag, MultiplayerTab.HistoryStripTag));
        Click(ById(body, "Profile:History:Reset"));
        Assert.Equal(all, Matches(body));
        Assert.Equal("", Search(body).Text);
        Assert.Same(box, Search(body));
    });

    /// <summary>The page is rebuilt whole on every datum that lands: whoever was writing keeps the words.</summary>
    [Fact]
    public void ADatumThatLandsDoesNotEmptyTheSearch() => InSpanish(() =>
    {
        var (tab, body) = Page();
        Go(tab, body, "History");
        var box = Search(body);
        box.Text = "siux";
        int found = Matches(body);
        Go(tab, body, "History");
        Assert.Same(box, Search(body));
        Assert.Equal(("siux", found), (box.Text, Matches(body)));
    });

    /// <summary>
    /// On somebody else's page the side that is theirs is not "yours", also in a row opened by a click, long
    /// after the page was drawn.
    /// </summary>
    [Theory]
    [InlineData(true, "Tú")]
    [InlineData(false, "Gorgorito12")]
    public void ARowOpenedLaterStillKnowsWhosePageItIs(bool own, string side) => InSpanish(() =>
    {
        var row = EloDemoData.History()[1];
        var card = new MultiplayerTab().BuildHistoryRow(row, EloDemoData.ViewerId, own: own);
        Click(ById(card, "Profile:Match:" + row.Id));
        var words = Under<TextBlock>(card).Select(t => t.Text).ToList();
        Assert.Contains(words, t => t.StartsWith(side, StringComparison.Ordinal));
        if (!own) Assert.DoesNotContain(words, t => t.StartsWith("Tú", StringComparison.Ordinal));
    });

    [Fact]
    public void TheMedalsAreFilteredByWonAndToWin() => InSpanish(() =>
    {
        var (tab, body) = Page();
        Go(tab, body, "Achievements");
        int Tiles() => Under<Border>(body).Count(b => b.Tag is string s && s.StartsWith("AchvTile:"));
        int all = Tiles();
        Click(ById(body, "Profile:Medals:1"));
        int won = Tiles();
        Click(ById(body, "Profile:Medals:2"));
        int toWin = Tiles();
        Assert.True(won > 0 && toWin > 0);
        Assert.Equal(all, won + toWin);
    });

    private static List<string> Covers(DependencyObject panel) => Under<Button>(panel).Select(AutomationProperties.GetAutomationId)
        .Where(id => id.StartsWith("Profile:Cover:", StringComparison.Ordinal)).Select(id => id["Profile:Cover:".Length..]).ToList();

    /// <summary>
    /// The mods stand over the wars, a row of each until asked for more; a mod takes no medal and is put up at
    /// once. A server that would refuse them gets no mods.
    /// </summary>
    [Fact]
    public void AModCanBeTheCover() => InSpanish(() =>
    {
        var sample = EloDemoData.Profile();
        var tab = new MultiplayerTab { ProfileBodyOverride = new StackPanel { Width = 1100 } };
        tab.ShowDemoEloProfile(sample);
        var folded = Covers(tab.BuildCustomizePanel(sample.Standing));
        var mods = folded.Where(c => c.StartsWith(ProfileCoverView.ModPrefix, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(mods);
        Assert.Equal(mods, folded.Take(mods.Count));
        Assert.Equal(4, folded.Count - mods.Count);

        Click(ById(tab.BuildCustomizePanel(sample.Standing), "Profile:Cover:" + mods[^1]));
        Assert.Equal(mods[^1], sample.Standing.ProfileCoverShown);

        sample.Standing.ProfileCoverMods = null;
        Assert.DoesNotContain(Covers(tab.BuildCustomizePanel(sample.Standing)), c => c.StartsWith(ProfileCoverView.ModPrefix, StringComparison.Ordinal));
    });

    /// <summary>
    /// The picker shows every painting; only the ones of the wars won can be chosen, and choosing one puts it
    /// up. A locked one is not disabled (it says what unlocks it) and does nothing.
    /// </summary>
    [Fact]
    public void OnlyAPaintingOfAWarWonCanBeChosen() => InSpanish(() =>
    {
        var (tab, _) = Page();
        var standing = EloDemoData.Profile().Standing;
        var panel = tab.BuildCustomizePanel(standing);
        Click(ById(panel, "Profile:CoverWars"));
        panel = tab.BuildCustomizePanel(standing);
        var tiles = Under<Button>(panel).Where(b => AutomationProperties.GetAutomationId(b).StartsWith("Profile:Cover:war_")).ToList();
        Assert.Equal(AchievementArt.Ids.Count(), tiles.Count);
        Assert.All(tiles, t => Assert.True(t.IsEnabled));

        var sample = EloDemoData.Profile();
        var other = new MultiplayerTab { ProfileBodyOverride = new StackPanel { Width = 1200 } };
        other.ShowDemoEloProfile(sample);
        Click(ById(other.BuildCustomizePanel(sample.Standing), "Profile:CoverWars"));
        Button Tile(string id) => ById(other.BuildCustomizePanel(sample.Standing), "Profile:Cover:" + id);
        string locked = AchievementArt.Ids.First(id => !sample.Standing.ProfileCoversWon!.Contains(id));
        Click(Tile(locked));
        Assert.Equal("war_franco_prussian", sample.Standing.ProfileCoverShown);

        string won = sample.Standing.ProfileCoversWon!.Last();
        Click(Tile(won));
        Assert.Equal(won, sample.Standing.ProfileCoverShown);
        Assert.Equal(won, sample.Standing.ProfileCover);
        Click(ById(other.BuildCustomizePanel(sample.Standing), "Profile:CoverAuto"));
        Assert.Equal(ProfileCoverView.Auto, sample.Standing.ProfileCover);
    });

    /// <summary>An older server stores no cover and no badge: nothing to customize, so no button.</summary>
    [Fact]
    public void AnOlderServerHasNothingToCustomize() => InSpanish(() =>
    {
        var sample = EloDemoData.Profile();
        sample.Standing.ProfileCover = null;
        sample.Standing.BadgeMode = null;
        var body = new StackPanel { Width = 1200 };
        new MultiplayerTab { ProfileBodyOverride = body }.ShowDemoEloProfile(sample);
        Assert.DoesNotContain(Under<Button>(body), b => AutomationProperties.GetAutomationId(b) == "Profile:Customize");
    });

    /// <summary>
    /// No text of any section is cut without an ellipsis, in the smallest window, in the one it opens at with
    /// the largest text, and in both languages.
    /// </summary>
    [Theory]
    [InlineData("en", 780, 1.0)]
    [InlineData("es", 780, 1.0)]
    [InlineData("es", 780, 1.25)]
    [InlineData("en", 1100, 1.0)]
    [InlineData("es", 1100, 1.0)]
    [InlineData("en", 1100, 1.25)]
    [InlineData("es", 1100, 1.25)]
    [InlineData("es", 1400, 1.25)]
    public void THE_ONE_THAT_MATTERS_NoSectionCutsItsText(string language, double width, double scale)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage(language);
                TextScale.Apply(scale);
                var (tab, body) = Page(width: width);
                var problems = new List<string>();
                void Look(string what)
                {
                    body.Measure(new Size(width, double.PositiveInfinity));
                    body.Arrange(new Rect(0, 0, width, body.DesiredSize.Height));
                    body.UpdateLayout();
                    problems.AddRange(LayoutAudit.Audit(body, what).Where(f => f.Kind == "CUT").Select(f => what + ": " + f.Text + " " + f.Detail));
                }
                Look("summary");
                Click(ById(body, "Profile:Mode:1"));
                Look("summary, teams");
                foreach (var section in new[] { "History", "Civs", "Decks", "Achievements" })
                {
                    Go(tab, body, section);
                    if (section == "History") Click(ById(body, "Profile:Match:demo-h3"));
                    Look(section);
                }
                Assert.True(problems.Count == 0, string.Join("\n", problems.Distinct()));
            }
            finally
            {
                TextScale.Apply(1.0);
                Strings.SetLanguage(previous);
            }
        });
        Assert.Null(error);
    }
}
