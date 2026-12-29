using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The rooms page with no rooms, and the rooms opened with one click (design 150): who is connected and
/// could come, and the three ways of opening a room. And what a room's bell says when it rings.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>How many people the empty page names. The rest are in the chat's Players tab.</summary>
    internal const int EmptyPeopleShown = 8;

    private readonly KeyedPanel _emptyPieces = new();

    /// <summary>
    /// The empty page: how many are connected, who of them could play now with "Invite" beside each, and a
    /// room to open and wait in. With nobody connected it says what happens next instead.
    /// </summary>
    private void RefreshRoomsEmptyText()
    {
        if (EmptyTitleText == null) return;
        var me = ViewerInRooms()?.Id;
        var connected = _globalOnlineUsers.Where(u => !string.IsNullOrEmpty(u.UserId) && u.UserId != me).ToList();
        EmptyTitleText.Text = connected.Count switch
        {
            0 => Strings.Get("RmEmptyTitle"),
            1 => Strings.Get("RmEmptyPeopleOne"),
            var n => Strings.Format("RmEmptyPeople", n),
        };
        if (TryLocalPeak(_communityStats, out _, out var peakStart))
        {
            var from = Strings.Format("MpActivityPeakHour", peakStart);
            var to = Strings.Format("MpActivityPeakHour", (peakStart + CommunityStatsView.PeakWindowHours) % 24);
            EmptyBodyText.Text = Strings.Format("RmEmptyBodyPeak", from, to);
        }
        else
        {
            EmptyBodyText.Text = Strings.Get("RmEmptyBody");
        }

        var free = FreePlayers().Take(EmptyPeopleShown).ToList();
        SetVisibility(EmptyBodyText, free.Count == 0);
        SetVisibility(EmptyPeople, free.Count > 0);
        EmptyPeople.Columns = _roomTable.Size switch { 0 => 2, 1 => 3, _ => 4 };
        _emptyPieces.Redraw(EmptyPeople, free.Select(u => new Piece(
            KeyedPanel.KeyOf(u, InvitedToRoom(u.UserId), IsFriendInRooms(u.UserId), TextScale.CurrentFactor, RankBadge.ReducedEffects),
            () => BuildFreePerson(HostLike(u)))));

        EmptyOrText.Text = Strings.Get(free.Count > 0 ? "RmEmptyOr" : "RmEmptyOpen");
        var presets = OfferedPresets();
        EmptyPresets.Columns = presets.Count;
        _emptyPieces.Redraw(EmptyPresets, presets.Select(p => new Piece(
            KeyedPanel.KeyOf(p, _offlineMode, TextScale.CurrentFactor), () => BuildPresetCard(p))));
    }

    /// <summary>Somebody who could come: face, badge, name and "Invite", 50 high.</summary>
    private FrameworkElement BuildFreePerson(LobbyHost p)
    {
        var name = RoomPeople.NameOf(p);
        var line = new Grid { VerticalAlignment = VerticalAlignment.Center };
        foreach (var star in new[] { false, true, false }) line.ColumnDefinitions.Add(new ColumnDefinition { Width = star ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        var face = BuildAvatarDisc(name, p.AvatarUrl, 26, letterSize: 11);
        var badge = BadgeInRoom(p, new LobbySummary { MaxPlayers = 2 });
        var width = RankBadgeArt.WidthOn(26);
        var ranked = RankedFace.Build(face, 26, badge is { } worn ? BuildListBadge(worn, width, "room-free-" + p.Id).Slot : null, width);
        line.Children.Add(ranked);
        var title = RoomText(name, "RmHostSize", "RmTextStrong", FontWeights.SemiBold);
        var first = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        first.ColumnDefinitions.Add(new ColumnDefinition());
        first.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        first.Children.Add(title);
        if (IsFriendInRooms(p.Id))
        {
            var mark = BuildFriendMark();
            Grid.SetColumn(mark, 1);
            first.Children.Add(mark);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(RankedFace.GapAfter(badge, width, 7), 0, 7, 0) };
        words.Children.Add(first);
        var solo = new LobbySummary { MaxPlayers = 2, Host = p };
        words.Children.Add(_mmSearchers.Any(s => s.UserId == p.Id) ? RoomText(Strings.Get("RmPersonSearching"), "RmCountSize", "RmTextLabel")
            : BuildRoomHostRating(solo, hostIsMe: false) ?? RoomText(Strings.Get("RmPersonFree"), "RmCountSize", "RmTextLabel"));
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        LinkToProfile(p, ranked, title);
        var end = BuildInviteEnd(p, 28);
        Grid.SetColumn(end, 2);
        line.Children.Add(end);
        return new Border
        {
            Child = line, MinHeight = 50, Margin = new Thickness(4), Padding = new Thickness(8, 0, 6, 0), CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1), Background = Rm("RmRowBg"), BorderBrush = Rm("RmChipBg"), Tag = "RoomPerson:" + p.Id,
        };
    }

    // ---- Rooms with one click ----

    /// <summary>The preview has a last room to offer, whatever this player did.</summary>
    private IReadOnlyList<RoomPreset> OfferedPresets()
        => RoomPresets.Of(_demoRooms ? new Models.LauncherConfig { LastRoomKind = "casual", LastRoomPlayers = 4, LastRoomTitle = "Partida de la noche" } : _config);

    internal static (string Title, string Body, string Dot) PresetWords(RoomPreset p) => p.Kind switch
    {
        RoomPresetKind.Ranked => (Strings.Get("RmPresetRanked"), Strings.Get("RmPresetRankedBody"), "RmDotRanked"),
        RoomPresetKind.Casual => (Strings.Get("RmPresetCasual"), Strings.Get("RmPresetCasualBody"), "RmDotCasual"),
        _ => (Strings.Get("RmPresetLast"), LastRoomWords(p), "MpActionText"),
    };

    /// <summary>"Partida de la noche · Casual 2v2": what "like last time" opens.</summary>
    private static string LastRoomWords(RoomPreset p)
    {
        var size = p.Seats switch { 2 => "1v1", 4 => "2v2", 6 => "3v3", _ => null };
        var kind = p.Competitive ? Strings.Format("RmChipRanked", RoomFormats.KindToken(p.Format))
            : size != null ? Strings.Format("RmChipCasual", size) : Strings.Format("RmChipCasualPlayers", p.Seats);
        return p.Title is { } title ? Strings.Format("RmPresetLastBody", title, kind) : kind;
    }

    private Button BuildPresetCard(RoomPreset preset)
    {
        var button = PresetButton(preset, new Thickness(12, 6, 12, 6));
        button.SetResourceReference(StyleProperty, "RmPresetCard");
        button.Margin = new Thickness(4);
        button.IsEnabled = !_offlineMode;
        button.ToolTip = _offlineMode ? _offlineNeedsInternet : null;
        button.Click += (_, _) => _ = OpenPresetRoomAsync(preset);
        return button;
    }

    private static Button PresetButton(RoomPreset preset, Thickness padding)
    {
        var (title, body, dot) = PresetWords(preset);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Rm(dot), VerticalAlignment = VerticalAlignment.Center });
        var words = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(RoomText(title, "RmHostSize", "RmTextStrong", FontWeights.SemiBold));
        var detail = RoomText(body, "RmSmallSize", "RmTextLabel");
        detail.Margin = new Thickness(0, 1, 0, 0);
        words.Children.Add(detail);
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        var button = new Button { Content = line, Padding = padding };
        AutomationProperties.SetAutomationId(button, "RoomPreset:" + preset.Kind);
        AutomationProperties.SetName(button, title + ", " + body);
        return button;
    }

    private bool _presetOpening;

    /// <summary>
    /// Open a room as a preset says, in the mod being played (else the first one installed), and enter it.
    /// The same checks as "Create room": the launcher's version, a mod to play and a session that outlasts
    /// the match. Answers whether the viewer is in it.
    /// </summary>
    private async Task<bool> OpenPresetRoomAsync(RoomPreset preset)
    {
        var words = PresetWords(preset).Title;
        if (_demoRooms)
        {
            DemoRoomsSay(words);
            return false;
        }
        if (_presetOpening || _session?.Api == null || _getActiveProfile == null || _computeModFingerprint == null) return false;
        if (RefusedForLauncherUpdate("create a room")) return false;
        _presetOpening = true;
        try
        {
            var active = _getActiveProfile();
            var mod = active != null && !string.IsNullOrEmpty(GetInstallPath(active)) ? active : ModRegistry.All.FirstOrDefault(p => !string.IsNullOrEmpty(GetInstallPath(p)));
            if (mod == null)
            {
                await MpAlertOverlay.NoticeAsync(TabRootGrid, Strings.Get("MpNoticeModNotInstalledTitle"), Strings.Get("MpNoticeModNotInstalledBody"), Strings.Get("MpAlertOk"));
                return false;
            }
            if (!await EnsureSessionOutlastsMatchAsync()) return false;
            if (!await EnsureNotInAnotherRoomAsync()) return false;
            var hash = await _computeModFingerprint(mod);
            if (string.IsNullOrEmpty(hash))
            {
                await SayPresetFailedAsync(Strings.Get("MpNoticeModNotInstalledBody"));
                return false;
            }
            var title = preset.Title ?? RoomTitleProposal.Propose(mod.DisplayName, preset.Competitive, preset.Format, QuickMatchTitleMax);
            var rules = LanAutoStartArgs.EffectiveRules(preset.Rules, competitive: false, mod.NoTreatyRules);
            var created = await _session.Api.CreateLobbyAsync(new CreateLobbyRequest
            {
                Title = title, ModId = mod.Id, ModCombinedHash = hash!, MaxPlayers = preset.Seats, SpectatorSlots = 0,
                Password = null, Competitive = preset.Competitive, GameRules = rules,
            });
            DiagnosticLog.Write($"Rooms: '{preset.Kind}' opened {created.Id} ({mod.Id}, {preset.Seats} seats).");
            await EnterCreatedRoomAsync(created, mod.Id, title, preset.Seats, isPrivate: false, created.Competitive, created.SpectatorSlots,
                competitiveDowngraded: preset.Competitive && !created.Competitive,
                gameRules: LanAutoStartArgs.RoomRules(created.GameRules, created.Competitive ? LanAutoStartArgs.Standard : rules, created.Competitive, mod.NoTreatyRules));
            return true;
        }
        catch (LobbyApiException ex) when (CreateLobbyDialog.IsLauncherTooOld(ex))
        {
            await ShowLauncherTooOldAsync(ex);
            return false;
        }
        catch (Exception ex)
        {
            _createdLobbyId = null;
            DiagnosticLog.Write($"Rooms: '{preset.Kind}' could not be opened: {ex.GetType().Name}: {ex.Message}");
            await SayPresetFailedAsync(ex is LobbyApiException api ? CreateLobbyDialog.ServerFullText(api) ?? ex.Message : ex.Message);
            return false;
        }
        finally { _presetOpening = false; }
    }

    private Task SayPresetFailedAsync(string why)
        => MpAlertOverlay.NoticeAsync(TabRootGrid, Strings.Get("RmPresetFailed"), why, Strings.Get("MpAlertOk"));

    // ---- Calling somebody ----

    /// <summary>Whom the preview's "Invite" was pressed for, where nothing is sent.</summary>
    private readonly HashSet<string> _demoInvited = new(StringComparer.Ordinal);

    /// <summary>
    /// "Invite" beside somebody's name: to the room the viewer is in, or, with none, to a casual room for
    /// four opened for it. Never twice to the same person.
    /// </summary>
    private async Task InviteFromRoomsAsync(LobbyHost p)
    {
        if (_demoRooms)
        {
            _demoInvited.Add(p.Id);
            RerenderRoomsFromCache();
            return;
        }
        if (string.IsNullOrEmpty(_session?.CurrentLobbyId) && !await OpenPresetRoomAsync(RoomPresets.Casual)) return;
        SendInvite(p.Id, RoomPeople.NameOf(p));
        RerenderRoomsFromCache();
    }

    private bool InvitedToRoom(string userId) => _demoRooms ? _demoInvited.Contains(userId) : WasInvited(userId);

    // ---- "Tell me when it ends" ----

    /// <summary>What happened to the rooms the viewer asked about, on a card with "Join" when there is a
    /// seat for them.</summary>
    private void TellRoomAlerts(IReadOnlyList<LobbySummary> rooms)
    {
        var news = _roomAlerts.Read(rooms);
        foreach (var n in news) TellRoomAlert(n);
        // The button goes back to asking.
        if (news.Count > 0) RoomAlertsChanged();
    }

    private async void TellRoomAlert(RoomAlertNews n)
    {
        var said = n.Kind == RoomAlertKind.MatchEnds ? RoomEnding.Said((await ReadRoomEndingAsync(n.RoomId, n.Open))?.Result) : null;
        DiagnosticLog.Write($"Rooms: told about {n.RoomId} ({n.Kind}, open={n.Open}, result={said != null}).");
        _showAppToast?.Invoke(RoomAlertToast(n, said, () => _ = JoinByLobbyIdAsync(n.RoomId)));
    }

    /// <summary>How the match of a room ended. The server stores it before it closes the room, but its
    /// answer about a room is kept for three seconds (<c>LIVE_MEMO_MS</c>), so a closed one with no
    /// result is asked once more. It carries none when nobody could read the match, or it was called off.</summary>
    /// <param name="open">The room is known to go on, so there is nothing to wait for.</param>
    private async Task<LobbyLiveResponse?> ReadRoomEndingAsync(string roomId, bool open)
    {
        if (_session?.Api is not { } api) return null;
        try
        {
            var live = await api.GetLobbyLiveAsync(roomId);
            if (live.Result != null || open) return live;
            await Task.Delay(TimeSpan.FromSeconds(3.5));
            return await api.GetLobbyLiveAsync(roomId);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Rooms: the result of {roomId} could not be read: {ex.Message}");
            return null;
        }
    }

    /// <summary>The card of a room's bell (design 151i): who won when it is known, and whether one can go in.</summary>
    internal static AppToast.ToastOptions RoomAlertToast(RoomAlertNews n, RoomEnding.Words? said, Action join)
    {
        var actions = n.Open
            ? new[] { new AppToast.ToastAction(Strings.Get("RmActJoin"), AppToast.ToastButton.Join, join) }
            : Array.Empty<AppToast.ToastAction>();
        var room = Strings.Get(n.Open ? "RmBellOpenBody" : "RmBellClosedBody");
        return new AppToast.ToastOptions(
            n.Open ? AppToast.ToastTone.Ok : AppToast.ToastTone.Neutral, n.Open && said == null ? AppToast.ToastIcon.Swords : AppToast.ToastIcon.Check,
            Strings.Format(n.Kind == RoomAlertKind.MatchEnds ? "RmBellEndedTitle" : "RmBellSeatTitle", n.Title),
            said is { } s ? s.Who + s.After + " " + room : room, actions,
            AutoDismissMs: 15000, PreferDesktop: true, Cause: ToastCause.Answer, ModId: n.ModId, BodyLead: said?.Who, Named: n.Title);
    }
}
