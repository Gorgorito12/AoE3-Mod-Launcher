using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// The panel under the player's own name: whether their friends see them, who can reach them and what
/// they are told of. Everything here is done as it is pressed; what the server did not take goes back to
/// what it was, with the reason under it.
/// </summary>
public partial class SocialWindow
{
    private Popup? _accountPanel;

    private void AccountButton_Click(object sender, RoutedEventArgs e) => OpenAccount();

    internal void OpenAccount()
    {
        if (ChromePopups.ConsumeToggleOff(AccountButton)) return;
        var rows = new StackPanel();
        var card = new Border
        {
            Width = Services.TextScale.Widened(330), Padding = new Thickness(14), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            Background = Hex("#FA0C1626"), BorderBrush = Hex("#1FFFFFFF"), Child = rows,
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Direction = 270, Opacity = .6 },
        };
        var popup = new Popup
        {
            Child = card, PlacementTarget = AccountButton, Placement = PlacementMode.Bottom, HorizontalOffset = 12, VerticalOffset = 6,
            StaysOpen = false, AllowsTransparency = true,
        };
        ChromePopups.Track(popup, AccountButton);
        _accountPanel = popup;
        FillAccount(rows, failed: false);
        void Refresh() => FillAccount(rows, failed: false);
        _hub.Changed += Refresh;
        popup.Closed += (_, _) =>
        {
            _hub.Changed -= Refresh;
            if (ReferenceEquals(_accountPanel, popup)) _accountPanel = null;
        };
        popup.IsOpen = true;
    }

    /// <summary>The panel's rows while it is open, for the tests.</summary>
    internal StackPanel? AccountRows => (_accountPanel?.Child as Border)?.Child as StackPanel;

    private void FillAccount(StackPanel rows, bool failed)
    {
        rows.Children.Clear();
        var now = _hub.Settings;
        async void Save(SocialSettings change)
        {
            if (!await MultiplayerTab.TrySaveSocialAsync(_hub, change)) FillAccount(rows, failed: true);
        }

        var hidden = now.AppearOffline == true;
        rows.Children.Add(BuildState("online", "DmOnline", "FrOnlineBody", !hidden, () => { if (hidden) Save(new SocialSettings { AppearOffline = false }); }));
        rows.Children.Add(BuildState("offline", "FrAppearOffline", "FrAppearOfflineBody", hidden, () => { if (!hidden) Save(new SocialSettings { AppearOffline = true }); }));
        rows.Children.Add(PanelRule());
        rows.Children.Add(BuildWho("messages", "FrWhoWrites", now.MessagesFrom, first: true, v => Save(new SocialSettings { MessagesFrom = v })));
        rows.Children.Add(BuildWho("invites", "FrWhoInvites", now.InvitesFrom, first: false, v => Save(new SocialSettings { InvitesFrom = v })));
        if (failed)
        {
            var why = SocialParts.Text(Strings.Get("DmActionFailed"), "SetControlSize", "#F5BD76");
            why.TextWrapping = TextWrapping.Wrap;
            why.Margin = new Thickness(0, 10, 0, 0);
            rows.Children.Add(why);
        }
        if (_host.Config is not { } config) return;
        rows.Children.Add(PanelRule());
        rows.Children.Add(BuildSwitch("FriendOnline", "DlgSettingsFriendOnline", config.NotifyFriendOnline, on => config.NotifyFriendOnline = on));
        rows.Children.Add(BuildSwitch("FriendRooms", "DlgSettingsFriendRooms", config.NotifyFriendRooms, on => config.NotifyFriendRooms = on));

        FrameworkElement BuildSwitch(string id, string textKey, bool on, Action<bool> set)
        {
            var text = SocialParts.Text(Strings.Get(textKey), "SetRowDescSize", "#DCE7F5");
            text.TextWrapping = TextWrapping.Wrap;
            var toggle = new ToggleButton { IsChecked = on, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            toggle.SetResourceReference(StyleProperty, "SetToggle");
            AutomationProperties.SetAutomationId(toggle, "Notify" + id);
            AutomationProperties.SetName(toggle, text.Text);
            toggle.Click += (_, _) =>
            {
                set(toggle.IsChecked == true);
                config.Save();
            };
            var line = new Grid { MinHeight = 32 };
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(text);
            Grid.SetColumn(toggle, 1);
            line.Children.Add(toggle);
            return line;
        }
    }

    private static Border PanelRule() => new() { Height = 1, Margin = new Thickness(0, 12, 0, 12), Background = Hex("#14FFFFFF") };

    /// <summary>One of the two states, with what the friends see.</summary>
    private Button BuildState(string id, string titleKey, string bodyKey, bool on, Action pick)
    {
        var circle = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 10, 0) };
        circle.Children.Add(new Ellipse { Stroke = Hex(on ? "#2F7FE0" : "#5982AFFF"), StrokeThickness = 1.5 });
        if (on) circle.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = Hex("#2F7FE0") });
        var body = SocialParts.Text(Strings.Get(bodyKey), "SetControlSize", "#A8BCD2");
        body.TextWrapping = TextWrapping.Wrap;
        body.Margin = new Thickness(0, 2, 0, 0);
        ModDialogChrome.SetTightLine(1.4, body);
        var words = new StackPanel();
        words.Children.Add(SocialParts.Text(Strings.Get(titleKey), "DialogBodySize", "#FFFFFF", strong: true));
        words.Children.Add(body);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(circle);
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        var row = new Button { Style = (Style)FindResource("FriendsQuietButton"), Content = line, Padding = new Thickness(8) };
        AutomationProperties.SetAutomationId(row, "State:" + id);
        AutomationProperties.SetName(row, Strings.Get(titleKey));
        AutomationProperties.SetItemStatus(row, on ? "selected" : "");
        row.Click += (_, _) => pick();
        return row;
    }

    private static FrameworkElement BuildWho(string id, string titleKey, string? value, bool first, Action<string> pick)
    {
        var stack = new StackPanel { Margin = new Thickness(0, first ? 0 : 12, 0, 0) };
        var title = SocialParts.Text(Strings.Get(titleKey), "SetRowDescSize", "#DCE7F5", strong: true);
        title.Margin = new Thickness(0, 0, 0, 7);
        stack.Children.Add(title);
        var options = new SegmentRow { SegmentHeight = 30, Gap = 6, Raised = true };
        // The key carries the question, so that the two rows are told apart by whoever presses them by name.
        options.SetOptions(new[]
        {
            new SegmentOption($"{id}:{SocialSettings.All}", Strings.Get("FrFromAll")),
            new SegmentOption($"{id}:{SocialSettings.Friends}", Strings.Get("FrFromFriends")),
            new SegmentOption($"{id}:{SocialSettings.None}", Strings.Get("FrFromNone")),
        });
        options.Selected = $"{id}:{value ?? SocialSettings.All}";
        options.Picked += key => pick(((string)key)[(id.Length + 1)..]);
        stack.Children.Add(options);
        return stack;
    }
}
