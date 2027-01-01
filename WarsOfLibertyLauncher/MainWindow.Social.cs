using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// The Friends button beside the bell, from any tab: how many friends are online, and the requests to
/// answer and messages to read (design 152j). It only shows what the multiplayer tab knows
/// (<c>MultiplayerTab.Social.cs</c>), and what waits here is never also a notice in the bell.
/// </summary>
public partial class MainWindow
{
    /// <summary>Narrower than this the button gives up its word: the bar also has to hold the pills of
    /// a search and of an update.</summary>
    internal const double BarWordFrom = 1000;

    private void InitSocialButton()
    {
        MultiplayerView.SocialChanged += RefreshSocialButton;
        MultiplayerView.FriendsPresenceChanged += RefreshSocialButton;
        SizeChanged += (_, _) => PlaceSocialWord();
        MultiplayerView.SocialChanged += () => _launcherSettingsDialog?.ShowSocial(MultiplayerView.Social);
        RefreshSocialButton();
    }

    /// <summary>How many waited the last time, null with no friends read.</summary>
    private int? _socialWaiting;

    internal void RefreshSocialButton()
    {
        var hub = MultiplayerView.Social;
        var (online, waiting) = (hub?.OnlineFriends ?? 0, hub?.Waiting ?? 0);
        SocialButton.Visibility = hub != null ? Visibility.Visible : Visibility.Collapsed;
        SocialWord.Text = Strings.Get("FrTitle");
        SocialWord.Foreground = SocialParts.Hex(waiting > 0 ? "#FFFFFF" : "#DCE7F5");
        SocialOnline.Visibility = online > 0 ? Visibility.Visible : Visibility.Collapsed;
        SocialOnlineCount.Text = online.ToString();
        // Not for what was already waiting when the friends were first read.
        if (_socialWaiting is { } before && waiting > before) ShakeTile(SocialIconRotate);
        _socialWaiting = hub == null ? null : waiting;
        DressBarTile(SocialButton, SocialBadge, SocialCount, waiting, open: false, new Thickness(11, 0, 12, 0), new Thickness(11, 0, 7, 0));
        var tip = BarTip("FrTitle", online, waiting);
        SocialToolTip.Content = tip;
        System.Windows.Automation.AutomationProperties.SetName(SocialButton, tip);
        PlaceSocialWord();
    }

    /// <summary>What one of the two tiles says in full: "Friends · 3 online · 4 new".</summary>
    internal static string BarTip(string nameKey, int online, int waiting)
        => FriendsView.Dotted(Strings.Get(nameKey), online > 0 ? Strings.Format("FrButtonTipOnline", online) : "",
            waiting > 0 ? Strings.Format("FrButtonTipNew", waiting) : "");

    private void PlaceSocialWord()
        => SocialWord.Visibility = (ActualWidth > 0 ? ActualWidth : Width) >= BarWordFrom ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>One of the bar's two tiles: quiet, or blue with how many wait in red (design 164). The
    /// colours are the style's, by its Tag.</summary>
    /// <param name="quiet">The room at its sides with nothing waiting; the circle stands nearer the edge.</param>
    /// <param name="steady">The bell alone, with nothing that moves: a full blue instead (design 171f).</param>
    internal static void DressBarTile(Button tile, Border badge, TextBlock count, int waiting, bool open, Thickness quiet, Thickness news, bool steady = false)
    {
        tile.Tag = waiting > 0 ? (open ? "open news" : "news") + (steady ? " steady" : "") : open ? "open" : null;
        tile.Padding = waiting > 0 ? news : quiet;
        count.Text = MessagesView.Badge(waiting);
        badge.Visibility = waiting > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SocialButton_Click(object sender, RoutedEventArgs e) => MultiplayerView.OpenSocial();
}
