using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// One row of the rooms list, as design 150 draws it: the mod's icon, the room's name over its chips and
/// its age, the host over their rating, a face or a gap for every seat, what the room means for the viewer,
/// the ping to the host (when the server publishes it) and ONE action. What the action is and which heading
/// the row sits under come from <see cref="RoomActionRule"/>, so they cannot disagree. Which of those fit
/// comes from <see cref="Services.RoomsTableLayout"/>. A click opens the room under its row
/// (MultiplayerTab.RoomOpen.cs) and a double click presses the row's button.
/// </summary>
public partial class MultiplayerTab
{
    private static Brush Rm(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>I host this room, or I am in it.</summary>
    private bool IsMyRoom(LobbySummary lobby)
    {
        if (string.Equals(lobby.Id, _session?.CurrentLobbyId, StringComparison.Ordinal)) return true;
        if (_demoRooms) return lobby.Host?.Id == DemoViewerId || lobby.Members?.Any(m => m.Id == DemoViewerId) == true;
        var me = _session?.CurrentUser;
        if (me == null || lobby.Host == null) return false;
        return (!string.IsNullOrEmpty(lobby.Host.Id) && string.Equals(lobby.Host.Id, me.Id, StringComparison.Ordinal))
            || (!string.IsNullOrEmpty(lobby.Host.DiscordUsername)
                && string.Equals(lobby.Host.DiscordUsername, me.DiscordUsername, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Everything <see cref="RoomActionRule"/> needs about one room.</summary>
    private RoomRowFacts RoomFactsOf(LobbySummary lobby)
    {
        var seats = RoomFormats.SeatsOf(lobby.MaxPlayers, lobby.SpectatorSlots, lobby.CurrentPlayers, lobby.SpectatorsPresent);
        var installed = RoomModInstalled(lobby.ModId);
        var mine = IsMyRoom(lobby);
        // A room the queue opened is for the two it matched: to anybody else it is taken.
        var offer = lobby.Matchmaking && !mine ? RoomOffer.Full : RoomFormats.OfferFor(seats);
        return new RoomRowFacts(
            mine,
            lobby.Status == "in_game",
            offer,
            installed,
            installed && RoomVersionDiffers(lobby),
            ShutOut: IsShutOut(lobby));
    }

    /// <summary>The mod is here. The rooms preview answers from its sample instead of the disk.</summary>
    private bool RoomModInstalled(string modId)
        => _demoRooms ? RoomListDemoData.IsInstalled(modId) : IsModInstalledLocally(modId);

    // ---- "Other version": the room's fingerprint against my copy's, worked out once per mod ----

    /// <summary>My copy's fingerprint per mod, keyed by the install it was read from so a copy
    /// switch is a new answer. Null while it is being worked out, or when it could not be.</summary>
    private readonly Dictionary<string, (string Path, string? Hash)> _roomModHashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _roomModHashesPending = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether my copy is KNOWN to be another version of the room's mod. Unknown is false: a row
    /// never says "other version" about a fingerprint it has not read. The first ask starts the
    /// read off the UI thread and the list repaints when it lands, once per mod, never per row.
    /// </summary>
    private bool RoomVersionDiffers(LobbySummary lobby)
    {
        if (_demoRooms) return RoomListDemoData.VersionDiffers(lobby.Id);
        if (string.IsNullOrWhiteSpace(lobby.ModCombinedHash)) return false;
        var mine = KnownModHash(lobby.ModId);
        return mine != null && !string.Equals(mine, lobby.ModCombinedHash, StringComparison.OrdinalIgnoreCase);
    }

    private string? KnownModHash(string modId)
    {
        if (_computeModFingerprint == null) return null;
        var profile = ModRegistry.Find(modId);
        if (profile == null) return null;
        string path;
        try { path = GetInstallPath(profile) ?? ""; }
        catch { return null; }
        if (_roomModHashes.TryGetValue(modId, out var known) && string.Equals(known.Path, path, StringComparison.OrdinalIgnoreCase))
            return known.Hash;
        if (_roomModHashesPending.Add(modId)) _ = ReadModHashAsync(profile, path);
        return null;
    }

    private async Task ReadModHashAsync(ModProfile profile, string path)
    {
        string? hash = null;
        try { hash = await _computeModFingerprint!(profile); }
        catch (Exception ex) { DiagnosticLog.Write($"Rooms: could not fingerprint '{profile.Id}' for the version chip: {ex.Message}"); }
        _roomModHashesPending.Remove(profile.Id);
        _roomModHashes[profile.Id] = (path, string.IsNullOrWhiteSpace(hash) ? null : hash);
        // Statistics can now offer "only yours".
        if (hash != null) QueueStatsRender();
        // The quick match card can now say who waits — or that nobody does.
        RenderQuickCard();
        // A searcher of this mod may have been waiting for this answer to earn his card.
        if (_mmSearchersSeeded) MaybeNotifySearchers(_mmSearchers);
        // Only a hash that could change a row is worth a repaint.
        if (hash != null && _lastBrowserList?.Any(l => string.Equals(l.ModId, profile.Id, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(l.ModCombinedHash)) == true)
            RerenderRoomsFromCache();
    }

    // ---- The row ----

    /// <summary>One column of the rooms table, the same for the headings and for every row.</summary>
    private static ColumnDefinition RoomColumnDefinition(Services.RoomColumnSpec spec)
    {
        // A fixed width, or a share of what the fixed ones leave. A share's MinWidth is the
        // design's `minmax`; Room's stays 0 so its text ellipsises rather than pushing the
        // fixed columns off the edge of a list that does not scroll sideways.
        var column = new ColumnDefinition
        {
            Width = spec.FixedWidth is double w ? new GridLength(w) : new GridLength(spec.Star, GridUnitType.Star),
        };
        if (spec.FixedWidth == null && spec.MinWidth > 0) column.MinWidth = spec.MinWidth;
        return column;
    }

    /// <summary>The table's columns with its gap between them as columns of their own, so a cell never
    /// carries a margin that would have to agree with its heading's.</summary>
    private Grid BuildRoomGrid()
    {
        var grid = new Grid();
        for (var i = 0; i < _roomTable.Columns.Count; i++)
        {
            if (i > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_roomTable.Gap) });
            grid.ColumnDefinitions.Add(RoomColumnDefinition(_roomTable.Columns[i]));
        }
        return grid;
    }

    /// <summary>Puts a cell under its heading. A column the table has no room for takes its cell with it.</summary>
    private void PlaceRoomCell(Grid grid, Services.RoomColumn column, UIElement cell)
    {
        for (var i = 0; i < _roomTable.Columns.Count; i++)
        {
            if (_roomTable.Columns[i].Column != column) continue;
            Grid.SetColumn(cell, 2 * i);
            grid.Children.Add(cell);
            return;
        }
    }

    /// <summary>The brush keys of a group (design 104a): its colour, its text, a row's rim and tint.</summary>
    internal static (string Dot, string Text, string Rim, string Tint) RoomGroupBrushes(RoomGroup group) => group switch
    {
        RoomGroup.CanEnter => ("RmGroupOpen", "RmGroupOpenText", "RmGroupOpenRim", "RmRowTintOpen"),
        RoomGroup.InGame => ("RmGroupLive", "RmGroupLiveText", "RmGroupLiveRim", "RmRowTintLive"),
        _ => ("RmGroupOff", "RmGroupOffText", "RmGroupOffRim", "RmRowTintOff"),
    };

    /// <summary>
    /// A heading over one of the three groups (PUEDES ENTRAR / EN PARTIDA / NO DISPONIBLES): a dot and the
    /// name in the group's colour and how many rooms it holds. The first one's line also carries the
    /// columns' titles, on the rows' own columns, so the list needs no bar of headings; the others end in a
    /// rule.
    /// </summary>
    private FrameworkElement BuildRoomGroupHeading(RoomGroup group, int count, bool first)
    {
        var keys = RoomGroupBrushes(group);
        var titled = first && !_roomTable.TwoColumns;
        var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Rm(keys.Dot), VerticalAlignment = VerticalAlignment.Center });
        var words = RoomText(Strings.Get(RoomActionRule.GroupKey(group)), "RmCountSize", keys.Text, FontWeights.Bold);
        words.Margin = new Thickness(8, 0, 0, 0);
        name.Children.Add(words);
        var number = RoomText(count.ToString(Strings.Culture), "RmSmallSize", "RmGroupCount", FontWeights.SemiBold, mono: true);
        number.Margin = new Thickness(8, 0, 0, 0);
        name.Children.Add(number);

        var line = titled ? BuildRoomGrid() : new Grid();
        line.Tag = "RoomGroup:" + group;
        if (titled)
        {
            // The rows' own 10 of padding; the name starts 8 before the icon, as the design draws it.
            line.Margin = new Thickness(10, 0, 10, 5);
            name.Margin = new Thickness(-8, 0, 0, 0);
            Grid.SetColumnSpan(name, 3);
            line.Children.Add(name);
            foreach (var (column, key) in new[]
                     {
                         (Services.RoomColumn.Host, "RmColHost"), (Services.RoomColumn.Players, "RmColPlayers"),
                         (Services.RoomColumn.Ping, "RmColPing"),
                     })
            {
                var title = RoomText(Strings.Get(key), "RmHeadingSize", "RmGroupCount", FontWeights.SemiBold);
                PlaceRoomCell(line, column, title);
            }
            return RoomsFlowPanel.Full(line);
        }
        line.Margin = new Thickness(2, first ? 0 : 4, 2, 5);
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.Children.Add(name);
        var rule = new Border { Height = 1, Background = Rm("RmGroupRule"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(rule, 1);
        line.Children.Add(rule);
        return RoomsFlowPanel.Full(line);
    }

    /// <summary>A line of the list: its size from a scaled token, its colour from a brush key, cut with an
    /// ellipsis rather than by its cell.</summary>
    private static TextBlock RoomText(string text, string sizeKey, string brushKey, FontWeight? weight = null, bool mono = false)
    {
        var tb = new TextBlock
        {
            Text = text, Foreground = Rm(brushKey), FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        if (mono) tb.FontFamily = MonoFont;
        tb.SetResourceReference(TextBlock.FontSizeProperty, sizeKey);
        ModDialogChrome.SetTightLine(1.2, tb);
        return tb;
    }

    /// <summary>One room. The name is kept for the tests that reach it by reflection.</summary>
    private Border BuildRoomCard(LobbySummary lobby, int rowIndex)
    {
        var facts = RoomFactsOf(lobby);
        var action = RoomActionRule.Decide(facts);
        var mine = action == RoomAction.OpenMine;
        var open = !string.IsNullOrEmpty(lobby.Id) && lobby.Id == _openRoomId;
        // A player searching in the queue, drawn as a room of one waiting player (Matchmaking.cs).
        var searcher = (lobby as QueueSearcherRow)?.Searcher;
        var group = RoomGroupBrushes(RoomActionRule.GroupOf(action));
        var people = PeopleOf(lobby);
        _roomTicks[lobby.Id] = new();

        // The card's face comes from the style; the group's colour is its rim and a tint that fades out
        // to the right. The viewer's own room swaps the rim for a white ring, and an open one wears the
        // blue that goes on around its panel. The content's margin gives the difference back, so nothing
        // in the row moves.
        var rim = open ? 2 : mine ? 1.5 : 1;
        var card = new Border
        {
            Style = (Style)FindResource("RmRowCard"),
            MinHeight = RoomRowHeight,
            Margin = new Thickness(0, 0, 0, open ? 0 : RoomRowSpacing),
            BorderBrush = Rm(open ? "RmOpenRim" : mine ? "RmRowMineRing" : group.Rim),
            BorderThickness = open ? new Thickness(2, 2, 2, 0) : new Thickness(rim),
            CornerRadius = open ? new CornerRadius(12, 12, 0, 0) : new CornerRadius(12),
            Tag = lobby,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        AutomationProperties.SetAutomationId(card, "RoomRow:" + lobby.Id);
        var inner = open ? new CornerRadius(10, 10, 0, 0) : new CornerRadius(12 - rim);
        var layers = new Grid();
        layers.Children.Add(new Border { CornerRadius = inner, Background = Rm(group.Tint), IsHitTestVisible = false, Tag = "RoomTint" });
        // The light along the top edge, kept clear of the rounded corners.
        if (!open) layers.Children.Add(new Border { Height = 1, Margin = new Thickness(11, 0, 11, 0), VerticalAlignment = VerticalAlignment.Top, Background = Rm("RmRowEdgeLight"), IsHitTestVisible = false });
        var wash = new Border { CornerRadius = inner, Background = Rm("RmRowHoverWash"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        layers.Children.Add(wash);
        var flashWash = new Border { CornerRadius = inner, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        layers.Children.Add(flashWash);
        card.MouseEnter += (_, _) => wash.Visibility = Visibility.Visible;
        card.MouseLeave += (_, _) => wash.Visibility = Visibility.Collapsed;

        // The design's 4 / 10 of padding, less the rim.
        var grid = BuildRoomGrid();
        grid.VerticalAlignment = VerticalAlignment.Center;
        grid.Margin = new Thickness(10 - rim, RowPaddingY - rim, 10 - rim, open ? RowPaddingY : RowPaddingY - rim);

        // === ICON ===
        var profile = ModRegistry.Find(lobby.ModId);
        var icon = new Border
        {
            Width = RoomIconSize,
            Height = RoomIconSize,
            CornerRadius = new CornerRadius(8),
            BorderBrush = Rm("RmIconRim"),
            ToolTip = profile == null ? null : TooltipHelper.Wrap(profile.DisplayName),
            BorderThickness = new Thickness(1),
            Background = ResolveRoomModIcon(profile) ?? Rm("MpField"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // The mod's page in the Library; the rest of the row goes on opening the room.
        if (!_demoRooms && profile != null && MayOpenMod(profile.Id))
            LinkTo(icon, "RoomMod:" + lobby.Id, Strings.Format("LinkMod", profile.DisplayName), () => OpenModPage(profile.Id));
        PlaceRoomCell(grid, RoomColumn.Icon, icon);

        PlaceRoomCell(grid, RoomColumn.Room, BuildRoomNameCell(lobby, searcher, facts, open));
        PlaceRoomCell(grid, RoomColumn.Host, BuildRoomHostCell(lobby, card));
        PlaceRoomCell(grid, RoomColumn.Players, BuildRoomSeatsCell(lobby, people, facts.InGame));
        // To this host over Radmin, only when the server publishes hosts' addresses. My own room has none.
        if (_roomTable.Has(RoomColumn.Ping) && searcher == null && !IsHostedByMe(lobby))
            PlaceRoomCell(grid, RoomColumn.Ping, BuildHostPingCell(lobby));
        PlaceRoomCell(grid, RoomColumn.Action, searcher != null ? BuildSearcherAction(searcher, action) : BuildRoomAction(lobby, action));

        if (_roomIdsSeeded && !string.IsNullOrEmpty(lobby.Id) && !_knownRoomIds.Contains(lobby.Id))
            FlashNewRoom(flashWash);
        if (!string.IsNullOrEmpty(lobby.Id)) _knownRoomIds.Add(lobby.Id);

        layers.Children.Add(grid);
        card.Child = layers;
        if (open) RoomsFlowPanel.Full(card);
        return card;
    }

    /// <summary>The arrow of something that opens, 9 wide.</summary>
    private static System.Windows.Shapes.Path SmallArrow() => new()
    {
        Data = Geometry.Parse("M1 1l3.5 3.5L8 1"), Width = 9, Height = 6, Stroke = Rm("RmTextLabel"), StrokeThickness = 1.6,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
    };

    /// <summary>The name with the arrow that says the row opens, over the chips and the room's age.</summary>
    private FrameworkElement BuildRoomNameCell(LobbySummary lobby, QueueSearcher? searcher, RoomRowFacts facts, bool open)
    {
        var words = searcher == null ? lobby.Title : facts.Mine ? Strings.Get("MmRowTitleMine") : Strings.Format("MmRowTitle", RoomPeople.NameOf(lobby.Host));
        var name = RoomText(words, "RmRowNameSize", "RmTextStrong", FontWeights.SemiBold);
        var arrow = SmallArrow();
        arrow.Margin = new Thickness(8, 1, 1, 0);
        if (open)
        {
            arrow.RenderTransformOrigin = new Point(.5, .5);
            arrow.RenderTransform = new RotateTransform(180);
        }
        // A star and an Auto in a grid that hugs its content: the name is cut before the arrow, and the
        // arrow stands right after a short one.
        var title = new Grid();
        title.ColumnDefinitions.Add(new ColumnDefinition());
        title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        title.Children.Add(name);
        Grid.SetColumn(arrow, 1);
        title.Children.Add(arrow);
        // The keyboard's way in. The pointer has the whole row (OnRoomsListClick), which this would
        // otherwise answer a second time.
        var opener = new Button { Content = title, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
        opener.SetResourceReference(FrameworkElement.StyleProperty, "MpBareButton");
        AutomationProperties.SetAutomationId(opener, "RoomOpen:" + lobby.Id);
        AutomationProperties.SetName(opener, Strings.Format(open ? "RmCloseRow" : "RmOpenRow", words));
        opener.Click += (_, _) => ToggleRoom(lobby.Id);

        // ONE line of chips. A WrapPanel in a 20-px clip: a chip that does not fit wraps onto a
        // line nobody sees, so it leaves WHOLE rather than cut in half.
        var chips = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var chip in searcher != null ? SearcherChipsOf(searcher, facts) : RoomChipsOf(lobby, facts)) chips.Children.Add(chip);
        if (searcher == null && !facts.InGame && RoomAgeFormat.ParseCreatedUtc(lobby.CreatedAt) is DateTime opened)
        {
            var age = RoomText("", "RmCountSize", "RmTextLabel");
            age.Margin = new Thickness(2, 0, 0, 0);
            age.Tag = "RoomAge";
            RoomTick(lobby.Id, () => age.Text = RoomAgeText(DateTime.UtcNow - opened));
            // As tall as a chip, so the line it is on stays one line high.
            chips.Children.Add(new Border { Height = ChipHeight, Child = age });
        }
        // The gap over the chips is its own box, not a margin: a box that clips and has a margin loses a
        // pixel at 125 %, which here was the bottom line of every chip (LayoutAudit's EDGE).
        var chipLine = new Grid { ClipToBounds = true, Height = ChipHeight };
        chipLine.Children.Add(chips);

        var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        cell.Children.Add(opener);
        cell.Children.Add(new Border { Height = 2 });
        cell.Children.Add(chipLine);
        return cell;
    }

    /// <summary>"4 min ago", or "just opened" in its first minute.</summary>
    internal static string RoomAgeText(TimeSpan age)
        => age < TimeSpan.FromMinutes(1) ? Strings.Get("RmAgeNew") : Strings.Format("MpActivityAgo", RoomAgeFormat.Coarse(age));

    /// <summary>The host: the photo with its badge, then the name over the rating.</summary>
    private FrameworkElement BuildRoomHostCell(LobbySummary lobby, Border card)
    {
        var isMe = IsHostedByMe(lobby);
        var hostName = RoomPeople.NameOf(lobby.Host);
        var cell = new Grid { VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cell.ColumnDefinitions.Add(new ColumnDefinition());
        var face = BuildAvatarDisc(hostName, lobby.Host?.AvatarUrl, HostAvatarSize);
        var badge = BuildRoomHostBadge(lobby);
        if (badge is { } worn) LightBadgeOnHover(card, worn.Slot, worn.Lit);
        // The badge's place is kept on every row, so the names line up whether a host wears one or not.
        var ranked = RankedFace.Build(face, HostAvatarSize, badge?.Slot, HostBadgeWidth, keep: _hostBadges);
        cell.Children.Add(ranked);

        var name = RoomText(isMe ? Strings.Get("RmHostYou") : hostName, "RmHostSize", "RmTextHost", FontWeights.SemiBold);
        var nameLine = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        nameLine.ColumnDefinitions.Add(new ColumnDefinition());
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameLine.Children.Add(name);
        if (IsFriendInRooms(lobby.Host?.Id))
        {
            var mark = BuildFriendMark();
            Grid.SetColumn(mark, 1);
            nameLine.Children.Add(mark);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(RankBadgeArt.GapInColumn(HostBadgeWidth, HostFaceGap), 0, 0, 0) };
        words.Children.Add(nameLine);
        if (BuildRoomHostRating(lobby, isMe) is { } rating)
        {
            rating.Margin = new Thickness(0, 2, 0, 0);
            words.Children.Add(rating);
        }
        Grid.SetColumn(words, 1);
        cell.Children.Add(words);
        // The host's photo and name open their profile (the row's action keeps its own button).
        if (!_demoRooms && lobby.Host is { } h)
        {
            AttachProfileLink(ranked, h.Id, hostName, h.DiscordUsername, h.AvatarUrl);
            AttachProfileLink(name, h.Id, hostName, h.DiscordUsername, h.AvatarUrl);
        }
        return cell;
    }

    /// <summary>
    /// A face for everybody in and a dashed circle for every gap, over "1/2 · 1 to go". The seats the table
    /// has no room to draw are one "+N"; the count under them is always the whole of it.
    /// </summary>
    private FrameworkElement BuildRoomSeatsCell(LobbySummary lobby, RoomPeople people, bool inGame)
    {
        var faces = new StackPanel { Orientation = Orientation.Horizontal, Tag = "RoomSeats" };
        // Nobody walks into a match, so its free seats to observe are not offered.
        var toWatch = inGame ? 0 : people.FreeToWatch;
        var plan = people.Watching + toWatch == 0 ? new RoomSeatsPlan(Math.Min(people.Seats, _roomTable.Faces), 0, 3, 0, 0)
            : RoomSeatsPlan.For(PlayersColumn, people.Seats, _roomTable.Faces, people.Watching, toWatch, TextScale.CurrentFactor);
        var shown = plan.Faces;
        for (var i = 0; i < shown; i++)
        {
            FrameworkElement seat;
            string tip;
            if (i < people.Players.Count)
            {
                var p = people.Players[i];
                var name = RoomPeople.NameOf(p);
                seat = BuildAvatarDisc(name, p.AvatarUrl, SeatSize, letterSize: SeatLetter);
                tip = p.Id == lobby.Host?.Id && lobby is not QueueSearcherRow ? Strings.Format("RmSeatHost", name) : name;
            }
            else if (i < people.Seated)
            {
                seat = BuildUnknownFace(SeatSize);
                tip = Strings.Get("RmSeatUnknown");
            }
            else
            {
                seat = BuildFreeSeat(SeatSize);
                tip = Strings.Get("RmSeatFree");
            }
            seat.ToolTip = TooltipHelper.Wrap(tip);
            seat.Margin = new Thickness(i == 0 ? 0 : plan.Gap, 0, 0, 0);
            faces.Children.Add(seat);
        }
        if (people.Seats > shown)
        {
            var more = RoomText("+" + (people.Seats - shown), "RmCountSize", "RmTextLabel", FontWeights.SemiBold, mono: true);
            more.Margin = new Thickness(5, 0, 0, 0);
            faces.Children.Add(more);
        }
        if (people.Watching + toWatch > 0) AddWatchers(faces, people, plan);
        var count = $"{people.Seated}/{people.Seats}";
        var missing = inGame ? 0 : people.Free;
        var line = RoomText(missing switch
            {
                0 => count,
                1 => count + " · " + Strings.Get("RmMissingOne"),
                _ => count + " · " + Strings.Format("RmMissingMany", missing),
            }, "RmCountSize", missing == 1 ? "RmTextGreen" : "MpTextSecondary", FontWeights.SemiBold);
        if (missing == 0 && people.Watching + toWatch > 0) SayWhoWatches(line, count, people.Watching, toWatch);
        line.Margin = new Thickness(0, 4, 0, 0);
        line.Tag = "RoomCount";
        var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        cell.Children.Add(faces);
        cell.Children.Add(line);
        return cell;
    }

    /// <summary>The width of the players' column, which the faces and the words under them share.</summary>
    private double PlayersColumn => _roomTable.Columns.First(c => c.Column == RoomColumn.Players).FixedWidth ?? 88;

    /// <summary>After a line, who observes (an eye on each photo) and a dashed circle with the eye for each
    /// seat that is still free to observe (design 172).</summary>
    private static void AddWatchers(StackPanel faces, RoomPeople people, RoomSeatsPlan plan)
    {
        faces.Children.Add(new Border
        {
            Width = 1, Height = 16, Background = SocialParts.Hex("#47FFFFFF"), VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(plan.Before, 0, plan.After, 0), Tag = "WatchLine",
        });
        var all = people.Watching + plan.Free;
        for (var i = 0; i < all; i++)
        {
            FrameworkElement seat;
            string tip;
            if (i < people.Watching)
            {
                var named = i < people.Watchers.Count ? people.Watchers[i] : null;
                var name = RoomPeople.NameOf(named);
                var face = new Grid { Width = SeatSize, Height = SeatSize };
                face.Children.Add(named == null ? BuildUnknownFace(SeatSize) : BuildAvatarDisc(name, named.AvatarUrl, SeatSize, letterSize: SeatLetter));
                face.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = Rm("RmEyeBg"), StrokeThickness = 1.5 });
                seat = WithEye(face, SeatSize, 11, 1, over: 3);
                seat.Tag = "Watcher";
                tip = named == null ? Strings.Get("RmSeatWatchingUnknown") : Strings.Format("RmSeatWatching", name);
            }
            else
            {
                var free = (Grid)BuildFreeSeat(SeatSize);
                free.Children.Add(EyeMark(11, "#C3D2E5", 2));
                seat = free;
                seat.Tag = "FreeWatchSeat";
                tip = Strings.Get("RmSeatWatchFree");
            }
            // The eye of one reaches over the next: the earlier one is drawn on top.
            Panel.SetZIndex(seat, all - i);
            seat.ToolTip = TooltipHelper.Wrap(tip);
            seat.Margin = new Thickness(i == 0 ? 0 : plan.Gap, 0, 0, 0);
            faces.Children.Add(seat);
        }
    }

    /// <summary>"4/4 · 1 watching, room for 1 more", or as much of it as the column takes without cutting it;
    /// the whole of it is always in the tooltip.</summary>
    private void SayWhoWatches(TextBlock line, string count, int watching, int free)
    {
        var who = watching switch { 0 => null, 1 => Strings.Get("RmWatchingOne"), _ => Strings.Format("RmWatchingMany", watching) };
        var room = free == 0 ? null : watching == 0 ? Strings.Get("RmCanWatch") : Strings.Format("RmWatchRoomFor", free);
        var whole = string.Join(", ", new[] { who, room }.Where(w => w != null));
        line.ToolTip = TooltipHelper.Wrap(count + " \u00B7 " + whole);
        foreach (var words in new[] { whole, who, null })
        {
            line.Inlines.Clear();
            line.Inlines.Add(new System.Windows.Documents.Run(count));
            if (words == null) return;
            line.Inlines.Add(new System.Windows.Documents.Run(" \u00B7 " + words) { Foreground = SocialParts.Hex(watching > 0 ? "#A8CBF8" : "#A8BCD2") });
            line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (line.DesiredSize.Width <= PlayersColumn) return;
        }
    }

    /// <summary>The eye that says somebody only observes, over the corner of their photo or of the mod's icon.</summary>
    /// <param name="over">How far it reaches past the corner.</param>
    private static Grid WithEye(FrameworkElement on, double size, double eye, double ring, double over)
    {
        var cell = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        cell.Children.Add(on);
        cell.Children.Add(new Border
        {
            Width = eye, Height = eye, CornerRadius = new CornerRadius(eye / 2), Background = Rm("RmEyeBg"),
            BorderBrush = SocialParts.Hex("#0F1C2E"), BorderThickness = new Thickness(ring), IsHitTestVisible = false, Tag = "Eye",
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -over, -over),
            Child = EyeMark(eye * .62, "#14315C", 2),
        });
        return cell;
    }

    /// <summary>The eye alone. Its drawing is 24 units wide, not the 20 of <see cref="SocialParts"/>.</summary>
    private static Viewbox EyeMark(double size, string hex, double thickness)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(EyeIcon), Stroke = SocialParts.Hex(hex), StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        });
        return new Viewbox
        {
            Width = size, Height = size, Child = canvas, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>Whether the viewer is among those who only observe a room.</summary>
    private bool ViewerWatches(RoomPeople people) => ViewerInRooms()?.Id is { Length: > 0 } me && people.Watchers.Any(p => p.Id == me);

    /// <summary>Somebody who is in the room and nobody has named: a server without <c>members</c>.</summary>
    private static FrameworkElement BuildUnknownFace(double size)
    {
        var disc = new Grid { Width = size, Height = size };
        disc.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Rm("RmSeatUnknown") });
        disc.Children.Add(SocialParts.Icon(SocialParts.PersonIcon, Math.Round(size * .62), "#C3D2E5", 1.7));
        return disc;
    }

    /// <summary>A seat nobody has taken yet.</summary>
    private static FrameworkElement BuildFreeSeat(double size) => new Grid
    {
        Width = size, Height = size, Background = Brushes.Transparent,
        Children =
        {
            new System.Windows.Shapes.Ellipse
            {
                Stroke = Rm("RmSeatFree"), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 2.2, 1.6 }, Tag = "FreeSeat",
            },
        },
    };

    /// <summary>The ladder a room's ratings are read from: the team one in a ranked 2v2 or 3v3, the 1v1 one
    /// everywhere else, as the rating under the host's name.</summary>
    private static bool RanksAsTeam(LobbySummary lobby)
        => RoomFormats.Resolve(lobby.Competitive, lobby.MaxPlayers, lobby.SpectatorSlots) is RoomFormat.TwoVTwo or RoomFormat.ThreeVThree;

    /// <summary>A player's rating as the viewer may see it. One still being placed is nobody's to read, not
    /// even as part of an average.</summary>
    private double? SeenOf(LobbyHost p, bool team)
        => PlacingOn(team, team ? p.InPlacementTeam : p.InPlacement, team ? p.GamesPlayedTeam : p.GamesPlayed) == true ? null
            : team ? p.RatingTeam : p.Rating;

    private int? GroupEloOf(LobbySummary lobby, RoomPeople people)
    {
        var team = RanksAsTeam(lobby);
        return RoomGroupElo.Of(people.Seats, people.Players.Select(p => SeenOf(p, team)).ToList(), people.Unknown);
    }

    /// <summary>The viewer as one more player of the list, from their own standing.</summary>
    private LobbyHost? ViewerInRooms()
    {
        if (_demoRooms) return RoomListDemoData.Viewer;
        if (_session?.CurrentUser is not { } me) return null;
        var s = _cachedStanding;
        return new LobbyHost
        {
            Id = me.Id, DiscordUsername = me.DiscordUsername, DisplayName = me.DisplayName ?? "", AvatarUrl = me.AvatarUrl,
            Rating = s?.Rating, Rd = s?.Rd, GamesPlayed = s?.GamesPlayed, LadderRank = s?.LadderRank, BadgeMode = s?.BadgeMode,
            RatingTeam = s?.RatingTeam, RdTeam = s?.RdTeam, GamesPlayedTeam = s?.GamesPlayedTeam, LadderRankTeam = s?.LadderRankTeam,
        };
    }

    /// <summary>Who is in a room. A server that does not name them leaves the host and whoever the presence
    /// list places in it.</summary>
    private RoomPeople PeopleOf(LobbySummary lobby)
    {
        var people = RoomPeople.Of(lobby, KnownInside(lobby));
        return !_demoRooms && IsRoomIAmIn(lobby) ? people.WithRoster(MyRoomPeople(), RosterPeople(watching: true)) : people;
    }

    private bool IsRoomIAmIn(LobbySummary lobby)
        => !string.IsNullOrEmpty(lobby.Id) && string.Equals(lobby.Id, _session?.CurrentLobbyId, StringComparison.Ordinal);

    /// <summary>The room the viewer is in, who plays in it and who observes, as the list last drew it.</summary>
    private string? _myRoomRowKey;

    private string MyRoomRowKey()
        => _demoRooms || string.IsNullOrEmpty(_session?.CurrentLobbyId) ? "" : KeyedPanel.KeyOf(_session.CurrentLobbyId, string.Join(",", MyRoomPeople().Select(p => p.Id)),
            string.Join(",", RosterPeople(watching: true).Select(p => p.Id)));

    /// <summary>
    /// Entering a room, leaving it, or somebody else walking in changes its row at once. The list itself
    /// is not read while the room's window is in front, and its row went on offering "Join" to the player
    /// who was inside, with one player less than the card above it.
    /// </summary>
    private void SyncMyRoomRow()
    {
        var key = MyRoomRowKey();
        if (_myRoomRowKey == null || _myRoomRowKey == key) return;
        // Before the list is drawn: it draws the quick match card, which asks this again.
        _myRoomRowKey = key;
        RerenderRoomsFromCache();
    }

    private IEnumerable<LobbyHost> KnownInside(LobbySummary lobby)
        => lobby.Members != null || lobby is QueueSearcherRow ? Array.Empty<LobbyHost>()
            : _globalOnlineUsers.Where(u => u.LobbyId == lobby.Id && !string.IsNullOrEmpty(u.UserId)).Select(HostLike);

    /// <summary>Somebody of the presence list as the rooms draw a player.</summary>
    private static LobbyHost HostLike(OnlinePlayer u) => new()
    {
        Id = u.UserId, DiscordUsername = u.Login, DisplayName = u.Login, AvatarUrl = u.AvatarUrl, Rating = u.Rating, Rd = u.Rd,
        LadderRank = u.LadderRank, LadderRankTeam = u.LadderRankTeam, RatingTeam = u.RatingTeam, RdTeam = u.RdTeam, BadgeMode = u.BadgeMode,
        GamesPlayed = u.GamesPlayed, GamesPlayedTeam = u.GamesPlayedTeam, InPlacement = u.InPlacement, InPlacementTeam = u.InPlacementTeam,
    };

    private bool IsFriendInRooms(string? id) => _demoRooms ? RoomListDemoData.IsFriend(id) : IsFriend(id);

    private static readonly FontFamily MonoFont = new("Consolas, Courier New, monospace");

    /// <summary>The mod's icon at the head of a row.</summary>
    internal const double RoomIconSize = 34;

    /// <summary>A row's padding above and below its content. With the name (14) over the chip line (20,
    /// 2 apart) the row measures the 47 of <c>MpRoomRowHeight</c>.</summary>
    internal const double RowPaddingY = 4;

    internal const double ChipHeight = 20;

    /// <summary>The host's Discord photo.</summary>
    internal const double HostAvatarSize = 28;

    /// <summary>The host's badge, on the photo's edge, and the least between it and the name.</summary>
    internal static readonly double HostBadgeWidth = RankBadgeArt.WidthOn(HostAvatarSize);
    internal const double HostFaceGap = 7;

    /// <summary>The widest badge the list shows: a team badge stands further out, and a list with none of
    /// them gives that room to the names.</summary>
    private BadgeKind _hostBadges = BadgeKind.Solo;

    /// <summary>A face, or the dashed circle of a gap, in the players' column.</summary>
    internal const double SeatSize = 19;
    private const double SeatLetter = 8.5;

    /// <summary>The host's badge, still and glowing (<see cref="BuildListBadge"/>), on the room's
    /// ladder (team for a ranked 2v2/3v3, as the rating under their name).</summary>
    private (Border Slot, Func<FrameworkElement> Lit)? BuildRoomHostBadge(LobbySummary lobby)
        => lobby.Host is { } h && BadgeInRoom(h, lobby) is { } shown ? BuildListBadge(shown, HostBadgeWidth, "room-host-" + h.Id) : null;

    /// <summary>The badge a player wears in a room: the one the room itself draws, on the ladder it is
    /// played for. Somebody still being placed wears Discovery, as inside (the maintainer, 2026-12-25): with
    /// none, a ranked 2v2 showed a badge only on those who had never played one.</summary>
    private ShownBadge? BadgeInRoom(LobbyHost p, LobbySummary lobby)
        => BadgeOf(RoomFormats.Resolve(lobby.Competitive, lobby.MaxPlayers, lobby.SpectatorSlots), p.BadgeMode,
            RankBadgeChoice.PlaceShown(p.LadderRank, p.InPlacement), p.Rating,
            RankBadgeChoice.PlaceShown(p.LadderRankTeam, p.InPlacementTeam), p.RatingTeam, p.GamesPlayed, p.GamesPlayedTeam);

    /// <summary>I am the host (as opposed to merely in the room).</summary>
    private bool IsHostedByMe(LobbySummary lobby)
    {
        if (_demoRooms) return lobby.Host?.Id == DemoViewerId;
        var me = _session?.CurrentUser;
        if (me == null || lobby.Host == null) return false;
        return (!string.IsNullOrEmpty(lobby.Host.Id) && string.Equals(lobby.Host.Id, me.Id, StringComparison.Ordinal))
            || (!string.IsNullOrEmpty(lobby.Host.DiscordUsername)
                && string.Equals(lobby.Host.DiscordUsername, me.DiscordUsername, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// "1630 ELO", or "Placement 3/10" for a host still being placed. The ladder is the room's:
    /// a 2v2/3v3 room shows the team rating, everything else the 1v1 one. Nothing when the server
    /// sent no rating, never somebody's 1500.
    /// </summary>
    private TextBlock? BuildRoomHostRating(LobbySummary lobby, bool hostIsMe)
    {
        var h = lobby.Host;
        if (h == null) return null;
        var format = RoomFormats.Resolve(lobby.Competitive, lobby.MaxPlayers, lobby.SpectatorSlots);
        var team = format is RoomFormat.TwoVTwo or RoomFormat.ThreeVThree;
        var rating = team ? h.RatingTeam : h.Rating;
        var placing = team ? h.InPlacementTeam : h.InPlacement;
        var played = team ? h.GamesPlayedTeam : h.GamesPlayed;

        var tb = new TextBlock { Foreground = Rm("RmTextLabel"), TextTrimming = TextTrimming.CharacterEllipsis };
        ModDialogChrome.SetTightLine(1.2, tb);
        tb.SetResourceReference(TextBlock.FontSizeProperty, "RmSmallSize");
        var number = new System.Windows.Documents.Run { FontFamily = MonoFont, Foreground = Rm("MpTextSecondary") };
        var required = team ? StatsDemoData.PlacementTeam : StatsDemoData.PlacementDefault;
        // A host still being placed shows his progress, NEVER a number — even when an older
        // server sends one beside the flag (placement privacy, design 55). With no rated match at
        // all the server's flag is off, and the count says it: "0/10", not the 1500 he starts from.
        if (placing == true || played < required)
        {
            tb.Tag = HiddenPlacementTag;
            tb.Inlines.Add(new System.Windows.Documents.Run(Strings.Get("RmHostPlacement")));
            if (played is int p)
            {
                number.Text = $"{Math.Min(p, required)}/{required}";
                tb.Inlines.Add(new System.Windows.Documents.Run(" "));
                tb.Inlines.Add(number);
            }
            return tb;
        }
        if (rating is not double r)
        {
            // Placed, and still no number: the host keeps his rating private (server migration
            // 0034). Said in a word rather than left blank, which reads as a fault.
            if (RatingDisplay.IsPrivateRating(rating, played, required) && !hostIsMe)
            {
                tb.Text = Strings.Get("MpEloHiddenPrivate");
                tb.ToolTip = TooltipHelper.Wrap(Strings.Get("MpEloHiddenPrivateTip"));
                return tb;
            }
            return null;
        }
        number.Text = PlacementView.RatingText(r);
        tb.Inlines.Add(number);
        tb.Inlines.Add(new System.Windows.Documents.Run(" ELO"));
        return tb;
    }

    // ---- Its chips ----

    /// <summary>The chips under a room's name, in the order the design draws them.</summary>
    private IEnumerable<FrameworkElement> RoomChipsOf(LobbySummary lobby, RoomRowFacts facts)
    {
        var format = RoomFormats.Resolve(lobby.Competitive, lobby.MaxPlayers, lobby.SpectatorSlots);
        var seats = RoomFormats.SeatsOf(lobby.MaxPlayers, lobby.SpectatorSlots, lobby.CurrentPlayers, lobby.SpectatorsPresent);
        if (lobby.Competitive)
        {
            var key = RoomFormats.LabelKey(format);
            yield return RoomChip(key == null ? Strings.Get("MpRoomCompetitiveBadge") : Strings.Format("RmChipRanked", Strings.Get(key)),
                "RmDotRanked", "RmTextHost", Strings.Get("MpRoomCompetitiveTooltip"));
        }
        else
        {
            var size = seats.PlayerSeats;
            var label = size == 2 ? "1v1" : size == 4 ? "2v2" : size == 6 ? "3v3" : null;
            yield return RoomChip(label != null ? Strings.Format("RmChipCasual", label) : Strings.Format("RmChipCasualPlayers", size),
                "RmDotCasual", "RmTextHost", Strings.Get("MpRoomCasualTooltip"));
        }
        if (facts.Mine && ViewerWatches(PeopleOf(lobby)))
            yield return RoomChip(Strings.Get("RmChipWatching"), "RmChipMineDot", "RmChipMineText", fillKey: "RmChipMineBg", rimKey: null, mark: EyeMark(13, "#14315C", 2));
        else if (facts.Mine)
            yield return RoomChip(Strings.Get(IsHostedByMe(lobby) ? "RmChipYours" : "RmChipInside"), "RmChipMineDot", "RmChipMineText", fillKey: "RmChipMineBg", rimKey: null);
        // Purple, the colour a password room wears everywhere else (the create dialog, the room).
        if (lobby.IsPrivate && !facts.Mine)
            yield return RoomChip(Strings.Get("RmChipPassword"), "MpPrivate", "MpPrivateText",
                fillKey: "MpPrivateBg", rimKey: "MpPrivateRim");
        if (lobby.FriendsOnly)
            yield return RoomChip(Strings.Get("RmChipFriends"), "RmChipFriendsDot", "RmChipFriendsText", Strings.Get("RmChipFriendsTip"),
                fillKey: "RmChipFriendsBg", rimKey: "RmChipFriendsRim");
        if (facts.InGame)
        {
            var chip = RoomChip(Strings.Get("RmChipInGameBare"), "RmGroupLive", "RmGroupLiveText", fillKey: "RmChipLiveBg", rimKey: "RmChipLiveRim", pulse: true);
            // On a narrow list only the minutes: the group's heading already says "in a match".
            var shorter = _roomTable.ShortChips;
            if (RoomAgeFormat.ParseCreatedUtc(lobby.StartedAt ?? "") is DateTime s)
                RoomTick(lobby.Id, () => ChipLabel(chip).Text = RoomAgeFormat.Coarse(DateTime.UtcNow - s) is var t && shorter ? t : Strings.Format("RmChipInGame", t));
            yield return chip;
        }
        if (facts.VersionDiffers)
            yield return RoomChip(Strings.Get("RmChipOtherVersion"), "RmGroupOff", "RmGroupOffText", fillKey: "RmChipWarnBg", rimKey: "RmChipWarnRim");
        // Only when stated and not Standard; neutral, because the list mixes mods and a rule is
        // neither a state nor any one viewer's.
        if (LanAutoStartArgs.ShowsRulesChip(lobby.GameRules))
        {
            var rules = Strings.Get(LanAutoStartArgs.RulesLabelKey(lobby.GameRules!.Value));
            yield return RoomChip(_roomTable.ShortChips ? rules : Strings.Format("RoomRulesChip", rules),
                "MpTextMuted", "RmTextHost", Strings.Format("RoomRulesTip", CreateLobbyDialog.RulesDescription(lobby.GameRules!.Value)));
        }
    }

    /// <summary>A searcher's chips: what he searches, how long he has waited, and the two states a
    /// room row has too (another version, mine).</summary>
    private IEnumerable<FrameworkElement> SearcherChipsOf(QueueSearcher s, RoomRowFacts facts)
    {
        var kind = QueueSearchers.KindOf(s.Kind);
        yield return kind switch
        {
            QuickMatchKind.Casual => RoomChip(Strings.Format("RmChipCasual", "1v1"), "RmDotCasual", "RmTextHost", Strings.Get("MpRoomCasualTooltip")),
            QuickMatchKind.Either => RoomChip(Strings.Get("MmChipEither"), "RmDotRanked", "RmTextHost", Strings.Get("MmChipEitherTip")),
            _ => RoomChip(Strings.Format("RmChipRanked", "1v1"), "RmDotRanked", "RmTextHost", Strings.Get("MpRoomCompetitiveTooltip")),
        };
        if (facts.Mine)
            yield return RoomChip(Strings.Get("MmChipYourSearch"), "RmChipMineDot", "RmChipMineText", fillKey: "RmChipMineBg", rimKey: null);
        var waiting = RoomChip("", "RmGroupOpen", "RmGroupOpenText", Strings.Get("MmChipQuickTip"), pulse: true);
        RoomTick("q:" + s.TicketId, () => ChipLabel(waiting).Text = QueueSearchers.MinutesWaiting(s, DateTime.UtcNow) is int m
            ? Strings.Format("MmChipWaiting", m) : Strings.Get("MmChipQuick"));
        yield return waiting;
        if (facts.VersionDiffers)
            yield return RoomChip(Strings.Get("RmChipOtherVersion"), "RmGroupOff", "RmGroupOffText", fillKey: "RmChipWarnBg", rimKey: "RmChipWarnRim");
    }

    // ---- What ages in place ----

    /// <summary>What to write again with the clock, by the id of the room it belongs to. A row that keeps
    /// its element keeps its entries; a row drawn again starts them over.</summary>
    private readonly Dictionary<string, List<Action>> _roomTicks = new(StringComparer.Ordinal);

    /// <summary>Writes something now and again with each tick of the page.</summary>
    private void RoomTick(string roomId, Action write)
    {
        write();
        if (!_roomTicks.TryGetValue(roomId, out var list)) _roomTicks[roomId] = list = new();
        list.Add(write);
    }

    private void RefreshRoomTicks()
    {
        foreach (var write in _roomTicks.Values.SelectMany(l => l).ToList()) write();
    }

    /// <summary>How far "Stop searching" may go past its column.</summary>
    internal const double StopReach = 30;

    /// <summary>A searcher's one action: Play (challenge him), Stop searching on my own row, or the
    /// same mod and version steps a room row offers.</summary>
    private FrameworkElement BuildSearcherAction(QueueSearcher s, RoomAction action)
    {
        var (key, style) = action switch
        {
            RoomAction.OpenMine => ("QcStop", "RmListButton"),
            RoomAction.Join => ("MmPlay", "RmListButtonJoin"),
            _ => (RoomActionRule.CaptionKey(action), "RmListButton"),
        };
        var caption = Strings.Get(key);
        var btn = new Button { Tag = action, Style = (Style)Application.Current.FindResource(style), Content = caption };
        AutomationProperties.SetAutomationId(btn, "SearcherAction:" + s.TicketId);
        AutomationProperties.SetName(btn, caption);
        if (_demoRooms)
        {
            btn.Click += (_, _) => DemoRoomsSay(caption);
            return btn;
        }
        switch (action)
        {
            case RoomAction.OpenMine:
                // The longest caption of the list, wider than its column: it grows to the left, over the
                // ping, which my own row never has.
                btn.Margin = new Thickness(-StopReach, 0, 0, 0);
                btn.Click += (_, _) => _ = CancelQuickMatchAsync(SearchStop.Pressed);
                break;
            case RoomAction.Join:
                btn.ToolTip = TooltipHelper.Wrap(Strings.Format("MmPlayTip", string.IsNullOrWhiteSpace(s.DisplayName) ? "—" : s.DisplayName));
                btn.Click += (_, _) => _ = ChallengeAsync(s);
                break;
            case RoomAction.InstallMod:
                btn.Click += (_, _) => { if (ModRegistry.Find(s.ModId) is { } p) GoToLibrary(p); };
                break;
            case RoomAction.CheckMyCopy:
                btn.Click += (_, _) => { if (ModRegistry.Find(s.ModId) is { } p) _openModSettings?.Invoke(p, "local-files"); };
                break;
            default:
                btn.IsEnabled = false;
                break;
        }
        return btn;
    }

    /// <summary>A 20-px chip: a 6-px dot and a short label, on a faint fill with a rim. A chip
    /// with a state of its own (in a match, another version, mine) names its fill and rim.</summary>
    internal static Border RoomChip(string text, string dotKey, string textKey, string? tip = null,
        string fillKey = "RmChipBg", string? rimKey = "RmChipRim", bool pulse = false, FrameworkElement? mark = null)
    {
        // A DockPanel, not a horizontal StackPanel: the label is measured with what is left, so a
        // chip wider than its line (the chat's room card at 125 % text) trims instead of being cut.
        var row = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center };
        var dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = Rm(dotKey), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        if (pulse) AttachChipPulse(dot);
        // A drawn mark of its own instead of the dot.
        if (mark != null) mark.Margin = new Thickness(0, 0, 5, 0);
        var first = mark ?? dot;
        DockPanel.SetDock(first, Dock.Left);
        row.Children.Add(first);
        var label = new TextBlock { Text = text, Foreground = Rm(textKey), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        label.SetResourceReference(TextBlock.FontSizeProperty, "RmChipSize");
        row.Children.Add(label);
        var chip = new Border
        {
            Height = ChipHeight,
            CornerRadius = new CornerRadius(ChipHeight / 2),
            Padding = new Thickness(7, 0, 8, 0),
            Margin = new Thickness(0, 0, 5, 0),
            Background = Rm(fillKey),
            BorderBrush = rimKey == null ? null : Rm(rimKey),
            BorderThickness = new Thickness(rimKey == null ? 0 : 1),
            Child = row,
        };
        if (tip != null) chip.ToolTip = TooltipHelper.Wrap(tip);
        return chip;
    }

    /// <summary>The words of a chip, to write them again.</summary>
    private static TextBlock ChipLabel(Border chip) => ((DockPanel)chip.Child).Children.OfType<TextBlock>().First();

    /// <summary>
    /// The "in a match" dot breathes (1.6 s, opacity 1 to 0.45 and scale 1 to 0.72, design 14nov) only while
    /// somebody can see it and effects are on (<see cref="RankBadge.MayRunOn"/>). The clocks live
    /// with the dot: started when it is loaded, STOPPED through their controller when it leaves
    /// the tree or the conditions change - detaching alone would leave them ticking.
    /// </summary>
    private static void AttachChipPulse(System.Windows.Shapes.Ellipse dot)
    {
        var scale = new ScaleTransform(1, 1);
        dot.RenderTransform = scale;
        dot.RenderTransformOrigin = new Point(.5, .5);
        static System.Windows.Media.Animation.AnimationTimeline To(double low)
            => new System.Windows.Media.Animation.DoubleAnimation(1, low, TimeSpan.FromSeconds(0.8)) { AutoReverse = true };
        LoopingLight.Attach(dot, onlyInFront: true,
            (dot, OpacityProperty, () => To(0.45)),
            (scale, ScaleTransform.ScaleXProperty, () => To(0.72)),
            (scale, ScaleTransform.ScaleYProperty, () => To(0.72)));
    }

    /// <summary>The row's one action.</summary>
    private FrameworkElement BuildRoomAction(LobbySummary lobby, RoomAction action)
    {
        if (action == RoomAction.FriendsOnly) return new Border();
        var caption = Strings.Get(RoomActionRule.CaptionKey(action));
        var btn = new Button
        {
            Style = (Style)Application.Current.FindResource(action switch
            {
                RoomAction.OpenMine => "RmListButtonPrimary",
                RoomAction.Join => "RmListButtonJoin",
                _ => "RmListButton",
            }),
            Content = caption,
            Tag = lobby,
        };
        AutomationProperties.SetAutomationId(btn, "RoomAction:" + lobby.Id);
        AutomationProperties.SetName(btn, caption);
        // A full room said "Full" and kept the bell inside its panel until design 172.
        if (RoomAlerts.KindFor(action) is { } waitsFor)
        {
            DressTellMe(btn, _roomAlerts.Has(lobby.Id), tipKey: waitsFor == RoomAlertKind.SeatFrees ? "RmBellSeat" : "RmBellEnds");
            btn.Click += (_, _) => ToggleRoomAlert(lobby.Id, lobby.Title, lobby.ModId, waitsFor);
        }
        switch (action)
        {
            case RoomAction.OpenMine:
                btn.Click += (_, _) =>
                {
                    if (_demoRooms) { DemoRoomsSay(caption); return; }
                    if (string.Equals(lobby.Id, _session?.CurrentLobbyId, StringComparison.Ordinal)) OpenLobbyWindow();
                };
                break;
            case RoomAction.Join:
                // A room behind a password asks for it in its own panel, where the button is still this one.
                btn.Click += (s, e) =>
                {
                    if (lobby.IsPrivate) JoinWithPassword(lobby, btn);
                    else if (_demoRooms) DemoRoomsSay(caption);
                    else JoinRoomButton_Click(s, e);
                };
                break;
            case RoomAction.Watch:
                btn.Click += (s, e) => { if (_demoRooms) DemoRoomsSay(caption); else WatchRoomButton_Click(s, e); };
                break;
            case RoomAction.InstallMod:
                btn.Click += (_, _) =>
                {
                    if (ModRegistry.Find(lobby.ModId) is { } p) GoToLibrary(p);
                };
                break;
            case RoomAction.CheckMyCopy:
                btn.Click += (_, _) =>
                {
                    if (ModRegistry.Find(lobby.ModId) is { } p) _openModSettings?.Invoke(p, "local-files");
                };
                break;
        }
        return btn;
    }

    /// <summary>"Tell me" with its bell, or "we'll tell you" in green once it was asked (design 151e).</summary>
    /// <param name="wordsKey">What it says, when it is not the end of a match that is waited for.</param>
    /// <param name="tipKey">What it explains, likewise.</param>
    internal static void DressTellMe(Button btn, bool asked, string wordsKey = "RmActTellMe", string tipKey = "RmBellEnds")
    {
        btn.Padding = new Thickness(9, 0, 9, 0);
        btn.ToolTip = TooltipHelper.Wrap(Strings.Get(asked ? "RmBellOff" : tipKey));
        if (asked)
        {
            btn.Content = Strings.Get("RmBellOn");
            btn.Foreground = Rm("RmTextGreen");
            btn.BorderBrush = SocialParts.Hex("#804FD68A");
            AutomationProperties.SetName(btn, Strings.Get("RmBellOn"));
            return;
        }
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(SocialParts.Icon(SocialParts.BellIcon, 14, "#DCE7F5", 1.7));
        line.Children.Add(new TextBlock { Text = Strings.Get(wordsKey), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        btn.Content = line;
    }

    // ---- Loading ----

    /// <summary>The width of each placeholder's bar, as a share of the row (the design's).</summary>
    internal static readonly double[] GhostShares = { .46, .60, .38, .52, .44 };

    /// <summary>"Loading rooms…" over five still rows with an icon and a bar. Not hit-testable: a
    /// placeholder that lit up on hover would read as a room.</summary>
    private IEnumerable<FrameworkElement> BuildRoomGhosts()
    {
        var title = RoomText(Strings.Get("RmLoadingRooms"), "RmPageTitleSize", "RmTextStrong", FontWeights.Bold);
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        title.Margin = new Thickness(0, 0, 0, 11);
        yield return title;
        foreach (var share in GhostShares)
        {
            var line = new Grid { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RoomIconSize + 12) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
            line.Children.Add(new Border { Width = RoomIconSize, Height = RoomIconSize, CornerRadius = new CornerRadius(8), Background = Rm("RmGhostBar"), HorizontalAlignment = HorizontalAlignment.Left });
            var bar = new Border { Height = 11, CornerRadius = new CornerRadius(6), Background = Rm("RmGhostBar"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(bar, 1);
            line.Children.Add(bar);
            yield return new Border
            {
                Height = 47, Margin = new Thickness(0, 0, 0, 5), CornerRadius = new CornerRadius(12), Background = Rm("RmGhost"),
                Child = line, IsHitTestVisible = false, Tag = "RoomGhost",
            };
        }
    }

    // ---- The viewer's own ping, in the lobby window ----

    /// <summary>"Your connection · 18 ms", or nothing at all while there is no measure.</summary>
    /// <param name="key">"RmPingMs" where the words do not fit.</param>
    internal static void FillMyPing(TextBlock tb, double? ms, string key = "RmMyPing")
    {
        int? v = ms is double d ? (int)Math.Round(d) : null;
        tb.Visibility = v.HasValue ? Visibility.Visible : Visibility.Collapsed;
        if (v is not int n) return;
        tb.Text = Strings.Format(key, n);
        tb.Foreground = Rm(RoomActionRule.PingBrushKey(v));
    }
}
