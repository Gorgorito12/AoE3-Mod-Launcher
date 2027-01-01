using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>A conversation: who it is with, what there is to do with them now, and what was said.</summary>
public partial class SocialWindow
{
    private readonly Grid _strip = new();
    private Color? _glow;

    private void RenderHead(SocialPerson person)
    {
        var name = MessagesView.NameOf(person);
        var blocked = _hub.IsBlocked(person.UserId);
        var presence = _hub.PresenceOf(person.UserId);
        var status = FriendsView.PlaceText(blocked, presence, brief: false);
        var facts = _host.FactsOf(person.UserId);
        Redraw(HeadLine, new[] { new Piece(KeyOf(PersonKey(person), blocked, status, Wide, AgainstOpen), Build) });
        _glow = facts.Badge is { } rank ? (Color)ColorConverter.ConvertFromString(RankAgeColors.Of(rank.Age).Main) : null;
        PlaceHeadGlow();

        FrameworkElement Build()
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            void Put(FrameworkElement part, int column)
            {
                part.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(part, column);
                line.Children.Add(part);
            }
            void PutLast(FrameworkElement part, double gap)
            {
                part.Margin = new Thickness(gap, part.Margin.Top, 0, part.Margin.Bottom);
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Put(part, line.ColumnDefinitions.Count - 1);
            }

            var back = new Button
            {
                Style = (Style)FindResource("FriendsQuietButton"), Width = 28, Height = 44, Margin = new Thickness(-8, 0, 9, 0),
                Content = SocialParts.Icon(SocialParts.BackIcon, 17, "#A8BCD2", 1.9), ToolTip = TooltipHelper.Wrap(Strings.Get("FrBack")),
            };
            AutomationProperties.SetName(back, Strings.Get("FrBack"));
            AutomationProperties.SetAutomationId(back, "BackToNow");
            back.Click += (_, _) => ShowHome();
            Put(back, 0);
            Put(BuildRingedAvatar(person, facts.Badge), 1);

            var title = SocialParts.Serif(name, "FriendNameSize");
            title.HorizontalAlignment = HorizontalAlignment.Left;
            var dot = new Ellipse { Width = 8, Height = 8, Fill = SocialParts.DotOf(presence, blocked), VerticalAlignment = VerticalAlignment.Center };
            var where = SocialParts.Text(status, "SetRowDescSize", "#C3D2E5");
            where.Margin = new Thickness(7, 0, 0, 0);
            var place = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            place.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            place.ColumnDefinitions.Add(new ColumnDefinition());
            place.Children.Add(dot);
            Grid.SetColumn(where, 1);
            place.Children.Add(where);
            var words = new StackPanel { Margin = new Thickness(15, 0, 0, 0) };
            words.Children.Add(title);
            words.Children.Add(place);
            Put(words, 2);

            // A part that can be pressed has 8 px of its own at each side, taken from the gap of 15.
            double gap = 15;
            if (Wide && facts.Badge is { } badge)
            {
                var rank = BuildRank(person, badge, facts);
                PutLast(rank, rank is Button ? 7 : 15);
                gap = rank is Button ? 7 : 15;
            }
            if (Wide && facts.Games > 0)
            {
                PutLast(new Border { Width = 1, Height = 46, Background = Hex("#1AFFFFFF") }, gap);
                var against = BuildAgainst(person, facts);
                // Taller than the photo's ring with its own room: the header keeps its height.
                against.Margin = new Thickness(0, -7, 0, -7);
                PutLast(against, 8);
                gap = 8;
            }

            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            void AddTile(string icon, double stroke, string textKey, string id, Action<Button> click)
            {
                var b = new Button { Width = 34, Height = 34, Padding = new Thickness(0), Margin = new Thickness(buttons.Children.Count == 0 ? 0 : 7, 0, 0, 0), Content = SocialParts.Icon(icon, 16, "#DCE7F5", stroke) };
                b.SetResourceReference(StyleProperty, "ToastButtonSolid");
                b.ToolTip = TooltipHelper.Wrap(Strings.Get(textKey));
                AutomationProperties.SetName(b, Strings.Get(textKey));
                AutomationProperties.SetAutomationId(b, id);
                b.Click += (_, _) => click(b);
                buttons.Children.Add(b);
            }
            if (_host.OpenProfile is { } profile) AddTile(SocialParts.PersonIcon, 1.6, "FrDoProfile", "HeadProfile", _ => profile(person));
            AddTile(SocialParts.MoreIcon, 2.4, "FrMore", "MoreButton", b =>
            {
                var menu = PersonMenu(person);
                menu.PlacementTarget = b;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.VerticalOffset = 4;
                menu.IsOpen = true;
            });
            PutLast(buttons, gap);
            return line;
        }
    }

    /// <summary>The photo in a ring of its rank's colours; a player with no rank known, in a plain one.</summary>
    private FrameworkElement BuildRingedAvatar(SocialPerson person, ShownBadge? badge)
    {
        var name = MessagesView.NameOf(person);
        Brush rim = Hex("#33FFFFFF");
        if (badge is { } rank)
        {
            var (main, light) = RankAgeColors.Of(rank.Age);
            rim = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(light), (Color)ColorConverter.ConvertFromString(main), new Point(.25, .07), new Point(.75, .93));
        }
        var ring = new Border
        {
            Width = 64, Height = 64, CornerRadius = new CornerRadius(32), Padding = new Thickness(3), Background = rim,
            Child = new Border { CornerRadius = new CornerRadius(29), Padding = new Thickness(2), Background = Hex("#0B1526"), Child = MultiplayerTab.BuildAvatarDisc(name, person.AvatarUrl, 54) },
        };
        if (_host.OpenProfile is not { } profile) return ring;
        ring.Cursor = Cursors.Hand;
        ring.ToolTip = TooltipHelper.Wrap(Strings.Format("MpProfileOpenTip", name));
        ring.MouseLeftButtonUp += (_, _) => profile(person);
        return ring;
    }

    private FrameworkElement BuildRank(SocialPerson person, ShownBadge badge, PersonFacts facts)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(SocialParts.Serif(Strings.Get(RankAges.NameKey(badge.Age)), "RmListTitleSize", RankAgeColors.Of(badge.Age).Light));
        if (facts.Elo != null)
        {
            var elo = SocialParts.Text(EloText(facts) + " ELO", "DialogBodySize", "#F0F5FB", strong: true);
            elo.FontFamily = new FontFamily(FigureFont);
            elo.Margin = new Thickness(0, 1, 0, 1);
            words.Children.Add(elo);
        }
        if (badge.Position > 0) words.Children.Add(SocialParts.Text(Strings.Format("FrPlace", badge.Position), "SetDescSize", "#A8BCD2"));
        var both = new StackPanel { Orientation = Orientation.Horizontal };
        both.Children.Add(RankBadge.BuildFor(badge, 46, person.UserId, TipOf(badge), animated: false, halo: true));
        words.Margin = new Thickness(RankBadgeArt.GapToText(badge.Age, 46, 13), 0, 0, 0);
        both.Children.Add(words);
        if (_host.RankGuide is not { } guide) return both;
        var button = new Button { Style = (Style)FindResource("FriendsHeadButton"), Tag = new CornerRadius(10), Content = both, Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, -6, 0, -6) };
        button.ToolTip = TooltipHelper.Wrap(Strings.Get("LinkRankGuide"));
        AutomationProperties.SetName(button, $"{Strings.Get(RankAges.NameKey(badge.Age))}: {Strings.Get("LinkRankGuide").ToLower(Strings.Culture)}");
        AutomationProperties.SetAutomationId(button, "HeadRank");
        button.Click += (_, _) => guide(badge.Kind, Root);
        return button;
    }

    /// <summary>The rank's colour behind the badge. It paints and measures nothing, so following the
    /// header's own size cannot change it.</summary>
    private void PlaceHeadGlow()
    {
        if (_glow is not { } colour || HeadCard.ActualWidth <= 0 || !Wide)
        {
            HeadGlow.Fill = null;
            return;
        }
        var centre = new Point(HeadCard.ActualWidth * .74, 0);
        HeadGlow.Fill = new RadialGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(0x40, colour.R, colour.G, colour.B), 0), new(Color.FromArgb(0, colour.R, colour.G, colour.B), .72),
        }) { MappingMode = BrushMappingMode.Absolute, Center = centre, GradientOrigin = centre, RadiusX = 420, RadiusY = 170 };
    }

    // ------------------------------------------------------------------- what there is to do

    private void RenderStrip(SocialPerson person)
    {
        var id = person.UserId;
        var presence = _hub.PresenceOf(id);
        var room = _host.RoomAt(presence);
        var strip = FriendsView.StripOf(MessagesView.NameOf(person), _hub.StateOf(id), _hub.IsBlocked(id), presence,
            room, _host.Mine()?.Room, _host.Invited(id), _host.FactsOf(id).Games, new StripMore(_host.MayOpen,
                ToldOnline: _host.TellOnline == null || (_host.Config?.NotifyFriendOnline ?? true), Rematch: RematchNow(TalkedMatches(person), person) != null, _host.Ended(id)));
        var told = presence == null ? _host.ToldOnline(id) : room != null && _host.Told(room.Id);
        _matchesInSight.Clear();
        var (arrow, open) = strip?.Match is { } match ? FoldOf(person, match, playing: 1) : (false, null);
        StripCard.Visibility = strip == null ? Visibility.Collapsed : Visibility.Visible;
        Redraw(_strip, strip == null ? Array.Empty<Piece>() : new[] { new Piece(KeyOf(id, strip, told, arrow, open != null), () => BuildStrip(person, strip, told, arrow, open != null)) });
        MatchCard.Visibility = open == null ? Visibility.Collapsed : Visibility.Visible;
        Redraw(_match, open == null ? Array.Empty<Piece>() : new[] { new Piece(MatchKey(open), () => BuildMatch(open)) });
        AskMatches();
    }

    private Grid BuildStrip(SocialPerson person, FriendStrip strip, bool told, bool arrow, bool open)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = strip.Room && strip.ModId is { } mod ? ModTile(mod, 34, 8) : new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = Hex("#332F7FE0"), VerticalAlignment = VerticalAlignment.Center,
            Child = new Path { Data = Geometry.Parse(SocialActions.PeopleIcon), Stretch = Stretch.Uniform, Width = 19, Height = 13, Fill = Hex("#5AA2F5") },
        };
        line.Children.Add(icon);
        var words = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(SocialParts.Text(strip.Title, "SetRowTitleSize", "#FFFFFF", strong: true));
        var body = open ? strip.Unfolded : strip.Body;
        if (body.Length > 0) words.Children.Add(SocialParts.Text(body, "SetControlSize", "#A8BCD2"));
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        void Put(FrameworkElement part, double gap)
        {
            part.Margin = new Thickness(gap, 0, 0, 0);
            Grid.SetColumn(part, line.ColumnDefinitions.Count);
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(part);
        }
        if (strip.Second is { } second) Put(ActionButton(second, person, 32, 15, "SetRowDescSize"), 12);
        if (strip.Done) Put(SocialParts.Done("FrInviteSent", 14, "SetRowDescSize"), 12);
        else if (strip.Main == PersonAction.TellMe)
        {
            if (strip.Room ? _host.TellMe != null : _host.TellOnline != null)
                Put(strip.Full ? TellButton(person, told, 32, "FrTellSeat", "RmBellSeat")
                    : strip.Room ? TellButton(person, told, 32) : TellButton(person, told, 32, tip: "FrTellOnlineTip"), 12);
        }
        else Put(ActionButton(strip.Main, person, 32, 17, "SetRowDescSize"), strip.Second == null ? 12 : 8);
        if (arrow) Put(FoldButton(person, strip.Match!, open, 8), 8);
        return line;
    }

    // ------------------------------------------------------------------- what was said

    /// <summary>What is selected in the conversation.</summary>
    private readonly ChatSelection _talkPicked;

    private void RenderTalk()
    {
        // Every message, and every change of anybody's, draws the rows again.
        var picked = _talkPicked.Keep();
        _talkStamp = TalkStamp();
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
        var matches = TalkedMatches(person);
        var rematch = RematchNow(matches, person);
        foreach (var line in TalkMatches.Lines(_messages, matches, _hub.Me, _more))
        {
            if (line.Day is { } day) TalkRows.Children.Add(MultiplayerTab.BuildChatDateSeparator(day));
            if (line.Match is { } match) TalkRows.Children.Add(BuildMatchLine(match, person, offer: ReferenceEquals(match, rematch), asked: WasAsked(match, person)));
            else if (line.Said is { } row) TalkRows.Children.Add(BuildBubble(row, row.Mine ? Strings.Get("RmHostYou") : MessagesView.NameOf(person)));
        }
        _talkPicked.Restore(picked);
    }

    private static string KeyOfMessage(long id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void Answer(ChatSaid said)
    {
        ReplyBar.Said = said;
        Entry.Focus();
    }

    private FrameworkElement BuildBubble(MessageRow row, string author)
    {
        var side = row.Mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        var id = KeyOfMessage(row.Message.Id);
        var said = new ChatSaid(id, author, row.Message.Body, row.Mine);
        var text = ChatText.Build(row.Message.Body, Math.Round(20 * TextScale.CurrentFactor), translate: !row.Mine,
            author: author, key: id, said: said, reply: _canReply ? Answer : null);
        text.Foreground = Hex("#E8F0FA");
        text.SetResourceReference(Control.FontSizeProperty, "FontSizeBody");
        var inside = new StackPanel();
        if (row.Message.Reply is { } quoted)
            inside.Children.Add(ChatReply.Quote(quoted.FromId == _hub.Me ? Strings.Get("RmHostYou") : _open == null ? "" : MessagesView.NameOf(_open), quoted.Body,
                () => _talkPicked.Show(KeyOfMessage(quoted.Id)), onBlue: row.Mine));
        inside.Children.Add(text);
        // The corner beside the time is square, so a run of messages reads as one voice.
        var bubble = new Border
        {
            Child = inside,
            Tag = BubbleTag,
            MaxWidth = 460,
            Padding = new Thickness(12, 7, 12, 8),
            HorizontalAlignment = side,
            Background = Hex(row.Mine ? "#2B5590" : "#1E3049"),
            CornerRadius = !row.EndsGroup ? new CornerRadius(12)
                : row.Mine ? new CornerRadius(12, 12, 3, 12) : new CornerRadius(12, 12, 12, 3),
        };
        var stack = new StackPanel { Margin = new Thickness(0, row.StartsGroup ? 8 : 3, 0, 0) };
        if (_canReply)
        {
            // On the inner side of the bubble, so the messages of each keep their edge.
            var link = ChatReply.Link(said, Answer);
            link.Margin = row.Mine ? new Thickness(0, 0, ChatReply.Gap, 0) : new Thickness(ChatReply.Gap, 0, 0, 0);
            var line = new DockPanel { HorizontalAlignment = side };
            DockPanel.SetDock(link, row.Mine ? Dock.Left : Dock.Right);
            line.Children.Add(link);
            line.Children.Add(bubble);
            stack.Children.Add(line);
        }
        else stack.Children.Add(bubble);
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
        _talkPicked.ScrollToEnd();
    }
}
