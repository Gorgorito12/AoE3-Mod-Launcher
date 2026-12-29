using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// Friends and private messages (design 141): one list on the left, with a search over everybody; on the
/// right what is going on now, or the conversation with the chosen one.
///
/// <para>It draws and asks. What there is to draw is <see cref="SocialHub"/>'s, which the multiplayer
/// tab keeps with or without this window, and <see cref="SocialHost"/>'s (rooms, badges, records); the
/// rules are <see cref="FriendsView"/>'s and <see cref="MessagesView"/>'s. Only the conversation on
/// screen lives here.</para>
///
/// <para>Each part is drawn again only when something in it changed (<see cref="Redraw"/>). The rooms are
/// asked for every 5 s and people come and go all the time: rebuilt every time, a row would lose the
/// pointer over it, the keyboard focus and a click half done.</para>
/// </summary>
public partial class SocialWindow : Window
{
    private enum LoadState { Loading, Ready, Failed }

    internal const string BubbleTag = "MessageBubble";

    /// <summary>Below this the header has no room for the big badge and the record.</summary>
    internal const double WideFrom = 900;

    private readonly SocialHub _hub;
    private readonly SocialHost _host;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(300) };

    private LoadState _state = LoadState.Loading;
    private SocialPerson? _open;
    private List<DirectMessage> _messages = new();
    private bool _more;
    private bool _busy;

    /// <summary>Something that did not go, with no conversation on screen to say it in.</summary>
    private string? _notice;

    /// <summary>What was being written to each person: changing conversation does not lose it.</summary>
    private readonly Dictionary<string, string> _drafts = new(StringComparer.Ordinal);

    /// <summary>Whether the server takes answers: it says so with each page.</summary>
    private bool _canReply;

    /// <summary>What each part drew last (<see cref="Redraw"/>).</summary>
    private readonly KeyedPanel _drawn = new();

    private readonly HashSet<FriendGroup> _folded = new(Enum.GetValues<FriendGroup>().Where(FriendsView.FoldedAtFirst));

    /// <summary>Whose conversation is on screen; null with "Right now".</summary>
    internal SocialPerson? OpenPerson => _open;

    internal SocialWindow(SocialHub hub, SocialHost? host = null)
    {
        InitializeComponent();
        _talkPicked = ChatSelection.Attach(TalkRows, TalkScroll, notice: true);
        _hub = hub;
        _host = host ?? new SocialHost();
        _hub.Changed += Render;
        _tick.Tick += (_, _) => OnTick();
        _searchDelay.Tick += (_, _) => _ = SearchPlayersAsync();
        Closed += (_, _) =>
        {
            _hub.Changed -= Render;
            _tick.Stop();
            _searchDelay.Stop();
        };
        // Back in front of the player: what arrived meanwhile is being read now.
        Activated += (_, _) => _ = MarkReadAsync();
        SizeChanged += (_, e) =>
        {
            if (_state == LoadState.Ready && (e.PreviousSize.Width >= WideFrom) != (e.NewSize.Width >= WideFrom)) Render();
        };
        AccountButton.Content = _account;
        StripCard.Child = _strip;
        MatchCard.Child = _match;
        HeadCard.SizeChanged += (_, _) => PlaceHeadGlow();
        SearchGlyph.Content = SocialParts.Icon(SocialParts.SearchIcon, 15, "#8C9CB1", 1.8);
        SearchClear.Content = SocialParts.Icon(SocialParts.ClearIcon, 12, "#A8BCD2", 2);
        ApplyStrings();
        Render();
    }

    private bool Wide => (ActualWidth > 0 ? ActualWidth : Width) >= WideFrom;

    /// <summary>A new language with the window open: its fixed texts, then every part (their keys carry the
    /// language, so each is drawn again).</summary>
    internal void ChangeLanguage()
    {
        ApplyStrings();
        Render();
    }

    internal void ApplyStrings()
    {
        Title = Strings.Get("FrTitle");
        TitleBarControl.Title = Title;
        SendButton.Content = Strings.Get("DmSend");
        ReplyBar.Draw();
        // Its own words are written once.
        _pickSearch = null;
        SearchPlaceholder.Text = Strings.Get("FrSearch");
        AutomationProperties.SetName(SearchEntry, Strings.Get("FrSearch"));
        AutomationProperties.SetName(SearchClear, Strings.Get("FrSearchClear"));
        SearchClear.ToolTip = TooltipHelper.Wrap(Strings.Get("FrSearchClear"));
        AutomationProperties.SetName(AccountButton, Strings.Get("FrAccount"));
        AutomationProperties.SetName(AccountShade, Strings.Get("DlgClose"));
        AutomationProperties.SetName(Entry, Strings.Get("DmTitle"));
        MessagesOffText.Text = Strings.Get("DmReceiveOff");
        MessagesOnButton.Content = Strings.Get("DmReceiveOn");
        ModDialogChrome.SetTightLine(1.5, CenterBody);
        ModDialogChrome.SetTightLine(1.35, CenterTitle, SendNotice, MessagesOffText);
    }

    // ------------------------------------------------------------------- loading

    internal async Task LoadAsync(SocialPerson? open = null, string? draft = null)
    {
        _host.RefreshRooms?.Invoke(true);
        _tick.Start();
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
        if (_state == LoadState.Ready && (open ?? _open) is { } first) await OpenAsync(first, draft);
        else Render();
    }

    /// <summary>The rooms move and the minutes pass with the window open.</summary>
    private void OnTick()
    {
        if (WindowState == WindowState.Minimized) return;
        _host.RefreshRooms?.Invoke(false);
        RefreshPresence();
        AskMatches();
    }

    /// <summary>Show the conversation with a person, whether or not there is one yet.</summary>
    /// <param name="draft">What the box says when nothing was being written to them: it never replaces
    /// words of the player's own, nor is it sent by itself.</param>
    internal async Task OpenAsync(SocialPerson person, string? draft = null)
    {
        _notice = null;
        if (_open?.UserId != person.UserId)
        {
            CloseAgainst();
            _open = person;
            _messages = new();
            _more = false;
            _talkPicked.StartOver();
            SendNotice.Visibility = Visibility.Collapsed;
            Entry.Text = _drafts.GetValueOrDefault(person.UserId, "");
            Entry.CaretIndex = Entry.Text.Length;
            ReplyBar.Said = null;
        }
        if (!string.IsNullOrEmpty(draft) && string.IsNullOrWhiteSpace(Entry.Text))
        {
            Entry.Text = draft;
            Entry.CaretIndex = draft.Length;
        }
        // Found: the list goes back to being the list.
        SearchEntry.Clear();
        Render();
        // The matches of the two are between their messages.
        _host.AskHistory?.Invoke();
        try
        {
            var page = await _hub.PageAsync(person.UserId);
            if (_open?.UserId != person.UserId) return;
            if (page.User != null) _open = page.User;
            _messages = MessagesView.Merge(_messages, page.Messages);
            _more = page.More;
            _canReply = page.CanReply == true;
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

    /// <summary>Back to "Right now". What was being written is kept.</summary>
    internal void ShowHome()
    {
        CloseAgainst();
        _open = null;
        _messages = new();
        _more = false;
        Render();
        HomePane.ScrollToTop();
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
        RenderTalk();
        // The player's own, written in another launcher of theirs, is always in sight.
        if (message.FromId == _hub.Me) _talkPicked.ScrollToEnd();
        else _talkPicked.Arrived();
        _ = MarkReadAsync();
    }

    /// <summary>Somebody connected, left or changed place, or a room did: everything but the messages, and
    /// those too when a match between them is new or can no longer be played again.</summary>
    internal void RefreshPresence()
    {
        if (_state != LoadState.Ready) return;
        DrawPresence();
        if (_open == null || TalkStamp() == _talkStamp) return;
        RenderTalk();
        _talkPicked.Arrived(counts: false);
    }

    private void DrawPresence()
    {
        RenderAccount();
        RenderRail();
        if (_open == null)
        {
            RenderHome();
            return;
        }
        RenderHead(_open);
        RenderStrip(_open);
        if (AgainstOpen) FillAgainst(_open);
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
        if (e.Key == Key.Escape && ReplyBar.Cancel()) e.Handled = true;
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
            var sent = await _hub.SendAsync(person, body, long.TryParse(ReplyBar.Said?.Id, out var answered) ? answered : null);
            _drafts.Remove(person.UserId);
            if (sent != null && _open?.UserId == person.UserId)
            {
                _messages = MessagesView.Merge(_messages, new[] { sent });
                Entry.Clear();
                ReplyBar.Said = null;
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
            RenderHome();
            return;
        }
        SendNotice.Text = text;
        SendNotice.Visibility = Visibility.Visible;
        ComposerCard.Visibility = Visibility.Visible;
    }

    private void RefreshComposer()
    {
        EntryPlaceholder.Visibility = Entry.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EntryCount.Visibility = Entry.Text.Length >= MessagesView.CountFrom ? Visibility.Visible : Visibility.Collapsed;
        EntryCount.Text = $"{Entry.Text.Length}/{MessagesView.MaxBody}";
        SendButton.IsEnabled = !_busy && Entry.Text.Trim().Length > 0;
    }

    // ------------------------------------------------------------------- actions

    internal ContextMenu PersonMenu(SocialPerson person)
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(StyleProperty, "LibraryMenu");
        // Filled as it opens: by then they may have connected, or stopped being friends.
        // With the conversation on screen, writing to them is the box under it.
        menu.Opened += (_, _) => SocialActions.Fill(menu, person, _hub, _host, a => _ = RunAsync(a, person),
            except: _open?.UserId == person.UserId ? PersonAction.Write : null);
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
            if (await SocialActions.RunAsync(action, person, _hub, _host, this, (p, draft) => _ = OpenAsync(p, draft)) is { } failed) Say(failed);
        }
        finally
        {
            _busy = false;
            RefreshComposer();
        }
    }

    /// <summary>Something that opens a room, one at a time like every other action.</summary>
    private async Task WhileBusyAsync(Func<Task> act)
    {
        if (_busy) return;
        _busy = true;
        try { await act(); }
        finally
        {
            _busy = false;
            RefreshComposer();
        }
        RefreshPresence();
    }

    private async Task SaveAsync(SocialSettings change)
    {
        if (!await MultiplayerTab.TrySaveSocialAsync(_hub, change)) Say(Strings.Get("DmActionFailed"));
    }

    private void MessagesOnButton_Click(object sender, RoutedEventArgs e) => _ = SaveAsync(new SocialSettings { MessagesFrom = SocialSettings.All });

    private void CenterButton_Click(object sender, RoutedEventArgs e)
    {
        _state = LoadState.Loading;
        Render();
        _ = LoadAsync();
    }

    // ------------------------------------------------------------------- drawing

    internal void Render()
    {
        var ready = _state == LoadState.Ready;
        ReadyPane.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        CenterCard.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        if (ready) FillAccount();
        else CloseAccount();
        if (!ready)
        {
            var failed = _state == LoadState.Failed;
            CenterTitle.Text = Strings.Get(failed ? "FrFailedTitle" : "FrLoading");
            CenterBody.Text = Strings.Get("DmFailedBody");
            CenterButton.Content = Strings.Get("DmRetry");
            CenterBody.Visibility = CenterButton.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
            return;
        }
        HomePane.Visibility = _open == null ? Visibility.Visible : Visibility.Collapsed;
        TalkPane.Visibility = _open == null ? Visibility.Collapsed : Visibility.Visible;
        DrawPresence();
        if (_open is not { } person) return;
        RenderTalk();
        var blocked = _hub.IsBlocked(person.UserId);
        EntryPlaceholder.Text = Strings.Format("DmPlaceholder", MessagesView.NameOf(person));
        Composer.Visibility = blocked ? Visibility.Collapsed : Visibility.Visible;
        ComposerCard.Visibility = blocked && SendNotice.Visibility != Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        MessagesOff.Visibility = !blocked && _hub.Settings.MessagesFrom == SocialSettings.None ? Visibility.Visible : Visibility.Collapsed;
        SendNotice.Margin = new Thickness(0, 0, 0, blocked ? 0 : 8);
        RefreshComposer();
    }

    /// <summary>Put a panel as the pieces say, keeping what did not change (<see cref="KeyedPanel"/>).</summary>
    private void Redraw(Panel panel, IEnumerable<Piece> pieces) => _drawn.Redraw(panel, pieces);

    private static string KeyOf(params object?[] parts) => KeyedPanel.KeyOf(parts);

    private static SolidColorBrush Hex(string hex) => SocialParts.Hex(hex);

    /// <summary>A person as the lists draw them: the photo with its badge, and two lines.</summary>
    /// <param name="end">What stands at the right, in order.</param>
    private Grid PersonLine(SocialPerson person, (double Avatar, double Dot, double Badge, double Gap) size, string ring,
        FrameworkElement title, FrameworkElement second, params FrameworkElement?[] end)
    {
        var presence = _hub.PresenceOf(person.UserId);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        var dot = presence == null || _hub.IsBlocked(person.UserId) ? null : SocialParts.DotOf(presence, false);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(title);
        words.Children.Add(second);
        var badge = _host.FactsOf(person.UserId).Badge;
        line.Children.Add(SocialParts.Face(person, size, dot, ring, badge, TipOf(badge), words));
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        foreach (var part in end)
        {
            if (part == null) continue;
            part.VerticalAlignment = VerticalAlignment.Center;
            if (part.Margin == default) part.Margin = new Thickness(size.Gap, 0, 0, 0);
            Grid.SetColumn(part, line.ColumnDefinitions.Count);
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(part);
        }
        return line;
    }

    /// <summary>"Tell me" with its bell, or "We will tell you" once asked: the one of the rooms list.</summary>
    private Button TellButton(SocialPerson person, bool told, double height, string words = "RmActTellMe", string tip = "RmBellEnds")
    {
        var button = ActionButton(PersonAction.TellMe, person, height, 0, "SetRowDescSize", Strings.Get(words));
        MultiplayerTab.DressTellMe(button, told, words, tip);
        if (told) AutomationProperties.SetName(button, FriendsView.Dotted(Strings.Get("RmBellOn"), MessagesView.NameOf(person)));
        return button;
    }

    private string? TipOf(ShownBadge? badge) => badge is { } shown ? _host.BadgeTip(shown) : null;

    private Button ActionButton(PersonAction action, SocialPerson person, double height, double pad, string sizeKey, string? words = null)
    {
        var button = SocialParts.ActionButton(action, person, words ?? Strings.Get(FriendsView.ButtonKey(action)), height, pad, sizeKey);
        button.Click += (_, e) =>
        {
            e.Handled = true;
            _ = RunAsync(action, person);
        };
        return button;
    }
}
