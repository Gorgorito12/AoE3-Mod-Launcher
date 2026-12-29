using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What the Library says of a mod's multiplayer (design 168 H): only what there is to say.</summary>
[Collection("wpf-and-language")]
public class LibraryBoxesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 20, 0, 0, TimeSpan.Zero);

    private static LobbySummary Room(string mod, string status = "open") => new() { ModId = mod, Status = status };

    private static TournamentSummary Cup(string status, string id = "c", string? mod = "wol", string? ended = null, string? winner = null, int? capacity = null, int? confirmed = null)
        => new() { Id = id, Name = "Copa " + id, ModId = mod, Status = status, FinishedAt = ended, WinnerName = winner, Capacity = capacity, ConfirmedCount = confirmed };

    private static AchievementsResponse Held(string mod, int earned, int total, string? last = null) => new()
    {
        Mod = mod,
        Mods = new() { new AchievementModCount { Mod = mod, Earned = earned, Total = total } },
        Latest = last == null ? null : new() { new MedalRef { EarnedAt = last } },
    };

    private static IReadOnlyList<LibraryBox> Of(IReadOnlyList<LobbySummary>? rooms = null, IReadOnlyList<TournamentSummary>? cups = null,
        AchievementsResponse? medals = null, AchievementsResponse? here = null)
    {
        var previous = Strings.Language;
        Strings.SetLanguage(Strings.LangEs);
        try
        {
            return LibraryBoxesView.For("wol", rooms, cups == null ? null : new TournamentListResponse { Tournaments = cups.ToList() }, medals, here, Now);
        }
        finally { Strings.SetLanguage(previous); }
    }

    /// <summary>THE ONE THAT MATTERS: nothing to say, no box. Another mod's rooms, tournaments and medals are
    /// not this one's.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_WithNothingToSayThereIsNoBox()
    {
        Assert.Empty(Of());
        Assert.Empty(Of(Array.Empty<LobbySummary>(), Array.Empty<TournamentSummary>(), Held("wol", 0, 101)));
        Assert.Empty(Of(new[] { Room("improvement-mod") }, new[] { Cup("running", mod: "improvement-mod") }, Held("improvement-mod", 5, 60)));
    }

    [Fact]
    public void RoomsSayTheOpenOnesFirst()
    {
        var box = Assert.Single(Of(new[] { Room("wol"), Room("WOL"), Room("wol", "in_game"), Room("aoe3-tad") }));
        Assert.Equal((LibraryBoxKind.Rooms, "2 salas abiertas", "1 partida en curso"), (box.Kind, box.Title, box.Sub));
        box = Assert.Single(Of(new[] { Room("wol") }));
        Assert.Equal(("1 sala abierta", "Ninguna partida en curso"), (box.Title, box.Sub));
        // Only matches going on: it never says "0 open rooms".
        box = Assert.Single(Of(new[] { Room("wol", "in_game"), Room("wol", "in_game") }));
        Assert.Equal(("2 partidas en curso", "Ninguna sala abierta"), (box.Title, box.Sub));
    }

    /// <summary>The one being played before the one that is filling, and that before one that ended.</summary>
    [Fact]
    public void TheTournamentIsTheMostAliveOne()
    {
        var ended = Cup("finished", "fin", ended: "2026-12-27 18:00:00", winner: "Halcón");
        var open = Cup("registration", "ins", capacity: 16, confirmed: 5);
        var running = Cup("running", "act");
        Assert.Equal("act", Assert.Single(Of(cups: new[] { ended, open, running })).Target);
        var box = Assert.Single(Of(cups: new[] { ended, open }));
        Assert.Equal("ins", box.Target);
        Assert.EndsWith("· 5/16", box.Sub);
        box = Assert.Single(Of(cups: new[] { ended }));
        Assert.Equal(("Copa fin", "fin"), (box.Title, box.Target));
        Assert.StartsWith("Terminó ", box.Sub);
        Assert.EndsWith("· ganó Halcón", box.Sub);
    }

    [Fact]
    public void OneThatEndedIsNewsForAWeekAndADraftNever()
    {
        // An older server does not say who won: it says when alone.
        var week = Assert.Single(Of(cups: new[] { Cup("finished", ended: "2026-12-22 20:00:00") }));
        Assert.DoesNotContain("ganó", week.Sub);
        Assert.Empty(Of(cups: new[] { Cup("finished", ended: "2026-12-21 19:00:00") }));
        Assert.Empty(Of(cups: new[] { Cup("finished") }));
        Assert.Empty(Of(cups: new[] { Cup("draft"), Cup("cancelled"), Cup("abandoned") }));
    }

    /// <summary>The counts come from the last answer about the player, whichever list it was for, and the day of
    /// the last medal with them. A server of before says that day only in this game's own answer.</summary>
    [Fact]
    public void MedalsAreThisModsOwn()
    {
        var box = Assert.Single(Of(medals: Held("wol", 6, 101)));
        Assert.Equal(("6 de 101 medallas", "Verlas"), (box.Title, box.Sub));
        box = Assert.Single(Of(medals: Held("wol", 6, 101), here: Held("wol", 6, 101, "2026-12-28 10:00:00")));
        Assert.StartsWith("La última, ", box.Sub);

        // The general medals are of no mod's page, and the mod's own bring their day.
        var medals = Held("*", 24, 67);
        medals.Mods!.Add(new AchievementModCount { Mod = "wol", Earned = 10, Total = 39, LatestAt = "2026-12-28 10:00:00" });
        var dated = Assert.Single(Of(medals: medals));
        Assert.Equal(("10 de 39 medallas", box.Sub), (dated.Title, dated.Sub));
        medals.Mods.RemoveAt(1);
        Assert.Empty(Of(medals: medals));
    }

    [Fact]
    public void TheyAreAlwaysInTheSameOrder()
        => Assert.Equal(new[] { LibraryBoxKind.Rooms, LibraryBoxKind.Tournament, LibraryBoxKind.Medals },
            Of(new[] { Room("wol") }, new[] { Cup("running") }, Held("wol", 1, 101)).Select(b => b.Kind));

    /// <summary>A medal earned a moment ago is counted without asking the server again.</summary>
    [Fact]
    public void AMedalJustEarnedIsCounted()
    {
        var cache = new AchievementsCache();
        // Nothing read yet: there is no count to follow.
        cache.Earned("me", "wol", 7, 101);
        Assert.Null(cache.Last("me"));

        cache.Arrived("me", "wol", Held("wol", 6, 101));
        cache.Earned("me", "WOL", 7, 101);
        Assert.Equal(7, Assert.Single(cache.Last("me")!.Mods!).Earned);
        cache.Earned("me", "aoe3-tad", 1, 60);
        Assert.Equal(new[] { 7, 1 }, cache.Last("me")!.Mods!.Select(m => m.Earned));

        // With its day, so the box does not go on saying the one before.
        cache.Earned("me", "wol", 8, 101, "2026-12-29T10:00:00Z");
        Assert.Equal("2026-12-29T10:00:00Z", cache.Last("me")!.Mods![0].LatestAt);
    }
}
