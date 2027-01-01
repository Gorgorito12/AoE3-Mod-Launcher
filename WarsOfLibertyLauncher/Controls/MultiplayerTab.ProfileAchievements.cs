using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The profile's Achievements (designs 140, 157 and 169, over 121a/121c): a chip for the general list and one
/// for every game, how many medals the player holds in the one being read and of which metals, and every medal
/// as a tile, by group, all of them or only the ones won or still to win.
///
/// <para>Everything is the SERVER's: which medals a game has, what each asks, who earned what. This
/// draws what arrives (<see cref="AchievementsView"/> decides how a tile reads) and reports new ones
/// to the window, which celebrates them (<see cref="AchievementsUnlocked"/>). A server without
/// achievements answers 404 and the section is simply not there.</para>
/// </summary>
public partial class MultiplayerTab
{
    private readonly AchievementsCache _achv = new();

    /// <summary>The list chosen in the chips, or the one of the notice that led here: a game, or
    /// <see cref="ProfileMedalsView.General"/>. Null = the one this player's medals open on.</summary>
    private string? _achvModPick;

    /// <summary>The list somebody's medals opened on. Settled once per opening of a profile: a medal won
    /// meanwhile does not change the page under whoever is reading it.</summary>
    private (string Who, string Game)? _achvOpening;

    /// <summary>The chips on screen, and the one chosen: the keyboard goes back to it after a rebuild.</summary>
    private Panel? _medalGames;
    private Button? _medalGameChosen;

    private MedalFilter _medalFilter;

    /// <summary>The sample medals the profile preview draws (--demo-elo=profile:achievements).</summary>
    private AchievementsResponse? _achvPreview;

    /// <summary>Who the cache was filled for: a different signed-in player starts it afresh.</summary>
    private string? _achvSessionUser;

    /// <summary>Whether this session has asked once for medals earned while the launcher was closed.</summary>
    private bool _achvUnseenChecked;

    /// <summary>"mod|id|tier" of the medals already handed to the window this session, so a push and
    /// a read bringing the same medal celebrate it once.</summary>
    private readonly HashSet<string> _achvCelebrated = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>New medals of the signed-in player, for the window to celebrate and put in the bell.</summary>
    public event Action<AchievementUnlockNotice>? AchievementsUnlocked;

    /// <summary>In a room or looking for a match: a medal's card would cover what the player is waiting for.</summary>
    public bool IsInRoomOrSearching => (_session?.IsInLobby ?? false) || IsQuickMatchSearching;

    /// <summary>Whether the section exists: the server has achievements, or the preview brings its own.</summary>
    private bool AchievementsShown => _renderingPreviewProfile ? _achvPreview != null : !_achv.Unsupported;

    /// <summary>The list the section reads: the one picked, or the one this player's medals open on. Empty
    /// while nothing is known of them. The general one is asked for only once the server has said that it has
    /// one: to an older server it is a game with nothing in it.</summary>
    private string AchvModId()
        => _achvModPick is { } pick && (!ProfileMedalsView.IsGeneral(pick) || SendsGeneral()) ? pick : OpeningMedalGame();

    /// <summary>Whether this server keeps the general list (design 169).</summary>
    private bool SendsGeneral() => AchvLast()?.Mods?.Any(m => ProfileMedalsView.IsGeneral(m.Mod)) == true;

    /// <summary>The active mod of the Library, whatever is picked in Decks.</summary>
    private string LibraryModId() => _getActiveProfile?.Invoke()?.Id ?? "";

    private static bool KnowsMod(string id) => ModRegistry.Find(id) != null;

    /// <summary>
    /// The list the medals of the player on the page open on (<see cref="ProfileMedalsView.OpeningGame"/>).
    /// Nobody's counts are here before the first answer, so that one is asked for with no list named.
    /// </summary>
    private string OpeningMedalGame()
    {
        if (_renderingPreviewProfile) return _achvPreview?.Mod ?? "";
        var library = LibraryModId();
        if (ProfileViewerId is not { } who) return library;
        if (_achvOpening is { } settled && settled.Who == who) return settled.Game;
        if (_achv.Last(who) is not { } last) return "";
        if (last.IsHidden) return last.Mod;
        var game = ProfileMedalsView.OpeningGame(ProfileMedalsView.Games(last.Mods, KnowsMod), library);
        // With no connection and that game never read, what there is beats a page that waits for ever.
        if (ConnectivityState.IsOffline && _achv.Peek(who, game) == null) return last.Mod;
        _achvOpening = (who, game);
        return game;
    }

    /// <summary>The last answer about the player on the page, whichever list it was for.</summary>
    private AchievementsResponse? AchvLast()
    {
        if (_renderingPreviewProfile) return _achvPreview;
        ForgetAchievementsOfAnotherSession();
        return ProfileViewerId is { } who ? _achv.Last(who) : null;
    }

    /// <summary>What an older server's page puts behind the name: the medals the profile opened on. Looking
    /// at another game must not change the picture.</summary>
    private AchievementsResponse? AchvForCover()
    {
        if (_renderingPreviewProfile) return _achvPreview;
        ForgetAchievementsOfAnotherSession();
        return ProfileViewerId is { } who && OpeningMedalGame() is { Length: > 0 } game ? _achv.Peek(who, game) : null;
    }

    /// <summary>
    /// What the profile being drawn has for its list, asking the server when a read is due. Null
    /// while nothing has arrived.
    /// </summary>
    private AchievementsResponse? AchvForProfile(bool fetch) => AchvForProfile(AchvModId(), fetch);

    private AchievementsResponse? AchvForProfile(string mod, bool fetch)
    {
        if (_renderingPreviewProfile)
            return _achvPreview == null ? null : AchievementsDemoData.Of(_achvPreview, mod);
        ForgetAchievementsOfAnotherSession();
        var subject = ProfileViewerId;
        if (subject == null || _achv.Unsupported) return null;
        var entry = _achv.Get(subject, mod);
        bool minimized = _profileWindow?.WindowState == WindowState.Minimized;
        if (fetch && !minimized && _session != null && !ConnectivityState.IsOffline
            && _achv.NeedsFetch(entry, DateTime.UtcNow))
        {
            _ = LoadAchievementsAsync(subject, mod, self: !_renderingOtherProfile);
        }
        return entry.Response;
    }

    private AchievementsCache.Entry? AchvEntryForProfile()
    {
        return ProfileViewerId is { } subject ? _achv.Get(subject, AchvModId()) : null;
    }

    private void ForgetAchievementsOfAnotherSession()
    {
        var me = _session?.CurrentUser?.Id;
        if (string.Equals(me, _achvSessionUser, StringComparison.Ordinal)) return;
        _achvSessionUser = me;
        _achv.Clear();
        _achvCelebrated.Clear();
        _achvUnseenChecked = false;
    }

    /// <param name="modId">Empty for the first read about a player (<see cref="AchievementsCache"/>).</param>
    private async Task LoadAchievementsAsync(string userId, string modId, bool self)
    {
        var session = _session;
        if (session == null) return;
        var entry = _achv.Get(userId, modId);
        entry.Loading = true;
        entry.Stale = false;
        entry.AskedUtc = DateTime.UtcNow;
        try
        {
            var r = await session.Api.GetAchievementsAsync(userId, modId);
            _achv.Arrived(userId, modId, r);
            if (self) CelebrateUnseen(r);
        }
        catch (LobbyApiException ex) when (ex.Status == 404)
        {
            // No achievements on this server: the section goes, for the session.
            _achv.Unsupported = true;
            DiagnosticLog.Write("Achievements: the server has none (404); the profile section is hidden.");
        }
        catch (Exception ex)
        {
            entry.Failed = true;
            DiagnosticLog.Write($"Achievements of {userId}{(modId.Length > 0 ? " in " + modId : "")} not read: {ex.Message}");
        }
        finally
        {
            entry.Loading = false;
        }
        if (self) TellLibraryBoxes();

        if (_profileWindow != null || ProfileBodyOverride != null) RenderProfileTab();
    }

    /// <summary>
    /// Once a session, signed in: ask the server whether medals were earned while this launcher was
    /// closed (they come back as "unseen"). The push covers everything earned while it is open.
    /// </summary>
    private void MaybeCheckUnseenAchievements()
    {
        if (_achvUnseenChecked || _session?.Status != MultiplayerSession.SessionStatus.SignedIn) return;
        ForgetAchievementsOfAnotherSession();
        var me = _session.CurrentUser?.Id;
        if (me == null || _achv.Unsupported || ConnectivityState.IsOffline) return;
        _achvUnseenChecked = true;
        _ = LoadAchievementsAsync(me, "", self: true);
    }

    /// <summary>The medals the server says this launcher has not celebrated yet, every game.</summary>
    private void CelebrateUnseen(AchievementsResponse r)
    {
        if (r.Unseen is not { Count: > 0 } unseen) return;
        foreach (var group in unseen.GroupBy(m => (m.Mod ?? r.Mod).ToLowerInvariant()))
        {
            var count = r.Mods?.FirstOrDefault(m => string.Equals(m.Mod, group.Key, StringComparison.OrdinalIgnoreCase));
            int earned = count?.Earned ?? (string.Equals(group.Key, r.Mod, StringComparison.OrdinalIgnoreCase) ? r.Earned ?? 0 : 0);
            int total = count?.Total ?? r.Total;
            Celebrate(group.Key, group.ToList(), earned, total);
        }
    }

    /// <summary>
    /// The server's push: medals earned just now. Every game of the player is read again, and the
    /// window celebrates them.
    /// </summary>
    private void HandleAchievementUnlockedFrame(JsonElement json)
    {
        try
        {
            var frame = json.Deserialize<AchievementUnlockedFrame>();
            if (frame == null || frame.Items.Count == 0) return;
            if (_session?.CurrentUser?.Id is { } me)
            {
                _achv.MarkStale(me);
                _achv.Earned(me, frame.Mod, frame.Earned, frame.Total, frame.Items.Max(m => m.EarnedAt));
                TellLibraryBoxes();
            }
            Celebrate(frame.Mod, frame.Items, frame.Earned, frame.Total);
            if (_profileWindow != null && _profileOther == null && !_eloPreview) RenderProfileTab();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Achievements: push not read: {ex.Message}");
        }
    }

    /// <summary>Hand new medals to the window once, and tell the server they were shown.</summary>
    private void Celebrate(string modId, IReadOnlyList<MedalRef> medals, int earned, int total)
    {
        var fresh = medals.Where(m => _achvCelebrated.Add($"{modId}|{m.Id}|{m.Tier}")).ToList();
        if (fresh.Count == 0) return;
        DiagnosticLog.Write($"Achievements: {fresh.Count} new in {modId} ({string.Join(", ", fresh.Select(m => m.Tier > 0 ? $"{m.Id}#{m.Tier}" : m.Id))}).");
        try { AchievementsUnlocked?.Invoke(new AchievementUnlockNotice(modId, fresh, earned, total, _session?.CurrentUser?.Id ?? "")); }
        catch (Exception ex) { DiagnosticLog.Write($"Achievements: celebration failed: {ex.Message}"); }

        var session = _session;
        if (session == null) return;
        var seen = fresh.Select(m => new AchievementSeenItem { Mod = modId, Id = m.Id, Tier = m.Tier }).ToList();
        _ = Task.Run(async () =>
        {
            try { await session.Api.MarkAchievementsSeenAsync(seen); }
            catch (Exception ex) { DiagnosticLog.Write($"Achievements: not marked seen: {ex.Message}"); }
        });
    }

    /// <summary>The player's own profile on its medals, of this list when one is named (the bell, the
    /// Library).</summary>
    public void ShowAchievements(string? modId)
    {
        var game = string.IsNullOrWhiteSpace(modId) ? null : modId;
        if (_profileOther != null)
        {
            OpenProfileOf(_session?.CurrentUser?.Id, null, medalsOf: game, section: ProfileSection.Achievements);
            return;
        }
        if (_profileWindow != null || ProfileBodyOverride != null)
        {
            _achvModPick = game ?? _achvModPick;
            OpenProfileSection(ProfileSection.Achievements);
            _profileWindow?.Activate();
            return;
        }
        _profileSection = ProfileSection.Achievements;
        OpenProfileWindowCore(medalsOf: game);
    }

    // ---------------------------------------------------------------- the card

    /// <summary>"24/67" on the summary's card: of the list the section reads.</summary>
    private string AchvRailCount()
    {
        var r = AchvForProfile(fetch: false);
        return r == null || r.IsHidden ? "" : $"{r.Earned ?? 0}/{r.Total}";
    }

    /// <summary>
    /// The lists of the player on the page. Who has no game yet, and a server that sends no counts by game,
    /// leave the Library's, with what its own answer says.
    /// </summary>
    private IReadOnlyList<MedalGame> MedalGames()
    {
        var games = ProfileMedalsView.Games(AchvLast()?.Mods, KnowsMod);
        return games.Any(g => !ProfileMedalsView.IsGeneral(g.Mod)) || LibrarysMedals() is not { } one ? games : games.Append(one).ToList();
    }

    private MedalGame? LibrarysMedals()
    {
        var library = _renderingPreviewProfile ? _achvPreview?.Mod ?? "" : LibraryModId();
        return KnowsMod(library) ? MedalGameOf(library) : null;
    }

    /// <summary>One game with what its own answer says, or nothing won while there is none.</summary>
    private MedalGame MedalGameOf(string mod)
    {
        var r = _renderingPreviewProfile
            ? _achvPreview == null ? null : AchievementsDemoData.Of(_achvPreview, mod)
            : ProfileViewerId is { } who ? _achv.Peek(who, mod) : null;
        return new MedalGame(mod, r?.Earned ?? 0, r?.Total ?? 0);
    }

    /// <summary>"37" beside the tab's name: every medal of every list, so it is the same whichever one is
    /// being read. Nothing at zero.</summary>
    private string AchvTabCount()
        => ProfileMedalsView.Held(MedalGames()) is > 0 and var n ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";

    // ---------------------------------------------------------------- the section

    /// <summary>The Achievements section: the lists, the head card, then every group of the one being read.
    /// The lists stay while another one loads or fails: only what is under them changes.</summary>
    private void RenderProfileAchievements(Panel body)
    {
        var r = AchvForProfile(fetch: true);
        if (r?.IsHidden != true && AchvLast() is { IsHidden: false })
        {
            // Somebody with no game yet: how many the Library's has is not in the counts, only in its own answer.
            if (SendsGeneral() && MedalGames() is [_, { Total: 0 } bare]) AchvForProfile(bare.Mod, fetch: true);
            body.Children.Add(BuildMedalGames(AchvModId()));
        }
        if (r == null)
        {
            var entry = _renderingPreviewProfile ? null : AchvEntryForProfile();
            // With no connection nothing is on its way: a page that says "loading" would say it for ever.
            if (entry != null && (entry.Failed || !entry.Loading && ConnectivityState.IsOffline))
            {
                var stack = new StackPanel();
                stack.Children.Add(ProfileNote(Strings.Get("AchvFailed")));
                var retry = new Button
                {
                    Content = Strings.Get("AchvRetry"),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 10, 0, 0),
                    Padding = new Thickness(12, 4, 12, 4),
                };
                retry.SetResourceReference(FrameworkElement.StyleProperty, "RmRowButton");
                retry.Click += (_, _) =>
                {
                    entry.Failed = false;
                    entry.AskedUtc = DateTime.MinValue;
                    RenderProfileTab();
                };
                stack.Children.Add(retry);
                body.Children.Add(ProfileGlass(stack, new Thickness(18, 16, 18, 16)));
            }
            else body.Children.Add(ProfileGlass(ProfileNote(Strings.Get("AchvLoading")), new Thickness(18, 16, 18, 16)));
            return;
        }

        if (r.IsHidden)
        {
            body.Children.Add(ProfileGlass(ProfileNote(Strings.Get("AchvPrivateThem")), new Thickness(18, 16, 18, 16)));
            return;
        }

        body.Children.Add(BuildAchvHead(r));
        int columns = ProfileLayout.MedalColumns(ProfileContentWidth, TextScale.CurrentFactor);
        // What each war's link says belongs to this pass (whose profile it is), so it is settled here even
        // for the groups drawn later.
        var groups = (r.Groups ?? new List<AchievementGroup>())
            .Select(g => (Group: g, Items: ProfileMedalsView.Keep(g, _medalFilter)))
            .Where(g => g.Items.Count > 0)
            .Select(g => (g.Group, g.Items, Links: g.Items.Select(i => BuildCoverLink(i.Id)).ToList()))
            .ToList();
        _medalPage = MedalPageOf(r.Mod, groups.SelectMany(g => g.Items.Select(i => (i, g.Group))).ToList());
        // Whose page it is belongs to this pass too: a group drawn later would read it of the next one.
        bool marked = !_renderingOtherProfile;
        var look = (List: r.Mod, Columns: columns, Marked: marked);
        int now = ProfileMedalsView.DrawnAtOnce(groups.Select(g => g.Items.Count).ToList(), columns,
            fromTheTop: ProfileBodyOverride == null && _profileWindow is { IsVisible: true } w && w.ProfileScroll.VerticalOffset < 1);
        foreach (var g in groups.Take(now)) body.Children.Add(BuildAchvGroup(g.Group, g.Items, g.Links, look));
        if (now < groups.Count) DrawNext(now);

        // Drawing 68 medals took 0.4 s with nothing on screen: the ones in view first, the rest one group
        // at a time behind them. A page already replaced stops.
        void DrawNext(int index) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            if (body.Parent == null) return;
            var g = groups[index];
            body.Children.Add(BuildAchvGroup(g.Group, g.Items, g.Links, look));
            if (index + 1 < groups.Count) DrawNext(index + 1);
        }));

        if (groups.Count == 0)
        {
            var none = StatsProse(Strings.Get(_medalFilter == MedalFilter.ToWin ? "AchvFilterNoneLeft" : "AchvFilterNoneWon"), "StatsBodySize");
            none.Margin = new Thickness(2, 16, 0, 0);
            body.Children.Add(none);
        }
    }

    /// <summary>The count in a ring, "24 of 67 general medals" or "10 of 39 medals in Wars of Liberty", which
    /// matches add to them, how many of each metal, and which of them to look at.</summary>
    private FrameworkElement BuildAchvHead(AchievementsResponse r)
    {
        var head = new Grid();
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        head.Children.Add(BuildAchvRing(r));

        var words = new StackPanel { Margin = new Thickness(18, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        bool general = ProfileMedalsView.IsGeneral(r.Mod);
        var title = ProfileCardTitle(general
            ? Strings.Format("AchvInGeneral", r.Earned ?? 0, r.Total)
            : Strings.Format("AchvInGame", r.Earned ?? 0, r.Total, AchievementsView.ListName(r.Mod)));
        title.TextWrapping = TextWrapping.Wrap;
        words.Children.Add(title);
        // An older server has one list per game and nothing to tell apart.
        if (SendsGeneral())
        {
            var counts = StatsProse(Strings.Get(!general ? "AchvModNote" : _renderingOtherProfile ? "AchvGeneralNoteThem" : "AchvGeneralNote"), "StatsNoteSize");
            counts.Margin = new Thickness(0, 6, 0, 0);
            counts.Tag = "AchvHead:Counts";
            words.Children.Add(counts);
        }
        var legend = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (metal, name, won, total) in ProfileMedalsView.Metals(r))
        {
            var entry = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 0) };
            entry.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Medal.Hex(Medal.MetalOf(metal).Main)), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            entry.Children.Add(StatsText(name, "StatsProseSize", "StatsSoft", FontWeights.Normal));
            var count = StatsMono($"{won}/{total}", "StatsNoteSize", "StatsFigure", FontWeights.SemiBold);
            count.Margin = new Thickness(8, 0, 0, 0);
            entry.Children.Add(count);
            legend.Children.Add(entry);
        }
        words.Children.Add(legend);
        head.Children.Add(WithColumn(words, 1));

        var filter = ProfileSwitch("Medals", new[] { (MedalFilter.All, "AchvFilterAll"), (MedalFilter.Won, "AchvFilterWon"), (MedalFilter.ToWin, "AchvFilterToWin") }
            .Select(f => (Strings.Get(f.Item2), _medalFilter == f.Item1, (Action)(() =>
            {
                _medalFilter = f.Item1;
                RenderProfileTab();
            }))));
        if (ShapeOfProfile().OneColumn)
        {
            filter.HorizontalAlignment = HorizontalAlignment.Left;
            filter.Margin = new Thickness(0, 14, 0, 0);
            Grid.SetRow(filter, 1);
            Grid.SetColumnSpan(filter, 3);
            head.Children.Add(filter);
        }
        else head.Children.Add(WithColumn(filter, 2));

        if (!_renderingOtherProfile)
        {
            head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var notice = BuildMedalNotice(r);
            notice.Margin = new Thickness(0, 16, 0, 0);
            Grid.SetRow(notice, 2);
            Grid.SetColumnSpan(notice, 3);
            head.Children.Add(notice);
        }

        var card = ProfileGlass(head, new Thickness(18, 14, 18, 14));
        card.Tag = "AchvHead";
        return card;
    }

    /// <summary>The ring with the count: gold up to the share held.</summary>
    private static FrameworkElement BuildAchvRing(AchievementsResponse r)
    {
        double size = Math.Round(58 * Math.Max(1, TextScale.CurrentFactor)), rad = size / 2 - 3.5;
        var grid = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0x29, 255, 255, 255)), StrokeThickness = 7 });
        double share = AchievementsView.TotalFraction(r);
        var gold = new SolidColorBrush(Medal.Hex("#F3D995"));
        if (share >= 0.999) grid.Children.Add(new Ellipse { Stroke = gold, StrokeThickness = 7 });
        else if (share > 0)
        {
            double angle = share * 2 * Math.PI, half = size / 2;
            var figure = new PathFigure { StartPoint = new Point(half, half - rad) };
            figure.Segments.Add(new ArcSegment(new Point(half + rad * Math.Sin(angle), half - rad * Math.Cos(angle)),
                new Size(rad, rad), 0, share > 0.5, SweepDirection.Clockwise, true));
            grid.Children.Add(new Path { Data = new PathGeometry { Figures = { figure } }, Stroke = gold, StrokeThickness = 7 });
        }
        var held = StatsMono((r.Earned ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture), "ProfileCellFigureSize", "ProfileGold", FontWeights.Bold);
        held.HorizontalAlignment = HorizontalAlignment.Center;
        grid.Children.Add(held);
        return grid;
    }

    // ---------------------------------------------------------------- the lists (designs 157 and 169)

    /// <summary>A chip for the general list and for each game, with its icon, its count and a bar, and one more
    /// that opens the rest. They go down to another line where they do not fit.</summary>
    private Panel BuildMedalGames(string reading)
    {
        var (shown, left) = ProfileMedalsView.Chips(MedalGames(), KnowsMod(reading) ? MedalGameOf(reading) : null, ShapeOfProfile().OneColumn);
        var row = new WrapPanel { Margin = new Thickness(0, 0, -8, 4), Tag = "MedalGames" };
        _medalGames = row;
        _medalGameChosen = null;
        foreach (var game in shown)
        {
            var chip = BuildMedalGame(game, on: game.Is(reading));
            if (game.Is(reading)) _medalGameChosen = chip;
            row.Children.Add(ProfileMedalsView.IsGeneral(game.Mod) ? WithRuleAfter(chip) : chip);
        }

        // The rest: the ones with medals that did not fit, then every other game of this launcher.
        var rest = left.Concat(StatsModOptions().Where(p => !shown.Concat(left).Any(g => g.Is(p.Id))).Select(p => new MedalGame(p.Id, 0, 0))).ToList();
        if (rest.Count > 0) row.Children.Add(BuildMedalGamesRest(rest, left.Count));
        return row;
    }

    /// <summary>The general list is not one more game: a line parts it from them. The two are one piece, so
    /// the line never starts a row by itself.</summary>
    private static FrameworkElement WithRuleAfter(FrameworkElement chip)
    {
        var rule = new Border
        {
            Width = 1,
            Height = Math.Round(30 * Math.Max(1, TextScale.CurrentFactor)),
            Margin = new Thickness(4, 0, 12, 8),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(0x29, 255, 255, 255)),
            Tag = "MedalGamesRule",
        };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { chip, rule } };
    }

    private static ImageBrush? _launchersIcon;

    /// <summary>The icon of a list: its mod's, or the launcher's for the general one.</summary>
    private Brush? MedalListIcon(string list)
        => ProfileMedalsView.IsGeneral(list) ? _launchersIcon ??= LoadLaunchersIcon() : ResolveRoomModIcon(ModRegistry.Find(list));

    private static ImageBrush LoadLaunchersIcon()
    {
        var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit();
        image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 64;
        image.UriSource = new Uri("pack://application:,,,/Aoe3ModLauncher;component/AppIcon.png");
        image.EndInit();
        var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        return brush;
    }

    private void ReadMedalsOf(string mod)
    {
        _achvModPick = mod;
        RenderProfileTab();
    }

    private static string MedalGameNote(MedalGame game)
        => game.Earned == 0 ? Strings.Get("AchvGameNone") : Strings.Format("AchvGameCount", game.Earned, game.Total);

    private Button BuildMedalGame(MedalGame game, bool on)
    {
        string name = AchievementsView.ListName(game.Mod);
        double scale = Math.Max(1, TextScale.CurrentFactor);
        var icon = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(Border.BackgroundProperty, "ProfileGameIconBg");
        icon.Child = new Border { CornerRadius = new CornerRadius(7), Background = MedalListIcon(game.Mod) };

        var title = StatsText(name, "StatsBodySize", "StatsFigure", FontWeights.SemiBold);
        if (on) title.Foreground = Brushes.White;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        // Its own two digits are all a game with no answer yet can say.
        var count = StatsMono(game.Total > 0 ? $"{game.Earned}/{game.Total}" : $"{game.Earned}", "StatsNoteSize",
            game.Earned > 0 ? "ProfileGold" : "StatsNote", FontWeights.SemiBold);
        var bar = MedalBar(game.Total > 0 ? (double)game.Earned / game.Total : 0, 4);
        bar.Width = 56;
        bar.Margin = new Thickness(8, 0, 0, 0);
        var words = new StackPanel
        {
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { count, bar } } },
        };

        // The words take what the icon leaves, so a name longer than the window ends in "…".
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(icon);
        line.Children.Add(WithColumn(words, 1));

        var chip = StatsSoftButton("ProfileAchievements:Game:" + game.Mod,
            $"{name}, {MedalGameNote(game)}" + (on ? ", " + Strings.Get("AchvGameShown") : ""), line, 11);
        chip.Height = Math.Round(52 * scale);
        chip.Padding = new Thickness(9, 0, 14, 0);
        chip.Margin = new Thickness(0, 0, 8, 8);
        chip.BorderThickness = new Thickness(1);
        chip.Tag = on ? "MedalGame:on" : "MedalGame";
        chip.SetResourceReference(BackgroundProperty, on ? "ProfileGameOnFill" : "ProfileGameFill");
        chip.SetResourceReference(BorderBrushProperty, on ? "ProfileGameOnRim" : "ProfileGameRim");
        chip.SetResourceReference(FocusVisualStyleProperty, "ProfileGameFocusRing");
        if (!on) chip.Click += (_, _) => ReadMedalsOf(game.Mod);
        return chip;
    }

    /// <summary>"Other games", or "3 more" when some of the player's own did not fit.</summary>
    private Button BuildMedalGamesRest(IReadOnlyList<MedalGame> rest, int didNotFit)
    {
        string words = didNotFit > 0 ? Strings.Format("AchvMoreGames", didNotFit) : Strings.Get("AchvOtherGames");
        var chevron = new Path { Data = Geometry.Parse("M0,0 L4,4 L8,0"), StrokeThickness = 1.6, Width = 8, Height = 5, Margin = new Thickness(9, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        chevron.SetResourceReference(Shape.StrokeProperty, "StatsProse");
        var line = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(14, 0, 14, 0),
            Children = { StatsText(words, "StatsBodySize", "StatsSoft", FontWeights.SemiBold), chevron },
        };
        var rim = new Rectangle { RadiusX = 11, RadiusY = 11, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 } };
        rim.SetResourceReference(Shape.StrokeProperty, "ProfileGameMoreRim");

        var chip = StatsSoftButton("ProfileAchievements:Games", words, new Grid { Children = { rim, line } }, 11);
        chip.Height = Math.Round(52 * Math.Max(1, TextScale.CurrentFactor));
        chip.Margin = new Thickness(0, 0, 8, 8);
        chip.VerticalContentAlignment = VerticalAlignment.Stretch;
        chip.ToolTip = TooltipHelper.Wrap(Strings.Get("AchvChooseGame"));
        chip.SetResourceReference(FocusVisualStyleProperty, "ProfileGameFocusRing");
        chip.Click += (_, _) =>
        {
            var games = rest.Select(g => (Game: g, Mod: ModRegistry.Find(g.Mod))).Where(x => x.Mod != null).ToList();
            var popup = ModSearchPopup.Build(chip, games.Select(x => x.Mod!).ToList(), _ => true, null,
                p => ResolveRoomModIcon(p),
                p => ModTheme.AccentOf(p.AccentColor, _config?.UseModColor ?? true),
                picked => ReadMedalsOf(picked.Id),
                noteOf: p => MedalGameNote(games.First(x => ReferenceEquals(x.Mod, p)).Game));
            const double width = 300;
            if (popup.Child is Border { Child: FrameworkElement body } card)
                body.Width = width - card.Padding.Left - card.Padding.Right - 2;
            // It ends where the chip does, and never starts before the page.
            double before = VisualTreeHelper.GetParent(chip) is UIElement row ? chip.TranslatePoint(new Point(), row).X : 0;
            popup.HorizontalOffset = Math.Max(chip.ActualWidth - width, -before);
            ChromePopups.Track(popup, chip);
            popup.IsOpen = true;
        };
        return chip;
    }

    /// <summary>One group: its heading with the colour and the count, then its tiles.</summary>
    private FrameworkElement BuildAchvGroup(AchievementGroup group, IReadOnlyList<AchievementItem> items, IReadOnlyList<FrameworkElement?> links,
        (string List, int Columns, bool Marked) look)
    {
        var enamel = Medal.Enamels[Math.Clamp(group.Enamel, 0, Medal.Enamels.Length - 1)];
        var block = new StackPanel { Margin = new Thickness(0, 18, 0, 0), Tag = "AchvGroup:" + group.Id };

        var head = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        head.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Medal.Hex(enamel[0])), VerticalAlignment = VerticalAlignment.Center });
        var title = StatsText(AchievementsView.GroupTitle(group), "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        title.Margin = new Thickness(10, 0, 0, 0);
        head.Children.Add(WithColumn(title, 1));
        var count = StatsMono(AchievementsView.GroupCount(group), "StatsNoteSize", "StatsNote", FontWeights.SemiBold);
        count.Margin = new Thickness(10, 0, 0, 0);
        head.Children.Add(WithColumn(count, 2));
        var rule = new Border { Height = 1, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        rule.SetResourceReference(Border.BackgroundProperty, "StatsHeadRule");
        head.Children.Add(WithColumn(rule, 3));
        block.Children.Add(head);

        var tiles = new UniformGrid { Columns = look.Columns, Margin = new Thickness(-5, 0, -5, 0) };
        for (int i = 0; i < items.Count; i++)
        {
            string id = items[i].Id;
            var tile = BuildAchvTile(AchievementsView.Tile(items[i], group.Enamel, look.List), links[i], look.Marked, () => OpenMedal(id));
            if (tile is PressTile pressed) _medalTiles[id] = pressed;
            tiles.Children.Add(tile);
        }
        block.Children.Add(tiles);
        return block;
    }

    /// <summary>How much of a war's tile its painting takes, from the top.</summary>
    private const double SceneHeight = 118;

    /// <summary>One medal as a tile (design 121a, and 125d for a war with a painting): the medal, its
    /// name, its line, and the pill at its foot.</summary>
    /// <param name="cover">"Use as cover", under a war already won.</param>
    /// <param name="marked">Whether its corner says if the match has to be recorded (design 169). Only on the
    /// player's own page, where the notice above says what the two marks are.</param>
    /// <param name="open">Shows it in big. The whole tile is pressed.</param>
    internal static FrameworkElement BuildAchvTile(MedalTile t, FrameworkElement? cover = null, bool marked = false, Action? open = null)
    {
        bool earned = t.State == MedalTileState.Earned;
        var enamel = RankMedals.EnamelOf(t.Id) ?? Medal.Enamels[Math.Clamp(t.Enamel, 0, Medal.Enamels.Length - 1)];
        var c0 = Medal.Hex(enamel[0]);
        var c1 = Medal.Hex(enamel[1]);

        // A war's painting is also the scene behind its medal, fading into the tile (125d).
        var art = AchievementArt.Of(t.Id);
        var scene = art == null ? null : AchievementPictures.Scene(t.Id, earned, 300);
        var ground = Medal.Hex(earned ? "#17294A" : "#121F33");

        var dock = new DockPanel { LastChildFill = false, Margin = new Thickness(11, scene != null ? 17 : 9, 11, 12) };

        var top = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var medal = Medal.Build(new Medal.Look(t.Icon, t.Enamel, earned, t.Metal, t.Age,
            t.State == MedalTileState.Progress ? t.Progress : -1, t.Id), 64);
        medal.HorizontalAlignment = HorizontalAlignment.Center;
        top.Children.Add(medal);

        var name = new TextBlock
        {
            Text = t.Name,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = new SolidColorBrush(Medal.Hex(earned ? "#F0F5FB" : "#C3D2E5")),
        };
        name.SetResourceReference(TextBlock.FontSizeProperty, "StatsRowNameSize");
        top.Children.Add(name);

        if (t.Pips.Count > 0)
        {
            var pips = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var age in t.Pips)
            {
                pips.Children.Add(new Ellipse
                {
                    Width = 8,
                    Height = 8,
                    Margin = new Thickness(pips.Children.Count == 0 ? 0 : 4, 0, 0, 0),
                    Fill = age is { } a
                        ? new SolidColorBrush(Medal.Hex(RankAgeColors.Of(a).Light))
                        : new SolidColorBrush(Color.FromArgb(0x29, 255, 255, 255)),
                });
            }
            top.Children.Add(pips);
        }

        var line = new TextBlock
        {
            Text = t.Line,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 5, 0, 0),
            MinHeight = 32,
            Foreground = new SolidColorBrush(Medal.Hex(earned ? "#C3D2E5" : "#A8BCD2")),
        };
        line.SetResourceReference(TextBlock.FontSizeProperty, "StatsLabelSize");
        line.MaxHeight = 3 * 16.5;
        top.Children.Add(line);
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);

        var footText = new TextBlock
        {
            Text = t.Foot,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Medal.Hex(earned ? "#F3D995" : t.State == MedalTileState.Progress ? "#CFE2F7" : "#8C9CB1")),
            VerticalAlignment = VerticalAlignment.Center,
        };
        footText.SetResourceReference(TextBlock.FontSizeProperty, "StatsLabelSize");
        if (t.State == MedalTileState.Progress) footText.FontFamily = new FontFamily("Consolas");
        var foot = new Border
        {
            Height = 22,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = new CornerRadius(11),
            Margin = new Thickness(0, 9, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = earned
                ? new SolidColorBrush(Color.FromArgb(0x24, 0xE6, 0xC0, 0x6A))
                : new SolidColorBrush(Color.FromArgb(0x0F, 255, 255, 255)),
            Child = footText,
        };
        if (cover != null)
        {
            cover.Margin = new Thickness(0, 7, 0, 0);
            DockPanel.SetDock(cover, Dock.Bottom);
            dock.Children.Add(cover);
        }
        DockPanel.SetDock(foot, Dock.Bottom);
        dock.Children.Add(foot);

        Brush background;
        if (scene != null) background = new SolidColorBrush(ground);
        else if (earned)
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0x3D, c1.R, c1.G, c1.B), 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0x0A, 255, 255, 255), 0.62));
            background = b;
        }
        else background = new SolidColorBrush(Color.FromArgb(0x06, 255, 255, 255));

        UIElement inside = dock;
        if (scene != null)
        {
            var layers = new Grid();
            layers.Children.Add(new ScenePicture(scene, art!.FocusX, art.FocusY, new CornerRadius(13))
            {
                Height = SceneHeight,
                VerticalAlignment = VerticalAlignment.Top,
            });
            var fade = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(77, 15, 28, 46), 0));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(31, 15, 28, 46), 0.3));
            fade.GradientStops.Add(new GradientStop(ground, 1));
            // One pixel past the picture, so no seam shows at its foot on a scaled screen.
            layers.Children.Add(new Border
            {
                Height = SceneHeight + 1,
                VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(13, 13, 0, 0),
                Background = fade,
                IsHitTestVisible = false,
            });
            layers.Children.Add(dock);
            inside = layers;
        }

        var note = MedalRecording.NoteKey(t.Id);
        var mark = marked ? RecordingMark.Build(note) : null;
        if (mark != null)
        {
            mark.HorizontalAlignment = HorizontalAlignment.Right;
            mark.VerticalAlignment = VerticalAlignment.Top;
            mark.Margin = new Thickness(0, 8, 8, 0);
            inside = new Grid { Children = { inside, mark } };
        }

        Border? wash = null;
        if (open != null)
        {
            // Over the tile's own line too.
            wash = new Border { Margin = new Thickness(-1), CornerRadius = new CornerRadius(14), Background = MedalInk("#14FFFFFF"), IsHitTestVisible = false };
            inside = new Grid { Children = { inside, wash } };
        }

        var tile = new Border
        {
            Child = inside,
            Margin = new Thickness(5),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Background = background,
            BorderBrush = earned
                ? new SolidColorBrush(Color.FromArgb((byte)(scene != null ? 0x8C : 0x66), c0.R, c0.G, c0.B))
                : new SolidColorBrush(Color.FromArgb(0x12, 255, 255, 255)),
            ToolTip = TooltipHelper.Wrap(string.Join("\n", new[]
            {
                t.Tooltip,
                note != null ? Strings.Get(note) : null,
                AchievementArt.CreditOf(t.Id) is { } credit ? Strings.Format("AchvPainting", credit) : null,
            }.Where(line => !string.IsNullOrEmpty(line)))),
            Tag = "AchvTile:" + t.Id,
        };
        string says = mark == null ? t.Name : $"{t.Name}. {Strings.Get(note!)}";
        System.Windows.Automation.AutomationProperties.SetName(tile, says);
        if (open == null) return tile;
        var press = new PressTile(tile, wash!, open);
        System.Windows.Automation.AutomationProperties.SetName(press, says);
        System.Windows.Automation.AutomationProperties.SetAutomationId(press, "Medal:" + t.Id);
        return press;
    }
}
