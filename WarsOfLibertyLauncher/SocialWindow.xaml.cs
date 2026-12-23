using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// Friends and private messages: the people on the left, in two tabs, and the conversation with the
/// chosen one on the right.
///
/// <para>It draws and asks. What there is to draw is <see cref="SocialHub"/>'s, which the multiplayer
/// tab keeps with or without this window; the rules are <see cref="FriendsView"/>'s and
/// <see cref="MessagesView"/>'s. Only the conversation on screen lives here.</para>
/// </summary>
public partial class SocialWindow : Window
{
    private enum LoadState { Loading, Ready, Failed }

    internal const string FriendsTab = "friends";
    internal const string MessagesTab = "messages";
    internal const string BubbleTag = "MessageBubble";

    private readonly SocialHub _hub;
    private readonly SocialHost _host;

    private LoadState _state = LoadState.Loading;
    private string? _tab;
    private SocialPerson? _open;
    private List<DirectMessage> _messages = new();
    private bool _more;
    private bool _busy;

    /// <summary>Something that did not go, with no conversation on screen to say it in.</summary>
    private string? _notice;

    /// <summary>What was being written to each person: changing conversation does not lose it.</summary>
    private readonly Dictionary<string, string> _drafts = new(StringComparer.Ordinal);

    internal string? Tab => _tab;

    internal SocialWindow(SocialHub hub, SocialHost? host = null)
    {
        InitializeComponent();
        _hub = hub;
        _host = host ?? new SocialHost();
        RailTabs.SegmentHeight = 32;
        RailTabs.Picked += key => ShowTab((string)key);
        _hub.Changed += Render;
        Closed += (_, _) => _hub.Changed -= Render;
        // Back in front of the player: what arrived meanwhile is being read now.
        Activated += (_, _) => _ = MarkReadAsync();
        ApplyStrings();
        Render();
    }

    internal void ApplyStrings()
    {
        Title = Strings.Get("FrTitle");
        TitleBarControl.Title = Title;
        SendButton.Content = Strings.Get("DmSend");
        System.Windows.Automation.AutomationProperties.SetName(Entry, Strings.Get("DmTitle"));
        System.Windows.Automation.AutomationProperties.SetName(MoreButton, Strings.Get("FrMore"));
        MoreButton.ToolTip = TooltipHelper.Wrap(Strings.Get("FrMore"));
        ModDialogChrome.SetTightLine(1.5, CenterBody);
        ModDialogChrome.SetTightLine(1.35, CenterTitle, SendNotice);
    }

    // ------------------------------------------------------------------- loading

    internal async Task LoadAsync(SocialPerson? open = null, string? tab = null)
    {
        try
        {
            await _hub.LoadAsync();
            _state = LoadState.Ready;
        }
        catch (Exception ex) when (ex is LobbyApiException or HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Friends: the list was not read: {ex.Message}");
            _state = LoadState.Failed;
        }
        // Messages first only when that is what there is news of: a request is on the other tab.
        _tab = tab ?? _tab ?? (open == null && _hub.Unread > 0 && _hub.Incoming.Count == 0 ? MessagesTab : FriendsTab);
        var first = open ?? _open ?? (_tab == MessagesTab ? _hub.Conversations.FirstOrDefault() : null);
        if (_state == LoadState.Ready && first != null) await OpenAsync(first);
        else Render();
    }

    internal void ShowTab(string tab)
    {
        _tab = tab;
        Render();
    }

    /// <summary>Show the conversation with a person, whether or not there is one yet.</summary>
    internal async Task OpenAsync(SocialPerson person)
    {
        _notice = null;
        if (_open?.UserId != person.UserId)
        {
            _open = person;
            _messages = new();
            _more = false;
            SendNotice.Visibility = Visibility.Collapsed;
            Entry.Text = _drafts.GetValueOrDefault(person.UserId, "");
            Entry.CaretIndex = Entry.Text.Length;
        }
        Render();
        try
        {
            var page = await _hub.PageAsync(person.UserId);
            if (_open?.UserId != person.UserId) return;
            if (page.User != null) _open = page.User;
            _messages = MessagesView.Merge(_messages, page.Messages);
            _more = page.More;
        }
        catch (Exception ex) when (ex is LobbyApiException or HttpRequestException or TaskCanceledException)
        {
            if (_open?.UserId != person.UserId) return;
            DiagnosticLog.Write($"Messages: a conversation was not read: {ex.Message}");
            Say(Strings.Get("DmFailedBody"));
        }
        Render();
        ScrollToEnd();
        Entry.Focus();
        await MarkReadAsync();
    }

    private async void Older_Click(object sender, RoutedEventArgs e)
    {
        if (_open is not { } person || _messages.Count == 0) return;
        var fromEnd = TalkScroll.ExtentHeight - TalkScroll.VerticalOffset;
        try
        {
            var page = await _hub.PageAsync(person.UserId, _messages[0].Id);
            if (_open?.UserId != person.UserId) return;
            _messages = MessagesView.Merge(page.Messages ?? new List<DirectMessage>(), _messages);
            _more = page.More;
            RenderTalk();
            // What was being read stays where it was: the older ones go above it.
            TalkScroll.UpdateLayout();
            TalkScroll.ScrollToVerticalOffset(TalkScroll.ExtentHeight - fromEnd);
        }
        catch (Exception ex) when (ex is LobbyApiException or HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Messages: earlier ones were not read: {ex.Message}");
            Say(Strings.Get("DmFailedBody"));
        }
    }

    // ------------------------------------------------------------------- live

    /// <summary>Whether this person's conversation is in front of the player.</summary>
    internal bool IsReading(string userId)
        => IsActive && WindowState != WindowState.Minimized && _open?.UserId == userId;

    /// <summary>A message arrived: the hub has it already, and this adds it to the conversation.</summary>
    internal void Receive(DirectMessage message, string otherId)
    {
        if (_state != LoadState.Ready || _open?.UserId != otherId) return;
        _messages = MessagesView.Merge(_messages, new[] { message });
        var atEnd = TalkScroll.VerticalOffset >= TalkScroll.ScrollableHeight - 40;
        RenderTalk();
        if (atEnd) ScrollToEnd();
        _ = MarkReadAsync();
    }

    /// <summary>Somebody connected, left or changed place: the list and the line under the name.</summary>
    internal void RefreshPresence()
    {
        if (_state != LoadState.Ready) return;
        RenderRail();
        if (_open != null) RenderHead(_open);
    }

    private async Task MarkReadAsync()
    {
        if (_open is not { } person || !IsReading(person.UserId) || _messages.Count == 0) return;
        try { await _hub.ReadAsync(person.UserId, _messages[^1].Id); }
        catch (Exception ex) { DiagnosticLog.Write($"Messages: not marked as read: {ex.Message}"); }
    }

    // ------------------------------------------------------------------- writing

    private void Entry_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_open != null) _drafts[_open.UserId] = Entry.Text;
        SendNotice.Visibility = Visibility.Collapsed;
        RefreshComposer();
    }

    private void Entry_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        _ = SendAsync();
    }

    private void SendButton_Click(object sender, RoutedEventArgs e) => _ = SendAsync();

    internal async Task SendAsync()
    {
        var body = Entry.Text.Trim();
        if (_busy || _open is not { } person || body.Length == 0) return;
        _busy = true;
        RefreshComposer();
        try
        {
            var sent = await _hub.SendAsync(person, body);
            _drafts.Remove(person.UserId);
            if (sent != null && _open?.UserId == person.UserId)
            {
                _messages = MessagesView.Merge(_messages, new[] { sent });
                Entry.Clear();
                RenderTalk();
                ScrollToEnd();
            }
        }
        catch (LobbyApiException ex)
        {
            DiagnosticLog.Write($"Messages: not sent ({ex.Code}).");
            if (_open?.UserId == person.UserId) Say(Strings.Get(MessagesView.RefusalKey(ex.Code)));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Messages: not sent: {ex.Message}");
            if (_open?.UserId == person.UserId) Say(Strings.Get("DmErrFailed"));
        }
        finally
        {
            _busy = false;
            RefreshComposer();
            Entry.Focus();
        }
    }

    private void Say(string text)
    {
        if (_open == null)
        {
            _notice = text;
            RenderStates();
            return;
        }
        SendNotice.Text = text;
        SendNotice.Visibility = Visibility.Visible;
    }

    private void RefreshComposer()
    {
        EntryPlaceholder.Visibility = Entry.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EntryCount.Visibility = Entry.Text.Length >= MessagesView.CountFrom ? Visibility.Visible : Visibility.Collapsed;
        EntryCount.Text = $"{Entry.Text.Length}/{MessagesView.MaxBody}";
        SendButton.IsEnabled = !_busy && Entry.Text.Trim().Length > 0;
    }

    // ------------------------------------------------------------------- actions

    private void NewButton_Click(object sender, RoutedEventArgs e) => _ = PickAsync(_tab == FriendsTab);

    /// <summary>Choose somebody, connected or found by name, to add or to write to.</summary>
    private async Task PickAsync(bool friend)
    {
        var people = _host.Online().Where(c => c.Id != _hub.Me);
        if (friend) people = people.Where(c => _hub.StateOf(c.Id) == FriendState.None && !_hub.IsBlocked(c.Id));
        var dialog = new PlayerPickerDialog(Strings.Get(friend ? "FrAdd" : "DmNew"), Strings.Get(friend ? "FrAddIntro" : "DmNewIntro"),
            Strings.Get("MpPickPlayers"), people.ToList(), required: 1,
            okLabel: Strings.Get(friend ? "FrAddOk" : "DmNewOk"), search: _host.Search) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.SelectedIds.Count == 0) return;
        var id = dialog.SelectedIds[0];
        var person = new SocialPerson { UserId = id, DisplayName = dialog.NameOf(id) };
        await OpenAsync(person);
        // Found by name, they may be a friend already: then opening them is the answer.
        if (friend && _hub.StateOf(id) is FriendState.None or FriendState.Incoming) await RunAsync(PersonAction.AddFriend, person);
    }

    private void MainButton_Click(object sender, RoutedEventArgs e)
    {
        if (_open is { } person && MainButton.Tag is PersonAction action) _ = RunAsync(action, person);
    }

    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (_open is not { } person) return;
        var menu = PersonMenu(person);
        menu.PlacementTarget = MoreButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.VerticalOffset = 4;
        menu.IsOpen = true;
    }

    internal ContextMenu PersonMenu(SocialPerson person)
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(StyleProperty, "LibraryMenu");
        // Filled as it opens: by then they may have connected, or stopped being friends.
        menu.Opened += (_, _) =>
        {
            menu.Items.Clear();
            var actions = SocialActions.For(person, _hub, _host);
            // With the conversation on screen, writing to them is the box under it.
            if (_open?.UserId == person.UserId) actions.Remove(PersonAction.Write);
            SocialActions.Fill(menu, actions, a => _ = RunAsync(a, person));
        };
        return menu;
    }

    internal async Task RunAsync(PersonAction action, SocialPerson person)
    {
        if (_busy) return;
        _busy = true;
        _notice = null;
        SendNotice.Visibility = Visibility.Collapsed;
        try
        {
            if (await SocialActions.RunAsync(action, person, _hub, _host, this, p => _ = OpenAsync(p)) is { } failed) Say(failed);
        }
        finally
        {
            _busy = false;
            RefreshComposer();
        }
    }

    private async Task SaveAsync(SocialSettings change)
    {
        _notice = null;
        try { await _hub.SaveAsync(change); }
        catch (Exception ex) when (ex is LobbyApiException or HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Friends: a setting was not saved: {ex.Message}");
            _notice = Strings.Get("DmActionFailed");
            RenderStates();
        }
    }

    private void CenterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_state != LoadState.Failed)
        {
            _ = PickAsync(_tab == FriendsTab);
            return;
        }
        _state = LoadState.Loading;
        Render();
        _ = LoadAsync();
    }

    // ------------------------------------------------------------------- drawing

    internal void Render()
    {
        var ready = _state == LoadState.Ready;
        var talking = ready && _open != null;
        RailCard.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        RailColumn.Width = new GridLength(ready ? 290 : 0);
        RailGap.Width = new GridLength(ready ? 16 : 0);
        TalkCard.Visibility = talking ? Visibility.Visible : Visibility.Collapsed;
        CenterCard.Visibility = talking ? Visibility.Collapsed : Visibility.Visible;
        RenderStates();
        if (ready) RenderRail();
        if (!talking)
        {
            RenderCenter();
            return;
        }
        RenderHead(_open!);
        RenderTalk();
        var name = MessagesView.NameOf(_open!);
        var blocked = _hub.IsBlocked(_open!.UserId);
        EntryPlaceholder.Text = Strings.Format("DmPlaceholder", name);
        Composer.Visibility = blocked ? Visibility.Collapsed : Visibility.Visible;
        if (blocked) Say(Strings.Format("DmBlockedNote", name));
        else if (SendNotice.Text == Strings.Format("DmBlockedNote", name)) SendNotice.Visibility = Visibility.Collapsed;
        SendNotice.Margin = new Thickness(0, 0, 0, blocked ? 0 : 8);
        RefreshComposer();
    }

    private void RenderStates()
    {
        StateBoxes.Children.Clear();
        if (_state != LoadState.Ready) return;
        if (_notice != null) StateBoxes.Children.Add(BuildState(_notice, null, null));
        if (_hub.Settings.AppearOffline == true)
            StateBoxes.Children.Add(BuildState(Strings.Get("FrInvisible"), Strings.Get("FrInvisibleOff"),
                () => SaveAsync(new SocialSettings { AppearOffline = false })));
        if (_hub.Settings.MessagesFrom == SocialSettings.None)
            StateBoxes.Children.Add(BuildState(Strings.Get("DmReceiveOff"), Strings.Get("DmReceiveOn"),
                () => SaveAsync(new SocialSettings { MessagesFrom = SocialSettings.All })));
    }

    private static Border BuildState(string text, string? button, Func<Task>? click)
    {
        var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Hex("#F2DDB8") };
        words.SetResourceReference(TextBlock.FontSizeProperty, "SetRowDescSize");
        ModDialogChrome.SetTightLine(1.35, words);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(words);
        if (button != null)
        {
            var back = new Button { Content = button, MinWidth = 0, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            back.SetResourceReference(StyleProperty, "GlassSideButton");
            back.Click += async (_, _) => await click!();
            Grid.SetColumn(back, 1);
            line.Children.Add(back);
        }
        return new Border
        {
            Child = line, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 12), Background = Hex("#1FF0B232"), BorderBrush = Hex("#59F0B232"), MinHeight = 46,
        };
    }

    private void RenderCenter()
    {
        var friends = _tab != MessagesTab;
        var nobody = friends ? !FriendsView.Groups(_hub).Any() : _hub.Conversations.Count == 0;
        var (title, body, button) = _state switch
        {
            LoadState.Loading => ("FrLoading", null, null),
            LoadState.Failed => ("FrFailedTitle", "DmFailedBody", "DmRetry"),
            _ when !nobody => (friends ? "FrPickTitle" : "DmPickTitle", null, null),
            _ when friends => ("FrEmptyTitle", "FrEmptyBody", "FrAdd"),
            _ => ("DmEmptyTitle", (string?)"DmEmptyBody", (string?)"DmNew"),
        };
        CenterTitle.Text = Strings.Get(title);
        CenterBody.Text = body == null ? "" : Strings.Get(body);
        CenterBody.Visibility = body == null ? Visibility.Collapsed : Visibility.Visible;
        CenterButton.Content = button == null ? null : Strings.Get(button);
        CenterButton.Visibility = button == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RenderHead(SocialPerson person)
    {
        var name = MessagesView.NameOf(person);
        var blocked = _hub.IsBlocked(person.UserId);
        var presence = _hub.PresenceOf(person.UserId);
        var disc = MultiplayerTab.BuildAvatarDisc(name, person.AvatarUrl, 40);
        HeadAvatar.Content = disc;
        HeadName.Text = name;
        HeadStatus.Text = FriendsView.StatusText(_hub.StateOf(person.UserId), blocked, presence, brief: false);
        HeadDot.Fill = DotOf(presence, blocked);
        var main = FriendsView.Main(SocialActions.For(person, _hub, _host));
        MainButton.Tag = main;
        MainButton.Content = main is { } action ? Strings.Get(FriendsView.ActionKey(action)) : null;
        MainButton.Visibility = main == null ? Visibility.Collapsed : Visibility.Visible;
        if (_host.OpenProfile == null) return;
        disc.Cursor = HeadName.Cursor = Cursors.Hand;
        disc.ToolTip = TooltipHelper.Wrap(Strings.Format("MpProfileOpenTip", name));
        disc.MouseLeftButtonUp += HeadName_Click;
        HeadName.MouseLeftButtonUp -= HeadName_Click;
        HeadName.MouseLeftButtonUp += HeadName_Click;
    }

    private void HeadName_Click(object sender, MouseButtonEventArgs e)
    {
        if (_open != null) _host.OpenProfile?.Invoke(_open);
    }

    /// <summary>Where somebody is, as a colour: playing and in a room as in the players panel, connected
    /// in green, away in grey.</summary>
    internal static Brush DotOf(PlayerPresence? presence, bool blocked) => Hex(blocked ? "#E5646C" : presence switch
    {
        null => "#64748B",
        { InGame: true } => "#3B82F6",
        { InRoom: true } => "#F4900C",
        _ => "#4FD68A",
    });

    // ------------------------------------------------------------------- the list

    private void RenderRail()
    {
        var friends = _tab != MessagesTab;
        static string Counted(string key, int n) => n > 0 ? $"{Strings.Get(key)} ({MessagesView.Badge(n)})" : Strings.Get(key);
        RailTabs.SetOptions(new[]
        {
            new SegmentOption(FriendsTab, Counted("FrTabFriends", _hub.Incoming.Count)),
            new SegmentOption(MessagesTab, Counted("DmTitle", _hub.Unread)),
        });
        RailTabs.Selected = friends ? FriendsTab : MessagesTab;
        NewButton.Content = Strings.Get(friends ? "FrAdd" : "DmNew");

        RailRows.Children.Clear();
        if (!friends)
        {
            // Somebody just chosen, with nothing said yet: a line of their own, so the choice is seen.
            if (_open != null && _hub.Conversations.All(c => c.UserId != _open.UserId)) RailRows.Children.Add(BuildTalkRow(_open, null));
            foreach (var c in _hub.Conversations) RailRows.Children.Add(BuildTalkRow(c, c));
            return;
        }
        foreach (var (group, people) in FriendsView.Groups(_hub))
        {
            RailRows.Children.Add(BuildGroupHead(group, people.Count));
            foreach (var person in people) RailRows.Children.Add(BuildFriendRow(person, group));
        }
    }

    private FrameworkElement BuildGroupHead(FriendGroup group, int count)
    {
        var text = Strings.Get(FriendsView.GroupKey(group)).ToUpper(Strings.Culture) + " · " + count.ToString(Strings.Culture);
        var head = new TextBlock
        {
            Text = text, FontWeight = FontWeights.Bold, Margin = new Thickness(9, RailRows.Children.Count == 0 ? 4 : 12, 9, 5),
            TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Hex(group == FriendGroup.Requests ? "#E6C06A" : "#8C9CB1"),
        };
        head.SetResourceReference(TextBlock.FontSizeProperty, "SetGroupLabelSize");
        return head;
    }

    private Button BuildFriendRow(SocialPerson person, FriendGroup group)
    {
        var presence = _hub.PresenceOf(person.UserId);
        var blocked = group == FriendGroup.Blocked;
        var unread = _hub.Conversations.FirstOrDefault(c => c.UserId == person.UserId)?.Unread ?? 0;
        var status = SmallText(FriendsView.StatusText(group == FriendGroup.Requests ? FriendState.Incoming
            : group == FriendGroup.Sent ? FriendState.None : FriendState.Friend, blocked, presence, brief: true), "#A8BCD2");
        var row = BuildRow(person, presence, unread > 0 ? BuildUnreadBadge(unread) : null, status, null, group == FriendGroup.Offline || blocked);

        // What one does most with somebody in this group, without opening anything.
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        void Add(PersonAction action, string? glyph, string? words)
        {
            var b = new Button { MinWidth = 0, MinHeight = 0, Height = 28, Padding = new Thickness(glyph != null ? 8 : 11, 0, glyph != null ? 8 : 11, 0), Margin = new Thickness(buttons.Children.Count == 0 ? 0 : 6, 0, 0, 0) };
            b.SetResourceReference(StyleProperty, "GlassSideButton");
            b.SetResourceReference(FontSizeProperty, "SetControlSize");
            b.Content = glyph == null ? words : new TextBlock
            {
                Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = Hex(action == PersonAction.Accept ? "#6FE0A0" : "#F0A6A6"),
            };
            var says = Strings.Get(FriendsView.ActionKey(action));
            b.ToolTip = TooltipHelper.Wrap(says);
            System.Windows.Automation.AutomationProperties.SetName(b, says);
            System.Windows.Automation.AutomationProperties.SetAutomationId(b, $"{action}:{person.UserId}");
            b.Click += (_, e) => { e.Handled = true; _ = RunAsync(action, person); };
            buttons.Children.Add(b);
        }
        if (group == FriendGroup.Requests)
        {
            Add(PersonAction.Accept, "\uE8FB", null);
            Add(PersonAction.Decline, "\uE711", null);
        }
        else if (!blocked && FriendsView.CanJoin(presence, _host.MyRoom())) Add(PersonAction.JoinRoom, null, Strings.Get("FrJoin"));
        else if (!blocked && FriendsView.CanInvite(presence, _host.MyRoom())) Add(PersonAction.Invite, null, Strings.Get("FrInvite"));
        if (buttons.Children.Count > 0)
        {
            var grid = (Grid)row.Content;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(buttons, 2);
            grid.Children.Add(buttons);
        }
        return row;
    }

    private Button BuildTalkRow(SocialPerson person, MessageConversation? said)
    {
        var unread = said?.Unread > 0;
        var last = SmallText(said == null ? Strings.Get("DmNew") : MessagesView.Preview(said), unread ? "#DCE7F5" : "#A8BCD2");
        if (unread) last.FontWeight = FontWeights.SemiBold;
        var when = new TextBlock { Text = said == null ? "" : MessagesView.When(said.LastAt, DateTime.Now), Foreground = Hex(unread ? "#8CBCF5" : "#8C9CB1") };
        when.SetResourceReference(TextBlock.FontSizeProperty, "SetCaptionSize");
        return BuildRow(person, _hub.PresenceOf(person.UserId), when, last, unread ? BuildUnreadBadge(said!.Unread) : null, quiet: !unread);
    }

    private static TextBlock SmallText(string text, string colour)
    {
        var t = new TextBlock { Text = text, Foreground = Hex(colour) };
        t.SetResourceReference(TextBlock.FontSizeProperty, "SetControlSize");
        return t;
    }

    /// <summary>A person of the list: the photo with where they are, and two lines, each with
    /// something at its right end. Both are always as tall as the unread count, so a name does not
    /// move when its messages are read.</summary>
    private Button BuildRow(SocialPerson person, PlayerPresence? presence, FrameworkElement? topRight, TextBlock second, FrameworkElement? bottomRight, bool quiet)
    {
        var name = MessagesView.NameOf(person);
        var on = _open?.UserId == person.UserId;

        var avatar = new Grid { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center };
        avatar.Children.Add(MultiplayerTab.BuildAvatarDisc(name, person.AvatarUrl, 36));
        if (presence != null && !_hub.IsBlocked(person.UserId))
            avatar.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 11, Height = 11, Fill = DotOf(presence, false), Stroke = Hex("#14243A"), StrokeThickness = 2,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            });

        static Grid Line(TextBlock left, FrameworkElement? right)
        {
            var line = new Grid { MinHeight = 18 };
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.TextTrimming = TextTrimming.CharacterEllipsis;
            left.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(left);
            if (right == null) return line;
            right.Margin = new Thickness(8, 0, 0, 0);
            right.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(right, 1);
            line.Children.Add(right);
            return line;
        }

        var title = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Foreground = Hex(on || !quiet ? "#FFFFFF" : "#DCE7F5") };
        title.SetResourceReference(TextBlock.FontSizeProperty, "SetRowTitleSize");
        var words = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Line(title, topRight));
        words.Children.Add(Line(second, bottomRight));
        Grid.SetColumn(words, 1);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(avatar);
        grid.Children.Add(words);

        var row = new Button
        {
            Content = grid, MinHeight = 54, Margin = new Thickness(0, 0, 0, 2), Padding = new Thickness(9, 6, 9, 6),
            Background = on ? Hex("#233A5C") : Brushes.Transparent, BorderBrush = Brushes.Transparent, Tag = "SocialRailItem",
        };
        row.SetResourceReference(StyleProperty, "GlassChoiceRow");
        System.Windows.Automation.AutomationProperties.SetName(row, name);
        System.Windows.Automation.AutomationProperties.SetAutomationId(row, "Person:" + person.UserId);
        row.Click += (_, _) => _ = OpenAsync(person);
        row.ContextMenu = PersonMenu(person);
        return row;
    }

    /// <summary>"3" in a blue pill: the same one in the list, by the bell and in the menu.</summary>
    internal static Border BuildUnreadBadge(int unread)
    {
        var count = new TextBlock
        {
            Text = MessagesView.Badge(unread), FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        count.SetResourceReference(TextBlock.FontSizeProperty, "SetCaptionSize");
        var badge = new Border { Child = count, MinWidth = 18, MinHeight = 18, Padding = new Thickness(5, 0, 5, 1), CornerRadius = new CornerRadius(9) };
        badge.SetResourceReference(Border.BackgroundProperty, "MpAction");
        return badge;
    }

    // ------------------------------------------------------------------- the conversation

    private void RenderTalk()
    {
        TalkRows.Children.Clear();
        if (_open is not { } person) return;
        if (_more)
        {
            var older = new Button { Content = Strings.Get("DmOlder"), HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 0, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 6, 0, 4) };
            older.SetResourceReference(StyleProperty, "GlassSideButton");
            older.Click += Older_Click;
            TalkRows.Children.Add(older);
        }
        else
        {
            var start = new TextBlock
            {
                Text = Strings.Format("DmStart", MessagesView.NameOf(person)) + "\n" + Strings.Get("DmKept"),
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = Hex("#8C9CB1"), Margin = new Thickness(0, 14, 0, 4),
            };
            start.SetResourceReference(TextBlock.FontSizeProperty, "SetControlSize");
            ModDialogChrome.SetTightLine(1.5, start);
            TalkRows.Children.Add(start);
        }
        foreach (var row in MessagesView.Rows(_messages, _hub.Me))
        {
            if (row.Day is { } day) TalkRows.Children.Add(MultiplayerTab.BuildChatDateSeparator(day));
            TalkRows.Children.Add(BuildBubble(row));
        }
    }

    private static FrameworkElement BuildBubble(MessageRow row)
    {
        var side = row.Mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        var text = ChatText.Build(row.Message.Body, Math.Round(20 * TextScale.CurrentFactor), translate: !row.Mine);
        text.Foreground = Hex("#E8F0FA");
        text.SetResourceReference(Control.FontSizeProperty, "FontSizeBody");
        // The corner beside the time is square, so a run of messages reads as one voice.
        var bubble = new Border
        {
            Child = text,
            Tag = BubbleTag,
            MaxWidth = 400,
            Padding = new Thickness(12, 7, 12, 8),
            HorizontalAlignment = side,
            Background = Hex(row.Mine ? "#2B5590" : "#1E3049"),
            CornerRadius = !row.EndsGroup ? new CornerRadius(12)
                : row.Mine ? new CornerRadius(12, 12, 3, 12) : new CornerRadius(12, 12, 12, 3),
        };
        var stack = new StackPanel { Margin = new Thickness(0, row.StartsGroup ? 8 : 3, 0, 0) };
        stack.Children.Add(bubble);
        if (!row.EndsGroup) return stack;
        var time = new TextBlock
        {
            Text = MessagesView.TimeOf(row.Message.CreatedAt),
            ToolTip = ChatTimeFormat.FormatFull(DateTimeOffset.FromUnixTimeMilliseconds(row.Message.CreatedAt).LocalDateTime, Strings.Culture),
            Foreground = Hex("#8C9CB1"),
            HorizontalAlignment = side,
            Margin = new Thickness(4, 3, 4, 0),
        };
        time.SetResourceReference(TextBlock.FontSizeProperty, "SetCaptionSize");
        stack.Children.Add(time);
        return stack;
    }

    private void ScrollToEnd()
    {
        TalkScroll.UpdateLayout();
        TalkScroll.ScrollToEnd();
    }

    private static SolidColorBrush Hex(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
}
