using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Design 88. What matters is what the window says before the click, and that what it
/// shows is the room it would ask the server for.</summary>
[Collection("wpf-and-language")]
public class CreateRoomDialogTests
{
    private static CreateLobbyDialog NewDialog(LauncherConfig? config = null, Func<ModProfile, Task<string>>? hash = null, bool noTreaty = false)
    {
        var profile = new ModProfile { Id = "wol", DisplayName = "WoL", NoTreatyRules = noTreaty };
        return new CreateLobbyDialog(
            new MultiplayerSession(new LauncherConfig()),
            new List<ModProfile> { profile },
            profile,
            hash ?? (_ => Task.FromResult("0123456789abcdef")),
            _ => new ModCopyInfo(false, false, Array.Empty<ModCopyChoice>()),
            _ => Task.CompletedTask,
            config: config);
    }

    private static void Run(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage("es");
                body();
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    [Theory]
    [InlineData("casual", 0)]
    [InlineData("1v1", 1)]
    [InlineData("2v2", 2)]
    [InlineData("3v3", 3)]
    [InlineData("anything else", 0)]
    public void ItOpensOnTheLastKindOfRoom(string last, int segment)
    {
        Run(() =>
        {
            var dialog = NewDialog(new LauncherConfig { LastRoomKind = last });
            Assert.Equal("active", dialog.KindRow.Buttons.ElementAt(segment).Tag as string);
            dialog.Close();
        });
    }

    // ------------------------------------------------------ the same window over an open room (design 162, F)

    private static readonly RoomSettingsState OpenRoom = new("WoL · Ranked 2v2", RoomFormat.TwoVTwo, 4, 0, LanAutoStartArgs.Standard, RoomAccess.Everyone);

    private static CreateLobbyDialog Settings(RoomSettingsState? room = null, RoomSettingsPeople? people = null, Func<RoomSettingsRequest, Task<string?>>? save = null)
    {
        var profile = new ModProfile { Id = "wol", DisplayName = "WoL" };
        return new CreateLobbyDialog(new MultiplayerSession(new LauncherConfig()), new List<ModProfile> { profile }, profile,
            _ => throw new InvalidOperationException("an open room's mod is not hashed again"),
            _ => new ModCopyInfo(false, false, Array.Empty<ModCopyChoice>()), _ => Task.CompletedTask, friends: true,
            edit: new RoomSettingsSession(room ?? OpenRoom, () => people ?? new RoomSettingsPeople(4, 0, 2, 2),
                r => r.Kind + "/" + r.PlayingSeats, save ?? (_ => Task.FromResult<string?>(null))));
    }

    private static string[] Lines(CreateLobbyDialog dialog)
        => dialog.SaveLines.Children.OfType<System.Windows.Controls.Grid>()
            .Select(g => g.Children.OfType<System.Windows.Controls.TextBlock>().Single().Text).ToArray();

    [Fact]
    public void OverAnOpenRoomItChangesNothingByOpening() => Run(() =>
    {
        var dialog = Settings();
        Assert.Equal(Strings.Get("RoomSetTitleBar"), dialog.Title);
        Assert.False(dialog.CreateButton.IsEnabled);
        Assert.Equal(new[] { Strings.Get("RoomSetNothing") }, Lines(dialog));
        Assert.Equal(Visibility.Collapsed, dialog.NetCard.Visibility);
        Assert.Equal(Visibility.Visible, dialog.ModFixedText.Visibility);
        Assert.False(dialog.ModPickButton.IsHitTestVisible);
        // A name that reads like one of ours is still the host's: another kind does not rewrite it.
        dialog.SelectKind(RoomFormat.Casual);
        Assert.Equal("WoL · Ranked 2v2", dialog.RoomTitleBox.Text);
        // And back again there is nothing to save.
        dialog.SelectKind(RoomFormat.TwoVTwo);
        Assert.False(dialog.CreateButton.IsEnabled);
        dialog.Close();
    });

    [Fact]
    public void WhatDoesNotFitWhoIsInsideCannotBePicked() => Run(() =>
    {
        var dialog = Settings();
        Assert.Equal(new[] { true, false, true, true }, dialog.KindRow.Buttons.Select(b => b.IsEnabled));
        Assert.Contains("1v1", dialog.KindFits.Text);
        dialog.SelectKind(RoomFormat.Casual);
        // It proposes the seats it had, and the ones under four are off.
        Assert.Equal(new[] { false, false, true, true, true, true, true }, dialog.MaxPlayersRow.Buttons.Select(b => b.IsEnabled));
        Assert.Equal(4, dialog.MaxPlayersRow.Selected);
        Assert.Equal(string.Format(Strings.Get("RoomSetToKindCasual"), "Casual/4"), Lines(dialog)[0]);
        Assert.True(dialog.CreateButton.IsEnabled);
        dialog.Close();
    });

    [Fact]
    public void AnOldLauncherInsideLeavesOnlyTheNameAndWhoMayEnter() => Run(() =>
    {
        var dialog = Settings(OpenRoom with { Kind = RoomFormat.Casual, PlayingSeats = 6 }, new RoomSettingsPeople(2, 0, 0, 0, "Kaiser tiene que actualizar"));
        Assert.Equal("Kaiser tiene que actualizar", dialog.KindFits.Text);
        Assert.Equal(new[] { true, false, false, false }, dialog.KindRow.Buttons.Select(b => b.IsEnabled));
        Assert.Single(dialog.MaxPlayersRow.Buttons, b => b.IsEnabled);
        Assert.False(dialog.GameRulesCombo.IsEnabled);
        dialog.SelectAccess(RoomAccess.Friends);
        dialog.RoomTitleBox.Text = "Otra sala";
        Assert.True(dialog.CreateButton.IsEnabled);
        dialog.Close();
    });

    [Fact]
    public void ARefusalStaysInTheWindowWithWhatWasChosen() => Run(() =>
    {
        RoomSettingsRequest? sent = null;
        var dialog = Settings(OpenRoom with { Access = RoomAccess.Password },
            save: r => { sent = r; return Task.FromResult<string?>("No se pudo"); });
        Assert.Equal(Strings.Get("RoomSetPasswordSame"), dialog.PasswordPlaceholder.Text);
        Assert.False(dialog.CreateButton.IsEnabled);
        dialog.SelectKind(RoomFormat.ThreeVThree);
        dialog.CreateButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal((true, 6), (sent!.Competitive, sent.MaxPlayers));
        Assert.Null(sent.Password);
        Assert.Equal("No se pudo", dialog.ErrorText.Text);
        Assert.True(dialog.CreateButton.IsEnabled);
        Assert.Equal(Strings.Get("RoomSetSave"), dialog.CreateButton.Content);
        dialog.Close();
    });

    [Theory]
    [InlineData(RoomFormat.Casual, "casual")]
    [InlineData(RoomFormat.OneVOne, "1v1")]
    [InlineData(RoomFormat.TwoVTwo, "2v2")]
    [InlineData(RoomFormat.ThreeVThree, "3v3")]
    public void TheKindSurvivesTheSettings(RoomFormat kind, string token)
    {
        Assert.Equal(token, RoomFormats.KindToken(kind));
        Assert.Equal(kind, RoomFormats.FromKindToken(token));
    }

    /// <summary>The footer says what stops the room before the click, the first thing first.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheFooterNamesTheFirstErrorBeforeTheClick()
    {
        Run(() =>
        {
            var dialog = NewDialog();
            Assert.True(dialog.CreateButton.IsEnabled);
            Assert.Equal(Visibility.Collapsed, dialog.ErrorText.Visibility);

            dialog.RoomTitleBox.Text = "Wo";
            Assert.False(dialog.CreateButton.IsEnabled);
            Assert.Equal(Strings.Get("MpCreateDialogTitleTooShort"), dialog.ErrorText.Text);

            dialog.RoomTitleBox.Text = "Mi sala";
            dialog.SelectAccess(RoomAccess.Password);
            Assert.False(dialog.CreateButton.IsEnabled);
            Assert.Equal(Strings.Get("MpCreateDialogNoPassword"), dialog.ErrorText.Text);

            dialog.PasswordBox.Password = "guardia";
            Assert.True(dialog.CreateButton.IsEnabled);
            Assert.Equal(Visibility.Collapsed, dialog.ErrorText.Visibility);
            dialog.Close();
        });
    }

    [Fact]
    public void AFailedFingerprintComesBeforeTheNameAndStopsTheRoom()
    {
        Run(() =>
        {
            var dialog = NewDialog(hash: _ => throw new InvalidOperationException("no"));
            dialog.RoomTitleBox.Text = "Wo";
            Assert.False(dialog.CreateButton.IsEnabled);
            Assert.Equal(Strings.Get("MpCreateDialogNoFingerprint"), dialog.ErrorText.Text);
            dialog.Close();
        });
    }

    [Fact]
    public void WhileTheFingerprintIsComputedCreateWaitsAndNothingIsWrong()
    {
        Run(() =>
        {
            var dialog = NewDialog(hash: _ => new TaskCompletionSource<string>().Task);
            Assert.False(dialog.CreateButton.IsEnabled);
            Assert.Equal(Visibility.Collapsed, dialog.ErrorText.Visibility);
            dialog.Close();
        });
    }

    [Fact]
    public void ASuggestionIsTheNameNotAnAddition()
    {
        Run(() =>
        {
            var dialog = NewDialog();
            dialog.RoomTitleBox.Text = "Vengan noobs";
            dialog.Suggest2.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(Strings.Get("MpCreateDialogSuggestNight"), dialog.RoomTitleBox.Text);
            dialog.Close();
        });
    }

    private static int[] OfferedRules(CreateLobbyDialog dialog) =>
        dialog.GameRulesCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().Select(i => (int)i.Tag).ToArray();

    [Fact]
    public void AModWithoutTreatiesNeverOffersThem_AndASavedTreatyFallsBackToStandard()
    {
        Run(() =>
        {
            var dialog = NewDialog(new LauncherConfig { LastRoomKind = "casual", LastRoomGameRules = LanAutoStartArgs.Treaty20 }, noTreaty: true);
            Assert.Equal(new[] { LanAutoStartArgs.Standard, LanAutoStartArgs.Classic, LanAutoStartArgs.KingOfTheHill }, OfferedRules(dialog));
            Assert.Equal(LanAutoStartArgs.Standard, dialog.GameRules);
            dialog.Close();

            var other = NewDialog(new LauncherConfig { LastRoomKind = "casual", LastRoomGameRules = LanAutoStartArgs.Treaty20 });
            Assert.Equal(LanAutoStartArgs.OfferedRules, OfferedRules(other));
            Assert.Equal(LanAutoStartArgs.Treaty20, other.GameRules);
            other.Close();
        });
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_ACompetitiveRoomShowsStandardFixed_AndCasualGetsItsChoiceBack()
    {
        Run(() =>
        {
            var dialog = NewDialog(new LauncherConfig { LastRoomKind = "casual" });
            dialog.SelectGameRules(LanAutoStartArgs.KingOfTheHill);
            Assert.Equal(LanAutoStartArgs.KingOfTheHill, dialog.GameRules);

            dialog.SelectKind(RoomFormat.OneVOne);
            Assert.Equal(Visibility.Collapsed, dialog.GameRulesCombo.Visibility);
            Assert.Equal(Visibility.Visible, dialog.GameRulesFixed.Visibility);
            Assert.Equal(Strings.Get("MpCreateDialogRulesStandard"), dialog.GameRulesFixedText.Text);
            Assert.Equal(LanAutoStartArgs.Standard, dialog.GameRules);

            dialog.SelectKind(RoomFormat.Casual);
            Assert.Equal(Visibility.Visible, dialog.GameRulesCombo.Visibility);
            Assert.Equal(LanAutoStartArgs.KingOfTheHill, dialog.GameRules);
            dialog.Close();
        });
    }

    /// <summary>A competitive room grows to fit its observers; a casual one gives up seats.</summary>
    [Fact]
    public void TheSummaryCountsThePlayersOnBothSidesOfTheChoice()
    {
        Run(() =>
        {
            var dialog = NewDialog();
            dialog.SelectSpectatorSlots(1);
            Assert.Equal("3", dialog.SummaryPlayers.Text);

            dialog.SelectKind(RoomFormat.TwoVTwo);
            Assert.Equal("4", dialog.SummaryPlayers.Text);
            Assert.Equal(Visibility.Collapsed, dialog.SummaryObserversBlock.Visibility);

            dialog.SelectSpectatorSlots(2);
            Assert.Equal("4", dialog.SummaryPlayers.Text);
            Assert.Equal(Visibility.Visible, dialog.SummaryObserversBlock.Visibility);
            Assert.Equal("2", dialog.SummaryObservers.Text);
            dialog.Close();
        });
    }

    [Fact]
    public void AnybodyCanLetPeopleObserve_AndNobodyDoesByDefault()
    {
        Run(() =>
        {
            var dialog = NewDialog();
            Assert.Equal(Visibility.Visible, dialog.ObserversBlock.Visibility);
            Assert.Equal(Visibility.Collapsed, dialog.SummaryObserversBlock.Visibility);
            dialog.Close();
        });
    }

    [Fact]
    public void TheShortHashKeepsBothEnds()
        => Assert.Equal("0123\u2026cdef", CreateLobbyDialog.ShortHash("0123456789abcdef"));
}
