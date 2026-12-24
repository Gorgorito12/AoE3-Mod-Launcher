using System;
using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// Friends and messages in Settings: the way to them. Who may reach the player, whether they are seen
/// and what they are told of are chosen in the Friends window, under the player's own name (design 141).
/// </summary>
public partial class LauncherSettingsDialog
{
    /// <summary>Opens the Friends window.</summary>
    internal Action? OpenFriends { get; set; }

    /// <summary>The player's friends, or null while signed out or with a server that has none.</summary>
    internal void ShowSocial(SocialHub? hub)
    {
        GroupFriendsLabel.Visibility = FriendsCard.Visibility = hub == null ? Visibility.Collapsed : Visibility.Visible;
        // "Who can invite you" takes the place of the old switch.
        ReceiveInvitesRow.Visibility = hub == null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplySocialStrings()
    {
        GroupFriendsLabel.Text = Strings.Get("DlgSettingsGroupFriends");
        FriendsRowTitle.Text = Strings.Get("DlgSettingsFriendsRow");
        FriendsRowHint.Text = Strings.Get("DlgSettingsFriendsRowHint");
        OpenFriendsButton.Content = Strings.Get("DlgSettingsFriendsOpen");
    }

    private void OpenFriendsButton_Click(object sender, RoutedEventArgs e) => OpenFriends?.Invoke();
}
