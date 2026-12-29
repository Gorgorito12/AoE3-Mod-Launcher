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
        RedrawGlobalChatIfSocialChanged();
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
    /// <param name="filled">Filled now, for whoever opens it and has to know how tall it is; otherwise as
    /// it opens.</param>
    internal ContextMenu? PersonMenu(SocialPerson person, bool filled = false)
    {
        if (_social is not { } hub || string.IsNullOrEmpty(person.UserId) || person.UserId == hub.Me) return null;
        var menu = new ContextMenu();
        menu.SetResourceReference(StyleProperty, "LibraryMenu");
        // Not when it is made: by the time it opens they may have connected, or stopped being friends.
        if (filled) Fill();
        else menu.Opened += (_, _) => Fill();
        return menu;

        void Fill()
        {
            if (_social is { } now) SocialActions.Fill(menu, person, now, SocialHost, a => _ = RunPersonActionAsync(a, person));
        }
    }

    private async System.Threading.Tasks.Task RunPersonActionAsync(PersonAction action, SocialPerson person)
    {
        if (_social is not { } hub) return;
        var failed = await SocialActions.RunAsync(action, person, hub, SocialHost, OwnerWindow(), (p, draft) => OpenSocial(p, draft));
        if (failed != null) SaySocialFailed(failed);
    }

    /// <summary>Under the name of somebody else's profile: the one thing most likely to be wanted, and
    /// the menu with the rest. Null with no friends on this server.</summary>
    internal FrameworkElement? BuildPersonButtons(SocialPerson person)
    {
        if (_social is not { } hub || person.UserId == hub.Me || string.IsNullOrEmpty(person.UserId)) return null;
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
        HangMenu(more, () => PersonMenu(person, filled: true));
        Grid.SetColumn(more, 1);
        row.Children.Add(act);
        row.Children.Add(more);
        return row;
    }

    /// <summary>
    /// The three dots of a player's row (design 163): the menu a right click opens, for whoever would not
    /// think of one. It is the row's only button, in a room or out of it, so inviting is in the menu too.
    /// While either menu is open the dots stay blue and the row is marked, which says whose menu it is.
    /// </summary>
    internal Button BuildPersonMenuButton(SocialPerson person, Grid row)
    {
        var name = Strings.Format("FrMoreFor", MessagesView.NameOf(person));
        var dots = new Button { ToolTip = TooltipHelper.Wrap(name) };
        dots.Content = SocialParts.Icon(SocialParts.MoreIcon, 14, dots, 3.4);
        dots.SetResourceReference(StyleProperty, "PersonMenuButton");
        System.Windows.Automation.AutomationProperties.SetName(dots, name);
        System.Windows.Automation.AutomationProperties.SetAutomationId(dots, PersonMenuId + person.UserId);

        // From 6 px before the photo to the row's end.
        var mark = new Border { CornerRadius = new CornerRadius(7), Margin = new Thickness(-6, 0, 0, 0), IsHitTestVisible = false };
        Grid.SetColumnSpan(mark, Math.Max(1, row.ColumnDefinitions.Count));
        row.Children.Insert(0, mark);

        row.ContextMenu = Watched(PersonMenu(person));
        HangMenu(dots, () => Watched(PersonMenu(person, filled: true)));
        return dots;

        ContextMenu? Watched(ContextMenu? menu)
        {
            if (menu == null) return null;
            menu.Opened += (_, _) =>
            {
                _playersMenu = menu;
                mark.SetResourceReference(Border.BackgroundProperty, "RowMenuMark");
                dots.Tag = "open";
            };
            menu.Closed += (_, _) =>
            {
                mark.ClearValue(Border.BackgroundProperty);
                dots.Tag = null;
                if (ReferenceEquals(_playersMenu, menu)) _playersMenu = null;
                // After the press that closed it: rebuilt inside it, the press would land on the new
                // button and open the menu again.
                if (_playersWaitForMenu) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, RenderPlayersPanel);
            };
            return menu;
        }
    }

    private const string PersonMenuId = "PersonMenu:";

    /// <summary>The menu open over the players list. The list is not rebuilt under it, or the menu would
    /// be left without its button.</summary>
    private ContextMenu? _playersMenu;
    private bool _playersWaitForMenu;

    /// <summary>Under the button with their right edges in line; over it where there is no room.</summary>
    internal static System.Windows.Controls.Primitives.CustomPopupPlacement[] UnderItsRightEdge(Size menu, Size button, Point offset)
        => new System.Windows.Controls.Primitives.CustomPopupPlacement[]
        {
            new(new Point(button.Width - menu.Width, button.Height + 4), System.Windows.Controls.Primitives.PopupPrimaryAxis.Vertical),
            new(new Point(button.Width - menu.Width, -menu.Height - 4), System.Windows.Controls.Primitives.PopupPrimaryAxis.Vertical),
        };

    /// <summary>The same with their left edges in line, for a button at the left of its window.</summary>
    internal static System.Windows.Controls.Primitives.CustomPopupPlacement[] UnderItsLeftEdge(Size menu, Size button, Point offset)
        => new System.Windows.Controls.Primitives.CustomPopupPlacement[]
        {
            new(new Point(0, button.Height + 4), System.Windows.Controls.Primitives.PopupPrimaryAxis.Vertical),
            new(new Point(0, -menu.Height - 4), System.Windows.Controls.Primitives.PopupPrimaryAxis.Vertical),
        };

    /// <summary>Opens a menu under its button, their right edges in line so it never leaves the window;
    /// pressing the button again closes it.</summary>
    /// <param name="left">Their left edges in line, and the right click opens it too.</param>
    private static void HangMenu(Button button, Func<ContextMenu?> make, bool left = false)
    {
        // The press that closes a menu goes on to the button, and its click comes when it is let go, which
        // may be long after: whether it closed one is asked at the press.
        long closed = -1000;
        var closedIt = false;
        ContextMenu? shown = null;
        button.PreviewMouseLeftButtonDown += (_, _) => closedIt = Environment.TickCount64 - closed < 250;
        button.Click += (_, _) => Toggle();
        if (left) button.ContextMenuOpening += (_, e) =>
        {
            e.Handled = true;
            Toggle();
        };
        return;

        void Toggle()
        {
            var again = closedIt;
            closedIt = false;
            // Pressed by something that is not the mouse (a screen reader), the menu is still there.
            if (shown is { } still)
            {
                still.IsOpen = false;
                return;
            }
            if (again || Environment.TickCount64 - closed < 250 || make() is not { } menu) return;
            menu.PlacementTarget = button;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
            menu.CustomPopupPlacementCallback = left ? UnderItsLeftEdge : UnderItsRightEdge;
            // From the keyboard, the first thing that can be chosen is chosen already.
            if (System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.KeyboardDevice)
                menu.Opened += (_, _) => menu.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,
                    () => menu.Items.OfType<MenuItem>().FirstOrDefault(i => i.IsEnabled)?.Focus());
            menu.Closed += (_, _) =>
            {
                closed = Environment.TickCount64;
                shown = null;
            };
            shown = menu;
            menu.IsOpen = true;
        }
    }
}
