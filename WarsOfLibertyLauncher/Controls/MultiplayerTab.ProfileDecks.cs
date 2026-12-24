using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The profile's Decks (2026-11-10, redrawn with design 140): which game, the decks listed by civilization
/// with the game's ready-made ones folded and the empty ones only counted, and the chosen deck as a board of
/// its cards with the game's art, in deck order, the chosen card read below it. These are the cards the
/// player BRINGS: a deck holds 25 and a match may use five, and nobody else's deck can be read at all.
/// </summary>
public partial class MultiplayerTab
{
    private string? _profileDeckModId;

    /// <summary>The mod the Decks section is reading: the one picked there, or the active one.</summary>
    private ModProfile? ProfileDeckMod()
        => (_profileDeckModId != null ? ModRegistry.Find(_profileDeckModId) : null)
           ?? _getActiveProfile?.Invoke();

    private void RenderProfileDecks(Panel page)
    {
        var side = new StackPanel();
        if (ProfileDeckMod() is { } current) side.Children.Add(BuildDeckModPicker(current));

        string? empty = null;
        DeckBook? book = null;
        if (!_mpDecksLoaded) empty = Strings.Get("MpStatsDecksLoading");
        else
        {
            if (_mpDeckProfiles.Count > 0) side.Children.Add(BuildDeckCivSearch());
            book = OwnDeckView.Organize(_mpDeckProfiles, CivDisplayName);
            if (!book.All.Any()) empty = Strings.Get("MpStatsDecksEmpty");
        }
        // Decks of ANOTHER mod left in this one's folder are not drawn, and the page says how many
        // and why: silently dropping them would read as decks going missing.
        if (_mpDecksLoaded && _mpDeckForeignCount > 0)
            side.Children.Add(ProfileNote(Strings.Format("MpProfileDecksForeignHidden", _mpDeckForeignCount)));

        _deckListHost = null;
        _deckDetailHost = null;
        if (empty != null) side.Children.Add(ProfileNote(empty));
        else
        {
            if (_mpSelectedDeck == null || book!.All.All(e => !ReferenceEquals(e.Deck, _mpSelectedDeck)))
            {
                var first = book!.Mine.SelectMany(g => g.Decks).FirstOrDefault() ?? book.All.First();
                _mpSelectedDeck = first.Deck;
                _deckSelectedCard = null;
            }
            _deckListHost = new Border();
            _deckDetailHost = new Border();
            FillDeckList();
            FillDeckDetail();
            side.Children.Add(_deckListHost);
        }

        var list = ProfileGlass(side, new Thickness(12, 12, 12, 12));
        if (_deckDetailHost == null)
        {
            page.Children.Add(list);
            return;
        }
        double gap = ProfileLayout.Gap(ShapeOfProfile());
        // Side by side as long as the list and a board of five cards fit.
        if (ProfileContentWidth < DeckListWidth + gap + 340)
        {
            list.Margin = new Thickness(0, 0, 0, gap);
            page.Children.Add(list);
            page.Children.Add(_deckDetailHost);
            return;
        }
        var body = new Grid();
        foreach (var width in new[] { new GridLength(DeckListWidth), new GridLength(gap), new GridLength(1, GridUnitType.Star) })
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        list.VerticalAlignment = _deckDetailHost.VerticalAlignment = VerticalAlignment.Top;
        body.Children.Add(list);
        body.Children.Add(WithColumn(_deckDetailHost, 2));
        page.Children.Add(body);
    }

    /// <summary>The list's width beside the board, and the most it grows before it scrolls.</summary>
    private const double DeckListWidth = 300, DeckListMaxHeight = 640;

    /// <summary>A card on the board, and the room round it for the ring of the chosen one.</summary>
    private const int ProfileDeckTileSize = 58, RingRoom = 4;

    private Border? _deckListHost;
    private Border? _deckDetailHost;
    private string _deckCivFilter = "";
    private bool _deckDefaultsOpen;
    private string? _deckSelectedCard;
    private readonly Dictionary<HomeCityDeckEntry, Button> _deckRows = new();

    /// <summary>"[icon] Wars of Liberty ▾": the mods to read decks from, as in the quick match bar.</summary>
    private Button BuildDeckModPicker(ModProfile current)
    {
        var row = new Grid();
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        row.Children.Add(new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(0, 0, 7, 0),
            Background = ResolveRoomModIcon(current),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var name = new TextBlock { Text = ResolveModDisplayName(current.Id), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        row.Children.Add(WithColumn(name, 1));
        if (_mpDecksLoaded)
        {
            var count = StatsMono(_mpDeckProfiles.Sum(p => p.Decks.Count(d => d.Cards.Count > 0)).ToString(),
                                  "StatsDeckCountSize", "StatsNote", FontWeights.Medium);
            count.Margin = new Thickness(8, 0, 0, 0);
            count.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(WithColumn(count, 2));
        }
        row.Children.Add(WithColumn(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L4,4 L8,0"),
            Stroke = (Brush)Application.Current.FindResource("RmTextLabel"),
            StrokeThickness = 1.4,
            Width = 8,
            Height = 5,
            Margin = new Thickness(9, 1, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        }, 3));
        var button = new Button { Content = row, MinHeight = 30, Padding = new Thickness(10, 0, 10, 0), HorizontalAlignment = HorizontalAlignment.Left };
        button.SetResourceReference(FrameworkElement.StyleProperty, "RmRowButton");
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, "ProfileDecks:Mod");
        System.Windows.Automation.AutomationProperties.SetName(button, ResolveModDisplayName(current.Id));
        button.Click += (_, _) =>
        {
            var mods = StatsModOptions().ToList();
            var popup = ModSearchPopup.Build(button, mods, _ => true, current,
                p => ResolveRoomModIcon(p),
                p => ModTheme.AccentOf(p.AccentColor, _config?.UseModColor ?? true),
                picked =>
                {
                    if (string.Equals(ProfileDeckMod()?.Id, picked.Id, StringComparison.OrdinalIgnoreCase)) return;
                    _profileDeckModId = picked.Id;
                    _mpDecksLoaded = false;
                    _mpSelectedDeck = null;
                    _deckSelectedCard = null;
                    _deckCivFilter = "";
                    RenderProfileTab();
                });
            if (popup.Child is Border { Child: FrameworkElement body }) body.Width = Math.Max(body.Width, 300);
            ChromePopups.Track(popup, button);
            popup.IsOpen = true;
        };
        return button;
    }

    /// <summary>The civilization search: refills the list alone, so the box keeps its focus.</summary>
    private FrameworkElement BuildDeckCivSearch()
    {
        var box = new TextBox { Text = _deckCivFilter, VerticalContentAlignment = VerticalAlignment.Center };
        box.SetResourceReference(FrameworkElement.StyleProperty, "DialogBareText");
        box.SetResourceReference(Control.FontSizeProperty, "StatsProseSize");
        var hint = new TextBlock
        {
            Text = Strings.Get("MpProfileDeckSearch"),
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = string.IsNullOrEmpty(_deckCivFilter) ? Visibility.Visible : Visibility.Collapsed,
        };
        hint.SetResourceReference(TextBlock.FontSizeProperty, "StatsProseSize");
        hint.SetResourceReference(TextBlock.ForegroundProperty, "WindowFineText");
        var field = new Grid();
        field.Children.Add(box);
        field.Children.Add(hint);
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = string.IsNullOrEmpty(box.Text) ? Visibility.Visible : Visibility.Collapsed;
            _deckCivFilter = box.Text;
            FillDeckList();
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, "ProfileDecks:Search");
        var shell = new Border
        {
            MinHeight = 30,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Child = field,
            Margin = new Thickness(0, 8, 0, 0),
        };
        shell.SetResourceReference(Border.BackgroundProperty, "GlassWell");
        shell.SetResourceReference(Border.BorderBrushProperty, "MpRimSoft");
        return shell;
    }

    /// <summary>The list: one heading per civilization, its decks under it, the game's ready-made
    /// decks folded at the end and the empty ones only counted.</summary>
    private void FillDeckList()
    {
        if (_deckListHost == null) return;
        _deckRows.Clear();
        var book = OwnDeckView.Organize(_mpDeckProfiles, CivDisplayName, _deckCivFilter);
        var list = new StackPanel();
        foreach (var group in book.Mine) AddDeckGroup(list, group);
        if (book.Mine.Count == 0 && book.DefaultCount == 0)
            list.Children.Add(ProfileNote(Strings.Get("MpProfileDeckNoMatch")));

        if (book.DefaultCount > 0)
        {
            var toggle = new Button
            {
                Content = Strings.Format(_deckDefaultsOpen ? "MpProfileDeckDefaultsOpen" : "MpProfileDeckDefaults", book.DefaultCount),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 12, 0, 4),
            };
            toggle.SetResourceReference(FrameworkElement.StyleProperty, "MpLinkButton");
            System.Windows.Automation.AutomationProperties.SetAutomationId(toggle, "ProfileDecks:Defaults");
            toggle.Click += (_, _) =>
            {
                _deckDefaultsOpen = !_deckDefaultsOpen;
                FillDeckList();
            };
            list.Children.Add(toggle);
            if (_deckDefaultsOpen)
                foreach (var group in book.Defaults) AddDeckGroup(list, group);
        }
        if (book.Empty > 0)
            list.Children.Add(ProfileNote(book.Empty == 1 ? Strings.Get("MpProfileDeckEmptyHiddenOne") : Strings.Format("MpProfileDeckEmptyHidden", book.Empty)));

        _deckListHost.Child = new ScrollViewer
        {
            Content = list,
            MaxHeight = DeckListMaxHeight,
            Padding = new Thickness(0, 0, 6, 0),
            Margin = new Thickness(0, 12, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
    }

    private void AddDeckGroup(Panel list, OwnDeckCivGroup group)
    {
        var header = new Grid { Margin = new Thickness(8, list.Children.Count == 0 ? 0 : 10, 0, 6) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        if (!string.IsNullOrWhiteSpace(group.Civ) && _mpDeckCivFlags.TryGetValue(group.Civ, out var flag))
        {
            var picture = ProfileFlag(flag, 24, 16);
            picture.Margin = new Thickness(0, 0, 9, 0);
            header.Children.Add(picture);
        }
        var civName = StatsText(group.CivName, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        civName.TextTrimming = TextTrimming.CharacterEllipsis;
        civName.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(WithColumn(civName, 1));
        list.Children.Add(header);
        foreach (var entry in group.Decks) list.Children.Add(BuildProfileDeckRow(entry));
    }

    private Button BuildProfileDeckRow(DeckListEntry entry)
    {
        var stack = new StackPanel();
        var first = StatsText(entry.Name ?? entry.Profile.CityName, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        first.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(first);
        var facts = new List<string>();
        if (entry.Name != null && !string.IsNullOrWhiteSpace(entry.Profile.CityName)) facts.Add(entry.Profile.CityName);
        if (entry.Profile.Level > 0) facts.Add(Strings.Format("MpProfileDeckLevel", entry.Profile.Level));
        facts.Add(DeckCardsText(entry.Deck));
        var second = StatsText(string.Join(" · ", facts), "StatsNoteSize", "StatsNote", FontWeights.Normal);
        second.TextTrimming = TextTrimming.CharacterEllipsis;
        second.Margin = new Thickness(0, 2, 0, 0);
        stack.Children.Add(second);

        var row = new Button
        {
            Content = stack,
            Tag = ReferenceEquals(entry.Deck, _mpSelectedDeck) ? "active" : null,
            Margin = new Thickness(0, 0, 0, 2),
            Padding = new Thickness(12, 8, 12, 8),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        row.SetResourceReference(FrameworkElement.StyleProperty, "ProfileDeckTile");
        System.Windows.Automation.AutomationProperties.SetName(row, CivDisplayName(entry.Profile) + " · " + (entry.Name ?? entry.Profile.CityName));
        _deckRows[entry.Deck] = row;
        row.Click += (_, _) =>
        {
            if (ReferenceEquals(_mpSelectedDeck, entry.Deck)) return;
            if (_mpSelectedDeck != null && _deckRows.TryGetValue(_mpSelectedDeck, out var before)) before.Tag = null;
            _mpSelectedDeck = entry.Deck;
            _deckSelectedCard = null;
            row.Tag = "active";
            FillDeckDetail();
        };
        return row;
    }

    /// <summary>The chosen deck: its board of cards in deck order, and the chosen card read below.</summary>
    private void FillDeckDetail()
    {
        if (_deckDetailHost == null || _mpSelectedDeck == null) return;
        var profile = _mpDeckProfiles.FirstOrDefault(p => p.Decks.Contains(_mpSelectedDeck));
        if (profile == null) return;
        _mpSelectedDeckCiv = profile.Civ;
        _deckDetailHost.Child = BuildProfileDeckDetail(profile, _mpSelectedDeck);
    }

    private Border BuildProfileDeckDetail(HomeCityProfile profile, HomeCityDeckEntry deck)
    {
        string civ = CivDisplayName(profile);
        string name = OwnDeckView.IsGenericName(deck.Name) ? civ : civ + " \u00b7 " + deck.Name.Trim();

        var stack = new StackPanel();
        var title = new TextBlock { Text = name, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        title.SetResourceReference(TextBlock.FontSizeProperty, "ProfileDeckTitleSize");
        title.SetResourceReference(TextBlock.ForegroundProperty, "StatsStrong");
        stack.Children.Add(title);

        var facts = new List<string> { profile.CityName };
        if (profile.Level > 0) facts.Add(Strings.Format("MpProfileDeckLevel", profile.Level));
        facts.Add(DeckCardsText(deck));
        facts.Add(ResolveModDisplayName(ProfileDeckMod()?.Id ?? ""));
        var sub = StatsProse(string.Join(" · ", facts.Where(f => !string.IsNullOrWhiteSpace(f))));
        sub.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(sub);

        // The community's figures, only when they are about this mod: the Statistics page scopes
        // them to its own.
        bool sameMod = string.Equals(StatsModId(), ProfileDeckMod()?.Id, StringComparison.OrdinalIgnoreCase);
        var compared = OwnDeckView.CompareWithCommunity(
            deck.Cards.Select(c => c.InternalName), profile.Civ, sameMod ? _deckStats?.Cards : null);

        // The board: the game's art, in deck order (the order IS the slot), never sorted.
        var ages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var card in deck.Cards)
            if (CardAge(profile, card.InternalName) is { } numeral) ages[card.InternalName] = numeral;
        var board = new WrapPanel { Margin = new Thickness(-RingRoom, 14, -RingRoom, 0) };
        var tiles = DeckTiles.Build(deck, _mpCardDetails, _mpCardIcons, ProfileDeckTileSize, "MpRimSoft", ages: ages);
        var cardInfo = new Grid();
        Border? chosenRing = null;
        void Show(Button tile, string card)
        {
            _deckSelectedCard = card;
            if (chosenRing != null) chosenRing.BorderBrush = Brushes.Transparent;
            chosenRing = (Border)tile.Parent;
            chosenRing.SetResourceReference(Border.BorderBrushProperty, "ProfileTabLine");
            FillCardInfo(cardInfo, profile, card, compared.Shares.TryGetValue(card, out var s) ? s : null, civ);
        }
        foreach (var tile in tiles)
        {
            tile.Margin = new Thickness(0);
            var card = tile.Tag as string ?? "";
            _mpCardDetails.TryGetValue(card, out var detail);
            tile.ToolTip = TooltipHelper.Wrap(detail?.Name ?? card);
            tile.Click += (_, _) => Show(tile, card);
            // The ring stands clear of the art, so choosing a card moves nothing.
            board.Children.Add(new Border { Child = tile, Padding = new Thickness(RingRoom - 2), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(9), BorderBrush = Brushes.Transparent });
        }
        stack.Children.Add(board);

        var chosen = tiles.FirstOrDefault(t => string.Equals(t.Tag as string, _deckSelectedCard, StringComparison.Ordinal)) ?? tiles.FirstOrDefault();
        if (chosen != null) Show(chosen, chosen.Tag as string ?? "");
        var info = new Border { Child = cardInfo, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(0, 16, 0, 0) };
        info.SetResourceReference(Border.BorderBrushProperty, "StatsHeadRule");
        stack.Children.Add(info);

        // Cards of other players' decks: their names are read apart, and until then they are not listed.
        if (compared.Others.Count > 0 && CommunityCardsNamed(compared.Others.Select(o => o.Card).ToList()))
        {
            var cards = new WrapPanel { Margin = new Thickness(0, 6, -5, -5) };
            var vocabulary = DeckCardNames.Peek(StatsModId());
            foreach (var (card, percent) in compared.Others)
            {
                _mpCardDetails.TryGetValue(card, out var detail);
                cards.Children.Add(BuildDeckChip(
                    detail?.Name ?? vocabulary?.NameOf(card) ?? card, vocabulary?.IconOf(card), percent, community: true,
                    Strings.Format("MpProfileDeckCardTip", percent, civ)));
            }
            stack.Children.Add(DeckAgeBlock(Strings.Get("MpProfileDeckCommunity"), cards));
        }

        if (compared.Decks >= DeckStatsView.MinDecksForPercent)
        {
            var note = StatsProse(
                Strings.Format("MpProfileDeckCompared", compared.Decks, civ, DeckStatsView.TailMaxPlayers),
                "StatsNoteSize", "StatsNote");
            note.Margin = new Thickness(0, 12, 0, 0);
            stack.Children.Add(note);
        }

        return ProfileGlass(stack, new Thickness(20, 18, 20, 20));
    }

    /// <summary>The cards whose names were asked for already; the ones the mod does not name stay as codes.</summary>
    private readonly HashSet<string> _deckNamesTried = new(StringComparer.Ordinal);

    /// <summary>Whether every one of these cards can be written by its name. If not, their names are read off
    /// the game's files and the deck is drawn again.</summary>
    private bool CommunityCardsNamed(IReadOnlyList<string> cards)
    {
        string mod = StatsModId() ?? "";
        var vocabulary = DeckCardNames.Peek(mod);
        var missing = cards.Where(c => !_mpCardDetails.ContainsKey(c) && (vocabulary == null || vocabulary.NameOf(c) == c)
                                       && !_deckNamesTried.Contains(mod + "|" + c)).ToList();
        if (missing.Count == 0) return true;
        foreach (var card in missing) _deckNamesTried.Add(mod + "|" + card);
        _ = ReadCommunityCardsAsync(mod, missing);
        return false;
    }

    private async Task ReadCommunityCardsAsync(string mod, IReadOnlyList<string> cards)
    {
        try
        {
            // Another page is reading this mod's files, and would tell only itself when it is done.
            while (DeckCardNames.IsReading(mod)) await Task.Delay(60);
            await DeckCardNames.ResolveAsync(mod, GetInstallPath, cards, Array.Empty<string>());
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Profile: names of the community's cards not read: {ex.Message}");
        }
        if (_profileSection == ProfileSection.Decks) FillDeckDetail();
    }

    private static string DeckCardsText(HomeCityDeckEntry deck)
        => deck.Cards.Count == 1 ? Strings.Get("MpProfileDeckCardsOne") : Strings.Format("MpProfileDeckCards", deck.Cards.Count);

    /// <summary>The age a card is sent from, in roman; null when it is not known, and then nothing says one.</summary>
    private string? CardAge(HomeCityProfile profile, string card)
        => _mpDeckFacts.TryGetValue(HomeCityCardFacts.Key(profile.Civ, card), out var fact) ? OwnDeckView.AgeNumeral(fact.Age) : null;

    /// <summary>The chosen card: its art, its name, its age when known, what it does, and how many of the
    /// community's decks bring it.</summary>
    private void FillCardInfo(Grid info, HomeCityProfile profile, string card, int? share, string civ)
    {
        info.Children.Clear();
        info.ColumnDefinitions.Clear();
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        info.ColumnDefinitions.Add(new ColumnDefinition());
        _mpCardDetails.TryGetValue(card, out var detail);
        if (detail?.IconPath != null && _mpCardIcons.TryGetValue(detail.IconPath, out var art))
        {
            var picture = ArtImage(art, 72);
            picture.VerticalAlignment = VerticalAlignment.Top;
            picture.Margin = new Thickness(0, 0, 16, 0);
            info.Children.Add(picture);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var line = new WrapPanel();
        var cardName = StatsText(detail?.Name ?? card, "ProfileDeckCardSize", "StatsStrong", FontWeights.SemiBold);
        cardName.TextWrapping = TextWrapping.Wrap;
        cardName.Margin = new Thickness(0, 0, 10, 0);
        line.Children.Add(cardName);
        if (CardAge(profile, card) is { } numeral)
            line.Children.Add(StatsText(Strings.Format("MpProfileDeckCardAge", numeral), "StatsNoteSize", "ProfileGold", FontWeights.SemiBold));
        words.Children.Add(line);
        if (!string.IsNullOrWhiteSpace(detail?.Description))
        {
            var text = StatsProse(detail!.Description, "StatsBodySize", "StatsSoft");
            text.Margin = new Thickness(0, 6, 0, 0);
            words.Children.Add(text);
        }
        if (share != null)
        {
            var note = StatsProse(Strings.Format("MpProfileDeckCardTip", share.Value, civ), "StatsNoteSize", "StatsNote");
            note.Margin = new Thickness(0, 6, 0, 0);
            words.Children.Add(note);
        }
        info.Children.Add(WithColumn(words, 1));
    }

    private static FrameworkElement DeckAgeBlock(string heading, UIElement cards)
    {
        var block = new StackPanel();
        block.Children.Add(StatsText(heading, "StatsHeaderSize", "StatsLabel", FontWeights.Bold));
        block.Children.Add(cards);

        var wrap = new Border
        {
            Child = block,
            Margin = new Thickness(0, 16, 0, 0),
            Padding = new Thickness(0, 12, 0, 0),
            BorderThickness = new Thickness(0, 1, 0, 0),
        };
        wrap.SetResourceReference(Border.BorderBrushProperty, "StatsRowRule");
        return wrap;
    }

    internal static FrameworkElement BuildDeckChip(
        string name, ImageSource? art, int? percent, bool community, string tip)
    {
        var inner = new StackPanel { Orientation = Orientation.Horizontal };
        if (art != null)
        {
            var picture = ArtImage(art, 24);
            picture.Margin = new Thickness(0, 0, 6, 0);
            inner.Children.Add(picture);
        }
        inner.Children.Add(StatsText(name, "StatsNoteSize", "StatsFigure", FontWeights.Medium));
        if (percent != null)
        {
            var share = StatsMono(percent.Value + " %", "StatsLabelSize", "ProfileLinkText", FontWeights.SemiBold);
            share.Margin = new Thickness(6, 0, 0, 0);
            inner.Children.Add(share);
        }

        var chip = new Border
        {
            Height = art != null ? 32 : 24,
            Padding = new Thickness(art != null ? 4 : 9, 0, 9, 0),
            Margin = new Thickness(0, 0, 5, 5),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Child = inner,
            ToolTip = TooltipHelper.Wrap(tip),
        };
        ToolTipService.SetInitialShowDelay(chip, 0);
        ToolTipService.SetShowDuration(chip, 30_000);
        chip.SetResourceReference(Border.BackgroundProperty, community ? "ProfileCommunityFill" : "StatsChipFill");
        chip.SetResourceReference(Border.BorderBrushProperty, community ? "ProfileCommunityRim" : "StatsChipRim");
        return chip;
    }
}
