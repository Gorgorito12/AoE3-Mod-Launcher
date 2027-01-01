using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// An observer is one more human in the recording. These say who is taken out of it, and that a
/// doubt costs the result instead of inventing one.
/// </summary>
public class ReplayObserversTests
{
    private static ReplayParserService.ReplayPlayer Human(int slot, string name, int team = -1) =>
        new(slot, name, 1, team, ReplayParserService.SlotTypeHuman);

    private static ReplayParserService.ReplayHeader Header(params ReplayParserService.ReplayPlayer[] players) =>
        new("v", "", "map", "map", players.Length, players);

    private static readonly string[] Two = { "a", "b" };
    private static readonly Dictionary<string, string> TwoNames = new() { ["a"] = "Ana", ["b"] = "Beto" };

    private static string[] Left(ReplayParserService.ReplayHeader? h) => h!.Players.Select(p => p.Name).ToArray();

    [Fact]
    public void WithoutObserversTheHeaderIsTheSameObject()
    {
        var h = Header(Human(0, "Ana"), Human(1, "Beto"));
        Assert.Same(h, ReplayObservers.Without(h, null, Two, TwoNames));
        Assert.Same(h, ReplayObservers.Without(h, new Dictionary<string, string>(), Two, TwoNames));
    }

    [Fact]
    public void TheObserverGoesByTheirName()
    {
        var h = Header(Human(0, "Ana"), Human(1, "Beto"), Human(2, "Obs"));
        var left = ReplayObservers.Without(h, new Dictionary<string, string> { ["o"] = " obs " }, Two, TwoNames);
        Assert.Equal(new[] { "Ana", "Beto" }, Left(left));
        Assert.True(ReplayParserService.LooksLikeThisMatch(left, "Beto", 2));
    }

    [Fact]
    public void AnObserverWithNoNameIsWhoeverIsLeft_OnceEveryPlayerIsFound()
    {
        var h = Header(Human(0, "Ana"), Human(1, "Beto"), Human(2, "Quien"));
        var nameless = new Dictionary<string, string> { ["o"] = "" };
        Assert.Equal(new[] { "Ana", "Beto" }, Left(ReplayObservers.Without(h, nameless, Two, TwoNames)));
        // One player's name missing as well: two strangers for one observer, so nobody is guessed.
        var one = new Dictionary<string, string> { ["a"] = "Ana" };
        Assert.Same(h, ReplayObservers.Without(h, nameless, Two, one));
    }

    [Fact]
    public void AnObserverWhoNeverEnteredTheGameTakesNobodyOut()
    {
        var h = Header(Human(0, "Ana"), Human(1, "Beto"));
        Assert.Equal(2, ReplayObservers.Without(h, new Dictionary<string, string> { ["o"] = "Obs" }, Two, TwoNames)!.Players.Count);
    }

    [Fact]
    public void AnObserverInAPlayersPlaceCostsTheResult()
    {
        // Beto never entered: Ana against the observer is not the room's match.
        var h = Header(Human(0, "Ana"), Human(1, "Obs"));
        var left = ReplayObservers.Without(h, new Dictionary<string, string> { ["o"] = "Obs" }, Two, TwoNames);
        Assert.False(ReplayParserService.LooksLikeThisMatch(left, "Ana", 2));
    }

    [Fact]
    public void SomebodyTheRoomNeverSawStays_AndTheMatchIsRefused()
    {
        var h = Header(Human(0, "Ana"), Human(1, "Beto"), Human(2, "Obs"), Human(3, "Extra"));
        var left = ReplayObservers.Without(h, new Dictionary<string, string> { ["o"] = "Obs" }, Two, TwoNames);
        Assert.False(ReplayParserService.LooksLikeThisMatch(left, "Ana", 2));
    }

    [Theory]
    [InlineData("Ana", "Beto", "ana")]     // the observer is called like a player
    [InlineData("Ana", "Obs", "Obs")]      // two slots of one name
    public void TwoOfTheSameNameAreNeverToldApart(string one, string two, string observer)
    {
        var h = Header(Human(0, one), Human(1, two), Human(2, observer));
        Assert.Same(h, ReplayObservers.Without(h, new Dictionary<string, string> { ["o"] = observer }, Two, TwoNames));
    }

    [Fact]
    public void TeamsAreEvenAgain()
    {
        var h = Header(Human(0, "A", 0), Human(1, "B", 1), Human(2, "C", 0), Human(3, "D", 1), Human(4, "O1", 2), Human(5, "O2", 2));
        var players = new[] { "a", "b", "c", "d" };
        var names = new Dictionary<string, string> { ["a"] = "A", ["b"] = "B", ["c"] = "C", ["d"] = "D" };
        var left = ReplayObservers.Without(h, new Dictionary<string, string> { ["x"] = "O1", ["y"] = "O2" }, players, names)!;
        var resigned = new[] { new ReplayParserService.ResignRecord(0, 1, 1), new ReplayParserService.ResignRecord(0, 3, 3) };
        Assert.Null(MatchResultResolver.ResolveTeamResultsBySlot(h.Players, resigned, 3, 2).ScoresBySlot);
        var scores = MatchResultResolver.ResolveTeamResultsBySlot(left.Players, resigned, 3, 2).ScoresBySlot!;
        Assert.Equal((1.0, 0.0), (scores[0], scores[1]));
    }

    // ---------------------------------------------------------------- a real one

    /// <summary>A real 1v1 with an observer in slot 3, between three copies of the game in LAN
    /// (2026-12-31), spliced as <see cref="TeamRecordingTests"/> says: PlayerB2 resigned, PlayerA2 was
    /// told "Victory is yours", and the game went on until it was closed.</summary>
    private static (byte[] Data, ReplayParserService.ReplayHeader Full, ReplayParserService.ReplayHeader Played) Real()
    {
        var data = ReplayParserService.TryReadContainer(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "observer1v1-arizona.age3Yrec")))!;
        var full = ReplayParserService.ParseHeader(data)!;
        var humans = full.Players.Select(p => p.Name).ToArray();
        Assert.Equal(3, humans.Length);
        var played = ReplayObservers.Without(full, new Dictionary<string, string> { ["o"] = humans[2] }, Two,
            new Dictionary<string, string> { ["a"] = humans[0], ["b"] = humans[1] })!;
        return (data, full, played);
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_ARealMatchWithAnObserverHasAResult()
    {
        var (data, full, played) = Real();
        Assert.True(ReplayParserService.LooksLikeThisMatch(played, played.Players[0].Name, 2));
        // What the launcher read before: nothing.
        Assert.NotEqual(ReplayParserService.ReplayOutcomeConfidence.Confident, ReplayParserService.ReadOutcome(data, full).Confidence);
        Assert.NotEqual(ReplayParserService.ReplayOutcomeConfidence.Confident, ReplayParserService.ReadOutcome(data, played).Confidence);

        var outcome = ReplayObservers.ReadOutcome(data, full, played, out _);
        Assert.Equal((2, 1), (outcome.LoserSlot, outcome.WinnerSlot));
        Assert.Equal(1.0, ReplayParserService.HostResultFrom(outcome, 1));
        Assert.Equal(0.0, ReplayParserService.HostResultFrom(outcome, 2));
    }

    /// <summary>The same bytes with the winner's own resignation after it, as when they go home.</summary>
    [Fact]
    public void AWinnerWhoLeavesAfterwardsStillWon()
    {
        var (data, full, played) = Real();
        var record = ReplayParserService.ReadResignations(data, full).Single();
        var bytes = data.AsSpan(record.Offset, 81).ToArray();
        foreach (var at in new[] { 6, 26, 69, 73 }) bytes[at] = 1;
        var longer = data.Concat(bytes).ToArray();
        Assert.Equal(2, ReplayParserService.ReadResignations(longer, full).Count);
        // The end of the file now says the winner lost.
        Assert.Equal(1, ReplayParserService.ReadOutcome(longer, played).LoserSlot);
        Assert.Equal(2, ReplayObservers.ReadOutcome(longer, full, played, out var kept).LoserSlot);
        Assert.Single(kept);
    }

    /// <summary>An observer who goes first is nobody's defeat; one who removes a dropped player counts.</summary>
    [Theory]
    [InlineData(3, 3, null)]
    [InlineData(3, 2, 2)]
    public void OnlyAPlayerOutEndsTheMatch(int sender, int target, int? loser)
    {
        var (data, full, played) = Real();
        var record = ReplayParserService.ReadResignations(data, full).Single();
        var bytes = data.AsSpan(record.Offset, 81).ToArray();
        foreach (var at in new[] { 6, 26, 73 }) bytes[at] = (byte)sender;
        bytes[69] = (byte)target;
        var other = data.Take(record.Offset).Concat(bytes).Concat(new byte[4000]).ToArray();
        var outcome = ReplayObservers.ReadOutcome(other, full, played, out _);
        Assert.Equal(loser ?? -1, outcome.LoserSlot);
        Assert.Equal(loser != null, outcome.Confidence == ReplayParserService.ReplayOutcomeConfidence.Confident);
    }

    [Fact]
    public void TheMatchRemembersWhoObserved_AndANameThatComesLate()
    {
        var ctx = new MatchContext(true, Two, "L", "wol", "a", DateTime.UtcNow, InGameNames: TwoNames)
        { Observers = new Dictionary<string, string> { ["o"] = "" } };
        Assert.Equal(2, ctx.ExpectedHumans);
        var late = ctx.WithLateInGameName("o", "Obs");
        Assert.Equal("Obs", late.Observers!["o"]);
        Assert.Same(late, late.WithLateInGameName("o", "Otro"));
        Assert.Equal(2, late.InGameNames!.Count);

        var path = Path.Combine(Path.GetTempPath(), $"observers-{Guid.NewGuid():N}.json");
        try
        {
            MatchInProgressStore.Save(MatchInProgressStore.Describe(late, "wol", 1, null, DateTime.UtcNow), path);
            Assert.Equal("Obs", MatchInProgressStore.Load(path)!.Context.Observers!["o"]);
        }
        finally { File.Delete(path); }
    }
}
