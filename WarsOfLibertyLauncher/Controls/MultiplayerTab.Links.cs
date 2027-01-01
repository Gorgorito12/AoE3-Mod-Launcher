using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>A map as a match stores it, in the <c>Tag</c> of its words.</summary>
internal sealed record MatchMap(string Name);

/// <summary>
/// Where everything leads (design 168). One method for each kind of thing, whatever the screen: the same
/// thing always goes to the same place. Each has its question beside it, and what leads nowhere is not
/// drawn as a link: no id, nobody signed in (every sample screen), a mod that is not in the catalogue.
/// </summary>
public partial class MultiplayerTab
{
    private bool LinksWork => IsSignedIn;

    /// <summary>Makes something drawn lead somewhere: the hand, the press, Tab and Enter, and its name for a
    /// screen reader. A piece of a line of text goes through <see cref="InlineLinks.Wrap"/> instead.</summary>
    /// <param name="word">What is underlined while the pointer or the keyboard is on it. Without one, a
    /// frame with no colour of its own is lit.</param>
    /// <param name="keyboard">False for a flag whose name beside it leads there too: Tab stops once.</param>
    private static void LinkTo(FrameworkElement element, string id, string says, Action open, TextBlock? word = null, bool keyboard = true)
    {
        element.Cursor = Cursors.Hand;
        // The gaps between its pieces are pressed too.
        bool plain = element is Border { Background: null };
        if (element is Panel { Background: null } panel) panel.Background = Brushes.Transparent;
        if (element is Border { Background: null } frame) frame.Background = Brushes.Transparent;
        element.ToolTip = TooltipHelper.Wrap(says);
        element.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            open();
        };
        if (keyboard) MakeKeyboardLink(element, says, id, open);
        void Mark()
        {
            bool on = element.IsMouseOver || element.IsKeyboardFocused;
            if (word != null) word.TextDecorations = on ? TextDecorations.Underline : null;
            else if (plain) ((Border)element).Background = on ? Solid("#2182AFFF") : Brushes.Transparent;
        }
        if (word == null && !plain) return;
        element.MouseEnter += (_, _) => Mark();
        element.MouseLeave += (_, _) => Mark();
        element.IsKeyboardFocusedChanged += (_, _) => Mark();
    }

    // ---------------------------------------------------------------- a match

    /// <summary>The match the profile being opened opens on, while it is being opened.</summary>
    private (string Id, bool SaysOlder)? _profileOpensOn;

    /// <summary>One match in one player's History, open and in view: in a window that is closed, on another
    /// section or on another player.</summary>
    /// <param name="saysOlder">Whether to say that it is older than what is kept when it is not there. A
    /// notice says nothing: the History alone is what is left of it.</param>
    /// <param name="within">Whether it is a link of the profile's own window, which then offers the way back.</param>
    internal void OpenMatchOf(string matchId, string? userId, string? name, string? login = null, string? avatarUrl = null, bool saysOlder = false, bool within = false)
    {
        _profileOpensOn = (matchId, saysOlder);
        try { OpenProfileOf(userId, name, login, avatarUrl, section: ProfileSection.History, within: within); }
        finally { _profileOpensOn = null; }
    }

    /// <summary>Whose History a match is opened in: mine when I played it, or the winner's; of a team, the
    /// first of its side. Null when nobody won it, or nobody can be opened.</summary>
    internal static T? WhoseMatch<T>(IReadOnlyList<T> players, Func<T, string?> idOf, Func<T, bool> won, string? me) where T : class
    {
        var known = players.Where(p => !string.IsNullOrWhiteSpace(idOf(p))).ToList();
        return known.FirstOrDefault(p => me != null && idOf(p) == me) ?? known.FirstOrDefault(won);
    }

    /// <summary>"See the match", to whoever's History it is opened in. Null when it cannot be opened.</summary>
    private Button? BuildMatchButton<T>(string? matchId, string id, double height, IReadOnlyList<T> players, Func<T, string?> idOf, Func<T, string?> nameOf,
        Func<T, string?> avatarOf, Func<T, bool> won) where T : class
    {
        if (!LinksWork || string.IsNullOrWhiteSpace(matchId)) return null;
        if (WhoseMatch(players, idOf, won, _session?.CurrentUser?.Id) is not { } whose || !MayOpenProfile(idOf(whose))) return null;
        var button = Secondary(Strings.Get("LinkMatch"), () => OpenMatchOf(matchId!, idOf(whose), nameOf(whose), null, avatarOf(whose), saysOlder: true), height);
        AutomationProperties.SetAutomationId(button, id);
        return button;
    }

    // ---------------------------------------------------------------- a tournament

    private bool MayOpenTournament(string? id) => LinksWork && !_demoTournaments && !string.IsNullOrWhiteSpace(id);

    /// <summary>A tournament's page, on the tie a match was when it is known. It is asked for before leaving:
    /// one that is gone, or that is not the player's to see, leaves them where they were.</summary>
    /// <param name="matchId">The match that was played, when the link comes from one.</param>
    private async Task OpenTournamentPage(string id, string? matchId = null)
    {
        if (!MayOpenTournament(id) || TournamentApiOrNull is not { } api) return;
        TournamentDetail? detail;
        try { detail = await api.GetTournamentAsync(id); }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Link: tournament {id} not opened: {ex.Message}");
            bool gone = ex is LobbyApiException { Status: 403 or 404 };
            _showAppToast?.Invoke(new AppToast.ToastOptions(AppToast.ToastTone.Warn, AppToast.ToastIcon.Warn,
                Strings.Get(gone ? "ToastTournamentGone" : "ToastTournamentNotRead"),
                Strings.Get(gone ? "ToastTournamentGoneBody" : "ToastTournamentNotReadBody"),
                Array.Empty<AppToast.ToastAction>(), Cause: ToastCause.Answer));
            return;
        }
        if (!ReferenceEquals(api, TournamentApiOrNull)) return;
        Jump(() => ShowTournament(id, detail, TieOf(detail, matchId)));
    }

    /// <summary>The tie of the bracket a match was played for.</summary>
    internal static string? TieOf(TournamentDetail? detail, string? matchId)
        => string.IsNullOrWhiteSpace(matchId) ? null : detail?.Matches?.FirstOrDefault(m => m.MatchId == matchId)?.Id;

    private void ShowTournament(string id, TournamentDetail? detail, string? tie)
    {
        _selectedTournamentId = id;
        _tournamentDetail = detail;
        _selectedMatchId = tie;
        if (tie != null) _tournamentTabs[id] = TournamentTab.Bracket;
        _activeSubtab = Subtab.Tournaments;
        UpdateSubtabHighlights();
        RefreshFromSession();
        RenderTournamentsTab();
        // The rest of the list, when it was never asked for or is old. It keeps the one that is open.
        _ = RefreshTournamentsAsync();
        if (tie != null) WhenLaidOut(() => RevealTie(tie));
    }

    /// <summary>A tie of the bracket on screen, brought into view.</summary>
    private void RevealTie(string tie)
    {
        if (_bracketScroll is not { } scroll || _bracketBoxes.FirstOrDefault(b => b.Match.Id == tie) is not { } box) return;
        double z = _bracketZoom / 100;
        scroll.ScrollToHorizontalOffset(Math.Max(0, (box.X + box.Width / 2) * z - scroll.ViewportWidth / 2));
        scroll.ScrollToVerticalOffset(Math.Max(0, (box.Y + box.Height / 2) * z - scroll.ViewportHeight / 2));
    }

    // ---------------------------------------------------------------- a civilization

    /// <summary>A civilization has a card where its mod has Statistics.</summary>
    private bool MayOpenCiv(string? modId, string? civ)
        => LinksWork && !string.IsNullOrWhiteSpace(civ) && !string.IsNullOrWhiteSpace(modId)
           && (_statsMods == null ? ModRegistry.Find(modId!) != null : StatsModOptions().Any(p => string.Equals(p.Id, modId, StringComparison.OrdinalIgnoreCase)));

    /// <summary>A civilization's card, with Statistics on the mod and the ladder it was played on.</summary>
    private async Task OpenCivCard(string modId, string civ, bool team)
    {
        if (!MayOpenCiv(modId, civ)) return;
        // Whether the mod has team games is in the list of mods, and without it the page falls back to 1v1.
        if (team && _statsMods == null) await RefreshStatsModsAsync();
        Jump(() =>
        {
            bool newMod = !string.Equals(StatsModId(), modId, StringComparison.OrdinalIgnoreCase), newMode = StatsTeamMode() != team;
            _statsModId = modId;
            _statsMode = team ? "team" : null;
            if (newMod || newMode)
            {
                ForgetStatsChoices(newMod);
                InvalidateStatsForModChange();
            }
            _activeSubtab = Subtab.Stats;
            UpdateSubtabHighlights();
            // Opened before the page is drawn: its home would be drawn for nothing.
            _statsCivOpen = civ;
            _statsRival = null;
            _statsSameSide = _statsCompare = false;
            _statsHomeOffset = 0;
            RefreshFromSession();
            ScrollStatsTo(0);
            RefreshStatsForMod();
            _ = EnsureStatsCivAsync(civ);
        });
    }

    /// <summary>A civilization by the name its game shows, for the words that name it.</summary>
    private static string CivShown(string? modId, string civ)
        => !string.IsNullOrWhiteSpace(modId) && DeckCardNames.Peek(modId!) is { } names ? names.CivOf(civ) : civ;

    // ---------------------------------------------------------------- the matches of a map or a civilization

    /// <summary>What a link left chosen in Matches. Each has a label with a cross beside the search.</summary>
    private string? _matchesMap, _matchesCiv;

    /// <summary>Whether the server says it narrows the matches by map: until it does, no map leads anywhere.</summary>
    private bool _serverFiltersByMap;

    /// <summary>The same for a civilization, which older servers do too.</summary>
    private bool _serverFiltersByCiv;

    /// <summary>Any page of matches says which filters the server applies.</summary>
    private void LearnMatchFilters(IReadOnlyCollection<string>? filters)
    {
        // The period too: a map of the month opens with its thirty days, also before Matches was ever read.
        var supported = MatchBrowseQuery.ServerApplies(filters);
        if (supported != _matchesFiltersSupported)
        {
            _matchesFiltersSupported = supported;
            ApplyMatchesFilterAvailability();
        }
        bool byMap = MatchBrowseQuery.ServerFiltersByMap(filters), byCiv = MatchBrowseQuery.ServerFiltersByCiv(filters);
        if (byMap == _serverFiltersByMap && byCiv == _serverFiltersByCiv) return;
        (_serverFiltersByMap, _serverFiltersByCiv) = (byMap, byCiv);
        // The rows on screen were drawn before it was known.
        if (_activeSubtab == Subtab.Stats) QueueStatsRender();
        PaintActivityIfChanged(_communityStats);
        if (_activeSubtab == Subtab.Ranking && _rankingMode != RankingMode.Matches) RenderRankingIfChanged();
    }

    private bool MayOpenMap(string? map) => LinksWork && _serverFiltersByMap && !string.IsNullOrWhiteSpace(map);

    private bool MayOpenGamesOfCiv(string? civ) => LinksWork && _serverFiltersByCiv && !string.IsNullOrWhiteSpace(civ);

    /// <summary>Matches, with only this chosen.</summary>
    private void OpenMatchesOf(string? map = null, string? civ = null, string? modId = null, int? days = null) => Jump(() =>
    {
        (_matchesMap, _matchesCiv, _matchesModId, _matchesDays) = (map, civ, modId, days);
        _matchesQuery = "";
        _matchesReplayOnly = _matchesDecidedOnly = false;
        _matchesKind = MatchBrowseKind.All;
        MatchesSearchBox.Text = "";
        _matchesSearchTimer?.Stop();
        // An answer on its way is to another question.
        _matchesGeneration++;
        _matchesItems.Clear();
        _matchesCursor = null;
        _matchesTotal = null;
        _matchesFailure = null;
        _matchesLoaded = _matchesLoading = false;
        _matchesPaintKey = null;
        _rankingMode = RankingMode.Matches;
        ShowRanking();
        MatchesScroll?.ScrollToTop();
    });

    private readonly List<FrameworkElement> _matchesPicks = new();

    /// <summary>"Map: Florida ✕" and "Argentines ✕", after the search.</summary>
    private void FillMatchesPicks()
    {
        foreach (var old in _matchesPicks) MatchesFilterBar.Children.Remove(old);
        _matchesPicks.Clear();
        void Pick(string words, string id, Action clear)
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var said = new TextBlock
            {
                Text = words, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0), MaxWidth = Math.Round(260 * TextScale.CurrentFactor), TextTrimming = TextTrimming.CharacterEllipsis,
            };
            said.SetResourceReference(TextBlock.FontSizeProperty, "StatsNoteSize");
            line.Children.Add(said);
            var cross = new Button { Content = SocialParts.Icon(SocialParts.ClearIcon, 10, "#DCE7F5", 2.4), ToolTip = TooltipHelper.Wrap(Strings.Format("MatchesPickClear", words)) };
            cross.SetResourceReference(StyleProperty, "MatchesPickCross");
            AutomationProperties.SetName(cross, Strings.Format("MatchesPickClear", words));
            AutomationProperties.SetAutomationId(cross, "Matches:Pick:" + id);
            cross.Click += (_, _) =>
            {
                clear();
                FillMatchesPicks();
                ReloadMatches();
                // The label had the focus and is gone.
                MatchesSearchBox.Focus();
            };
            line.Children.Add(WithColumn(cross, 1));
            var chip = new Border
            {
                Child = line, MinHeight = 28, CornerRadius = new CornerRadius(14), Padding = new Thickness(11, 0, 5, 0), Margin = new Thickness(0, 3, 10, 3),
                BorderThickness = new Thickness(1), Background = Solid("#1C4679"), BorderBrush = Solid("#BF5AA2F5"), VerticalAlignment = VerticalAlignment.Center,
                Tag = MatchesPickTag,
            };
            _matchesPicks.Add(chip);
            MatchesFilterBar.Children.Insert(_matchesPicks.Count, chip);
        }
        if (_matchesMap is { } map) Pick(Strings.Format("MatchesPickMap", LocalMatchView.PrettyMap(map)), "map", () => _matchesMap = null);
        if (_matchesCiv is { } civ) Pick(CivShown(_matchesModId, civ), "civ", () => _matchesCiv = null);
    }

    internal const string MatchesPickTag = "MatchesPick";

    // ---------------------------------------------------------------- a mod

    private bool MayOpenMod(string? modId) => LinksWork && _openModInLibrary != null && !string.IsNullOrWhiteSpace(modId) && ModRegistry.Find(modId!) != null;

    private void OpenModPage(string modId)
    {
        if (ModRegistry.Find(modId) is { } mod) GoToLibrary(mod);
    }

    /// <summary>A mod's page in the Library, and the page this was pressed on to come back to.</summary>
    private void GoToLibrary(ModProfile mod)
    {
        if (_openModInLibrary is not { } open) return;
        _trail.Leave(_libraryStop?.Invoke() ?? CapturePage());
        open(mod);
    }

    // ---------------------------------------------------------------- a place in the ranking

    /// <summary>The ranking with this player's row in view, lit for a second and a half. One who is not in
    /// what was read has the ranking alone.</summary>
    private void OpenPlaceOf(string? userId, bool team) => Jump(() =>
    {
        _rankingFriends = false;
        ShowRanking(team ? RankingMode.Team : RankingMode.Solo);
        WhenLaidOut(() =>
        {
            if (string.IsNullOrEmpty(userId) || RankingRowOf(userId!) is not { } row) return;
            row.BringIntoView();
            LightRow(row);
        });
    });

    /// <summary>The row, or the podium's card, of a player on the page.</summary>
    private Border? RankingRowOf(string userId)
        => RankingBody.Children.OfType<Border>().FirstOrDefault(b => b.Tag is LeaderboardRow r && r.UserId == userId)
           ?? RankingPodiumHost.Children.OfType<Border>().FirstOrDefault(b => b.DataContext is LeaderboardRow r && r.UserId == userId);

    internal const string LitRowTag = "LitRow";

    /// <summary>A light over a row that goes by itself. Over it and not in its colours: the row keeps its own.</summary>
    private static void LightRow(Border row)
    {
        if (row.Child is not Grid content) return;
        var light = new Border
        {
            Background = Solid("#3D2F7FE0"), BorderBrush = Solid("#995AA2F5"), BorderThickness = new Thickness(1), CornerRadius = row.CornerRadius,
            // Out to the edge of the row, which keeps its content away from it.
            Margin = new Thickness(-row.Padding.Left - 1, -row.Padding.Top - 1, -row.Padding.Right - 1, -row.Padding.Bottom - 1), IsHitTestVisible = false, Tag = LitRowTag,
        };
        Grid.SetColumnSpan(light, Math.Max(1, content.ColumnDefinitions.Count));
        Grid.SetRowSpan(light, Math.Max(1, content.RowDefinitions.Count));
        content.Children.Insert(0, light);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            content.Children.Remove(light);
        };
        timer.Start();
    }

    // ---------------------------------------------------------------- the pieces of a match's row

    /// <summary>
    /// What a match's row names, each leading to its place: the names, the flags, the tournament and the
    /// map. The row is built by a static method (the tests build it with no tab), so each piece carries what
    /// it is in its <c>Tag</c>, and this walks the row once.
    /// <para>A name has no tooltip: a cut line reveals itself on hover (RevealText), and one over a name
    /// would cover that. The underline under the pointer is the sign.</para>
    /// </summary>
    internal T LinkMatchRow<T>(CommunityMatch match, T row) where T : UIElement
    {
        if (!LinksWork) return row;
        // The server scores by the size of the match: a side of more than one is a team game.
        bool team = match.Participants.Count > 2;
        foreach (var line in LinesOf(row))
            foreach (var piece in InlineLinks.Pieces(line).ToList())
                switch (piece.Tag)
                {
                    case MatchParticipantLine p when piece is Run && MayOpenProfile(p.UserId):
                        InlineLinks.Wrap(line, piece, $"Match:{match.Id}:Player:{p.UserId}", ProfileTip(p.UserId, p.Name),
                            () => OpenProfileOf(p.UserId, p.Name, null, p.AvatarUrl), tip: false);
                        break;
                    case MatchParticipantLine { Civ: { } civ } p when piece is InlineUIContainer && MayOpenCiv(match.ModId, civ):
                        InlineLinks.Wrap(line, piece, $"Match:{match.Id}:Civ:{p.UserId}", Strings.Format("LinkCiv", CivShown(match.ModId, civ)),
                            () => _ = OpenCivCard(match.ModId, civ, team));
                        break;
                    case MatchTournamentRef cup when MayOpenTournament(cup.Id):
                        LinkTournament(line, piece, cup, match.Id);
                        break;
                    case MatchMap map when MayOpenMap(map.Name):
                        LinkMap(line, piece, map.Name, match.Id);
                        break;
                }
        return row;
    }

    private void LinkTournament(TextBlock line, Inline piece, MatchTournamentRef cup, string matchId)
    {
        InlineLinks.Wrap(line, piece, $"Match:{matchId}:Tournament", Strings.Get("LinkTournament"), () => _ = OpenTournamentPage(cup.Id, matchId));
        piece.Foreground = (Brush)Application.Current.FindResource("MpActionText");
    }

    private void LinkMap(TextBlock line, Inline piece, string map, string matchId)
        => InlineLinks.Wrap(line, piece, $"Match:{matchId}:Map", Strings.Format("LinkMap", LocalMatchView.PrettyMap(map)), () => OpenMatchesOf(map: map));

    private static IEnumerable<TextBlock> LinesOf(DependencyObject root)
    {
        if (root is TextBlock text)
        {
            yield return text;
            yield break;
        }
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var line in LinesOf(child))
                yield return line;
    }
}
