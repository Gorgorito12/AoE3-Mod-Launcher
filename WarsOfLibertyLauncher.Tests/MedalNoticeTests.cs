using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Design 159: what counts for the achievements, on the profile and in a casual room.</summary>
[Collection("wpf-and-language")]
public class MedalNoticeTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void AMedalSaysWhetherItNeedsTheRecording()
    {
        Assert.Equal("AchvNoRecordingNeeded", MedalRecording.NoteKey("veteran"));
        Assert.Equal("AchvRecordingNeeded", MedalRecording.NoteKey("mapmaker"));
        // A medal about other medals has no recording to speak of.
        Assert.Null(MedalRecording.NoteKey("historian"));
    }

    [Fact]
    public void TheNoticeNamesOnlyTheMedalsThisGameHas()
    {
        var r = Answer("veteran", "mapmaker", "host");
        Assert.Equal(new[] { AchievementsView.NameOf("veteran", ""), AchievementsView.NameOf("host", "") }, MedalRecording.NamesWithout(r));
        Assert.Empty(MedalRecording.NamesWithout(new AchievementsResponse { Total = 61 }));
    }

    /// <summary>The whole of Wars of Liberty's catalogue: ten of its 101, as the server counts them.</summary>
    [Fact]
    public void TenMedalsOfWarsOfLibertyDoWithoutTheRecording()
        => Assert.Equal(10, MedalRecording.NamesWithout(AchievementsDemoData.WolExtended()).Count);

    /// <summary>One press opens it, puts the lights off and remembers it; the next press closes it and
    /// they stay off.</summary>
    [Fact]
    public void WhatCountsOpensInPlaceAndTheLightsGoOffForGood()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            RankBadge.AnimationsOverride = true;
            Strings.SetLanguage("es");
            try
            {
                var tab = new MultiplayerTab();
                var config = new LauncherConfig();
                typeof(MultiplayerTab).GetField("_config", Private)!.SetValue(tab, config);
                var slot = (Grid)typeof(MultiplayerTab).GetMethod("BuildMedalNotice", Private)!.Invoke(tab, new object[] { Answer("veteran", "host") })!;
                Assert.Single(slot.Children.OfType<BorderLights>());
                Assert.DoesNotContain(Strings.Get("MedalCountsBody"), Words(slot));

                Press(slot);
                Assert.Empty(slot.Children.OfType<BorderLights>());
                Assert.True(config.MedalNoticeRead);
                Assert.Contains(Strings.Get("MedalCountsBody"), Words(slot));
                Assert.Contains("Suman sin grabación: 2 de 61", Words(slot));

                Press(slot);
                Assert.Empty(slot.Children.OfType<BorderLights>());
                Assert.DoesNotContain(Strings.Get("MedalCountsBody"), Words(slot));
            }
            finally
            {
                RankBadge.AnimationsOverride = null;
                Strings.SetLanguage("en");
            }
        });
        Assert.Null(error);
    }

    /// <summary>"Always one opposite the other": half a lap apart is the other side of the card, through
    /// its middle, all the way round.</summary>
    [Theory]
    [InlineData(1100, 62)]
    [InlineData(720, 330)]
    public void TheTwoLightsAreAlwaysOpposite(double width, double height)
    {
        var pieces = BorderLights.Pieces(width, height, 10.5);
        for (var share = 0.0; share < 1; share += 0.01)
        {
            Point one = BorderLights.At(pieces, share), two = BorderLights.At(pieces, share + 0.5);
            Assert.Equal(width, one.X + two.X, 3);
            Assert.Equal(height, one.Y + two.Y, 3);
        }
        // Clockwise: the first goes right along the top while the other goes left along the bottom.
        Assert.True(BorderLights.At(pieces, 0.1).X > BorderLights.At(pieces, 0.05).X);
        Assert.True(BorderLights.At(pieces, 0.6).X < BorderLights.At(pieces, 0.55).X);
        Assert.Empty(BorderLights.Pieces(0, 0, 10.5));
    }

    /// <summary>The host is told to tick it and where; a guest cannot, so is told whom to ask.</summary>
    [Fact]
    public void ACasualRoomWarnsAboveThePlayers()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            foreach (var host in new[] { true, false })
            {
                var tab = EloPreviewTests.RoomTab();
                var sample = RoomDemoData.All().Single(s => s.Name == (host ? "87c" : "159h"));
                tab.ShowSampleRoom(sample);
                var w = tab.LobbyWindowForTests!;
                typeof(MultiplayerTab).GetMethod("SayRecordWarning", Private)!.Invoke(tab, new object[] { w });
                Assert.Equal(Visibility.Visible, w.RoomRecordPanel.Visibility);
                Assert.Equal(host ? Visibility.Visible : Visibility.Collapsed, w.PreflightRecordHelp.Visibility);
                Assert.Equal(Strings.Get("RoomRecordBody"), w.RoomRecordBody.Text);
                // "Don't show this again" was a bare word that nobody took for a button.
                Assert.Same(w.PreflightRecordHelp.Style, w.RoomRecordMute.Style);
                if (!host) Assert.Contains(sample.Players.First(m => m.IsHost).Login, w.RoomRecordTitle.Text);

                var column = (Panel)w.RoomPlayersPanel.Parent;
                Assert.True(column.Children.IndexOf(w.RoomRecordPanel) < column.Children.IndexOf(w.RoomPlayersPanel));
                w.Close();
            }
        });
        Assert.Null(error);
    }

    private static AchievementsResponse Answer(params string[] ids) => new()
    {
        Mod = "aoe3-tad", Total = 61, Earned = 0,
        Groups = new List<AchievementGroup> { new() { Id = "g", Name = "G", Items = ids.Select(id => new AchievementItem { Id = id, Name = id }).ToList() } },
    };

    private static void Press(DependencyObject root)
        => Walk(root).OfType<Button>().Single(b => Equals(b.Tag, "MedalNoticeButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static List<string> Words(DependencyObject root) => Walk(root).OfType<TextBlock>().Select(t => t.Text).ToList();

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var inside in Walk(child)) yield return inside;
    }
}
