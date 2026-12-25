using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>Friends and private messages in the multiplayer tab: the one copy of them
/// (<see cref="SocialHub"/>), the ways in to their window, and what the players panel draws.</summary>
public partial class MultiplayerTab
{
    private SocialHub? _social;
    private SocialWindow? _socialWindow;

    /// <summary>The player's friends, or null while signed out or with a server that has none: then
    /// nothing of this is drawn.</summary>
    internal SocialHub? Social => _social;

    internal bool IsBlocked(string? userId) => _social?.IsBlocked(userId) == true;
    internal bool IsFriend(string? userId) => _social?.IsFriend(userId) == true;

    /// <summary>What the button beside the bell shows changed.</summary>
    internal event Action? SocialChanged;

    /// <summary>A friend connected, left or changed place: the title bar counts who is online.</summary>
    internal event Action? FriendsPresenceChanged;

    private void SetSocial(SocialHub? hub)
    {
        if (ReferenceEquals(_social, hub)) return;
        if (_social != null) _social.Changed -= OnSocialChanged;
        _social = hub;
        if (hub != null) hub.Changed += OnSocialChanged;
        OnSocialChanged();
    }

    private void OnSocialChanged()
    {
        SocialChanged?.Invoke();
        RedrawGlobalChatIfBlocksChanged();
        RedrawFriendsRoomsIfFriendsChanged();
        // The friends come first and marked in the players panel.
        if (PlayersPanel != null && PlayersPanel.Children.Count > 0) RenderPlayersPanel();
    }

    /// <summary>Sample friends, for the previews. The answers are ready, so this does not wait.</summary>
    internal SocialHub PreviewSocial(string variant = "a", Func<string, PlayerPresence?>? presence = null)
    {
        var hub = new SocialHub(new PreviewSocialApi(variant, DateTimeOffset.Now), PreviewSocialApi.Me, presence ?? PreviewSocialApi.Presence);
        if (variant != "f") hub.LoadAsync().GetAwaiter().GetResult();
        SetSocial(hub);
        return hub;
    }

    private void InviteFriend(SocialPerson person)
    {
        var name = MessagesView.NameOf(person);
        if (_social?.PresenceOf(person.UserId) is { InGame: true }) WarnInviteTargetPlaying(person.UserId, name);
        else SendInvite(person.UserId, name);
    }

    /// <summary>Open the window, or bring it forward, on a person when one is named.</summary>
    /// <param name="draft">A message to start with, when nothing was being written to that person.</param>
    internal void OpenSocial(SocialPerson? with = null, string? draft = null)
    {
        if (_social is not { } hub) return;
        if (_socialWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            if (with != null) _ = open.OpenAsync(with, draft);
            return;
        }
        var window = new SocialWindow(hub, SocialHost);
        _socialWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_socialWindow, window)) _socialWindow = null; };
        // Owned only while it opens, to be placed over the launcher and on its monitor. Kept, the
        // owner would be minimised with it when it closes (see the window's own note).
        try
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.Owner = OwnerWindow();
        }
        catch (InvalidOperationException) { window.WindowStartupLocation = WindowStartupLocation.CenterScreen; }
        window.Show();
        window.Owner = null;
        _ = window.LoadAsync(with, draft);
    }

    /// <summary>The account menu's switch, with a card that says who sees the player anyway.</summary>
    internal async System.Threading.Tasks.Task ToggleAppearOfflineAsync()
    {
        if (_social is not { } hub) return;
        var on = hub.Settings.AppearOffline != true;
        var saved = await TrySaveSocialAsync(hub, new SocialSettings { AppearOffline = on });
        if (!saved && _social != null) SaySocialFailed(Strings.Get("ToastTryAgain"));
        else if (on)
            _showAppToast?.Invoke(new AppToast.ToastOptions(AppToast.ToastTone.Info, AppToast.ToastIcon.Info,
                Strings.Get("FrInvisibleCardTitle"), Strings.Get("FrInvisibleCardBody"), Array.Empty<AppToast.ToastAction>(),
                AutoDismissMs: 7000, Cause: Services.ToastCause.Answer));
    }

    internal static async System.Threading.Tasks.Task<bool> TrySaveSocialAsync(SocialHub hub, SocialSettings change)
    {
        try
        {
            await hub.SaveAsync(change);
            return true;
        }
        catch (Exception ex) when (ex is LobbyApiException or System.Net.Http.HttpRequestException or System.Threading.Tasks.TaskCanceledException)
        {
            Services.DiagnosticLog.Write($"Friends: a setting was not saved: {ex.Message}");
            return false;
        }
    }

    private void SaySocialFailed(string why)
        => _showAppToast?.Invoke(new AppToast.ToastOptions(AppToast.ToastTone.Warn, AppToast.ToastIcon.Warn,
            Strings.Get("DmActionFailedTitle"), why, Array.Empty<AppToast.ToastAction>(), AutoDismissMs: 7000, Cause: Services.ToastCause.Answer));

    /// <summary>A friend's name as the Friends window shows it, else the one given.</summary>
    internal string FriendNameOr(string? userId, string name)
        => _social?.Friends.FirstOrDefault(f => !string.IsNullOrEmpty(userId) && f.UserId == userId) is { } friend
            ? MessagesView.NameOf(friend) : name;

    /// <summary>Somebody on a notice, with what this launcher knows of them now: the photo and the badge of
    /// the players list, else of the room, else (the photo) of the friends.</summary>
    /// <param name="markFriend">Mark the title when they are a friend: a room somebody opened.</param>
    internal AppToast.ToastPerson ToastPersonOf(string? userId, string name, string? avatarUrl = null, bool markFriend = false)
    {
        var id = string.IsNullOrEmpty(userId) ? null : userId;
        var member = id != null && _roomMembers.TryGetValue(id, out var m) ? m : null;
        var photo = NonBlank(avatarUrl)
                    ?? NonBlank(_globalOnlineUsers.FirstOrDefault(u => id != null && u.UserId == id)?.AvatarUrl)
                    ?? NonBlank(member?.AvatarUrl)
                    ?? NonBlank(_social?.Friends.FirstOrDefault(f => f.UserId == id)?.AvatarUrl);
        return new AppToast.ToastPerson(name, photo, ChatAuthorBadge(id, name) ?? (member == null ? null : MemberBadge(member)),
            markFriend && IsFriend(id), id);

        static string? NonBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
    }

    // ------------------------------------------------------------------- inviting from the room

    private InviteList? _inviteList;

    /// <summary>The room's Invite button: who is connected, friends first, in a list under it. Without
    /// friends on this server it is still the list of the connected players.</summary>
    private void OpenInviteList()
    {
        if (_lobbyWindow?.InvitePlayersButton is not { } button || ChromePopups.ConsumeToggleOff(button)) return;
        var people = _globalOnlineUsers
            .Where(u => !string.IsNullOrEmpty(u.UserId) && u.UserId != _session?.CurrentUser?.Id && !_roomMembers.ContainsKey(u.UserId) && !IsBlocked(u.UserId))
            .Select(u => new InviteCandidate(PersonOf(u), new PlayerPresence(u.Status, null), IsFriend(u.UserId))).ToList();
        var list = new InviteList(button, people, SocialHost);
        _inviteList = list;
        button.SetResourceReference(Control.BackgroundProperty, "WindowSecondaryHover");
        list.Popup.Closed += (_, _) =>
        {
            button.ClearValue(Control.BackgroundProperty);
            if (ReferenceEquals(_inviteList, list)) _inviteList = null;
        };
        list.Popup.IsOpen = true;
        list.Search?.Focus();
    }

    /// <summary>Whether the room this player is in only lets the host's friends in, as its creator
    /// was told when it was made (<see cref="EnterCreatedRoomAsync"/>).</summary>
    private bool _currentLobbyFriendsOnly;

    /// <summary>The current room's flag: the list's answer when it has the room (it never has the
    /// player's own), else what was kept when it was created.</summary>
    private bool CurrentLobbyFriendsOnly()
    {
        var id = _session?.CurrentLobbyId;
        if (!string.IsNullOrEmpty(id) && _lastBrowserList?.FirstOrDefault(l => l.Id == id) is { } listed) return listed.FriendsOnly;
        return _currentLobbyFriendsOnly;
    }

    // ------------------------------------------------------------------- the players panel

    /// <summary>Rooms whose host invited the player: they may enter one that is for friends only.</summary>
    private readonly HashSet<string> _invitedRooms = new(StringComparer.Ordinal);

    /// <summary>A room for the host's friends that this player may not enter. The server decides; this
    /// only keeps a button from promising what it would refuse.</summary>
    private bool IsShutOut(LobbySummary lobby)
        => lobby.FriendsOnly && !IsMyRoom(lobby) && !IsFriendInRooms(lobby.Host?.Id) && !_invitedRooms.Contains(lobby.Id);

    /// <summary>A friend as the Friends window names them (the server's display name); anybody else
    /// by the login the players list carries, which is all that is known of them.</summary>
    private SocialPerson PersonOf(OnlinePlayer u)
        => _social?.Friends.FirstOrDefault(f => f.UserId == u.UserId)
           ?? new() { UserId = u.UserId, Login = u.Login, DisplayName = u.Login, AvatarUrl = u.AvatarUrl };

    /// <summary>The friends of one section first; within each half the server's order stands.</summary>
    private List<OnlinePlayer> FriendsFirst(IEnumerable<OnlinePlayer> players)
        => players.OrderBy(u => IsFriend(u.UserId) ? 0 : 1).ToList();

    /// <summary>What the mark takes from the name beside it.</summary>
    private const double FriendMarkWidth = 18;

    /// <summary>The two people that mark a friend's name.</summary>
    internal static FrameworkElement BuildFriendMark(double width = 12)
    {
        var mark = new Path
        {
            Data = Geometry.Parse(SocialActions.PeopleIcon), Stretch = Stretch.Uniform, Width = width, Height = width * 14 / 22,
            Fill = (Brush)Application.Current.FindResource("RmChipFriendsDot"), Margin = new Thickness(6, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        return new Border { Background = Brushes.Transparent, Child = mark, ToolTip = TooltipHelper.Wrap(Strings.Get("FrMark")) };
    }

    /// <summary>The menu of a person, wherever their name is: the same one as in the Friends window.</summary>
    internal ContextMenu? PersonMenu(SocialPerson person)
    {
        if (_social is not { } hub || string.IsNullOrEmpty(person.UserId) || person.UserId == hub.Me) return null;
        var menu = new ContextMenu();
        menu.SetResourceReference(StyleProperty, "LibraryMenu");
        // Filled as it opens: by then they may have connected, or stopped being friends.
        menu.Opened += (_, _) =>
        {
            menu.Items.Clear();
            if (_social is { } now) SocialActions.Fill(menu, SocialActions.For(person, now, SocialHost), a => _ = RunPersonActionAsync(a, person));
        };
        return menu;
    }

    private async System.Threading.Tasks.Task RunPersonActionAsync(PersonAction action, SocialPerson person)
    {
        if (_social is not { } hub) return;
        var failed = await SocialActions.RunAsync(action, person, hub, SocialHost, OwnerWindow(), p => OpenSocial(p));
        if (failed != null) SaySocialFailed(failed);
    }

    /// <summary>Under the name of somebody else's profile: the one thing most likely to be wanted, and
    /// the menu with the rest. Null with no friends on this server.</summary>
    internal FrameworkElement? BuildPersonButtons(SocialPerson person)
    {
        if (_social is not { } hub || PersonMenu(person) is not { } menu) return null;
        var actions = SocialActions.For(person, hub, SocialHost);
        var main = FriendsView.Main(actions) ?? PersonAction.Write;
        var row = new Grid { Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var act = new Button { Content = Strings.Get(FriendsView.ActionKey(main)), MinWidth = 0, Padding = new Thickness(14, 0, 14, 0) };
        act.SetResourceReference(StyleProperty, "GlassSideButton");
        act.Click += (_, _) => _ = RunPersonActionAsync(main, person);
        var more = new Button
        {
            MinWidth = 0, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(8, 0, 0, 0), ToolTip = TooltipHelper.Wrap(Strings.Get("FrMore")),
            Content = SocialParts.Icon(SocialParts.MoreIcon, 16, "#DCE7F5", 2.4),
        };
        more.SetResourceReference(StyleProperty, "GlassSideButton");
        System.Windows.Automation.AutomationProperties.SetName(more, Strings.Get("FrMore"));
        more.Click += (_, _) =>
        {
            menu.PlacementTarget = more;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.VerticalOffset = 4;
            menu.IsOpen = true;
        };
        Grid.SetColumn(more, 1);
        row.Children.Add(act);
        row.Children.Add(more);
        return row;
    }

    /// <summary>The speech bubble on a player's row, with the look of the invite chip it stands in for.</summary>
    internal Border BuildMessageIconButton(SocialPerson person)
    {
        Brush Res(string k) => (Brush)Application.Current.FindResource(k);
        var name = MessagesView.NameOf(person);
        var glyph = new Path { Data = Geometry.Parse(SocialActions.BubbleIcon), Stretch = Stretch.Uniform, Width = 14, Height = 14, Fill = Res("MpBlue") };
        var chip = new Border
        {
            Child = glyph,
            Background = Res("MpRowHighlight"),
            BorderBrush = Res("MpCardBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 3, 6, 3),
            Margin = new Thickness(4, 0, 2, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = TooltipHelper.Wrap(Strings.Format("DmWriteTo", name)),
        };
        System.Windows.Automation.AutomationProperties.SetName(chip, Strings.Format("DmWriteTo", name));
        chip.MouseEnter += (_, _) =>
        {
            chip.Background = chip.BorderBrush = Res("MpBlue");
            glyph.Fill = Brushes.White;
        };
        chip.MouseLeave += (_, _) =>
        {
            chip.Background = Res("MpRowHighlight");
            chip.BorderBrush = Res("MpCardBorder");
            glyph.Fill = Res("MpBlue");
        };
        chip.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            OpenSocial(person);
        };
        return chip;
    }
}
