using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The Profile window, designs 140 (docs/design/design_perfil_v5), 153 and 158: the cover behind everything
/// (<see cref="ProfileCoverBackdrop"/>), the header with the player's name and rank, the sections as tabs under
/// it, and the section that is open.
///
/// <para>The header has a key of its own (<see cref="HeroKey"/>). The page is rebuilt whole on every datum
/// that lands, which costs nothing; the badge up there is animated, and rebuilding it would start its
/// light again each time.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The window's width, or the design's while there is no window (tests).</summary>
    private double ProfileWidth => ProfileBodyOverride is { } alone ? (alone.Width is > 0 and var given ? given : ProfileLayout.Width)
        : _profileWindow?.ActualWidth is > 0 and var w ? w
        : _profileWindow?.Width is > 0 and var asked ? asked : ProfileLayout.Width;

    private double ProfileHeight => _profileWindow?.ActualHeight is > 0 and var h ? h
        : _profileWindow?.Height is > 0 and var asked ? asked : ProfileLayout.Height;

    private ProfileShape ShapeOfProfile() => ProfileLayout.For(ProfileWidth, ProfileHeight, TextScale.CurrentFactor);

    /// <summary>What a section has across.</summary>
    private double ProfileContentWidth => ProfileLayout.Content(ProfileWidth, ShapeOfProfile());

    /// <summary>Everything in the page that moves in steps: a resize between two steps redraws nothing.</summary>
    private (ProfileShape Shape, bool HistoryWide, int Medals) ProfileSteps()
    {
        double content = ProfileContentWidth, text = TextScale.CurrentFactor;
        return (ShapeOfProfile(), ProfileLayout.HistoryWide(content, text), ProfileLayout.MedalColumns(content, text));
    }

    private (ProfileShape Shape, bool HistoryWide, int Medals) _profileSteps;

    /// <summary>Called by the window: only a change of step redraws anything.</summary>
    internal void OnProfileWindowResized()
    {
        if (ProfileSteps() != _profileSteps) RenderProfileTab();
    }

    /// <summary>
    /// Draws the profile. Everything comes from what is already in hand (the standing, the community's
    /// figures, the history), so this costs no request and is safe to call again on a language change or
    /// when any of them lands.
    /// </summary>
    private void RenderProfileTab()
    {
        // The preview's sample, and another player: the same page, with their standing and history swapped
        // in (MultiplayerTab.EloPreview.cs, MultiplayerTab.OtherProfile.cs).
        if (TryRenderPreviewProfile()) return;
        if (TryRenderOtherProfile()) return;

        // Every caller is guarded, but guard here too: the page is reached from a session change, a fetch
        // landing and a language switch, and the window can be closed at any of them.
        var window = _profileWindow;
        var alone = ProfileBodyOverride;
        if ((alone ?? window?.ProfileBody) is not { } body) return;
        // Whoever is writing in the History's search goes on writing: the same box is put back below.
        bool searching = _historySearchBox?.IsKeyboardFocused == true;
        bool choosing = _medalGames?.IsKeyboardFocusWithin == true;
        body.Children.Clear();
        _medalPage = null;
        _medalTiles.Clear();

        var user = PreviewProfileUser() ?? _session?.CurrentUser;
        if (user == null)
        {
            _heroKey = null;
            window?.ProfileHeroHost.Children.Clear();
            window?.ProfileBackdrop.Clear();
            if (window != null) window.ProfileTabsHost.Child = null;
            CloseCustomize();
            var prompt = StatsProse(Strings.Get("MpSignInPrompt"), "StatsBodySize");
            prompt.Margin = new Thickness(24, 60, 24, 24);
            body.Children.Add(prompt);
            return;
        }

        // Fetched elsewhere and cached: asking here only starts a fetch that has not happened yet, and the
        // page redraws when it lands. Not after a failure, which repaints this page: asking again from here
        // would be a request every time the server says no. "Try again" clears it.
        if (_cachedStanding == null && !_standingFailed && !_renderingOtherProfile) _ = LoadStandingAsync();
        if (_communityStats == null && _session?.Status == MultiplayerSession.SessionStatus.SignedIn)
            _ = RefreshActivityStripAsync();
        // It cannot loop: RefreshHistoryAsync sets its flag and stamps the attempt before its first await.
        // One already on screen is asked for again once it is a minute old, or after a match of the
        // viewer's (HistoryNeedsFetch).
        if (!_renderingOtherProfile && HistoryNeedsFetch()) _ = RefreshHistoryAsync();

        _profileSteps = ProfileSteps();
        var shape = _profileSteps.Shape;

        // With no window (tests) the header, the tabs and the section are one column.
        if (alone != null)
        {
            alone.Children.Add(BuildProfileHero(user, shape));
            alone.Children.Add(BuildProfileTabs(user, shape));
        }
        else
        {
            ShowCover(window!.ProfileBackdrop, shape);
            string key = HeroKey(user, shape);
            if (key != _heroKey || window!.ProfileHeroHost.Children.Count == 0)
            {
                _heroKey = key;
                window!.ProfileHeroHost.Children.Clear();
                window.ProfileHeroHost.Children.Add(BuildProfileHero(user, shape));
            }
            window!.ProfileTabsHost.Child = BuildProfileTabs(user, shape);
        }

        double side = ProfileLayout.Side(shape), top = shape.OneColumn ? 14 : 16;
        var page = new StackPanel { Margin = new Thickness(side, top, side, shape.OneColumn ? 20 : 24) };
        body.Children.Add(page);
        if (window != null) window.ProfileTopButton.Margin = new Thickness(0, 0, side + 16, 16);
        switch (_profileSection)
        {
            case ProfileSection.History:
                RenderProfileHistory(page);
                if (searching) _historySearchBox?.Focus();
                break;
            case ProfileSection.Civs:
                RenderProfileCivs(page);
                break;
            case ProfileSection.Decks:
                ForgetLocalDataOfAnotherMod();
                RenderProfileDecks(page);
                if (!_mpDecksLoaded && !_mpDecksLoading) _ = LoadMpDecksAsync();
                break;
            case ProfileSection.Achievements when AchievementsShown:
                RenderProfileAchievements(page);
                if (choosing) _medalGameChosen?.Focus();
                break;
            default:
                RenderProfileOverview(page);
                break;
        }
        RefreshCustomize();
        RefreshMedal();
    }

    /// <summary>Another section, from its tab or from a card that leads to it.</summary>
    private void OpenProfileSection(ProfileSection section)
    {
        _profileSection = section;
        CloseCustomize();
        RenderProfileTab();
        _profileWindow?.ProfileScroll.ScrollToTop();
    }

    // ---------------------------------------------------------------- the header

    private string? _heroKey;

    /// <summary>What the header says about the player's rank, or null while the standing is not here.</summary>
    private ProfileHero? HeroNow()
    {
        if (_cachedStanding is not { } standing) return null;
        var (ladders, _) = ProfileLadders(standing);
        return ProfileHeroView.For(ladders,
            hidden: _renderingOtherProfile && standing.RatingPrivate == true,
            them: _renderingOtherProfile,
            sizeOf: team => CommunityStatsView.RankedPlayers(_communityStats, team) is > 0 and var n ? n : null,
            table: team => team ? CommunityStatsView.TeamRows(_communityStats) : CommunityStatsView.Rows(_communityStats),
            required: team => PlacementRequiredFor(team ? ladders.Team : ladders.Default, team));
    }

    /// <summary>The war or the mod whose picture is behind the name; null = the one of Wars of Liberty.</summary>
    private string? CoverNow() => _cachedStanding == null ? null
        : ProfileCoverView.Shown(_cachedStanding, AchvForCover(), own: !_renderingOtherProfile);

    private string HeroKey(LobbyUserSummary user, ProfileShape shape) => string.Join("|",
        user.Id, user.DisplayName, user.DiscordUsername, user.AvatarUrl, shape, HeroNow(), RatingState,
        Strings.Language, TextScale.CurrentFactor, RankBadge.ReducedEffects, _renderingOtherProfile);

    /// <remarks><c>internal</c> so the tests build the real header.</remarks>
    internal FrameworkElement BuildProfileHero(LobbyUserSummary user, ProfileShape shape)
    {
        var sizes = ProfileLayout.Hero(shape);
        var now = HeroNow();
        RankAge? age = now?.Age;
        var tones = HeroTones(age);

        var root = new Grid { Height = sizes.Height, Tag = "ProfileHeader", ClipToBounds = false };

        var content = new Grid
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(sizes.Side, 0, sizes.Side, sizes.Bottom),
        };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        root.Children.Add(content);

        content.Children.Add(new PortraitRing(sizes.Portrait, age,
            BuildAvatarDisc(user.DisplayName, user.AvatarUrl, sizes.Portrait - 2 * PortraitRing.PictureInset(sizes.Portrait))));

        // ---- who
        var name = new TextBlock
        {
            Text = user.DisplayName, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        name.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        name.SetResourceReference(TextBlock.FontSizeProperty, sizes.NameKey);
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(sizes.Gap, 0, 24, 0) };
        bool beside = shape is { Tall: true, OneColumn: false };
        TextBlock? login = null;
        if (!string.IsNullOrWhiteSpace(user.DiscordUsername))
        {
            login = StatsText("@" + user.DiscordUsername, beside ? "StatsBodySize" : "StatsProseSize", "StatsSoft", FontWeights.Normal);
            login.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        if (beside && login != null)
        {
            // On the name's baseline: the letters' feet are what the eye lines up.
            login.VerticalAlignment = VerticalAlignment.Bottom;
            login.Margin = new Thickness(12, 0, 0, 8 * TextScale.CurrentFactor);
            var line = new NameWithTail();
            line.Children.Add(name);
            line.Children.Add(login);
            who.Children.Add(line);
        }
        else
        {
            who.Children.Add(name);
            if (login != null)
            {
                login.HorizontalAlignment = HorizontalAlignment.Left;
                login.Margin = new Thickness(0, shape.Tall ? 2 : 1, 0, 0);
                who.Children.Add(login);
            }
        }
        if (shape.Tall && now?.Other is { } other) who.Children.Add(BuildHeroPill(other));
        content.Children.Add(WithColumn(who, 1));

        // ---- the rank, or why there is none to say
        if (now == null)
        {
            var wait = StatsText(Strings.Get(RatingState == ProfileRatingState.Failed ? "MpProfileRatingFailed" : "MpProfileRatingLoading"),
                "StatsProseSize", "StatsSoft", FontWeights.Medium);
            wait.VerticalAlignment = VerticalAlignment.Bottom;
            content.Children.Add(WithColumn(wait, 2));
            _profileWindow?.ProfileBackdrop.FollowHeader(who, wait, null);
            return root;
        }

        // Nobody has a place while being placed, off the table for not playing, or with a private rating.
        var rank = BuildHeroRank(now, sizes, shape.Tall, tones,
            LinksWork && now is { Place: > 0, Age: not null } ? () => OpenPlaceOf(user.Id, now.Team) : null);
        rank.VerticalAlignment = VerticalAlignment.Center;
        content.Children.Add(WithColumn(rank, 2));

        Grid? slot = null;
        if (age is { } badgeAge)
        {
            var kind = now.Team ? BadgeKind.Team : BadgeKind.Solo;
            var shown = new ShownBadge(kind, badgeAge, now.Place, null, 0);
            // The slot keeps a team badge's second shield inside the margin (RankBadge.FootprintWidth).
            var badge = RankBadge.BuildFor(shown, sizes.Badge, "profile-hero",
                RankBadgeTips.Text(shown, CommunityStatsView.RequiredDecided(_communityStats)) + (LinksWork ? "\n" + Strings.Get("LinkRankGuide") : ""),
                onClick: LinksWork ? OpenGuide : null, halo: true);
            if (LinksWork) MakeKeyboardLink(badge, Strings.Get("LinkRankGuide"), "Profile:Badge", OpenGuide);
            void OpenGuide() => ShowRankGuide(kind, _profileWindow?.ProfileContentRoot);
            slot = new Grid
            {
                Width = RankBadge.FootprintWidth(sizes.Badge, kind),
                Margin = new Thickness(shape is { Tall: true, OneColumn: false } ? 22 : 14, 0, shape.Tall ? 8 : 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            badge.HorizontalAlignment = HorizontalAlignment.Left;
            slot.Children.Add(badge);
            content.Children.Add(WithColumn(slot, 3));
        }
        _profileWindow?.ProfileBackdrop.FollowHeader(who, rank, slot);
        return root;
    }

    /// <summary>The mod whose picture is behind the name when no painting is.</summary>
    private string CoverMod() => ProfileCoverView.ModOf(CoverNow()) is { } mod && ModHero(mod) != null ? mod : ModRegistry.WolId;

    /// <summary>Where a mod's picture is, or null for a mod this launcher does not know or that has none.</summary>
    private static string? ModHero(string modId) => ModRegistry.Find(modId)?.ResolveHeroSources().FirstOrDefault();

    /// <summary>A mod's picture, cut round what it shows. Null while there is none to draw.</summary>
    private static ScenePicture? ModScene(string modId, int width, CornerRadius corners)
    {
        if (ModPicture(modId, width) is not { } picture) return null;
        var (x, y) = ProfileCoverView.FocusOf(modId);
        return new ScenePicture(picture, x, y, corners);
    }

    private static System.Windows.Media.Imaging.BitmapSource? ModPicture(string modId, int width)
        // A picture still downloading belongs to the thread that asked for it first.
        => MainWindow.TryLoadTileImage(ModHero(modId), width) is { } brush && brush.CheckAccess()
            ? brush.ImageSource as System.Windows.Media.Imaging.BitmapSource : null;

    /// <summary>
    /// The cover behind the page (design 158): the painting or the mod's picture, and the rank's colour under the
    /// badge. It is apart from the header, whose badge starts its light again whenever it is rebuilt.
    /// </summary>
    private void ShowCover(ProfileCoverBackdrop backdrop, ProfileShape shape)
    {
        string? cover = CoverNow();
        string mod = CoverMod();
        CoverPicture? Find()
        {
            if (AchievementArt.Of(cover) is { } art && AchievementPictures.Scene(cover, earned: true, AchievementPictures.FileHeight) is { } painting)
                return new CoverPicture(painting, .5, art.FocusY);
            if (ModPicture(mod, MainWindow.StripDecodeWidth) is not { } picture) return null;
            var (x, y) = ProfileCoverView.FocusOf(mod);
            // One on the internet is already here at its own size, or on its way.
            string? file = ModHero(mod) is { } where && !where.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? where : null;
            return new CoverPicture(picture, x, y, file);
        }
        var now = HeroNow();
        bool hidden = _renderingOtherProfile && _cachedStanding?.RatingPrivate == true;
        backdrop.Show(string.Join("|", cover, mod, ModHero(mod)), Find,
            hidden ? null : Medal.Hex(HeroTones(now?.Age).Main), shape, ProfileLayout.Hero(shape).Height, ProfileTabsHeight);
    }

    /// <summary>The rank's two colours, or the page's blue where there is no rank to say.</summary>
    private static (string Main, string Light) HeroTones(RankAge? age)
        => age is { } known && RankAges.IsPlaced(known) ? RankAgeColors.Of(known) : (Main: "#4D79B8", Light: "#9FC6F5");

    private static double ProfileTabsHeight => Math.Round(46 * Math.Max(1, TextScale.CurrentFactor));

    /// <summary>"Teams: in placement", or the rank and place in the other mode, in that rank's colour.</summary>
    private static FrameworkElement BuildHeroPill(ProfileHeroPill pill)
    {
        var ink = Medal.Hex(pill.Age is { } age && RankAges.IsPlaced(age) ? RankAgeColors.Of(age).Light : "#F5BD76");
        var brush = new SolidColorBrush(ink);
        brush.Freeze();
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = brush, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        var words = StatsText(pill.Text, "StatsDeckCountSize", "StatsSoft", FontWeights.SemiBold);
        words.Foreground = brush;
        words.TextTrimming = TextTrimming.CharacterEllipsis;
        line.Children.Add(WithColumn(words, 1));
        var box = new Border
        {
            Child = line, MinHeight = 26, CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 2, 12, 2),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, ink.R, ink.G, ink.B)),
            Background = new SolidColorBrush(Color.FromArgb(0x9E, 5, 10, 18)),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 9, 0, 0), Tag = "ProfileOtherMode",
        };
        return box;
    }

    /// <summary>The rank's name, the place, the way to the next badge and how much of it is left.</summary>
    private static FrameworkElement BuildHeroRank(ProfileHero now, ProfileHeroSizes sizes, bool tall, (string Main, string Light) tones, Action? openPlace = null)
    {
        double width = TextScale.Widened(sizes.RankColumn);
        var column = new StackPanel();
        var title = SocialParts.Serif(now.Title, sizes.RankKey, now.Age == null ? "#DCE7F5" : tones.Light);
        title.HorizontalAlignment = HorizontalAlignment.Right;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        column.Children.Add(title);

        var place = StatsText(tall ? now.Line : now.ShortLine, "StatsProseSize", "StatsFigure", FontWeights.Medium);
        place.TextAlignment = TextAlignment.Right;
        place.HorizontalAlignment = HorizontalAlignment.Right;
        place.TextWrapping = TextWrapping.Wrap;
        place.Margin = new Thickness(0, tall ? 7 : 3, 0, 0);
        if (openPlace != null) LinkTo(place, "Profile:Place", Strings.Get("LinkPlace"), openPlace, word: place);
        column.Children.Add(place);
        if (!tall)
        {
            column.MaxWidth = Math.Max(width, TextScale.Widened(230));
            return column;
        }
        // The words may be wider than the bar, so that "188 points to Sovereign" stays on one line.
        column.MinWidth = width;
        column.MaxWidth = width * 1.6;

        if (now.Fill is { } fill)
        {
            double part = Math.Clamp(fill, 0, 1);
            var bar = new Grid();
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
            bar.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = new LinearGradientBrush(Medal.Hex(tones.Main), Medal.Hex(tones.Light), 0),
            });
            column.Children.Add(new Border
            {
                Width = width, HorizontalAlignment = HorizontalAlignment.Right,
                Height = 8, CornerRadius = new CornerRadius(4), Child = bar, Margin = new Thickness(0, 7, 0, 0),
                BorderThickness = new Thickness(1), BorderBrush = Solid("#24FFFFFF"),
                Background = new SolidColorBrush(Color.FromArgb(0xB3, 5, 10, 18)),
            });
        }

        TextBlock? note = null;
        if (now.Next is { } next)
        {
            note = StatsText("", "StatsNoteSize", "StatsSoft", FontWeights.Normal);
            note.Text = null;
            bool one = next.Points == 1;
            AddTemplateRuns(note, Strings.Get(one ? "MpHeroNextOne" : "MpHeroNext"), i => one || i == 1
                ? new Run(Strings.Get(RankAges.NameKey(next.NextAge))) { FontWeight = FontWeights.SemiBold, Foreground = Solid(RankAgeColors.Of(next.NextAge).Light) }
                : new Run(next.Points.ToString(CultureInfo.InvariantCulture)));
            if (now.Places > 0)
                note.Inlines.Add(new Run(now.Places == 1 ? Strings.Get("MpHeroPlacesOne") : Strings.Format("MpHeroPlaces", now.Places)));
        }
        else if (now.Note != null) note = StatsText(now.Note, "StatsNoteSize", "StatsSoft", FontWeights.Normal);
        if (note != null)
        {
            note.TextWrapping = TextWrapping.Wrap;
            note.TextAlignment = TextAlignment.Right;
            note.HorizontalAlignment = HorizontalAlignment.Right;
            note.Margin = new Thickness(0, 7, 0, 0);
            column.Children.Add(note);
        }
        return column;
    }

    // ---------------------------------------------------------------- the sections, as tabs

    private FrameworkElement BuildProfileTabs(LobbyUserSummary user, ProfileShape shape)
    {
        var bar = new Grid { Margin = new Thickness(ProfileLayout.Side(shape), 0, ProfileLayout.Side(shape), 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Back to the profile this one was opened from, or to one's own.
        if (BuildProfileReturn() is { } back) bar.Children.Add(back);

        double gap = shape.OneColumn ? 18 : 26;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
        int played = _historyRows?.Count ?? 0, civs = CivStatsView.Rows(_historyRows).Count;
        int decks = _mpDeckProfiles.Sum(p => p.Decks.Count(d => d.Cards.Count > 0));
        // The counts are the first to go where another player's buttons need the room.
        bool counts = !(shape.OneColumn && _renderingOtherProfile);
        string Shown(int n) => counts && n > 0 ? n.ToString(CultureInfo.InvariantCulture) : "";
        foreach (var (section, key, count) in new[]
                 {
                     (ProfileSection.Overview, "MpProfileSectionOverview", ""),
                     (ProfileSection.History, "MpSubtabHistory", Shown(played)),
                     (ProfileSection.Civs, "MpProfileSectionCivs", Shown(civs)),
                     (ProfileSection.Decks, "MpProfileSectionDecks", Shown(decks)),
                     (ProfileSection.Achievements, "AchvSection", AchievementsShown && counts ? AchvTabCount() : ""),
                 })
        {
            // Decks are the viewer's own files, and medals exist only on a server that has them.
            if (_renderingOtherProfile && section == ProfileSection.Decks) continue;
            if (section == ProfileSection.Achievements && !AchievementsShown) continue;

            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            label.Inlines.Add(new Run(Strings.Get(key)));
            if (count.Length > 0)
            {
                var number = new Run("\u00a0" + count) { FontWeight = FontWeights.Medium };
                number.SetResourceReference(TextElement.FontFamilyProperty, "MonoFont");
                number.SetResourceReference(TextElement.FontSizeProperty, "StatsDeckCountSize");
                number.SetResourceReference(TextElement.ForegroundProperty, "ProfileTabCount");
                label.Inlines.Add(number);
            }
            var tab = new Button { Content = label, Tag = _profileSection == section ? "active" : null, Margin = new Thickness(0, 0, gap, 0) };
            tab.SetResourceReference(StyleProperty, "ProfileTab");
            AutomationProperties.SetName(tab, Strings.Get(key));
            AutomationProperties.SetAutomationId(tab, "ProfileTab:" + section);
            var chosen = section;
            tab.Click += (_, _) => OpenProfileSection(chosen);
            row.Children.Add(tab);
        }
        bar.Children.Add(WithColumn(row, 1));
        _profileWindow?.ProfileBackdrop.FollowTabs(row, gap);

        FrameworkElement? right = _renderingOtherProfile
            ? BuildPersonButtons(new SocialPerson
            {
                UserId = user.Id, Login = user.DiscordUsername, DisplayName = user.DisplayName, AvatarUrl = user.AvatarUrl,
            })
            : BuildCustomizeButton(shape);
        if (right != null)
        {
            right.Margin = new Thickness(0);
            right.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(WithColumn(right, 2));
        }

        var strip = new Border { Height = ProfileTabsHeight, BorderThickness = new Thickness(0, 0, 0, 1), Child = bar, Tag = "ProfileTabs" };
        strip.SetResourceReference(Border.BorderBrushProperty, "StatsHeadRule");
        return strip;
    }

    // ---------------------------------------------------------------- shared by the sections

    /// <summary>A card of the page: the fill, the rim and the light along its top.</summary>
    private static Border ProfileGlass(UIElement child, Thickness padding)
    {
        var light = new Border { CornerRadius = new CornerRadius(13), IsHitTestVisible = false };
        light.SetResourceReference(Border.BackgroundProperty, "ProfileCardLight");
        var layers = new Grid();
        layers.Children.Add(light);
        if (child is FrameworkElement content && content.Margin == default) content.Margin = padding;
        layers.Children.Add(child);
        var card = new Border { Child = layers, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, "ProfileCardFill");
        card.SetResourceReference(Border.BorderBrushProperty, "ProfileCardRim");
        return card;
    }

    private static TextBlock ProfileCardTitle(string text)
        => StatsText(text, "ProfileCardTitleSize", "StatsStrong", FontWeights.SemiBold);

    private static TextBlock ProfileNote(string text)
    {
        var note = StatsProse(text, "StatsProseSize", "StatsNote");
        note.Margin = new Thickness(0, 10, 0, 0);
        return note;
    }

    /// <summary>"See all 75", at the end of a card's title.</summary>
    private static Button ProfileLink(string id, string words, Action choose)
    {
        var link = new Button { Content = words, VerticalAlignment = VerticalAlignment.Center };
        link.SetResourceReference(StyleProperty, "MpLinkButton");
        link.SetResourceReference(FontSizeProperty, "StatsProseSize");
        link.SetResourceReference(ForegroundProperty, "ProfileLinkText");
        link.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetAutomationId(link, "Profile:" + id);
        link.Click += (_, _) => choose();
        return link;
    }

    /// <summary>A card's first line: its title, a note beside it, and what is at the far end.</summary>
    private static Grid ProfileCardHead(string title, UIElement? note = null, FrameworkElement? end = null)
    {
        var head = new Grid { MinHeight = 24 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(ProfileCardTitle(title));
        if (note is FrameworkElement words)
        {
            words.Margin = new Thickness(10, 0, 10, 0);
            head.Children.Add(WithColumn(words, 1));
        }
        if (end != null) head.Children.Add(WithColumn(end, 2));
        return head;
    }

    /// <summary>Two or three words to choose between, in a dark capsule.</summary>
    private static FrameworkElement ProfileSwitch(string id, IEnumerable<(string Words, bool On, Action Choose)> options)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        int i = 0;
        foreach (var (words, on, choose) in options)
        {
            var option = new Button { Content = words, Tag = on ? "active" : null };
            option.SetResourceReference(StyleProperty, "ProfileMiniTab");
            AutomationProperties.SetAutomationId(option, $"Profile:{id}:{i++}");
            option.Click += (_, _) => { if (!on) choose(); };
            row.Children.Add(option);
        }
        var well = new Border { Child = row, CornerRadius = new CornerRadius(15), Padding = new Thickness(3), VerticalAlignment = VerticalAlignment.Center };
        well.SetResourceReference(Border.BackgroundProperty, "GlassWell");
        return well;
    }

    /// <summary>A civilization's flag at 3:2, or a blank tile while the mod's files are being read.</summary>
    private static FrameworkElement ProfileFlag(ImageSource? flag, double width, double height)
    {
        var box = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
        if (flag == null)
        {
            box.SetResourceReference(Border.BackgroundProperty, "StatsChipFill");
            return box;
        }
        // The game's flags are painted on a square: the part between the bands is the flag.
        var brush = new ImageBrush(flag) { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        box.Background = brush;
        return box;
    }
}
