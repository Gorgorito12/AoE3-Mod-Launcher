using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The room's "Automatic entry" card. A switch is offered only where it can do something.</summary>
public class RoomLanEntryViewTests
{
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheSwitchIsOfferedOnlyWhenTheGameCanEnterByItself()
    {
        Assert.True(RoomLanEntryView.For(RoomLanAvailability.Available, true, true).ShowSwitch);
        Assert.True(RoomLanEntryView.For(RoomLanAvailability.Available, false, true).ShowSwitch);
        Assert.False(RoomLanEntryView.For(RoomLanAvailability.NotSetUp, true, true).ShowSwitch);
        Assert.False(RoomLanEntryView.For(RoomLanAvailability.CannotSetUp, true, true).ShowSwitch);
        Assert.Equal(RoomLanCardKind.Hidden, RoomLanEntryView.For(RoomLanAvailability.Unknown, true, true).Kind);
    }

    [Fact]
    public void OnAndOffSayDifferentThings()
    {
        var on = RoomLanEntryView.For(RoomLanAvailability.Available, true, true);
        var off = RoomLanEntryView.For(RoomLanAvailability.Available, false, true);
        Assert.Equal(RoomLanCardKind.On, on.Kind);
        Assert.Equal(RoomLanCardKind.Off, off.Kind);
        Assert.NotEqual(on.BodyKey, off.BodyKey);
        Assert.Null(on.ActionKey);
    }

    /// <summary>In a competitive room it is always on, whatever the player chose for the casual ones, and
    /// there is no switch to suggest otherwise. What cannot enter by itself still says so.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACompetitiveRoomEntersByItselfWhateverTheSwitch(bool switchOn)
    {
        Assert.True(RoomLanEntryView.IsOn(switchOn, competitive: true));
        Assert.Equal(switchOn, RoomLanEntryView.IsOn(switchOn, competitive: false));

        var card = RoomLanEntryView.For(RoomLanAvailability.Available, switchOn, true, HomeCityState.Present, competitive: true);
        Assert.Equal(RoomLanCardKind.On, card.Kind);
        Assert.False(card.ShowSwitch);
        Assert.Equal("LanCardAlwaysShort", card.ShortKey);
        Assert.Equal(RoomLanCardKind.NeedsHomeCity, RoomLanEntryView.For(RoomLanAvailability.Available, switchOn, true, HomeCityState.None, competitive: true).Kind);
        Assert.Equal(RoomLanCardKind.NotSetUp, RoomLanEntryView.For(RoomLanAvailability.NotSetUp, switchOn, true, competitive: true).Kind);
    }

    [Fact]
    public void TheSwitchIsFrozenOnceTheMatchIsUnderWay()
    {
        // The arguments are built when the game launches; flipping it later would change nothing.
        Assert.True(RoomLanEntryView.For(RoomLanAvailability.Available, true, inLobbyPhase: true).SwitchEnabled);
        Assert.False(RoomLanEntryView.For(RoomLanAvailability.Available, true, inLobbyPhase: false).SwitchEnabled);
        Assert.Null(RoomLanEntryView.For(RoomLanAvailability.NotSetUp, true, inLobbyPhase: false).ActionKey);
    }

    [Fact]
    public void WhatCannotEnterOffersTheWayToFixItOrTheReason()
    {
        Assert.Equal("LanCardSetUp", RoomLanEntryView.For(RoomLanAvailability.NotSetUp, true, true).ActionKey);
        Assert.Equal("LanCardWhy", RoomLanEntryView.For(RoomLanAvailability.CannotSetUp, true, true).ActionKey);
    }

    [Fact]
    public void TheRoomIsToldTheTruthAboutThisPlayer()
    {
        Assert.True(RoomLanEntryView.EntersByItself(RoomLanAvailability.Available, true));
        Assert.False(RoomLanEntryView.EntersByItself(RoomLanAvailability.Available, false));
        Assert.False(RoomLanEntryView.EntersByItself(RoomLanAvailability.NotSetUp, true));
        Assert.Null(RoomLanEntryView.EntersByItself(RoomLanAvailability.Unknown, true));
    }

    [Fact]
    public void EveryVisibleKindHasAShortSentenceAndAFullOne()
    {
        var cards = new[]
        {
            RoomLanEntryView.For(RoomLanAvailability.Available, true, true),
            RoomLanEntryView.For(RoomLanAvailability.Available, false, true),
            RoomLanEntryView.For(RoomLanAvailability.NotSetUp, true, true),
            RoomLanEntryView.For(RoomLanAvailability.CannotSetUp, true, true),
            RoomLanEntryView.For(RoomLanAvailability.Available, true, true, HomeCityState.None),
            RoomLanEntryView.For(RoomLanAvailability.Available, true, true, competitive: true),
        };
        Assert.Equal(6, cards.Select(c => c.ShortKey).Distinct().Count());
        foreach (var card in cards)
        {
            Assert.NotNull(card.ShortKey);
            Assert.NotNull(card.BodyKey);
            // The strip's sentence is the shorter of the two, in both languages.
            foreach (var lang in new[] { Strings.LangEn, Strings.LangEs })
                Assert.True(Strings.GetIn(lang, card.ShortKey!).Length < Strings.GetIn(lang, card.BodyKey!).Length, card.ShortKey);
        }
        Assert.Null(RoomLanEntryView.For(RoomLanAvailability.Unknown, true, true).ShortKey);
    }

    [Fact]
    public void EveryKeyTheCardUsesExists()
    {
        foreach (var a in new[] { RoomLanAvailability.Available, RoomLanAvailability.NotSetUp, RoomLanAvailability.CannotSetUp })
        foreach (var on in new[] { true, false })
        {
            var card = RoomLanEntryView.For(a, on, true);
            foreach (var key in new[] { card.BodyKey, card.ActionKey, card.ShortKey })
                if (key != null) Assert.NotEqual(key, Strings.Get(key));
        }
        Assert.NotEqual("LanCardNoCityShort", Strings.Get("LanCardNoCityShort"));
        foreach (var key in new[] { "LanCardTitle", "LanCardSwitchOffTip", "LanCardSwitchOnTip" })
            Assert.NotEqual(key, Strings.Get(key));
    }
}
