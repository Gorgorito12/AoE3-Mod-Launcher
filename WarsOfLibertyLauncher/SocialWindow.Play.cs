using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>"Play with your friends" (design 168a): mark who comes, and the room opens at their size with an
/// invitation to each. Whom, how many and what it says are <see cref="PlayPicks"/>'s.</summary>
public partial class SocialWindow
{
    /// <summary>Who is marked. Kept when "Create room" is cancelled.</summary>
    private readonly HashSet<string> _marked = new(StringComparer.Ordinal);

    /// <summary>One box for every drawing of the card, so what is being typed keeps its caret.</summary>
    private TextBox? _pickSearch;
    private Border? _pickSearchBox;

    /// <summary>Null with nobody connected: then there is nobody to mark.</summary>
    private Piece? PicksPiece(List<SocialPerson> friends)
    {
        PlayPicks.DropWhoCannotCome(_marked, id => _hub.IsFriend(id) ? _hub.PresenceOf(id) : null);
        var listed = PlayPicks.Listed(friends, _hub.PresenceOf);
        if (listed.Count == 0) return null;
        var searches = listed.Count > InviteList.SearchFrom;
        var query = searches ? _pickSearch?.Text.Trim() ?? "" : "";
        var shown = query.Length == 0 ? listed : listed.Where(l => FriendsView.Matches(l.Person, query)).ToList();
        var columns = Wide ? 3 : 2;
        var marked = listed.Where(l => _marked.Contains(l.Person.UserId)).Select(l => l.Person).ToList();
        return new Piece(KeyOf("picks", columns, searches, string.Join("\n", shown.Select(s => PersonKey(s.Person) + _marked.Contains(s.Person.UserId))), marked.Count), Build);

        FrameworkElement Build()
        {
            var stack = new StackPanel();
            stack.Children.Add(SocialParts.Text(Strings.Get("FrPlayTitle"), "SetRowTitleSize", "#F0F5FB", strong: true));
            var body = SocialParts.Text(Strings.Get("FrPlayPick"), "SetRowDescSize", "#A8BCD2");
            body.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(body);
            if (searches) stack.Children.Add(PickSearch());
            if (shown.Count == 0)
            {
                var nobody = SocialParts.Text(Strings.Get("FrNobodyFound"), "SetRowDescSize", "#A8BCD2");
                nobody.Margin = new Thickness(0, 12, 0, 0);
                stack.Children.Add(nobody);
            }
            var grid = new UniformGrid { Columns = columns, Margin = new Thickness(-4, 8, -4, -4) };
            foreach (var (person, at) in shown) grid.Children.Add(BuildPick(person, at));
            stack.Children.Add(grid);
            stack.Children.Add(BuildOpenLine(marked));
            return Card(stack, new Thickness(18, 14, 18, 14));
        }
    }

    private Border PickSearch()
    {
        if (_pickSearch == null)
        {
            _pickSearch = new TextBox { VerticalAlignment = VerticalAlignment.Center };
            _pickSearch.SetResourceReference(StyleProperty, "DialogBareText");
            _pickSearch.SetResourceReference(FontSizeProperty, "SetRowDescSize");
            AutomationProperties.SetName(_pickSearch, Strings.Get("FrInviteSearch"));
            AutomationProperties.SetAutomationId(_pickSearch, "PickSearch");
            _pickSearchBox = InviteList.BuildSearch(_pickSearch);
            _pickSearchBox.Margin = new Thickness(0, 12, 0, 0);
            _pickSearch.TextChanged += (_, _) => RenderHome();
        }
        // The card drawn before still holds it.
        (_pickSearchBox!.Parent as Panel)?.Children.Remove(_pickSearchBox);
        return _pickSearchBox;
    }

    private ToggleButton BuildPick(SocialPerson person, PlayerPresence at)
    {
        var name = MessagesView.NameOf(person);
        var on = _marked.Contains(person.UserId);
        var can = PlayPicks.MayMark(at) && (on || _marked.Count < PlayPicks.Most);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // Dimmed with colours: a transparent parent takes the ClearType off its text.
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(SocialParts.Text(name, "DialogBodySize", can ? "#FFFFFF" : "#80FFFFFF", strong: true));
        var place = SocialParts.Text(PlayPicks.PlaceText(at), "SetControlSize", at.InRoom ? "#F5BD76" : "#A8BCD2");
        if (!can) place.Foreground = Hex(at.InRoom ? "#80F5BD76" : "#80A8BCD2");
        words.Children.Add(place);
        var badge = _host.FactsOf(person.UserId).Badge;
        var face = SocialParts.Face(person, (32, 0, 22, 10), null, "#0C1728", badge, TipOf(badge), words);
        line.Children.Add(face);
        if (!can) line.Children.Add(new Rectangle { Fill = Hex("#8C0C1728"), IsHitTestVisible = false });
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        var check = new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.5), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            BorderBrush = Hex(on ? "#2F7FE0" : can ? "#6182AFFF" : "#3082AFFF"), Background = Hex(on ? "#2F7FE0" : "#00000000"),
        };
        if (on) check.Child = SocialParts.Icon(SocialParts.CheckIcon, 13, "#FFFFFF", 2.6);
        Grid.SetColumn(check, 2);
        line.Children.Add(check);

        var pick = new ToggleButton { Style = (Style)FindResource("FriendsPick"), Content = line, IsChecked = on, IsEnabled = can, MinHeight = 50, Margin = new Thickness(4), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(pick, "Pick:" + person.UserId);
        AutomationProperties.SetName(pick, FriendsView.Dotted(name, PlayPicks.PlaceText(at)));
        // Not Click: a screen reader marks it without one.
        pick.Checked += (_, _) => Mark(true);
        pick.Unchecked += (_, _) => Mark(false);
        return pick;

        void Mark(bool comes)
        {
            if (comes) _marked.Add(person.UserId);
            else _marked.Remove(person.UserId);
            RenderHome();
        }
    }

    /// <summary>What room it makes, and the button.</summary>
    private Grid BuildOpenLine(List<SocialPerson> marked)
    {
        var says = SocialParts.Text("", "SetRowDescSize", "#A8BCD2");
        says.TextWrapping = TextWrapping.Wrap;
        if (marked.Count > 0) says.Inlines.Add(new Run(PlayPicks.RoomText(marked.Count)) { FontWeight = FontWeights.SemiBold, Foreground = Hex("#F0F5FB") });
        says.Inlines.Add(new Run((marked.Count > 0 ? " \u00B7 " : "") + PlayPicks.SeatsText(marked.Count)));
        var open = new Button { Content = PlayPicks.ButtonText(marked.Count), Height = 34, MinWidth = 0, Padding = new Thickness(marked.Count > 0 ? 18 : 16, 0, marked.Count > 0 ? 18 : 16, 0), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        open.SetResourceReference(StyleProperty, marked.Count > 0 ? "ToastButtonAction" : "ToastButtonSolid");
        open.SetResourceReference(FontSizeProperty, "SetRowDescSize");
        AutomationProperties.SetAutomationId(open, "OpenRoom");
        open.Click += (_, _) => _ = WhileBusyAsync(async () =>
        {
            if (await _host.OpenRoom!(marked)) _marked.Clear();
        });
        var line = new Grid { MinHeight = 34, Margin = new Thickness(0, 12, 0, 0) };
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(says);
        Grid.SetColumn(open, 1);
        line.Children.Add(open);
        return line;
    }

    // ------------------------------------------------------------------- what just ended

    /// <summary>A match that just ended (design 168g). Those who played it together share the line, and are
    /// called together to the next one.</summary>
    private (string Key, Func<FrameworkElement> Row, SocialPerson Person) EndedRow(List<SocialPerson> people, FriendResult ended, FriendRoom? mine)
    {
        var first = people[0];
        var says = ended.Says(Strings.Format("FrAgo", Services.RoomAgeFormat.Coarse(DateTime.UtcNow - ended.EndedUtc)));
        var free = people.Where(p => FriendsView.CanPlay(_hub.StateOf(p.UserId), _hub.PresenceOf(p.UserId), mine, _host.MayOpen)).ToList();
        // With a room open it is there where they go.
        var invite = FriendsView.CanInvite(_hub.PresenceOf(first.UserId), mine);
        var invited = invite && _host.Invited(first.UserId);
        return (KeyOf("ended", string.Join(",", people.Select(PersonKey)), says, ended.Won, free.Count, invite, invited), () =>
        {
            var title = SocialParts.Text("", "SetRowTitleSize", "#FFFFFF", strong: true);
            title.Inlines.Add(new Run(FriendResults.Names(people.Select(MessagesView.NameOf).ToList()) + " "));
            var word = (ended.Won ? "FrWonWord" : "FrLostWord") + (people.Count > 1 ? "Many" : "");
            title.Inlines.Add(new Run(Strings.Get(word)) { Foreground = Hex(ended.Won ? "#7FE0A8" : "#F0A6A6") });
            var cheer = ended.Won ? ActionButton(PersonAction.Cheer, first, 30, 13, "SetRowDescSize") : null;
            FrameworkElement? next = invited ? SocialParts.Done("FrInviteSent", 14, "SetRowDescSize")
                : invite ? ActionButton(PersonAction.Invite, first, 30, 14, "SetRowDescSize")
                : free.Count > 0 ? PlayWith(free) : null;
            return HomeLine(first, title, says, cheer, next);
        }, first);
    }

    private Button PlayWith(List<SocialPerson> people)
    {
        var play = SocialParts.ActionButton(PersonAction.Play, people[0], Strings.Get("FrBtnPlay"), 30, 14, "SetRowDescSize");
        AutomationProperties.SetName(play, FriendsView.Dotted(Strings.Get("FrBtnPlay"), FriendResults.Names(people.Select(MessagesView.NameOf).ToList())));
        play.Click += (_, _) => _ = WhileBusyAsync(() => _host.OpenRoom!(people));
        return play;
    }
}
