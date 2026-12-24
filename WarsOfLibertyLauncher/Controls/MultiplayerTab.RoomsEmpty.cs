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
/// could come, the three ways of opening a room, and the menu of "Create room", which offers the same
/// three and the dialog with everything.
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
        foreach (var star in new[] { false, false, true, false }) line.ColumnDefinitions.Add(new ColumnDefinition { Width = star ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        var face = BuildAvatarDisc(name, p.AvatarUrl, 26, letterSize: 11);
        line.Children.Add(face);
        if (BadgeInRoom(p, new LobbySummary { MaxPlayers = 2 }) is { } badge)
        {
            var slot = BuildListBadge(badge, 20, "room-free-" + p.Id).Slot;
            slot.VerticalAlignment = VerticalAlignment.Center;
            slot.Margin = new Thickness(7, 0, 0, 0);
            Grid.SetColumn(slot, 1);
            line.Children.Add(slot);
        }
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
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 7, 0) };
        words.Children.Add(first);
        var solo = new LobbySummary { MaxPlayers = 2, Host = p };
        words.Children.Add(_mmSearchers.Any(s => s.UserId == p.Id) ? RoomText(Strings.Get("RmPersonSearching"), "RmCountSize", "RmTextLabel")
            : BuildRoomHostRating(solo, hostIsMe: false) ?? RoomText(Strings.Get("RmPersonFree"), "RmCountSize", "RmTextLabel"));
        Grid.SetColumn(words, 2);
        line.Children.Add(words);
        LinkToProfile(p, face, title);
        var end = BuildInviteEnd(p, 28);
        Grid.SetColumn(end, 3);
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

    /// <summary>"Create room" and the mark that it opens a menu.</summary>
    private static FrameworkElement CreateRoomCaption()
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new TextBlock { Text = Strings.Get("MpRoomsCreate"), VerticalAlignment = VerticalAlignment.Center });
        var mark = SmallArrow();
        mark.Margin = new Thickness(8, 1, 0, 0);
        line.Children.Add(mark);
        return line;
    }

    /// <summary>"Create room" opens its menu: the rooms of one click, and the dialog with everything.</summary>
    private void CreateRoomMenu_Click(object sender, RoutedEventArgs e)
    {
        if (ChromePopups.ConsumeToggleOff(CreateRoomButton)) return;
        // Nothing to choose between without a session: the dialog's own checks answer.
        var menu = BuildCreateRoomMenu();
        ChromePopups.Track(menu, CreateRoomButton);
        menu.IsOpen = true;
    }

    internal Popup BuildCreateRoomMenu()
    {
        var width = TextScale.Widened(290);
        var rows = new StackPanel();
        var popup = new Popup
        {
            PlacementTarget = CreateRoomButton, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
            HorizontalOffset = CreateRoomButton.ActualWidth - width, VerticalOffset = 8,
        };
        void Row(Button button, Action go)
        {
            button.Background = Brushes.Transparent;
            button.BorderBrush = Brushes.Transparent;
            button.SetResourceReference(StyleProperty, "GlassChoiceRow");
            button.Click += (_, _) =>
            {
                popup.IsOpen = false;
                go();
            };
            rows.Children.Add(button);
        }
        foreach (var preset in OfferedPresets())
        {
            var row = PresetButton(preset, new Thickness(9, 3, 9, 3));
            row.MinHeight = 46;
            row.Margin = new Thickness(0, 0, 0, 2);
            Row(row, () => _ = OpenPresetRoomAsync(preset));
        }
        rows.Children.Add(new Border { Height = 1, Margin = new Thickness(8, 2, 8, 4), Background = SocialParts.Hex("#1AFFFFFF") });
        var all = new Button { Content = RoomText(Strings.Get("RmPresetCustom"), "RmHostSize", "MpActionText", FontWeights.SemiBold), MinHeight = 36, Padding = new Thickness(9, 3, 9, 3) };
        AutomationProperties.SetAutomationId(all, "RoomPreset:All");
        AutomationProperties.SetName(all, Strings.Get("RmPresetCustom"));
        Row(all, () => CreateRoomButton_Click(CreateRoomButton, new RoutedEventArgs()));
        popup.Child = new Border
        {
            Width = width, Padding = new Thickness(6), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = rows,
            Background = SocialParts.Hex("#16263E"), BorderBrush = Rm("WindowSecondaryRim"),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = .6 },
        };
        return popup;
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
        foreach (var n in news)
        {
            DiagnosticLog.Write($"Rooms: told about {n.RoomId} ({n.Kind}, open={n.Open}).");
            var actions = n.Open
                ? new[] { new AppToast.ToastAction(Strings.Get("RmActJoin"), AppToast.ToastButton.Join, () => _ = JoinByLobbyIdAsync(n.RoomId)) }
                : Array.Empty<AppToast.ToastAction>();
            _showAppToast?.Invoke(new AppToast.ToastOptions(
                n.Open ? AppToast.ToastTone.Ok : AppToast.ToastTone.Neutral, n.Open ? AppToast.ToastIcon.Swords : AppToast.ToastIcon.Check,
                Strings.Format(n.Kind == RoomAlertKind.MatchEnds ? "RmBellEndedTitle" : "RmBellSeatTitle", n.Title),
                Strings.Get(n.Open ? "RmBellOpenBody" : "RmBellClosedBody"), actions,
                AutoDismissMs: 15000, PreferDesktop: true, Cause: ToastCause.Answer, ModId: n.ModId));
        }
        // The panel's bell goes back to asking.
        if (news.Count > 0) RerenderRoomsFromCache();
    }
}
