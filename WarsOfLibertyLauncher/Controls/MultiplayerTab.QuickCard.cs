using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The quick match card above the rooms list (design 150): one 1v1 search of the chosen mod, said in
/// words before the click, with the face of whoever is waiting; the search while it runs; and the room the
/// player is in, with its seats and what to do about it. The search itself is
/// <c>MultiplayerTab.QuickMatch.cs</c>.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>What the card last drew, so a repaint with the same words rebuilds nothing.</summary>
    private string? _quickCardKey;

    /// <summary>The card's clock, updated in place every second while waiting.</summary>
    private TextBlock? _quickCardClock;

    /// <summary>
    /// The mod the bar searches: the one chosen in it while it is still installed, else the
    /// Library's active mod. An empty choice FOLLOWS the Library (choosing the active mod writes
    /// empty), so somebody who never strays keeps following it.
    /// </summary>
    internal ModProfile? QuickMatchProfile()
    {
        var chosen = Cfg().QuickMatchModId;
        if (!string.IsNullOrEmpty(chosen) && ModRegistry.Find(chosen) is { } picked && RoomModInstalled(picked.Id))
            return picked;
        return _getActiveProfile?.Invoke();
    }

    /// <summary>What a search would look for: the saved choice, forced to Casual for a mod the
    /// server has refused a ranked room this session.</summary>
    internal QuickMatchKind QuickMatchKindNow(ModProfile? profile)
    {
        if (profile != null && _qmUnrankedMods.Contains(profile.Id)) return QuickMatchKind.Casual;
        return Cfg().QuickMatchKind switch
        {
            "casual" => QuickMatchKind.Casual,
            "either" => QuickMatchKind.Either,
            _ => QuickMatchKind.Ranked,
        };
    }

    private static string KindToken(QuickMatchKind kind) => kind switch
    {
        QuickMatchKind.Casual => "casual",
        QuickMatchKind.Either => "either",
        _ => "ranked",
    };

    /// <summary>The mods the bar can search in: those installed here, by name.</summary>
    private System.Collections.Generic.List<ModProfile> QuickMatchInstalledMods()
        => ModRegistry.All.Where(p => RoomModInstalled(p.Id))
            .OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>My copy's fingerprint only if it is already known: the notice about another mod never
    /// reads an install to answer (the rooms of that mod in the list read it for their own rows).</summary>
    private string? PeekModHash(string modId)
    {
        if (_demoRooms) return RoomListDemoData.MyHash;
        var profile = ModRegistry.Find(modId);
        if (profile == null) return null;
        string path;
        try { path = GetInstallPath(profile) ?? ""; }
        catch { return null; }
        return _roomModHashes.TryGetValue(modId, out var known) && string.Equals(known.Path, path, StringComparison.OrdinalIgnoreCase)
            ? known.Hash
            : null;
    }

    private void SaveQuickMatchChoice(string? modId, QuickMatchKind? kind)
    {
        var config = Cfg();
        if (modId != null)
            config.QuickMatchModId = string.Equals(modId, _getActiveProfile?.Invoke()?.Id, StringComparison.OrdinalIgnoreCase) ? "" : modId;
        if (kind is { } k) config.QuickMatchKind = KindToken(k);
        try { config.Save(); }
        catch (Exception ex) { DiagnosticLog.Write($"QuickMatch: saving the bar's choice: {ex.Message}"); }
        _quickCardKey = null;
        RenderQuickCard();
    }

    /// <summary>Where the page is, as the bar sees it.</summary>
    private QuickCardFacts QuickCardFactsNow()
    {
        _quickCardRival = null;
        var profile = QuickMatchProfile();
        var mod = profile?.DisplayName ?? "";
        var kind = QuickMatchKindNow(profile);
        if (IsUpdateGated) return new QuickCardFacts(QuickCardState.Outdated, QuickCardWait.Unknown, mod, kind);
        if (profile == null || !RoomModInstalled(profile.Id))
            return new QuickCardFacts(QuickCardState.NoMod, QuickCardWait.Unknown, mod, kind);

        switch (_qmStage)
        {
            case QuickMatchStage.Looking:
                return new QuickCardFacts(QuickCardState.Looking, QuickCardWait.Unknown, _qmModName ?? mod, _qmKind);
            case QuickMatchStage.Queued:
                var others = CompatibleSearchers(_qmModId ?? "", _qmModHash, _qmKind);
                _quickCardRival = others.Count > 0 ? new QueueSearcherRow(others[0]).Host : null;
                return new QuickCardFacts(QuickCardState.Queued, QuickCardWait.Unknown, _qmModName ?? mod, _qmKind,
                    Host: _quickCardRival == null ? null : RoomPeople.NameOf(_quickCardRival), Searching: others.Count);
            case QuickMatchStage.Waiting:
                if (RoomPlayerCount() >= 2)
                {
                    var myId = _session?.CurrentUser?.Id;
                    var rival = _roomMembers.Values.FirstOrDefault(m => m.UserId != myId
                        && !string.Equals(m.Role, "spectator", StringComparison.Ordinal))?.Login;
                    return new QuickCardFacts(QuickCardState.Found, QuickCardWait.Unknown, _qmModName ?? mod, _qmKind,
                        Rival: rival, Hosting: _isHostInCurrentRoom);
                }
                return new QuickCardFacts(QuickCardState.Waiting, QuickCardWait.Unknown, _qmModName ?? mod, _qmKind);
        }

        if (_demoRooms && _lastBrowserList?.FirstOrDefault(IsMyRoom) is { } watched && !IsHostedByMe(watched))
            return new QuickCardFacts(QuickCardState.Inside, QuickCardWait.Unknown, mod, kind, Host: RoomPeople.NameOf(watched.Host), RoomName: watched.Title,
                Playing: watched.Status == "in_game", Watching: true, StartsItself: watched.Competitive, GameOpen: true);
        if (_demoRooms && _lastBrowserList?.FirstOrDefault(IsHostedByMe) is { } sample)
            return new QuickCardFacts(QuickCardState.MyRoom, QuickCardWait.Unknown, mod, kind, RoomName: sample.Title,
                Seated: PeopleOf(sample).Seated, Seats: PeopleOf(sample).Seats, CanAnnounce: true, Announced: AnnouncedLately);
        if (!_demoRooms && _session?.CurrentLobbyId is { } lobbyId)
        {
            // The room the search found: "You play X", not "leave it to search".
            if (string.Equals(lobbyId, _qmFoundLobbyId, StringComparison.Ordinal) && RoomPlayerCount() >= 2)
                return new QuickCardFacts(QuickCardState.Found, QuickCardWait.Unknown, mod, kind,
                    Rival: _qmFoundRival, Hosting: _qmFoundHosting);
            // The room's name, never its code: a room just created is not in the list yet.
            var name = _lastBrowserList?.FirstOrDefault(l => l.Id == lobbyId)?.Title
                       ?? (string.IsNullOrEmpty(_roomTitle) ? lobbyId : _roomTitle);
            var mine = RoomViewerIsHost();
            var listed = _lastBrowserList?.FirstOrDefault(l => l.Id == lobbyId);
            var hostName = !string.IsNullOrEmpty(_roomHostUserId) && _roomMembers.TryGetValue(_roomHostUserId, out var h) && h.Login.Length > 0 ? h.Login
                : listed?.Host is { } lh ? RoomPeople.NameOf(lh) : null;
            var seats = RoomFormats.PlayingSeats(_currentLobbyMaxPlayers, _currentLobbySpectatorSlots);
            return new QuickCardFacts(mine ? QuickCardState.MyRoom : QuickCardState.Inside, QuickCardWait.Unknown, mod, kind,
                Host: hostName, RoomName: name, Seated: Math.Max(1, RoomPlayerCount()), Seats: Math.Max(seats, 1),
                Playing: _matchPhase == MatchPhase.InGame || listed?.Status == "in_game", CanAnnounce: _globalChatSocket != null, Announced: AnnouncedLately,
                Watching: RoomViewerWatches(), StartsItself: _currentLobbyIsCompetitive, OpensIn: MyGameOpensIn(), GameOpen: _matchPhase == MatchPhase.InGame);
        }

        string? peak = null;
        if (TryLocalPeak(_communityStats, out _, out var peakStart))
            peak = Strings.Format("QcPeakRange",
                Strings.Format("MpActivityPeakHour", peakStart),
                Strings.Format("MpActivityPeakHour", (peakStart + CommunityStatsView.PeakWindowHours) % 24));

        var facts = QuickCardReadyFacts(profile.Id, mod, kind, peak);
        return _qmUnrankedMods.Contains(profile.Id) ? facts with { State = QuickCardState.NotRanked } : facts;
    }

    /// <summary>The Ready state: who is waiting, worked out from the list already on screen.</summary>
    private QuickCardFacts QuickCardReadyFacts(string modId, string mod, QuickMatchKind kind, string? peak)
    {
        var rooms = _lastBrowserList;
        var myId = _session?.CurrentUser?.Id;
        // My copy's fingerprint, from the same per-mod cache the rows use. The preview stands in
        // for it: the sample's rooms match except the one marked as another version.
        var hash = _demoRooms ? RoomListDemoData.MyHash : KnownModHash(modId);
        if (rooms == null || hash == null)
            return new QuickCardFacts(QuickCardState.Ready, QuickCardWait.Unknown, mod, kind, Peak: peak);

        // Somebody in the server's queue comes first: a search is matched with him at once.
        var searchers = CompatibleSearchers(modId, hash, kind);
        if (searchers.Count > 0)
        {
            var first = searchers[0];
            _quickCardRival = new QueueSearcherRow(first).Host;
            return new QuickCardFacts(QuickCardState.Ready, QuickCardWait.Searcher, mod, kind,
                Host: string.IsNullOrWhiteSpace(first.DisplayName) ? "—" : first.DisplayName,
                Searching: searchers.Count, Peak: peak);
        }

        var join = QuickMatchPlanner.RoomsToJoin(rooms, myId, modId, hash, _cachedStanding?.Rating, kind);
        if (join.Count > 0)
        {
            var room = join[0];
            _quickCardRival = room.Host;
            var created = RoomAgeFormat.ParseCreatedUtc(room.CreatedAt);
            var minutes = created is DateTime c ? Math.Max(1, (int)(DateTime.UtcNow - c).TotalMinutes) : 1;
            return new QuickCardFacts(QuickCardState.Ready, QuickCardWait.Room, mod, kind,
                Host: RoomPeople.NameOf(room.Host), Minutes: minutes, RoomCasual: !room.Competitive, Peak: peak);
        }

        // Nobody here: is somebody waiting in another mod this player has?
        var elsewhereId = QuickMatchPlanner.WaitingElsewhere(rooms, myId,
            QuickMatchInstalledMods().Select(p => p.Id), PeekModHash, kind, modId);
        var elsewhere = elsewhereId != null ? ModRegistry.Find(elsewhereId)?.DisplayName : null;
        _quickCardElsewhereId = elsewhere != null ? elsewhereId : null;

        var other = QuickMatchPlanner.OtherVersionCount(rooms, myId, modId, hash, kind);
        return other > 0
            ? new QuickCardFacts(QuickCardState.Ready, QuickCardWait.OtherVersion, mod, kind, OtherRooms: other, Peak: peak, ElsewhereMod: elsewhere)
            : new QuickCardFacts(QuickCardState.Ready, QuickCardWait.Nobody, mod, kind, Peak: peak, ElsewhereMod: elsewhere);
    }

    /// <summary>Who waits for a rival, for their face and badge in the card.</summary>
    private Models.Multiplayer.LobbyHost? _quickCardRival;

    /// <summary>The mod the "Change" link of the notice moves the bar to.</summary>
    private string? _quickCardElsewhereId;

    /// <summary>Paint the bar: hidden offline (the page says it needs internet), otherwise its state.</summary>
    private void RenderQuickCard()
    {
        if (QuickCardHost == null) return;
        SyncMyRoomRow();
        var offline = _offlineMode || (_demoRooms && _demoRoomsScenario == RoomListDemoData.Scenario.Offline);
        var signedIn = _demoRooms || _session?.Status == MultiplayerSession.SessionStatus.SignedIn;
        if (offline || !signedIn)
        {
            _quickCardKey = null;
            QuickCardHost.Child = null;
            if (QuickCardHost.Visibility != Visibility.Collapsed)
            {
                QuickCardHost.Visibility = Visibility.Collapsed;
                QueueActivityLayout();
            }
            return;
        }

        var facts = QuickCardFactsNow();
        var model = QuickCardView.Of(facts);
        var profile = QuickMatchProfile();
        var version = profile is { } p ? Cfg().GetState(p.Id).LastKnownVersion : null;
        var installed = model.ShowPickers ? string.Join(",", QuickMatchInstalledMods().Select(m => m.Id)) : "";
        // A countdown is written in place: drawn again each second, the button under the pointer was a new one.
        var key = string.Join("|", model.Mark, model.Title, facts.OpensIn != null && model.Watching ? "soon" : model.Line, model.Watching, model.MatchClock, model.Elsewhere, model.ShowPickers,
            profile?.Id, facts.Kind, facts.State, installed, version, model.Bold, facts.Seated, facts.Seats, _roomsHeight.Roomy, TextScale.CurrentFactor,
            string.Join(",", model.Buttons.Select(b => b.Action + ":" + b.Caption + ":" + b.Enabled)), Strings.Language, QuickCardPeopleKey(model));
        if (QuickCardHost.Visibility != Visibility.Visible)
        {
            QuickCardHost.Visibility = Visibility.Visible;
            QueueActivityLayout();
        }
        if (key == _quickCardKey)
        {
            UpdateQuickCardClock();
            return;
        }
        _quickCardKey = key;
        QuickCardHost.Child = BuildQuickCard(model, facts, profile, string.IsNullOrWhiteSpace(version) ? null : version);
        UpdateQuickCardClock();
    }

    /// <summary>Seconds until the game of whoever observes opens; null without a countdown, and for a player,
    /// whose countdown is in the room.</summary>
    private int? MyGameOpensIn()
        => _matchPhase == MatchPhase.Starting && RoomViewerWatches()
            ? Math.Max(1, (int)Math.Ceiling((_countdownDurationMs - (Environment.TickCount64 - _countdownStartedAtTicks)) / 1000.0))
            : null;

    /// <summary>Whose faces the card shows, as far as drawing them goes.</summary>
    private string QuickCardPeopleKey(QuickCardModel model)
    {
        var sb = new System.Text.StringBuilder();
        if (model.ShowRival) PersonSignature(sb, _quickCardRival);
        if (model.ShowSeats) foreach (var p in MyRoomPeople()) PersonSignature(sb, p);
        return sb.ToString();
    }

    /// <summary>Who plays in the room the viewer is in, from its own roster: the list may not have it yet.</summary>
    private System.Collections.Generic.List<Models.Multiplayer.LobbyHost> MyRoomPeople()
    {
        if (_demoRooms) return _lastBrowserList?.FirstOrDefault(IsHostedByMe) is { } sample ? PeopleOf(sample).Players.ToList() : new();
        return RosterPeople(watching: false);
    }

    private System.Collections.Generic.List<Models.Multiplayer.LobbyHost> RosterPeople(bool watching)
        => _roomMembers.Values.Where(m => IsObserver(m) == watching)
            .OrderByDescending(m => m.UserId == _roomHostUserId)
            .Select(m => new Models.Multiplayer.LobbyHost { Id = m.UserId, DisplayName = m.Login, DiscordUsername = m.Login, AvatarUrl = m.AvatarUrl }).ToList();

    /// <summary>How long the player's own room has been open, at the end of its line.</summary>
    private TextBlock? _quickRoomClock;

    /// <summary>How long the match that is observed has run, and the line that counts down to it.</summary>
    private TextBlock? _quickMatchClock;
    private TextBlock? _quickSoonLine;
    private System.Windows.Threading.DispatcherTimer? _quickRoomTimer;

    /// <summary>The room's clock runs by the second only while it can be seen.</summary>
    private void RunQuickRoomClock(bool on)
    {
        if (!on)
        {
            _quickRoomTimer?.Stop();
            return;
        }
        if (_quickRoomTimer == null)
        {
            _quickRoomTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _quickRoomTimer.Tick += (_, _) =>
            {
                if (QuickCardHost.IsVisible && !IsHostWindowMinimized()) UpdateQuickCardClock();
            };
        }
        _quickRoomTimer.Start();
    }

    private void UpdateQuickCardClock()
    {
        if (_quickMatchClock != null)
            _quickMatchClock.Text = QuickMatchPlanner.Elapsed(_demoRooms
                ? DateTime.UtcNow - (RoomAgeFormat.ParseCreatedUtc(_lastBrowserList?.FirstOrDefault(IsMyRoom)?.StartedAt) ?? DateTime.UtcNow)
                : TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64 - _matchTimerStartTicks)));
        if (_quickSoonLine != null && MyGameOpensIn() is { } seconds && QuickCardView.WatchSoon(seconds) is var soon && _quickSoonLine.Text != soon)
            _quickSoonLine.Text = soon;
        if (_quickCardClock != null)
            _quickCardClock.Text = QuickMatchPlanner.Elapsed(DateTime.UtcNow - _qmStartedUtc);
        if (_quickRoomClock != null)
        {
            var since = _demoRooms ? RoomAgeFormat.ParseCreatedUtc(_lastBrowserList?.FirstOrDefault(IsHostedByMe)?.CreatedAt) : _currentLobbyCreatedUtc;
            _quickRoomClock.Text = since is DateTime opened ? QuickMatchPlanner.Elapsed(DateTime.UtcNow - opened) : "";
        }
    }

    /// <summary>The icon's side and the buttons' height (design 150).</summary>
    internal const double QuickIconSize = 42;
    internal const double QuickButtonHeight = 40;

    private FrameworkElement BuildQuickCard(QuickCardModel m, QuickCardFacts facts, ModProfile? profile, string? version)
    {
        _quickCardClock = null;
        _quickRoomClock = _quickMatchClock = _quickSoonLine = null;
        QuickCardHost.SetResourceReference(Border.BorderBrushProperty, m.Watching ? "QcWatchRim" : "MpRimFaint");
        var up = _roomsHeight.Roomy ? 11 : 7;
        var grid = new Grid { Margin = new Thickness(13, up, 13, up) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(QuickIconSize) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // In a room, the icon is that room's mod.
        var shown = facts.State is QuickCardState.MyRoom or QuickCardState.Inside && !_demoRooms ? ModRegistry.Find(_currentLobbyModId ?? "") ?? profile : profile;
        var icon = new Border
        {
            Width = QuickIconSize,
            Height = QuickIconSize,
            CornerRadius = new CornerRadius(9),
            BorderBrush = Rm("RmChipRim"),
            BorderThickness = new Thickness(1),
            Background = ResolveRoomModIcon(shown) ?? Rm("MpField"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        grid.Children.Add(m.Watching ? WithEye(icon, QuickIconSize, 24, 2.5, over: 7) : icon);

        var text = new StackPanel { Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        // Line 1: the mark, the title, the clock, then the two pickers. A WrapPanel so a narrow window
        // drops the pickers to a second line instead of putting them over the title.
        var head = new WrapPanel { Orientation = Orientation.Horizontal };
        var title = new TextBlock
        {
            Text = m.Title,
            Foreground = Rm("RmTextStrong"),
            FontWeight = FontWeights.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        title.SetResourceReference(TextBlock.FontSizeProperty, "QcTitleSizeCompact");
        // The mark and the title are one piece of the line: apart, a long title of a room wrapped away
        // from its dot, which was left on a line of its own.
        var named = new DockPanel();
        if (BuildQuickCardMark(m.Mark) is { } mark)
        {
            DockPanel.SetDock(mark, Dock.Left);
            named.Children.Add(mark);
        }
        named.Children.Add(title);
        head.Children.Add(named);
        if (m.ShowClock)
        {
            _quickCardClock = new TextBlock { FontFamily = MonoFont, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _quickCardClock.SetResourceReference(TextBlock.FontSizeProperty, "QcClockSize");
            _quickCardClock.SetResourceReference(TextBlock.ForegroundProperty, "MpActionText");
            head.Children.Add(_quickCardClock);
        }
        if (m.MatchClock)
        {
            _quickMatchClock = new TextBlock { FontFamily = MonoFont, FontWeight = FontWeights.SemiBold, Foreground = Solid("#7FE0A8"), VerticalAlignment = VerticalAlignment.Center };
            _quickMatchClock.SetResourceReference(TextBlock.FontSizeProperty, "QcClockSize");
            head.Children.Add(_quickMatchClock);
        }
        if (m.ShowPickers)
        {
            var installed = QuickMatchInstalledMods();
            if (installed.Count > 0 && profile != null)
            {
                var picker = BuildQuickModPicker(profile, installed, version);
                picker.Margin = new Thickness(0, 0, 14, 0);
                head.Children.Add(picker);
            }
            if (profile != null) head.Children.Add(BuildQuickKindSegment(profile, facts.Kind));
        }
        text.Children.Add(head);

        // Line 2: who waits, what is happening in white and what comes of it, in one line cut with an
        // ellipsis. The notice about another mod and its "Change" link sit INSIDE the sentence, right
        // after it (as a column they landed beside the button, away from what they belong to).
        var line = new TextBlock
        {
            Foreground = Rm("MpTextSecondary"),
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Tag = "QuickCardLine",
        };
        line.SetResourceReference(TextBlock.FontSizeProperty, "RmHostSize");
        void Say(string words, bool bold = false)
        {
            if (words.Length == 0) return;
            if (line.Inlines.Count > 0) line.Inlines.Add(new System.Windows.Documents.Run(" "));
            var run = new System.Windows.Documents.Run(words);
            if (bold)
            {
                run.FontWeight = FontWeights.SemiBold;
                run.Foreground = Brushes.White;
            }
            line.Inlines.Add(run);
        }
        Say(m.Bold == null ? "" : m.Line.Length > 0 && !m.Bold.EndsWith('.') && !m.Bold.EndsWith('…') ? m.Bold + "." : m.Bold, bold: true);
        Say(m.Line);
        Say(m.Elsewhere ?? "");
        if (m.Elsewhere != null && _quickCardElsewhereId != null)
        {
            var change = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Strings.Get("QcElsewhereSwitch")))
            {
                TextDecorations = null,
                Foreground = Rm("UiInfoText"),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            change.MouseEnter += (_, _) => change.TextDecorations = TextDecorations.Underline;
            change.MouseLeave += (_, _) => change.TextDecorations = null;
            AutomationProperties.SetAutomationId(change, "QuickCard:Elsewhere");
            change.Click += async (_, _) => await OnQuickCardAction(QuickCardAction.SwitchMod);
            line.Inlines.Add(new System.Windows.Documents.Run("  "));
            line.Inlines.Add(change);
        }
        // The sentence gives way and the clock stays after it: in an Auto column it was cut with no "…".
        var second = new ShrinkRow { Margin = new Thickness(0, 4, 0, 0), MinHeight = 24 };
        if (m.ShowRival && _quickCardRival is { } rival) second.Children.Add(BuildQuickRival(rival));
        ShrinkRow.SetShrinks(line, true);
        second.Children.Add(line);
        if (m.RoomClock)
        {
            // Last on its line, so its width changing with the minutes moves nothing.
            _quickRoomClock = new TextBlock { FontFamily = MonoFont, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _quickRoomClock.SetResourceReference(TextBlock.FontSizeProperty, "RmHostSize");
            _quickRoomClock.SetResourceReference(TextBlock.ForegroundProperty, "MpActionText");
            second.Children.Add(_quickRoomClock);
        }
        if (m.Watching && facts.OpensIn != null) _quickSoonLine = line;
        RunQuickRoomClock(m.RoomClock || m.MatchClock || _quickSoonLine != null);
        text.Children.Add(second);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        if (m.ShowSeats)
        {
            var seats = BuildQuickSeats(facts.Seats);
            Grid.SetColumn(seats, 2);
            grid.Children.Add(seats);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in m.Buttons)
        {
            var btn = new Button
            {
                Style = (Style)FindResource(b.Primary ? "QcButtonPrimary" : "QcButton"),
                Content = b.Caption,
                Height = QuickButtonHeight,
                Padding = new Thickness(b.Primary ? 20 : 13, 0, b.Primary ? 20 : 13, 0),
                Margin = new Thickness(buttons.Children.Count > 0 ? 8 : 0, 0, 0, 0),
                IsEnabled = b.Enabled,
            };
            btn.SetResourceReference(Control.FontSizeProperty, b.Primary ? "QcButtonSizeCompact" : "QcButton2SizeCompact");
            AutomationProperties.SetAutomationId(btn, "QuickCard:" + b.Action);
            AutomationProperties.SetName(btn, b.Caption);
            var action = b.Action;
            btn.Click += async (_, _) => await OnQuickCardAction(action);
            buttons.Children.Add(btn);
        }
        Grid.SetColumn(buttons, 3);
        grid.Children.Add(buttons);
        return grid;
    }

    /// <summary>The face and the badge of whoever waits, before the line that names them.</summary>
    private FrameworkElement BuildQuickRival(Models.Multiplayer.LobbyHost rival)
    {
        var face = BuildAvatarDisc(RoomPeople.NameOf(rival), rival.AvatarUrl, 24, letterSize: 11);
        var badge = BadgeInRoom(rival, new Models.Multiplayer.LobbySummary { MaxPlayers = 2 });
        var width = RankBadgeArt.WidthOn(24);
        var both = RankedFace.Build(face, 24, badge is { } worn ? BuildListBadge(worn, width, "quick-" + rival.Id).Slot : null, width);
        both.Margin = new Thickness(0, 0, RankedFace.GapAfter(badge, width, 7), 0);
        LinkToProfile(rival, both);
        return both;
    }

    /// <summary>The seats of the player's own room: who sits, and a dashed circle for each free one.</summary>
    private FrameworkElement BuildQuickSeats(int seats)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), Tag = "QuickSeats" };
        var people = MyRoomPeople();
        for (var i = 0; i < seats; i++)
        {
            var one = i < people.Count ? BuildAvatarDisc(RoomPeople.NameOf(people[i]), people[i].AvatarUrl, 22, letterSize: 10) : BuildFreeSeat(22);
            one.ToolTip = TooltipHelper.Wrap(i < people.Count ? RoomPeople.NameOf(people[i]) : Strings.Get("RmSeatFree"));
            one.Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0);
            line.Children.Add(one);
        }
        return line;
    }

    /// <summary>When the room was last announced from the card, and which one it was.</summary>
    private (string RoomId, DateTime At)? _announcedFromCard;

    /// <summary>"Announced" for a minute: then the chat has moved on and it can be said again.</summary>
    private bool AnnouncedLately
        => _announcedFromCard is { } said && said.RoomId == (_demoRooms ? "demo" : _session?.CurrentLobbyId) && DateTime.UtcNow - said.At < TimeSpan.FromMinutes(1);

    private void AnnounceFromCard()
    {
        if (!_demoRooms && !SendRoomAnnouncement()) return;
        _announcedFromCard = (_demoRooms ? "demo" : _session?.CurrentLobbyId ?? "", DateTime.UtcNow);
        RenderQuickCard();
    }

    /// <summary>"[icon] Wars of Liberty ▾": opens the list of installed mods. Choosing one never moves
    /// the Library: the bar keeps its own mod (empty when it is the Library's).</summary>
    private Button BuildQuickModPicker(ModProfile profile, System.Collections.Generic.List<ModProfile> installed, string? version)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var name = new TextBlock
        {
            Text = profile.DisplayName,
            Foreground = Rm("RmTextHost"),
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 200,
            VerticalAlignment = VerticalAlignment.Center,
        };
        name.SetResourceReference(TextBlock.FontSizeProperty, "RmButtonSize");
        row.Children.Add(name);
        var arrow = SmallArrow();
        arrow.Margin = new Thickness(8, 1, 0, 0);
        row.Children.Add(arrow);
        var button = new Button
        {
            Content = row,
            Height = 28,
            Padding = new Thickness(10, 0, 10, 0),
            ToolTip = TooltipHelper.Wrap(version != null
                ? Strings.Format("QcModPickerTip", version)
                : Strings.Get("QcModPickerTipNoVersion")),
        };
        button.SetResourceReference(StyleProperty, "RmRowButton");
        button.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetAutomationId(button, "QuickCard:Mod");
        AutomationProperties.SetName(button, profile.DisplayName);
        button.Click += (_, _) =>
        {
            var popup = ModSearchPopup.Build(button, installed, _ => true, profile,
                p => ResolveRoomModIcon(p),
                p => ModTheme.AccentOf(p.AccentColor, Cfg().UseModColor),
                picked => SaveQuickMatchChoice(picked.Id, null));
            if (popup.Child is Border { Child: FrameworkElement body }) body.Width = Math.Max(body.Width, 300);
            ChromePopups.Track(popup, button);
            popup.IsOpen = true;
        };
        return button;
    }

    /// <summary>Rated | Casual | Either. A mod with no ladder offers Casual alone, saying why.</summary>
    private FrameworkElement BuildQuickKindSegment(ModProfile profile, QuickMatchKind kind)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var noLadder = _qmUnrankedMods.Contains(profile.Id);
        foreach (var (option, words, tip) in new[]
                 {
                     (QuickMatchKind.Ranked, "QcSegRanked", "QcSegRankedTip"),
                     (QuickMatchKind.Casual, "QcSegCasual", "QcSegCasualTip"),
                     (QuickMatchKind.Either, "QcSegEither", "QcSegEitherTip"),
                 })
        {
            var button = new RadioButton { Content = Strings.Get(words), GroupName = "QuickCardKind", IsChecked = option == kind };
            button.SetResourceReference(StyleProperty, "QcKindButton");
            AutomationProperties.SetAutomationId(button, "QuickCard:Kind:" + KindToken(option));
            var off = noLadder && option != QuickMatchKind.Casual;
            button.IsEnabled = !off;
            ToolTipService.SetShowOnDisabled(button, true);
            button.ToolTip = TooltipHelper.Wrap(off ? Strings.Format("QcSegNoLadderTip", profile.DisplayName) : Strings.Get(tip));
            var picked = option;
            button.Click += (_, _) => SaveQuickMatchChoice(null, picked);
            line.Children.Add(button);
        }
        return new Border
        {
            Child = line, Padding = new Thickness(2), CornerRadius = new CornerRadius(9), Background = Rm("RmFilterBox"),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Tag = "QuickCardKind",
        };
    }

    /// <summary>The spinner, pulse or green dot; with reduced effects, still.</summary>
    private FrameworkElement? BuildQuickCardMark(QuickCardMark mark)
    {
        if (mark == QuickCardMark.None) return null;
        FrameworkElement el;
        if (mark == QuickCardMark.Spinner)
        {
            var ring = new System.Windows.Shapes.Ellipse
            {
                Width = 12,
                Height = 12,
                StrokeThickness = 2,
                Stroke = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            };
            var arc = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M6,1 A5,5 0 0 1 11,6"),
                StrokeThickness = 2,
                Width = 12,
                Height = 12,
                RenderTransformOrigin = new Point(0.5, 0.5),
            };
            arc.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "MpActionText");
            var host = new Grid { Width = 12, Height = 12 };
            host.Children.Add(ring);
            host.Children.Add(arc);
            var rot = new RotateTransform();
            arc.RenderTransform = rot;
            LoopingLight.Attach(arc, onlyInFront: true, (rot, RotateTransform.AngleProperty, () => new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9))));
            el = host;
        }
        else
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8 };
            if (mark == QuickCardMark.Found) dot.Fill = Rm("RmDotGreen");
            else dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "MpActionText");
            if (mark == QuickCardMark.Pulse)
                LoopingLight.Attach(dot, onlyInFront: true, (dot, OpacityProperty, () => new DoubleAnimation(1, 0.35, TimeSpan.FromSeconds(0.8)) { AutoReverse = true }));
            el = dot;
        }
        el.Margin = new Thickness(0, 0, 8, 0);
        el.VerticalAlignment = VerticalAlignment.Center;
        return el;
    }

    private async System.Threading.Tasks.Task OnQuickCardAction(QuickCardAction action)
    {
        if (_demoRooms)
        {
            DemoRoomsSay(Strings.Get(action switch
            {
                QuickCardAction.Search => "QmFindMatch",
                QuickCardAction.Cancel => "QcCancel",
                QuickCardAction.ViewRoom => "QcViewRoom",
                QuickCardAction.Stop => "QcStop",
                QuickCardAction.Update => "QcUpdate",
                QuickCardAction.Library => "QcLibrary",
                QuickCardAction.SwitchMod => "QcElsewhereSwitch",
                QuickCardAction.Announce => "QcAnnounce",
                _ => "QcCloseRoom",
            }));
            if (action == QuickCardAction.Announce) AnnounceFromCard();
            if (action == QuickCardAction.SwitchMod && _quickCardElsewhereId is { } demoTo) SaveQuickMatchChoice(demoTo, null);
            return;
        }
        switch (action)
        {
            case QuickCardAction.Search:
                await StartQuickMatchAsync();
                break;
            case QuickCardAction.Cancel:
            case QuickCardAction.Stop:
                await CancelQuickMatchAsync(SearchStop.Pressed);
                break;
            case QuickCardAction.ViewRoom:
                OpenLobbyWindow();
                break;
            case QuickCardAction.Announce:
                AnnounceFromCard();
                break;
            case QuickCardAction.Leave:
                await LeaveRoomAsync("the quick match card");
                break;
            case QuickCardAction.Update:
                _onUpdateRequested?.Invoke();
                break;
            case QuickCardAction.Library:
                if (QuickMatchProfile() is { } p) GoToLibrary(p);
                break;
            case QuickCardAction.SwitchMod:
                if (_quickCardElsewhereId is { } to) SaveQuickMatchChoice(to, null);
                break;
        }
    }
}
