using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The pure rules under the rooms page of design 150: the filters, a group's average, who is in a room, the bell of
/// a room and the rooms opened with one click.
/// </summary>
public class RoomsPageRulesTests
{
    private static LobbySummary Room(string id, int max = 2, int current = 1, bool rated = false, string status = "open", int watchers = 0) => new()
    {
        Id = id, Title = "Sala " + id, ModId = "wol", MaxPlayers = max, CurrentPlayers = current, Competitive = rated, Status = status, SpectatorSlots = watchers,
        Host = new LobbyHost { Id = "host-" + id, DisplayName = "Host " + id },
    };

    // ---- Filters ----

    [Fact]
    public void EachFilterKeepsItsOwnAndCountsThem()
    {
        var rooms = new[] { Room("A", rated: true), Room("B"), Room("C", max: 4), Room("D", max: 6, rated: true), Room("E", max: 4, watchers: 2) };
        var counts = RoomFilterRule.Counts(rooms, r => r.Id is "B" or "D");
        Assert.Equal(5, counts[RoomFilter.All]);
        Assert.Equal(2, counts[RoomFilter.Ranked]);
        Assert.Equal(3, counts[RoomFilter.Casual]);
        // A 1v1 with two seats to watch from is not a team room.
        Assert.Equal(2, counts[RoomFilter.Teams]);
        Assert.Equal(2, counts[RoomFilter.Friends]);
    }

    [Fact]
    public void WithFriendsIsOfferedOnlyWhereTheServerKeepsFriends()
    {
        Assert.DoesNotContain(RoomFilter.Friends, RoomFilterRule.Offered(friends: false));
        Assert.Equal(Enum.GetValues<RoomFilter>(), RoomFilterRule.Offered(friends: true));
        Assert.All(Enum.GetValues<RoomFilter>(), f => Assert.NotEqual(RoomFilterRule.LabelKey(f), Strings.Get(RoomFilterRule.LabelKey(f))));
    }

    // ---- The group's average ----

    /// <summary>An average worked out from a hidden rating would give it away, so there is none while one of
    /// them is being placed, hides theirs or cannot be named.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AHiddenRatingLeavesNoAverage()
    {
        Assert.Null(RoomGroupElo.Of(4, new double?[] { 1500, null }));
        Assert.Null(RoomGroupElo.Of(4, new double?[] { 1500, 1400 }, unknown: 1));
    }

    [Fact]
    public void OnlyATeamRoomWithSomebodyBesidesItsHostHasAnAverage()
    {
        Assert.Equal(1450, RoomGroupElo.Of(4, new double?[] { 1500, 1400 }));
        Assert.Null(RoomGroupElo.Of(4, new double?[] { 1500 }));
        Assert.Null(RoomGroupElo.Of(2, new double?[] { 1500, 1400 }));
    }

    // ---- Who is in a room ----

    [Fact]
    public void TheMembersComeWithTheHostFirstAndWithoutWhoeverWatches()
    {
        var room = Room("A", max: 5, current: 4, watchers: 1);
        room.Members = new List<ListedMember>
        {
            new() { Id = "two", Role = "player" }, new() { Id = "eye", Role = "spectator" }, new() { Id = "host-A", Role = "player" }, new() { Id = "three", Role = "player" },
        };
        room.SpectatorsPresent = 1;
        var people = RoomPeople.Of(room, Array.Empty<LobbyHost>());
        Assert.Equal(new[] { "host-A", "two", "three" }, people.Players.Select(p => p.Id));
        Assert.Equal((0, 1, 4), (people.Unknown, people.Free, people.Seats));
        Assert.Equal("eye", Assert.Single(people.Watchers).Id);
        Assert.Equal((1, 0), (people.Watching, people.FreeToWatch));
    }

    /// <summary>A server that counts the observers and does not name them, and a room that seats them with
    /// nobody there yet.</summary>
    [Fact]
    public void WhoeverWatchesIsCountedEvenWithoutAName()
    {
        var counted = Room("A", max: 4, current: 3, watchers: 2);
        counted.SpectatorsPresent = 1;
        var people = RoomPeople.Of(counted, Array.Empty<LobbyHost>());
        Assert.Empty(people.Watchers);
        Assert.Equal((1, 1, 2, 2), (people.UnknownWatching, people.FreeToWatch, people.Seated, people.Seats));

        var empty = RoomPeople.Of(Room("B", max: 3, current: 1, watchers: 1), Array.Empty<LobbyHost>());
        Assert.Equal((0, 1), (empty.Watching, empty.FreeToWatch));
        var none = RoomPeople.Of(Room("C", max: 2, current: 1), Array.Empty<LobbyHost>());
        Assert.Equal((0, 0), (none.Watching, none.FreeToWatch));
    }

    /// <summary>The player who came in to observe is not one more player in the viewer's own row: until
    /// design 172 the roster was read without them and the row said nothing of it.</summary>
    [Fact]
    public void MyRoomsRosterKeepsWhoWatchesApart()
    {
        var room = Room("A", max: 3, current: 2, watchers: 1);
        room.Members = new List<ListedMember> { new() { Id = "host-A", Role = "player" }, new() { Id = "me", Role = "player", Rating = 1612 } };
        var people = RoomPeople.Of(room, Array.Empty<LobbyHost>())
            .WithRoster(new[] { new LobbyHost { Id = "host-A" } }, new[] { new LobbyHost { Id = "me" } });
        Assert.Equal("host-A", Assert.Single(people.Players).Id);
        Assert.Equal(1612, Assert.Single(people.Watchers).Rating);
        Assert.Equal((1, 2, 0), (people.Free, people.Seats, people.FreeToWatch));
    }

    /// <summary>The seats of a room that can be watched fit the column at each of its widths and at a larger
    /// text, and whoever watches is always drawn.</summary>
    [Fact]
    public void TheSeatsOfAWatchedRoomFitTheirColumn()
    {
        foreach (var factor in new[] { 1, 1.25 })
        foreach (var (column, most) in new[] { (88, 3), (90, 3), (126, 5), (218, 8) })
        for (var seats = 2; seats <= 6; seats++)
        for (var watching = 0; watching <= 2; watching++)
        for (var free = watching == 0 ? 1 : 0; watching + free <= 2; free++)
        {
            var width = Math.Ceiling(column * factor);
            var plan = RoomSeatsPlan.For(width, seats, most, watching, free, factor);
            var what = $"{seats} seats, {watching} watching, {free} free in {width}";
            Assert.True(plan.Width(seats, watching, factor) <= width, $"{what}: {plan.Width(seats, watching, factor)}");
            Assert.True(plan.Faces >= 1 && plan.Faces <= Math.Min(seats, most), what);
            Assert.True(watching + plan.Free >= 1, what);
        }
        // With room to spare it is the design's own spacing.
        Assert.Equal(new RoomSeatsPlan(4, 1, 3, 6, 7), RoomSeatsPlan.For(218, 4, 8, 1, 1));
    }

    /// <summary>
    /// A server without members names only the host. The others are whoever the presence list places in the
    /// room, and the rest are counted, never drawn as a free seat.
    /// </summary>
    [Fact]
    public void AnOlderServersRoomCountsWhoeverItCannotName()
    {
        var room = Room("A", max: 6, current: 4);
        var people = RoomPeople.Of(room, new[] { new LobbyHost { Id = "seen" }, new LobbyHost { Id = "host-A" } });
        Assert.Equal(new[] { "host-A", "seen" }, people.Players.Select(p => p.Id));
        Assert.Equal((2, 2, 6, 4), (people.Unknown, people.Free, people.Seats, people.Seated));
        // The presence list may be ahead of the count: nobody is seated twice over.
        Assert.Equal(2, RoomPeople.Of(Room("B", max: 2, current: 2), new[] { new LobbyHost { Id = "x" }, new LobbyHost { Id = "y" } }).Seated);
    }

    /// <summary>The viewer's own room by its own roster, which is live: the list, not read behind the room's
    /// window, went on saying "1/4 · Join" to the player who had just walked in.</summary>
    [Fact]
    public void MyRoomIsDrawnFromItsOwnRoster()
    {
        var room = Room("A", max: 4, current: 1);
        room.Host!.Rating = 1612;
        var people = RoomPeople.Of(room, Array.Empty<LobbyHost>()).WithRoster(new[] { new LobbyHost { Id = "host-A" }, new LobbyHost { Id = "me" } });
        Assert.Equal(new[] { "host-A", "me" }, people.Players.Select(p => p.Id));
        // What the list knows of somebody (the badge, the rating) is kept.
        Assert.Equal(1612, people.Players[0].Rating);
        Assert.Equal((0, 2, 4), (people.Unknown, people.Free, people.Seats));
        // Before the roster arrives the list's word stands.
        Assert.Equal(1, RoomPeople.Of(room, Array.Empty<LobbyHost>()).WithRoster(Array.Empty<LobbyHost>()).Seated);
    }

    // ---- The bell ----

    [Fact]
    public void TheBellWaitsForWhatTheRoomLacks()
    {
        Assert.Equal(RoomAlertKind.MatchEnds, RoomAlerts.KindFor(RoomAction.TellMe));
        Assert.Equal(RoomAlertKind.SeatFrees, RoomAlerts.KindFor(RoomAction.Full));
        Assert.Null(RoomAlerts.KindFor(RoomAction.Join));
    }

    [Fact]
    public void AMatchThatEndsIsToldOnce()
    {
        var bells = new RoomAlerts();
        Assert.True(bells.Toggle("A", "Sala A", "wol", RoomAlertKind.MatchEnds));
        Assert.Empty(bells.Read(new[] { Room("A", current: 2, status: "in_game") }));
        var told = Assert.Single(bells.Read(new[] { Room("A", current: 1) }));
        Assert.True(told.Open);
        Assert.False(bells.Any);
        Assert.Empty(bells.Read(new[] { Room("A") }));
    }

    [Fact]
    public void AMatchWhoseRoomClosedHasEndedTooWithNothingToJoin()
    {
        var bells = new RoomAlerts();
        bells.Toggle("A", "Sala A", "wol", RoomAlertKind.MatchEnds);
        var told = Assert.Single(bells.Read(Array.Empty<LobbySummary>()));
        Assert.False(told.Open);
        Assert.Equal("Sala A", told.Title);
    }

    /// <summary>
    /// A full room is waited for through its match, and it is told when there is a seat to play in. One that
    /// closed is forgotten without a word: there is no seat to offer.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_AFullRoomIsToldWhenASeatFrees()
    {
        var bells = new RoomAlerts();
        bells.Toggle("A", "Sala A", "wol", RoomAlertKind.SeatFrees);
        Assert.Empty(bells.Read(new[] { Room("A", current: 2) }));
        Assert.Empty(bells.Read(new[] { Room("A", current: 2, status: "in_game") }));
        Assert.True(bells.Has("A"));
        Assert.True(Assert.Single(bells.Read(new[] { Room("A", current: 1) })).Open);

        bells.Toggle("B", "Sala B", "wol", RoomAlertKind.SeatFrees);
        Assert.Empty(bells.Read(Array.Empty<LobbySummary>()));
        Assert.False(bells.Any);
    }

    [Fact]
    public void ABellCanBeTakenBack()
    {
        var bells = new RoomAlerts();
        bells.Toggle("A", "Sala A", "wol", RoomAlertKind.SeatFrees);
        Assert.False(bells.Toggle("A", "Sala A", "wol", RoomAlertKind.SeatFrees));
        Assert.False(bells.Any);
    }

    // ---- Who won ----

    private static LobbyLiveResult Result(int? seconds, params (string Name, double Result)[] players) => new()
    {
        DurationSeconds = seconds, Players = players.Select(p => new LobbyLiveResultPlayer { Id = p.Name, DisplayName = p.Name, Result = p.Result }).ToList(),
    };

    [Fact]
    public void TheNoticeSaysWhoWonAndInHowLong()
    {
        var before = Strings.Language;
        Strings.SetLanguage("es");
        try
        {
            string? Said(LobbyLiveResult? r) => RoomEnding.Said(r) is { } w ? w.Who + w.After : null;
            Assert.Equal("Ganó Almirante en 24 min.", Said(Result(1440, ("Almirante", 1), ("Kaiser", 0))));
            Assert.Equal("Ganaron Aluclown y Boyero en 31 min.", Said(Result(1870, ("Tamerlán", 0), ("Aluclown", 1), ("Boyero", 1), ("Quilmes", 0))));
            Assert.Equal("Ganó el equipo de A en 40 min.", Said(Result(2400, ("A", 1), ("B", 1), ("C", 1), ("X", 0), ("Y", 0), ("Z", 0))));
            Assert.Equal("Ganó Almirante.", Said(Result(null, ("Almirante", 1), ("Kaiser", 0))));
            Assert.Equal("Ganó UnstoppableStre… en 1 min.", Said(Result(12, ("UnstoppableStreletsy", 1), ("Kaiser", 0))));
        }
        finally { Strings.SetLanguage(before); }
    }

    /// <summary>A match nobody could read is stored as a draw, and one that was called off is not stored:
    /// neither has a winner to name.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_NobodyIsNamedWinnerOfAMatchWithNoResult()
    {
        Assert.Null(RoomEnding.Said(null));
        Assert.Null(RoomEnding.Said(new LobbyLiveResult()));
        Assert.Null(RoomEnding.Said(Result(1440, ("Almirante", .5), ("Kaiser", .5))));
    }

    // ---- The two teams ----

    [Fact]
    public void TheTeamsAreSplitOnlyWhenEverybodysIsKnown()
    {
        LobbySummary Teams(params int?[] of)
        {
            var room = Room("A", current: of.Length, status: "in_game");
            room.MaxPlayers = of.Length;
            room.Members = of.Select((t, i) => new ListedMember { Id = i == 0 ? "host-A" : "p" + i, Team = t }).ToList();
            return room;
        }
        (int, int)? Split(LobbySummary room) => RoomPeople.Of(room, Array.Empty<LobbyHost>()).Sides() is { } s ? (s.One.Count, s.Two.Count) : null;
        Assert.Equal((2, 2), Split(Teams(1, 2, 2, 1)));
        Assert.Null(Split(Teams(1, 2, null, 1)));
        Assert.Null(Split(Teams(1, 1, 1, 1)));
        Assert.Null(Split(Teams(null, null)));
    }

    // ---- One click ----

    [Fact]
    public void LikeLastTimeIsOfferedOnlyAfterARoomWasCreated()
    {
        Assert.Equal(new[] { RoomPresetKind.Ranked, RoomPresetKind.Casual }, RoomPresets.Of(null).Select(p => p.Kind));
        Assert.Equal(2, RoomPresets.Of(new LauncherConfig()).Count);

        var last = RoomPresets.Of(new LauncherConfig { LastRoomKind = "casual", LastRoomPlayers = 5, LastRoomTitle = " Partida de la noche " })[^1];
        Assert.Equal((RoomPresetKind.Last, 5, "Partida de la noche", false), (last.Kind, last.Seats, last.Title, last.Competitive));
        // A rated room has the seats of its format, whatever was saved.
        var rated = RoomPresets.Of(new LauncherConfig { LastRoomKind = RoomFormats.KindToken(RoomFormat.TwoVTwo), LastRoomPlayers = 7 })[^1];
        Assert.Equal((RoomFormat.TwoVTwo, 4, true), (rated.Format, rated.Seats, rated.Competitive));
    }

    // ---- When the list is read ----

    /// <summary>
    /// The one thing that reads the list with nobody looking is a bell the player set, and only when the
    /// server says something changed: the poll stays off.
    /// </summary>
    [Fact]
    public void ABellReadsTheListWhenTheServerSaysItChangedEvenMinimized()
    {
        Assert.True(RoomsPageRefresh.ShouldRefreshOnAnnouncement(true, false, false, false, false, windowMinimized: true, bellSet: true));
        Assert.False(RoomsPageRefresh.ShouldRefreshOnAnnouncement(true, false, false, false, false, windowMinimized: true, bellSet: false));
        Assert.False(RoomsPageRefresh.ShouldRefreshOnAnnouncement(false, true, true, false, true, bellSet: true));
        Assert.False(RoomsPageRefresh.ShouldPollList(true, true, false, true, windowMinimized: true));
    }
}
