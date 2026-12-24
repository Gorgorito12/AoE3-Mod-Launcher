using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// The Friends button beside the bell, from any tab: requests to answer and messages to read. It only
/// shows what the multiplayer tab knows (<c>MultiplayerTab.Social.cs</c>), and neither is ever also a
/// notice in the bell.
/// </summary>
public partial class MainWindow
{
    private void InitSocialButton()
    {
        MultiplayerView.SocialChanged += RefreshSocialButton;
        MultiplayerView.SocialChanged += () => _launcherSettingsDialog?.ShowSocial(MultiplayerView.Social);
        RefreshSocialButton();
    }

    internal void RefreshSocialButton()
    {
        var hub = MultiplayerView.Social;
        var waiting = hub?.Waiting ?? 0;
        SocialButton.Visibility = hub != null ? Visibility.Visible : Visibility.Collapsed;
        DressBarTile(SocialButton, SocialCount, waiting, open: false);
        var tip = new List<string> { Strings.Get("FrButtonTip") };
        if (hub?.Unread > 0) tip.Add(Strings.Format("FrButtonTipUnread", hub.Unread));
        if (hub?.Incoming.Count == 1) tip.Add(Strings.Get("FrButtonTipRequest"));
        else if (hub?.Incoming.Count > 1) tip.Add(Strings.Format("FrButtonTipRequests", hub.Incoming.Count));
        SocialToolTip.Content = string.Join(" · ", tip);
        System.Windows.Automation.AutomationProperties.SetName(SocialButton, string.Join(" · ", tip));
    }

    /// <summary>One of the bar's two tiles: blue with the number inside when something waits.</summary>
    private static void DressBarTile(Button tile, TextBlock count, int waiting, bool open)
    {
        tile.Tag = waiting > 0 ? open ? "open news" : "news" : open ? "open" : null;
        count.Text = MessagesView.Badge(waiting);
        count.Visibility = waiting > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SocialButton_Click(object sender, RoutedEventArgs e) => MultiplayerView.OpenSocial();
}
