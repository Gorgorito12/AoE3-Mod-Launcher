using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The server does not answer: nothing the player wrote is lost, and the launcher does not say
/// "Connected". Found with a relay that cut the connection for a minute (24-12-2026).
/// </summary>
[Collection("wpf-and-language")]
public class ServerOutOfReachTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]    // one lost answer of the list is a blip
    [InlineData(false, false, false)]  // the channel alone also drops when the account opens elsewhere
    [InlineData(false, true, true)]
    public void TheServerIsGoneWhenBothFail(bool channel, bool listFailed, bool gone)
        => Assert.Equal(gone, RoomSocketEvents.ServerLooksGone(channel, listFailed));

    [Fact]
    public void ALineThatCannotLeaveStaysInTheBox_AndSaysWhy()
    {
        string? text = null, notice = null;
        var shown = Visibility.Collapsed;
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            // Never started, so never open: what a reconnecting socket is.
            var socket = new LobbyWebSocket(new Uri("ws://127.0.0.1:1/"), LobbyWebSocket.HelloMode.SessionToken, "x");
            typeof(MultiplayerTab).GetField("_globalChatSocket", Private)!.SetValue(tab, socket);
            var box = (TextBox)tab.FindName("GlobalChatInput");
            box.Text = "one more?";
            typeof(MultiplayerTab).GetMethod("SendGlobalChat", Private)!.Invoke(tab, null);
            var line = (TextBlock)tab.FindName("GlobalChatNotice");
            (text, notice, shown) = (box.Text, line.Text, line.Visibility);
        });
        Assert.Null(error);
        Assert.Equal("one more?", text);
        Assert.Equal(Visibility.Visible, shown);
        Assert.Equal(Strings.Get("MpChatNotSent"), notice);
    }

    [Theory]
    [InlineData(true, false, "MpChipConnected")]
    [InlineData(false, true, "MpChipReconnecting")]
    public void TheChipSaysItOutsideARoomToo(bool channel, bool listFailed, string key)
    {
        string? said = null;
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = new MultiplayerTab();
            typeof(MultiplayerTab).GetField("_liveChannelUp", Private)!.SetValue(tab, channel);
            typeof(MultiplayerTab).GetField("_roomsFetchFailed", Private)!.SetValue(tab, listFailed);
            said = (string)typeof(MultiplayerTab).GetMethod("ConnectionWord", Private)!.Invoke(tab, null)!;
        });
        Assert.Null(error);
        Assert.Equal(Strings.Get(key), said);
    }
}
