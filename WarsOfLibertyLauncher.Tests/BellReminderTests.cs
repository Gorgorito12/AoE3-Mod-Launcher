using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>When the bell insists (design 171d). The clock is the test's.</summary>
public class BellReminderTests
{
    private readonly BellReminder _bell = new();
    private readonly List<NotificationItem> _items = new();
    private bool _open, _over, _looking = true, _playing, _dnd, _reduced;
    private double _now;

    private BellFacts Facts => new(NotificationView.BellItems(_items).Where(i => !i.Read).ToList(), _open, _over, _looking, _playing, _dnd, _reduced);

    private BellMove Comes(NotificationKind kind = NotificationKind.UpdateAvailable)
    {
        var item = new NotificationItem { Kind = kind };
        _items.Insert(0, item);
        return _bell.Arrived(TimeSpan.FromSeconds(_now), item, Facts);
    }

    private BellMove Look() => _bell.Update(TimeSpan.FromSeconds(_now), Facts);

    /// <summary>Lives through <paramref name="seconds"/> as the window's timer would, and says when it shook.</summary>
    private List<double> Shakes(double seconds)
    {
        var end = _now + seconds;
        var when = new List<double>();
        while (_bell.Next is { } next && _now + next.TotalSeconds <= end)
        {
            _now += next.TotalSeconds;
            if (Look().Shake) when.Add(_now);
        }
        _now = end;
        return when;
    }

    /// <summary>With nothing left from before, as most launchers open.</summary>
    private void OpenedQuiet() => Assert.Equal(BellMove.None, Look());

    [Fact]
    public void ItShakesOnArrivalThenEvery20SecondsAndEveryMinuteAfterTwo()
    {
        OpenedQuiet();
        Assert.Null(_bell.Next);
        var move = Comes();
        Assert.True(move.Shake);
        Assert.Same(_items[0], Assert.Single(move.Bubble));
        Assert.Equal(new double[] { 20, 40, 60, 80, 100, 120, 180, 240 }, Shakes(250));
    }

    [Fact]
    public void ARepetitionHasNoBubble()
    {
        OpenedQuiet();
        Comes();
        _now = 20;
        var move = Look();
        Assert.True(move.Shake);
        Assert.Empty(move.Bubble);
    }

    [Fact]
    public void OpeningItSilencesItThoughSomeStayUnread_AndANewOneWakesIt()
    {
        OpenedQuiet();
        Comes();
        _open = true;
        Look();
        _open = false;
        Look();
        Assert.Null(_bell.Next);
        Assert.Empty(Shakes(500));
        Assert.True(Comes().Shake);
        Assert.Equal(new double[] { 520, 540 }, Shakes(45));
    }

    [Fact]
    public void OneThatComesWithThePanelOpenIsSeen()
    {
        OpenedQuiet();
        _open = true;
        Assert.Equal(BellMove.None, Comes());
        _open = false;
        Assert.Equal(BellMove.None, Look());
        Assert.Null(_bell.Next);
    }

    [Fact]
    public void ReadingThemAllSilencesIt()
    {
        OpenedQuiet();
        Comes();
        _items[0].Read = true;
        Assert.Equal(BellMove.None, Look());
        Assert.Null(_bell.Next);
    }

    /// <summary>The count stops with it: 12 seconds gone, the mouse half a minute over it, 8 to go.</summary>
    [Fact]
    public void UnderTheMouseItWaitsAndGoesOnFromWhereItWas()
    {
        OpenedQuiet();
        Comes();
        _now = 12;
        _over = true;
        Look();
        Assert.Null(_bell.Next);
        _now = 42;
        _over = false;
        Assert.False(Look().Shake);
        Assert.Equal(new double[] { 50, 70 }, Shakes(30));
    }

    [Fact]
    public void NothingWhilePlaying_AndOnceWithHowManyOnComingBack()
    {
        OpenedQuiet();
        _playing = true;
        _looking = false;
        Assert.Equal(BellMove.None, Comes());
        Assert.Equal(BellMove.None, Comes(NotificationKind.NewMod));
        Assert.Null(_bell.Next);
        _now = 1800;
        _playing = false;
        _looking = true;
        var move = Look();
        Assert.True(move.Shake);
        Assert.Equal(2, move.Bubble.Count);
        Assert.True(move.WhilePlaying);
        Assert.False(Look().Shake);
        Assert.Equal(new double[] { 1820 }, Shakes(25));
    }

    [Fact]
    public void ComingBackFromAnotherWindowSaysAway_AndTellsASingleOneByItsName()
    {
        OpenedQuiet();
        _looking = false;
        Comes();
        Comes();
        _items[0].Read = true;
        _now = 90;
        _looking = true;
        var move = Look();
        Assert.Same(_items[1], Assert.Single(move.Bubble));
        Assert.False(move.WhilePlaying);
    }

    /// <summary>A game's end tells the window nothing, so with the launcher in front it is asked for.</summary>
    [Fact]
    public void WithTheLauncherInFrontOfAGameItAsksUntilTheGameEnds()
    {
        OpenedQuiet();
        _playing = true;
        Look();
        Assert.Null(_bell.Next);
        Comes();
        Assert.Equal(BellReminder.WhilePlayingAsk, _bell.Next);
        _now = 5;
        _playing = false;
        Assert.True(Look().Shake);
    }

    [Fact]
    public void DoNotDisturbKeepsItStillAndQuiet()
    {
        OpenedQuiet();
        _dnd = true;
        Assert.Equal(BellMove.None, Comes());
        Assert.Null(_bell.Next);
    }

    [Fact]
    public void WithReducedEffectsOnlyTheBubble()
    {
        OpenedQuiet();
        _reduced = true;
        var move = Comes();
        Assert.False(move.Shake);
        Assert.Single(move.Bubble);
        Assert.Null(_bell.Next);
    }

    [Fact]
    public void AMedalShakesItWithNoBubble()
    {
        OpenedQuiet();
        var move = Comes(NotificationKind.AchievementUnlocked);
        Assert.True(move.Shake);
        Assert.Empty(move.Bubble);
    }

    /// <summary>What is not in the bell used to shake it, and there was nothing new inside.</summary>
    [Theory]
    [InlineData(NotificationKind.MatchRated)]
    [InlineData(NotificationKind.RatingRefund)]
    [InlineData(NotificationKind.RoomCreated)]
    public void THE_ONE_THAT_MATTERS_WhatTheBellDoesNotHoldDoesNotMoveIt(NotificationKind kind)
    {
        OpenedQuiet();
        Assert.Equal(BellMove.None, Comes(kind));
        Assert.Null(_bell.Next);
    }

    [Fact]
    public void LeftUnreadFromBeforeItShakesOnceOnOpeningAndGoesOn()
    {
        _items.Add(new NotificationItem { Kind = NotificationKind.NewMod });
        _looking = false;   // started in the tray
        Assert.Equal(BellMove.None, Look());
        Assert.Null(_bell.Next);
        _now = 300;
        _looking = true;
        var move = Look();
        Assert.True(move.Shake);
        Assert.Empty(move.Bubble);
        Assert.Equal(new double[] { 320, 340 }, Shakes(40));
    }
}
