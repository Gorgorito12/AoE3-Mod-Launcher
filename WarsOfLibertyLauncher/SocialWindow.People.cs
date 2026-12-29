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
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>The left column: the player, the search and everybody.</summary>
public partial class SocialWindow
{
    private readonly Grid _account = new();

    /// <summary>The people the server found, and for which words.</summary>
    private List<SocialPerson> _found = new();
    private string _foundFor = "";

    /// <summary>More would be a list nobody reads: a longer name finds them.</summary>
    private const int MostFound = 30;

    private void RenderAccount()
    {
        var me = _host.Me() ?? new SocialPerson { UserId = _hub.Me };
        var hidden = _hub.Settings.AppearOffline == true;
        var badge = _host.FactsOf(me.UserId).Badge;
        Redraw(_account, new[] { new Piece(KeyOf(me.UserId, MessagesView.NameOf(me), me.AvatarUrl, hidden, badge, AccountOpen), Build) });

        FrameworkElement Build()
        {
            var line = new Grid();
            for (var i = 0; i < 3; i++) line.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(SocialParts.Text(MessagesView.NameOf(me), "RmNameSize", "#FFFFFF", strong: true));
            words.Children.Add(SocialParts.Text(Strings.Get(hidden ? "FrYouAreHidden" : "DmOnline"), "SetControlSize", "#A8BCD2"));
            line.Children.Add(SocialParts.Face(me, (36, 12, 24, 10), Hex(hidden ? "#64748B" : "#4FD68A"), "#0C1728", badge, null, words));
            Grid.SetColumn(words, 1);
            line.Children.Add(words);
            var gear = Tile(SocialParts.Gear(16, "#DCE7F5"), 32);
            if (AccountOpen)
            {
                gear.Background = Hex("#1C4679");
                gear.BorderBrush = Hex("#BF5AA2F5");
            }
            gear.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(gear, 2);
            line.Children.Add(gear);
            return line;
        }
    }

    private static Border Tile(FrameworkElement icon, double size)
    {
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Child = icon, VerticalAlignment = VerticalAlignment.Center };
        tile.SetResourceReference(Border.BackgroundProperty, "WindowSecondary");
        tile.SetResourceReference(Border.BorderBrushProperty, "WindowSecondaryRim");
        return tile;
    }

    // ------------------------------------------------------------------- the search

    private void SearchEntry_TextChanged(object sender, TextChangedEventArgs e)
    {
        var any = SearchEntry.Text.Length > 0;
        SearchPlaceholder.Visibility = any ? Visibility.Hidden : Visibility.Visible;
        SearchClear.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        _searchDelay.Stop();
        if (any) _searchDelay.Start();
        if (_state != LoadState.Ready) return;
        RenderRail();
        RailScroll.ScrollToTop();
    }

    private void SearchEntry_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || SearchEntry.Text.Length == 0) return;
        e.Handled = true;
        SearchEntry.Clear();
    }

    private void SearchClear_Click(object sender, RoutedEventArgs e)
    {
        SearchEntry.Clear();
        SearchEntry.Focus();
    }

    /// <summary>Everybody with an account, by name: the server's part of the search, once the typing
    /// stops. What is already here (friends, who is connected) answers at once without it.</summary>
    private async Task SearchPlayersAsync()
    {
        _searchDelay.Stop();
        var query = SearchEntry.Text.Trim();
        if (_host.Search is not { } search || query.Length < 2 || query == _foundFor) return;
        var found = new List<SocialPerson>();
        try { found = (await search(query)).Select(c => new SocialPerson { UserId = c.Id, DisplayName = c.Label }).ToList(); }
        catch (Exception ex) when (ex is LobbyApiException or HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Friends: the search did not answer: {ex.Message}");
        }
        if (SearchEntry.Text.Trim() != query) return;
        (_found, _foundFor) = (found, query);
        RenderRail();
    }

    private void AddFound(List<Piece> pieces, string query)
    {
        var friends = FriendsView.ByName(_hub.Friends.Where(f => FriendsView.Matches(f, query)));
        if (friends.Count > 0) pieces.Add(HeadingPiece("FrInviteFriends", first: true));
        foreach (var f in friends) pieces.Add(PersonPiece(f, FriendsView.GroupOf(_hub.PresenceOf(f.UserId))));

        // Whoever this window knows of is found at once; the server adds the rest a moment later.
        var known = _hub.Incoming.Concat(_hub.Outgoing).Concat(_hub.Blocked).Concat(_hub.Conversations).Concat(_host.Online()).Where(p => FriendsView.Matches(p, query));
        var answered = _foundFor == query;
        var others = FriendsView.ByName(known.Concat(answered ? _found : new())
            .Where(p => p.UserId != _hub.Me && !_hub.IsFriend(p.UserId)).DistinctBy(p => p.UserId)).Take(MostFound).ToList();
        if (others.Count > 0) pieces.Add(HeadingPiece("FrSearchOthers", first: friends.Count == 0));
        foreach (var p in others) pieces.Add(OtherPiece(p));

        // "Nobody" only when there is nobody left to ask.
        if (friends.Count + others.Count > 0 || (!answered && query.Length >= 2 && _host.Search != null)) return;
        pieces.Add(new Piece(KeyOf("nobody"), () =>
        {
            var none = SocialParts.Text(Strings.Get("FrNobodyFound"), "SetRowDescSize", "#A8BCD2");
            none.Margin = new Thickness(9, 14, 9, 14);
            return none;
        }));
    }

    private Piece HeadingPiece(string key, bool first) => new(KeyOf("heading", key, first), () =>
    {
        var head = SocialParts.Text(Strings.Get(key).ToUpper(Strings.Culture), "SetCaptionSize", "#8C9CB1", strong: true);
        head.Margin = new Thickness(9, first ? 6 : 12, 9, 6);
        return head;
    });

    /// <summary>Somebody found who is not a friend: what they are to the player, or their rank.</summary>
    private Piece OtherPiece(SocialPerson person)
    {
        var id = person.UserId;
        var state = _hub.StateOf(id);
        var blocked = _hub.IsBlocked(id);
        var presence = _hub.PresenceOf(id);
        var facts = _host.FactsOf(id);
        var says = blocked ? Strings.Get("DmBlocked") : state switch
        {
            FriendState.Outgoing => Strings.Get("FrAsked"),
            FriendState.Incoming => Strings.Get("FrAsksYou"),
            _ when facts.Badge is { } b => FriendsView.Dotted(Strings.Get(RankAges.NameKey(b.Age)), EloText(facts)),
            _ => FriendsView.PlaceText(false, presence, brief: true),
        };
        var add = state == FriendState.None && !blocked;
        var on = _open?.UserId == id;
        return new Piece(KeyOf("other", id, MessagesView.NameOf(person), person.AvatarUrl, presence, says, facts.Badge, add, on), () =>
            RowButton(person, on, PersonLine(person, (38, 12, 22, 9), "#0C1728",
                SocialParts.Text(MessagesView.NameOf(person), "SetRowTitleSize", "#FFFFFF", strong: true),
                SocialParts.Text(says, "SetControlSize", "#A8BCD2"),
                add ? ActionButton(PersonAction.AddFriend, person, 28, 11, "SetControlSize") : null)));
    }

    private static string EloText(PersonFacts facts) => facts.Elo is { } elo ? ((int)Math.Round(elo)).ToString(Strings.Culture) : "";

    // ------------------------------------------------------------------- the list

    private void RenderRail()
    {
        var pieces = new List<Piece>();
        var query = SearchEntry.Text.Trim();
        if (query.Length > 0)
        {
            AddFound(pieces, query);
            Redraw(RailRows, pieces);
            return;
        }
        foreach (var person in FriendsView.ByName(_hub.Incoming)) pieces.Add(RequestPiece(person));
        foreach (var (group, people) in FriendsView.Groups(_hub, _open))
        {
            pieces.Add(GroupPiece(group, people.Count, first: pieces.Count == 0));
            if (!_folded.Contains(group)) pieces.AddRange(people.Select(p => PersonPiece(p, group)));
        }
        Redraw(RailRows, pieces);
    }

    /// <summary>Somebody waiting for an answer: a card with both, above everything else.</summary>
    private Piece RequestPiece(SocialPerson person)
    {
        var name = MessagesView.NameOf(person);
        return new Piece(KeyOf("request", person.UserId, name, person.AvatarUrl, _hub.PresenceOf(person.UserId), _host.FactsOf(person.UserId).Badge), () =>
        {
            var who = new Button
            {
                Style = (Style)FindResource("FriendsQuietButton"),
                Content = PersonLine(person, (38, 12, 22, 9), "#15294A",
                    SocialParts.Text(name, "SetRowTitleSize", "#FFFFFF", strong: true), SocialParts.Text(Strings.Get("FrRequestBody"), "SetControlSize", "#C3D2E5")),
            };
            Names(who, person);
            var buttons = new TwoButtons();
            buttons.Add(ActionButton(PersonAction.Accept, person, 30, 10, "SetRowDescSize"));
            buttons.Add(ActionButton(PersonAction.Decline, person, 30, 10, "SetRowDescSize"));
            var stack = new StackPanel();
            stack.Children.Add(who);
            stack.Children.Add(buttons.Grid);
            return new Border
            {
                Child = stack, Padding = new Thickness(11), Margin = new Thickness(0, 0, 0, 8), CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1), Background = Hex("#242F7FE0"), BorderBrush = Hex("#665AA2F5"),
            };
        });
    }

    /// <summary>Two buttons of the same width, 7 apart, 10 under what is above.</summary>
    private sealed class TwoButtons
    {
        internal Grid Grid { get; } = new() { Margin = new Thickness(0, 10, 0, 0) };

        internal TwoButtons()
        {
            Grid.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            Grid.ColumnDefinitions.Add(new ColumnDefinition());
        }

        internal void Add(UIElement button)
        {
            System.Windows.Controls.Grid.SetColumn(button, Grid.Children.Count * 2);
            Grid.Children.Add(button);
        }
    }

    private Piece GroupPiece(FriendGroup group, int count, bool first)
    {
        var folded = _folded.Contains(group);
        return new Piece(KeyOf("group", group, count, first, folded), () =>
        {
            var chevron = SocialParts.Icon(SocialParts.ChevronIcon, 13, "#8C9CB1", 1.9);
            chevron.RenderTransformOrigin = new Point(.5, .5);
            if (folded) chevron.RenderTransform = new RotateTransform(-90);
            var title = SocialParts.Text(Strings.Get(FriendsView.GroupKey(group)).ToUpper(Strings.Culture), "SetCaptionSize", "#8C9CB1", strong: true);
            title.Margin = new Thickness(6, 0, 0, 0);
            var number = SocialParts.Text(count.ToString(Strings.Culture), "SetCaptionSize", "#8C9CB1", strong: true);
            number.FontFamily = new FontFamily("Consolas, Courier New");
            number.Margin = new Thickness(8, 1, 0, 0);
            var line = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(chevron);
            Grid.SetColumn(title, 1);
            line.Children.Add(title);
            Grid.SetColumn(number, 2);
            line.Children.Add(number);
            var head = new Button
            {
                Style = (Style)FindResource("FriendsQuietButton"), Content = line, MinHeight = 26,
                Padding = new Thickness(6, 0, 9, 0), Margin = new Thickness(0, first ? 2 : 10, 0, 0),
            };
            AutomationProperties.SetAutomationId(head, "Group:" + group);
            AutomationProperties.SetName(head, $"{Strings.Get(FriendsView.GroupKey(group))} ({count})");
            head.Click += (_, _) =>
            {
                if (!_folded.Remove(group)) _folded.Add(group);
                RenderRail();
            };
            return head;
        });
    }

    private Piece PersonPiece(SocialPerson person, FriendGroup group)
    {
        var id = person.UserId;
        var name = MessagesView.NameOf(person);
        var presence = _hub.PresenceOf(id);
        var blocked = _hub.IsBlocked(id);
        var room = _host.RoomAt(presence);
        var mine = _host.Mine()?.Room;
        var line = FriendsView.LineOf(blocked, presence, _hub.Conversations.FirstOrDefault(c => c.UserId == id), room, DateTime.Now, mine, _host.Ended(id));
        var on = _open?.UserId == id;

        // What one does most with somebody in this place, without opening anything. What they wrote comes
        // first: then the row is about that.
        PersonAction? action = line.Kind == FriendLineKind.Unread || blocked ? null
            : group == FriendGroup.Now && FriendsView.CanJoin(presence, mine, room) ? PersonAction.JoinRoom
            : group is FriendGroup.Now or FriendGroup.Online or FriendGroup.Others && FriendsView.CanInvite(presence, mine) ? PersonAction.Invite : null;
        var invited = action == PersonAction.Invite && _host.Invited(id);
        return new Piece(KeyOf("row", id, name, person.AvatarUrl, presence, blocked, on, line, _host.FactsOf(id).Badge, action, invited), () =>
        {
            var quiet = presence == null && line.Unread == 0 && !on;
            FrameworkElement? end = action is not { } act ? null
                : invited ? SocialParts.Done("FrInviteSent")
                : ActionButton(act, person, 28, act == PersonAction.JoinRoom ? 12 : 11, "SetControlSize");
            return RowButton(person, on, PersonLine(person, (38, 12, 22, 9), "#0C1728",
                Spread(SocialParts.Text(name, "SetRowTitleSize", quiet ? "#C3D2E5" : "#FFFFFF", strong: true),
                    line.When.Length == 0 ? null : SocialParts.Text(line.When, "SetCaptionSize", "#8CBCF5")),
                SecondLine(line), end));
        });
    }

    /// <summary>The line under the name, always as tall as the unread count, so nothing moves when the
    /// messages are read.</summary>
    private static FrameworkElement SecondLine(FriendLine line)
    {
        var text = SocialParts.Text(line.Text, "SetControlSize", line.Kind switch
        {
            FriendLineKind.Unread => "#E8F0FA",
            FriendLineKind.Room => "#F5BD76",
            FriendLineKind.Game => "#8CBCF5",
            FriendLineKind.Won => "#7FE0A8",
            FriendLineKind.Lost => "#F0A6A6",
            _ => "#A8BCD2",
        }, strong: line.Kind == FriendLineKind.Unread);
        if (line.Tail.Length == 0) return Spread(text, line.Unread > 0 ? BuildUnreadBadge(line.Unread) : null);
        // The seats stay whole and right after the title: it is the title that gives way.
        var tail = SocialParts.Text(line.Tail, "SetControlSize", "#A8BCD2");
        tail.Foreground = text.Foreground;
        tail.TextTrimming = TextTrimming.None;
        var both = new Grid { MinHeight = 18, HorizontalAlignment = HorizontalAlignment.Left };
        both.ColumnDefinitions.Add(new ColumnDefinition());
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        both.Children.Add(text);
        Grid.SetColumn(tail, 1);
        both.Children.Add(tail);
        return both;
    }

    private static Grid Spread(TextBlock left, FrameworkElement? right)
    {
        var line = new Grid { MinHeight = 18 };
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(left);
        if (right == null) return line;
        right.Margin = new Thickness(8, 0, 0, 0);
        right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(right, 1);
        line.Children.Add(right);
        return line;
    }

    private Button RowButton(SocialPerson person, bool on, Grid line)
    {
        var row = new Button
        {
            Content = line, MinHeight = 54, Margin = new Thickness(0, 0, 0, 1), Padding = new Thickness(8, 4, 8, 4), Tag = "SocialRailItem",
            Background = on ? Hex("#3D2F7FE0") : Brushes.Transparent, BorderBrush = on ? Hex("#8C5AA2F5") : Brushes.Transparent,
        };
        row.SetResourceReference(StyleProperty, "GlassChoiceRow");
        Names(row, person);
        return row;
    }

    /// <summary>A person that opens with a click, with their menu on the right button.</summary>
    private void Names(Button row, SocialPerson person)
    {
        AutomationProperties.SetName(row, MessagesView.NameOf(person));
        AutomationProperties.SetAutomationId(row, "Person:" + person.UserId);
        row.Click += (_, _) => _ = OpenAsync(person);
        row.ContextMenu = PersonMenu(person);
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
}
