using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>Somebody who could be invited to the room.</summary>
internal sealed record InviteCandidate(SocialPerson Person, PlayerPresence Presence, bool Friend);

/// <summary>
/// Who to call to the player's room: friends first, then everybody else connected, each with a button.
/// It stays open, because a room of eight is filled one click at a time. What the server answers to
/// each invitation comes as the usual card.
/// </summary>
internal sealed class InviteDialog : BaseDialog
{
    private readonly IReadOnlyList<InviteCandidate> _people;
    private readonly Action<SocialPerson> _invite;
    private readonly HashSet<string> _invited = new(StringComparer.Ordinal);

    internal TextBox SearchEntry { get; } = new() { VerticalAlignment = VerticalAlignment.Center };
    internal StackPanel ListPanel { get; } = new();

    internal InviteDialog(IReadOnlyList<InviteCandidate> people, bool friendsRoom, Action<SocialPerson> invite)
    {
        _people = people;
        _invite = invite;
        Width = 480;
        SetBarTitle(Strings.Get("FrInviteTitle"));
        SetHeadline(Strings.Get("FrInviteHeadline"));
        SetLead(Strings.Get(friendsRoom ? "FrInviteLeadFriends" : "FrInviteLead"));
        HidePrimary();
        CancelAction.Content = Strings.Get("FrInviteClose");

        var label = new TextBlock { Text = Strings.Get("FrInviteSearch") };
        label.SetResourceReference(StyleProperty, "WindowFieldLabel");
        SearchEntry.SetResourceReference(StyleProperty, "DialogBareText");
        AutomationProperties.SetName(SearchEntry, label.Text);
        SearchEntry.TextChanged += (_, _) => Render();
        var field = new Border { Child = SearchEntry, Margin = new Thickness(0, 6, 0, 10) };
        field.SetResourceReference(StyleProperty, "DialogFieldBox");
        var body = new StackPanel();
        body.Children.Add(label);
        body.Children.Add(field);
        body.Children.Add(new ScrollViewer
        {
            Content = ListPanel, Height = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0),
        });
        Body = body;
        Render();
    }

    private void Render()
    {
        ListPanel.Children.Clear();
        var filter = SearchEntry.Text.Trim();
        var shown = _people.Where(p => filter.Length == 0 || MessagesView.NameOf(p.Person).Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(p => p.Presence.InGame).ThenBy(p => MessagesView.NameOf(p.Person), StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var friends in new[] { true, false })
        {
            var group = shown.Where(p => p.Friend == friends).ToList();
            if (group.Count == 0) continue;
            var head = new TextBlock
            {
                Text = Strings.Get(friends ? "FrInviteFriends" : "FrInviteOthers").ToUpper(Strings.Culture) + " · " + group.Count,
                FontWeight = FontWeights.Bold, Foreground = Hex("#8C9CB1"), Margin = new Thickness(2, ListPanel.Children.Count == 0 ? 0 : 12, 0, 4),
            };
            head.SetResourceReference(TextBlock.FontSizeProperty, "SetGroupLabelSize");
            ListPanel.Children.Add(head);
            foreach (var p in group) ListPanel.Children.Add(BuildRow(p));
        }
        if (ListPanel.Children.Count > 0) return;
        var nobody = new TextBlock { Text = Strings.Get(_people.Count == 0 ? "FrInviteNobody" : "MpPickEmpty"), TextWrapping = TextWrapping.Wrap };
        nobody.SetResourceReference(StyleProperty, "DialogHint");
        ListPanel.Children.Add(nobody);
    }

    private FrameworkElement BuildRow(InviteCandidate c)
    {
        var name = MessagesView.NameOf(c.Person);
        var row = new Grid { MinHeight = 46, Margin = new Thickness(2, 0, 8, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var avatar = new Grid { Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Center };
        avatar.Children.Add(MultiplayerTab.BuildAvatarDisc(name, c.Person.AvatarUrl, 32));
        avatar.Children.Add(new Ellipse
        {
            Width = 10, Height = 10, Fill = SocialWindow.DotOf(c.Presence, blocked: false), Stroke = Hex("#0F1C2E"), StrokeThickness = 2,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        });
        row.Children.Add(avatar);

        var words = new StackPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        title.SetResourceReference(TextBlock.ForegroundProperty, "UiTitleText");
        title.SetResourceReference(TextBlock.FontSizeProperty, "DialogBodySize");
        words.Children.Add(title);
        var where = new TextBlock { Text = FriendsView.StatusText(FriendState.Friend, false, c.Presence, brief: true), TextTrimming = TextTrimming.CharacterEllipsis };
        where.SetResourceReference(TextBlock.ForegroundProperty, "WindowFineText");
        where.SetResourceReference(TextBlock.FontSizeProperty, "SetDescSize");
        words.Children.Add(where);
        Grid.SetColumn(words, 1);
        row.Children.Add(words);

        // Somebody playing is not called: their launcher shows no card while the game runs.
        if (c.Presence.InGame) return row;
        var sent = _invited.Contains(c.Person.UserId);
        var button = new Button { Content = Strings.Get(sent ? "FrInviteSent" : "FrInvite"), IsEnabled = !sent, MinWidth = 92, Height = 32, Padding = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(StyleProperty, "GlassSideButton");
        AutomationProperties.SetAutomationId(button, "Invite:" + c.Person.UserId);
        AutomationProperties.SetName(button, $"{button.Content} {name}");
        button.Click += (_, _) =>
        {
            _invited.Add(c.Person.UserId);
            _invite(c.Person);
            Render();
        };
        Grid.SetColumn(button, 2);
        row.Children.Add(button);
        return row;
    }

    private static SolidColorBrush Hex(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
}
