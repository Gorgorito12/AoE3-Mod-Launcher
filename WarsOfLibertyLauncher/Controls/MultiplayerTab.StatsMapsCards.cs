using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>The month's maps and the cards people carry (design 144).</summary>
public partial class MultiplayerTab
{
    private FrameworkElement BuildMapsCard()
    {
        var maps = StatsMonthView.Maps(_statsCommunity?.Totals?.TopMaps);
        int named = maps.Sum(m => m.Matches);
        if (maps.Count == 0)
            return StatsCard("StatsMaps", Strings.Get("StsMapsTitle"), null, 8, StatsProse(Strings.Get("StsMapsEmpty"), "StatsBodySize", "StatsSoft"));

        int without = Math.Max(0, (_statsCommunity?.Totals?.Matches ?? 0) - named);
        var note = StatsWords.Counted("StsMapsNote", named) + (without > 0 ? " " + StatsWords.Counted("StsMapsNone", without) : "");
        var line = StatsMonthView.UsualTenths(maps) switch
        {
            null => null,
            10 => Strings.Format("StsMapsAllUsual", StatsMonthView.UsualPack),
            int tenths => Strings.Format("StsMapsTenths", tenths, StatsMonthView.UsualPack),
        };

        var shown = _statsMapsExpanded ? maps : maps.Take(_statsLayout.MapsShown).ToList();
        int columns = Math.Min(_statsLayout.MapColumns, Math.Max(1, shown.Count));
        int perColumn = (int)Math.Ceiling(shown.Count / (double)columns);
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Top };
        for (int c = 0; c < columns; c++)
        {
            if (c > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var pile = new StackPanel();
            for (int i = c * perColumn; i < Math.Min(shown.Count, (c + 1) * perColumn); i++)
            {
                var map = shown[i];
                var row = BuildMonthMapRow(i + 1, map, maps[0].Matches);
                // With the page's own mod and month, so that the number is the one read here.
                if (MayOpenMap(map.Stored))
                    LinkTo(row, "Stats:Map:" + map.Name, Strings.Format("LinkMap", map.Name), () => OpenMatchesOf(map: map.Stored, modId: StatsModId(), days: 30));
                pile.Children.Add(row);
            }
            grid.Children.Add(WithColumn(pile, c * 2));
        }

        FrameworkElement? foot = maps.Count <= _statsLayout.MapsShown ? null
            : StatsMoreLink("MapsAll", _statsMapsExpanded ? Strings.Get("StsSeeLess") : Strings.Format("StsSeeAllMaps", maps.Count), () => _statsMapsExpanded = !_statsMapsExpanded);
        return StatsCard("StatsMaps", Strings.Get("StsMapsTitle"), line, 8, StatsFooted(grid, foot, 10), StatsInfo("Maps", note));
    }

    /// <summary>The foot stands on the card's edge, however tall the card beside it made this one.</summary>
    private static FrameworkElement StatsFooted(FrameworkElement body, FrameworkElement? foot, double above)
    {
        if (foot == null) return body;
        var dock = new DockPanel();
        foot.Margin = new Thickness(0, above, 0, 0);
        DockPanel.SetDock(foot, Dock.Bottom);
        dock.Children.Add(foot);
        body.VerticalAlignment = VerticalAlignment.Top;
        dock.Children.Add(body);
        return dock;
    }

    internal static FrameworkElement BuildMonthMapRow(int place, MonthMap map, int most)
    {
        double factor = TextScale.CurrentFactor;
        var row = new Grid { MinHeight = 30 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18 * factor + 9) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84 + 9) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26 * factor + 9) });
        row.Children.Add(StatsMono(place.ToString(), "StatsNoteSize", "StatsLabel", FontWeights.SemiBold));

        var words = StatsText(map.Name, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        words.TextTrimming = TextTrimming.CharacterEllipsis;
        // ESOC's are most of them, and the card's own line says so: only another pack is news.
        bool pack = map.Pack != null && !string.Equals(map.Pack, StatsMonthView.UsualPack, StringComparison.OrdinalIgnoreCase);
        var both = new DockPanel { LastChildFill = true };
        if (pack)
        {
            var chip = new Border
            {
                Padding = new Thickness(5, 1, 5, 1), CornerRadius = new CornerRadius(4), Background = Solid("#14FFFFFF"),
                Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = StatsText(map.Pack!, "StatsTagSize", "StatsProse", FontWeights.Bold),
                ToolTip = TooltipHelper.Wrap(Strings.Get("StsMapPack")),
            };
            // After the name, and never what a long one pushes off.
            var tight = new NameWithTail();
            tight.Children.Add(words);
            tight.Children.Add(chip);
            both.Children.Add(tight);
        }
        else both.Children.Add(words);
        row.Children.Add(WithColumn(both, 1));

        var track = new Grid { Height = 6, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Solid("#12FFFFFF") });
        track.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(3), Background = Solid("#5A93D6"), HorizontalAlignment = HorizontalAlignment.Left,
            Width = Math.Max(3, Math.Round(84.0 * map.Matches / Math.Max(1, most))),
        });
        row.Children.Add(WithColumn(track, 2));
        var count = StatsMono(StatsWords.Number(map.Matches), "StatsBodySize", "StatsFigure", FontWeights.SemiBold);
        count.HorizontalAlignment = HorizontalAlignment.Right;
        row.Children.Add(WithColumn(count, 3));
        var ruled = StatsRule(row);
        ruled.Tag = "StatsMapRow";
        return ruled;
    }

    // ---------------------------------------------------------------- the cards

    private IReadOnlyList<CivDecks> StatsDecks() => TypicalDeckView.Of(_deckStats?.Cards, StatsVocabulary());

    /// <summary>The cards each civilization's decks repeat, or null where the server keeps none.</summary>
    private FrameworkElement? BuildCardsCard()
    {
        var title = Strings.Get("StsCardsTitle");
        if (_deckStats == null)
        {
            if (_deckStatsMissing) return null;
            return _deckStatsFailed
                ? StatsCard("StatsCards", title, null, 8, StatsPartFailed("StsCardsFailed", "Cards", 160))
                : BuildCardSkeleton(44, 44, 44);
        }

        var decks = StatsDecks();
        var info = StatsInfo("Cards", Strings.Get("StsCardsNote"));
        if (decks.Count == 0 || _deckStats.Contributors <= 0)
            return StatsCard("StatsCards", title, null, 8, StatsProse(Strings.Get("StsCardsNobody"), "StatsBodySize", "StatsSoft"), info);

        // Those with most decks come first, however few they are: a row counts decks and never gives a
        // percentage. One whose decks repeat no card has nothing to show, and is only named.
        var known = decks.Where(d => d.Cards.Count > 0).Take(_statsLayout.DecksShown).ToList();
        var rest = decks.Except(known).ToList();
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Top };
        int columns = _statsLayout.Narrow ? 1 : _statsLayout.DeckColumns;
        for (int c = 0; c < columns; c++)
        {
            if (c > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
        }
        for (int i = 0; i < known.Count; i++)
        {
            if (i % columns == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var row = WithColumn(BuildDeckCivRow(known[i]), i % columns * 2);
            Grid.SetRow(row, i / columns);
            grid.Children.Add(row);
        }

        FrameworkElement? foot = null;
        if (rest.Count > 0)
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            var also = StatsText(Strings.Get("StsCardsAlso"), "StatsNoteSize", "StatsLabel", FontWeights.Normal);
            also.Margin = new Thickness(0, 0, 8, 0);
            line.Children.Add(also);
            var flags = new WrapPanel();
            foreach (var civ in rest)
            {
                var flag = StatsFlagButton("Stats:Deck:" + civ.Label, civ.Civ, civ.Label,
                    Strings.Format("StsNameDot", civ.Label, StatsWords.Counted("StsDeck", civ.Decks)), 20, 3);
                flag.Margin = new Thickness(0, 0, 1, 0);
                flags.Children.Add(flag);
            }
            line.Children.Add(WithColumn(flags, 1));
            foot = line;
        }
        return StatsCard("StatsCards", title, StatsWords.Counted("StsCards", _deckStats.Contributors), 8, StatsFooted(grid, foot, 11), info);
    }

    private FrameworkElement BuildDeckCivRow(CivDecks decks)
    {
        var row = new Grid { MinHeight = 44 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var who = new Grid();
        who.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        who.ColumnDefinitions.Add(new ColumnDefinition());
        if (StatsUsesFlags())
        {
            var flag = StatsFlag(decks.Civ, 24, 4);
            flag.Margin = new Thickness(0, 0, 9, 0);
            who.Children.Add(flag);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = StatsText(decks.Label, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(name);
        var count = StatsText(StatsWords.Counted("StsDeck", decks.Decks), "StatsDeckCountSize", "StatsLabel", FontWeights.Normal);
        count.HorizontalAlignment = HorizontalAlignment.Left;
        words.Children.Add(count);
        who.Children.Add(WithColumn(words, 1));
        var open = StatsSoftButton("Stats:Deck:" + decks.Label, decks.Label, who, 6);
        open.Padding = new Thickness(4, 3, 4, 3);
        open.Margin = new Thickness(-4, 0, 6, 0);
        open.VerticalAlignment = VerticalAlignment.Center;
        open.Click += (_, _) => OpenStatsCiv(decks.Civ);
        row.Children.Add(open);

        var cards = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var card in decks.Cards.Take(_statsLayout.DeckCards))
        {
            var tile = BuildStatsCard(decks, card, 32, "StatsShipmentSize");
            tile.Margin = new Thickness(cards.Children.Count == 0 ? 0 : 4, 0, 0, 0);
            cards.Children.Add(tile);
        }
        row.Children.Add(WithColumn(cards, 1));
        return StatsRule(row);
    }

    /// <summary>
    /// A card as the game draws it: its picture in the gold rim, and how many units it sends in the
    /// corner. The name is on hover; without a picture it is written on the tile, because a tile with
    /// nothing on it says nothing.
    /// </summary>
    private FrameworkElement BuildStatsCard(CivDecks decks, TypicalCard card, double size, string countSize, bool faded = false)
    {
        var names = StatsVocabulary();
        var art = names?.IconOf(card.Card);
        var inside = new Grid();
        Image? picture = null;
        if (art != null)
        {
            picture = ArtImage(art, size - 2);
            picture.Stretch = Stretch.UniformToFill;
            if (faded) picture.Opacity = .36;
            inside.Children.Add(picture);
        }
        else
        {
            inside.Children.Add(new TextBlock
            {
                Text = StatsWords.CardLetters(card.Label),
                FontSize = Math.Max(8, size * .28),
                FontWeight = FontWeights.SemiBold,
                Foreground = Solid(faded ? "#6B7B92" : "#C3D2E5"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        if (card.Count is int count)
        {
            var figure = StatsText(count.ToString(), countSize, "StatsStrong", FontWeights.Bold);
            figure.Foreground = Solid(faded ? "#8FA0B6" : "#FFFFFF");
            figure.HorizontalAlignment = HorizontalAlignment.Right;
            figure.VerticalAlignment = VerticalAlignment.Bottom;
            figure.Margin = new Thickness(0, 0, 2, 0);
            // A figure over a picture: this shadow is what makes it legible, and there is no ClearType
            // to lose on a picture.
            figure.Effect = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 0, Color = Colors.Black, Opacity = 1 };
            inside.Children.Add(figure);
        }

        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1),
            BorderBrush = Solid(faded ? "#38C4A670" : "#9EC4A670"), Background = Solid("#1C2A3E"), Child = inside,
            Tag = card.Card, ToolTip = StatsCardTip(decks, card),
        };
        AutomationProperties.SetName(tile, card.Label);
        ToolTipService.SetInitialShowDelay(tile, 0);
        ToolTipService.SetShowDuration(tile, 30_000);
        if (faded && picture != null)
        {
            tile.MouseEnter += (_, _) => picture.Opacity = 1;
            tile.MouseLeave += (_, _) => picture.Opacity = .36;
        }
        return tile;
    }

    /// <summary>The card's name, when it can be sent, how many carry it, and what the game says it does.</summary>
    private FrameworkElement StatsCardTip(CivDecks decks, TypicalCard card)
    {
        var stack = new StackPanel { MaxWidth = 300 * TextScale.CurrentFactor };
        void Line(string words, string size, Brush ink, FontWeight weight, double above, bool mono = false)
        {
            var text = mono ? StatsMono(words, size, "StatsProse", weight) : StatsText(words, size, "StatsProse", weight);
            text.Foreground = ink;
            text.TextWrapping = TextWrapping.Wrap;
            text.HorizontalAlignment = HorizontalAlignment.Left;
            text.Margin = new Thickness(0, above, 0, 0);
            stack.Children.Add(text);
        }
        Line(StatsCardName(card), "StatsProseSize", Brushes.White, FontWeights.SemiBold, 0);
        if (card.Age is int age) Line(Strings.Format("StsCardAge", age), "StatsNoteSize", Solid("#63D0D8"), FontWeights.Normal, 2);
        Line(TypicalDeckView.IsKnown(decks)
                ? Strings.Format("StsCardIn", card.Players, StatsWords.Counted("StsDeck", decks.Decks), card.Percent)
                : StatsWords.Counted("StsDeck", card.Players),
            "StatsNoteSize", Solid("#A8BCD2"), FontWeights.Normal, 3, mono: true);
        foreach (var said in StatsVocabulary()?.DescriptionLinesOf(card.Card) ?? Array.Empty<string>())
            Line(said, "StatsNoteSize", Solid("#C3D2E5"), FontWeights.Normal, 4);
        return stack;
    }

    private static string StatsCardName(TypicalCard card)
        => card.Count is int count ? Strings.Format("StsCardCount", card.Label, count) : card.Label;
}
