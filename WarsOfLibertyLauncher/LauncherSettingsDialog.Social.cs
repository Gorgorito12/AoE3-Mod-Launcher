using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// Friends and messages in Settings: who may reach the player and whether they are seen. These three
/// are the account's and live on the server, so each is saved the moment it changes and goes back to
/// what it was when the server does not take it.
/// </summary>
public partial class LauncherSettingsDialog
{
    private SocialHub? _socialHub;
    private bool _fillingSocial;

    /// <summary>The player's friends, or null while signed out or with a server that has none.</summary>
    internal void ShowSocial(SocialHub? hub)
    {
        _socialHub = hub;
        var shown = hub == null ? Visibility.Collapsed : Visibility.Visible;
        GroupFriendsLabel.Visibility = FriendsCard.Visibility = shown;
        // "Who can invite me" takes the place of the old switch.
        ReceiveInvitesRow.Visibility = hub == null ? Visibility.Visible : Visibility.Collapsed;
        if (hub == null) return;
        _fillingSocial = true;
        try
        {
            Select(MessagesFromCombo, hub.Settings.MessagesFrom);
            Select(InvitesFromCombo, hub.Settings.InvitesFrom);
            AppearOfflineCheck.IsChecked = hub.Settings.AppearOffline == true;
        }
        finally { _fillingSocial = false; }

        static void Select(ComboBox combo, string? value)
            => combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value) ?? combo.Items[0];
    }

    private void ApplySocialStrings()
    {
        GroupFriendsLabel.Text = Strings.Get("DlgSettingsGroupFriends");
        MessagesFromTitle.Text = Strings.Get("DlgSettingsMessagesFrom");
        MessagesFromHint.Text = Strings.Get("DlgSettingsMessagesFromHint");
        InvitesFromTitle.Text = Strings.Get("DlgSettingsInvitesFrom");
        InvitesFromHint.Text = Strings.Get("DlgSettingsInvitesFromHint");
        AppearOfflineTitle.Text = Strings.Get("FrAppearOffline");
        AppearOfflineHint.Text = Strings.Get("FrAppearOfflineHint");
        FriendOnlineTitle.Text = Strings.Get("DlgSettingsFriendOnline");
        FriendOnlineHint.Text = Strings.Get("DlgSettingsFriendOnlineHint");
        FriendRoomsTitle.Text = Strings.Get("DlgSettingsFriendRooms");
        FriendRoomsHint.Text = Strings.Get("DlgSettingsFriendRoomsHint");
        SocialSaveFailed.Text = Strings.Get("DmActionFailed");
        _fillingSocial = true;
        try
        {
            foreach (var combo in new[] { MessagesFromCombo, InvitesFromCombo })
            {
                combo.Items.Clear();
                foreach (var (tag, key) in new[]
                         {
                             (SocialSettings.All, "DlgSettingsFromAll"),
                             (SocialSettings.Friends, "DlgSettingsFromFriends"),
                             (SocialSettings.None, "DlgSettingsFromNone"),
                         })
                    combo.Items.Add(new ComboBoxItem { Tag = tag, Content = Strings.Get(key) });
            }
        }
        finally { _fillingSocial = false; }
        System.Windows.Automation.AutomationProperties.SetName(MessagesFromCombo, MessagesFromTitle.Text);
        System.Windows.Automation.AutomationProperties.SetName(InvitesFromCombo, InvitesFromTitle.Text);
        ShowSocial(_socialHub);
    }

    private void SocialCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingSocial || sender is not ComboBox { SelectedItem: ComboBoxItem { Tag: string value } } combo) return;
        SaveSocial(ReferenceEquals(combo, MessagesFromCombo)
            ? new SocialSettings { MessagesFrom = value }
            : new SocialSettings { InvitesFrom = value });
    }

    private void AppearOfflineCheck_Click(object sender, RoutedEventArgs e)
        => SaveSocial(new SocialSettings { AppearOffline = AppearOfflineCheck.IsChecked == true });

    private async void SaveSocial(SocialSettings change)
    {
        if (_socialHub is not { } hub) return;
        var saved = await MultiplayerTab.TrySaveSocialAsync(hub, change);
        SocialSaveFailed.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
        if (!saved && ReferenceEquals(hub, _socialHub)) ShowSocial(hub);
    }
}
