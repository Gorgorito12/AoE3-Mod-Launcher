using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// The card under the player's own name (design 152g): whether their friends see them, who can reach
/// them and what they are told of. It is part of the window, over the rest of it darkened: a popup
/// beside the lists read as one more of them. Everything here is done as it is pressed; what the server
/// did not take goes back to what it was, with the reason under it.
/// </summary>
public partial class SocialWindow
{
    /// <summary>The last change was not taken.</summary>
    private bool _accountFailed;

    private void AccountButton_Click(object sender, RoutedEventArgs e)
    {
        if (AccountOpen) CloseAccount();
        else OpenAccount();
    }

    private void AccountShade_Click(object sender, RoutedEventArgs e) => CloseAccount();

    internal bool AccountOpen => AccountOverlay.Visibility == Visibility.Visible;

    internal void OpenAccount()
    {
        if (AccountOpen || _state != LoadState.Ready) return;
        ChromePopups.CloseOpen();
        _accountFailed = false;
        AccountCard.Width = TextScale.Widened(294);
        // The gear stands 14 from the end of its column and measures 32: the tip points at its middle.
        AccountTip.Margin = new Thickness(RailColumn.Width.Value - 1 - 14 - 16 - 6, -6, 0, 0);
        AccountShadow.Effect = RankBadge.ReducedEffects ? null
            : new DropShadowEffect { BlurRadius = 44, ShadowDepth = 16, Direction = 270, Opacity = .8 };
        AccountOverlay.Visibility = Visibility.Visible;
        RenderAccount();
        FillAccount();
        AccountCard.Focus();
    }

    internal void CloseAccount()
    {
        if (!AccountOpen) return;
        var had = AccountOverlay.IsKeyboardFocusWithin;
        AccountOverlay.Visibility = Visibility.Collapsed;
        AccountRows.Children.Clear();
        RenderAccount();
        if (had) AccountButton.Focus();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && AccountOpen)
        {
            e.Handled = true;
            CloseAccount();
        }
        else if (e.Key == Key.Escape && AgainstOpen)
        {
            e.Handled = true;
            CloseAgainst();
        }
        base.OnPreviewKeyDown(e);
    }

    private void FillAccount()
    {
        if (!AccountOpen) return;
        // Drawn again after every answer: the one that was pressed keeps the keyboard.
        var focused = (Keyboard.FocusedElement as FrameworkElement) is { } f && AccountRows.IsAncestorOf(f) ? AutomationProperties.GetAutomationId(f) : null;
        var rows = AccountRows;
        rows.Children.Clear();
        var now = _hub.Settings;
        async void Save(SocialSettings change)
        {
            _accountFailed = !await MultiplayerTab.TrySaveSocialAsync(_hub, change);
            if (_accountFailed) FillAccount();
        }

        var hidden = now.AppearOffline == true;
        rows.Children.Add(BuildStates(hidden, value => { if (value != hidden) Save(new SocialSettings { AppearOffline = value }); }));
        var says = Note(Strings.Get(hidden ? "FrAppearOfflineBody" : "FrOnlineBody"), "#A8BCD2");
        says.Margin = new Thickness(2, 8, 2, 0);
        rows.Children.Add(says);
        rows.Children.Add(PanelRule());

        rows.Children.Add(PanelHead("FrWhoCan"));
        var who = new Grid { Margin = new Thickness(2, 0, 0, 0) };
        who.ColumnDefinitions.Add(new ColumnDefinition());
        who.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        AddWho(who, "messages", "FrWhoWrites", now.MessagesFrom, v => Save(new SocialSettings { MessagesFrom = v }));
        if (now.MessagesFrom == SocialSettings.None)
        {
            // It shuts both ways, and that is not what the word says.
            var neither = Note(Strings.Get("FrWhoNeither"), "#F5BD76");
            neither.Margin = new Thickness(0, 0, 0, 5);
            who.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(neither, who.RowDefinitions.Count - 1);
            Grid.SetColumnSpan(neither, 2);
            who.Children.Add(neither);
        }
        AddWho(who, "invites", "FrWhoInvites", now.InvitesFrom, v => Save(new SocialSettings { InvitesFrom = v }));
        rows.Children.Add(who);
        if (_accountFailed)
        {
            var why = Note(Strings.Get("DmActionFailed"), "#F5BD76");
            why.Margin = new Thickness(2, 6, 2, 0);
            rows.Children.Add(why);
        }

        if (_host.Config is { } config)
        {
            rows.Children.Add(PanelRule());
            rows.Children.Add(PanelHead("FrTellWhen"));
            rows.Children.Add(BuildSwitch(config, "FriendOnline", "FrTellOnline", "DlgSettingsFriendOnline", config.NotifyFriendOnline, on => config.NotifyFriendOnline = on));
            rows.Children.Add(BuildSwitch(config, "FriendRooms", "FrTellRoom", "DlgSettingsFriendRooms", config.NotifyFriendRooms, on => config.NotifyFriendRooms = on));
        }
        if (focused is { Length: > 0 } id) KeyedPanel.FindById(rows, id)?.Focus();
    }

    private static TextBlock Note(string words, string colour)
    {
        var text = SocialParts.Text(words, "SetControlSize", colour);
        text.TextWrapping = TextWrapping.Wrap;
        ModDialogChrome.SetTightLine(1.45, text);
        return text;
    }

    private static TextBlock PanelHead(string key)
    {
        var head = SocialParts.Text(Strings.Get(key), "SetControlSize", "#A8BCD2", strong: true);
        head.Margin = new Thickness(2, 0, 2, 3);
        return head;
    }

    private static Border PanelRule() => new() { Height = 1, Margin = new Thickness(0, 12, 0, 12), Background = Hex("#14FFFFFF") };

    /// <summary>The sunken track the choices of a question lie in, all as wide as the longest.</summary>
    private Border Track(double height, double inset, double radius, params Button[] choices)
    {
        var line = new UniformGrid { Rows = 1 };
        foreach (var c in choices) line.Children.Add(c);
        return new Border
        {
            MinHeight = height, Padding = new Thickness(inset - 1), CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1),
            Background = Hex("#0B1627"), BorderBrush = Hex("#3382AFFF"), Child = line,
        };
    }

    private Button Choice(string id, object content, string name, string sizeKey, bool on, Action pick)
    {
        var button = new Button { Style = (Style)FindResource("FriendsChoice"), Content = content, Tag = on ? "active" : null };
        button.SetResourceReference(FontSizeProperty, sizeKey);
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetItemStatus(button, on ? "selected" : "");
        button.Click += (_, _) => pick();
        return button;
    }

    /// <summary>"Online" and "Offline", each with the dot the friends see.</summary>
    private Border BuildStates(bool hidden, Action<bool> pick)
    {
        Button State(string id, string key, bool offline)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new Ellipse
            {
                Width = 9, Height = 9, StrokeThickness = 2, VerticalAlignment = VerticalAlignment.Center,
                Stroke = Hex(offline ? "#8C9CB1" : "#4FD68A"), Fill = offline ? null : Hex("#4FD68A"),
            });
            line.Children.Add(new TextBlock { Text = Strings.Get(key), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var button = Choice("State:" + id, line, Strings.Get(key), "DialogBodySize", hidden == offline, () => pick(offline));
            button.MinHeight = 32;
            return button;
        }
        return Track(38, 3, 9, State("online", "DmOnline", false), State("offline", "FrStateOffline", true));
    }

    private void AddWho(Grid grid, string id, string titleKey, string? value, Action<string> pick)
    {
        var row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 36 });
        var title = SocialParts.Text(Strings.Get(titleKey), "DialogBodySize", "#DCE7F5");
        Grid.SetRow(title, row);
        grid.Children.Add(title);
        Button Option(string from, string key)
        {
            var words = Strings.Get(key);
            var button = Choice($"Segment:{id}:{from}", words, $"{title.Text} \u00B7 {words}", "SetRowDescSize", (value ?? SocialSettings.All) == from, () => pick(from));
            button.MinHeight = 26;
            button.MinWidth = 59;
            button.Padding = new Thickness(5, 0, 5, 0);
            return button;
        }
        var track = Track(30, 2, 8, Option(SocialSettings.All, "FrFromAll"), Option(SocialSettings.Friends, "FrFromFriends"), Option(SocialSettings.None, "FrFromNone"));
        track.Margin = new Thickness(8, 0, 0, 0);
        track.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(track, row);
        Grid.SetColumn(track, 1);
        grid.Children.Add(track);
    }

    /// <summary>A line of "Tell me when a friend…", pressed anywhere along it.</summary>
    /// <param name="nameKey">The whole sentence, for whoever hears it without the heading.</param>
    private static Border BuildSwitch(Models.LauncherConfig config, string id, string textKey, string nameKey, bool on, Action<bool> set)
    {
        var text = SocialParts.Text(Strings.Get(textKey), "DialogBodySize", "#DCE7F5");
        var toggle = new ToggleButton { IsChecked = on, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        toggle.SetResourceReference(StyleProperty, "SetToggle");
        AutomationProperties.SetAutomationId(toggle, "Notify" + id);
        AutomationProperties.SetName(toggle, Strings.Get(nameKey));
        void Keep()
        {
            set(toggle.IsChecked == true);
            config.Save();
        }
        // Not Click: a screen reader switches it without one.
        toggle.Checked += (_, _) => Keep();
        toggle.Unchecked += (_, _) => Keep();
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(text);
        Grid.SetColumn(toggle, 1);
        line.Children.Add(toggle);
        var row = new Border { MinHeight = 36, Padding = new Thickness(2, 0, 2, 0), CornerRadius = new CornerRadius(7), Background = System.Windows.Media.Brushes.Transparent, Cursor = Cursors.Hand, Child = line };
        row.MouseEnter += (_, _) => row.Background = Hex("#17FFFFFF");
        row.MouseLeave += (_, _) => row.Background = System.Windows.Media.Brushes.Transparent;
        // The switch takes its own clicks, so this hears only those beside it.
        row.MouseLeftButtonUp += (_, _) => toggle.IsChecked = toggle.IsChecked != true;
        return row;
    }
}
