using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The RATING PREVIEW (design handoff 55): every screen of the rating system drawn by the real
/// code from <see cref="EloDemoData"/>, so it can be judged without a server and without the
/// dozens of rated matches each state needs.
///
/// <para>Reached the same two ways as the other previews: Settings → Developer (the door that
/// works with a launcher already open) and <c>--demo-elo=&lt;scene&gt;</c> (the door that makes a
/// screenshot scriptable). Like them it assigns fabricated data straight into the fields the
/// renderers read, and like them it lasts until the launcher restarts.</para>
///
/// <para><b>It saves nothing and asks the server for nothing.</b> It rides on the statistics
/// preview's <c>_demoStats</c>, which already stops every community fetch from replacing the
/// fixture and already excuses the sign-in gate. The profile is drawn from a sample SWAPPED in for
/// the length of one synchronous render, so the account chip, the room and the rank guide —
/// everything else that reads the cached standing — never see it.</para>
///
/// <para>It replaced the season preview when the seasons were removed (rating v3).</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The rating preview is up. Never reset, like its siblings.</summary>
    private bool _eloPreview;

    /// <summary>The 55c scene: the ranked tables empty, the placement rows still there.</summary>
    private bool _eloPreviewNobodyRanked;

    /// <summary>Design 93e: nobody has played a rated match at all, so the table is its empty state.</summary>
    private bool _eloPreviewEmptyLadder;

    /// <summary>The Players panel is showing sample players; live presence frames leave it alone
    /// until the launcher restarts.</summary>
    private bool _eloPreviewPlayers;

    /// <summary>The sample profile, once the profile scene has been opened.</summary>
    private EloProfileSample? _eloPreviewProfile;

    /// <summary>Set for the length of the one render that draws the sample profile.</summary>
    private bool _renderingPreviewProfile;

    /// <summary>The <c>Tag</c> of the preview's notice lines, so a test can find them.</summary>
    internal const string EloPreviewNoticeTag = "EloPreviewNotice";

    /// <summary>The <c>Tag</c> of the "sample data" chip on the ranking page.</summary>
    internal const string PreviewChipTag = "PreviewSampleChip";

    /// <summary>
    /// Opens one scene of the rating preview. <paramref name="scene"/> is a name from
    /// <see cref="EloDemoData.NameOf"/>; missing or unknown opens the ranking.
    /// </summary>
    public void ShowDemoElo(string? scene = null)
    {
        if (scene?.StartsWith("profile:", StringComparison.OrdinalIgnoreCase) == true)
        {
            ShowProfileVariant(scene["profile:".Length..]);
            return;
        }
        if (scene?.StartsWith("guide", StringComparison.OrdinalIgnoreCase) == true)
        {
            ShowPreviewGuide(scene.Length > "guide:".Length ? scene["guide:".Length..].ToLowerInvariant() : "");
            return;
        }
        // Design 93's blocks by their own names: 93a and 93b are the ranking (at two window
        // sizes), 93c the Teams table, 93d nobody ranked yet, 93e nobody at all, 93f Highlights.
        var block = (scene ?? "").Trim().ToLowerInvariant();
        var picked = block switch
        {
            "93a" or "93b" or "93c" or "93e" or "93g" => EloPreviewScene.Ranking,
            "93d" => EloPreviewScene.Placement,
            "93f" or "160a" or "160b" or "160c" or "160d" or "160e" => EloPreviewScene.RankingHighlights,
            _ => EloDemoData.SceneByName(scene),
        };
        // Only a block names its mode. The plain scenes keep whichever view is open, which is
        // what a redraw of the preview relies on.
        if (block is "93a" or "93b" or "93c" or "93d" or "93e" or "93g")
            _rankingMode = block == "93c" ? RankingMode.Team : RankingMode.Solo;
        if (block.Length == 4 && block.StartsWith("160", StringComparison.Ordinal)) _previewMonths = block[3];
        // 93g: the viewer off the table for inactivity (2026-11-18).
        _previewOffTable = block == "93g";

        _eloPreview = true;
        _eloPreviewNobodyRanked = picked == EloPreviewScene.Placement;
        _eloPreviewEmptyLadder = block == "93e";
        _demoStats = true;
        ApplyDemoStats();

        DiagnosticLog.Write(
            $"Rating: showing the PREVIEW ({EloDemoData.NameOf(picked)}) — nothing here came from a server.");

        switch (picked)
        {
            case EloPreviewScene.Profile:
            case EloPreviewScene.Refund:
                ShowPreviewProfile(refund: picked == EloPreviewScene.Refund);
                break;
            case EloPreviewScene.Achievements:
                ShowProfileVariant("achievements");
                break;
            case EloPreviewScene.Room1v1:
                ShowSampleRoom(EloDemoData.Room1v1());
                break;
            case EloPreviewScene.RoomTeams:
                ShowSampleRoom(EloDemoData.RoomTeams());
                break;
            case EloPreviewScene.Countdown:
                ShowPreviewCountdown();
                break;
            case EloPreviewScene.Result:
                ShowPreviewResult();
                break;
            case EloPreviewScene.History:
                ShowPreviewProfile(refund: false, history: true);
                break;
            case EloPreviewScene.Highlights:
                ShowPreviewRooms();
                break;
            case EloPreviewScene.RankingHighlights:
                _rankingMode = RankingMode.Highlights;
                if (_previewMonths is { } months) PreviewHighlightMonths(months);
                _previewMonths = null;
                ShowPreviewRanking();
                break;
            case EloPreviewScene.RankingMatches:
                _rankingMode = RankingMode.Matches;
                ShowPreviewRanking();
                break;
            default:
                ShowPreviewRanking();
                break;
        }
    }

    /// <summary>Design 95's other states, for <c>--demo-elo=profile:&lt;state&gt;</c>.</summary>
    private void ShowProfileVariant(string state)
    {
        _eloPreview = true;
        _demoStats = true;
        ApplyDemoStats();
        // "medal-<id>", "painting-<id>" and "flight-<id>": one of the general list, or of Wars of Liberty.
        (string What, string Id)? medal = state.Split('-', 2) is ["medal" or "painting" or "flight", var one] ? (state.Split('-', 2)[0], one) : null;
        if (medal != null) state = "achievements-general";
        _previewHistoryState = state is "history-loading" or "history-error" ? state : null;
        _previewRatingState = state is "loading" or "error" ? state : null;
        if (_previewHistoryState != null) _profileSection = ProfileSection.History;
        // --demo-elo=profile:decks opens straight on the decks (2026-11-10).
        if (state == "decks") _profileSection = ProfileSection.Decks;
        // Design 121a and 121c: the medals of Wars of Liberty, or of The Asian Dynasties; "-more" is
        // Wars of Liberty with the medals added after the design (2026-11-26).
        // Design 169: "-general" is the list of every mod, "-many" a player of seven games, "-none" one without
        // a medal.
        if (state is "achievements" or "achievements-tad" or "achievements-more" or "achievements-general" or "achievements-many" or "achievements-none")
        {
            _profileSection = ProfileSection.Achievements;
            _achvPreview = state switch
            {
                "achievements-tad" => AchievementsDemoData.Tad(),
                "achievements-more" => AchievementsDemoData.WolExtended(),
                "achievements-general" => AchievementsDemoData.General(),
                "achievements-many" => AchievementsDemoData.ManyGames(),
                "achievements-none" => AchievementsDemoData.NoMedals(),
                _ => AchievementsDemoData.Wol(),
            };
        }
        ShowDemoEloProfile(state switch
        {
            "nogames" => EloDemoData.ProfileNoGames(),
            "placing" => EloDemoData.ProfilePlacing(),
            "inactive" => EloDemoData.ProfileLimits(),
            _ => EloDemoData.Profile(),
        });
        if (medal != null) WhenLaidOut(() => PreviewMedal(medal.Value.Id, medal.Value.What));
    }

    /// <summary>One medal in big (design 169), its painting, or the painting slowed down to be looked at half-way.</summary>
    private void PreviewMedal(string id, string what)
    {
        if (_medalPage?.Ids.Contains(id) != true) ReadMedalsOf("wol");
        OpenMedal(id);
        if (what == "flight") _medalFlightTime = 180_000;
        if (what != "medal") SeePainting(fromThumb: false);
    }

    /// <summary>The block of design 160 the preview was opened on; used once.</summary>
    private char? _previewMonths;

    /// <summary>What the sample history is pretending to be: still loading, failed, or there.</summary>
    private string? _previewHistoryState;

    /// <summary>The same for the standing, which is what designs 95e and 95f are about.</summary>
    private string? _previewRatingState;

    /// <summary>The ranking page.</summary>
    private void ShowPreviewRanking()
    {
        _activeSubtab = Subtab.Ranking;
        UpdateSubtabHighlights();
        ShowSubtabView();
        RenderRanking();
    }

    /// <summary>
    /// The rank guide over the ranking, for <c>--demo-elo=guide[:sovereign|:industrial|:nomad|:team]</c>:
    /// it otherwise opens only from a click on a badge. The sample standing is swapped in for the one
    /// build of the card, like the profile's.
    /// </summary>
    private void ShowPreviewGuide(string state)
    {
        _eloPreview = true;
        _demoStats = true;
        ApplyDemoStats();
        _rankingMode = RankingMode.Solo;
        ShowPreviewRanking();

        var standing = EloDemoData.Profile().Standing;
        (standing.LadderRank, standing.Rating, standing.GamesPlayed) = state switch
        {
            "sovereign" => (1, 1823, 40),
            "industrial" => (9, 1548, 40),
            "nomad" => (0, 1500, 0),
            _ => (standing.LadderRank, standing.Rating, standing.GamesPlayed),
        };
        var real = _cachedStanding;
        _cachedStanding = standing;
        try { ShowRankGuide(initial: state == "team" ? BadgeKind.Team : BadgeKind.Solo); }
        finally { _cachedStanding = real; }
    }

    /// <summary>The sample profile in its own window — opened, or redrawn if one is up.</summary>
    private void ShowPreviewProfile(bool refund, bool history = false)
    {
        var sample = EloDemoData.Profile();
        if (refund) sample.Standing.Refunds = new() { EloDemoData.Refund() };
        // Every section reads the history, so the preview has one in all of them.
        sample = sample with { History = EloDemoData.History() };

        // The medals too: the sample's, under its name and in its section.
        _achvPreview ??= AchievementsDemoData.General();
        // The decks are the player's own files; the preview brings its own.
        _mpDeckProfiles.Clear();
        _mpDeckProfiles.AddRange(EloDemoData.Decks());
        _mpDecksLoaded = true;
        _mpDecksModId = ProfileDeckMod()?.Id;
        // The sample owns the window: never another player's profile underneath it (and
        // OpenProfileWindow would otherwise re-point the window and come back here).
        _profileOther = null;
        _eloPreviewProfile = sample;
        // With the mod on this PC, those same cards with their names and pictures.
        if (ProfileDeckMod() is { } mod && !string.IsNullOrEmpty(_config?.GetState(mod.Id).InstallPath)) _ = LoadMpDecksAsync();
        _eloPreviewWantsHistory = history;
        if (history) _profileSection = ProfileSection.History;
        if (_profileWindow != null || ProfileBodyOverride != null)
        {
            RenderProfileTab();
            _profileWindow?.Activate();
            return;
        }
        OpenProfileWindow();
    }

    /// <summary>
    /// Test seam: the profile is drawn into this panel instead of the profile window's, so the
    /// tests and the snapshot harness can build the real page without opening a second window.
    /// </summary>
    internal StackPanel? ProfileBodyOverride { get; set; }

    /// <summary>
    /// One of the profile's sample players (55d-55f) — the snapshot harness draws each. Opens the
    /// preview the way the profile scene does.
    /// </summary>
    internal void ShowDemoEloProfile(EloProfileSample sample)
    {
        _eloPreview = true;
        _demoStats = true;
        ApplyDemoStats();
        _profileOther = null;
        _eloPreviewProfile = sample;
        _achvPreview ??= AchievementsDemoData.General();
        _eloPreviewWantsHistory = false;
        ResetProfileChoices();
        if (_profileWindow != null || ProfileBodyOverride != null) RenderProfileTab();
        else OpenProfileWindow();
    }

    /// <summary>
    /// 55i: the 2v2 sample with every team picked, counting down. Drawn, not run: no timer is
    /// started, because a real countdown ends by launching the game.
    /// </summary>
    private void ShowPreviewCountdown()
    {
        var sample = EloDemoData.RoomTeams(allPicked: true);
        if (!ShowSampleRoom(sample)) return;
        _countdownTeams = sample.Players.Where(p => p.Team is 1 or 2).ToDictionary(p => p.UserId, p => p.Team!.Value);
        _previewCountdown = true;
        ApplyMatchPhaseUi();
        RenderRoomMembers();
        if (_lobbyWindow != null) _lobbyWindow.TeamCountdownNumber.Text = "5";
    }

    /// <summary>
    /// 55j: the five result cards, stacked in the room window where the result phase puts its
    /// card. Drawn, not entered: the result phase stops the room's socket and holds the Leave
    /// button, none of which a sample room has.
    /// </summary>
    private void ShowPreviewResult()
    {
        if (!ShowSampleRoom(EloDemoData.Room1v1()) || _lobbyWindow == null) return;
        var stack = new StackPanel();
        foreach (var model in EloDemoData.ResultCases())
        {
            var card = MatchResultCard.BuildCaseCard(model);
            ((FrameworkElement)card).Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(card);
        }
        _lobbyWindow.MatchResultHost.Children.Clear();
        _lobbyWindow.MatchResultHost.Children.Add(new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });
        _previewResult = true;
        ApplyMatchPhaseUi();
    }

    /// <summary>The History scene scrolls the profile to its history section.</summary>
    private bool _eloPreviewWantsHistory;

    /// <summary>The first element under <paramref name="root"/> (logical tree) whose Tag is <paramref name="tag"/>.</summary>
    private static DependencyObject? FindTagged(DependencyObject root, string tag)
    {
        if (root is FrameworkElement fe && Equals(fe.Tag, tag)) return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            if (FindTagged(child, tag) is { } hit) return hit;
        return null;
    }

    /// <summary>The rooms page, with the sample highlights under the list.</summary>
    private void ShowPreviewRooms()
    {
        _activeSubtab = Subtab.Rooms;
        UpdateSubtabHighlights();
        ShowSubtabView();
        // Signed out, nothing else would ever show the browser: RenderRoomsTab returns before it
        // gets that far. The preview has to work for somebody who never signed in.
        BrowserPanel.Visibility = Visibility.Visible;
        RenderActivityStrip();
    }

    /// <summary>
    /// The profile page, drawn from the SAMPLE when the profile scene has been opened.
    ///
    /// <para>The sample is swapped into the two fields the page reads for exactly one synchronous
    /// render and put back in a <c>finally</c>. Everything else that reads them — the account chip,
    /// the roster's own row, the rank guide — runs outside this window and keeps seeing the real
    /// values. Nothing in the render can push the chip: <c>StandingChanged</c> is only ever called
    /// from the standing fetch and the badge selector, and neither runs here.</para>
    /// </summary>
    /// <returns>True when it drew the page, so the caller stops.</returns>
    private bool TryRenderPreviewProfile()
    {
        if (_renderingPreviewProfile || _eloPreviewProfile is not { } sample) return false;

        var standing = _cachedStanding;
        var history = _historyRows;
        _renderingPreviewProfile = true;
        var (historyError, refreshing, ratingFailed) = (_historyError, _isRefreshingHistory, _standingFailed);
        _cachedStanding = _previewRatingState == null ? sample.Standing : null;
        _standingFailed = _previewRatingState == "error";
        _historyRows = _previewHistoryState == null ? sample.History.ToList() : null;
        if (_previewHistoryState == "history-loading") _isRefreshingHistory = true;
        if (_previewHistoryState == "history-error") _historyError = "The server did not answer.";
        try
        {
            RenderProfileTab();
        }
        finally
        {
            _cachedStanding = standing;
            _historyRows = history;
            _historyError = historyError;
            _isRefreshingHistory = refreshing;
            _standingFailed = ratingFailed;
            _renderingPreviewProfile = false;
        }

        // A populated profile is indistinguishable from a real one in a screenshot, which is how
        // a preview turns into a report about somebody's real account.
        var body = ProfileBodyOverride ?? _profileWindow?.ProfileBody;
        if (body != null)
        {
            var notice = BuildEloPreviewNotice();
            double side = ProfileLayout.Side(ShapeOfProfile());
            notice.Margin = new Thickness(side, 8, side, -6);
            body.Children.Insert(0, notice);
        }

        // The History scene opens on the history: it is at the bottom of a long page.
        if (_eloPreviewWantsHistory && body != null
            && FindTagged(body, ProfileHistoryTag) is FrameworkElement section)
        {
            Dispatcher.BeginInvoke(new Action(() => section.BringIntoView()),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
        return true;
    }

    /// <summary>The player the profile is being drawn for: the sample's while the preview renders
    /// it, otherwise whoever is signed in.</summary>
    private Models.Multiplayer.LobbyUserSummary? PreviewProfileUser()
        => _renderingPreviewProfile ? _eloPreviewProfile?.User
         : _renderingOtherProfile ? _profileOther
         : null;

    /// <summary>The id the profile page treats as "me" — whose row is marked, whose ladder place is
    /// looked up, who the usual opponent is the opponent OF.</summary>
    private string? ProfileViewerId
        => _renderingPreviewProfile ? _eloPreviewProfile?.User.Id
         : _renderingOtherProfile ? _profileOther?.Id
         : _session?.CurrentUser?.Id;

    /// <summary>The id the RANKING marks as "you": the sample viewer while the preview owns the
    /// page, otherwise whoever is signed in.</summary>
    private string? RankingViewerId
        => _eloPreview ? EloDemoData.ViewerId : _session?.CurrentUser?.Id;

    /// <summary>One line saying the page is the preview's, in the caution colour the other
    /// previews' banners use.</summary>
    private static TextBlock BuildEloPreviewNotice() => new()
    {
        Text = Strings.Get("MpEloPreviewNotice"),
        Foreground = (Brush)Application.Current.FindResource("MpCautionText"),
        FontSize = (double)Application.Current.FindResource("MpLabelSize"),
        FontStyle = FontStyles.Italic,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 0, 0, 10),
        Tag = EloPreviewNoticeTag,
    };

    /// <summary>
    /// The "sample data" chip on the ranking page, while either preview owns its payload.
    ///
    /// <para>The ranking never had a banner of its own, so a ladder fabricated by the statistics
    /// preview was indistinguishable from the real one. Idempotent: found by its tag and only ever
    /// added once, and taken away again if no preview is up.</para>
    /// </summary>
    private void ApplyPreviewChip()
    {
        var host = RankingScopeChips;
        if (host == null) return;

        var existing = host.Children.OfType<FrameworkElement>()
            .FirstOrDefault(e => Equals(e.Tag, PreviewChipTag));
        if (!_demoStats)
        {
            if (existing != null) host.Children.Remove(existing);
            return;
        }

        if (existing is Border { Child: TextBlock text })
        {
            text.Text = Strings.Get("MpPreviewSampleChip");
            return;
        }

        host.Children.Insert(0, new Border
        {
            Tag = PreviewChipTag,
            Background = (Brush)Application.Current.FindResource("MpCautionBg"),
            BorderBrush = (Brush)Application.Current.FindResource("MpCautionRim"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)Application.Current.FindResource("RadiusSm"),
            Padding = new Thickness(9, 4, 9, 4),
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = Strings.Get("MpPreviewSampleChip"),
                Foreground = (Brush)Application.Current.FindResource("MpCautionText"),
                FontSize = (double)Application.Current.FindResource("MpLabelSize"),
                FontWeight = FontWeights.SemiBold,
            },
        });
    }
}
