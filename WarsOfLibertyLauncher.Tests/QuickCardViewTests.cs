using System;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The quick match card (design 150): what each state says, which buttons it offers, and when the mod and
/// kind pickers show.
/// </summary>
[Collection("wpf-and-language")]
public class QuickCardViewTests
{
    private static QuickCardModel Of(QuickCardState s, QuickCardWait w = QuickCardWait.Nobody,
        QuickMatchKind kind = QuickMatchKind.Ranked, string? elsewhere = null, bool roomCasual = false, int seated = 1, bool playing = false, bool announced = false, int searching = 0)
        => QuickCardView.Of(new QuickCardFacts(s, w, "Wars of Liberty", kind,
            Host: "Kaiser", Minutes: 4, RoomCasual: roomCasual, OtherRooms: 2, Peak: "17:00 y 20:00",
            Rival: "Cuzco", RoomName: "Partida de la noche", ElsewhereMod: elsewhere, Searching: searching,
            Seated: seated, Seats: 4, Playing: playing, CanAnnounce: true, Announced: announced));

    [Fact]
    public void EveryStateSaysSomethingInBothLanguagesAndHasExactlyOnePrimaryAtMost()
    {
        var previous = Strings.Language;
        try
        {
            foreach (var lang in new[] { "es", "en" })
            {
                Strings.SetLanguage(lang);
                foreach (var s in Enum.GetValues<QuickCardState>())
                foreach (var w in Enum.GetValues<QuickCardWait>())
                foreach (var k in Enum.GetValues<QuickMatchKind>())
                foreach (var elsewhere in new[] { null, "Hundred Days" })
                {
                    var m = Of(s, w, k, elsewhere);
                    foreach (var text in new[] { m.Title, m.Bold, m.Line, m.Elsewhere }.Where(t => t != null))
                    {
                        Assert.DoesNotContain("{", text);
                        Assert.False(text!.StartsWith("Qc") || text.StartsWith("Qm"), text);
                    }
                    Assert.NotEmpty(m.Buttons);
                    Assert.True(m.Buttons.Count(b => b.Primary) <= 1, $"{s} {w}");
                    Assert.All(m.Buttons, b => Assert.False(b.Caption.StartsWith("Q"), b.Caption));
                }
            }
        }
        finally { Strings.SetLanguage(previous); }
    }

    [Fact]
    public void ReadyNamesWhoIsWaitingAndOffersTheSearchAndThePickers()
    {
        var m = Of(QuickCardState.Ready, QuickCardWait.Room);
        Assert.Contains("Kaiser", m.Bold);
        Assert.True(m.ShowRival);
        Assert.Equal(QuickCardAction.Search, Assert.Single(m.Buttons).Action);
        Assert.True(m.ShowPickers);
        Assert.Null(m.Elsewhere);
    }

    private static QuickCardModel Watching(bool playing = false, bool starts = false, int? opensIn = null, bool open = true, string? host = "Kaiser")
        => QuickCardView.Of(new QuickCardFacts(QuickCardState.Inside, QuickCardWait.Nobody, "Wars of Liberty", QuickMatchKind.Ranked,
            Host: host, RoomName: "Partida de la noche", Playing: playing, Watching: true, StartsItself: starts, OpensIn: opensIn, GameOpen: open));

    /// <summary>The banner told whoever observed to mark ready (the test of 2027-01-01). Design 172: it says
    /// whose room he watches, in each moment of it.</summary>
    [Fact]
    public void WhoeverObservesIsToldWhoseRoomItIsAndNeverToMarkReady()
    {
        var previous = Strings.Language;
        try
        {
            Strings.SetLanguage(Strings.LangEs);
            Assert.Equal("Observas la sala de Kaiser", Watching().Title);
            Assert.Equal("Kaiser empieza la partida. Tú no te marcas listo.", Watching().Line);
            Assert.Equal("Empieza sola cuando estén listos. Tú no te marcas listo.", Watching(starts: true).Line);
            Assert.Equal("Va a empezar: tu juego se abre en 14 segundos.", Watching(opensIn: 14).Line);
            Assert.Equal("Va a empezar: tu juego se abre en 1 segundo.", Watching(opensIn: 1).Line);
            var match = Watching(playing: true);
            Assert.Equal(("Observas la partida de Kaiser", "Tu juego está abierto como observador."), (match.Title, match.Line));
            Assert.True(match.MatchClock);
            // His game closed: the clock of a game that is not open says nothing.
            Assert.False(Watching(playing: true, open: false).MatchClock);
            Assert.Equal("Partida de la noche", Watching(host: null).Title);
            foreach (var m in new[] { Watching(), match })
            {
                Assert.True(m.Watching);
                Assert.Equal(new[] { QuickCardAction.ViewRoom, QuickCardAction.Leave }, m.Buttons.Select(b => b.Action));
            }
            // Who plays keeps his own words.
            Assert.False(Of(QuickCardState.Inside).Watching);
        }
        finally { Strings.SetLanguage(previous); }
    }

    [Fact]
    public void ACasualRoomSaysItIsCasual()
        => Assert.Equal(Strings.Get("QcRoomSubCasual"),
            Of(QuickCardState.Ready, QuickCardWait.Room, QuickMatchKind.Either, roomCasual: true).Line);

    /// <summary>Under way, the search has fixed the mod and the kind: no pickers, and the title says both.</summary>
    [Fact]
    public void APickerShowsOnlyWhileNothingIsUnderWay()
    {
        foreach (var state in new[] { QuickCardState.Looking, QuickCardState.Waiting, QuickCardState.Found,
                     QuickCardState.MyRoom, QuickCardState.Inside, QuickCardState.Outdated })
            Assert.False(Of(state).ShowPickers, state.ToString());
    }

    [Fact]
    public void LookingSaysTheModAndTheKind()
    {
        var m = Of(QuickCardState.Looking, kind: QuickMatchKind.Casual);
        Assert.Contains("Wars of Liberty", m.Title);
        Assert.Contains(QuickCardView.KindText(QuickMatchKind.Casual), m.Title);
    }

    [Fact]
    public void WaitingShowsTheClockAndTwoWaysOut()
    {
        var m = Of(QuickCardState.Waiting);
        Assert.True(m.ShowClock);
        Assert.Equal(QuickCardMark.Pulse, m.Mark);
        Assert.Equal(new[] { QuickCardAction.ViewRoom, QuickCardAction.Stop }, m.Buttons.Select(b => b.Action));
        Assert.DoesNotContain(m.Buttons, b => b.Primary);
    }

    [Fact]
    public void FoundSaysWhoAndOffersTheRoom()
    {
        var m = Of(QuickCardState.Found);
        Assert.Equal(QuickCardMark.Found, m.Mark);
        Assert.Contains("Cuzco", m.Title);
        Assert.True(Assert.Single(m.Buttons).Primary);
    }

    /// <summary>A mod without a ladder is no longer a dead end: it searches casual, and says so.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AModWithoutALadderSearchesCasual()
    {
        var m = Of(QuickCardState.NotRanked, kind: QuickMatchKind.Casual);
        Assert.Contains("Wars of Liberty", m.Line);
        Assert.Equal(QuickCardAction.Search, Assert.Single(m.Buttons).Action);
        Assert.True(m.ShowPickers);
    }

    /// <summary>Nobody in the chosen mod, somebody in another installed one: the bar says where.</summary>
    [Fact]
    public void SomebodyWaitingInAnotherModIsSaid()
    {
        var m = Of(QuickCardState.Ready, QuickCardWait.Nobody, elsewhere: "Hundred Days");
        Assert.Contains("Hundred Days", m.Elsewhere);
        Assert.Contains("Wars of Liberty", m.Bold);
        // Not when somebody waits right here.
        Assert.Null(Of(QuickCardState.Ready, QuickCardWait.Room, elsewhere: "Hundred Days").Elsewhere);
    }

    /// <summary>
    /// In a room of the player's own the card is about that room: its name, who is missing, and what to do
    /// about it. It used to say "you are in another room" and offer to leave it for a search.
    /// </summary>
    [Fact]
    public void MyRoomSaysWhoIsMissingAndOffersToAnnounceIt()
    {
        var m = Of(QuickCardState.MyRoom);
        Assert.Equal("Partida de la noche", m.Title);
        Assert.Equal(Strings.Format("QcMineLine", 1, 4), m.Line);
        Assert.True(m.RoomClock && m.ShowSeats);
        Assert.Equal(new[] { QuickCardAction.ViewRoom, QuickCardAction.Announce, QuickCardAction.Leave }, m.Buttons.Select(b => b.Action));
        Assert.Equal(Strings.Get("QcCloseRoom"), m.Buttons[^1].Caption);

        var said = Of(QuickCardState.MyRoom, announced: true).Buttons.Single(b => b.Action == QuickCardAction.Announce);
        Assert.False(said.Enabled);
        Assert.Equal(Strings.Get("QcAnnounced"), said.Caption);
    }

    /// <summary>A room with other people in it does not close when the host goes: it passes to one of them, so
    /// the button says so. A full one has nobody to call, and neither does one being played.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ARoomWithPeopleInItIsLeftAndNotClosed()
    {
        Assert.Equal(Strings.Get("QcLeaveRoom"), Of(QuickCardState.MyRoom, seated: 2).Buttons[^1].Caption);
        Assert.DoesNotContain(Of(QuickCardState.MyRoom, seated: 4).Buttons, b => b.Action == QuickCardAction.Announce);
        var playing = Of(QuickCardState.MyRoom, seated: 2, playing: true);
        Assert.DoesNotContain(playing.Buttons, b => b.Action == QuickCardAction.Announce);
        Assert.Equal(Strings.Get("QcPlayingLine"), playing.Line);
        Assert.False(playing.RoomClock);
    }

    [Fact]
    public void InsideSomebodyElsesRoomSaysWhose()
    {
        var m = Of(QuickCardState.Inside);
        Assert.Contains("Kaiser", m.Title);
        Assert.Equal(Strings.Get("QcInsideLine"), m.Line);
        Assert.Equal(new[] { QuickCardAction.ViewRoom, QuickCardAction.Leave }, m.Buttons.Select(b => b.Action));
        // "Mark yourself ready" makes no sense once the match has begun.
        Assert.Equal(Strings.Get("QcPlayingLine"), Of(QuickCardState.Inside, playing: true).Line);
    }

    [Fact]
    public void TheQueueNamesTheOneOtherSearcher()
    {
        Assert.Equal(Strings.Get("QcQueuedAloneBold"), Of(QuickCardState.Queued).Bold);
        Assert.False(Of(QuickCardState.Queued).ShowRival);
        Assert.Contains("Kaiser", Of(QuickCardState.Queued, searching: 1).Bold);
        Assert.Contains("3", Of(QuickCardState.Queued, searching: 3).Bold);
    }
}
