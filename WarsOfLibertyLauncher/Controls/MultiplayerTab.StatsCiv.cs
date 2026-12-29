using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// One civilization's card (design 144), in the place of the page's home: how it does, against whom, the
/// deck its players repeat, who plays it, and matches of it to watch.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The open civilization's row, with nothing in it when nobody played it at this scope, or
    /// null with the home on screen.</summary>
    private CivBoardRow? OpenCivRow(IReadOnlyList<CivBoardRow> rows)
    {
        if (string.IsNullOrWhiteSpace(_statsCivOpen)) return null;
        var label = StatsCivLabel(_statsCivOpen);
        return rows.FirstOrDefault(r => SameCiv(r.Label, label)) ?? new CivBoardRow(_statsCivOpen, label, 0, 0, 0, null);
    }

    // ---------------------------------------------------------------- the head

    /// <summary>The way back and the way to any other, where the page's title was.</summary>
    private FrameworkElement BuildCivNav(CivBoardRow open, IReadOnlyList<CivBoardRow> rows)
    {
        double factor = TextScale.CurrentFactor;
        var line = new WrapPanel();
        var back = new StackPanel { Orientation = Orientation.Horizontal };
        var arrow = SocialParts.Icon("M12 4.5L6.5 10l5.5 5.5", 15, "#DCE7F5", 2);
        arrow.Margin = new Thickness(0, 0, 7, 0);
        back.Children.Add(arrow);
        back.Children.Add(StatsText(Strings.Get("StsBack"), "StatsProseSize", "StatsFigure", FontWeights.SemiBold));
        var button = StatsSoftButton("Stats:Back", Strings.Get("StsBack"), back, 17);
        button.MinHeight = 34;
        button.Padding = new Thickness(10, 0, 14, 0);
        button.Background = Solid("#D91A2C48");
        button.BorderBrush = Solid("#3882AFFF");
        button.BorderThickness = new Thickness(1);
        button.Margin = new Thickness(0, 0, 12, 6);
        button.Click += (_, _) => CloseStatsCiv();
        line.Children.Add(button);

        var picker = new ComboBox
        {
            Width = 210 * factor, Height = 34 * factor, Padding = new Thickness(14, 0, 30, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        picker.SetResourceReference(StyleProperty, "SetCompactCombo");
        picker.SetResourceReference(FontSizeProperty, "StatsBodySize");
        AutomationProperties.SetAutomationId(picker, "Stats:Pick");
        AutomationProperties.SetName(picker, Strings.Get("StsPick"));
        foreach (var row in rows.Append(open).GroupBy(r => r.Label, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                     .OrderBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase))
        {
            picker.Items.Add(new ComboBoxItem { Content = row.Label, Tag = row.Civ });
            if (SameCiv(row.Label, open.Label)) picker.SelectedIndex = picker.Items.Count - 1;
        }
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is not ComboBoxItem { Tag: string civ }) return;
            // After the list has closed: drawing the page takes this very box off it.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _statsCivOpen = civ;
                _statsRival = null;
                RenderStatsTab();
                _ = EnsureStatsCivAsync(civ);
            }), System.Windows.Threading.DispatcherPriority.Background);
        };
        var shell = new Border { CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(1), BorderBrush = Solid("#29FFFFFF"), Child = picker, Margin = new Thickness(0, 0, 0, 6) };
        shell.SetResourceReference(Border.BackgroundProperty, "StatsHourCard");
        picker.IsKeyboardFocusWithinChanged += (_, _) => shell.BorderBrush = Solid(picker.IsKeyboardFocusWithin ? "#7DB4FF" : "#29FFFFFF");
        line.Children.Add(shell);
        line.Margin = new Thickness(0, 0, 0, -6);
        return line;
    }

    /// <summary>Its flag and name, what its record says, and the figures behind it.</summary>
    private FrameworkElement BuildCivIdentity(CivBoardRow row, IReadOnlyList<CivBoardRow> rows)
    {
        double factor = TextScale.CurrentFactor;
        var who = new StackPanel { Orientation = Orientation.Horizontal };
        if (StatsVocabulary()?.CivIconOf(row.Civ) != null)
        {
            var flag = StatsFlag(row.Civ, 84, 14);
            flag.Margin = new Thickness(0, 0, 20, 0);
            who.Children.Add(flag);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = StatsSerif(row.Label, "StatsCivNameSize");
        name.TextWrapping = TextWrapping.Wrap;
        name.MaxWidth = 380 * factor;
        name.HorizontalAlignment = HorizontalAlignment.Left;
        ModDialogChrome.SetTightLine(1.1, name);
        words.Children.Add(name);
        var verdict = StatsText(Strings.Get(row.Tier switch
        {
            CivTier.Up => "StsUp", CivTier.Down => "StsDown", CivTier.Mid => "StsMid", _ => "StsFew",
        }), "StatsProseSize", "StatsFigure", FontWeights.SemiBold);
        verdict.Foreground = TierInk(row.Tier);
        words.Children.Add(new Border
        {
            MinHeight = 26, Padding = new Thickness(11, 2, 11, 3), CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 7, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, Child = verdict, Tag = "StatsVerdict",
            Background = Solid(row.Tier switch { CivTier.Up => "#294FD68A", CivTier.Down => "#2EE05A5A", CivTier.Mid => "#2E8CA3C0", _ => "#248CA3C0" }),
        });
        who.Children.Add(words);

        var tiles = new Grid();
        void Tile(string figure, string text, Brush? ink = null)
        {
            var value = StatsMono(figure, "StatsTileSize", "StatsStrong", FontWeights.SemiBold);
            value.HorizontalAlignment = HorizontalAlignment.Left;
            if (ink != null) value.Foreground = ink;
            var stack = new StackPanel();
            stack.Children.Add(value);
            var said = StatsProse(text, "StatsNoteSize", "StatsSoft");
            said.Margin = new Thickness(0, 2, 0, 0);
            stack.Children.Add(said);
            tiles.ColumnDefinitions.Add(new ColumnDefinition());
            tiles.Children.Add(WithColumn(new Border { BorderThickness = new Thickness(1, 0, 0, 0), BorderBrush = Solid("#29FFFFFF"), Padding = new Thickness(18, 2, 12, 2), Child = stack },
                tiles.ColumnDefinitions.Count - 1));
        }

        if (row.ShowsPercent) Tile(PercentText(row.Percent), Strings.Format("StsTileRecord", row.Wins, row.Losses), TierInk(row.Tier));
        else Tile(StatsWords.Record(row.Wins, row.Losses), Strings.Get("StsTileRecordShort"), TierInk(row.Tier));
        int place = rows.ToList().FindIndex(r => SameCiv(r.Label, row.Label)) + 1;
        if (row.Played <= 0) Tile("0", Strings.Get("StsTileNone"));
        else Tile(StatsWords.Number(row.Played), Strings.Format(row.Played == 1 ? "StsTilePlayedOne" : "StsTilePlayedMany", StatsWords.Place(place)));
        if (row.Minutes is int minutes && CivBoardView.AverageMinutes(rows) is int mean)
            Tile(Strings.Format("StsMinutes", minutes), Strings.Format("StsTileMean", mean));
        AddVersionTile(row, (figure, text) => Tile(figure, text));

        var figures = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        figures.Children.Add(tiles);
        var why = new Grid { Margin = new Thickness(19, 11, 0, 0) };
        why.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        why.ColumnDefinitions.Add(new ColumnDefinition());
        if (row.Tier != CivTier.Few)
        {
            var bar = BuildRangeBar(row, 18);
            bar.Width = 230;
            bar.Margin = new Thickness(0, 0, 14, 0);
            why.Children.Add(bar);
        }
        why.Children.Add(WithColumn(StatsProse(row.Tier == CivTier.Few
            ? StatsWords.Counted("StsWhyFew", row.Decided, CivBoardView.MinDecidedToJudge)
            : Strings.Format("StsWhy", (int)Math.Round(row.Range.Low), (int)Math.Round(row.Range.High)), "StatsProseSize", "StatsSoft"), 1));
        figures.Children.Add(why);

        var games = BuildCivGamesButton();
        if (_statsLayout.Narrow)
        {
            figures.Margin = new Thickness(-18, 14, 0, 0);
            if (games == null) return new StackPanel { Children = { who, figures } };
            var top = new DockPanel();
            DockPanel.SetDock(games, Dock.Right);
            top.Children.Add(games);
            top.Children.Add(who);
            return new StackPanel { Children = { top, figures } };
        }
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        figures.Margin = new Thickness(24, 0, 0, 0);
        line.Children.Add(who);
        line.Children.Add(WithColumn(figures, 1));
        if (games != null) line.Children.Add(WithColumn(games, 2));
        return line;
    }

    /// <summary>"See its matches": Matches with this civilization and this mod chosen.</summary>
    private Button? BuildCivGamesButton()
    {
        if (_statsCivOpen is not { } civ || !MayOpenGamesOfCiv(civ)) return null;
        var button = Secondary(Strings.Get("LinkCivGames"), () => OpenMatchesOf(civ: civ, modId: StatsModId()), 34);
        button.Padding = new Thickness(16, 0, 16, 0);
        button.Margin = new Thickness(16, 0, 0, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        button.ToolTip = TooltipHelper.Wrap(Strings.Get("LinkCivGamesTip"));
        AutomationProperties.SetAutomationId(button, "Stats:CivGames");
        return button;
    }

    /// <summary>How it does on the version installed here beside the others: whether an update moved it.</summary>
    private void AddVersionTile(CivBoardRow row, Action<string, string> tile)
    {
        if (!StatsOffersVersions() || StatsInstalledVersion() is not { } installed) return;
        CivBoardRow? In(Func<CivStatEntry, bool> which)
            => CivBoardView.Rows(_civStats?.Civs?.Where(which), StatsCivLabel).FirstOrDefault(r => SameCiv(r.Label, row.Label));
        var own = In(e => CivBoardView.SameVersion(e.ModVersion, installed));
        var others = In(e => !CivBoardView.SameVersion(e.ModVersion, installed));
        bool ownKnown = own?.ShowsPercent == true, othersKnown = others?.ShowsPercent == true;
        if (!ownKnown && !othersKnown) return;
        tile(ownKnown ? PercentText(own!.Percent) : Strings.Get("StsTileFew"),
            othersKnown ? Strings.Format("StsTileVersion", others!.Percent!.Value) : Strings.Get("StsTileVersionFew"));
    }

    // ---------------------------------------------------------------- the cards

    private FrameworkElement BuildCivBody(CivBoardRow open, IReadOnlyList<CivBoardRow> rows)
    {
        double gap = _statsLayout.Gap, factor = TextScale.CurrentFactor;
        var rivals = BuildRivalsCard(open, rows);
        var deck = BuildTypicalDeckCard(open);
        var who = BuildWhoPlaysCard(open);
        var games = BuildCivGamesCard(open);
        var star = new GridLength(1, GridUnitType.Star);

        if (_statsLayout.CivColumns == 3)
        {
            FrameworkElement people = who;
            if (games != null)
            {
                var pile = new DockPanel();
                games.Margin = new Thickness(0, gap, 0, 0);
                DockPanel.SetDock(who, Dock.Top);
                pile.Children.Add(who);
                pile.Children.Add(games);
                people = pile;
            }
            return StatsBeside(gap, (rivals, new GridLength(_statsLayout.RivalsWidth * factor)), (deck, star), (people, new GridLength(_statsLayout.PeopleWidth * factor)));
        }

        var below = games == null ? who
            : _statsLayout.CivColumns == 1 ? StatsOver(gap, who, games) : StatsBeside(gap, (who, star), (games, star));
        return _statsLayout.CivColumns == 1
            ? StatsOver(gap, rivals, deck, below)
            : StatsOver(gap, StatsBeside(gap, (rivals, new GridLength(_statsLayout.RivalsWidth * factor)), (deck, star)), below);
    }

    private FrameworkElement BuildRivalsCard(CivBoardRow open, IReadOnlyList<CivBoardRow> rows)
    {
        var title = Strings.Get(StatsSameSide ? "StsRivalsTitleSame" : "StsRivalsTitle");
        if (_matchups == null)
            return _matchupsFailed
                ? StatsCard("StatsRivals", title, null, 8, StatsPartFailed("StsMatrixFailed", "Rivals"))
                : BuildCardSkeleton(34, 34, 34, 34);

        var (known, few) = StatsPairs().RivalsOf(open.Label);
        var body = new StackPanel();
        if (known.Count == 0)
            body.Children.Add(StatsProse(Strings.Format("StsRivalsNone", CivStatsView.MinDecidedForPercent), "StatsBodySize", "StatsSoft"));
        else
        {
            var list = new StackPanel { Margin = new Thickness(-6, 0, -6, 0) };
            foreach (var pair in known) list.Children.Add(BuildRivalRow(pair, rows));
            body.Children.Add(list);
        }
        if (few.Count > 0)
        {
            var label = StatsText(Strings.Get("StsRivalsFew"), "StatsNoteSize", "StatsLabel", FontWeights.Normal);
            label.HorizontalAlignment = HorizontalAlignment.Left;
            label.Margin = new Thickness(0, 12, 0, 4);
            body.Children.Add(label);
            var flags = new WrapPanel { Margin = new Thickness(-3, 0, 0, 0) };
            foreach (var pair in few)
            {
                var flag = StatsFlagButton("Stats:Rival:" + pair.Other, RawCiv(pair.Other, rows), pair.Other,
                    Strings.Format("StsNameDot", pair.Other, StatsWords.Record(pair.Wins, pair.Losses)), 24, 4, marked: SameCiv(pair.Other, _statsRival));
                flag.Margin = new Thickness(0, 0, 2, 2);
                flags.Children.Add(flag);
            }
            body.Children.Add(flags);
        }

        var info = StatsInfo("Rivals", Strings.Format("StsRivalsNote", CivStatsView.MinDecidedForPercent));
        return StatsCard("StatsRivals", title, known.Count == 0 ? null : Strings.Get(StatsSameSide ? "StsRivalsLineSame" : "StsRivalsLine"), 8, body,
            BuildSideSegments() is { } side ? new[] { side, info } : new[] { info });
    }

    /// <summary>A civilization's name as the server writes it, from the one the page shows.</summary>
    private static string RawCiv(string label, IReadOnlyList<CivBoardRow> rows)
        => rows.FirstOrDefault(r => SameCiv(r.Label, label))?.Civ ?? label;

    private FrameworkElement BuildRivalRow(CivPairRow pair, IReadOnlyList<CivBoardRow> rows)
    {
        double factor = TextScale.CurrentFactor;
        int percent = pair.Percent ?? 50;
        string civ = RawCiv(pair.Other, rows);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 70 });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46 * factor + 9) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46 * factor + 9) });
        if (StatsUsesFlags())
        {
            var flag = StatsFlag(civ, 20, 3);
            flag.Margin = new Thickness(0, 0, 9, 0);
            row.Children.Add(flag);
        }
        var name = StatsText(pair.Other, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(WithColumn(name, 1));
        row.Children.Add(WithColumn(new SwayBar
        {
            Height = 14, Margin = new Thickness(9, 0, 0, 0), Percent = percent,
            Tone = Solid(percent >= 55 ? "#4FD68A" : percent <= 45 ? "#E05A5A" : "#8CA3C0"),
        }, 2));
        row.Children.Add(WithColumn(BuildRecordCell(pair.Wins, pair.Losses, "StatsProseSize"), 3));
        var figure = StatsMono(PercentText(percent), "StatsBodySize", "StatsFigure", FontWeights.SemiBold);
        figure.Foreground = Solid(percent >= 55 ? "#7FE0A8" : percent <= 45 ? "#F0A6A6" : "#DCE7F5");
        figure.HorizontalAlignment = HorizontalAlignment.Right;
        row.Children.Add(WithColumn(figure, 4));

        var button = StatsSoftButton("Stats:Rival:" + pair.Other, $"{pair.Other}, {PercentText(percent)}", row, 7);
        button.MinHeight = 34;
        button.Padding = new Thickness(6, 0, 6, 0);
        button.ToolTip = TooltipHelper.Wrap(StatsWords.Counted("StsMatch", pair.Played));
        if (SameCiv(pair.Other, _statsRival)) button.Background = Solid("#3D2F7FE0");
        button.Click += (_, _) => OpenStatsCiv(civ);
        return button;
    }

    // ---------------------------------------------------------------- the typical deck

    private FrameworkElement BuildTypicalDeckCard(CivBoardRow open)
    {
        var title = Strings.Get("StsDeckTitle");
        if (_deckStats == null && !_deckStatsMissing)
            return _deckStatsFailed
                ? StatsCard("StatsDeck", title, null, 10, StatsPartFailed("StsCardsFailed", "Deck"))
                : BuildCardSkeleton(60, 60, 60);

        var info = StatsInfo("Deck", Strings.Get("StsDeckNote"));
        var all = StatsDecks();
        var decks = all.FirstOrDefault(d => SameCiv(d.Label, open.Label));
        if (decks == null && StatsNamesPending()) return BuildCardSkeleton(60, 60, 60);
        if (!TypicalDeckView.IsKnown(decks))
            return StatsCard("StatsDeck", title, decks == null || decks.Decks <= 0
                // Decks name the civilization the mod's own way. Without its files, "nobody" would be a guess.
                ? Strings.Get(all.Count > 0 && StatsVocabulary() == null ? "StsDeckNoMod" : "StsDeckNone")
                : StatsWords.Counted("StsDeckFew", decks.Decks, DeckStatsView.MinDecksForPercent), 10, new Grid(), info);

        var cards = decks!.Cards;
        var own = OwnCardsOf(open.Label);
        bool comparing = _statsCompare && own != null;
        var compared = comparing ? TypicalDeckView.Compare(cards, own!) : null;

        var ages = new StackPanel();
        foreach (var (age, inAge) in TypicalDeckView.ByAge(cards))
        {
            var row = new Grid { Margin = new Thickness(0, ages.Children.Count == 0 ? 0 : 6, 0, 0) };
            var tiles = new WrapPanel();
            foreach (var card in inAge) tiles.Children.Add(BuildDeckCardCell(decks, card, compared));
            if (age is int number)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58 * TextScale.CurrentFactor + 14) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var label = StatsText(Strings.Format("StsAge", number), "StatsDeckCountSize", "StatsLabel", FontWeights.SemiBold);
                label.VerticalAlignment = VerticalAlignment.Top;
                label.Margin = new Thickness(0, 18, 0, 0);
                row.Children.Add(label);
                row.Children.Add(WithColumn(tiles, 1));
            }
            else row.Children.Add(tiles);
            ages.Children.Add(row);
        }

        string line = compared == null
            ? cards.Count == 1 ? Strings.Format("StsDeckLineOne", 1, StatsWords.Number(decks.Decks)) : Strings.Format("StsDeckLine", cards.Count, StatsWords.Number(decks.Decks))
            : ComparisonLine(cards, compared);
        if (own == null) return StatsCard("StatsDeck", title, line, 10, ages, info);

        var compare = new Button { Content = Strings.Get(comparing ? "StsCompareOff" : "StsCompare"), MinHeight = 28, Padding = new Thickness(11, 0, 11, 0) };
        compare.SetResourceReference(StyleProperty, "WindowSecondaryButton");
        compare.SetResourceReference(FontSizeProperty, "StatsNoteSize");
        AutomationProperties.SetAutomationId(compare, "Stats:Compare");
        compare.Click += (_, _) =>
        {
            _statsCompare = !_statsCompare;
            RenderStatsTab();
        };
        return StatsCard("StatsDeck", title, line, 10, ages, compare, info);
    }

    internal static string ComparisonLine(IReadOnlyList<TypicalCard> cards, DeckComparison compared)
    {
        if (compared.Missing.Count == 0) return Strings.Format("StsCompareAll", cards.Count);
        var missing = StatsWords.Join(compared.Missing.Take(3).Select(StatsCardName).ToList());
        return Strings.Format("StsCompareLine", compared.Carried.Count, cards.Count) + " "
            + Strings.Format(compared.Missing.Count == 1 ? "StsCompareMissingOne" : "StsCompareMissing", missing);
    }

    private FrameworkElement BuildDeckCardCell(CivDecks decks, TypicalCard card, DeckComparison? compared)
    {
        bool carried = compared?.Carried.Contains(card.Card) == true;
        var picture = new Grid();
        picture.Children.Add(BuildStatsCard(decks, card, 54, "StatsLabelSize", faded: compared != null && !carried));
        if (carried)
        {
            var mark = new Border
            {
                Width = 21, Height = 21, CornerRadius = new CornerRadius(10.5), Background = Solid("#0D1828"), IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-7, -7, 0, 0),
                Child = new Border { Margin = new Thickness(2), CornerRadius = new CornerRadius(8.5), Background = Solid("#2F7FE0"), Child = SocialParts.Icon("M4.5 10.5l3.8 3.8 7.2-8.3", 11, "#FFFFFF", 2.6) },
                Tag = "StatsCarried",
            };
            AutomationProperties.SetName(mark, Strings.Get("StsCarried"));
            picture.Children.Add(mark);
        }
        var share = StatsMono(card.Percent + " %", "StatsLabelSize", "StatsProse", FontWeights.Normal);
        share.HorizontalAlignment = HorizontalAlignment.Center;
        share.Margin = new Thickness(0, 3, 0, 0);
        var cell = new StackPanel { Margin = new Thickness(0, 0, 6, 5) };
        cell.Children.Add(picture);
        cell.Children.Add(share);
        return cell;
    }

    /// <summary>Every card in every deck the player has of this civilization, or null when there is none to
    /// compare with. Only decks of the page's own mod: another's would be another game's cards.</summary>
    private IReadOnlyCollection<string>? OwnCardsOf(string label)
    {
        if (_demoStats) return StatsDemoData.OwnCards(StatsModId(), label);
        if (!_mpDecksLoaded || !string.Equals(_mpDecksModId, StatsModId(), StringComparison.OrdinalIgnoreCase)) return null;
        var cards = _mpDeckProfiles.Where(p => SameCiv(StatsCivLabel(p.Civ), label))
            .SelectMany(p => p.Decks).SelectMany(d => d.Cards).Select(c => c.InternalName)
            .Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return cards.Count == 0 ? null : cards;
    }

    // ---------------------------------------------------------------- who plays it

    private const int WhoShown = 5;

    private FrameworkElement BuildWhoPlaysCard(CivBoardRow open)
    {
        bool team = StatsTeamMode();
        var ladder = team ? CommunityStatsView.TeamRows(_statsCommunity) : CommunityStatsView.Rows(_statsCommunity);
        var who = (ladder ?? Array.Empty<LeaderboardRow>())
            .Select(r => (Row: r, Played: r.TopCivs?.Where(c => IsStatsCiv(open.Label, c.Civ)).Sum(c => c.Played) ?? 0))
            .Where(x => x.Played > 0)
            .OrderByDescending(x => x.Played)
            .Take(WhoShown).ToList();
        FrameworkElement body;
        if (who.Count == 0) body = StatsProse(Strings.Get("StsWhoNone"), "StatsBodySize", "StatsSoft");
        else
        {
            var list = new StackPanel { Margin = new Thickness(-6, 0, -6, 0) };
            foreach (var (row, played) in who) list.Children.Add(BuildWhoRow(row, played, team));
            body = list;
        }
        return StatsCard("StatsWho", Strings.Get("StsWhoTitle"), who.Count == 0 ? null : Strings.Get("StsWhoLine"), 6, body);
    }

    private FrameworkElement BuildWhoRow(LeaderboardRow row, int played, bool team)
    {
        var name = string.IsNullOrEmpty(row.DisplayName) ? row.DiscordUsername : row.DisplayName;
        var otherRank = team ? row.LadderRank : row.LadderRankTeam;
        var shown = new ShownBadge(team ? BadgeKind.Team : BadgeKind.Solo, RankAges.ForElo(row.Rating), row.Rank,
            RankAges.OfPlayer(otherRank, CommunityStatsView.RatingOf(_statsCommunity, !team, row.UserId)), otherRank ?? 0);

        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        var width = RankBadgeArt.WidthOn(32);
        var badge = RankBadge.BuildFor(shown, width, row.UserId, RankBadgeTips.Text(shown, CommunityStatsView.RequiredDecided(_statsCommunity)),
            onClick: null, animated: RankBadge.AnimatesAt(row.Rank), halo: true);
        line.Children.Add(RankedFace.Build(BuildAvatarDisc(name, row.AvatarUrl, 32), 32, badge, width));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(RankBadgeArt.GapInColumn(width, 10), 0, 0, 0) };
        var who = StatsText(name, "StatsRowNameSizeCompact", "StatsStrong", FontWeights.SemiBold);
        who.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(who);
        var said = StatsText(Strings.Format("StsWhoRow", StatsWords.Counted("StsMatch", played), PlacementView.RatingText(row.Rating)), "StatsNoteSize", "StatsProse", FontWeights.Normal);
        said.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(said);
        line.Children.Add(WithColumn(words, 1));

        var button = StatsSoftButton("Stats:Who:" + row.UserId, name, line, 7);
        button.MinHeight = 48;
        button.Padding = new Thickness(6, 2, 6, 2);
        button.Click += (_, _) => OpenProfileOf(row.UserId, name, row.DiscordUsername, row.AvatarUrl);
        return button;
    }

    // ---------------------------------------------------------------- matches to watch

    private const int GamesShown = 3;

    /// <summary>The matches of the open civilization, with the scope they were asked for.</summary>
    private (string Scope, IReadOnlyList<CommunityMatch> Items)? _statsGames;

    private string StatsGamesScope(string civ) => StatsScope() + "|" + civ;

    /// <summary>The latest matches with a recording, or null when there is nothing to offer: team games, a
    /// server that does not filter by civilization, or simply none.</summary>
    private FrameworkElement? BuildCivGamesCard(CivBoardRow open)
    {
        if (StatsTeamMode() || _statsCivOpen == null || _statsGames is not { } games || games.Scope != StatsGamesScope(_statsCivOpen)) return null;
        var rows = games.Items.Select(m => (Match: m, Line: CommunityStatsView.Describe(m)))
            .Where(x => x.Line.Decided && ReplayBrowse.Decide(x.Match, DateTime.UtcNow) == ReplayAvailability.Available)
            .Take(GamesShown).ToList();
        if (rows.Count == 0) return null;
        var list = new StackPanel();
        foreach (var (match, line) in rows) list.Children.Add(BuildCivGameRow(open, match, line));
        return StatsCard("StatsGames", Strings.Get("StsGamesTitle"), Strings.Get("StsGamesLine"), 4, list);
    }

    private FrameworkElement BuildCivGameRow(CivBoardRow open, CommunityMatch match, CommunityStatsView.CommunityMatchLine line)
    {
        var rival = IsStatsCiv(open.Label, line.WinnerCiv) ? line.LoserCiv : line.WinnerCiv;
        var row = new Grid { MinHeight = 50 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (StatsUsesFlags() && !string.IsNullOrWhiteSpace(rival))
        {
            var flag = StatsFlag(rival, 22, 3);
            flag.Margin = new Thickness(0, 0, 9, 0);
            flag.ToolTip = TooltipHelper.Wrap(Strings.Format("StsGameAgainst", StatsCivLabel(rival)));
            row.Children.Add(flag);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var who = StatsText(Strings.Format("StsGameWon", line.Winner ?? "", line.Loser ?? ""), "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        who.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(who);
        var where = LocalMatchView.MapLabel(match.MapName).Name;
        var when = RoomAgeFormat.ParseCreatedUtc(match.ReportedAt) is DateTime utc ? GameDay(utc.ToLocalTime()) : "";
        var about = StatsText(where.Length > 0 && when.Length > 0 ? Strings.Format("StsNameDot", where, when) : where + when, "StatsNoteSize", "StatsProse", FontWeights.Normal);
        about.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(about);
        row.Children.Add(WithColumn(words, 1));
        if (BuildReplayCell(match) is { } get)
        {
            get.Margin = new Thickness(9, 0, 4, 0);
            get.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(WithColumn(get, 2));
        }
        return StatsRule(row);
    }

    private static string GameDay(DateTime local)
        => MatchHistoryView.RelativeDayKey(local, DateTime.Now) is { } key
            ? Strings.Get(key).ToLower(Strings.Culture)
            : ShortDate.Format(new DateTimeOffset(local));

    /// <summary>What only a card needs: the player's own decks of this mod, to compare, and the matches.</summary>
    private async Task EnsureStatsCivAsync(string civ)
    {
        try
        {
            await Task.WhenAll(EnsureOwnDecksForStatsAsync(), RefreshStatsGamesAsync(civ));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Stats: the card of '{civ}' is missing something - {ex.Message}");
        }
    }

    private async Task EnsureOwnDecksForStatsAsync()
    {
        if (_demoStats || _mpDecksLoading) return;
        var mod = ProfileDeckMod()?.Id;
        if (!string.Equals(mod, StatsModId(), StringComparison.OrdinalIgnoreCase)) return;
        if (_mpDecksLoaded && string.Equals(_mpDecksModId, mod, StringComparison.OrdinalIgnoreCase)) return;
        await LoadMpDecksAsync();
        QueueStatsRender();
    }

    private async Task RefreshStatsGamesAsync(string civ)
    {
        if (StatsTeamMode()) return;
        string scope = StatsGamesScope(civ);
        if (_statsGames?.Scope == scope) return;
        if (_demoStats)
        {
            _statsGames = (scope, StatsDemoData.Games(StatsModId(), civ));
            RenderStatsTab();
            return;
        }
        if (_session?.Api is not { } api || !_statsAsking.Add("games|" + scope)) return;
        try
        {
            var page = await api.BrowseMatchesAsync(null, 10, new MatchBrowseQuery { ModId = StatsModId(), Civ = civ, ReplayOnly = true, DecidedOnly = true });
            if (_demoStats || _statsCivOpen == null || StatsGamesScope(_statsCivOpen) != scope) return;
            LearnMatchFilters(page.Filters);
            // A server that does not know the filter answers with everybody's matches.
            bool applied = MatchBrowseQuery.ServerFiltersByCiv(page.Filters);
            _statsGames = (scope, applied ? page.Items : Array.Empty<CommunityMatch>());
            QueueStatsRender();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Stats: no matches to watch for '{civ}' - {ex.Message}");
        }
        finally { _statsAsking.Remove("games|" + scope); }
    }
}
