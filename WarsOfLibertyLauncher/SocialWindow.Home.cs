using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>"Right now": with nobody chosen, what there is to do with the friends, each with its button.
/// With no friends yet, the people the player already met.</summary>
public partial class SocialWindow
{
    private const string FigureFont = "Consolas, Courier New";

    /// <summary>Six is two columns of three: more is a list, and the search is right there.</summary>
    private const int MostSuggested = 6;

    private void RenderHome()
    {
        var pieces = new List<Piece>();
        _matchesInSight.Clear();
        var own = _host.Mine();
        var mine = own?.Room;
        var unread = _hub.Conversations.Where(c => c.Unread > 0 && !_hub.IsBlocked(c.UserId)).ToList();
        var anyFriend = _hub.Friends.Count > 0;
        if (anyFriend || unread.Count > 0 || mine is { InGame: false }) pieces.Add(new Piece(KeyOf("now"), () =>
        {
            var title = SocialParts.Serif(Strings.Get("FrNow"), "SetPageTitleSize");
            title.Margin = new Thickness(0, 0, 0, 12);
            return title;
        }));
        if (_notice is { } notice) pieces.Add(new Piece(KeyOf("notice", notice), () =>
        {
            var words = SocialParts.Text(notice, "SetRowDescSize", "#F5BD76");
            words.TextWrapping = TextWrapping.Wrap;
            words.Margin = new Thickness(0, 0, 0, 12);
            return words;
        }));

        var friends = FriendsView.ByName(_hub.Friends);
        if (own != null && mine is { InGame: false }) pieces.Add(OwnRoomPiece(own, friends));
        else if (mine == null)
            foreach (var f in friends)
                if (_hub.PresenceOf(f.UserId) is { InRoom: true } at && _host.RoomAt(at) is { } room && FriendsView.CanJoin(at, null, room))
                    pieces.Add(FriendRoomPiece(f, room));

        // Whom to play with goes before what was written; with nobody connected it can only be offered, at the end.
        var picks = _host.MayOpen && anyFriend ? PicksPiece(friends) : null;
        if (picks is { } play) pieces.Add(play);

        if (unread.Count > 0) pieces.Add(SectionPiece("FrUnread", unread.Select(c => (
            Key: KeyOf(c.UserId, c.LastId, MessagesView.When(c.LastAt, DateTime.Now)),
            Row: (Func<FrameworkElement>)(() => HomeLine(c, MessagesView.Preview(c),
                SocialParts.Text(MessagesView.When(c.LastAt, DateTime.Now), "SetDescSize", "#8CBCF5"),
                ActionButton(PersonAction.Write, c, 30, 13, "SetRowDescSize", Strings.Get("FrReply")))), (SocialPerson)c))));

        var ended = FriendResults.Rows(friends, _host.Ended);
        if (ended.Count > 0) pieces.Add(SectionPiece("FrJustPlayed", ended.Select(r => EndedRow(r.People, r.Result, mine))));

        var playing = friends.Where(f => _hub.PresenceOf(f.UserId) is { InGame: true }).ToList();
        if (playing.Count > 0) pieces.Add(SectionPiece("FrInGame", playing.Select(f =>
        {
            var match = _host.RoomAt(_hub.PresenceOf(f.UserId));
            var tell = match != null && _host.TellMe != null;
            var told = tell && _host.Told(match!.Id);
            var (arrow, open) = match == null ? (false, null) : FoldOf(f, match.Id, playing.Count);
            // Unfolded, the minutes are in the match itself.
            var says = match == null ? Strings.Get("FrInGame") : FriendsView.Dotted(match.ShortTitle, match.Kind, open == null ? match.Playing ?? "" : "");
            return (KeyOf(f.UserId, says, tell, told, arrow, open == null ? "" : MatchKey(open)), (Func<FrameworkElement>)(() =>
            {
                var line = HomeLine(f, says, tell ? TellButton(f, told, 30) : null, arrow ? FoldButton(f, match!.Id, open != null, 8) : null);
                if (open == null) return line;
                var both = new StackPanel();
                both.Children.Add(line);
                var under = BuildMatch(open);
                under.Margin = new Thickness(18, 12, 18, 15);
                both.Children.Add(under);
                return both;
            }), f);
        })));

        if (picks == null && _host.MayOpen && anyFriend) pieces.Add(new Piece(KeyOf("play"), BuildPlayCard));
        if (!anyFriend) pieces.AddRange(NoFriends());
        Redraw(HomeRows, pieces);
        AskMatches();
    }

    private static Border Card(UIElement content, Thickness padding) => new()
    {
        Child = content, Padding = padding, Margin = new Thickness(0, 0, 0, 14), CornerRadius = new CornerRadius(12),
        BorderThickness = new Thickness(1), Background = Hex("#800A1321"), BorderBrush = Hex("#14FFFFFF"),
    };

    private static Border Rule() => new() { Height = 1, Margin = new Thickness(14, 0, 14, 0), Background = Hex("#12FFFFFF") };

    /// <summary>A heading and a line per person, each with a rule above it.</summary>
    private Piece SectionPiece(string titleKey, IEnumerable<(string Key, Func<FrameworkElement> Row, SocialPerson Person)> rows)
    {
        var list = rows.ToList();
        return new Piece(KeyOf("section", titleKey, string.Join("\n", list.Select(r => r.Key + PersonKey(r.Person)))), () =>
        {
            var stack = new StackPanel();
            var head = SocialParts.Text(Strings.Get(titleKey), "SetRowTitleSize", "#F0F5FB", strong: true);
            head.Margin = new Thickness(18, 13, 18, 9);
            stack.Children.Add(head);
            foreach (var row in list)
            {
                stack.Children.Add(Rule());
                stack.Children.Add(row.Row());
            }
            return Card(stack, new Thickness(0, 0, 0, 3));
        });
    }

    private string PersonKey(SocialPerson p) => KeyOf(p.UserId, MessagesView.NameOf(p), p.AvatarUrl, _hub.PresenceOf(p.UserId), _host.FactsOf(p.UserId));

    private Grid HomeLine(SocialPerson person, string says, params FrameworkElement?[] end)
        => HomeLine(person, SocialParts.Text(MessagesView.NameOf(person), "SetRowTitleSize", "#FFFFFF", strong: true), says, end);

    private Grid HomeLine(SocialPerson person, TextBlock title, string says, params FrameworkElement?[] end)
    {
        var line = PersonLine(person, (34, 11, 26, 10), "#0C1728", title, SocialParts.Text(says, "SetRowDescSize", "#A8BCD2"), end);
        line.MinHeight = 52;
        line.Margin = new Thickness(14, 0, 14, 0);
        return line;
    }

    // ------------------------------------------------------------------- the rooms

    /// <summary>The player's own room: who came, who was called and who can be, in that order. With no seat
    /// left nobody else is called.</summary>
    private Piece OwnRoomPiece(OwnRoom own, List<SocialPerson> everybody)
    {
        var room = own.Room;
        var says = FriendsView.Dotted(room.Title, own.Access, FriendsView.Players(room));
        bool Inside(SocialPerson f) => _hub.PresenceOf(f.UserId)?.LobbyId == room.Id;
        var friends = everybody.Where(f => Inside(f) || FriendsView.CanInvite(_hub.PresenceOf(f.UserId), room))
            .OrderBy(f => Inside(f) ? 0 : _host.Invited(f.UserId) ? 1 : 2).ToList();
        var full = room.Seated >= room.Seats;
        return new Piece(KeyOf("mine", room.Id, says, own.Alone, full, string.Join("\n", friends.Select(f => PersonKey(f) + Inside(f) + _host.Invited(f.UserId)))), () =>
        {
            var head = new Grid { Margin = new Thickness(18, 16, 18, 16) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(ModTile(room.ModId, 42, 10));
            var words = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(SocialParts.Serif(Strings.Get("FrMyRoom"), "DialogSubheadSize"));
            words.Children.Add(SocialParts.Text(says, "DialogBodySize", "#C3D2E5"));
            Grid.SetColumn(words, 1);
            head.Children.Add(words);
            if (_host.LeaveRoom is { } leave)
            {
                var close = PlainButton(own.Alone ? "FrCloseRoom" : "FrLeaveRoom", 32, 14, "SetRowDescSize", leave);
                close.Margin = new Thickness(14, 0, 0, 0);
                AutomationProperties.SetAutomationId(close, "LeaveRoom");
                Grid.SetColumn(close, 2);
                head.Children.Add(close);
            }
            var stack = new StackPanel();
            stack.Children.Add(head);
            foreach (var f in friends)
            {
                stack.Children.Add(Rule());
                stack.Children.Add(HomeLine(f, Inside(f) ? Strings.Get("FrInYourRoom") : FriendsView.PlaceText(false, _hub.PresenceOf(f.UserId), brief: true),
                    Inside(f) ? SocialParts.Done("FrCameIn", 14, "SetRowDescSize")
                    : _host.Invited(f.UserId) ? SocialParts.Done("FrInviteSent", 14, "SetRowDescSize")
                    : full ? null : ActionButton(PersonAction.Invite, f, 30, 14, "SetRowDescSize")));
            }
            return Card(stack, new Thickness(0, 0, 0, friends.Count == 0 ? 0 : 3));
        });
    }

    /// <summary>The icon stands on a tile of its own: most are cut out, and alone they float.</summary>
    private Border ModTile(string modId, double size, double radius) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(radius), VerticalAlignment = VerticalAlignment.Center, Background = Hex("#1A2C48"),
        Child = new Border { CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1), BorderBrush = Hex("#29FFFFFF"), Background = _host.ModIcon(modId) },
    };

    /// <summary>A friend's open room, over the picture of its mod: the one thing here worth a big card.</summary>
    private Piece FriendRoomPiece(SocialPerson person, FriendRoom room)
    {
        var name = MessagesView.NameOf(person);
        var facts = _host.FactsOf(person.UserId);
        return new Piece(KeyOf("room", PersonKey(person), room), () =>
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var title = SocialParts.Serif(Strings.Format("FrHasRoom", name), "DialogSubheadSize");
            // The end of the sentence is what matters, so a long name takes a second line.
            title.TextWrapping = TextWrapping.Wrap;
            words.Children.Add(title);
            words.Children.Add(SocialParts.Text(room.Title, "DialogBodySize", "#DCE7F5"));
            var who = new Grid();
            who.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            who.ColumnDefinitions.Add(new ColumnDefinition());
            who.Children.Add(SocialParts.Face(person, (46, 14, 34, 13), SocialParts.DotOf(_hub.PresenceOf(person.UserId), false), "#0B1526",
                facts.Badge, TipOf(facts.Badge), words));
            Grid.SetColumn(words, 1);
            who.Children.Add(words);

            var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            void Chip(string text, string colour)
            {
                if (text.Length == 0) return;
                var t = SocialParts.Text(text, "SetDescSize", colour, strong: true);
                chips.Children.Add(new Border
                {
                    Child = t, Height = Math.Round(24 * Services.TextScale.CurrentFactor), Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 4, 8, 0),
                    BorderThickness = new Thickness(1), Background = Hex("#B8060C16"), BorderBrush = Hex("#29FFFFFF"),
                });
            }
            Chip(room.Kind, "#F2D98F");
            Chip(FriendsView.Players(room), "#DCE7F5");
            Chip(FriendsView.Ping(room), "#7FE0A8");

            var act = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            act.Children.Add(ActionButton(PersonAction.JoinRoom, person, 36, 18, "DialogBodySize", Strings.Get("FrDoJoinRoom")));
            if (facts.Games > 0)
            {
                var record = SocialParts.Text("", "SetRowDescSize", "#C3D2E5");
                record.Margin = new Thickness(14, 0, 0, 0);
                record.Inlines.Add(new Run(Strings.Get("FrAgainst") + " "));
                AddRecord(record, facts);
                act.Children.Add(record);
            }
            var stack = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            stack.Children.Add(who);
            stack.Children.Add(chips);
            stack.Children.Add(act);

            // The picture stops inside the rim: under it, a bright sky would draw the rim itself.
            var picture = new Border { CornerRadius = new CornerRadius(13) };
            if (_host.ModPicture(room.ModId) is { } art)
            {
                var brush = art.Clone();
                brush.Stretch = Stretch.UniformToFill;
                brush.AlignmentX = AlignmentX.Center;
                brush.AlignmentY = AlignmentY.Center;
                picture.Background = brush;
            }
            var inside = new Grid();
            inside.Children.Add(picture);
            inside.Children.Add(new Border { CornerRadius = new CornerRadius(13), Background = Veil, Child = stack });
            var card = Card(inside, default);
            card.CornerRadius = new CornerRadius(14);
            card.Background = Hex("#0B1526");
            card.BorderBrush = Hex("#1FFFFFFF");
            return card;
        });
    }

    /// <summary>Dark where the words are, open to the picture at the right.</summary>
    private static readonly LinearGradientBrush Veil = MakeVeil();

    private static LinearGradientBrush MakeVeil()
    {
        static GradientStop At(double alpha, double offset) => new(Color.FromArgb((byte)Math.Round(alpha * 255), 9, 17, 30), offset);
        var veil = new LinearGradientBrush(new GradientStopCollection { At(.97, .3), At(.72, .62), At(.18, 1) }, new Point(0, 0), new Point(1, 0));
        veil.Freeze();
        return veil;
    }

    /// <summary>"8-11", the wins in green and the losses in red.</summary>
    private static void AddRecord(TextBlock into, PersonFacts facts)
    {
        var font = new FontFamily(FigureFont);
        into.Inlines.Add(new Run(facts.Wins.ToString(Strings.Culture)) { FontFamily = font, FontWeight = FontWeights.Bold, Foreground = Hex("#7FE0A8") });
        into.Inlines.Add(new Run("\u2013") { FontFamily = font, Foreground = Hex("#8C9CB1") });
        into.Inlines.Add(new Run(facts.Losses.ToString(Strings.Culture)) { FontFamily = font, FontWeight = FontWeights.Bold, Foreground = Hex("#F0A6A6") });
    }

    private FrameworkElement BuildPlayCard()
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(SocialParts.Text(Strings.Get("FrPlayTitle"), "SetRowTitleSize", "#F0F5FB", strong: true));
        var body = SocialParts.Text(Strings.Get("FrPlayBody"), "SetRowDescSize", "#A8BCD2");
        body.TextWrapping = TextWrapping.Wrap;
        words.Children.Add(body);
        var open = PlainButton("FrPlayButton", 34, 16, "SetRowDescSize", () => _ = WhileBusyAsync(() => _host.OpenRoom!(Array.Empty<SocialPerson>())));
        open.Margin = new Thickness(16, 0, 0, 0);
        AutomationProperties.SetAutomationId(open, "OpenRoom");
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(words);
        Grid.SetColumn(open, 1);
        line.Children.Add(open);
        return Card(line, new Thickness(18, 14, 18, 14));
    }

    private static Button PlainButton(string textKey, double height, double pad, string sizeKey, Action click)
    {
        var button = new Button { Content = Strings.Get(textKey), Height = height, Padding = new Thickness(pad, 0, pad, 0), VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(StyleProperty, "ToastButtonSolid");
        button.SetResourceReference(FontSizeProperty, sizeKey);
        button.Click += (_, _) => click();
        return button;
    }

    // ------------------------------------------------------------------- no friends yet

    private IEnumerable<Piece> NoFriends()
    {
        yield return new Piece(KeyOf("none"), () =>
        {
            var stack = new StackPanel { Margin = new Thickness(4, 8, 4, 0) };
            var title = SocialParts.Serif(Strings.Get("FrEmptyTitle"), "SetPageTitleSize");
            title.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(title);
            var body = SocialParts.Text(Strings.Get("FrEmptyBody"), "SetRowTitleSize", "#C3D2E5");
            body.TextWrapping = TextWrapping.Wrap;
            body.MaxWidth = 520;
            body.HorizontalAlignment = HorizontalAlignment.Left;
            body.Margin = new Thickness(0, 6, 0, 0);
            ModDialogChrome.SetTightLine(1.5, body);
            stack.Children.Add(body);
            return stack;
        });

        // Whoever was asked stays, with the answer to the click; whoever is already something else goes.
        var met = _host.PlayedWith().Where(m => _hub.StateOf(m.Person.UserId) is FriendState.None or FriendState.Outgoing && !_hub.IsBlocked(m.Person.UserId)).Take(MostSuggested).ToList();
        if (met.Count > 0)
        {
            var columns = Wide ? 2 : 1;
            yield return new Piece(KeyOf("met", columns, string.Join("\n", met.Select(m => PersonKey(m.Person) + m.Games + _hub.StateOf(m.Person.UserId)))), () =>
            {
                var stack = new StackPanel { Margin = new Thickness(4, 24, 4, 0) };
                var head = SocialParts.Text(Strings.Get("FrMet"), "SetRowTitleSize", "#F0F5FB", strong: true);
                head.Margin = new Thickness(0, 0, 0, 12);
                stack.Children.Add(head);
                var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns, Margin = new Thickness(-5, -5, -5, 0) };
                foreach (var (person, games) in met) grid.Children.Add(BuildSuggestion(person, games));
                stack.Children.Add(grid);
                return stack;
            });
        }
        yield return new Piece(KeyOf("search", met.Count > 0), () =>
        {
            var hint = SocialParts.Text(Strings.Get("FrSearchHint"), "SetRowDescSize", "#A8BCD2");
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(4, met.Count > 0 ? 13 : 18, 4, 0);
            return hint;
        });
    }

    private Border BuildSuggestion(SocialPerson person, int games)
    {
        FrameworkElement end = _hub.StateOf(person.UserId) == FriendState.Outgoing
            ? SocialParts.Text(Strings.Get("FrAskedShort"), "SetControlSize", "#7FE0A8", strong: true)
            : ActionButton(PersonAction.AddFriend, person, 30, 13, "SetRowDescSize");
        var card = Card(PersonLine(person, (40, 12, 34, 11), "#0C1728",
            SocialParts.Text(MessagesView.NameOf(person), "SetRowTitleSize", "#FFFFFF", strong: true),
            SocialParts.Text(games == 1 ? Strings.Get("FrGamesOne") : Strings.Format("FrGames", games), "SetRowDescSize", "#A8BCD2"), end), new Thickness(14, 12, 14, 12));
        card.Margin = new Thickness(5);
        return card;
    }
}
