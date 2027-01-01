using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// With which copy of the mod you play (design 172). A player with two folders of the same mod could not
/// tell which one the room would open, and one of the two may be the one with the observer maps. The
/// version's chip says it and, while the room waits, opens the list of them.
///
/// <para>Multiplayer always plays the ACTIVE copy, so choosing one here is the Library's own switch
/// (<c>_switchActiveCopy</c>), which works on the mod chosen in the Library: with another one there the
/// list is read and not pressed, as when a room is created.</para>
/// </summary>
public partial class MultiplayerTab
{
    private Popup? _roomCopies;

    /// <summary>Only a room that waits changes copy: from the countdown on, a game is being opened.</summary>
    private bool RoomCopyCanChange => CurrentRoomStage() == RoomStage.Room && _matchPhase == MatchPhase.Lobby;

    /// <summary>The copies of the room's mod, unread, in an order that does not change with the one in use;
    /// empty with a single copy.</summary>
    private IReadOnlyList<RoomCopy> RoomCopiesNow()
    {
        if (_demoRoomSample != null) return _demoRoomSample.Copies;
        if (_config == null || ModRegistry.Find(_currentLobbyModId ?? "") is not { } profile) return Array.Empty<RoomCopy>();
        var info = BuildCopyInfo(profile);
        if (!info.HasMultiple) return Array.Empty<RoomCopy>();
        var state = Cfg().GetState(profile.Id);
        return info.Copies.Select(c =>
            {
                var other = c.IsActive ? null : state.OtherInstalls.FirstOrDefault(o => o.Id == c.InstallId);
                return new RoomCopy(c.InstallId, c.Label, (c.IsActive ? state.LastKnownVersion : other?.LastKnownVersion) ?? "",
                    (c.IsActive ? state.InstallPath : other?.InstallPath) ?? "", c.IsActive);
            })
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private void RefreshRoomCopyChip(LobbyWindow w, string modName, string version)
    {
        var active = RoomCopiesNow().FirstOrDefault(c => c.Active);
        // One copy: the chip is the one of always.
        w.RoomVersionChip.Visibility = modName.Length > 0 && active == null ? Visibility.Visible : Visibility.Collapsed;
        w.RoomCopyChip.Visibility = modName.Length > 0 && active != null ? Visibility.Visible : Visibility.Collapsed;
        if (active == null) { CloseRoomCopies(); return; }

        w.RoomCopyMod.Text = modName;
        w.RoomCopyVersion.Text = version;
        w.RoomCopyVersion.Visibility = version.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        w.RoomCopyLabel.Text = Strings.Get("RoomCopyLabel");
        w.RoomCopyName.Text = active.Name;
        var opens = RoomCopyCanChange;
        w.RoomCopyArrow.Visibility = opens ? Visibility.Visible : Visibility.Collapsed;
        w.RoomCopyChip.Focusable = opens;
        w.RoomCopyChip.Cursor = opens ? Cursors.Hand : Cursors.Arrow;
        w.RoomCopyChip.ToolTip = TooltipHelper.Wrap(active.Folder);
        AutomationProperties.SetName(w.RoomCopyChip, $"{modName} {version}, {Strings.Get("RoomCopyLabel")} {active.Name}");
        if (!opens) CloseRoomCopies();
    }

    private void CloseRoomCopies()
    {
        if (_roomCopies is { } open) open.IsOpen = false;
    }

    private async void OpenRoomCopies()
    {
        if (_lobbyWindow is not { } w || !RoomCopyCanChange || ChromePopups.ConsumeToggleOff(w.RoomCopyChip)) return;
        var copies = RoomCopiesNow();
        if (copies.Count == 0) return;

        var rows = new StackPanel();
        var card = new Border
        {
            Width = TextScale.Widened(404), Padding = new Thickness(8, 12, 8, 8), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            Background = SocialParts.Hex("#15233A"), BorderBrush = SocialParts.Hex("#5796B9EB"), Focusable = true, FocusVisualStyle = null, Child = rows,
        };
        AutomationProperties.SetName(card, Strings.Get("RoomCopyTitle"));
        var popup = new Popup
        {
            PlacementTarget = w.RoomCopyChip, Placement = PlacementMode.Bottom, VerticalOffset = 6, StaysOpen = false, AllowsTransparency = true,
            Child = Shaded(card, new DropShadowEffect { BlurRadius = 34, ShadowDepth = 14, Direction = 270, Opacity = .6 }),
        };
        card.PreviewKeyDown += (_, k) =>
        {
            if (k.Key != Key.Escape) return;
            k.Handled = true;
            popup.IsOpen = false;
            w.RoomCopyChip.Focus();
        };
        ChromePopups.Track(popup, w.RoomCopyChip);
        popup.Closed += (_, _) => { if (ReferenceEquals(_roomCopies, popup)) _roomCopies = null; };
        _roomCopies = popup;
        Fill();
        popup.Opened += (_, _) => Dispatcher.BeginInvoke(() => FocusIn(card, "RoomCopy:" + copies.First(c => c.Active).InstallId), DispatcherPriority.Input);
        popup.IsOpen = true;

        if (copies.All(c => c.Check != null)) return;
        var read = await ReadRoomCopiesAsync(copies);
        if (!popup.IsOpen) return;
        copies = read;
        var focused = card.IsKeyboardFocusWithin;
        Fill();
        if (focused) FocusIn(card, "RoomCopy:" + copies.First(c => c.Active).InstallId);

        void Fill()
        {
            rows.Children.Clear();
            var title = SocialParts.Text(Strings.Get("RoomCopyTitle"), "RmRowNameSize", "#FFFFFF", strong: true);
            title.Margin = new Thickness(10, 0, 10, 4);
            rows.Children.Add(title);
            var mine = RoomModIsTheLibrarys();
            foreach (var copy in copies) rows.Children.Add(BuildRoomCopy(copy, mine, () => { popup.IsOpen = false; _ = ChooseRoomCopyAsync(copy); }));
            if (mine) return;
            var why = SocialParts.Text(Strings.Get("RoomCopyNotHere"), "RmSmallSize", "#A8BCD2");
            why.TextWrapping = TextWrapping.Wrap;
            why.Margin = new Thickness(10, 8, 10, 4);
            rows.Children.Add(why);
        }
    }

    /// <summary>The switch works on the mod chosen in the Library and on no other.</summary>
    private bool RoomModIsTheLibrarys()
        => _demoRoomSample != null || string.Equals(_getActiveProfile?.Invoke()?.Id, _currentLobbyModId, StringComparison.OrdinalIgnoreCase);

    /// <summary>One copy: its name and version, where it is and what it is good for.</summary>
    internal static Button BuildRoomCopy(RoomCopy copy, bool canSwitch, Action choose)
    {
        var mark = new Ellipse
        {
            Width = 16, Height = 16, Margin = new Thickness(0, 2, 11, 0), VerticalAlignment = VerticalAlignment.Top,
            Stroke = SocialParts.Hex(copy.Active ? "#5AA2F5" : "#99A8BCD2"), StrokeThickness = copy.Active ? 5 : 1.5, Fill = copy.Active ? Brushes.White : Brushes.Transparent,
        };
        var head = new DockPanel();
        var version = SocialParts.Text(copy.Version, "RmSmallSize", "#A8BCD2", strong: true);
        version.FontFamily = MonoFont;
        version.Margin = new Thickness(9, 0, 0, 0);
        DockPanel.SetDock(version, Dock.Right);
        head.Children.Add(version);
        head.Children.Add(SocialParts.Text(copy.Name, "RmRowNameSize", copy.OtherVersion ? "#A8BCD2" : "#FFFFFF", strong: true));
        var folder = SocialParts.Text(copy.Folder, "RmSmallSize", "#8C9CB1");
        folder.Margin = new Thickness(0, 3, 0, 3);
        var says = SocialParts.Text(copy.Says(), "RmButtonSize", copy.OtherVersion ? "#F6D9AE" : "#C3D2E5");
        says.TextWrapping = TextWrapping.Wrap;
        var words = new StackPanel { Children = { head, folder, says } };
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(mark);
        Grid.SetColumn(words, 1);
        line.Children.Add(words);

        var free = canSwitch && copy.CanPick;
        var row = new Button
        {
            Content = line, Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 4, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            // The one in use takes the focus too, so the keyboard lands on it, and pressing it does nothing.
            Focusable = free || copy.Active, IsHitTestVisible = free, Cursor = free ? Cursors.Hand : Cursors.Arrow,
            Background = copy.Active ? SocialParts.Hex("#382F7FE0") : Brushes.Transparent, BorderBrush = copy.Active ? SocialParts.Hex("#8C5AA2F5") : Brushes.Transparent,
        };
        row.SetResourceReference(FrameworkElement.StyleProperty, "GlassChoiceRow");
        AutomationProperties.SetAutomationId(row, "RoomCopy:" + copy.InstallId);
        AutomationProperties.SetName(row, $"{copy.Name} {copy.Version}. {copy.Says()}");
        // The style lights up under the mouse only.
        row.IsKeyboardFocusedChanged += (_, _) => row.BorderBrush = row.IsKeyboardFocused ? SocialParts.Hex("#8FC7FF")
            : copy.Active ? SocialParts.Hex("#8C5AA2F5") : Brushes.Transparent;
        row.Click += (_, _) => { if (free) choose(); };
        return row;
    }

    /// <summary>What each folder holds, read off the UI thread: the maps, the helper's DLL beside ITS game and
    /// its fingerprint against the room's.</summary>
    private async Task<IReadOnlyList<RoomCopy>> ReadRoomCopiesAsync(IReadOnlyList<RoomCopy> copies)
    {
        if (_config == null || ModRegistry.Find(_currentLobbyModId ?? "") is not { } profile) return copies;
        var room = _session?.CurrentLobbyId;
        var hash = _lastBrowserList?.FirstOrDefault(l => l.Id == room)?.ModCombinedHash;
        // The config is read here; the folders are not.
        var games = copies.Select(c => GameLauncher.Find(_config, c.Folder, profile, trustConfigCache: false)).ToList();
        return await Task.Run(async () =>
        {
            var hashes = new List<string?>();
            foreach (var copy in copies)
            {
                try { hashes.Add((await ModHashService.FingerprintAsync(profile, copy.Folder)).CombinedHash); }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"RoomCopies: could not fingerprint '{copy.Folder}': {ex.Message}");
                    hashes.Add(null);
                }
            }
            // Before the list knows of this room, the copy we were let in with stands for it.
            if (string.IsNullOrWhiteSpace(hash)) hash = copies.Select((c, i) => c.Active ? hashes[i] : null).FirstOrDefault(h => h != null);
            return (IReadOnlyList<RoomCopy>)copies.Select((c, i) => c with
            {
                Check = new RoomCopyCheck(ObserverMaps.In(c.Folder), EntryFor(LanHelperService.Probe(games[i]), games[i]),
                    hashes[i] != null && string.Equals(hashes[i], hash, StringComparison.OrdinalIgnoreCase)),
            }).ToList();
        });
    }

    private async Task ChooseRoomCopyAsync(RoomCopy copy)
    {
        if (_demoRoomSample != null || _switchActiveCopy == null || !RoomCopyCanChange || !RoomModIsTheLibrarys()) return;
        var profileId = _currentLobbyModId!;
        try { await _switchActiveCopy(copy.InstallId); }
        catch (Exception ex) { DiagnosticLog.Write($"RoomCopies: switching to '{copy.Folder}' failed: {ex.Message}"); }
        // With an operation under way or the game open it says so itself and changes nothing.
        if (!string.Equals(Cfg().GetState(profileId).InstallPath, copy.Folder, StringComparison.OrdinalIgnoreCase)) return;
        DiagnosticLog.Write($"RoomCopies: the room now plays with '{copy.Folder}'");
        if (_lobbyWindow == null) return;
        AppendChatSystem(Strings.Format("RoomCopyNow", copy.Name));
        // The helper goes in each folder: looked at again as on the way in.
        (_lanHelperCheckedLobby, _lanHelperReadLobby, _lanAutoSent) = (null, null, null);
        RefreshRoomLanEntry();
        RefreshRoomView();
        QueueLanHelperCheck();
    }
}
