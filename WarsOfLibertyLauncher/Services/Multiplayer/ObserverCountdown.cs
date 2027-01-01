using System;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What a countdown is counting to.</summary>
public enum CountdownStep
{
    /// <summary>The players' games open when it ends.</summary>
    Match,
    /// <summary>The players are going in already: what is left is for the game of whoever only watches.</summary>
    MyGame,
}

/// <summary>What the countdown says at one moment.</summary>
public readonly record struct CountdownNow(CountdownStep Step, int Seconds);

/// <summary>
/// The countdown as it is told to whoever looks at it. An observer's game opens after the players',
/// because seats in the game go by arrival and his has to be the last one. Said as ONE number it read
/// "the match starts in 5" in the chat over a counter at 17 (the test of 2027-01-01), so it is two: the
/// match's, and then his own. Only the telling is here; when each game opens does not change.
/// </summary>
public static class ObserverCountdown
{
    /// <summary>How long after the players' games an observer's opens.</summary>
    public const int OpensLaterMs = 12_000;

    /// <param name="remainingMs">What is left until THIS viewer's game opens.</param>
    /// <param name="waitsMs">How much of it comes after the players' games: 0 for a player.</param>
    public static CountdownNow At(long remainingMs, int waitsMs)
    {
        var playersIn = remainingMs - waitsMs;
        return playersIn > 0
            ? new(CountdownStep.Match, Seconds(playersIn))
            : new(CountdownStep.MyGame, Seconds(remainingMs));
    }

    private static int Seconds(long ms) => Math.Max(1, (int)Math.Ceiling(ms / 1000.0));
}
