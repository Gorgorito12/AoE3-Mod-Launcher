using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>Somebody who could be invited to the room.</summary>
internal sealed record InviteCandidate(SocialPerson Person, PlayerPresence Presence, bool Friend);

/// <summary>
/// Who to call to the player's room (design 141l): a list under the room's Invite button, friends first
/// and then everybody else connected. It stays open while inviting, because a room of eight is filled one
/// click at a time, and closes with a click anywhere else. What the server answers to each invitation
/// comes as the usual card, and takes the tick back when it did not arrive.
/// </summary>
internal sealed class InviteList
{
    /// <summary>A search box over eight names is one more thing to read; over thirty it is the way in.</summary>
    internal const int SearchFrom = 9;

    private readonly IReadOnlyList<InviteCandidate> _people;
    private readonly SocialHost _host;

    internal Popup Popup { get; }
    internal StackPanel Rows { get; } = new();
    internal TextBox? Search { get; }

    internal InviteList(FrameworkElement under, IReadOnlyList<InviteCandidate> people, SocialHost host)
    {
        // As it was when it opened: somebody connecting must not move the names under the pointer.
        _people = people;
        _host = host;
        var width = TextScale.Widened(252);
        var body = new StackPanel();
        if (people.Count >= SearchFrom)
        {
            Search = new TextBox { VerticalAlignment = VerticalAlignment.Center };
            Search.SetResourceReference(FrameworkElement.StyleProperty, "DialogBareText");
            Search.SetResourceReference(Control.FontSizeProperty, "SetRowDescSize");
            AutomationProperties.SetName(Search, Strings.Get("FrInviteSearch"));
            Search.TextChanged += (_, _) => Refresh();
            body.Children.Add(BuildSearch(Search));
        }
        body.Children.Add(new ScrollViewer
        {
            Content = Rows, MaxHeight = 330, Padding = new Thickness(0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });
        var card = new Border
        {
            Width = width, Padding = new Thickness(6), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = body,
            Background = SocialParts.Hex("#0E1A2D"), BorderBrush = SocialParts.Hex("#24FFFFFF"),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Direction = 270, Opacity = .6 },
        };
        Popup = new Popup
        {
            Child = card, PlacementTarget = under, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
            HorizontalOffset = under.ActualWidth - width, VerticalOffset = 6,
        };
        ChromePopups.Track(Popup, under);
        Refresh();
    }

    private static Border BuildSearch(TextBox box)
    {
        var hint = SocialParts.Text(Strings.Get("FrInviteSearch"), "SetRowDescSize", "#8C9CB1");
        hint.IsHitTestVisible = false;
        box.TextChanged += (_, _) => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(SocialParts.Icon(SocialParts.SearchIcon, 14, "#8C9CB1", 1.8));
        var field = new Grid { Margin = new Thickness(8, 0, 0, 0) };
        field.Children.Add(box);
        field.Children.Add(hint);
        Grid.SetColumn(field, 1);
        line.Children.Add(field);
        return new Border
        {
            Child = line, MinHeight = 32, Padding = new Thickness(9, 0, 6, 0), Margin = new Thickness(0, 0, 0, 4), CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1), Background = SocialParts.Hex("#0D1828"), BorderBrush = SocialParts.Hex("#3382AFFF"),
        };
    }

    internal void Refresh()
    {
        Rows.Children.Clear();
        var filter = Search?.Text ?? "";
        var shown = _people.Where(p => FriendsView.Matches(p.Person, filter))
            .OrderBy(p => p.Presence.InGame).ThenBy(p => MessagesView.NameOf(p.Person), StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var friends in new[] { true, false })
        {
            var group = shown.Where(p => p.Friend == friends).ToList();
            if (group.Count == 0) continue;
            if (Rows.Children.Count > 0)
                Rows.Children.Add(new Border { Height = 1, Margin = new Thickness(6, 5, 6, 5), Background = SocialParts.Hex("#14FFFFFF") });
            var head = SocialParts.Text(Strings.Get(friends ? "FrInviteFriends" : "FrInviteOthers"), "SetCaptionSize", "#8C9CB1", strong: true);
            head.Margin = new Thickness(6, 3, 6, 2);
            Rows.Children.Add(head);
            foreach (var p in group) Rows.Children.Add(BuildRow(p));
        }
        if (Rows.Children.Count > 0) return;
        var nobody = SocialParts.Text(Strings.Get(_people.Count == 0 ? "FrInviteNobody" : "FrNobodyFound"), "SetRowDescSize", "#A8BCD2");
        nobody.TextWrapping = TextWrapping.Wrap;
        nobody.Margin = new Thickness(8, 8, 8, 9);
        Rows.Children.Add(nobody);
    }

    private Button BuildRow(InviteCandidate c)
    {
        var name = MessagesView.NameOf(c.Person);
        var invited = _host.Invited(c.Person.UserId);
        var line = new Grid();
        for (var i = 0; i < 4; i++) line.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        line.Children.Add(SocialParts.Avatar(c.Person, 24, SocialParts.DotOf(c.Presence, blocked: false), 9, "#0E1A2D"));
        var title = SocialParts.Text(name, "DialogBodySize", c.Presence.InGame ? "#A8BCD2" : "#FFFFFF", strong: true);
        Grid.SetColumn(title, 2);
        var facts = _host.FactsOf(c.Person.UserId);
        if (SocialParts.BadgeBefore(title, facts.Badge, c.Person.UserId, null, 16, 8) is { } badge)
        {
            Grid.SetColumn(badge, 1);
            line.Children.Add(badge);
        }
        line.Children.Add(title);

        FrameworkElement end;
        // Somebody playing is not called: their launcher shows no card while the game runs.
        if (c.Presence.InGame) end = SocialParts.Text(Strings.Get("FrInGame"), "SetDescSize", "#A8BCD2");
        else if (invited) end = SocialParts.Done("FrInviteSent", 12, "SetDescSize");
        else
        {
            var tile = new Border
            {
                Width = 30, Height = 24, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                Child = SocialParts.Icon(SocialParts.AddPersonIcon, 15, "#DCE7F5", 1.6), VerticalAlignment = VerticalAlignment.Center,
            };
            tile.SetResourceReference(Border.BackgroundProperty, "WindowSecondary");
            tile.SetResourceReference(Border.BorderBrushProperty, "WindowSecondaryRim");
            end = tile;
        }
        end.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(end, 3);
        line.Children.Add(end);

        var free = !c.Presence.InGame && !invited;
        var row = new Button { Content = line, MinHeight = 34, Padding = new Thickness(6, 2, 6, 2), Focusable = free, IsHitTestVisible = free, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent };
        row.SetResourceReference(FrameworkElement.StyleProperty, "GlassChoiceRow");
        AutomationProperties.SetAutomationId(row, "Invite:" + c.Person.UserId);
        AutomationProperties.SetName(row, Strings.Format(c.Presence.InGame ? "FrInviteNamePlaying" : invited ? "FrInviteNameDone" : "FrInviteName", name));
        row.Click += (_, _) =>
        {
            if (!free) return;
            _host.Invite?.Invoke(c.Person);
            Refresh();
        };
        return row;
    }
}
